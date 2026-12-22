using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Unity.AI.Navigation;
using Unity.Cinemachine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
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
    private const string V3BuildingRoot = "Assets/_Project/Art/Models/Environment/V3/Buildings";
    private const string V3VehicleRoot = "Assets/_Project/Art/Models/Environment/V3/Vehicles";
    private const string V3StreetRoot = "Assets/_Project/Art/Models/Environment/V3/Streetscape";
    private const string V4ApocModelRoot = "Assets/_Project/Art/Models/Environment/V4/ApocDressing";
    private const string PrefabRoot = "Assets/_Project/Prefabs";
    private const string TerrainLayerRoot = "Assets/_Project/Art/Materials/TerrainLayers";

    private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
    private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";
    private const string Map03ScenePath = "Assets/_Project/Scenes/Map03_Klaerwerk.unity";
    private const string Map04ScenePath = "Assets/_Project/Scenes/Map04_Klinik.unity";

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
            { "Rathaus_SteepGableClock", $"{LandmarkRoot}/Landmark_Rathaus_SteepGableClock.fbx" },
            { "Grundschule_PortalClock", $"{LandmarkRoot}/Landmark_Grundschule_PortalClock.fbx" },
            { "Turnhalle_RedCrossTriage", $"{LandmarkRoot}/Landmark_Turnhalle_RedCrossTriage.fbx" },
            { "MarktApotheke_HistoricSign", $"{LandmarkRoot}/Landmark_MarktApotheke_HistoricSign.fbx" },
            { "Kirche_BellTower", $"{LandmarkRoot}/Landmark_Kirche_BellTower.fbx" },
            { "Nordtor_StoneArch", $"{LandmarkRoot}/Landmark_Nordtor_StoneArch.fbx" },
            { "Klaerwerk_ControlFacade", $"{LandmarkRoot}/Landmark_Klaerwerk_ControlFacade.fbx" },
            { "Pumpwerk_PipeManifold", $"{LandmarkRoot}/Landmark_Pumpwerk_PipeManifold.fbx" },
            { "Schleuse_ControlBridge", $"{LandmarkRoot}/Landmark_Schleuse_ControlBridge.fbx" },
            { "Vereinsheim_PorchSign", $"{LandmarkRoot}/Landmark_Vereinsheim_PorchSign.fbx" },
            { "Gaertnerei_GlassRoof", $"{LandmarkRoot}/Landmark_Gaertnerei_GlassRoof.fbx" },
            { "Bootshaus_Pier", $"{LandmarkRoot}/Landmark_Bootshaus_Pier.fbx" },
            { "Sperrlinie_Watchtower", $"{LandmarkRoot}/Landmark_Sperrlinie_Watchtower.fbx" },
            { "Klinik_MainEmergencyCanopy", $"{LandmarkRoot}/Landmark_Klinik_MainEmergencyCanopy.fbx" },
            { "Klinik_SkybridgeNorth", $"{LandmarkRoot}/Landmark_Klinik_SkybridgeNorth.fbx" },
            { "Klinik_BiohazardWing", $"{LandmarkRoot}/Landmark_Klinik_BiohazardWing.fbx" },
            { "Gewerbe_LoadingDock", $"{LandmarkRoot}/Landmark_Gewerbe_LoadingDock.fbx" },
            { "RTW_GarageDoors", $"{LandmarkRoot}/Landmark_RTW_GarageDoors.fbx" },
            { "Klinik_ChimneyStack", $"{LandmarkRoot}/Landmark_Klinik_ChimneyStack.fbx" },
            { "Spedition_TruckBay", $"{LandmarkRoot}/Landmark_Spedition_TruckBay.fbx" },
        };

    private struct WaterwayDef
    {
        public string Id;
        public float Width;
        public float Depth;
        public List<Vector2> Points;
    }

    private struct BridgeDef
    {
        public string Id;
        public string RoadId;
        public Vector2 Start;
        public Vector2 End;
        public float Width;
    }

    private struct ClarifierBasinDef
    {
        public string Id;
        public string Kind;
        public Vector2 Center;
        public float Radius;
        public Vector2 Size;
        public float RotationY;
        public float BridgeAngleDeg;
    }

    private struct HelipadDef
    {
        public string Id;
        public Vector2 Center;
        public float Radius;
        public string Label;
    }

    private sealed class SectorFeaturesData
    {
        public readonly List<WaterwayDef> Waterways = new List<WaterwayDef>();
        public readonly List<BridgeDef> Bridges = new List<BridgeDef>();
        public readonly List<ClarifierBasinDef> ClarifierBasins = new List<ClarifierBasinDef>();
        public readonly List<HelipadDef> Helipads = new List<HelipadDef>();
        public bool HasAny => Waterways.Count > 0 || Bridges.Count > 0 || ClarifierBasins.Count > 0 || Helipads.Count > 0;
    }

    private struct V4TerraceCandidate
    {
        public string OwnerRootName;
        public Vector2[] Quad; // p0L, p0R (flush on house wall), p1R, p1L (outward)
        public Vector2 Center;
        public Vector2 DoorPos;
        public Vector2 OutDir;
        public Vector2 Tangent;
        public float Width;
        public float Depth;
        public float YawDeg;
        public int Seed;
    }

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

    public static string CompileSector03()
    {
        return CompileFullSector(
            "Assets/_Project/Data/Maps/sector_03_klaerwerk/world_master.json",
            Map03ScenePath,
            cloneFromTemplateIfMissing: true,
            addToBuildSettings: true);
    }

    public static string CompileSector04()
    {
        return CompileFullSector(
            "Assets/_Project/Data/Maps/sector_04_klinik/world_master.json",
            Map04ScenePath,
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
        ConfigureV3TextureImporters();
        ConfigureUrpRendererAndQualitySettings();
        Dictionary<string, Material> mats = LoadAndEnsureMaterials();

        if (!File.Exists(worldMasterRelPath))
        {
            throw new FileNotFoundException($"world_master.json not found: {worldMasterRelPath}");
        }

        string sectorDirRel = Path.GetDirectoryName(worldMasterRelPath).Replace('\\', '/');
        var world = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(worldMasterRelPath, Encoding.UTF8));
        string sectorId = Str(world["sectorId"]);
        float worldSize = Num(world["worldSizeMeters"]);
        int worldSeed = Int(world["seed"]);
        bool isPipelineV4 = IsPipelineV4(world);
        bool zeroFakeFillers = IsZeroFakeFillers(world);

        string layerPreset = "suburb_autumn";
        if (world.TryGetValue("terrain", out object tObj) && tObj is Dictionary<string, object> tDict
            && tDict.TryGetValue("layerPreset", out object lpObj) && lpObj != null)
        {
            layerPreset = Str(lpObj);
        }
        else if (sectorId.IndexOf("altstadt", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            layerPreset = "altstadt_historic";
        }
        TerrainLayer[] terrainLayers = EnsureTerrainLayers(layerPreset, isPipelineV4);

        // Ensure target scene exists (100% prefab-based Raid scene creation, zero Greybox template dependency!)
        if (!File.Exists(targetScenePath))
        {
            if (!cloneFromTemplateIfMissing)
            {
                CreateCleanRaidSceneFromPrefabs(targetScenePath);
            }
            else
            {
                CreateCleanRaidSceneFromPrefabs(targetScenePath);
            }
        }
        else
        {
            EditorSceneManager.OpenScene(targetScenePath, OpenSceneMode.Single);
        }

        // 1. Clean legacy small-arena environment / entities while preserving RaidCoreSystems, PlayerRig, SunLight, GlobalVolume
        CleanOldWorldRoots();
        EnsureRaidCoreSceneObjectsPresent();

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
        GameObject walkableNeighborhoodRoot = isPipelineV4 ? CreateChild(envRoot.transform, "WalkableNeighborhood") : null;
        var dressingRoot = CreateChild(envRoot.transform, "SetDressing");
        var exfilsRoot = new GameObject("ExfilZones");
        var streetPatrolsRoot = new GameObject("StreetPatrolEnemies");
        var raiderPatrolsRoot = new GameObject("RaiderPatrolEnemies");

        // Central 2D-OBB placement registry (zero interpenetration, strict clearances & grass-free object footprints)
        var placementRegistry = new WorldPlacementRegistry();
        var modelBoundsCache = new Dictionary<string, Bounds>(StringComparer.OrdinalIgnoreCase);
        var modelGroundBoundsCache = new Dictionary<string, Bounds>(StringComparer.OrdinalIgnoreCase);

        // 2. Build 16-bit Unity Terrain from terrain_heightmap.raw + terrain_splatmap.png
        Terrain terrain = BuildSectorTerrain(envRoot.transform, sectorDirRel, sectorId, world, terrainLayers, mats, isPipelineV4);

        // 3. Collect roads, sectorFeatures & POIs for collision-free dressing placement
        var roadPolylines = ParseRoadPolylines(world);
        SectorFeaturesData sectorFeatures = ParseSectorFeatures(world);
        var poiRects = new List<(float cx, float cz, float hw, float hd)>();
        var poisList = (List<object>)world["pois"];
        foreach (object po in poisList)
        {
            var p = (Dictionary<string, object>)po;
            var c = (List<object>)p["center"];
            var fp = (List<object>)p["footprintMeters"];
            poiRects.Add((Num(c[0]), Num(c[1]), Num(fp[0]) * 0.5f + 4.5f, Num(fp[1]) * 0.5f + 4.5f));
        }

        string sceneName = EditorSceneManager.GetActiveScene().name;
        if (isPipelineV4)
        {
            string bundlePath = $"{MatRoot}/MeshBundle_V4_{sceneName}.asset";
            if (AssetDatabase.LoadMainAssetAtPath(bundlePath) != null)
            {
                AssetDatabase.DeleteAsset(bundlePath);
            }
        }

        // 4. Compile ALL walkable buildings from building_*.json
        int totalModules = 0;
        int totalLootCrates = 0;
        int totalBuildings = 0;
        int medCrateOrdinal = 0;
        int techVehicleOrdinal = 0;
        int techHighValueOrdinal = 0;
        int techStandardOrdinal = 0;
        int supplyCrateOrdinal = 0;
        Light primaryBeaconLight = null;
        var v4TerraceCandidates = isPipelineV4 ? new List<V4TerraceCandidate>() : null;
        var exteriorDoorPositions = new List<Vector2>();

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
            string bId = Str(bData["buildingId"]);
            bool collectPoiTerrace = isPipelineV4 &&
                (string.Equals(bId, "building_efh_park", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(bId, "building_reihenhaus_west", StringComparison.OrdinalIgnoreCase));

            // Compile building directly under Environment (keep Compiled_building_linden_apotheke at Environment/Compiled_building_linden_apotheke for PlayMode test compatibility!)
            Transform bParent = string.Equals(bId, "building_linden_apotheke", StringComparison.Ordinal)
                ? envRoot.transform
                : buildingsRoot.transform;

            (int mods, int crates, Light beacon, GameObject compiledRoot) = CompileBuilding(
                bParent, bData, mats, enemyIdBase: 500 + i * 25, isMainPoi: isMainPoi, terrain: terrain,
                ref medCrateOrdinal, ref techVehicleOrdinal, ref techHighValueOrdinal, ref techStandardOrdinal, ref supplyCrateOrdinal,
                isPipelineV4: isPipelineV4, roadPolylines: roadPolylines,
                outTerraceCandidates: collectPoiTerrace ? v4TerraceCandidates : null,
                outExteriorDoors: exteriorDoorPositions);
            totalModules += mods;
            totalLootCrates += crates;
            totalBuildings++;
            if (primaryBeaconLight == null && beacon != null)
            {
                primaryBeaconLight = beacon;
            }

            // Register exact compiled POI world OBB (incl. walls, roof eaves & Hero Landmarks!)
            if (compiledRoot != null)
            {
                WorldObb2D poiObb = ComputeCompiledBuildingObb(compiledRoot);
                placementRegistry.Register(compiledRoot.name, in poiObb, PlacementCategory.PoiBuilding);
            }
        }

        // 4b. Pipeline v4: Compile ALL walkable residential/garage/shed archetype instances (0 fake ParcelHouse fillers!)
        int totalWalkableArchetypes = 0;
        var walkableBuildingsMeta = new List<(string id, Vector3 center, float rotY, int widthCells, int depthCells, string damageLevel)>();
        if (isPipelineV4 && walkableNeighborhoodRoot != null &&
            world.TryGetValue("archetypeBuildings", out object archObj) && archObj is List<object> archList)
        {
            var archJsonCache = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < archList.Count; i++)
            {
                var inst = (Dictionary<string, object>)archList[i];
                string refRel = inst.TryGetValue("archetypeRef", out object arObj) && arObj != null ? Str(arObj) : string.Empty;
                if (string.IsNullOrEmpty(refRel)) continue;
                string rawArchPath = Path.Combine(sectorDirRel, refRel.Replace('/', Path.DirectorySeparatorChar));
                string fullArchPath = Path.GetFullPath(rawArchPath).Replace('\\', '/');
                if (!File.Exists(fullArchPath))
                {
                    throw new FileNotFoundException($"Missing archetype building floorplan: {fullArchPath} (ref: {refRel})");
                }
                if (!archJsonCache.TryGetValue(fullArchPath, out Dictionary<string, object> archData))
                {
                    archData = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(fullArchPath, Encoding.UTF8));
                    archJsonCache[fullArchPath] = archData;
                }

                (int aMods, int aCrates, GameObject archRoot) = CompileWalkableBuildingInstance(
                    walkableNeighborhoodRoot.transform,
                    inst,
                    archData,
                    mats,
                    enemyIdBase: 2000 + i * 10,
                    terrain: terrain,
                    roadPolylines: roadPolylines,
                    ref medCrateOrdinal, ref techVehicleOrdinal, ref techHighValueOrdinal, ref techStandardOrdinal, ref supplyCrateOrdinal,
                    outTerraceCandidates: v4TerraceCandidates,
                    outExteriorDoors: exteriorDoorPositions);
                totalModules += aMods;
                totalLootCrates += aCrates;
                totalWalkableArchetypes++;
                if (archRoot != null)
                {
                    WorldObb2D archObb = ComputeCompiledBuildingObb(archRoot);
                    placementRegistry.Register(archRoot.name, in archObb, PlacementCategory.PoiBuilding);
                    string dmg = inst.TryGetValue("damageLevel", out object dmgObj) && dmgObj != null ? Str(dmgObj) : "intact";
                    walkableBuildingsMeta.Add((
                        Str(inst["id"]),
                        archRoot.transform.position,
                        inst.TryGetValue("rotationY", out object rrObj) && rrObj != null ? Num(rrObj) : 0f,
                        Int(archData["gridWidth"]),
                        Int(archData["gridDepth"]),
                        dmg));
                }
            }
        }

        // 5. Non-grid Set-Dressing v2/v4 (strict 2D-OBB registry, 3D ramped curbs, dynamic parcels/cadastral lots, pavedZones, vignettes & anti-clutter!)
        var streetLights = new List<Light>();
        var drivewayPaints = new List<(Vector2 a, Vector2 b, float halfWidth)>();
        var walkwayPaints = new List<(Vector2 a, Vector2 b, float halfWidth)>();
        var pavedZones = new List<(Vector2 center, float radius)>();
        var v4PavedPolygons = new List<Vector2[]>();
        var v4AccessDriveways = new List<(Vector2 a, Vector2 b, float halfWidth, string matKey, float uvScale)>();
        var v4TerracePolygons = new List<Vector2[]>();
        int dressingCount = PopulateWorldV2Environment(
            dressingRoot.transform, world, terrain, roadPolylines, poiRects, mats, worldSeed,
            placementRegistry, modelBoundsCache, modelGroundBoundsCache,
            streetLights, drivewayPaints, walkwayPaints, pavedZones,
            isPipelineV4: isPipelineV4, zeroFakeFillers: zeroFakeFillers, outV4PavedPolygons: v4PavedPolygons,
            outV4AccessDriveways: v4AccessDriveways, outV4TerracePolygons: v4TerracePolygons,
            v4TerraceCandidates: v4TerraceCandidates,
            exteriorDoors: exteriorDoorPositions,
            sectorFeatures: sectorFeatures);

        // 5b. Paint residential driveways onto Terrain alphamap & populate strict Grass-Only batched 3D Ground-Cover (0 Terrain Detail white glitches!)
        ApplyDrivewaySplatAndTerrainDetails(
            dressingRoot.transform, terrain, world, roadPolylines, poiRects, drivewayPaints, walkwayPaints, pavedZones, placementRegistry, mats,
            isPipelineV4 ? v4PavedPolygons : null,
            isPipelineV4: isPipelineV4,
            v4AccessDriveways: isPipelineV4 ? v4AccessDriveways : null,
            v4TerracePolygons: isPipelineV4 ? v4TerracePolygons : null,
            sectorFeatures: sectorFeatures);

        // 5c. 8 GB VRAM & Draw-Call Optimization Pass: distance-culling LODGroups + shadow discipline on foliage & micro-clutter
        ApplyDistanceCullingAndShadowDiscipline(dressingRoot.transform);

        // 5d. Pipeline v3/v4: Dry Street & Decay URP Decals + v4 Apocalyptic Dressing (ivy, asphalt weeds, posters, blood & glass shards)
        int decalCount = PopulateWorldDecals(dressingRoot.transform, world, terrain, roadPolylines, mats, worldSeed, isPipelineV4: isPipelineV4, sectorFeatures: sectorFeatures);
        int apocDressingCount = 0;
        if (isPipelineV4)
        {
            apocDressingCount = PopulatePipelineV4ApocDressing(
                dressingRoot.transform, world, terrain, roadPolylines,
                drivewayPaints, v4PavedPolygons, mats, worldSeed, walkableBuildingsMeta,
                walkwayPaints: walkwayPaints,
                v4AccessDriveways: v4AccessDriveways,
                poiRects: poiRects,
                sectorFeatures: sectorFeatures);
            ApplyDistanceCullingAndShadowDiscipline(dressingRoot.transform);
        }

        // 5e. Pipeline v3/v4: Baked Global + Local Box-Projected Reflection Probes & Local POI Interior Volumes
        int probeCount = PopulateReflectionProbesAndInteriorVolumes(envRoot.transform, world, terrain, sectorDirRel, sectorId, isPipelineV4: isPipelineV4);

        // 6. Native ZSE Extraction Zones (Quiet Evacuation Tunnel Portals & Loud Alarm Signals)
        Light quietExfilLight = null;
        Light loudExfilLight = null;
        int exfilCount = SpawnExtractionZones(exfilsRoot.transform, world, terrain, roadPolylines, mats, ref quietExfilLight, ref loudExfilLight);

        // 7. Ambient Street Patrol Zombies (gives streets immediate life while POI interiors stream dynamically!)
        int patrolCount = SpawnAmbientStreetPatrols(streetPatrolsRoot.transform, world, terrain, worldSeed, sectorFeatures);

        // 7b. Hostile Human Raider Patrols (3-Faction Sandbox: Player <-> Raiders <-> Zombies)
        int raiderCount = SpawnRaiderPatrols(raiderPatrolsRoot.transform, world, terrain, worldSeed, sectorFeatures);

        // 8. Wire LargeMapWorldRuntime (POI distance streaming + Random Hordes + 4 Sector Player Spawns + Seeded Outdoor/Loose World Loot Pools)
        BuildWorldLootAnchorPools(
            envRoot.transform,
            dressingRoot.transform,
            world,
            terrain,
            roadPolylines,
            placementRegistry,
            worldSeed,
            out List<OutdoorLootCrateAnchor> outdoorCrateAnchors,
            out List<LooseWorldItemAnchor> looseItemAnchors,
            sectorFeatures: sectorFeatures);
        LargeMapWorldRuntime worldRuntime = ConfigureLargeMapRuntime(world, terrain, outdoorCrateAnchors, looseItemAnchors);

        // 9. Update RaidGameCoordinator default spawn + SuburbAtmosphereController lights
        WireCoordinatorAndAtmosphere(worldRuntime, streetLights, primaryBeaconLight, loudExfilLight, quietExfilLight);

        // 10. Bake NavMeshSurface across entire 600x600m terrain + all 10 walkable multi-story interiors!
        BakeLargeMapNavMesh(envRoot, worldSize);

        // 10b. Bake URP Rendering Layers onto all compiled lights & PlayerFlashlight (Issues #2, #3, #4, #5)
        ZseRenderingLayers.ConfigureAllWorldLightsInActiveScene(null);

        // 11. Save scene & ensure it's registered and flushed to ProjectSettings/EditorBuildSettings.asset
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        if (addToBuildSettings)
        {
            EnsureSceneInBuildSettings(targetScenePath);
        }
        AssetDatabase.SaveAssets();

        return $"WorldCompilerEditor OK ({sectorId}, {(isPipelineV4 ? "v4" : "v3")}): {worldSize:0}x{worldSize:0}m Terrain + {totalBuildings} POIs + {totalWalkableArchetypes} walkable archetypes ({totalModules} modules, {totalLootCrates} loot crates) + {outdoorCrateAnchors.Count} outdoor cache anchors + {looseItemAnchors.Count} loose item anchors + {dressingCount} set-dressing props + {apocDressingCount} apoc dressing + {decalCount} decals + {probeCount} probes + {exfilCount} exfils + {patrolCount} street patrols + {raiderCount} raiders + NavMesh (0.08m) compiled into {targetScenePath}.";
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

    /// <summary>
    /// Pipeline v3 (AP 6): Renders all 12 deterministic Final Showcase screenshots (6 Map01 + 6 Map02)
    /// into Docs/Art/PipelineV3/ (matching before_* / gate_ap3_* camera angles 1:1 on Map01) and refreshes previews/.
    /// </summary>
    public static string CapturePipelineV3FinalShowcase()
    {
        string outDir = "Docs/Art/PipelineV3";

        string r1 = CaptureSectorShowcase(
            Map01ScenePath,
            outDir,
            "final_map01",
            new (string name, Vector2 xz, float heightAboveGround, Vector2 lookXz, float lookHeightAboveGround, bool night)[]
            {
                ("01_overview_day", new Vector2(398f, 412f), 54f, new Vector2(280f, 275f), 4f, false),
                ("02_linden_crossroads_day", new Vector2(308f, 346f), 2.5f, new Vector2(292f, 278f), 2.6f, false),
                ("03_suburb_street_parcels_day", new Vector2(129f, 232f), 2.4f, new Vector2(142f, 316f), 2.4f, false),
                ("04_arztpraxis_and_park_day", new Vector2(298f, 472f), 3.0f, new Vector2(332f, 438f), 3.0f, false),
                ("05_street_closeup_day", new Vector2(288.2f, 326.8f), 1.45f, new Vector2(281.0f, 322.6f), 0.95f, false),
                ("06_interior_night_flashlight", new Vector2(321.5f, 324.2f), 1.76f, new Vector2(328.5f, 320.2f), 1.38f, true),
            },
            includeShowcaseWord: false);

        string r2 = CaptureSectorShowcase(
            Map02ScenePath,
            outDir,
            "final_map02",
            new (string name, Vector2 xz, float heightAboveGround, Vector2 lookXz, float lookHeightAboveGround, bool night)[]
            {
                ("01_overview_day", new Vector2(404f, 412f), 56f, new Vector2(286f, 290f), 4f, false),
                ("02_marktplatz_rathaus_day", new Vector2(284f, 284f), 2.6f, new Vector2(346f, 348f), 5.5f, false),
                ("03_schule_turnhalle_day", new Vector2(142f, 392f), 3.2f, new Vector2(182f, 424f), 5.5f, false),
                ("04_kirchhuegel_street_day", new Vector2(465f, 224f), 2.6f, new Vector2(468f, 320f), 3.6f, false),
                ("05_interior_altstadt_day", new Vector2(350.5f, 353.2f), 1.72f, new Vector2(358.8f, 349.8f), 1.10f, false),
                ("06_marktplatz_night_flashlight", new Vector2(292f, 294f), 1.75f, new Vector2(314f, 309f), 2.2f, true),
            },
            includeShowcaseWord: false);

        CaptureSector01Showcase();
        CaptureSector02Showcase();
        return $"PipelineV3 Final Showcase (12 shots) complete -> {outDir} | {r1} | {r2}";
    }

    /// <summary>
    /// Pipeline v4: Renders 15 crisp 1920x1080 showcase screenshots of Map01_Lindenstrasse
    /// into Docs/Art/PipelineV4/ and exports telemetry_v4.json with measured scene metrics.
    /// </summary>
    public static string CapturePipelineV4Showcase()
    {
        const string outDirRel = "Docs/Art/PipelineV4";
        string outDir = Path.GetFullPath(outDirRel);
        Directory.CreateDirectory(outDir);

        EditorSceneManager.OpenScene(Map01ScenePath, OpenSceneMode.Single);
        Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
        GameObject envRoot = GameObject.Find("Environment");

        var shots = new (string name, Vector3 posWorld, Vector3 lookWorld, bool relativeToTerrain, bool night)[]
        {
            ("01_overview_horizon_nw.png",        new Vector3(72f, 64f, 524f),     new Vector3(310f, 4f, 290f),     true, false),
            ("02_overview_main_axis.png",         new Vector3(322f, 38f, 198f),    new Vector3(294f, 3f, 342f),     true, false),
            ("03_linden_apotheke_crossroads.png", new Vector3(286f, 2.6f, 290f),   new Vector3(318f, 3.8f, 318f),   true, false),
            ("04_evac_traffic_jam_linden.png",    new Vector3(304f, 2.2f, 168f),   new Vector3(297f, 1.3f, 194f),   true, false),
            ("05_checkpoint_quarantine_triage.png", new Vector3(314f, 2.8f, 114f), new Vector3(276f, 1.8f, 134f),   true, false),
            ("06_nahkauf_parking_commercial.png", new Vector3(212f, 3.0f, 286f),   new Vector3(258f, 2.5f, 262f),   true, false),
            ("07_werkstatt_yard_east.png",        new Vector3(479f, 3.8f, 309f),   new Vector3(503f, 2.0f, 349f),   true, false),
            ("08_residential_street_yards.png",   new Vector3(160f, 2.6f, 212f),   new Vector3(144f, 2.4f, 276f),   true, false),
            ("09_vehicle_monocoque_closeup.png",  new Vector3(291.5f, 1.45f, 181.5f), new Vector3(298.5f, 1.05f, 186.5f), true, false),
            ("10_facade_weathering_ivy_closeup.png", new Vector3(311f, 1.9f, 306f), new Vector3(318f, 2.3f, 313.5f), true, false),
            ("11_poi_interior_day.png",           new Vector3(313.4f, 1.72f, 322.2f), new Vector3(322.5f, 1.35f, 316.0f), true, false),
            ("12_poi_interior_night_flashlight.png", new Vector3(313.4f, 1.72f, 322.2f), new Vector3(322.5f, 1.35f, 316.0f), true, true),
            ("13_walkable_house_interior_a.png",  new Vector3(135.2f, 1.72f, 236.2f), new Vector3(141.0f, 1.25f, 240.0f), true, false),
            ("14_walkable_house_interior_b.png",  new Vector3(206.8f, 1.72f, 198.2f), new Vector3(211.0f, 1.25f, 204.5f), true, false),
            ("15_park_survivor_camp.png",         new Vector3(212f, 2.2f, 504f),   new Vector3(223f, 1.1f, 515f),   true, false),
            ("16_residential_backyard_terrace.png", new Vector3(123.5f, 3.0f, 231.5f), new Vector3(133.0f, 1.4f, 239.0f), true, false),
        };

        var camGo = new GameObject("__PipelineV4ShowcaseCam");
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 720f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            Light sun = GameObject.Find("SunLight")?.GetComponent<Light>();
            float prevSunInt = sun != null ? sun.intensity : 2.32f;
            Color prevSunCol = sun != null ? sun.color : ZseArtPalette.AutumnSunWarm;
            Quaternion prevSunRot = sun != null ? sun.transform.rotation : Quaternion.Euler(28f, 224f, 0f);
            float prevSunShadow = sun != null ? sun.shadowStrength : 0.70f;
            Color prevSky = RenderSettings.ambientSkyColor;
            Color prevEq = RenderSettings.ambientEquatorColor;
            Color prevGr = RenderSettings.ambientGroundColor;
            Color prevFog = RenderSettings.fogColor;
            float prevFogDens = RenderSettings.fogDensity;
            Material skyMat = RenderSettings.skybox;
            float prevSkyExp = (skyMat != null && skyMat.HasProperty("_Exposure")) ? skyMat.GetFloat("_Exposure") : 1.15f;
            Color prevSkyTint = (skyMat != null && skyMat.HasProperty("_Tint")) ? skyMat.GetColor("_Tint") : new Color(0.62f, 0.62f, 0.60f, 1f);

            var streetSpots = new List<(Light light, bool prevEnabled, float prevInt, float prevRange)>();
            foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l != null && l.name.StartsWith("StreetSpot_", StringComparison.Ordinal))
                {
                    streetSpots.Add((l, l.enabled, l.intensity, l.range));
                }
            }

            Light flash = camGo.AddComponent<Light>();
            flash.type = LightType.Spot;
            flash.color = ZseArtPalette.FlashlightBeamWarm;
            flash.intensity = 145f;
            flash.range = 38f;
            flash.spotAngle = 56f;
            flash.innerSpotAngle = 26f;
            flash.shadows = LightShadows.Soft;
            flash.enabled = false;

            try
            {
                foreach (var shot in shots)
                {
                    if (shot.night)
                    {
                        if (sun != null)
                        {
                            sun.color = ZseArtPalette.NightMoonKey;
                            sun.intensity = 0.58f;
                            sun.transform.rotation = Quaternion.Euler(44f, 212f, 0f);
                            sun.shadowStrength = 0.65f;
                        }
                        RenderSettings.ambientSkyColor = ZseArtPalette.NightSkyAmbient * 0.72f;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.NightEquatorAmbient * 0.72f;
                        RenderSettings.ambientGroundColor = ZseArtPalette.NightGroundAmbient * 0.72f;
                        RenderSettings.fogColor = ZseArtPalette.NightFogDeep;
                        RenderSettings.fogDensity = 0.016f;
                        if (skyMat != null)
                        {
                            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", 0.28f);
                            if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", new Color(0.24f, 0.34f, 0.52f, 1f));
                        }
                        foreach (var sp in streetSpots)
                        {
                            sp.light.enabled = true;
                            sp.light.intensity = 88f;
                            sp.light.range = 24f;
                        }
                        flash.enabled = true;
                    }
                    else
                    {
                        if (sun != null)
                        {
                            sun.color = prevSunCol;
                            sun.intensity = prevSunInt;
                            sun.transform.rotation = prevSunRot;
                            sun.shadowStrength = prevSunShadow;
                        }
                        RenderSettings.ambientSkyColor = ZseArtPalette.AutumnSkyAmbient;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.AutumnEquatorAmbient;
                        RenderSettings.ambientGroundColor = ZseArtPalette.AutumnGroundAmbient;
                        RenderSettings.fogColor = ZseArtPalette.AutumnFogMist;
                        RenderSettings.fogDensity = 0.0034f;
                        if (skyMat != null)
                        {
                            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", prevSkyExp);
                            if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", prevSkyTint);
                        }
                        foreach (var sp in streetSpots) sp.light.enabled = false;
                        flash.enabled = false;
                    }
                    DynamicGI.UpdateEnvironment();

                    Vector3 p = shot.posWorld;
                    Vector3 l = shot.lookWorld;
                    if (shot.relativeToTerrain && terrain != null)
                    {
                        p.y += terrain.SampleHeight(new Vector3(p.x, 0f, p.z));
                        l.y += terrain.SampleHeight(new Vector3(l.x, 0f, l.z));
                    }
                    RenderShotSized(cam, p, l, Path.Combine(outDir, shot.name), 1920, 1080);
                }
            }
            finally
            {
                if (sun != null)
                {
                    sun.color = prevSunCol;
                    sun.intensity = prevSunInt;
                    sun.transform.rotation = prevSunRot;
                    sun.shadowStrength = prevSunShadow;
                }
                RenderSettings.ambientSkyColor = prevSky;
                RenderSettings.ambientEquatorColor = prevEq;
                RenderSettings.ambientGroundColor = prevGr;
                RenderSettings.fogColor = prevFog;
                RenderSettings.fogDensity = prevFogDens;
                if (skyMat != null)
                {
                    if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", prevSkyExp);
                    if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", prevSkyTint);
                }
                foreach (var sp in streetSpots)
                {
                    sp.light.enabled = sp.prevEnabled;
                    sp.light.intensity = sp.prevInt;
                    sp.light.range = sp.prevRange;
                }
                DynamicGI.UpdateEnvironment();
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        // Export measured telemetry_v4.json
        var uniqueTextures = new HashSet<Texture>();
        int totalRenderers = 0;
        long totalTriangles = 0;
        foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null) continue;
            totalRenderers++;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                totalTriangles += mf.sharedMesh.triangles.Length / 3;
            }
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null || m.shader == null) continue;
                int pc = m.shader.GetPropertyCount();
                for (int i = 0; i < pc; i++)
                {
                    if (m.shader.GetPropertyType(i) == ShaderPropertyType.Texture)
                    {
                        Texture t = m.GetTexture(m.shader.GetPropertyNameId(i));
                        if (t != null) uniqueTextures.Add(t);
                    }
                }
            }
        }
        if (terrain != null && terrain.terrainData != null)
        {
            foreach (TerrainLayer tl in terrain.terrainData.terrainLayers)
            {
                if (tl == null) continue;
                if (tl.diffuseTexture != null) uniqueTextures.Add(tl.diffuseTexture);
                if (tl.normalMapTexture != null) uniqueTextures.Add(tl.normalMapTexture);
                if (tl.maskMapTexture != null) uniqueTextures.Add(tl.maskMapTexture);
            }
            foreach (Texture2D am in terrain.terrainData.alphamapTextures)
            {
                if (am != null) uniqueTextures.Add(am);
            }
        }
        foreach (ReflectionProbe rp in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include))
        {
            if (rp == null) continue;
            if (rp.customBakedTexture != null) uniqueTextures.Add(rp.customBakedTexture);
            if (rp.bakedTexture != null) uniqueTextures.Add(rp.bakedTexture);
        }

        long texBytes = 0;
        foreach (Texture t in uniqueTextures)
        {
            texBytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
        }
        double editorTexMb = texBytes / (1024.0 * 1024.0);
        double estVramMb = editorTexMb * 0.5;

        int poiCount = 0;
        int walkableArchetypeCount = 0;
        int fakeFillerCount = 0;
        int vehicleCount = 0;
        var distinctVeh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int vignetteCount = 0;
        int navMeshWalkablePois = 0;
        int navMeshWalkableHouses = 0;

        if (envRoot != null)
        {
            foreach (Transform c in envRoot.transform)
            {
                if (c.name.StartsWith("Compiled_", StringComparison.Ordinal))
                {
                    poiCount++;
                    if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkablePois++;
                }
            }
            Transform bRoot = envRoot.transform.Find("Buildings");
            if (bRoot != null)
            {
                foreach (Transform c in bRoot)
                {
                    if (c.name.StartsWith("Compiled_", StringComparison.Ordinal))
                    {
                        poiCount++;
                        if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkablePois++;
                    }
                }
            }
            Transform wRoot = envRoot.transform.Find("WalkableNeighborhood");
            if (wRoot != null)
            {
                foreach (Transform c in wRoot)
                {
                    if (c.name.StartsWith("Walkable_", StringComparison.Ordinal))
                    {
                        walkableArchetypeCount++;
                        if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkableHouses++;
                    }
                }
            }
            Transform dRoot = envRoot.transform.Find("SetDressing");
            if (dRoot != null)
            {
                Transform vigRoot = dRoot.Find("StorytellingVignettes");
                if (vigRoot != null) vignetteCount = vigRoot.childCount;
                foreach (Transform t in dRoot.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name;
                    if (n.StartsWith("ParcelHouse_", StringComparison.Ordinal) || n.StartsWith("CourtyardInfill_", StringComparison.Ordinal))
                        fakeFillerCount++;
                    if (n.StartsWith("DrivewayCar_", StringComparison.Ordinal) ||
                        n.StartsWith("CurbParkedCar_", StringComparison.Ordinal) ||
                        n.StartsWith("LotVehicle_", StringComparison.Ordinal) ||
                        n.StartsWith("VignetteVeh_", StringComparison.Ordinal))
                    {
                        vehicleCount++;
                        UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                        distinctVeh.Add(src != null ? src.name : n.Split('_')[0]);
                    }
                }
            }
        }

        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        int navMeshTriangles = tri.indices != null ? tri.indices.Length / 3 : 0;

        string json = string.Format(
            CultureInfo.InvariantCulture,
            "{{\n" +
            "  \"textureCount\": {0},\n" +
            "  \"editorTextureMemoryMB\": {1:F2},\n" +
            "  \"estimatedGpuVramMB\": {2:F2},\n" +
            "  \"totalRenderers\": {3},\n" +
            "  \"totalTriangles\": {4},\n" +
            "  \"poiCount\": {5},\n" +
            "  \"walkableArchetypeCount\": {6},\n" +
            "  \"fakeFillerCount\": {7},\n" +
            "  \"vehicleCount\": {8},\n" +
            "  \"distinctVehicleTypes\": {9},\n" +
            "  \"vignetteCount\": {10},\n" +
            "  \"navMeshTriangles\": {11},\n" +
            "  \"navMeshWalkablePois\": {12},\n" +
            "  \"navMeshWalkableHouses\": {13}\n" +
            "}}\n",
            uniqueTextures.Count,
            editorTexMb,
            estVramMb,
            totalRenderers,
            totalTriangles,
            poiCount,
            walkableArchetypeCount,
            fakeFillerCount,
            vehicleCount,
            distinctVeh.Count,
            vignetteCount,
            navMeshTriangles,
            navMeshWalkablePois,
            navMeshWalkableHouses);
        File.WriteAllText(Path.Combine(outDir, "telemetry_v4.json"), json, Encoding.UTF8);

        AssetDatabase.Refresh();
        return $"PipelineV4 Showcase (15 shots @ 1920x1080) + telemetry_v4.json complete -> {outDir} | POIs={poiCount}, WalkableHouses={walkableArchetypeCount}, FakeFillers={fakeFillerCount}, Vehicles={vehicleCount} ({distinctVeh.Count} types), Vignettes={vignetteCount}, NavMeshTris={navMeshTriangles}";
    }

    /// <summary>
    /// Pipeline v4 (Sektor 02 Altstadt): Renders 12 deterministic 1920x1080 showcase screenshots of
    /// Map02_Altstadt into Docs/Art/PipelineV4/Map02/ and exports telemetry_map02_v4.json.
    /// </summary>
    public static string CaptureSector02PipelineV4Showcase()
    {
        const string outDirRel = "Docs/Art/PipelineV4/Map02";
        string outDir = Path.GetFullPath(outDirRel);
        Directory.CreateDirectory(outDir);

        EditorSceneManager.OpenScene(Map02ScenePath, OpenSceneMode.Single);
        Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
        GameObject envRoot = GameObject.Find("Environment");

        var shots = new (string name, Vector3 posWorld, Vector3 lookWorld, bool relativeToTerrain, bool night)[]
        {
            ("01_overview_altstadt_nw.png",            new Vector3(78f, 66f, 518f),       new Vector3(308f, 4f, 298f),       true, false),
            ("02_marktplatz_rathaus_brunnen_day.png",  new Vector3(272f, 2.5f, 316f),     new Vector3(298f, 4.8f, 344f),     true, false),
            ("03_marktplatz_market_stalls_day.png",    new Vector3(316f, 2.5f, 319f),     new Vector3(270f, 2.2f, 270f),     true, false),
            ("04_grundschule_turnhalle_triage_day.png", new Vector3(158f, 3.4f, 388f),    new Vector3(190f, 4.8f, 424f),     true, false),
            ("05_turnhalle_lazarett_triage_day.png",   new Vector3(132f, 2.8f, 388f),     new Vector3(102f, 2.5f, 360f),     true, false),
            ("06_kirche_belltower_kirchplatz_day.png", new Vector3(473f, 3.2f, 320f),     new Vector3(498f, 7.5f, 344f),     true, false),
            ("07_nordtor_stonewall_day.png",           new Vector3(312f, 3.8f, 468f),     new Vector3(346f, 4.2f, 504f),     true, false),
            ("08_altstadt_alley_sidewalks_day.png",    new Vector3(224f, 2.4f, 178f),     new Vector3(228f, 2.6f, 250f),     true, false),
            ("09_poi_interior_day.png",                new Vector3(301.2f, 1.72f, 358.2f),  new Vector3(310.8f, 1.35f, 363.6f), true, false),
            ("10_poi_interior_night_flashlight.png",   new Vector3(301.2f, 1.72f, 358.2f),  new Vector3(310.8f, 1.35f, 363.6f), true, true),
            ("11_walkable_buergerhaus_interior.png",   new Vector3(347.5f, 1.72f, 336.2f),  new Vector3(353.0f, 1.25f, 339.5f), true, false),
            ("12_intersection_road_edges_closeup.png", new Vector3(293f, 1.65f, 290f),    new Vector3(308f, 0.45f, 304f),    true, false),
        };

        var camGo = new GameObject("__PipelineV4Map02ShowcaseCam");
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 720f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            Light sun = GameObject.Find("SunLight")?.GetComponent<Light>();
            float prevSunInt = sun != null ? sun.intensity : 2.32f;
            Color prevSunCol = sun != null ? sun.color : ZseArtPalette.AutumnSunWarm;
            Quaternion prevSunRot = sun != null ? sun.transform.rotation : Quaternion.Euler(28f, 224f, 0f);
            float prevSunShadow = sun != null ? sun.shadowStrength : 0.70f;
            Color prevSky = RenderSettings.ambientSkyColor;
            Color prevEq = RenderSettings.ambientEquatorColor;
            Color prevGr = RenderSettings.ambientGroundColor;
            Color prevFog = RenderSettings.fogColor;
            float prevFogDens = RenderSettings.fogDensity;
            Material skyMat = RenderSettings.skybox;
            float prevSkyExp = (skyMat != null && skyMat.HasProperty("_Exposure")) ? skyMat.GetFloat("_Exposure") : 1.15f;
            Color prevSkyTint = (skyMat != null && skyMat.HasProperty("_Tint")) ? skyMat.GetColor("_Tint") : new Color(0.62f, 0.62f, 0.60f, 1f);

            var streetSpots = new List<(Light light, bool prevEnabled, float prevInt, float prevRange)>();
            foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l != null && l.name.StartsWith("StreetSpot_", StringComparison.Ordinal))
                {
                    streetSpots.Add((l, l.enabled, l.intensity, l.range));
                }
            }

            Light flash = camGo.AddComponent<Light>();
            flash.type = LightType.Spot;
            flash.color = ZseArtPalette.FlashlightBeamWarm;
            flash.intensity = 145f;
            flash.range = 38f;
            flash.spotAngle = 56f;
            flash.innerSpotAngle = 26f;
            flash.shadows = LightShadows.Soft;
            flash.enabled = false;

            try
            {
                foreach (var shot in shots)
                {
                    if (shot.night)
                    {
                        if (sun != null)
                        {
                            sun.color = ZseArtPalette.NightMoonKey;
                            sun.intensity = 0.58f;
                            sun.transform.rotation = Quaternion.Euler(44f, 212f, 0f);
                            sun.shadowStrength = 0.65f;
                        }
                        RenderSettings.ambientSkyColor = ZseArtPalette.NightSkyAmbient * 0.72f;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.NightEquatorAmbient * 0.72f;
                        RenderSettings.ambientGroundColor = ZseArtPalette.NightGroundAmbient * 0.72f;
                        RenderSettings.fogColor = ZseArtPalette.NightFogDeep;
                        RenderSettings.fogDensity = 0.016f;
                        if (skyMat != null)
                        {
                            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", 0.28f);
                            if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", new Color(0.24f, 0.34f, 0.52f, 1f));
                        }
                        foreach (var sp in streetSpots)
                        {
                            sp.light.enabled = true;
                            sp.light.intensity = 88f;
                            sp.light.range = 24f;
                        }
                        flash.enabled = true;
                    }
                    else
                    {
                        if (sun != null)
                        {
                            sun.color = prevSunCol;
                            sun.intensity = prevSunInt;
                            sun.transform.rotation = prevSunRot;
                            sun.shadowStrength = prevSunShadow;
                        }
                        RenderSettings.ambientSkyColor = ZseArtPalette.AutumnSkyAmbient;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.AutumnEquatorAmbient;
                        RenderSettings.ambientGroundColor = ZseArtPalette.AutumnGroundAmbient;
                        RenderSettings.fogColor = ZseArtPalette.AutumnFogMist;
                        RenderSettings.fogDensity = 0.0034f;
                        if (skyMat != null)
                        {
                            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", prevSkyExp);
                            if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", prevSkyTint);
                        }
                        foreach (var sp in streetSpots) sp.light.enabled = false;
                        flash.enabled = false;
                    }
                    DynamicGI.UpdateEnvironment();

                    Vector3 p = shot.posWorld;
                    Vector3 l = shot.lookWorld;
                    if (shot.relativeToTerrain && terrain != null)
                    {
                        p.y += terrain.SampleHeight(new Vector3(p.x, 0f, p.z));
                        l.y += terrain.SampleHeight(new Vector3(l.x, 0f, l.z));
                    }
                    RenderShotSized(cam, p, l, Path.Combine(outDir, shot.name), 1920, 1080);
                }
            }
            finally
            {
                if (sun != null)
                {
                    sun.color = prevSunCol;
                    sun.intensity = prevSunInt;
                    sun.transform.rotation = prevSunRot;
                    sun.shadowStrength = prevSunShadow;
                }
                RenderSettings.ambientSkyColor = prevSky;
                RenderSettings.ambientEquatorColor = prevEq;
                RenderSettings.ambientGroundColor = prevGr;
                RenderSettings.fogColor = prevFog;
                RenderSettings.fogDensity = prevFogDens;
                if (skyMat != null)
                {
                    if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", prevSkyExp);
                    if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", prevSkyTint);
                }
                foreach (var sp in streetSpots)
                {
                    sp.light.enabled = sp.prevEnabled;
                    sp.light.intensity = sp.prevInt;
                    sp.light.range = sp.prevRange;
                }
                DynamicGI.UpdateEnvironment();
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        // Export measured telemetry_map02_v4.json
        var uniqueTextures = new HashSet<Texture>();
        int totalRenderers = 0;
        long totalTriangles = 0;
        foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null) continue;
            totalRenderers++;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                totalTriangles += mf.sharedMesh.triangles.Length / 3;
            }
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null || m.shader == null) continue;
                int pc = m.shader.GetPropertyCount();
                for (int i = 0; i < pc; i++)
                {
                    if (m.shader.GetPropertyType(i) == ShaderPropertyType.Texture)
                    {
                        Texture t = m.GetTexture(m.shader.GetPropertyNameId(i));
                        if (t != null) uniqueTextures.Add(t);
                    }
                }
            }
        }
        if (terrain != null && terrain.terrainData != null)
        {
            foreach (TerrainLayer tl in terrain.terrainData.terrainLayers)
            {
                if (tl == null) continue;
                if (tl.diffuseTexture != null) uniqueTextures.Add(tl.diffuseTexture);
                if (tl.normalMapTexture != null) uniqueTextures.Add(tl.normalMapTexture);
                if (tl.maskMapTexture != null) uniqueTextures.Add(tl.maskMapTexture);
            }
            foreach (Texture2D am in terrain.terrainData.alphamapTextures)
            {
                if (am != null) uniqueTextures.Add(am);
            }
        }
        foreach (ReflectionProbe rp in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include))
        {
            if (rp == null) continue;
            if (rp.customBakedTexture != null) uniqueTextures.Add(rp.customBakedTexture);
            if (rp.bakedTexture != null) uniqueTextures.Add(rp.bakedTexture);
        }

        long texBytes = 0;
        foreach (Texture t in uniqueTextures)
        {
            texBytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
        }
        double editorTexMb = texBytes / (1024.0 * 1024.0);
        double estVramMb = editorTexMb * 0.5;

        int poiCount = 0;
        int walkableArchetypeCount = 0;
        int fakeFillerCount = 0;
        int vehicleCount = 0;
        var distinctVeh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int vignetteCount = 0;
        int navMeshWalkablePois = 0;
        int navMeshWalkableHouses = 0;
        int pavedZoneCount = 0;

        if (envRoot != null)
        {
            foreach (Transform c in envRoot.transform)
            {
                if (c.name.StartsWith("Compiled_", StringComparison.Ordinal))
                {
                    poiCount++;
                    if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkablePois++;
                }
            }
            Transform bRoot = envRoot.transform.Find("Buildings");
            if (bRoot != null)
            {
                foreach (Transform c in bRoot)
                {
                    if (c.name.StartsWith("Compiled_", StringComparison.Ordinal))
                    {
                        poiCount++;
                        if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkablePois++;
                    }
                }
            }
            Transform wRoot = envRoot.transform.Find("WalkableNeighborhood");
            if (wRoot != null)
            {
                foreach (Transform c in wRoot)
                {
                    if (c.name.StartsWith("Walkable_", StringComparison.Ordinal))
                    {
                        walkableArchetypeCount++;
                        if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkableHouses++;
                    }
                }
            }
            Transform dRoot = envRoot.transform.Find("SetDressing");
            if (dRoot != null)
            {
                Transform vigRoot = dRoot.Find("StorytellingVignettes");
                if (vigRoot != null) vignetteCount = vigRoot.childCount;
                foreach (Transform t in dRoot.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name;
                    if (n.StartsWith("PavedZone_", StringComparison.Ordinal) && n.EndsWith("_3D", StringComparison.Ordinal))
                        pavedZoneCount++;
                    if (n.StartsWith("ParcelHouse_", StringComparison.Ordinal) || n.StartsWith("CourtyardInfill_", StringComparison.Ordinal))
                        fakeFillerCount++;
                    if (n.StartsWith("DrivewayCar_", StringComparison.Ordinal) ||
                        n.StartsWith("CurbParkedCar_", StringComparison.Ordinal) ||
                        n.StartsWith("LotVehicle_", StringComparison.Ordinal) ||
                        n.StartsWith("VignetteVeh_", StringComparison.Ordinal))
                    {
                        vehicleCount++;
                        UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                        distinctVeh.Add(src != null ? src.name : n.Split('_')[0]);
                    }
                }
            }
        }

        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        int navMeshTriangles = tri.indices != null ? tri.indices.Length / 3 : 0;

        string json = string.Format(
            CultureInfo.InvariantCulture,
            "{{\n" +
            "  \"scene\": \"Map02_Altstadt\",\n" +
            "  \"textureCount\": {0},\n" +
            "  \"editorTextureMemoryMB\": {1:F2},\n" +
            "  \"estimatedGpuVramMB\": {2:F2},\n" +
            "  \"totalRenderers\": {3},\n" +
            "  \"totalTriangles\": {4},\n" +
            "  \"poiCount\": {5},\n" +
            "  \"walkableArchetypeCount\": {6},\n" +
            "  \"fakeFillerCount\": {7},\n" +
            "  \"pavedZoneCount\": {8},\n" +
            "  \"vehicleCount\": {9},\n" +
            "  \"distinctVehicleTypes\": {10},\n" +
            "  \"vignetteCount\": {11},\n" +
            "  \"navMeshTriangles\": {12},\n" +
            "  \"navMeshWalkablePois\": {13},\n" +
            "  \"navMeshWalkableHouses\": {14}\n" +
            "}}\n",
            uniqueTextures.Count,
            editorTexMb,
            estVramMb,
            totalRenderers,
            totalTriangles,
            poiCount,
            walkableArchetypeCount,
            fakeFillerCount,
            pavedZoneCount,
            vehicleCount,
            distinctVeh.Count,
            vignetteCount,
            navMeshTriangles,
            navMeshWalkablePois,
            navMeshWalkableHouses);
        File.WriteAllText(Path.Combine(outDir, "telemetry_map02_v4.json"), json, Encoding.UTF8);

        AssetDatabase.Refresh();
        return $"Sector02 PipelineV4 Showcase (12 shots @ 1920x1080) + telemetry_map02_v4.json complete -> {outDir} | POIs={poiCount}, WalkableHouses={walkableArchetypeCount}, FakeFillers={fakeFillerCount}, PavedZones={pavedZoneCount}, Vehicles={vehicleCount} ({distinctVeh.Count} types), Vignettes={vignetteCount}, NavMeshTris={navMeshTriangles}";
    }

    /// <summary>
    /// Pipeline v4 (Sektor 03 Klärwerk &amp; Kleingärten): Renders 10 deterministic 1920x1080 showcase screenshots of
    /// Map03_Klaerwerk into Docs/Art/PipelineV4/Map03/ and exports telemetry_map03_v4.json.
    /// </summary>
    public static string CaptureSector03PipelineV4Showcase()
    {
        const string outDirRel = "Docs/Art/PipelineV4/Map03";
        string outDir = Path.GetFullPath(outDirRel);
        Directory.CreateDirectory(outDir);

        EditorSceneManager.OpenScene(Map03ScenePath, OpenSceneMode.Single);
        Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
        GameObject envRoot = GameObject.Find("Environment");

        var shots = new (string name, Vector3 posWorld, Vector3 lookWorld, bool relativeToTerrain, bool night)[]
        {
            ("01_overview_klaerwerk_nw.png",                   new Vector3(80f, 68f, 520f),       new Vector3(345f, 2f, 300f),        true, false),
            ("02_klaerbecken_labor_pumpwerk_day.png",          new Vector3(304f, 14f, 342f),      new Vector3(358f, 3f, 412f),        true, false),
            ("03_schleusenbruecke_fluss_schleusenhaus_day.png", new Vector3(418f, 9f, 178f),      new Vector3(472f, 2f, 234f),        true, false),
            ("04_nord_rohrsteg_ostufer_bunker_day.png",        new Vector3(432f, 9f, 466f),       new Vector3(482f, 2f, 506f),        true, false),
            ("05_kleingaerten_vereinsheim_triage_day.png",     new Vector3(242f, 6f, 192f),       new Vector3(206f, 2.2f, 228f),      true, false),
            ("06_gaertnerei_gewaechshaus_day.png",             new Vector3(112f, 4.5f, 344f),     new Vector3(112f, 2.2f, 314f),      true, false),
            ("07_anglerheim_bootshaus_pier_day.png",           new Vector3(410.2f, 3.6f, 120f),     new Vector3(382f, 1.8f, 134f),      true, false),
            ("08_poi_interior_day.png",                        new Vector3(271.5f, 1.72f, 410.5f),  new Vector3(281.5f, 1.35f, 414.5f), true, false),
            ("09_poi_interior_night_flashlight.png",           new Vector3(271.5f, 1.72f, 410.5f),  new Vector3(281.5f, 1.35f, 414.5f), true, true),
            ("10_road_yard_edges_closeup.png",                 new Vector3(240f, 2.2f, 404f),     new Vector3(258f, 0.4f, 412f),      true, false),
        };

        var camGo = new GameObject("__PipelineV4Map03ShowcaseCam");
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 720f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            Light sun = GameObject.Find("SunLight")?.GetComponent<Light>();
            float prevSunInt = sun != null ? sun.intensity : 2.32f;
            Color prevSunCol = sun != null ? sun.color : ZseArtPalette.AutumnSunWarm;
            Quaternion prevSunRot = sun != null ? sun.transform.rotation : Quaternion.Euler(28f, 224f, 0f);
            float prevSunShadow = sun != null ? sun.shadowStrength : 0.70f;
            Color prevSky = RenderSettings.ambientSkyColor;
            Color prevEq = RenderSettings.ambientEquatorColor;
            Color prevGr = RenderSettings.ambientGroundColor;
            Color prevFog = RenderSettings.fogColor;
            float prevFogDens = RenderSettings.fogDensity;
            Material skyMat = RenderSettings.skybox;
            float prevSkyExp = (skyMat != null && skyMat.HasProperty("_Exposure")) ? skyMat.GetFloat("_Exposure") : 1.15f;
            Color prevSkyTint = (skyMat != null && skyMat.HasProperty("_Tint")) ? skyMat.GetColor("_Tint") : new Color(0.62f, 0.62f, 0.60f, 1f);

            var streetSpots = new List<(Light light, bool prevEnabled, float prevInt, float prevRange)>();
            foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l != null && l.name.StartsWith("StreetSpot_", StringComparison.Ordinal))
                {
                    streetSpots.Add((l, l.enabled, l.intensity, l.range));
                }
            }

            Light flash = camGo.AddComponent<Light>();
            flash.type = LightType.Spot;
            flash.color = ZseArtPalette.FlashlightBeamWarm;
            flash.intensity = 145f;
            flash.range = 38f;
            flash.spotAngle = 56f;
            flash.innerSpotAngle = 26f;
            flash.shadows = LightShadows.Soft;
            flash.enabled = false;

            try
            {
                foreach (var shot in shots)
                {
                    if (shot.night)
                    {
                        if (sun != null)
                        {
                            sun.color = ZseArtPalette.NightMoonKey;
                            sun.intensity = 0.58f;
                            sun.transform.rotation = Quaternion.Euler(44f, 212f, 0f);
                            sun.shadowStrength = 0.65f;
                        }
                        RenderSettings.ambientSkyColor = ZseArtPalette.NightSkyAmbient * 0.72f;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.NightEquatorAmbient * 0.72f;
                        RenderSettings.ambientGroundColor = ZseArtPalette.NightGroundAmbient * 0.72f;
                        RenderSettings.fogColor = ZseArtPalette.NightFogDeep;
                        RenderSettings.fogDensity = 0.016f;
                        if (skyMat != null)
                        {
                            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", 0.28f);
                            if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", new Color(0.24f, 0.34f, 0.52f, 1f));
                        }
                        foreach (var sp in streetSpots)
                        {
                            sp.light.enabled = true;
                            sp.light.intensity = 88f;
                            sp.light.range = 24f;
                        }
                        flash.enabled = true;
                    }
                    else
                    {
                        if (sun != null)
                        {
                            sun.color = prevSunCol;
                            sun.intensity = prevSunInt;
                            sun.transform.rotation = prevSunRot;
                            sun.shadowStrength = prevSunShadow;
                        }
                        RenderSettings.ambientSkyColor = ZseArtPalette.AutumnSkyAmbient;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.AutumnEquatorAmbient;
                        RenderSettings.ambientGroundColor = ZseArtPalette.AutumnGroundAmbient;
                        RenderSettings.fogColor = ZseArtPalette.AutumnFogMist;
                        RenderSettings.fogDensity = 0.0034f;
                        if (skyMat != null)
                        {
                            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", prevSkyExp);
                            if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", prevSkyTint);
                        }
                        foreach (var sp in streetSpots) sp.light.enabled = false;
                        flash.enabled = false;
                    }
                    DynamicGI.UpdateEnvironment();

                    Vector3 p = shot.posWorld;
                    Vector3 l = shot.lookWorld;
                    if (shot.relativeToTerrain && terrain != null)
                    {
                        p.y += terrain.SampleHeight(new Vector3(p.x, 0f, p.z));
                        l.y += terrain.SampleHeight(new Vector3(l.x, 0f, l.z));
                    }
                    RenderShotSized(cam, p, l, Path.Combine(outDir, shot.name), 1920, 1080);
                }
            }
            finally
            {
                if (sun != null)
                {
                    sun.color = prevSunCol;
                    sun.intensity = prevSunInt;
                    sun.transform.rotation = prevSunRot;
                    sun.shadowStrength = prevSunShadow;
                }
                RenderSettings.ambientSkyColor = prevSky;
                RenderSettings.ambientEquatorColor = prevEq;
                RenderSettings.ambientGroundColor = prevGr;
                RenderSettings.fogColor = prevFog;
                RenderSettings.fogDensity = prevFogDens;
                if (skyMat != null)
                {
                    if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", prevSkyExp);
                    if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", prevSkyTint);
                }
                foreach (var sp in streetSpots)
                {
                    sp.light.enabled = sp.prevEnabled;
                    sp.light.intensity = sp.prevInt;
                    sp.light.range = sp.prevRange;
                }
                DynamicGI.UpdateEnvironment();
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        // Export measured telemetry_map03_v4.json
        var uniqueTextures = new HashSet<Texture>();
        int totalRenderers = 0;
        long totalTriangles = 0;
        foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null) continue;
            totalRenderers++;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                totalTriangles += mf.sharedMesh.triangles.Length / 3;
            }
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null || m.shader == null) continue;
                int pc = m.shader.GetPropertyCount();
                for (int i = 0; i < pc; i++)
                {
                    if (m.shader.GetPropertyType(i) == ShaderPropertyType.Texture)
                    {
                        Texture t = m.GetTexture(m.shader.GetPropertyNameId(i));
                        if (t != null) uniqueTextures.Add(t);
                    }
                }
            }
        }
        if (terrain != null && terrain.terrainData != null)
        {
            foreach (TerrainLayer tl in terrain.terrainData.terrainLayers)
            {
                if (tl == null) continue;
                if (tl.diffuseTexture != null) uniqueTextures.Add(tl.diffuseTexture);
                if (tl.normalMapTexture != null) uniqueTextures.Add(tl.normalMapTexture);
                if (tl.maskMapTexture != null) uniqueTextures.Add(tl.maskMapTexture);
            }
            foreach (Texture2D am in terrain.terrainData.alphamapTextures)
            {
                if (am != null) uniqueTextures.Add(am);
            }
        }
        foreach (ReflectionProbe rp in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include))
        {
            if (rp == null) continue;
            if (rp.customBakedTexture != null) uniqueTextures.Add(rp.customBakedTexture);
            if (rp.bakedTexture != null) uniqueTextures.Add(rp.bakedTexture);
        }

        long texBytes = 0;
        foreach (Texture t in uniqueTextures)
        {
            texBytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
        }
        double editorTexMb = texBytes / (1024.0 * 1024.0);
        double estVramMb = editorTexMb * 0.5;

        int poiCount = 0;
        int walkableArchetypeCount = 0;
        int fakeFillerCount = 0;
        int vehicleCount = 0;
        var distinctVeh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int vignetteCount = 0;
        int navMeshWalkablePois = 0;
        int navMeshWalkableHouses = 0;
        int pavedZoneCount = 0;
        int waterwayCount = 0;
        int bridgeCount = 0;
        int clarifierBasinCount = 0;

        if (envRoot != null)
        {
            foreach (Transform c in envRoot.transform)
            {
                if (c.name.StartsWith("Compiled_", StringComparison.Ordinal))
                {
                    poiCount++;
                    if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkablePois++;
                }
            }
            Transform bRoot = envRoot.transform.Find("Buildings");
            if (bRoot != null)
            {
                foreach (Transform c in bRoot)
                {
                    if (c.name.StartsWith("Compiled_", StringComparison.Ordinal))
                    {
                        poiCount++;
                        if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkablePois++;
                    }
                }
            }
            Transform wRoot = envRoot.transform.Find("WalkableNeighborhood");
            if (wRoot != null)
            {
                foreach (Transform c in wRoot)
                {
                    if (c.name.StartsWith("Walkable_", StringComparison.Ordinal))
                    {
                        walkableArchetypeCount++;
                        if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkableHouses++;
                    }
                }
            }
            Transform dRoot = envRoot.transform.Find("SetDressing");
            if (dRoot != null)
            {
                Transform vigRoot = dRoot.Find("StorytellingVignettes");
                if (vigRoot != null) vignetteCount = vigRoot.childCount;
                Transform sfRoot = dRoot.Find("SectorFeatures");
                if (sfRoot != null)
                {
                    foreach (Transform t in sfRoot)
                    {
                        if (t.name.StartsWith("Waterway_", StringComparison.Ordinal)) waterwayCount++;
                        else if (t.name.StartsWith("Bridge_", StringComparison.Ordinal)) bridgeCount++;
                        else if (t.name.StartsWith("ClarifierBasin_", StringComparison.Ordinal)) clarifierBasinCount++;
                    }
                }
                foreach (Transform t in dRoot.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name;
                    if (n.StartsWith("PavedZone_", StringComparison.Ordinal) && n.EndsWith("_3D", StringComparison.Ordinal))
                        pavedZoneCount++;
                    if (n.StartsWith("ParcelHouse_", StringComparison.Ordinal) || n.StartsWith("CourtyardInfill_", StringComparison.Ordinal))
                        fakeFillerCount++;
                    if (n.StartsWith("DrivewayCar_", StringComparison.Ordinal) ||
                        n.StartsWith("CurbParkedCar_", StringComparison.Ordinal) ||
                        n.StartsWith("LotVehicle_", StringComparison.Ordinal) ||
                        n.StartsWith("VignetteVeh_", StringComparison.Ordinal))
                    {
                        vehicleCount++;
                        UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                        distinctVeh.Add(src != null ? src.name : n.Split('_')[0]);
                    }
                }
            }
        }

        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        int navMeshTriangles = tri.indices != null ? tri.indices.Length / 3 : 0;

        string json = string.Format(
            CultureInfo.InvariantCulture,
            "{{\n" +
            "  \"scene\": \"Map03_Klaerwerk\",\n" +
            "  \"textureCount\": {0},\n" +
            "  \"editorTextureMemoryMB\": {1:F2},\n" +
            "  \"estimatedGpuVramMB\": {2:F2},\n" +
            "  \"totalRenderers\": {3},\n" +
            "  \"totalTriangles\": {4},\n" +
            "  \"poiCount\": {5},\n" +
            "  \"walkableArchetypeCount\": {6},\n" +
            "  \"fakeFillerCount\": {7},\n" +
            "  \"pavedZoneCount\": {8},\n" +
            "  \"vehicleCount\": {9},\n" +
            "  \"distinctVehicleTypes\": {10},\n" +
            "  \"vignetteCount\": {11},\n" +
            "  \"navMeshTriangles\": {12},\n" +
            "  \"navMeshWalkablePois\": {13},\n" +
            "  \"navMeshWalkableHouses\": {14},\n" +
            "  \"waterwayCount\": {15},\n" +
            "  \"bridgeCount\": {16},\n" +
            "  \"clarifierBasinCount\": {17}\n" +
            "}}\n",
            uniqueTextures.Count,
            editorTexMb,
            estVramMb,
            totalRenderers,
            totalTriangles,
            poiCount,
            walkableArchetypeCount,
            fakeFillerCount,
            pavedZoneCount,
            vehicleCount,
            distinctVeh.Count,
            vignetteCount,
            navMeshTriangles,
            navMeshWalkablePois,
            navMeshWalkableHouses,
            waterwayCount,
            bridgeCount,
            clarifierBasinCount);
        File.WriteAllText(Path.Combine(outDir, "telemetry_map03_v4.json"), json, Encoding.UTF8);

        AssetDatabase.Refresh();
        return $"Sector03 PipelineV4 Showcase (10 shots @ 1920x1080) + telemetry_map03_v4.json complete -> {outDir} | POIs={poiCount}, WalkableHouses={walkableArchetypeCount}, FakeFillers={fakeFillerCount}, PavedZones={pavedZoneCount}, Waterways={waterwayCount}, Bridges={bridgeCount}, Basins={clarifierBasinCount}, Vehicles={vehicleCount} ({distinctVeh.Count} types), Vignettes={vignetteCount}, NavMeshTris={navMeshTriangles}";
    }

    /// <summary>
    /// Pipeline v4 (Sektor 04 St. Elisabeth Klinik &amp; Gewerbe): Renders 10 deterministic 1920x1080 showcase screenshots of
    /// Map04_Klinik into Docs/Art/PipelineV4/Map04/ and exports telemetry_map04_v4.json.
    /// </summary>
    public static string CaptureSector04PipelineV4Showcase()
    {
        const string outDirRel = "Docs/Art/PipelineV4/Map04";
        string outDir = Path.GetFullPath(outDirRel);
        Directory.CreateDirectory(outDir);

        EditorSceneManager.OpenScene(Map04ScenePath, OpenSceneMode.Single);
        Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
        GameObject envRoot = GameObject.Find("Environment");

        GameObject hauptbauGo = envRoot != null ? envRoot.transform.Find("Buildings/Compiled_building_klinik_hauptbau")?.gameObject : null;
        float hbRootY = hauptbauGo != null
            ? hauptbauGo.transform.position.y
            : (terrain != null ? terrain.SampleHeight(new Vector3(254f, 0f, 314f)) + 0.04f : 10.24f);

        var shots = new (string name, Vector3 posWorld, Vector3 lookWorld, bool relativeToTerrain, bool night)[]
        {
            ("01_overview_klinik_nw.png",                    new Vector3(60f, 72f, 540f),            new Vector3(325f, 4f, 300f),            true,  false),
            ("02_hauptbau_notaufnahme_skybridge_day.png",    new Vector3(226f, 9f, 258f),            new Vector3(258f, 6f, 320f),            true,  false),
            ("03_skybridge_nordfluegel_3g_day.png",          new Vector3(224f, 8.5f, 336f),          new Vector3(266f, 6.5f, 368f),          true,  false),
            ("04_helipad_loud_exfil_day.png",                new Vector3(330f, 12f, 186f),           new Vector3(364f, 1.5f, 224f),          true,  false),
            ("05_pathologie_rettungswache_day.png",          new Vector3(306f, 7.5f, 366f),          new Vector3(332f, 3.5f, 330f),          true,  false),
            ("06_medtech_spedition_gewerbe_day.png",         new Vector3(440f, 12f, 414f),           new Vector3(478f, 3.5f, 352f),          true,  false),
            ("07_3g_stairwell_f0_f1.png",                    new Vector3(240.0f, hbRootY + 1.75f, 319.0f), new Vector3(248.0f, hbRootY + 3.80f, 319.0f), false, false),
            ("08_3g_f2_station_day.png",                     new Vector3(241.0f, hbRootY + 8.72f, 315.5f), new Vector3(246.5f, hbRootY + 8.05f, 309.5f), false, false),
            ("09_3g_f2_station_night_flashlight.png",        new Vector3(241.0f, hbRootY + 8.72f, 315.5f), new Vector3(246.5f, hbRootY + 8.05f, 309.5f), false, true),
            ("10_campus_zufahrt_curb_closeup.png",           new Vector3(226f, 2.2f, 234f),          new Vector3(252f, 0.5f, 250f),          true,  false),
        };

        var camGo = new GameObject("__PipelineV4Map04ShowcaseCam");
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 720f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            Light sun = GameObject.Find("SunLight")?.GetComponent<Light>();
            float prevSunInt = sun != null ? sun.intensity : 2.32f;
            Color prevSunCol = sun != null ? sun.color : ZseArtPalette.AutumnSunWarm;
            Quaternion prevSunRot = sun != null ? sun.transform.rotation : Quaternion.Euler(28f, 224f, 0f);
            float prevSunShadow = sun != null ? sun.shadowStrength : 0.70f;
            Color prevSky = RenderSettings.ambientSkyColor;
            Color prevEq = RenderSettings.ambientEquatorColor;
            Color prevGr = RenderSettings.ambientGroundColor;
            Color prevFog = RenderSettings.fogColor;
            float prevFogDens = RenderSettings.fogDensity;
            Material skyMat = RenderSettings.skybox;
            float prevSkyExp = (skyMat != null && skyMat.HasProperty("_Exposure")) ? skyMat.GetFloat("_Exposure") : 1.15f;
            Color prevSkyTint = (skyMat != null && skyMat.HasProperty("_Tint")) ? skyMat.GetColor("_Tint") : new Color(0.62f, 0.62f, 0.60f, 1f);

            var streetSpots = new List<(Light light, bool prevEnabled, float prevInt, float prevRange)>();
            foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l != null && l.name.StartsWith("StreetSpot_", StringComparison.Ordinal))
                {
                    streetSpots.Add((l, l.enabled, l.intensity, l.range));
                }
            }

            Light flash = camGo.AddComponent<Light>();
            flash.type = LightType.Spot;
            flash.color = ZseArtPalette.FlashlightBeamWarm;
            flash.intensity = 145f;
            flash.range = 38f;
            flash.spotAngle = 56f;
            flash.innerSpotAngle = 26f;
            flash.shadows = LightShadows.Soft;
            flash.enabled = false;

            try
            {
                foreach (var shot in shots)
                {
                    if (shot.night)
                    {
                        if (sun != null)
                        {
                            sun.color = ZseArtPalette.NightMoonKey;
                            sun.intensity = 0.58f;
                            sun.transform.rotation = Quaternion.Euler(44f, 212f, 0f);
                            sun.shadowStrength = 0.65f;
                        }
                        RenderSettings.ambientSkyColor = ZseArtPalette.NightSkyAmbient * 0.72f;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.NightEquatorAmbient * 0.72f;
                        RenderSettings.ambientGroundColor = ZseArtPalette.NightGroundAmbient * 0.72f;
                        RenderSettings.fogColor = ZseArtPalette.NightFogDeep;
                        RenderSettings.fogDensity = 0.016f;
                        if (skyMat != null)
                        {
                            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", 0.28f);
                            if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", new Color(0.24f, 0.34f, 0.52f, 1f));
                        }
                        foreach (var sp in streetSpots)
                        {
                            sp.light.enabled = true;
                            sp.light.intensity = 88f;
                            sp.light.range = 24f;
                        }
                        flash.enabled = true;
                    }
                    else
                    {
                        if (sun != null)
                        {
                            sun.color = prevSunCol;
                            sun.intensity = prevSunInt;
                            sun.transform.rotation = prevSunRot;
                            sun.shadowStrength = prevSunShadow;
                        }
                        RenderSettings.ambientSkyColor = ZseArtPalette.AutumnSkyAmbient;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.AutumnEquatorAmbient;
                        RenderSettings.ambientGroundColor = ZseArtPalette.AutumnGroundAmbient;
                        RenderSettings.fogColor = ZseArtPalette.AutumnFogMist;
                        RenderSettings.fogDensity = 0.0034f;
                        if (skyMat != null)
                        {
                            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", prevSkyExp);
                            if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", prevSkyTint);
                        }
                        foreach (var sp in streetSpots) sp.light.enabled = false;
                        flash.enabled = false;
                    }
                    DynamicGI.UpdateEnvironment();

                    Vector3 p = shot.posWorld;
                    Vector3 l = shot.lookWorld;
                    if (shot.relativeToTerrain && terrain != null)
                    {
                        p.y += terrain.SampleHeight(new Vector3(p.x, 0f, p.z));
                        l.y += terrain.SampleHeight(new Vector3(l.x, 0f, l.z));
                    }
                    RenderShotSized(cam, p, l, Path.Combine(outDir, shot.name), 1920, 1080);
                }
            }
            finally
            {
                if (sun != null)
                {
                    sun.color = prevSunCol;
                    sun.intensity = prevSunInt;
                    sun.transform.rotation = prevSunRot;
                    sun.shadowStrength = prevSunShadow;
                }
                RenderSettings.ambientSkyColor = prevSky;
                RenderSettings.ambientEquatorColor = prevEq;
                RenderSettings.ambientGroundColor = prevGr;
                RenderSettings.fogColor = prevFog;
                RenderSettings.fogDensity = prevFogDens;
                if (skyMat != null)
                {
                    if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", prevSkyExp);
                    if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", prevSkyTint);
                }
                foreach (var sp in streetSpots)
                {
                    sp.light.enabled = sp.prevEnabled;
                    sp.light.intensity = sp.prevInt;
                    sp.light.range = sp.prevRange;
                }
                DynamicGI.UpdateEnvironment();
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        // Export measured telemetry_map04_v4.json
        var uniqueTextures = new HashSet<Texture>();
        int totalRenderers = 0;
        long totalTriangles = 0;
        foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            if (r == null) continue;
            totalRenderers++;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                totalTriangles += mf.sharedMesh.triangles.Length / 3;
            }
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null || m.shader == null) continue;
                int pc = m.shader.GetPropertyCount();
                for (int i = 0; i < pc; i++)
                {
                    if (m.shader.GetPropertyType(i) == ShaderPropertyType.Texture)
                    {
                        Texture t = m.GetTexture(m.shader.GetPropertyNameId(i));
                        if (t != null) uniqueTextures.Add(t);
                    }
                }
            }
        }
        if (terrain != null && terrain.terrainData != null)
        {
            foreach (TerrainLayer tl in terrain.terrainData.terrainLayers)
            {
                if (tl == null) continue;
                if (tl.diffuseTexture != null) uniqueTextures.Add(tl.diffuseTexture);
                if (tl.normalMapTexture != null) uniqueTextures.Add(tl.normalMapTexture);
                if (tl.maskMapTexture != null) uniqueTextures.Add(tl.maskMapTexture);
            }
            foreach (Texture2D am in terrain.terrainData.alphamapTextures)
            {
                if (am != null) uniqueTextures.Add(am);
            }
        }
        foreach (ReflectionProbe rp in UnityEngine.Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Include))
        {
            if (rp == null) continue;
            if (rp.customBakedTexture != null) uniqueTextures.Add(rp.customBakedTexture);
            if (rp.bakedTexture != null) uniqueTextures.Add(rp.bakedTexture);
        }

        long texBytes = 0;
        foreach (Texture t in uniqueTextures)
        {
            texBytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
        }
        double editorTexMb = texBytes / (1024.0 * 1024.0);
        double estVramMb = editorTexMb * 0.5;

        int poiCount = 0;
        int walkableArchetypeCount = 0;
        int fakeFillerCount = 0;
        int vehicleCount = 0;
        var distinctVeh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int vignetteCount = 0;
        int navMeshWalkablePois = 0;
        int navMeshWalkableHouses = 0;
        int pavedZoneCount = 0;
        int helipadCount = 0;
        int threeStoryPoiCount = 0;

        if (envRoot != null)
        {
            foreach (Transform c in envRoot.transform)
            {
                if (c.name.StartsWith("Compiled_", StringComparison.Ordinal))
                {
                    poiCount++;
                    if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkablePois++;
                    if (c.Find("Structure/Floor_2_F2") != null) threeStoryPoiCount++;
                }
            }
            Transform bRoot = envRoot.transform.Find("Buildings");
            if (bRoot != null)
            {
                foreach (Transform c in bRoot)
                {
                    if (c.name.StartsWith("Compiled_", StringComparison.Ordinal))
                    {
                        poiCount++;
                        if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkablePois++;
                        if (c.Find("Structure/Floor_2_F2") != null) threeStoryPoiCount++;
                    }
                }
            }
            Transform wRoot = envRoot.transform.Find("WalkableNeighborhood");
            if (wRoot != null)
            {
                foreach (Transform c in wRoot)
                {
                    if (c.name.StartsWith("Walkable_", StringComparison.Ordinal))
                    {
                        walkableArchetypeCount++;
                        if (NavMesh.SamplePosition(c.position + Vector3.up * 0.5f, out _, 3.5f, NavMesh.AllAreas)) navMeshWalkableHouses++;
                    }
                }
            }
            Transform dRoot = envRoot.transform.Find("SetDressing");
            if (dRoot != null)
            {
                Transform vigRoot = dRoot.Find("StorytellingVignettes");
                if (vigRoot != null) vignetteCount = vigRoot.childCount;
                Transform sfRoot = dRoot.Find("SectorFeatures");
                if (sfRoot != null)
                {
                    foreach (Transform t in sfRoot)
                    {
                        if (t.name.StartsWith("Helipad_", StringComparison.Ordinal)) helipadCount++;
                    }
                }
                foreach (Transform t in dRoot.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name;
                    if (n.StartsWith("PavedZone_", StringComparison.Ordinal) && n.EndsWith("_3D", StringComparison.Ordinal))
                        pavedZoneCount++;
                    if (n.StartsWith("ParcelHouse_", StringComparison.Ordinal) || n.StartsWith("CourtyardInfill_", StringComparison.Ordinal))
                        fakeFillerCount++;
                    if (n.StartsWith("DrivewayCar_", StringComparison.Ordinal) ||
                        n.StartsWith("CurbParkedCar_", StringComparison.Ordinal) ||
                        n.StartsWith("LotVehicle_", StringComparison.Ordinal) ||
                        n.StartsWith("VignetteVeh_", StringComparison.Ordinal))
                    {
                        vehicleCount++;
                        UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
                        distinctVeh.Add(src != null ? src.name : n.Split('_')[0]);
                    }
                }
            }
        }

        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        int navMeshTriangles = tri.indices != null ? tri.indices.Length / 3 : 0;

        string json = string.Format(
            CultureInfo.InvariantCulture,
            "{{\n" +
            "  \"scene\": \"Map04_Klinik\",\n" +
            "  \"textureCount\": {0},\n" +
            "  \"editorTextureMemoryMB\": {1:F2},\n" +
            "  \"estimatedGpuVramMB\": {2:F2},\n" +
            "  \"totalRenderers\": {3},\n" +
            "  \"totalTriangles\": {4},\n" +
            "  \"poiCount\": {5},\n" +
            "  \"walkableArchetypeCount\": {6},\n" +
            "  \"fakeFillerCount\": {7},\n" +
            "  \"pavedZoneCount\": {8},\n" +
            "  \"vehicleCount\": {9},\n" +
            "  \"distinctVehicleTypes\": {10},\n" +
            "  \"vignetteCount\": {11},\n" +
            "  \"navMeshTriangles\": {12},\n" +
            "  \"navMeshWalkablePois\": {13},\n" +
            "  \"navMeshWalkableHouses\": {14},\n" +
            "  \"helipadCount\": {15},\n" +
            "  \"threeStoryPoiCount\": {16}\n" +
            "}}\n",
            uniqueTextures.Count,
            editorTexMb,
            estVramMb,
            totalRenderers,
            totalTriangles,
            poiCount,
            walkableArchetypeCount,
            fakeFillerCount,
            pavedZoneCount,
            vehicleCount,
            distinctVeh.Count,
            vignetteCount,
            navMeshTriangles,
            navMeshWalkablePois,
            navMeshWalkableHouses,
            helipadCount,
            threeStoryPoiCount);
        File.WriteAllText(Path.Combine(outDir, "telemetry_map04_v4.json"), json, Encoding.UTF8);

        AssetDatabase.Refresh();
        return $"Sector04 PipelineV4 Showcase (10 shots @ 1920x1080) + telemetry_map04_v4.json complete -> {outDir} | POIs={poiCount} (3G={threeStoryPoiCount}), WalkableHouses={walkableArchetypeCount}, FakeFillers={fakeFillerCount}, PavedZones={pavedZoneCount}, Helipads={helipadCount}, Vehicles={vehicleCount} ({distinctVeh.Count} types), Vignettes={vignetteCount}, NavMeshTris={navMeshTriangles}";
    }

    private static bool IsPipelineV4(Dictionary<string, object> world)
    {
        if (world != null && world.TryGetValue("worldDetails", out object wdObj) && wdObj is Dictionary<string, object> wd
            && wd.TryGetValue("pipelineVersion", out object pvObj) && pvObj != null)
        {
            return Int(pvObj) >= 4;
        }
        return false;
    }

    private static bool IsZeroFakeFillers(Dictionary<string, object> world)
    {
        if (world != null && world.TryGetValue("worldDetails", out object wdObj) && wdObj is Dictionary<string, object> wd
            && wd.TryGetValue("zeroFakeFillers", out object zfObj) && zfObj != null)
        {
            return Convert.ToBoolean(zfObj, CultureInfo.InvariantCulture);
        }
        return false;
    }

    private static string CaptureSectorShowcase(
        string scenePath,
        string outDirRel,
        string prefix,
        (string name, Vector2 xz, float heightAboveGround, Vector2 lookXz, float lookHeightAboveGround, bool night)[] shots,
        bool includeShowcaseWord = true)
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
            float prevSunInt = sun != null ? sun.intensity : 2.32f;
            Color prevSunCol = sun != null ? sun.color : ZseArtPalette.AutumnSunWarm;
            Quaternion prevSunRot = sun != null ? sun.transform.rotation : Quaternion.Euler(28f, 224f, 0f);
            float prevSunShadow = sun != null ? sun.shadowStrength : 0.70f;
            Color prevSky = RenderSettings.ambientSkyColor;
            Color prevEq = RenderSettings.ambientEquatorColor;
            Color prevGr = RenderSettings.ambientGroundColor;
            Color prevFog = RenderSettings.fogColor;
            float prevFogDens = RenderSettings.fogDensity;
            Material skyMat = RenderSettings.skybox;
            float prevSkyExp = (skyMat != null && skyMat.HasProperty("_Exposure")) ? skyMat.GetFloat("_Exposure") : 1.15f;
            Color prevSkyTint = (skyMat != null && skyMat.HasProperty("_Tint")) ? skyMat.GetColor("_Tint") : new Color(0.62f, 0.62f, 0.60f, 1f);

            var streetSpots = new List<(Light light, bool prevEnabled, float prevInt, float prevRange)>();
            foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l != null && l.name.StartsWith("StreetSpot_", StringComparison.Ordinal))
                {
                    streetSpots.Add((l, l.enabled, l.intensity, l.range));
                }
            }

            Light flash = camGo.AddComponent<Light>();
            flash.type = LightType.Spot;
            flash.color = ZseArtPalette.FlashlightBeamWarm;
            flash.intensity = 145f;
            flash.range = 42f;
            flash.spotAngle = 58f;
            flash.innerSpotAngle = 28f;
            flash.shadows = LightShadows.Soft;
            flash.enabled = false;

            try
            {
                foreach (var shot in shots)
                {
                    if (shot.night)
                    {
                        if (sun != null)
                        {
                            sun.color = ZseArtPalette.NightMoonKey;
                            sun.intensity = 0.72f;
                            sun.transform.rotation = Quaternion.Euler(44f, 212f, 0f);
                            sun.shadowStrength = 0.62f;
                        }
                        RenderSettings.ambientSkyColor = ZseArtPalette.NightSkyAmbient;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.NightEquatorAmbient;
                        RenderSettings.ambientGroundColor = ZseArtPalette.NightGroundAmbient;
                        RenderSettings.fogColor = ZseArtPalette.NightFogDeep;
                        RenderSettings.fogDensity = 0.018f;
                        if (skyMat != null)
                        {
                            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", 0.36f);
                            if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", new Color(0.28f, 0.40f, 0.58f, 1f));
                        }
                        foreach (var sp in streetSpots)
                        {
                            sp.light.enabled = true;
                            sp.light.intensity = 92f;
                            sp.light.range = 24f;
                        }
                        flash.enabled = true;
                    }
                    else
                    {
                        if (sun != null)
                        {
                            sun.color = prevSunCol;
                            sun.intensity = prevSunInt;
                            sun.transform.rotation = prevSunRot;
                            sun.shadowStrength = prevSunShadow;
                        }
                        RenderSettings.ambientSkyColor = ZseArtPalette.AutumnSkyAmbient;
                        RenderSettings.ambientEquatorColor = ZseArtPalette.AutumnEquatorAmbient;
                        RenderSettings.ambientGroundColor = ZseArtPalette.AutumnGroundAmbient;
                        RenderSettings.fogColor = ZseArtPalette.AutumnFogMist;
                        RenderSettings.fogDensity = 0.0038f; // Crisp overview visibility on 600m hilly showcase shots
                        if (skyMat != null)
                        {
                            if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", prevSkyExp);
                            if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", prevSkyTint);
                        }
                        foreach (var sp in streetSpots)
                        {
                            sp.light.enabled = false;
                        }
                        flash.enabled = false;
                    }
                    DynamicGI.UpdateEnvironment();

                    float baseY = terrain != null ? terrain.SampleHeight(new Vector3(shot.xz.x, 0f, shot.xz.y)) : 0f;
                    float lookY = terrain != null ? terrain.SampleHeight(new Vector3(shot.lookXz.x, 0f, shot.lookXz.y)) : 0f;
                    Vector3 pos = new Vector3(shot.xz.x, baseY + shot.heightAboveGround, shot.xz.y);
                    Vector3 lookAt = new Vector3(shot.lookXz.x, lookY + shot.lookHeightAboveGround, shot.lookXz.y);
                    string fileName = includeShowcaseWord ? $"{prefix}_showcase_{shot.name}.png" : $"{prefix}_{shot.name}.png";
                    RenderShot(cam, pos, lookAt, Path.Combine(outDir, fileName));
                }
            }
            finally
            {
                if (sun != null)
                {
                    sun.color = prevSunCol;
                    sun.intensity = prevSunInt;
                    sun.transform.rotation = prevSunRot;
                    sun.shadowStrength = prevSunShadow;
                }
                RenderSettings.ambientSkyColor = prevSky;
                RenderSettings.ambientEquatorColor = prevEq;
                RenderSettings.ambientGroundColor = prevGr;
                RenderSettings.fogColor = prevFog;
                RenderSettings.fogDensity = prevFogDens;
                if (skyMat != null)
                {
                    if (skyMat.HasProperty("_Exposure")) skyMat.SetFloat("_Exposure", prevSkyExp);
                    if (skyMat.HasProperty("_Tint")) skyMat.SetColor("_Tint", prevSkyTint);
                }
                foreach (var sp in streetSpots)
                {
                    sp.light.enabled = sp.prevEnabled;
                    sp.light.intensity = sp.prevInt;
                    sp.light.range = sp.prevRange;
                }
                DynamicGI.UpdateEnvironment();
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
            "NavMeshSurface", "Environment", "ExfilZones", "ExtractionZones", "Enemies", "StreetPatrolEnemies", "RaiderPatrolEnemies", "Loot", "LootContainers",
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

    /// <summary>
    /// Creates a brand-new, clean Raid scene strictly from ZSE Prefabs & assets (zero Greybox_Bootstrap dependency!).
    /// </summary>
    private static void CreateCleanRaidSceneFromPrefabs(string targetScenePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(targetScenePath));
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        EnsureRaidCoreSceneObjectsPresent();
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), targetScenePath);
        AssetDatabase.Refresh();
    }

    /// <summary>
    /// Ensures all required core Raid scene objects exist and are wired cleanly from Prefabs & project assets.
    /// </summary>
    public static void FixFirstPersonCamerasInRaidScenes()
    {
        string[] scenePaths = { Map01ScenePath, Map02ScenePath, Map03ScenePath, Map04ScenePath };
        var summary = new StringBuilder();

        foreach (string scenePath in scenePaths)
        {
            if (!File.Exists(scenePath))
            {
                if (scenePath == Map03ScenePath || scenePath == Map04ScenePath) continue;
                throw new FileNotFoundException($"Raid scene not found: {scenePath}");
            }

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            GameObject playerGo = GameObject.Find("PlayerRig");
            if (playerGo == null)
            {
                throw new InvalidOperationException($"{scenePath}: Missing PlayerRig.");
            }

            GameObject mainCamGo = GameObject.Find("Main Camera");
            if (mainCamGo == null)
            {
                throw new InvalidOperationException($"{scenePath}: Missing Main Camera.");
            }

            GameObject cmCamGo = GameObject.Find("CM_ThirdPersonCamera");
            cmCamGo = ConfigureFirstPersonCameraRig(playerGo, mainCamGo, cmCamGo);

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            if (coord != null)
            {
                var so = new SerializedObject(coord);
                SerializedProperty rigProp = so.FindProperty("_raidCameraRig");
                if (rigProp != null && rigProp.objectReferenceValue == null)
                {
                    rigProp.objectReferenceValue = cmCamGo;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(coord);
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            var cmCam = cmCamGo.GetComponent<CinemachineCamera>();
            var follow = cmCamGo.GetComponent<CinemachineFollow>();
            var composer = cmCamGo.GetComponent<CinemachineRotationComposer>();
            Transform camTarget = playerGo.transform.Find("CameraTarget");
            float distToTarget = camTarget != null ? Vector3.Distance(cmCamGo.transform.position, camTarget.position) : -1f;
            summary.AppendLine(
                $"{scenePath}: FollowOffset={follow.FollowOffset}, BindingMode={follow.TrackerSettings.BindingMode}, " +
                $"PosDamp={follow.TrackerSettings.PositionDamping}, RotDamp={follow.TrackerSettings.RotationDamping}, " +
                $"QuatDamp={follow.TrackerSettings.QuaternionDamping}, ComposerDamp={composer.Damping}, " +
                $"DeadZone={composer.Composition.DeadZone.Enabled}, HardLimits={composer.Composition.HardLimits.Enabled}, " +
                $"FOV={cmCam.Lens.FieldOfView}, NearClip={cmCam.Lens.NearClipPlane}, FarClip={cmCam.Lens.FarClipPlane}, " +
                $"DistToCameraTarget={distToTarget:F4}m");
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[WorldCompilerEditor] FixFirstPersonCamerasInRaidScenes OK:\n{summary}");
    }

    private static GameObject ConfigureFirstPersonCameraRig(GameObject playerGo, GameObject mainCamGo, GameObject cmCamGo)
    {
        const float fpFieldOfView = 68f;
        const float fpNearClipPlane = 0.08f;
        const float fpFarClipPlane = 650f;

        Camera mainCam = mainCamGo.GetComponent<Camera>() ?? mainCamGo.AddComponent<Camera>();
        mainCam.fieldOfView = fpFieldOfView;
        mainCam.nearClipPlane = fpNearClipPlane;
        mainCam.farClipPlane = fpFarClipPlane;
        EditorUtility.SetDirty(mainCam);

        CinemachineBrain cmBrain = mainCamGo.GetComponent<CinemachineBrain>() ?? mainCamGo.AddComponent<CinemachineBrain>();
        cmBrain.UpdateMethod = CinemachineBrain.UpdateMethods.LateUpdate;
        cmBrain.BlendUpdateMethod = CinemachineBrain.BrainUpdateMethods.LateUpdate;
        cmBrain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
        EditorUtility.SetDirty(cmBrain);

        if (cmCamGo == null)
        {
            cmCamGo = new GameObject("CM_ThirdPersonCamera");
        }

        CinemachineCamera cmCam = cmCamGo.GetComponent<CinemachineCamera>() ?? cmCamGo.AddComponent<CinemachineCamera>();
        CinemachineFollow follow = cmCamGo.GetComponent<CinemachineFollow>() ?? cmCamGo.AddComponent<CinemachineFollow>();
        CinemachineRotationComposer composer = cmCamGo.GetComponent<CinemachineRotationComposer>() ?? cmCamGo.AddComponent<CinemachineRotationComposer>();

        Transform camTarget = playerGo != null ? playerGo.transform.Find("CameraTarget") : null;
        Transform lookTarget = playerGo != null
            ? (playerGo.transform.Find("CameraTarget/AimLookTarget") ?? playerGo.transform.Find("AimLookTarget"))
            : null;

        if (camTarget != null)
        {
            cmCam.Target.TrackingTarget = camTarget;
        }

        cmCam.Target.CustomLookAtTarget = lookTarget != null;
        cmCam.Target.LookAtTarget = lookTarget;

        LensSettings lens = cmCam.Lens;
        lens.FieldOfView = fpFieldOfView;
        lens.NearClipPlane = fpNearClipPlane;
        lens.FarClipPlane = fpFarClipPlane;
        lens.Dutch = 0f;
        cmCam.Lens = lens;

        follow.FollowOffset = Vector3.zero;
        var tracker = follow.TrackerSettings;
        tracker.BindingMode = Unity.Cinemachine.TargetTracking.BindingMode.LockToTarget;
        tracker.PositionDamping = Vector3.zero;
        tracker.AngularDampingMode = Unity.Cinemachine.TargetTracking.AngularDampingMode.Quaternion;
        tracker.RotationDamping = Vector3.zero;
        tracker.QuaternionDamping = 0f;
        follow.TrackerSettings = tracker;

        composer.Damping = Vector2.zero;
        composer.TargetOffset = Vector3.zero;
        composer.CenterOnActivate = true;
        ScreenComposerSettings composition = composer.Composition;
        composition.ScreenPosition = Vector2.zero;
        composition.DeadZone.Enabled = false;
        composition.DeadZone.Size = Vector2.zero;
        composition.HardLimits.Enabled = false;
        composition.HardLimits.Size = Vector2.zero;
        composition.HardLimits.Offset = Vector2.zero;
        composer.Composition = composition;
        composer.Lookahead.Enabled = false;

        if (camTarget != null)
        {
            cmCamGo.transform.SetPositionAndRotation(camTarget.position, camTarget.rotation);
            mainCamGo.transform.SetPositionAndRotation(camTarget.position, camTarget.rotation);
        }

        cmCam.PreviousStateIsValid = false;
        EditorUtility.SetDirty(cmCam);
        EditorUtility.SetDirty(follow);
        EditorUtility.SetDirty(composer);
        return cmCamGo;
    }

    private static void EnsureRaidCoreSceneObjectsPresent()
    {
        // 1. Directional SunLight
        GameObject sunGo = GameObject.Find("SunLight");
        if (sunGo == null)
        {
            sunGo = new GameObject("SunLight");
            sunGo.AddComponent<Light>();
            sunGo.AddComponent<UniversalAdditionalLightData>();
        }
        sunGo.transform.rotation = Quaternion.Euler(28f, 224f, 0f);
        Light sun = sunGo.GetComponent<Light>();
        if (sun != null)
        {
            sun.type = LightType.Directional;
            sun.color = ZseArtPalette.AutumnSunWarm;
            sun.intensity = 2.32f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.70f;
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ZseArtPalette.AutumnSkyAmbient;
        RenderSettings.ambientEquatorColor = ZseArtPalette.AutumnEquatorAmbient;
        RenderSettings.ambientGroundColor = ZseArtPalette.AutumnGroundAmbient;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        RenderSettings.reflectionIntensity = 1.0f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = ZseArtPalette.AutumnFogMist;
        RenderSettings.fogDensity = 0.0048f;

        // 2. Global Volume
        GameObject volGo = GameObject.Find("GlobalVolume");
        if (volGo == null)
        {
            volGo = new GameObject("GlobalVolume");
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/Settings/BootstrapVolumeProfile.asset");
        }

        // 3. PlayerRig Prefab
        GameObject playerGo = GameObject.Find("PlayerRig");
        if (playerGo == null)
        {
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Player/PlayerRig.prefab");
            if (playerPrefab == null) throw new Exception($"Missing prefab: {PrefabRoot}/Player/PlayerRig.prefab");
            playerGo = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerGo.name = "PlayerRig";
        }

        // 4. Main Camera + Cinemachine (unconditionally enforce First-Person zero-offset alignment)
        GameObject mainCamGo = GameObject.Find("Main Camera");
        if (mainCamGo == null)
        {
            mainCamGo = new GameObject("Main Camera") { tag = "MainCamera" };
            mainCamGo.AddComponent<Camera>();
            mainCamGo.AddComponent<AudioListener>();
            var urpCam = mainCamGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            mainCamGo.AddComponent<CinemachineBrain>();
        }

        GameObject cmCamGo = GameObject.Find("CM_ThirdPersonCamera");
        cmCamGo = ConfigureFirstPersonCameraRig(playerGo, mainCamGo, cmCamGo);

        // 5. NetworkManager
        GameObject netGo = GameObject.Find("NetworkManager");
        if (netGo == null)
        {
            netGo = new GameObject("NetworkManager");
            var nm = netGo.AddComponent<NetworkManager>();
            var utp = netGo.AddComponent<UnityTransport>();
            nm.NetworkConfig.NetworkTransport = utp;
        }

        // 6. RaidInventoryOverlay
        GameObject invGo = GameObject.Find("RaidInventoryOverlay");
        if (invGo == null)
        {
            invGo = new GameObject("RaidInventoryOverlay");
            PanelRenderer pr = invGo.AddComponent<PanelRenderer>();
            var soPr = new SerializedObject(pr);
            soPr.FindProperty("m_PanelSettings").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset");
            soPr.FindProperty("sourceAsset").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/HUD/RaidInventoryOverlay.uxml");
            soPr.ApplyModifiedPropertiesWithoutUndo();

            RaidInventoryOverlayController invCtrl = invGo.AddComponent<RaidInventoryOverlayController>();
            var soInv = new SerializedObject(invCtrl);
            AssignAssetRef(soInv, "_iconCrowbar", "Assets/_Project/Art/UI/T_UI_Icon_Crowbar.png");
            AssignAssetRef(soInv, "_iconPistol", "Assets/_Project/Art/UI/T_UI_Icon_Pistol.png");
            AssignAssetRef(soInv, "_iconAmmo", "Assets/_Project/Art/UI/T_UI_Icon_Ammo.png");
            AssignAssetRef(soInv, "_iconAntidote", "Assets/_Project/Art/UI/T_UI_Icon_Antidote.png");
            AssignAssetRef(soInv, "_iconMedkit", "Assets/_Project/Art/UI/T_UI_Icon_Medkit.png");
            AssignAssetRef(soInv, "_iconBandage", "Assets/_Project/Art/UI/T_UI_Icon_Bandage.png");
            AssignAssetRef(soInv, "_iconFood", "Assets/_Project/Art/UI/T_UI_Icon_Food.png");
            AssignAssetRef(soInv, "_iconWater", "Assets/_Project/Art/UI/T_UI_Icon_Water.png");
            AssignAssetRef(soInv, "_iconScrap", "Assets/_Project/Art/UI/T_UI_Icon_Scrap.png");
            AssignAssetRef(soInv, "_iconVehicleParts", "Assets/_Project/Art/UI/T_UI_Icon_VehicleParts.png");
            AssignAssetRef(soInv, "_iconMedSupplies", "Assets/_Project/Art/UI/T_UI_Icon_MedSupplies.png");
            soInv.ApplyModifiedPropertiesWithoutUndo();
        }

        // 6b. OptionsModalUI (Shared In-Raid [Esc] Pause & Options modal)
        GameObject optGo = GameObject.Find("OptionsModalUI");
        if (optGo == null)
        {
            optGo = new GameObject("OptionsModalUI");
            PanelRenderer optPr = optGo.AddComponent<PanelRenderer>();
            var soOptPr = new SerializedObject(optPr);
            soOptPr.FindProperty("m_PanelSettings").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset");
            soOptPr.FindProperty("sourceAsset").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Project/UI/Shared/OptionsModal.uxml");
            soOptPr.FindProperty("m_SortingOrder").intValue = 40;
            soOptPr.ApplyModifiedPropertiesWithoutUndo();

            optGo.AddComponent<OptionsModalController>();
        }

        // 7. RaidCoreSystems Prefab + Scene wiring
        GameObject coreGo = GameObject.Find("RaidCoreSystems");
        if (coreGo == null)
        {
            GameObject corePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Core/RaidCoreSystems.prefab");
            if (corePrefab == null) throw new Exception($"Missing prefab: {PrefabRoot}/Core/RaidCoreSystems.prefab");
            coreGo = (GameObject)PrefabUtility.InstantiatePrefab(corePrefab);
            coreGo.name = "RaidCoreSystems";

            RaidGameCoordinator coord = coreGo.GetComponent<RaidGameCoordinator>();
            if (coord != null)
            {
                var so = new SerializedObject(coord);
                so.FindProperty("_inventoryOverlay").objectReferenceValue = invGo.GetComponent<RaidInventoryOverlayController>();
                so.FindProperty("_optionsModal").objectReferenceValue = optGo.GetComponent<OptionsModalController>();
                so.FindProperty("_playerController").objectReferenceValue = playerGo.GetComponent<ThirdPersonCapsuleController>();
                so.FindProperty("_combatBridge").objectReferenceValue = playerGo.GetComponent<PlayerCombatBridge>();
                so.FindProperty("_raidCameraRig").objectReferenceValue = cmCamGo;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            SuburbAtmosphereController atmo = coreGo.GetComponent<SuburbAtmosphereController>();
            if (atmo != null)
            {
                var so = new SerializedObject(atmo);
                so.FindProperty("_sunLight").objectReferenceValue = sunGo.GetComponent<Light>();
                so.FindProperty("_globalVolume").objectReferenceValue = volGo.GetComponent<Volume>();
                Transform flashT = playerGo.transform.Find("CameraTarget/PlayerFlashlight");
                if (flashT == null)
                {
                    foreach (Light l in playerGo.GetComponentsInChildren<Light>(true))
                    {
                        if (l.name == "PlayerFlashlight") { flashT = l.transform; break; }
                    }
                }
                if (flashT != null) so.FindProperty("_playerFlashlight").objectReferenceValue = flashT.GetComponent<Light>();
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }

    private static void AssignAssetRef(SerializedObject so, string propName, string assetPath)
    {
        SerializedProperty prop = so.FindProperty(propName);
        if (prop != null)
        {
            prop.objectReferenceValue = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath);
        }
    }

    // -------------------------------------------------------------------------
    // Real FBX Model Local Bounds & 2D-OBB Computation Helpers
    // -------------------------------------------------------------------------

    private static Bounds GetModelLocalBounds(string fbxPath, Dictionary<string, Bounds> cache)
    {
        if (cache.TryGetValue(fbxPath, out Bounds cached))
        {
            return cached;
        }

        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (asset == null)
        {
            throw new Exception($"Missing modular FBX asset for bounds query: {fbxPath}");
        }

        Bounds b = new Bounds(Vector3.zero, Vector3.one);
        bool has = false;
        Matrix4x4 rootInv = asset.transform.worldToLocalMatrix;
        foreach (MeshFilter mf in asset.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 toRoot = rootInv * mf.transform.localToWorldMatrix;
            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = toRoot.MultiplyPoint3x4(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z));
                        if (!has) { b = new Bounds(pt, Vector3.zero); has = true; }
                        else b.Encapsulate(pt);
                    }
                }
            }
        }

        cache[fbxPath] = b;
        return b;
    }

    /// <summary>
    /// Computes ground-level local XZ bounds (vertices with localY &lt;= maxLocalY) so house foundation
    /// plinths align flush with ground-floor walls &amp; porch posts rather than protruding under roof eaves.
    /// </summary>
    private static Bounds GetModelGroundBounds(string fbxPath, Dictionary<string, Bounds> cache, float maxLocalY = 1.6f)
    {
        if (cache.TryGetValue(fbxPath, out Bounds cached))
        {
            return cached;
        }

        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (asset == null)
        {
            throw new Exception($"Missing FBX asset for ground bounds query: {fbxPath}");
        }

        Bounds b = new Bounds(Vector3.zero, Vector3.one);
        bool has = false;
        Matrix4x4 rootInv = asset.transform.worldToLocalMatrix;
        foreach (MeshFilter mf in asset.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 toRoot = rootInv * mf.transform.localToWorldMatrix;
            Vector3[] verts = mf.sharedMesh.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 pt = toRoot.MultiplyPoint3x4(verts[i]);
                if (pt.y <= maxLocalY)
                {
                    if (!has) { b = new Bounds(pt, Vector3.zero); has = true; }
                    else b.Encapsulate(pt);
                }
            }
        }

        if (!has)
        {
            b = GetModelLocalBounds(fbxPath, new Dictionary<string, Bounds>(StringComparer.OrdinalIgnoreCase));
        }

        cache[fbxPath] = b;
        return b;
    }

    /// <summary>
    /// Automatically compensates models whose length axis is local X instead of local Z (e.g. Prop_AbandonedCar.fbx).
    /// </summary>
    private static float GetVehicleYawCorrection(Bounds localBounds)
    {
        return localBounds.size.x > localBounds.size.z ? 90f : 0f;
    }

    /// <summary>
    /// Computes the horizontal local unit direction of a street lamp's overhanging arm &amp; head (localY &gt; 5.0m)
    /// directly from mesh vertices so orientation is 100% immune to FBX export axis conventions.
    /// </summary>
    private static Vector3 GetStreetLampLocalArmDirection(string fbxPath)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (asset == null)
        {
            throw new Exception($"Missing street lamp FBX asset: {fbxPath}");
        }

        Vector3 sum = Vector3.zero;
        int count = 0;
        Matrix4x4 rootInv = asset.transform.worldToLocalMatrix;
        foreach (MeshFilter mf in asset.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 toRoot = rootInv * mf.transform.localToWorldMatrix;
            Vector3[] verts = mf.sharedMesh.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 pt = toRoot.MultiplyPoint3x4(verts[i]);
                if (pt.y > 5.0f)
                {
                    sum += pt;
                    count++;
                }
            }
        }

        if (count > 0)
        {
            Vector3 avg = sum / count;
            Vector3 horiz = new Vector3(avg.x, 0f, avg.z);
            if (horiz.sqrMagnitude > 1e-4f)
            {
                return horiz.normalized;
            }
        }

        return Vector3.left;
    }

    private static WorldObb2D ComputeCandidateObb(Vector3 pos, Quaternion rot, Vector3 scale, Bounds localBounds)
    {
        Vector3 right3 = rot * Vector3.right;
        Vector2 axX = new Vector2(right3.x, right3.z);
        if (axX.sqrMagnitude < 1e-6f)
        {
            Vector3 fwd3 = rot * Vector3.forward;
            axX = new Vector2(fwd3.z, -fwd3.x);
        }
        axX.Normalize();
        Vector2 axZ = new Vector2(-axX.y, axX.x);

        Matrix4x4 trs = Matrix4x4.TRS(pos, rot, scale);
        Vector3 c = localBounds.center;
        Vector3 e = localBounds.extents;

        float minU = float.MaxValue, maxU = float.MinValue;
        float minV = float.MaxValue, maxV = float.MinValue;
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sy = -1; sy <= 1; sy += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 w = trs.MultiplyPoint3x4(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z));
                    float u = w.x * axX.x + w.z * axX.y;
                    float v = w.x * axZ.x + w.z * axZ.y;
                    if (u < minU) minU = u;
                    if (u > maxU) maxU = u;
                    if (v < minV) minV = v;
                    if (v > maxV) maxV = v;
                }
            }
        }

        float midU = 0.5f * (minU + maxU);
        float midV = 0.5f * (minV + maxV);
        float cx = midU * axX.x + midV * axZ.x;
        float cz = midU * axX.y + midV * axZ.y;
        return new WorldObb2D(cx, cz, 0.5f * (maxU - minU), 0.5f * (maxV - minV), axX.x, axX.y);
    }

    private static bool IsElevatedSkybridgeTransform(Transform t, Transform root)
    {
        Transform cur = t;
        while (cur != null && cur != root)
        {
            if (cur.name.IndexOf("Skybridge", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            cur = cur.parent;
        }
        return false;
    }

    private static WorldObb2D ComputeCompiledBuildingObb(GameObject buildingRoot)
    {
        Vector3 right3 = buildingRoot.transform.right;
        Vector2 axX = new Vector2(right3.x, right3.z);
        if (axX.sqrMagnitude < 1e-6f) axX = Vector2.right;
        axX.Normalize();
        Vector2 axZ = new Vector2(-axX.y, axX.x);

        float rootY = buildingRoot.transform.position.y;
        float minU = float.MaxValue, maxU = float.MinValue;
        float minV = float.MaxValue, maxV = float.MinValue;
        bool any = false;
        foreach (MeshRenderer mr in buildingRoot.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (mr == null) continue;
            // Exclude elevated Skybridge overhangs (Y = 3.55..6.95m spanning 46m over campus road) from ground-footprint OBB
            if (IsElevatedSkybridgeTransform(mr.transform, buildingRoot.transform)) continue;
            if (mr.bounds.min.y >= rootY + 2.8f) continue;
            Bounds b = mr.bounds;
            Vector3 c = b.center;
            Vector3 e = b.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float wx = c.x + sx * e.x;
                    float wz = c.z + sz * e.z;
                    float u = wx * axX.x + wz * axX.y;
                    float v = wx * axZ.x + wz * axZ.y;
                    if (u < minU) minU = u;
                    if (u > maxU) maxU = u;
                    if (v < minV) minV = v;
                    if (v > maxV) maxV = v;
                    any = true;
                }
            }
        }

        if (!any)
        {
            Vector3 p = buildingRoot.transform.position;
            return WorldObb2D.FromAxisAligned(p.x, p.z, 6f, 6f);
        }

        float midU = 0.5f * (minU + maxU);
        float midV = 0.5f * (minV + maxV);
        return new WorldObb2D(
            midU * axX.x + midV * axZ.x,
            midU * axX.y + midV * axZ.y,
            0.5f * (maxU - minU),
            0.5f * (maxV - minV),
            axX.x,
            axX.y);
    }

    private static void SampleObbCornerHeights(
        Terrain terrain,
        in WorldObb2D obb,
        out float minY,
        out float maxY,
        out float avgY)
    {
        minY = float.MaxValue;
        maxY = float.MinValue;
        float sum = 0f;
        for (int i = 0; i < 4; i++)
        {
            obb.GetCorner(i, out float x, out float z);
            float h = terrain.SampleHeight(new Vector3(x, 0f, z));
            if (h < minY) minY = h;
            if (h > maxY) maxY = h;
            sum += h;
        }
        float centerH = terrain.SampleHeight(new Vector3(obb.CenterX, 0f, obb.CenterZ));
        if (centerH < minY) minY = centerH;
        if (centerH > maxY) maxY = centerH;
        avgY = (sum + centerH) * 0.2f;
    }

    /// <summary>
    /// Samples all 4 OBB corners, all 4 edge midpoints, and center (9 points total) so
    /// parcel &amp; infill houses never sink into hillside terrain (BUG-020).
    /// </summary>
    private static void SampleObbFootprintMinMaxHeights(
        Terrain terrain,
        in WorldObb2D obb,
        out float minY,
        out float maxY,
        out float avgY)
    {
        minY = float.MaxValue;
        maxY = float.MinValue;
        float sum = 0f;
        int n = 0;

        Vector2[] corners = new Vector2[4];
        for (int i = 0; i < 4; i++)
        {
            obb.GetCorner(i, out float cx, out float cz);
            corners[i] = new Vector2(cx, cz);
            float h = terrain.SampleHeight(new Vector3(cx, 0f, cz));
            if (h < minY) minY = h;
            if (h > maxY) maxY = h;
            sum += h;
            n++;
        }

        // Edge midpoints: (0-1), (1-3), (3-2), (2-0) from WorldObb2D.GetCorner layout
        int[,] edgePairs = { { 0, 1 }, { 1, 3 }, { 3, 2 }, { 2, 0 } };
        for (int e = 0; e < 4; e++)
        {
            Vector2 mid = 0.5f * (corners[edgePairs[e, 0]] + corners[edgePairs[e, 1]]);
            float h = terrain.SampleHeight(new Vector3(mid.x, 0f, mid.y));
            if (h < minY) minY = h;
            if (h > maxY) maxY = h;
            sum += h;
            n++;
        }

        float centerH = terrain.SampleHeight(new Vector3(obb.CenterX, 0f, obb.CenterZ));
        if (centerH < minY) minY = centerH;
        if (centerH > maxY) maxY = centerH;
        sum += centerH;
        n++;

        avgY = sum / n;
    }

    private struct BuildingAccessSpec
    {
        public Vector2[] FrontDoors;
        public (Vector2 LocalPos, float Width)[] GarageDoors;
        public bool IsWideGarageForecourt;
    }

    /// <summary>
    /// Exact local Unity XZ coordinates of front doors and integrated garage doors for all 12 Pipeline v3
    /// building archetypes (Blender (bx, by) -> Unity (-bx, -by), street front = local +Z).
    /// Drives BUG-027 (mandatory unblocked garage driveways) and BUG-014 (paved front-door walkways).
    /// </summary>
    private static BuildingAccessSpec GetBuildingAccessMetadata(string fbxPath)
    {
        string fn = Path.GetFileNameWithoutExtension(fbxPath) ?? string.Empty;
        switch (fn)
        {
            case "Env_Suburb_Bungalow_70s":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(-0.85f, 1.60f) },
                    GarageDoors = new[] { (new Vector2(-3.95f, 4.22f), 2.75f) },
                    IsWideGarageForecourt = false,
                };
            case "Env_Suburb_GarageRow":
                return new BuildingAccessSpec
                {
                    FrontDoors = Array.Empty<Vector2>(),
                    GarageDoors = new[]
                    {
                        (new Vector2(3.45f, 3.10f), 2.62f),
                        (new Vector2(0.00f, 3.10f), 2.62f),
                        (new Vector2(-3.45f, 3.10f), 2.62f),
                    },
                    IsWideGarageForecourt = true,
                };
            case "Env_Commercial_WorkshopHall":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(-3.40f, 4.90f) },
                    GarageDoors = new[] { (new Vector2(2.40f, 4.90f), 3.82f) },
                    IsWideGarageForecourt = false,
                };
            case "Env_Rural_BarnOrUtility":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(-3.10f, 3.70f) },
                    GarageDoors = new[] { (new Vector2(0.80f, 3.70f), 3.25f) },
                    IsWideGarageForecourt = false,
                };
            case "Env_Suburb_EFH_Gable50s":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(1.60f, 4.30f) },
                    GarageDoors = Array.Empty<(Vector2, float)>(),
                };
            case "Env_Suburb_SemiDetached_HipRoof":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(1.45f, 4.50f), new Vector2(-1.45f, 4.50f) },
                    GarageDoors = Array.Empty<(Vector2, float)>(),
                };
            case "Env_Suburb_EFH_HalfHip_Bay":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(2.30f, 3.80f) },
                    GarageDoors = Array.Empty<(Vector2, float)>(),
                };
            case "Env_Suburb_MultiFamily_3F":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(0.00f, 5.00f) },
                    GarageDoors = Array.Empty<(Vector2, float)>(),
                };
            case "Env_Suburb_Modern_ShedRoof":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(-2.80f, 2.20f) },
                    GarageDoors = Array.Empty<(Vector2, float)>(),
                };
            case "Env_Altstadt_Townhouse_Steep":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(2.60f, 5.10f) },
                    GarageDoors = Array.Empty<(Vector2, float)>(),
                };
            case "Env_Altstadt_HalfTimber":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(1.80f, 4.50f) },
                    GarageDoors = Array.Empty<(Vector2, float)>(),
                };
            case "Env_Altstadt_CornerShop":
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(4.15f, 4.15f) },
                    GarageDoors = Array.Empty<(Vector2, float)>(),
                };
            default:
                return new BuildingAccessSpec
                {
                    FrontDoors = new[] { new Vector2(0.0f, 3.5f) },
                    GarageDoors = Array.Empty<(Vector2, float)>(),
                };
        }
    }

    private static Vector2 TransformLocalXZ(Vector2 rootXZ, Quaternion rot, Vector3 scale, Vector2 localXZ)
    {
        Vector3 w = new Vector3(rootXZ.x, 0f, rootXZ.y) + rot * Vector3.Scale(new Vector3(localXZ.x, 0f, localXZ.y), scale);
        return new Vector2(w.x, w.z);
    }

    private static Quaternion AlignObbToFourCornerTerrain(
        Terrain terrain,
        in WorldObb2D obb,
        float yawDeg,
        float maxTiltDeg)
    {
        // Corner indices from WorldObb2D.GetCorner: 0=(-X,-Z), 1=(+X,-Z), 2=(-X,+Z), 3=(+X,+Z)
        obb.GetCorner(0, out float x0, out float z0);
        obb.GetCorner(1, out float x1, out float z1);
        obb.GetCorner(2, out float x2, out float z2);
        obb.GetCorner(3, out float x3, out float z3);

        Vector3 p0 = new Vector3(x0, terrain.SampleHeight(new Vector3(x0, 0f, z0)), z0);
        Vector3 p1 = new Vector3(x1, terrain.SampleHeight(new Vector3(x1, 0f, z1)), z1);
        Vector3 p2 = new Vector3(x2, terrain.SampleHeight(new Vector3(x2, 0f, z2)), z2);
        Vector3 p3 = new Vector3(x3, terrain.SampleHeight(new Vector3(x3, 0f, z3)), z3);

        Vector3 rightEdge = ((p1 - p0) + (p3 - p2)) * 0.5f;
        Vector3 fwdEdge = ((p2 - p0) + (p3 - p1)) * 0.5f;
        Vector3 normal = Vector3.Cross(fwdEdge, rightEdge);
        if (normal.y < 0f) normal = -normal;
        if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
        normal.Normalize();

        Quaternion tilt = Quaternion.FromToRotation(Vector3.up, normal);
        tilt.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > maxTiltDeg) tilt = Quaternion.AngleAxis(maxTiltDeg, axis);
        return tilt * Quaternion.Euler(0f, yawDeg, 0f);
    }

    private static Terrain BuildSectorTerrain(
        Transform envParent,
        string sectorDirRel,
        string sectorId,
        Dictionary<string, object> world,
        TerrainLayer[] layers,
        Dictionary<string, Material> mats,
        bool isPipelineV4 = false)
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

        // Apply RGBA splatmap (1024x1024 alphamap for razor-sharp surface edges under 3D meshes!)
        const int alphaRes = 1024;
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
            ApplyVectorExact1024RoadSplatPass(alpha, alphaRes, worldSize, ParseRoadPolylines(world), isPipelineV4);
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

    private static void ApplyVectorExact1024RoadSplatPass(
        float[,,] alpha,
        int alphaRes,
        float worldSize,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        bool isPipelineV4 = false)
    {
        if (roads == null || roads.Count == 0) return;

        // Pass 1: Clear blurred 513-upsampled concrete inside carriageway/curb bands & paint crisp native-1024 sidewalks
        foreach (var rd in roads)
        {
            if (rd.kind != "main_road" && rd.kind != "side_street") continue;
            float halfW = rd.width * 0.5f;
            float swW = rd.kind == "main_road" ? 2.4f : 1.8f;
            float outerPad = halfW + swW + (isPipelineV4 ? 2.0f : 1.0f);
            float swIn = isPipelineV4 ? (halfW + 0.42f) : (halfW + 0.26f);
            float swOut = isPipelineV4 ? (halfW + swW - 0.18f) : (halfW + swW + 0.16f);

            for (int si = 0; si < rd.pts.Count - 1; si++)
            {
                Vector2 a = rd.pts[si];
                Vector2 b = rd.pts[si + 1];
                int ix0 = Mathf.Clamp(Mathf.FloorToInt(((Mathf.Min(a.x, b.x) - outerPad) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int ix1 = Mathf.Clamp(Mathf.CeilToInt(((Mathf.Max(a.x, b.x) + outerPad) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int iz0 = Mathf.Clamp(Mathf.FloorToInt(((Mathf.Min(a.y, b.y) - outerPad) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int iz1 = Mathf.Clamp(Mathf.CeilToInt(((Mathf.Max(a.y, b.y) + outerPad) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);

                for (int iz = iz0; iz <= iz1; iz++)
                {
                    float wz = (iz / (float)(alphaRes - 1)) * worldSize;
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        float wx = (ix / (float)(alphaRes - 1)) * worldSize;
                        float d = DistToSegment2D(new Vector2(wx, wz), a, b);
                        if (d > outerPad) continue;

                        if (d <= (isPipelineV4 ? swIn - 0.02f : halfW + 0.24f))
                        {
                            // Strip blurred concrete under curb/road edge (actual carriageway stamped cleanly in Pass 2/3)
                            float prevC = alpha[iz, ix, 2];
                            if (prevC > 0f)
                            {
                                alpha[iz, ix, 2] = 0f;
                                alpha[iz, ix, 1] = Mathf.Clamp01(alpha[iz, ix, 1] + prevC);
                            }
                        }
                        else if (d >= swIn && d <= swOut)
                        {
                            // Keep concrete splat strictly underneath the 3D sidewalk slab (negative inset on v4 -> zero lawn bleed!)
                            float tIn = Mathf.Clamp01((d - swIn) / 0.16f);
                            float tOut = 1f - Mathf.Clamp01((d - (swOut - 0.16f)) / 0.16f);
                            float swMask = (tIn * tIn * (3f - 2f * tIn)) * (tOut * tOut * (3f - 2f * tOut));
                            float targetC = isPipelineV4 ? (swMask * 0.92f) : Mathf.Max(alpha[iz, ix, 2], swMask * 0.94f);
                            float rem = 1f - targetC;
                            float other = alpha[iz, ix, 0] + alpha[iz, ix, 1] + alpha[iz, ix, 3];
                            if (other > 0.0001f)
                            {
                                float s = rem / other;
                                alpha[iz, ix, 0] *= s;
                                alpha[iz, ix, 1] *= s;
                                alpha[iz, ix, 3] *= s;
                            }
                            else
                            {
                                alpha[iz, ix, 0] = 0f;
                                alpha[iz, ix, 1] = rem;
                                alpha[iz, ix, 3] = 0f;
                            }
                            alpha[iz, ix, 2] = targetC;
                        }
                        else if (d > swOut && d <= outerPad)
                        {
                            // Clean out blurry upsampled concrete bleeding beyond LawnEdging_AllRoads_3D (BUG-016!)
                            float prevC = alpha[iz, ix, 2];
                            if (prevC > 0f)
                            {
                                alpha[iz, ix, 2] = 0f;
                                alpha[iz, ix, 1] = Mathf.Clamp01(alpha[iz, ix, 1] + prevC);
                            }
                        }
                    }
                }
            }
        }

        // Pass 2: Stamp razor-sharp pure asphalt carriageways (incl. asphalt parking-lot entrances; zero concrete bleed!)
        foreach (var rd in roads)
        {
            if ((rd.kind != "main_road" && rd.kind != "side_street" && rd.kind != "alley") || !string.Equals(rd.surface, "asphalt", StringComparison.OrdinalIgnoreCase))
                continue;
            float halfW = rd.width * 0.5f;
            float stampW = halfW + 0.14f;

            for (int si = 0; si < rd.pts.Count - 1; si++)
            {
                Vector2 a = rd.pts[si];
                Vector2 b = rd.pts[si + 1];
                int ix0 = Mathf.Clamp(Mathf.FloorToInt(((Mathf.Min(a.x, b.x) - stampW - 0.6f) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int ix1 = Mathf.Clamp(Mathf.CeilToInt(((Mathf.Max(a.x, b.x) + stampW + 0.6f) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int iz0 = Mathf.Clamp(Mathf.FloorToInt(((Mathf.Min(a.y, b.y) - stampW - 0.6f) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int iz1 = Mathf.Clamp(Mathf.CeilToInt(((Mathf.Max(a.y, b.y) + stampW + 0.6f) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);

                for (int iz = iz0; iz <= iz1; iz++)
                {
                    float wz = (iz / (float)(alphaRes - 1)) * worldSize;
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        float wx = (ix / (float)(alphaRes - 1)) * worldSize;
                        float d = DistToSegment2D(new Vector2(wx, wz), a, b);
                        if (d <= stampW)
                        {
                            alpha[iz, ix, 0] = 1f;
                            alpha[iz, ix, 1] = 0f;
                            alpha[iz, ix, 2] = 0f;
                            alpha[iz, ix, 3] = 0f;
                        }
                    }
                }
            }
        }

        // Pass 3: Stamp cobble roads, alleys & cobblestone plazas cleanly on top at junctions
        foreach (var rd in roads)
        {
            bool isCobbleRoad = (rd.kind == "main_road" || rd.kind == "side_street") &&
                                (string.Equals(rd.surface, "cobble", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(rd.surface, "concrete", StringComparison.OrdinalIgnoreCase));
            bool isAlleyOrPlaza = (rd.kind == "alley" && !string.Equals(rd.surface, "asphalt", StringComparison.OrdinalIgnoreCase)) || rd.kind == "plaza";
            if (!isCobbleRoad && !isAlleyOrPlaza) continue;

            float stampW = rd.width * 0.5f + 0.08f;
            for (int si = 0; si < rd.pts.Count - 1; si++)
            {
                Vector2 a = rd.pts[si];
                Vector2 b = rd.pts[si + 1];
                int ix0 = Mathf.Clamp(Mathf.FloorToInt(((Mathf.Min(a.x, b.x) - stampW - 0.6f) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int ix1 = Mathf.Clamp(Mathf.CeilToInt(((Mathf.Max(a.x, b.x) + stampW + 0.6f) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int iz0 = Mathf.Clamp(Mathf.FloorToInt(((Mathf.Min(a.y, b.y) - stampW - 0.6f) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int iz1 = Mathf.Clamp(Mathf.CeilToInt(((Mathf.Max(a.y, b.y) + stampW + 0.6f) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);

                for (int iz = iz0; iz <= iz1; iz++)
                {
                    float wz = (iz / (float)(alphaRes - 1)) * worldSize;
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        float wx = (ix / (float)(alphaRes - 1)) * worldSize;
                        float d = DistToSegment2D(new Vector2(wx, wz), a, b);
                        if (d <= stampW)
                        {
                            alpha[iz, ix, 0] = 0f;
                            alpha[iz, ix, 1] = 0.04f;
                            alpha[iz, ix, 2] = 0.96f;
                            alpha[iz, ix, 3] = 0f;
                        }
                    }
                }
            }
        }
    }

    private static (int modules, int lootCrates, Light primaryBeacon, GameObject buildingRoot) CompileBuilding(
        Transform parent,
        Dictionary<string, object> data,
        Dictionary<string, Material> mats,
        int enemyIdBase,
        bool isMainPoi,
        Terrain terrain,
        ref int medCrateOrdinal,
        ref int techVehicleOrdinal,
        ref int techHighValueOrdinal,
        ref int techStandardOrdinal,
        ref int supplyCrateOrdinal,
        bool isPipelineV4 = false,
        List<(string kind, string surface, float width, List<Vector2> pts)> roadPolylines = null,
        bool isResidentialArchetype = false,
        string overrideRootName = null,
        string overridePaletteId = null,
        string overrideDamageLevel = null,
        int overrideClutterSeed = 0,
        bool skipEnemySpawnZone = false,
        int overrideMinEnemies = -1,
        int overrideMaxEnemies = -1,
        List<V4TerraceCandidate> outTerraceCandidates = null,
        List<Vector2> outExteriorDoors = null)
    {
        string buildingId = Str(data["buildingId"]);
        var placement = (Dictionary<string, object>)data["worldPlacement"];
        float centerX = Num(placement["centerX"]);
        float centerZ = Num(placement["centerZ"]);
        float rotY = placement.TryGetValue("rotationY", out object rObj) ? Num(rObj) : 0f;

        float cs = Num(data["gridCellSizeMeters"]);
        float fh = Num(data["floorHeightMeters"]);
        int gw = Int(data["gridWidth"]);
        int gd = Int(data["gridDepth"]);

        float minFootprintY = 0f;
        float maxFootprintY = 0f;
        if (terrain != null)
        {
            if (isPipelineV4)
            {
                WorldObb2D fpObb = WorldObb2D.FromCenterExtentsYaw(centerX, centerZ, gw * cs * 0.5f, gd * cs * 0.5f, rotY);
                SampleObbFootprintMinMaxHeights(terrain, in fpObb, out minFootprintY, out maxFootprintY, out _);
            }
            else
            {
                minFootprintY = maxFootprintY = terrain.SampleHeight(new Vector3(centerX, 0f, centerZ));
            }
        }
        else
        {
            minFootprintY = maxFootprintY = Num(placement["baseY"]);
        }
        float baseY = maxFootprintY;

        var style = (Dictionary<string, object>)data["style"];
        string groundMatName = Str(style["groundExteriorMaterial"]);
        string upperMatName = Str(style["upperExteriorMaterial"]);
        string roofStyle = Str(style["roofStyle"]);
        string roofMatName = style.TryGetValue("roofMaterial", out object rmObj) && rmObj != null ? Str(rmObj) : string.Empty;
        string frameMatName = style.TryGetValue("windowFrameMaterial", out object fmObj) && fmObj != null ? Str(fmObj) : "Mat_MetalDark";
        string heroLandmark = style.TryGetValue("heroLandmark", out object hlObj) && hlObj != null ? Str(hlObj) : string.Empty;
        if (string.Equals(buildingId, "building_spedition_nord", StringComparison.OrdinalIgnoreCase))
            heroLandmark = "Spedition_TruckBay";
        else if (string.Equals(buildingId, "building_rettungswache", StringComparison.OrdinalIgnoreCase))
            heroLandmark = "RTW_GarageDoors";
        else if (string.Equals(buildingId, "building_energiezentrale", StringComparison.OrdinalIgnoreCase))
            heroLandmark = "Klinik_ChimneyStack";

        if (!string.IsNullOrEmpty(overridePaletteId))
        {
            ApplyArchetypePaletteOverride(overridePaletteId, ref groundMatName, ref upperMatName, ref roofMatName, ref frameMatName);
        }
        else if (isPipelineV4)
        {
            groundMatName = MapToV4MaterialName(groundMatName, mats);
            upperMatName = MapToV4MaterialName(upperMatName, mats);
            if (!string.IsNullOrEmpty(roofMatName)) roofMatName = MapToV4MaterialName(roofMatName, mats);
        }

        string effectiveDamage = !string.IsNullOrEmpty(overrideDamageLevel) ? overrideDamageLevel : "intact";
        var damageRng = new System.Random(overrideClutterSeed != 0 ? (overrideClutterSeed ^ 0x2F47A1) : (buildingId.GetHashCode() ^ 0x19C5));

        bool accentChimney = false, accentDormers = false, accentGutters = false, accentDownspouts = false;
        bool accentBeltCornice = false, accentShutters = false, accentEntranceCanopy = false;
        if (style.TryGetValue("facadeAccents", out object faObj) && faObj is Dictionary<string, object> fa)
        {
            if (fa.TryGetValue("chimney", out object v) && v != null) accentChimney = Convert.ToBoolean(v, CultureInfo.InvariantCulture);
            if (fa.TryGetValue("dormers", out v) && v != null) accentDormers = Convert.ToBoolean(v, CultureInfo.InvariantCulture);
            if (fa.TryGetValue("gutters", out v) && v != null) accentGutters = Convert.ToBoolean(v, CultureInfo.InvariantCulture);
            if (fa.TryGetValue("downspouts", out v) && v != null) accentDownspouts = Convert.ToBoolean(v, CultureInfo.InvariantCulture);
            if (fa.TryGetValue("beltCornice", out v) && v != null) accentBeltCornice = Convert.ToBoolean(v, CultureInfo.InvariantCulture);
            if (fa.TryGetValue("shutters", out v) && v != null) accentShutters = Convert.ToBoolean(v, CultureInfo.InvariantCulture);
            if (fa.TryGetValue("entranceCanopy", out v) && v != null) accentEntranceCanopy = Convert.ToBoolean(v, CultureInfo.InvariantCulture);
        }

        Material ResolveMat(string name, string fallback)
        {
            if (!string.IsNullOrEmpty(name) && mats.TryGetValue(name, out Material m) && m != null) return m;
            string v4Fallback = isPipelineV4 ? MapToV4MaterialName(fallback, mats) : fallback;
            if (mats.TryGetValue(v4Fallback, out Material v4Fb) && v4Fb != null) return v4Fb;
            return mats.TryGetValue(fallback, out Material fb) ? fb : null;
        }

        Material groundExtMat = ResolveMat(groundMatName, "Mat_Plaster_WarmSand");
        Material upperExtMat = ResolveMat(upperMatName, groundMatName);
        Material windowFrameMat = ResolveMat(frameMatName, "Mat_Trim_WhitePVC");
        Material intTrimMat = ResolveMat("Mat_Wood_PaintedDoor", "Mat_Wood_PaintedDoor");
        Material roofMat = ResolvePoiRoofMaterial(roofStyle, roofMatName, mats, isPipelineV4);

        var roomsMeta = data.TryGetValue("rooms", out object rMetaObj) && rMetaObj is Dictionary<string, object> rmDict
            ? rmDict
            : new Dictionary<string, object>();

        string ResolveRoomType(string rid)
        {
            if (!string.IsNullOrEmpty(rid) && roomsMeta.TryGetValue(rid, out object ro) && ro is Dictionary<string, object> rmd
                && rmd.TryGetValue("roomType", out object rt) && rt != null)
            {
                return Str(rt);
            }
            return rid ?? string.Empty;
        }

        string rootName = !string.IsNullOrEmpty(overrideRootName) ? overrideRootName : $"Compiled_{buildingId}";
        var buildingRoot = new GameObject(rootName);
        buildingRoot.transform.SetParent(parent, false);
        // +0.04m curb plinth prevents Z-fighting with terrain flat-pad while seamless for Player & NavMesh
        float rootBaseY = baseY + 0.04f;
        buildingRoot.transform.position = new Vector3(centerX, rootBaseY, centerZ);
        buildingRoot.transform.rotation = Quaternion.Euler(0f, rotY, 0f);

        float ox = -gw * cs * 0.5f;
        float oz = -gd * cs * 0.5f;

        var structureRoot = CreateChild(buildingRoot.transform, "Structure");
        var propsRoot = CreateChild(buildingRoot.transform, "InteriorProps");
        GameObject clutterRoot = isPipelineV4 ? CreateChild(buildingRoot.transform, "InteriorClutter") : null;
        var lightsRoot = CreateChild(buildingRoot.transform, "InteriorLights");
        var lootRoot = CreateChild(buildingRoot.transform, "InteriorLoot");

        var floors = (List<object>)data["floors"];
        int moduleCount = 0;
        int lootCount = 0;

        // Pipeline v4: Slope-proof FoundationPlinth_Mesh under occupied F0 cells ONLY (never floating, never sunk!)
        if (isPipelineV4 && floors.Count > 0)
        {
            var f0Tiles = ReadStringMatrix((List<object>)((Dictionary<string, object>)floors[0])["tiles"]);
            float localPlinthBottom = (minFootprintY - 1.40f) - rootBaseY;
            Material plinthMat = ResolveMat("Mat_V4_Plaster_Weathered", "Mat_Concrete");
            if (mats.TryGetValue("Mat_PrecastConcrete_Box", out Material pcMat) && pcMat != null) plinthMat = pcMat;
            GameObject plinthGo = BuildFoundationPlinthMesh(structureRoot.transform, rootName, f0Tiles, gw, gd, ox, oz, cs, localPlinthBottom, plinthMat);
            if (plinthGo != null)
            {
                MarkStaticModule(plinthGo);
                MarkNotWalkableNavMeshModifier(plinthGo);
            }
        }

        var roomWalkableWorld = new Dictionary<(int, string), List<Vector3>>();
        var lootLocalPositionsPerFloor = new Dictionary<int, List<Vector3>>();
        var lootLocalBoundsPerFloor = new Dictionary<int, List<Bounds>>();
        var doorLocalPositionsPerFloor = new Dictionary<int, List<Vector3>>();
        var doorClearancesPerFloor = new Dictionary<int, List<DoorClearanceSpec>>();
        var fixedPropLocalBoundsPerFloor = new Dictionary<int, List<Bounds>>();
        var crateMetricsCache = new Dictionary<string, LootCrateMetrics>(StringComparer.OrdinalIgnoreCase);

        // Place hand-tuned pilot pharmacy props BEFORE loot crates so pharmacy crates avoid all 12 counters/shelves/desks!
        bool isPilotPharmacy = string.Equals(buildingId, "building_linden_apotheke", StringComparison.Ordinal);
        if (isPilotPharmacy)
        {
            PopulatePharmacyInteriorProps(propsRoot.transform, ox, oz, cs, fh, mats);
            Physics.SyncTransforms();
            Matrix4x4 worldToBuildingLocal = buildingRoot.transform.worldToLocalMatrix;
            foreach (Collider pc in propsRoot.GetComponentsInChildren<Collider>(false))
            {
                Bounds lb = TransformBounds(worldToBuildingLocal, pc.bounds);
                int pFloor = lb.center.y >= fh * 0.55f ? 1 : 0;
                if (!fixedPropLocalBoundsPerFloor.TryGetValue(pFloor, out List<Bounds> propList))
                {
                    propList = new List<Bounds>();
                    fixedPropLocalBoundsPerFloor[pFloor] = propList;
                }
                propList.Add(lb);
            }
        }

        // Pre-index stair clearance cells per floor (bottomEntry, runCells, topLanding) for BUG-028 & BUG-022
        var stairCellsByFloor = new Dictionary<int, HashSet<(int x, int z)>>();
        if (data.TryGetValue("stairs", out object preStairsObj) && preStairsObj is List<object> preStairsList)
        {
            foreach (object s in preStairsList)
            {
                var st = (Dictionary<string, object>)s;
                int fFrom = Int(st["fromFloor"]);
                int fTo = Int(st["toFloor"]);
                if (!stairCellsByFloor.TryGetValue(fFrom, out var fromSet)) { fromSet = new HashSet<(int, int)>(); stairCellsByFloor[fFrom] = fromSet; }
                if (!stairCellsByFloor.TryGetValue(fTo, out var toSet)) { toSet = new HashSet<(int, int)>(); stairCellsByFloor[fTo] = toSet; }
                var bc = (List<object>)st["bottomEntryCell"];
                fromSet.Add((Int(bc[0]), Int(bc[1])));
                foreach (object rc in (List<object>)st["runCells"])
                {
                    var rcp = (List<object>)rc;
                    fromSet.Add((Int(rcp[0]), Int(rcp[1])));
                }
                var tc = (List<object>)st["topLandingCell"];
                toSet.Add((Int(tc[0]), Int(tc[1])));
            }
        }

        for (int fi = 0; fi < floors.Count; fi++)
        {
            var fl = (Dictionary<string, object>)floors[fi];
            int floorIdx = Int(fl["floorIndex"]);
            float fy = floorIdx * fh;
            string matName = floorIdx == 0 ? groundMatName : upperMatName;
            string extVariant = matName.IndexOf("Clinker", StringComparison.OrdinalIgnoreCase) >= 0 ? "Clinker" : "Plaster";
            Material floorExtMat = floorIdx == 0 ? groundExtMat : upperExtMat;

            var floorNode = CreateChild(structureRoot.transform, $"Floor_{floorIdx}_{Str(fl["code"])}");
            var tiles = ReadStringMatrix((List<object>)fl["tiles"]);
            var rgrid = ReadStringMatrix((List<object>)fl["roomGrid"]);

            var openings = new Dictionary<(int, int, string), string>();
            var openingLabels = new Dictionary<(int, int, string), string>();
            if (fl.TryGetValue("openings", out object opsObj) && opsObj is List<object> opsList)
            {
                foreach (object o in opsList)
                {
                    var op = (Dictionary<string, object>)o;
                    var key = (Int(op["x"]), Int(op["z"]), Str(op["dir"]));
                    openings[key] = Str(op["kind"]);
                    if (op.TryGetValue("label", out object lblObj) && lblObj != null)
                        openingLabels[key] = Str(lblObj);
                }
            }
            var f0ExtDoorMeta = (floorIdx == 0 && outTerraceCandidates != null && isPipelineV4)
                ? new List<(Vector2 doorPos, Vector2 outDir, Vector2 tangent, string label, float roadDist)>()
                : null;

            lootLocalPositionsPerFloor[floorIdx] = new List<Vector3>();
            lootLocalBoundsPerFloor[floorIdx] = new List<Bounds>();
            doorLocalPositionsPerFloor[floorIdx] = new List<Vector3>();
            doorClearancesPerFloor[floorIdx] = new List<DoorClearanceSpec>();

            // Precompute room cell counts on this floor for optimal door-swing scoring (BUG-022)
            var floorRoomCellCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int rz = 0; rz < gd; rz++)
            {
                for (int rx = 0; rx < gw; rx++)
                {
                    string rr = rgrid[rz][rx];
                    if (tiles[rz][rx] == "F" && !string.IsNullOrEmpty(rr))
                    {
                        floorRoomCellCounts[rr] = floorRoomCellCounts.TryGetValue(rr, out int cnt) ? cnt + 1 : 1;
                    }
                }
            }
            stairCellsByFloor.TryGetValue(floorIdx, out var floorStairCells);
            var floorLootAnchorCells = new HashSet<(int x, int z)>();
            if (fl.TryGetValue("anchors", out object preAncObj) && preAncObj is List<object> preAncList)
            {
                foreach (object ao in preAncList)
                {
                    if (ao is Dictionary<string, object> ad &&
                        ad.TryGetValue("kind", out object akObj) &&
                        Str(akObj).StartsWith("LOOT_", StringComparison.OrdinalIgnoreCase))
                    {
                        floorLootAnchorCells.Add((Int(ad["x"]), Int(ad["z"])));
                    }
                }
            }

            // A) Floor slabs, Ceiling slabs, Solid stair-under-block
            string[][] nextFloorTiles = fi + 1 < floors.Count
                ? ReadStringMatrix((List<object>)((Dictionary<string, object>)floors[fi + 1])["tiles"])
                : null;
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
                        // Issue #85: Keep top strictly below Mod_Floor_2x2 underside (fh - 0.16m) & inset X/Z inside wall faces
                        // so SolidUnderStair never Z-fights with the F1/F2 STAIR_TOP tile slab or adjacent IntWall/ExtWall faces.
                        float solidHeight = Mathf.Max(0.5f, fh - 0.18f);
                        GameObject solidBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        solidBlock.name = $"SolidUnderStair_{x}_{z}";
                        solidBlock.transform.SetParent(floorNode.transform, false);
                        solidBlock.transform.localPosition = cellLocal + new Vector3(0f, solidHeight * 0.5f, 0f);
                        solidBlock.transform.localScale = new Vector3(cs - 0.20f, solidHeight, cs - 0.20f);
                        Material swMat = isPipelineV4 && mats.TryGetValue("Mat_V4_Interior_WallPeeling", out Material v4iw)
                            ? v4iw
                            : (mats.TryGetValue("Mat_Interior_WallPlaster", out Material intWallMat) ? intWallMat : mats["Mat_Plaster"]);
                        solidBlock.GetComponent<MeshRenderer>().sharedMaterial = swMat;
                        MarkStaticModule(solidBlock);
                        moduleCount++;
                    }
                    else if (t != "STAIR_VOID")
                    {
                        if (t == "F" || t == "STAIR_TOP" || t.StartsWith("STAIR_RUN", StringComparison.Ordinal))
                        {
                            GameObject floorObj = SpawnModule($"{ModRoot}/Mod_Floor_2x2.fbx", $"Floor_{x}_{z}", floorNode.transform, cellLocal, Quaternion.identity, mats, addCollider: true);
                            Material roomFloorMat = PickInteriorFloorMaterial(buildingId, rid, ResolveRoomType(rid), mats, isPipelineV4);
                            if (roomFloorMat != null) ReplaceWallOuterMaterial(floorObj, "Mat_Concrete", roomFloorMat);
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

                    bool ceilingOpenForStair = nextFloorTiles != null && nextFloorTiles[z][x] == "STAIR_VOID";

                    if (!ceilingOpenForStair && t != "SOLID")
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
                            if (isPipelineV4 && opKind == "WIN")
                            {
                                double roll = damageRng.NextDouble();
                                if (string.Equals(effectiveDamage, "cracked", StringComparison.OrdinalIgnoreCase) && roll < 0.35)
                                {
                                    opKind = "WIN_BROKEN";
                                }
                                else if (string.Equals(effectiveDamage, "boarded", StringComparison.OrdinalIgnoreCase))
                                {
                                    if (roll < 0.40) opKind = "WIN_BOARDED";
                                    else if (roll < 0.65) opKind = "WIN_BROKEN";
                                }
                            }
                            string fbxPath = PickExteriorWallFbx(extVariant, opKind);
                            GameObject wall = SpawnModule(fbxPath, $"ExtWall_{x}_{z}_{dr}", floorNode.transform, edgeLocal, edgeRot, mats, addCollider: true);
                            Material roomWallMat = PickInteriorWallMaterial(buildingId, rid, ResolveRoomType(rid), mats, isPipelineV4);
                            ApplyModularWallSlots(wall, floorExtMat, roomWallMat, windowFrameMat, intTrimMat);
                            MarkStaticModule(wall);
                            moduleCount++;

                            if (opKind == "D_EXT")
                            {
                                ComputeDoorSwingConfiguration(
                                    x, z, dr, swingIntoCellA: true, isExterior: true,
                                    gw, gd, tiles, rgrid, openings, floorStairCells, floorLootAnchorCells,
                                    out bool rightJamb, out float openSwingDeg);
                                DoorClearanceSpec extSpec = SpawnAjarDoorLeaf(
                                    floorNode.transform, edgeLocal, edgeRot, mats,
                                    swingIntoLocalPlusZ: true, hingeOnRightJamb: rightJamb,
                                    openSwingDeg: openSwingDeg,
                                    floorIdx: floorIdx, isExterior: true,
                                    leafName: $"DoorLeaf_F{floorIdx}_{x}_{z}_{dr}_ExtIn");
                                doorClearancesPerFloor[floorIdx].Add(extSpec);
                                doorLocalPositionsPerFloor[floorIdx].Add(edgeLocal);
                                doorLocalPositionsPerFloor[floorIdx].Add(extSpec.HingeLocal);
                                if (floorIdx == 0 && outExteriorDoors != null)
                                {
                                    Vector3 doorWorldPos = buildingRoot.transform.TransformPoint(edgeLocal);
                                    outExteriorDoors.Add(new Vector2(doorWorldPos.x, doorWorldPos.z));
                                }
                                if (floorIdx == 0 && accentEntranceCanopy && string.IsNullOrEmpty(heroLandmark))
                                {
                                    GameObject canopy = SpawnModule($"{ModRoot}/Mod_EntranceCanopy_2m.fbx", $"EntranceCanopy_{x}_{z}_{dr}", floorNode.transform, edgeLocal, edgeRot, mats, addCollider: false);
                                    MarkStaticModule(canopy);
                                }
                                // Pipeline v4: Anti-float EntranceSteps flush at threshold where baseY - outsideTerrainY > 0.10m
                                if (isPipelineV4 && floorIdx == 0 && terrain != null)
                                {
                                    Vector3 outDirLocal = -(edgeRot * Vector3.forward);
                                    Vector3 probeWorld = buildingRoot.transform.TransformPoint(edgeLocal + outDirLocal * 1.15f);
                                    float groundY = terrain.SampleHeight(new Vector3(probeWorld.x, 0f, probeWorld.z));
                                    if (rootBaseY - groundY > 0.10f && !IsPointOnAnyAsphaltRoad(new Vector2(probeWorld.x, probeWorld.z), roadPolylines, 0.35f))
                                    {
                                        GameObject steps = SpawnModule(
                                            $"{ModRoot}/Mod_EntranceSteps_2m.fbx",
                                            $"EntranceSteps_{x}_{z}_{dr}",
                                            floorNode.transform,
                                            edgeLocal + outDirLocal * 0.14f,
                                            edgeRot * Quaternion.Euler(0f, 180f, 0f),
                                            mats,
                                            addCollider: true);
                                        MarkStaticModule(steps);
                                    }
                                }
                                if (f0ExtDoorMeta != null)
                                {
                                    Vector3 outDirLocal = -(edgeRot * Vector3.forward);
                                    Vector3 tanLocal = edgeRot * Vector3.right;
                                    Vector3 doorW = buildingRoot.transform.TransformPoint(edgeLocal);
                                    Vector3 outW = buildingRoot.transform.TransformDirection(outDirLocal);
                                    Vector3 tanW = buildingRoot.transform.TransformDirection(tanLocal);
                                    Vector2 dPos2 = new Vector2(doorW.x, doorW.z);
                                    Vector2 out2 = new Vector2(outW.x, outW.z).normalized;
                                    Vector2 tan2 = new Vector2(tanW.x, tanW.z).normalized;
                                    float minRd = 1e9f;
                                    if (roadPolylines != null)
                                    {
                                        foreach (var rd in roadPolylines)
                                        {
                                            if (rd.kind != "main_road" && rd.kind != "side_street") continue;
                                            float rhw = rd.width * 0.5f;
                                            for (int rsi = 0; rsi < rd.pts.Count - 1; rsi++)
                                            {
                                                float dd = DistToSegment2D(dPos2, rd.pts[rsi], rd.pts[rsi + 1]) - rhw;
                                                if (dd < minRd) minRd = dd;
                                            }
                                        }
                                    }
                                    openingLabels.TryGetValue((x, z, dr), out string dLbl);
                                    f0ExtDoorMeta.Add((dPos2, out2, tan2, dLbl ?? string.Empty, minRd));
                                }
                            }
                            else if (opKind == "WIN" && accentShutters)
                            {
                                GameObject shut = SpawnModule($"{ModRoot}/Mod_WindowShutters_2m.fbx", $"Shutters_{x}_{z}_{dr}", floorNode.transform, edgeLocal, edgeRot, mats, addCollider: false);
                                MarkStaticModule(shut);
                            }

                            if (floorIdx == 0 && floors.Count > 1 && accentBeltCornice)
                            {
                                GameObject belt = SpawnModule($"{ModRoot}/Mod_BeltCornice_2m.fbx", $"BeltCornice_{x}_{z}_{dr}", floorNode.transform, edgeLocal + new Vector3(0f, fh, 0f), edgeRot, mats, addCollider: false);
                                MarkStaticModule(belt);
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
                                Material intWallMat = PickInteriorWallMaterial(buildingId, rid, ResolveRoomType(rid), mats, isPipelineV4);
                                ApplyModularWallSlots(iwall, null, intWallMat, windowFrameMat, intTrimMat);
                                MarkStaticModule(iwall);
                                moduleCount++;

                                if (isDoor)
                                {
                                    bool swingIntoA = ShouldInteriorDoorSwingIntoCellA(
                                        x, z, nx, nz, gw, gd, tiles, rgrid, openings, floorRoomCellCounts, floorStairCells);
                                    ComputeDoorSwingConfiguration(
                                        x, z, dr, swingIntoCellA: swingIntoA, isExterior: false,
                                        gw, gd, tiles, rgrid, openings, floorStairCells, floorLootAnchorCells,
                                        out bool rightJamb, out float openSwingDeg);
                                    string swingTag = swingIntoA ? "IntoA" : "IntoB";
                                    DoorClearanceSpec intSpec = SpawnAjarDoorLeaf(
                                        floorNode.transform, edgeLocal, edgeRot, mats,
                                        swingIntoLocalPlusZ: swingIntoA, hingeOnRightJamb: rightJamb,
                                        openSwingDeg: openSwingDeg,
                                        floorIdx: floorIdx, isExterior: false,
                                        leafName: $"DoorLeaf_F{floorIdx}_{x}_{z}_{dr}_{swingTag}");
                                    doorClearancesPerFloor[floorIdx].Add(intSpec);
                                    doorLocalPositionsPerFloor[floorIdx].Add(edgeLocal);
                                    doorLocalPositionsPerFloor[floorIdx].Add(intSpec.HingeLocal);
                                }
                            }
                        }
                    }
                }
            }

            // Pipeline v4: Collect crisp 3D garden/patio terrace candidates flush at terrace/garden/rear doors
            if (f0ExtDoorMeta != null && f0ExtDoorMeta.Count > 0)
            {
                bool skipHouseForTerrace =
                    buildingId.IndexOf("garage", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    buildingId.IndexOf("gartenhaus", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    buildingId.IndexOf("schuppen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    buildingId.IndexOf("mfh", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    buildingId.IndexOf("markt_pavillon", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!skipHouseForTerrace)
                {
                    float minFrontDist = float.MaxValue;
                    for (int di = 0; di < f0ExtDoorMeta.Count; di++)
                    {
                        if (f0ExtDoorMeta[di].roadDist < minFrontDist) minFrontDist = f0ExtDoorMeta[di].roadDist;
                    }

                    bool IsWorldPtInsideOwnHouseTile(Vector2 wp)
                    {
                        Vector3 lp = buildingRoot.transform.InverseTransformPoint(new Vector3(wp.x, rootBaseY, wp.y));
                        int tx = Mathf.FloorToInt((lp.x - ox) / cs);
                        int tz = Mathf.FloorToInt((lp.z - oz) / cs);
                        if (tx < 0 || tx >= gw || tz < 0 || tz >= gd) return false;
                        return tiles[tz][tx] != "0";
                    }

                    var chosenCenters = new List<Vector2>();
                    for (int di = 0; di < f0ExtDoorMeta.Count; di++)
                    {
                        var dm = f0ExtDoorMeta[di];
                        string lblLow = dm.label.ToLowerInvariant();
                        bool isNamedTerrace =
                            lblLow.Contains("terrasse") ||
                            lblLow.Contains("garten") ||
                            lblLow.Contains("hinter") ||
                            lblLow.Contains("hof");
                        bool isExcludedLabel =
                            lblLow.Contains("haustür") ||
                            lblLow.Contains("haustuer") ||
                            lblLow.Contains("laden") ||
                            lblLow.Contains("garage");
                        bool isSecondBackDoor = !isExcludedLabel && f0ExtDoorMeta.Count >= 2 && dm.roadDist >= minFrontDist + 1.5f;
                        if (!isNamedTerrace && !isSecondBackDoor) continue;

                        bool foundFit = false;
                        float[] tryWidths = { 4.4f, 3.8f };
                        float[] tryShifts = { 0f, 0.9f, -0.9f, 1.15f, -1.15f };
                        foreach (float wTry in tryWidths)
                        {
                            if (foundFit) break;
                            foreach (float sTry in tryShifts)
                            {
                                float hw = wTry * 0.5f;
                                float dStart = 0.04f;
                                float dEnd = 3.24f;
                                Vector2 p0L = dm.doorPos + dm.outDir * dStart + dm.tangent * (sTry - hw);
                                Vector2 p0R = dm.doorPos + dm.outDir * dStart + dm.tangent * (sTry + hw);
                                Vector2 p1R = dm.doorPos + dm.outDir * dEnd + dm.tangent * (sTry + hw);
                                Vector2 p1L = dm.doorPos + dm.outDir * dEnd + dm.tangent * (sTry - hw);
                                Vector2 pMid = 0.25f * (p0L + p0R + p1R + p1L);

                                // Reject if any corner/edge midpoint clips this house's own occupied F0 tiles (e.g. L-notches!)
                                Vector2 q0 = Vector2.Lerp(p0L, p0R, 0.15f) + dm.outDir * 0.18f;
                                Vector2 q1 = Vector2.Lerp(p0L, p0R, 0.85f) + dm.outDir * 0.18f;
                                if (IsWorldPtInsideOwnHouseTile(q0) || IsWorldPtInsideOwnHouseTile(q1) ||
                                    IsWorldPtInsideOwnHouseTile(p1L) || IsWorldPtInsideOwnHouseTile(p1R) ||
                                    IsWorldPtInsideOwnHouseTile(pMid) ||
                                    IsWorldPtInsideOwnHouseTile(0.5f * (p0L + p1L) + dm.tangent * 0.06f) ||
                                    IsWorldPtInsideOwnHouseTile(0.5f * (p0R + p1R) - dm.tangent * 0.06f))
                                {
                                    continue;
                                }

                                bool overlapsOwn = false;
                                foreach (Vector2 prevC in chosenCenters)
                                {
                                    if (Vector2.Distance(pMid, prevC) < 3.6f) { overlapsOwn = true; break; }
                                }
                                if (overlapsOwn) continue;

                                chosenCenters.Add(pMid);
                                outTerraceCandidates.Add(new V4TerraceCandidate
                                {
                                    OwnerRootName = rootName,
                                    Quad = new[] { p0L, p0R, p1R, p1L },
                                    Center = pMid,
                                    DoorPos = dm.doorPos,
                                    OutDir = dm.outDir,
                                    Tangent = dm.tangent,
                                    Width = wTry,
                                    Depth = dEnd - dStart,
                                    YawDeg = Mathf.Atan2(dm.outDir.x, dm.outDir.y) * Mathf.Rad2Deg,
                                    Seed = (overrideClutterSeed != 0 ? overrideClutterSeed : Math.Abs(rootName.GetHashCode())) ^ (di * 7919),
                                });
                                foundFit = true;
                                break;
                            }
                        }
                    }
                }
            }

            // C) Exterior Corner Pillars (v4: strictly on actual occupied convex/concave L-shape corners!)
            if (isPipelineV4)
            {
                int cornerIdx = 0;
                int downspoutsPlaced = 0;
                for (int vz = 0; vz <= gd; vz++)
                {
                    for (int vx = 0; vx <= gw; vx++)
                    {
                        bool sw = vx > 0 && vz > 0 && tiles[vz - 1][vx - 1] != "0";
                        bool se = vx < gw && vz > 0 && tiles[vz - 1][vx] != "0";
                        bool nw = vx > 0 && vz < gd && tiles[vz][vx - 1] != "0";
                        bool ne = vx < gw && vz < gd && tiles[vz][vx] != "0";
                        int occ = (sw ? 1 : 0) + (se ? 1 : 0) + (nw ? 1 : 0) + (ne ? 1 : 0);
                        if (occ != 1 && occ != 3) continue;

                        float px = ox + vx * cs;
                        float pz = oz + vz * cs;
                        float offX = 0f, offZ = 0f;
                        if (occ == 1)
                        {
                            offX = (se || ne) ? -0.03f : 0.03f;
                            offZ = (nw || ne) ? -0.03f : 0.03f;
                        }
                        Vector3 cornerPos = new Vector3(px + offX, fy, pz + offZ);
                        GameObject pillar = SpawnModule($"{ModRoot}/Mod_CornerPillar_{extVariant}.fbx", $"Corner_{cornerIdx}", floorNode.transform, cornerPos, Quaternion.identity, mats, addCollider: false);
                        ApplyModularWallSlots(pillar, floorExtMat, null, null, null);
                        MarkStaticModule(pillar);
                        moduleCount++;

                        if (accentDownspouts && occ == 1 && downspoutsPlaced < 2 && ((vx == 0 && vz == 0) || (vx == gw && vz == gd) || (vx == 0 && vz == gd) || (vx == gw && vz == 0)))
                        {
                            float dsX = offX < 0f ? -0.18f : 0.18f;
                            float dsZ = offZ < 0f ? -0.18f : 0.18f;
                            GameObject ds = SpawnModule($"{ModRoot}/Mod_CornerDownspout_3_5m.fbx", $"Downspout_{cornerIdx}", floorNode.transform, cornerPos + new Vector3(dsX, 0f, dsZ), Quaternion.identity, mats, addCollider: false);
                            MarkStaticModule(ds);
                            downspoutsPlaced++;
                        }
                        cornerIdx++;
                    }
                }
            }
            else
            {
                Vector3[] corners =
                {
                    new Vector3(ox - 0.03f, fy, oz - 0.03f),
                    new Vector3(ox + gw * cs + 0.03f, fy, oz - 0.03f),
                    new Vector3(ox - 0.03f, fy, oz + gd * cs + 0.03f),
                    new Vector3(ox + gw * cs + 0.03f, fy, oz + gd * cs + 0.03f),
                };
                for (int c = 0; c < corners.Length; c++)
                {
                    GameObject pillar = SpawnModule($"{ModRoot}/Mod_CornerPillar_{extVariant}.fbx", $"Corner_{c}", floorNode.transform, corners[c], Quaternion.identity, mats, addCollider: false);
                    ApplyModularWallSlots(pillar, floorExtMat, null, null, null);
                    MarkStaticModule(pillar);
                    moduleCount++;

                    // Vertical corner downspouts at two diagonally opposite outer corners (0=SW, 3=NE)
                    if (accentDownspouts && (c == 0 || c == 3))
                    {
                        Vector3 dsOff = c == 0 ? new Vector3(-0.18f, 0f, -0.18f) : new Vector3(0.18f, 0f, 0.18f);
                        GameObject ds = SpawnModule($"{ModRoot}/Mod_CornerDownspout_3_5m.fbx", $"Downspout_{c}", floorNode.transform, corners[c] + dsOff, Quaternion.identity, mats, addCollider: false);
                        MarkStaticModule(ds);
                    }
                }
            }

            // D) Loot Anchors (Hard DoorClearanceZone & StairClearance enforcement — BUG-028!)
            if (fl.TryGetValue("anchors", out object ancObj) && ancObj is List<object> ancList)
            {
                var stairClearCenters = new List<Vector3>();
                if (floorStairCells != null)
                {
                    foreach (var sc in floorStairCells)
                    {
                        stairClearCenters.Add(new Vector3(ox + (sc.x + 0.5f) * cs, fy, oz + (sc.z + 0.5f) * cs));
                    }
                }

                fixedPropLocalBoundsPerFloor.TryGetValue(floorIdx, out List<Bounds> floorFixedProps);
                foreach (object a in ancList)
                {
                    var anc = (Dictionary<string, object>)a;
                    string kind = Str(anc["kind"]);
                    if (!kind.StartsWith("LOOT_", StringComparison.Ordinal)) continue;
                    if (isResidentialArchetype && lootCount >= 2) continue;
                    int ax = Int(anc["x"]);
                    int az = Int(anc["z"]);
                    string lbl = anc.TryGetValue("label", out object lo) ? Str(lo) : kind;
                    string anchorRoom = (az >= 0 && az < gd && ax >= 0 && ax < gw) ? rgrid[az][ax] : string.Empty;

                    string crateKind = isResidentialArchetype ? "LOOT_SUPPLY" : kind;
                    string cratePrefabPath = ResolveLootCratePrefabPath(crateKind);
                    LootCrateMetrics crateMetrics = MeasureLootCrateMetrics(cratePrefabPath, crateMetricsCache);

                    (Vector3 safeLocalPos, float yawDegrees, Bounds placedLocalBounds) = ResolveSafeLootAnchorLocalPos(
                        ax, az, anchorRoom, fy, ox, oz, cs, gw, gd, tiles, rgrid, openings,
                        doorClearancesPerFloor[floorIdx], stairClearCenters,
                        lootLocalPositionsPerFloor[floorIdx], lootLocalBoundsPerFloor[floorIdx],
                        floorFixedProps, crateMetrics);
                    SpawnLootCrateFromAnchor(
                        lootRoot.transform,
                        rootName,
                        crateKind,
                        lbl,
                        safeLocalPos,
                        yawDegrees,
                        crateMetrics,
                        floorIdx,
                        ref medCrateOrdinal,
                        ref techVehicleOrdinal,
                        ref techHighValueOrdinal,
                        ref techStandardOrdinal,
                        ref supplyCrateOrdinal);
                    lootLocalPositionsPerFloor[floorIdx].Add(safeLocalPos);
                    lootLocalBoundsPerFloor[floorIdx].Add(placedLocalBounds);
                    lootCount++;
                }
            }
        }

        // E) Roof: Procedural v3/v4 Pitched Gable / Walmdach (Hip) / Industrial Shed OR Flat Parapet (L-shape "0"-tile safe!)
        float roofY = floors.Count * fh;
        var roofNode = CreateChild(structureRoot.transform, "Roof");
        Material flatDeckMat = mats.TryGetValue("Mat_Roof_BitumenFlat", out Material bitMat) ? bitMat : roofMat;
        var topTiles = ReadStringMatrix((List<object>)((Dictionary<string, object>)floors[floors.Count - 1])["tiles"]);
        bool topHasZeroTiles = false;
        for (int z = 0; z < gd; z++)
        {
            for (int x = 0; x < gw; x++)
            {
                if (topTiles[z][x] == "0")
                {
                    topHasZeroTiles = true;
                    continue;
                }
                Vector3 pos = new Vector3(ox + (x + 0.5f) * cs, roofY, oz + (z + 0.5f) * cs);
                GameObject rslab = SpawnModule($"{ModRoot}/Mod_RoofSlab_2x2.fbx", $"Roof_{x}_{z}", roofNode.transform, pos, Quaternion.identity, mats, addCollider: true);
                if (flatDeckMat != null) ReplaceWallOuterMaterial(rslab, "Mat_RoofSlate", flatDeckMat);
                MarkStaticModule(rslab);
                MarkNotWalkableNavMeshModifier(rslab);
                moduleCount++;
            }
        }

        string rsLow = roofStyle.ToLowerInvariant();
        bool isGable = rsLow.StartsWith("gable_", StringComparison.Ordinal);
        bool isHip = rsLow.StartsWith("hip_", StringComparison.Ordinal);
        bool isShed = rsLow == "industrial_shed";

        if (isGable || isHip || isShed)
        {
            float bw = gw * cs;
            float bd = gd * cs;
            float roofH = isShed ? 1.45f : 2.75f;
            if (isPipelineV4 && topHasZeroTiles)
            {
                var rects = DecomposeOccupiedCellsIntoRects(topTiles, gw, gd);
                for (int ri = 0; ri < rects.Count; ri++)
                {
                    var rc = rects[ri];
                    float rw = rc.w * cs;
                    float rd = rc.d * cs;
                    float rcx = ox + (rc.x + rc.w * 0.5f) * cs;
                    float rcz = oz + (rc.z + rc.d * 0.5f) * cs;
                    bool rectIsHip = isHip && ri == 0;
                    GameObject subRoof = BuildProceduralPoiRoof(
                        roofNode.transform,
                        rects.Count == 1 ? buildingId : $"{rootName}_R{ri}",
                        rw, rd, roofY, isShed ? 1.45f : Mathf.Min(roofH, Mathf.Min(rw, rd) * 0.34f + 0.65f),
                        overhang: 0.40f, isHip: rectIsHip, isShed: isShed, roofMat: roofMat, gableWallMat: upperExtMat);
                    subRoof.transform.localPosition = new Vector3(rcx, roofY + 0.14f, rcz);
                    MarkStaticModule(subRoof);
                    MarkNotWalkableNavMeshModifier(subRoof);
                    moduleCount++;
                }
            }
            else
            {
                GameObject procRoof = BuildProceduralPoiRoof(
                    roofNode.transform, isResidentialArchetype ? rootName : buildingId, bw, bd, roofY, roofH, overhang: 0.40f,
                    isHip: isHip, isShed: isShed, roofMat: roofMat, gableWallMat: upperExtMat);
                MarkStaticModule(procRoof);
                MarkNotWalkableNavMeshModifier(procRoof);
                moduleCount++;
            }

            // 1:1 Chimney on pitched roofs (never floating over "0" tile!)
            if (accentChimney)
            {
                float chX = bw * 0.22f;
                float chZ = bd * 0.16f;
                int chGx = Mathf.Clamp(Mathf.FloorToInt((chX - ox) / cs), 0, gw - 1);
                int chGz = Mathf.Clamp(Mathf.FloorToInt((chZ - oz) / cs), 0, gd - 1);
                if (topTiles[chGz][chGx] != "0")
                {
                    GameObject chim = SpawnModule($"{ModRoot}/Mod_Chimney_V3.fbx", "Chimney_V3", roofNode.transform,
                        new Vector3(chX, roofY + roofH * 0.55f, chZ), Quaternion.identity, mats, addCollider: false);
                    MarkStaticModule(chim);
                }
            }

            // 1:1 Dormers along front/eaves slope on 2-story rectangular pitched roofs without conflicting roof turret
            if (accentDormers && floors.Count >= 2 && !isShed && !topHasZeroTiles &&
                !string.Equals(heroLandmark, "Grundschule_PortalClock", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(heroLandmark, "Rathaus_SteepGableClock", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(heroLandmark, "Kirche_BellTower", StringComparison.OrdinalIgnoreCase))
            {
                bool ridgeAlongX = bw >= bd;
                float dormerSpan = ridgeAlongX ? bw : bd;
                float[] offsets = dormerSpan >= 14f ? new[] { -3.2f, 3.2f } : new[] { 0f };
                foreach (float dOff in offsets)
                {
                    Vector3 posA = ridgeAlongX ? new Vector3(dOff, roofY + 0.28f, -bd * 0.28f) : new Vector3(-bw * 0.28f, roofY + 0.28f, dOff);
                    Quaternion rotA = ridgeAlongX ? Quaternion.Euler(0f, 0f, 0f) : Quaternion.Euler(0f, 90f, 0f);
                    GameObject dorm = SpawnModule($"{ModRoot}/Mod_Dormer_V3.fbx", $"Dormer_V3_{dOff:0}", roofNode.transform, posA, rotA, mats, addCollider: false);
                    ApplyDormerSlots(dorm, upperExtMat, roofMat, windowFrameMat);
                    MarkStaticModule(dorm);
                }
            }

            // 1:1 Eaves Gutters along exposed roof perimeter edges
            if (accentGutters)
            {
                if (isPipelineV4 && topHasZeroTiles)
                {
                    for (int z = 0; z < gd; z++)
                    {
                        for (int x = 0; x < gw; x++)
                        {
                            if (topTiles[z][x] == "0") continue;
                            float gx = ox + (x + 0.5f) * cs;
                            float gz = oz + (z + 0.5f) * cs;
                            if (z == 0 || topTiles[z - 1][x] == "0")
                                MarkStaticModule(SpawnModule($"{ModRoot}/Mod_EavesGutter_2m.fbx", $"Gutter_S_{x}_{z}", roofNode.transform, new Vector3(gx, roofY - 0.08f, oz + z * cs), Quaternion.Euler(0f, 0f, 0f), mats, false));
                            if (z == gd - 1 || topTiles[z + 1][x] == "0")
                                MarkStaticModule(SpawnModule($"{ModRoot}/Mod_EavesGutter_2m.fbx", $"Gutter_N_{x}_{z}", roofNode.transform, new Vector3(gx, roofY - 0.08f, oz + (z + 1) * cs), Quaternion.Euler(0f, 180f, 0f), mats, false));
                            if (x == 0 || topTiles[z][x - 1] == "0")
                                MarkStaticModule(SpawnModule($"{ModRoot}/Mod_EavesGutter_2m.fbx", $"Gutter_W_{x}_{z}", roofNode.transform, new Vector3(ox + x * cs, roofY - 0.08f, gz), Quaternion.Euler(0f, 90f, 0f), mats, false));
                            if (x == gw - 1 || topTiles[z][x + 1] == "0")
                                MarkStaticModule(SpawnModule($"{ModRoot}/Mod_EavesGutter_2m.fbx", $"Gutter_E_{x}_{z}", roofNode.transform, new Vector3(ox + (x + 1) * cs, roofY - 0.08f, gz), Quaternion.Euler(0f, 270f, 0f), mats, false));
                        }
                    }
                }
                else
                {
                    bool ridgeAlongX = bw >= bd;
                    if (isHip || ridgeAlongX || isShed)
                    {
                        for (int x = 0; x < gw; x++)
                        {
                            float gx = ox + (x + 0.5f) * cs;
                            MarkStaticModule(SpawnModule($"{ModRoot}/Mod_EavesGutter_2m.fbx", $"Gutter_S_{x}", roofNode.transform, new Vector3(gx, roofY - 0.08f, oz), Quaternion.Euler(0f, 0f, 0f), mats, false));
                            if (!isShed)
                                MarkStaticModule(SpawnModule($"{ModRoot}/Mod_EavesGutter_2m.fbx", $"Gutter_N_{x}", roofNode.transform, new Vector3(gx, roofY - 0.08f, oz + bd), Quaternion.Euler(0f, 180f, 0f), mats, false));
                        }
                    }
                    if (isHip || (!ridgeAlongX && !isShed))
                    {
                        for (int z = 0; z < gd; z++)
                        {
                            float gz = oz + (z + 0.5f) * cs;
                            MarkStaticModule(SpawnModule($"{ModRoot}/Mod_EavesGutter_2m.fbx", $"Gutter_W_{z}", roofNode.transform, new Vector3(ox, roofY - 0.08f, gz), Quaternion.Euler(0f, 90f, 0f), mats, false));
                            MarkStaticModule(SpawnModule($"{ModRoot}/Mod_EavesGutter_2m.fbx", $"Gutter_E_{z}", roofNode.transform, new Vector3(ox + bw, roofY - 0.08f, gz), Quaternion.Euler(0f, 270f, 0f), mats, false));
                        }
                    }
                }
            }
        }
        else
        {
            if (isPipelineV4 && topHasZeroTiles)
            {
                for (int z = 0; z < gd; z++)
                {
                    for (int x = 0; x < gw; x++)
                    {
                        if (topTiles[z][x] == "0") continue;
                        float px = ox + (x + 0.5f) * cs;
                        float pz = oz + (z + 0.5f) * cs;
                        if (z == gd - 1 || topTiles[z + 1][x] == "0")
                            MarkStaticModule(SpawnModule($"{ModRoot}/Mod_RoofParapet_2m.fbx", $"Parapet_N_{x}_{z}", roofNode.transform, new Vector3(px, roofY, oz + (z + 1) * cs), Quaternion.Euler(0f, 0f, 0f), mats, false));
                        if (z == 0 || topTiles[z - 1][x] == "0")
                            MarkStaticModule(SpawnModule($"{ModRoot}/Mod_RoofParapet_2m.fbx", $"Parapet_S_{x}_{z}", roofNode.transform, new Vector3(px, roofY, oz + z * cs), Quaternion.Euler(0f, 180f, 0f), mats, false));
                        if (x == gw - 1 || topTiles[z][x + 1] == "0")
                            MarkStaticModule(SpawnModule($"{ModRoot}/Mod_RoofParapet_2m.fbx", $"Parapet_E_{x}_{z}", roofNode.transform, new Vector3(ox + (x + 1) * cs, roofY, pz), Quaternion.Euler(0f, 90f, 0f), mats, false));
                        if (x == 0 || topTiles[z][x - 1] == "0")
                            MarkStaticModule(SpawnModule($"{ModRoot}/Mod_RoofParapet_2m.fbx", $"Parapet_W_{x}_{z}", roofNode.transform, new Vector3(ox + x * cs, roofY, pz), Quaternion.Euler(0f, 270f, 0f), mats, false));
                    }
                }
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
        }

        // F) Staircases + Smooth 30.3° Ramp Colliders (4-direction fix: E=0°, S=90°, W=180°, N=270° matching Mod_Stair_Flight_6m.fbx +X climb!)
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
                string sDir = st.TryGetValue("direction", out object sdObj) && sdObj != null ? Str(sdObj).ToUpperInvariant() : "E";

                float stairYaw = 0f;
                Vector3 stairOrigin;
                if (isPipelineV4 && sDir == "W")
                {
                    stairYaw = 180f;
                    stairOrigin = new Vector3(ox + (sx + 1) * cs, fromF * fh, oz + (sz + 0.5f) * cs);
                }
                else if (isPipelineV4 && sDir == "S")
                {
                    stairYaw = 90f;
                    stairOrigin = new Vector3(ox + (sx + 0.5f) * cs, fromF * fh, oz + (sz + 1) * cs);
                }
                else if (isPipelineV4 && sDir == "N")
                {
                    stairYaw = 270f;
                    stairOrigin = new Vector3(ox + (sx + 0.5f) * cs, fromF * fh, oz + sz * cs);
                }
                else
                {
                    stairYaw = 0f;
                    stairOrigin = new Vector3(ox + sx * cs, fromF * fh, oz + (sz + 0.5f) * cs);
                }

                Quaternion stairRot = Quaternion.Euler(0f, stairYaw, 0f);
                GameObject stairVis = SpawnModule($"{ModRoot}/Mod_Stair_Flight_6m.fbx", $"Stair_{Str(st["id"])}", structureRoot.transform, stairOrigin, stairRot, mats, addCollider: false);
                MarkStaticModule(stairVis);

                float runMeters = runCells.Count * cs;
                float slopeLen = Mathf.Sqrt(runMeters * runMeters + fh * fh) + 0.25f;
                float slopeAngleDeg = Mathf.Atan2(fh, runMeters) * Mathf.Rad2Deg;
                var rampGo = new GameObject($"StairRampCollider_{Str(st["id"])}");
                rampGo.transform.SetParent(structureRoot.transform, false);
                rampGo.transform.localPosition = stairOrigin + stairRot * new Vector3(runMeters * 0.5f, fh * 0.5f - 0.14f, 0f);
                rampGo.transform.localRotation = stairRot * Quaternion.Euler(0f, 0f, slopeAngleDeg);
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

        // H) Interior Props + v4 non-colliding clutter (under sibling InteriorClutter so CheckE/CheckI/CheckM stay 100% pure!)
        if (!isPilotPharmacy)
        {
            PopulateSafeGenericInteriorProps(propsRoot.transform, data, ox, oz, cs, fh, mats, lootLocalPositionsPerFloor, lootLocalBoundsPerFloor, doorClearancesPerFloor, isPipelineV4);
        }
        if (isPipelineV4 && clutterRoot != null)
        {
            PopulateInteriorDetailClutterV4(clutterRoot.transform, data, ox, oz, cs, fh, mats, damageRng, doorClearancesPerFloor);
        }

        // I) Interior Emergency Lights (v4 POIs ONLY, tight non-leaking range centered inside occupied interior cell; 0 lights in 62 residential houses!)
        Light beacon = null;
        if (!isResidentialArchetype)
        {
            Vector3 egLightPos = isPipelineV4 ? PickSafeInteriorLightLocalPos(data, 0, ox, oz, cs, fh) : new Vector3(-1.5f, 2.75f, 1.0f);
            float egInt = isPipelineV4 ? (isMainPoi ? 2.2f : 1.7f) : (isMainPoi ? 6.2f : 4.0f);
            float egRange = isPipelineV4 ? (isMainPoi ? 8.5f : 7.5f) : 12.0f;
            beacon = CreateInteriorEmergencyLight(
                lightsRoot.transform,
                $"Light_{buildingId}_EG",
                egLightPos,
                isMainPoi ? new Color(1.0f, 0.84f, 0.62f) : new Color(0.96f, 0.85f, 0.68f),
                egInt,
                egRange,
                castShadows: false);

            if (floors.Count > 1)
            {
                Vector3 ogLightPos = isPipelineV4 ? PickSafeInteriorLightLocalPos(data, 1, ox, oz, cs, fh) : new Vector3(1.5f, fh + 2.75f, -1.0f);
                CreateInteriorEmergencyLight(
                    lightsRoot.transform,
                    $"Light_{buildingId}_OG",
                    ogLightPos,
                    new Color(0.84f, 0.91f, 1.0f),
                    isPipelineV4 ? 1.8f : 4.2f,
                    isPipelineV4 ? 7.8f : 11.0f,
                    castShadows: false);
            }

            if (floors.Count > 2)
            {
                Vector3 f2LightPos = isPipelineV4 ? PickSafeInteriorLightLocalPos(data, 2, ox, oz, cs, fh) : new Vector3(-1.5f, fh * 2f + 2.75f, 1.0f);
                CreateInteriorEmergencyLight(
                    lightsRoot.transform,
                    $"Light_{buildingId}_F2",
                    f2LightPos,
                    new Color(0.84f, 0.91f, 1.0f),
                    isPipelineV4 ? 1.8f : 4.2f,
                    isPipelineV4 ? 7.8f : 11.0f,
                    castShadows: false);
            }
        }

        // J) Dynamic Room-Based Enemy Spawn Zone
        if (!skipEnemySpawnZone)
        {
            ConfigureDynamicEnemySpawnZone(buildingRoot, data, roomWalkableWorld, enemyIdBase, overrideRootName, overrideMinEnemies, overrideMaxEnemies);
        }

        return (moduleCount, lootCount, isMainPoi ? beacon : null, buildingRoot);
    }

    private static (int modules, int lootCrates, GameObject buildingRoot) CompileWalkableBuildingInstance(
        Transform parent,
        Dictionary<string, object> inst,
        Dictionary<string, object> archData,
        Dictionary<string, Material> mats,
        int enemyIdBase,
        Terrain terrain,
        List<(string kind, string surface, float width, List<Vector2> pts)> roadPolylines,
        ref int medCrateOrdinal,
        ref int techVehicleOrdinal,
        ref int techHighValueOrdinal,
        ref int techStandardOrdinal,
        ref int supplyCrateOrdinal,
        List<V4TerraceCandidate> outTerraceCandidates = null,
        List<Vector2> outExteriorDoors = null)
    {
        string instId = Str(inst["id"]);
        var centerArr = (List<object>)inst["center"];
        float cx = Num(centerArr[0]);
        float cz = Num(centerArr[1]);
        float rotY = inst.TryGetValue("rotationY", out object rObj) && rObj != null ? Num(rObj) : 0f;
        bool mirrorX = inst.TryGetValue("mirrorX", out object mxObj) && mxObj != null && Convert.ToBoolean(mxObj, CultureInfo.InvariantCulture);
        bool mirrorZ = inst.TryGetValue("mirrorZ", out object mzObj) && mzObj != null && Convert.ToBoolean(mzObj, CultureInfo.InvariantCulture);
        string paletteId = inst.TryGetValue("paletteId", out object palObj) && palObj != null ? Str(palObj) : string.Empty;
        string damageLevel = inst.TryGetValue("damageLevel", out object dmgObj) && dmgObj != null ? Str(dmgObj) : "intact";
        int clutterSeed = inst.TryGetValue("clutterSeed", out object csObj) && csObj != null ? Int(csObj) : Math.Abs(instId.GetHashCode());

        // Mirror grid/openings/stairs strictly in data model (ZERO negative Transform scale!)
        Dictionary<string, object> instanceData = MirrorBuildingData(archData, mirrorX, mirrorZ);
        instanceData["worldPlacement"] = new Dictionary<string, object>
        {
            { "centerX", cx },
            { "baseY", 0f },
            { "centerZ", cz },
            { "rotationY", rotY },
        };

        // Deterministic staggered household enemy spawn (~30% of residential archetypes, 1-2 for Doppelhaus/MFH)
        string archId = Str(archData["buildingId"]);
        double spawnChance = 0.30;
        int jsonMax = 1;
        if (archData.TryGetValue("enemySpawnZones", out object ezObj) && ezObj is Dictionary<string, object> ezDict)
        {
            if (ezDict.TryGetValue("spawnChance", out object scObj) && scObj != null) spawnChance = Num(scObj);
            if (ezDict.TryGetValue("buildingMaxEnemies", out object bmObj) && bmObj != null) jsonMax = Math.Max(1, Int(bmObj));
        }
        var spawnRng = new System.Random(clutterSeed ^ 0x51A7E3);
        bool hasEnemies = spawnRng.NextDouble() < spawnChance;
        bool isLargeHouse = archId.IndexOf("doppelhaus", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            archId.IndexOf("mfh", StringComparison.OrdinalIgnoreCase) >= 0;
        int minE = hasEnemies ? 1 : 0;
        int maxE = hasEnemies ? (isLargeHouse ? Math.Max(2, jsonMax) : 1) : 0;

        string rootName = $"Walkable_{instId}";
        (int mods, int crates, _, GameObject root) = CompileBuilding(
            parent,
            instanceData,
            mats,
            enemyIdBase: enemyIdBase,
            isMainPoi: false,
            terrain: terrain,
            ref medCrateOrdinal, ref techVehicleOrdinal, ref techHighValueOrdinal, ref techStandardOrdinal, ref supplyCrateOrdinal,
            isPipelineV4: true,
            roadPolylines: roadPolylines,
            isResidentialArchetype: true,
            overrideRootName: rootName,
            overridePaletteId: paletteId,
            overrideDamageLevel: damageLevel,
            overrideClutterSeed: clutterSeed,
            skipEnemySpawnZone: !hasEnemies,
            overrideMinEnemies: minE,
            overrideMaxEnemies: maxE,
            outTerraceCandidates: outTerraceCandidates,
            outExteriorDoors: outExteriorDoors);

        if (root != null)
        {
            // RTX 3070 draw-call & repo-size guardrail: rely on shared GPU-instanced FBX meshes + Static Batching
            // (zero duplicated 492 MB YAML mesh bundles!) and keep clear window glass shadow-free.
            foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.sharedMaterial != null && mr.sharedMaterial.name.IndexOf("WindowGlass_Clear", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            // Distance-cull interior props & clutter renderers beyond ~45m while keeping colliders intact for physics/NavMesh
            foreach (string subName in new[] { "InteriorProps", "InteriorClutter" })
            {
                Transform subTf = root.transform.Find(subName);
                if (subTf == null) continue;
                Renderer[] rends = subTf.GetComponentsInChildren<Renderer>(true);
                if (rends.Length == 0) continue;
                LODGroup lod = subTf.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(0.024f, rends) });
                lod.RecalculateBounds();
            }
        }

        return (mods, crates, root);
    }

    private static Dictionary<string, object> MirrorBuildingData(Dictionary<string, object> src, bool mirrorX, bool mirrorZ)
    {
        var copy = new Dictionary<string, object>(src);
        if (!mirrorX && !mirrorZ) return copy;

        int gw = Int(src["gridWidth"]);
        int gd = Int(src["gridDepth"]);

        string FlipDir(string d)
        {
            if (string.IsNullOrEmpty(d)) return d;
            string up = d.ToUpperInvariant();
            if (mirrorX)
            {
                if (up == "E") up = "W";
                else if (up == "W") up = "E";
            }
            if (mirrorZ)
            {
                if (up == "N") up = "S";
                else if (up == "S") up = "N";
            }
            return up;
        }

        List<object> MirrorMatrix(List<object> rows)
        {
            var newRows = new List<object>(rows.Count);
            for (int z = 0; z < rows.Count; z++)
            {
                int sz = mirrorZ ? (rows.Count - 1 - z) : z;
                var srcRow = (List<object>)rows[sz];
                var dstRow = new List<object>(srcRow.Count);
                for (int x = 0; x < srcRow.Count; x++)
                {
                    int sx = mirrorX ? (srcRow.Count - 1 - x) : x;
                    dstRow.Add(srcRow[sx]);
                }
                newRows.Add(dstRow);
            }
            return newRows;
        }

        var srcFloors = (List<object>)src["floors"];
        var dstFloors = new List<object>(srcFloors.Count);
        foreach (object fo in srcFloors)
        {
            var fl = (Dictionary<string, object>)fo;
            var nfl = new Dictionary<string, object>(fl);
            nfl["tiles"] = MirrorMatrix((List<object>)fl["tiles"]);
            nfl["roomGrid"] = MirrorMatrix((List<object>)fl["roomGrid"]);

            if (fl.TryGetValue("openings", out object opsObj) && opsObj is List<object> opsList)
            {
                var nOps = new List<object>(opsList.Count);
                foreach (object oo in opsList)
                {
                    var op = (Dictionary<string, object>)oo;
                    var nop = new Dictionary<string, object>(op);
                    int ox = Int(op["x"]);
                    int oz = Int(op["z"]);
                    nop["x"] = mirrorX ? (gw - 1 - ox) : ox;
                    nop["z"] = mirrorZ ? (gd - 1 - oz) : oz;
                    nop["dir"] = FlipDir(Str(op["dir"]));
                    nOps.Add(nop);
                }
                nfl["openings"] = nOps;
            }

            if (fl.TryGetValue("anchors", out object ancObj) && ancObj is List<object> ancList)
            {
                var nAnc = new List<object>(ancList.Count);
                foreach (object ao in ancList)
                {
                    var an = (Dictionary<string, object>)ao;
                    var nan = new Dictionary<string, object>(an);
                    int ax = Int(an["x"]);
                    int az = Int(an["z"]);
                    nan["x"] = mirrorX ? (gw - 1 - ax) : ax;
                    nan["z"] = mirrorZ ? (gd - 1 - az) : az;
                    nAnc.Add(nan);
                }
                nfl["anchors"] = nAnc;
            }
            dstFloors.Add(nfl);
        }
        copy["floors"] = dstFloors;

        if (src.TryGetValue("stairs", out object stObj) && stObj is List<object> stList)
        {
            var nStairs = new List<object>(stList.Count);
            List<object> FlipCell(List<object> c) => new List<object>
            {
                mirrorX ? (gw - 1 - Int(c[0])) : Int(c[0]),
                mirrorZ ? (gd - 1 - Int(c[1])) : Int(c[1]),
            };
            foreach (object so in stList)
            {
                var st = (Dictionary<string, object>)so;
                var nst = new Dictionary<string, object>(st);
                if (st.TryGetValue("direction", out object dirObj) && dirObj != null)
                    nst["direction"] = FlipDir(Str(dirObj));
                if (st.TryGetValue("bottomEntryCell", out object bcObj) && bcObj is List<object> bc)
                    nst["bottomEntryCell"] = FlipCell(bc);
                if (st.TryGetValue("topLandingCell", out object tcObj) && tcObj is List<object> tc)
                    nst["topLandingCell"] = FlipCell(tc);
                if (st.TryGetValue("runCells", out object rcObj) && rcObj is List<object> rcList)
                {
                    var nrc = new List<object>(rcList.Count);
                    foreach (object rco in rcList)
                    {
                        nrc.Add(FlipCell((List<object>)rco));
                    }
                    nst["runCells"] = nrc;
                }
                nStairs.Add(nst);
            }
            copy["stairs"] = nStairs;
        }

        return copy;
    }

    private static void ApplyArchetypePaletteOverride(
        string paletteId,
        ref string groundMatName,
        ref string upperMatName,
        ref string roofMatName,
        ref string frameMatName)
    {
        switch (paletteId)
        {
            case "clinker_terracotta":
                groundMatName = "Mat_V4_Clinker_Aged";
                upperMatName = "Mat_V4_Clinker_Aged";
                roofMatName = "Mat_V4_RoofTiles_Mossy";
                frameMatName = "Mat_Trim_WhitePVC";
                break;
            case "warmsand_slate":
                groundMatName = "Mat_V4_Plaster_WarmSand";
                upperMatName = "Mat_V4_Plaster_WarmSand";
                roofMatName = "Mat_V4_RoofSlate_Weathered";
                frameMatName = "Mat_Trim_WhitePVC";
                break;
            case "cream_brown":
                groundMatName = "Mat_V4_Plaster_OldTownCream";
                upperMatName = "Mat_V4_Plaster_OldTownCream";
                roofMatName = "Mat_V4_RoofTiles_WeatheredBrown";
                frameMatName = "Mat_Trim_WarmWood";
                break;
            case "sage_slate":
                groundMatName = "Mat_V4_Plaster_MutedSage";
                upperMatName = "Mat_V4_Plaster_OldTownCream";
                roofMatName = "Mat_V4_RoofSlate_Weathered";
                frameMatName = "Mat_Trim_WhitePVC";
                break;
            case "clinker_dark_slate":
                groundMatName = "Mat_V4_Clinker_DarkBrown";
                upperMatName = "Mat_V4_Plaster_WarmSand";
                roofMatName = "Mat_V4_RoofSlate_Weathered";
                frameMatName = "Mat_Trim_WhitePVC";
                break;
            case "concrete_flat":
                groundMatName = "Mat_Concrete";
                upperMatName = "Mat_Concrete";
                roofMatName = "Mat_Roof_BitumenFlat";
                frameMatName = "Mat_Trim_Zinc";
                break;
            case "timber_shed":
                groundMatName = "Mat_ShedDoorWood";
                upperMatName = "Mat_V4_Interior_WoodWorn";
                roofMatName = "Mat_V4_RoofSlate_Weathered";
                frameMatName = "Mat_Trim_WarmWood";
                break;
        }
    }

    private static string MapToV4MaterialName(string orig, Dictionary<string, Material> mats)
    {
        if (string.IsNullOrEmpty(orig)) return orig;
        string candidate = orig switch
        {
            "Mat_Plaster" => "Mat_V4_Plaster_Weathered",
            "Mat_Plaster_WarmSand" => "Mat_V4_Plaster_WarmSand",
            "Mat_Plaster_MutedSage" => "Mat_V4_Plaster_MutedSage",
            "Mat_Plaster_OldTownCream" => "Mat_V4_Plaster_OldTownCream",
            "Mat_ClinkerBrick" => "Mat_V4_Clinker_Aged",
            "Mat_Clinker_DarkBrown" => "Mat_V4_Clinker_DarkBrown",
            "Mat_RoofTiles_Terracotta" => "Mat_V4_RoofTiles_Mossy",
            "Mat_RoofTiles_WeatheredBrown" => "Mat_V4_RoofTiles_WeatheredBrown",
            "Mat_RoofSlate" => "Mat_V4_RoofSlate_Weathered",
            "Mat_Interior_WallPlaster" => "Mat_V4_Interior_WallPeeling",
            "Mat_Interior_WallWarm" => "Mat_V4_Interior_WallWarm",
            "Mat_Interior_WallSage" => "Mat_V4_Interior_WallSage",
            "Mat_Interior_WallCool" => "Mat_V4_Interior_WallCool",
            "Mat_Interior_WoodFloor" => "Mat_V4_Interior_WoodWorn",
            _ => orig
        };
        return mats.ContainsKey(candidate) ? candidate : orig;
    }

    private static GameObject BuildFoundationPlinthMesh(
        Transform parent,
        string rootName,
        string[][] f0Tiles,
        int gw,
        int gd,
        float ox,
        float oz,
        float cs,
        float localBottomY,
        Material mat)
    {
        const float topY = 0.02f;
        const float inset = 0.06f;
        if (localBottomY >= topY - 0.1f) localBottomY = -1.40f;

        var verts = new List<Vector3>(256);
        var uvs = new List<Vector2>(256);
        var tris = new List<int>(384);

        void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
        }

        float h = topY - localBottomY;
        for (int z = 0; z < gd; z++)
        {
            for (int x = 0; x < gw; x++)
            {
                if (f0Tiles[z][x] == "0") continue;
                bool outS = z == 0 || f0Tiles[z - 1][x] == "0";
                bool outN = z == gd - 1 || f0Tiles[z + 1][x] == "0";
                bool outW = x == 0 || f0Tiles[z][x - 1] == "0";
                bool outE = x == gw - 1 || f0Tiles[z][x + 1] == "0";
                if (!outS && !outN && !outW && !outE) continue;

                float x0 = ox + x * cs + (outW ? inset : 0f);
                float x1 = ox + (x + 1) * cs - (outE ? inset : 0f);
                float z0 = oz + z * cs + (outS ? inset : 0f);
                float z1 = oz + (z + 1) * cs - (outN ? inset : 0f);
                float u0 = 0f, u1 = cs * 0.4f, v0 = 0f, v1 = h * 0.4f;

                if (outS)
                    AddQuad(new Vector3(x0, localBottomY, z0), new Vector3(x0, topY, z0), new Vector3(x1, topY, z0), new Vector3(x1, localBottomY, z0),
                        new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
                if (outN)
                    AddQuad(new Vector3(x1, localBottomY, z1), new Vector3(x1, topY, z1), new Vector3(x0, topY, z1), new Vector3(x0, localBottomY, z1),
                        new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
                if (outW)
                    AddQuad(new Vector3(x0, localBottomY, z1), new Vector3(x0, topY, z1), new Vector3(x0, topY, z0), new Vector3(x0, localBottomY, z0),
                        new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
                if (outE)
                    AddQuad(new Vector3(x1, localBottomY, z0), new Vector3(x1, topY, z0), new Vector3(x1, topY, z1), new Vector3(x1, localBottomY, z1),
                        new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0));
            }
        }
        if (verts.Count == 0) return null;

        var mesh = new Mesh { name = $"FoundationPlinth_{rootName}" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        PersistGeneratedV4Mesh(mesh, EditorSceneManager.GetActiveScene().name);

        var go = new GameObject("FoundationPlinth_Mesh");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.On;
        mr.receiveShadows = true;
        return go;
    }

    private static List<(int x, int z, int w, int d)> DecomposeOccupiedCellsIntoRects(string[][] tiles, int gw, int gd)
    {
        var used = new bool[gd, gw];
        var rects = new List<(int x, int z, int w, int d)>();
        for (int z = 0; z < gd; z++)
        {
            for (int x = 0; x < gw; x++)
            {
                if (used[z, x] || tiles[z][x] == "0") continue;
                int w = 1;
                while (x + w < gw && !used[z, x + w] && tiles[z][x + w] != "0") w++;
                int d = 1;
                bool canGrow = true;
                while (z + d < gd && canGrow)
                {
                    for (int kx = x; kx < x + w; kx++)
                    {
                        if (used[z + d, kx] || tiles[z + d][kx] == "0") { canGrow = false; break; }
                    }
                    if (canGrow) d++;
                }
                for (int kz = z; kz < z + d; kz++)
                    for (int kx = x; kx < x + w; kx++)
                        used[kz, kx] = true;
                rects.Add((x, z, w, d));
            }
        }
        return rects;
    }

    private static bool IsPointOnAnyAsphaltRoad(Vector2 pt, List<(string kind, string surface, float width, List<Vector2> pts)> roads, float pad)
    {
        if (roads == null) return false;
        for (int ri = 0; ri < roads.Count; ri++)
        {
            var rd = roads[ri];
            if (rd.kind != "main_road" && rd.kind != "side_street") continue;
            float lim = rd.width * 0.5f + pad;
            for (int si = 0; si < rd.pts.Count - 1; si++)
            {
                if (DistToSegment2D(pt, rd.pts[si], rd.pts[si + 1]) < lim) return true;
            }
        }
        return false;
    }

    private static Vector3 PickSafeInteriorLightLocalPos(Dictionary<string, object> data, int floorIdx, float ox, float oz, float cs, float fh)
    {
        int gw = Int(data["gridWidth"]);
        int gd = Int(data["gridDepth"]);
        var floors = (List<object>)data["floors"];
        if (floorIdx < 0 || floorIdx >= floors.Count) return new Vector3(0f, floorIdx * fh + 2.75f, 0f);
        var fl = (Dictionary<string, object>)floors[floorIdx];
        var tiles = ReadStringMatrix((List<object>)fl["tiles"]);

        float bestScore = -1f;
        Vector3 bestPos = new Vector3(0f, floorIdx * fh + 2.85f, 0f);
        for (int z = 0; z < gd; z++)
        {
            for (int x = 0; x < gw; x++)
            {
                if (tiles[z][x] != "F") continue;
                float distToEdge = Mathf.Min(Mathf.Min(x + 0.5f, gw - (x + 0.5f)), Mathf.Min(z + 0.5f, gd - (z + 0.5f))) * cs;
                // Prefer cells >= 1.8m from any exterior edge or "0" cutout
                float minCutout = distToEdge;
                for (int kz = 0; kz < gd; kz++)
                {
                    for (int kx = 0; kx < gw; kx++)
                    {
                        if (tiles[kz][kx] != "0") continue;
                        float d0 = Vector2.Distance(new Vector2(x, z), new Vector2(kx, kz)) * cs;
                        if (d0 < minCutout) minCutout = d0;
                    }
                }
                if (minCutout > bestScore)
                {
                    bestScore = minCutout;
                    bestPos = new Vector3(ox + (x + 0.5f) * cs, floorIdx * fh + 2.85f, oz + (z + 0.5f) * cs);
                }
            }
        }
        return bestPos;
    }

    private static void CombineBuildingStaticShell(GameObject buildingRoot)
    {
        Transform structRoot = buildingRoot.transform.Find("Structure");
        if (structRoot == null) return;

        var buckets = new Dictionary<(string bucket, Material mat), List<(CombineInstance ci, bool addCollider, bool notWalkable)>>();
        var modulesToDestroy = new HashSet<GameObject>();
        Matrix4x4 structInv = structRoot.worldToLocalMatrix;

        string ClassifyShellModule(string name, out bool addCollider, out bool notWalkable)
        {
            addCollider = false;
            notWalkable = false;
            if (name.StartsWith("ExtWall_", StringComparison.Ordinal)) { addCollider = true; return "ExtWall"; }
            if (name.StartsWith("IntWall_", StringComparison.Ordinal)) { addCollider = true; return "IntWall"; }
            if (name.StartsWith("Floor_", StringComparison.Ordinal)) { addCollider = true; return "Floor"; }
            if (name.StartsWith("Ceiling_", StringComparison.Ordinal)) { addCollider = true; return "Ceil"; }
            if (name.StartsWith("Roof_", StringComparison.Ordinal)) { addCollider = true; notWalkable = true; return "Roof"; }
            if (name.StartsWith("Corner_", StringComparison.Ordinal) ||
                name.StartsWith("Gutter_", StringComparison.Ordinal) ||
                name.StartsWith("BeltCornice_", StringComparison.Ordinal) ||
                name.StartsWith("Parapet_", StringComparison.Ordinal) ||
                name.StartsWith("Downspout_", StringComparison.Ordinal))
            {
                return "Trim";
            }
            return null;
        }

        // Collect ONLY direct children of Floor_* and Roof (preserving DoorLeaf_*, Stair_*, StairRampCollider_*, Railing_*, EntranceSteps_*, FoundationPlinth_Mesh, PoiRoof_*)
        var candidates = new List<Transform>();
        foreach (Transform group in structRoot)
        {
            if (group.name.StartsWith("Floor_", StringComparison.Ordinal) || group.name == "Roof")
            {
                foreach (Transform mod in group)
                {
                    candidates.Add(mod);
                }
            }
        }

        foreach (Transform mod in candidates)
        {
            string bucket = ClassifyShellModule(mod.name, out bool addCol, out bool notWalk);
            if (bucket == null) continue;
            modulesToDestroy.Add(mod.gameObject);

            foreach (MeshFilter mf in mod.GetComponentsInChildren<MeshFilter>(false))
            {
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mf.sharedMesh == null) continue;
                Mesh sm = mf.sharedMesh;
                Material[] smats = mr.sharedMaterials;
                Matrix4x4 xform = structInv * mf.transform.localToWorldMatrix;

                int subCount = Math.Min(sm.subMeshCount, smats.Length);
                for (int si = 0; si < subCount; si++)
                {
                    Material mat = smats[si];
                    if (mat == null) continue;
                    var key = (bucket, mat);
                    if (!buckets.TryGetValue(key, out var list))
                    {
                        list = new List<(CombineInstance, bool, bool)>();
                        buckets[key] = list;
                    }
                    list.Add((new CombineInstance
                    {
                        mesh = sm,
                        subMeshIndex = si,
                        transform = xform
                    }, addCol, notWalk));
                }
            }
        }

        if (buckets.Count == 0) return;

        Transform combinedParent = CreateChild(structRoot, "CombinedShell").transform;
        int cIdx = 0;
        foreach (var kv in buckets)
        {
            string bucket = kv.Key.bucket;
            Material mat = kv.Key.mat;
            var entries = kv.Value;
            if (entries.Count == 0) continue;

            var cis = new CombineInstance[entries.Count];
            long vertEstimate = 0;
            bool needCol = false;
            bool needNotWalk = false;
            for (int i = 0; i < entries.Count; i++)
            {
                cis[i] = entries[i].ci;
                if (entries[i].ci.mesh != null) vertEstimate += entries[i].ci.mesh.vertexCount;
                if (entries[i].addCollider) needCol = true;
                if (entries[i].notWalkable) needNotWalk = true;
            }

            var combinedMesh = new Mesh { name = $"CombinedShell_{buildingRoot.name}_{bucket}_{cIdx}" };
            if (vertEstimate > 65000) combinedMesh.indexFormat = IndexFormat.UInt32;
            combinedMesh.CombineMeshes(cis, mergeSubMeshes: true, useMatrices: true, hasLightmapData: false);
            combinedMesh.RecalculateBounds();
            PersistGeneratedV4Mesh(combinedMesh, EditorSceneManager.GetActiveScene().name);

            var go = new GameObject($"CombinedShell_{bucket}_{mat.name}_{cIdx}");
            go.transform.SetParent(combinedParent, false);
            go.AddComponent<MeshFilter>().sharedMesh = combinedMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = string.Equals(mat.name, "Mat_WindowGlass_Clear", StringComparison.OrdinalIgnoreCase)
                ? ShadowCastingMode.Off
                : ShadowCastingMode.On;
            mr.receiveShadows = true;
            if (needCol)
            {
                MeshCollider mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = combinedMesh;
                mc.convex = false;
            }
            MarkStaticModule(go);
            if (needNotWalk) MarkNotWalkableNavMeshModifier(go);
            cIdx++;
        }

        foreach (GameObject oldMod in modulesToDestroy)
        {
            UnityEngine.Object.DestroyImmediate(oldMod);
        }
    }

    private static void PopulateInteriorDetailClutterV4(
        Transform clutterRoot,
        Dictionary<string, object> data,
        float ox,
        float oz,
        float cs,
        float fh,
        Dictionary<string, Material> mats,
        System.Random rng,
        Dictionary<int, List<DoorClearanceSpec>> doorClearancesPerFloor = null)
    {
        int gw = Int(data["gridWidth"]);
        int gd = Int(data["gridDepth"]);
        var floors = (List<object>)data["floors"];
        string[] floorClutter =
        {
            $"{PropRoot}/Prop_Clutter_Papers_V4.fbx",
            $"{PropRoot}/Prop_Clutter_BottlesCans_V4.fbx",
            $"{PropRoot}/Prop_Clutter_DebrisGlass_V4.fbx",
        };
        string lampFbx = $"{PropRoot}/Prop_CeilingLamp_V4.fbx";
        string posterFbx = $"{PropRoot}/Prop_WallPosterBoard_V4.fbx";
        bool hasLamp = File.Exists(lampFbx);
        bool hasPoster = File.Exists(posterFbx);

        int idx = 0;
        for (int fi = 0; fi < floors.Count; fi++)
        {
            var fl = (Dictionary<string, object>)floors[fi];
            int floorIdx = Int(fl["floorIndex"]);
            float fy = floorIdx * fh;
            var tiles = ReadStringMatrix((List<object>)fl["tiles"]);
            var rgrid = ReadStringMatrix((List<object>)fl["roomGrid"]);
            string[][] nextTiles = (fi + 1 < floors.Count)
                ? ReadStringMatrix((List<object>)((Dictionary<string, object>)floors[fi + 1])["tiles"])
                : null;
            List<DoorClearanceSpec> floorDoors =
                (doorClearancesPerFloor != null && doorClearancesPerFloor.TryGetValue(floorIdx, out var dList))
                    ? dList
                    : null;

            var openingsLookup = new Dictionary<(int, int, string), string>();
            if (fl.TryGetValue("openings", out object opsObj) && opsObj is List<object> opsList)
            {
                foreach (object oo in opsList)
                {
                    var op = (Dictionary<string, object>)oo;
                    openingsLookup[(Int(op["x"]), Int(op["z"]), Str(op["dir"]))] = Str(op["kind"]);
                }
            }

            var roomCells = new Dictionary<string, List<(int x, int z)>>();
            for (int z = 0; z < gd; z++)
            {
                for (int x = 0; x < gw; x++)
                {
                    if (tiles[z][x] != "F") continue;
                    string rid = rgrid[z][x];
                    if (string.IsNullOrEmpty(rid) || rid == "stairwell") continue;
                    if (!roomCells.TryGetValue(rid, out var cl)) { cl = new List<(int, int)>(); roomCells[rid] = cl; }
                    cl.Add((x, z));
                }
            }

            foreach (var rkv in roomCells)
            {
                string rid = rkv.Key;
                var cells = rkv.Value;
                if (cells.Count < 2) continue;

                // 1) Hanging Ceiling Lamp centered in room (skip any cell directly beneath upper STAIR_VOID where no ceiling slab exists!)
                if (hasLamp && cells.Count >= 4)
                {
                    float avgX = 0f, avgZ = 0f;
                    foreach (var c in cells) { avgX += c.x; avgZ += c.z; }
                    int pickIdx = -1;
                    float bestD = float.MaxValue;
                    avgX /= cells.Count; avgZ /= cells.Count;
                    for (int i = 0; i < cells.Count; i++)
                    {
                        var cc = cells[i];
                        if (nextTiles != null && nextTiles[cc.z][cc.x] == "STAIR_VOID") continue;
                        float dd = (cc.x - avgX) * (cc.x - avgX) + (cc.z - avgZ) * (cc.z - avgZ);
                        if (dd < bestD) { bestD = dd; pickIdx = i; }
                    }
                    if (pickIdx >= 0)
                    {
                        var lc = cells[pickIdx];
                        Vector3 lPos = new Vector3(ox + (lc.x + 0.5f) * cs, fy + fh - 0.16f, oz + (lc.z + 0.5f) * cs);
                        GameObject lampGo = SpawnModule(lampFbx, $"CeilLamp_{floorIdx}_{rid}", clutterRoot, lPos, Quaternion.Euler(0f, (idx % 2) * 90f, 0f), mats, addCollider: false);
                        foreach (Renderer rr in lampGo.GetComponentsInChildren<Renderer>(true)) rr.shadowCastingMode = ShadowCastingMode.Off;
                        MarkStaticModule(lampGo);
                        idx++;
                    }
                }

                // 2) Non-colliding floor clutter (papers, bottles/cans, glass debris — 0 NavMesh blockade!)
                if (rng.NextDouble() < 0.72)
                {
                    var fc = cells[rng.Next(cells.Count)];
                    string fbx = floorClutter[rng.Next(floorClutter.Length)];
                    if (File.Exists(fbx))
                    {
                        Vector3 jOff = new Vector3((float)(rng.NextDouble() * 0.7 - 0.35), 0.004f, (float)(rng.NextDouble() * 0.7 - 0.35));
                        Vector3 cPos = new Vector3(ox + (fc.x + 0.5f) * cs, fy, oz + (fc.z + 0.5f) * cs) + jOff;
                        GameObject clGo = SpawnModule(fbx, $"Clutter_{floorIdx}_{rid}_{idx}", clutterRoot, cPos, Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
                        foreach (Renderer rr in clGo.GetComponentsInChildren<Renderer>(true)) rr.shadowCastingMode = ShadowCastingMode.Off;
                        MarkStaticModule(clGo);
                        idx++;
                    }
                }

                // 3) Flush wall poster board on a solid interior wall face (Issues #78 & #84: exact CompileBuilding wall predicate,
                //    bidirectional opening check, flush against WT_INT*0.5=0.09m face, and clear of DoorClearanceSpec & swung leaves!)
                if (hasPoster && cells.Count >= 4 && rng.NextDouble() < 0.45)
                {
                    bool placedPoster = false;
                    (string dir, int dx, int dz, float yaw)[] dirs =
                    {
                        ("N", 0, 1, 180f), ("S", 0, -1, 0f), ("E", 1, 0, 270f), ("W", -1, 0, 90f)
                    };
                    foreach (var cell in cells)
                    {
                        if (placedPoster) break;
                        foreach (var wd in dirs)
                        {
                            int nx = cell.x + wd.dx;
                            int nz = cell.z + wd.dz;
                            bool isSolidInt =
                                nx >= 0 && nx < gw && nz >= 0 && nz < gd &&
                                tiles[nz][nx] == "F" &&
                                !string.IsNullOrEmpty(rgrid[nz][nx]) &&
                                rgrid[nz][nx] != rid &&
                                rgrid[nz][nx] != "stairwell";
                            if (!isSolidInt) continue;
                            if (!string.IsNullOrEmpty(GetEdgeOpeningKind(cell.x, cell.z, wd.dir, gw, gd, openingsLookup))) continue;

                            // WT_INT = 0.18m -> inner wall surface sits at 0.09m from cell edge; 0.095m leaves 5mm against Z-fighting.
                            Vector3 pPos = new Vector3(
                                ox + (cell.x + 0.5f) * cs + wd.dx * (cs * 0.5f - 0.095f),
                                fy + 1.48f,
                                oz + (cell.z + 0.5f) * cs + wd.dz * (cs * 0.5f - 0.095f));

                            if (floorDoors != null && floorDoors.Count > 0)
                            {
                                const float posterHalfW = 0.58f;
                                Vector2 pMid = new Vector2(pPos.x, pPos.z);
                                Vector2 pTan = new Vector2(-wd.dz, wd.dx);
                                Vector2 pLeft = pMid - pTan * posterHalfW;
                                Vector2 pRight = pMid + pTan * posterHalfW;
                                bool blockedByDoor = false;
                                for (int di = 0; di < floorDoors.Count; di++)
                                {
                                    DoorClearanceSpec d = floorDoors[di];
                                    Vector2 dc = new Vector2(d.CenterLocal.x, d.CenterLocal.z);
                                    Vector2 dt = new Vector2(d.TangentLocal.x, d.TangentLocal.z);
                                    Vector2 dn = new Vector2(d.NormalLocal.x, d.NormalLocal.z);
                                    Vector2 h2 = new Vector2(d.HingeLocal.x, d.HingeLocal.z);
                                    Vector2 tip2 = new Vector2(d.LeafTipLocal.x, d.LeafTipLocal.z);

                                    foreach (Vector2 sample in new[] { pLeft, pMid, pRight })
                                    {
                                        Vector2 rel = sample - dc;
                                        if (Mathf.Abs(Vector2.Dot(rel, dt)) < 0.88f && Mathf.Abs(Vector2.Dot(rel, dn)) < 0.65f)
                                        {
                                            blockedByDoor = true;
                                            break;
                                        }
                                        if (DistToSegment2D(sample, h2, tip2) < 0.28f)
                                        {
                                            blockedByDoor = true;
                                            break;
                                        }
                                    }
                                    if (blockedByDoor) break;
                                }
                                if (blockedByDoor) continue;
                            }

                            GameObject postGo = SpawnModule(posterFbx, $"Poster_{floorIdx}_{rid}", clutterRoot, pPos, Quaternion.Euler(0f, wd.yaw, 0f), mats, addCollider: false);
                            foreach (Renderer rr in postGo.GetComponentsInChildren<Renderer>(true)) rr.shadowCastingMode = ShadowCastingMode.Off;
                            MarkStaticModule(postGo);
                            placedPoster = true;
                            idx++;
                            break;
                        }
                    }
                }
            }
        }
    }

    private struct DoorClearanceSpec
    {
        public Vector3 CenterLocal;
        public Vector3 NormalLocal;
        public Vector3 TangentLocal;
        public Vector3 HingeLocal;
        public Vector3 LeafTipLocal;
        public int FloorIndex;
        public bool IsExterior;
    }

    private static bool IsCorridorOrStairCell(
        int x,
        int z,
        int gw,
        int gd,
        string[][] tiles,
        string[][] rgrid,
        Dictionary<(int, int, string), string> openings,
        HashSet<(int x, int z)> stairCells)
    {
        if (x < 0 || x >= gw || z < 0 || z >= gd) return false;
        string t = tiles[z][x];
        if (t.StartsWith("STAIR_", StringComparison.Ordinal)) return true;
        if (stairCells != null && stairCells.Contains((x, z))) return true;
        string rid = rgrid[z][x] ?? string.Empty;
        if (rid == "corridor" || rid == "stairwell" || rid == "school_hall") return true;

        // Also check if this cell borders a stair railing or adjacent STAIR_VOID / STAIR_TOP / STAIR_RUN
        foreach (var kv in DirInfo)
        {
            if (openings.TryGetValue((x, z, kv.Key), out string opk) && opk == "RAILING") return true;
            int nx = x + kv.Value.dx;
            int nz = z + kv.Value.dz;
            if (nx >= 0 && nx < gw && nz >= 0 && nz < gd)
            {
                string opp = kv.Key == "N" ? "S" : kv.Key == "S" ? "N" : kv.Key == "E" ? "W" : "E";
                if (openings.TryGetValue((nx, nz, opp), out string opk2) && opk2 == "RAILING") return true;
                string nt = tiles[nz][nx];
                if (nt == "STAIR_VOID" || nt == "STAIR_TOP" || nt.StartsWith("STAIR_RUN", StringComparison.Ordinal))
                    return true;
            }
        }
        return false;
    }

    private static bool ShouldInteriorDoorSwingIntoCellA(
        int ax,
        int az,
        int bx,
        int bz,
        int gw,
        int gd,
        string[][] tiles,
        string[][] rgrid,
        Dictionary<(int, int, string), string> openings,
        Dictionary<string, int> roomCellCounts,
        HashSet<(int x, int z)> stairCells)
    {
        bool aTight = IsCorridorOrStairCell(ax, az, gw, gd, tiles, rgrid, openings, stairCells);
        bool bTight = IsCorridorOrStairCell(bx, bz, gw, gd, tiles, rgrid, openings, stairCells);
        // Hard BUG-022 rule: NEVER swing an interior door into a corridor, stairwell, or stair-adjacent landing!
        if (aTight && !bTight) return false; // Swing into B (the room!)
        if (bTight && !aTight) return true;  // Swing into A (the room!)

        // If both sides are rooms (or both corridors), swing into the room with more space
        string ra = rgrid[az][ax] ?? string.Empty;
        string rb = rgrid[bz][bx] ?? string.Empty;
        int cntA = roomCellCounts.TryGetValue(ra, out int ca) ? ca : 1;
        int cntB = roomCellCounts.TryGetValue(rb, out int cb) ? cb : 1;
        if (cntA != cntB) return cntA > cntB;
        return false;
    }

    private static string OppositeGridDir(string dir)
    {
        if (dir == "N") return "S";
        if (dir == "S") return "N";
        if (dir == "E") return "W";
        return "E";
    }

    private static string GridDirFromDelta(int dx, int dz)
    {
        if (dx == 1) return "E";
        if (dx == -1) return "W";
        return dz == 1 ? "N" : "S";
    }

    private static string GetEdgeOpeningKind(
        int cx,
        int cz,
        string dir,
        int gw,
        int gd,
        Dictionary<(int, int, string), string> openings)
    {
        if (cx >= 0 && cx < gw && cz >= 0 && cz < gd && openings.TryGetValue((cx, cz, dir), out string op1))
        {
            return op1;
        }
        var d = DirInfo[dir];
        int nx = cx + d.dx;
        int nz = cz + d.dz;
        if (nx >= 0 && nx < gw && nz >= 0 && nz < gd && openings.TryGetValue((nx, nz, OppositeGridDir(dir)), out string op2))
        {
            return op2;
        }
        return null;
    }

    private static bool IsBlockingOpeningKind(string opKind)
    {
        return opKind == "D_EXT" || opKind == "D_INT" || opKind == "RAILING" || opKind == "OPEN";
    }

    private static bool IsWindowOpeningKind(string opKind)
    {
        return opKind == "WIN" || opKind == "WIN_BROKEN" || opKind == "WIN_BOARDED" || opKind == "WIN_SHOP" || opKind == "SHOP_WIN";
    }

    private static bool HasWallAlongEdge(
        int cx,
        int cz,
        string dir,
        int gw,
        int gd,
        string[][] tiles,
        string[][] rgrid,
        Dictionary<(int, int, string), string> openings)
    {
        if (cx < 0 || cx >= gw || cz < 0 || cz >= gd) return false;
        string t = tiles[cz][cx];
        if (t == "0") return false;
        string op = GetEdgeOpeningKind(cx, cz, dir, gw, gd, openings);
        if (op == "OPEN" || op == "RAILING") return false;

        var d = DirInfo[dir];
        int wx = cx + d.dx;
        int wz = cz + d.dz;
        if (wx < 0 || wx >= gw || wz < 0 || wz >= gd || tiles[wz][wx] == "0") return true;

        string wt = tiles[wz][wx];
        if ((t == "STAIR_VOID") != (wt == "STAIR_VOID")) return true;
        if ((t == "SOLID") != (wt == "SOLID")) return true;

        string ra = rgrid[cz][cx] ?? string.Empty;
        string rb = rgrid[wz][wx] ?? string.Empty;
        return !string.IsNullOrEmpty(ra) && !string.IsNullOrEmpty(rb) && ra != rb;
    }

    private static void ComputeDoorSwingConfiguration(
        int ax,
        int az,
        string edgeDir,
        bool swingIntoCellA,
        bool isExterior,
        int gw,
        int gd,
        string[][] tiles,
        string[][] rgrid,
        Dictionary<(int, int, string), string> openings,
        HashSet<(int x, int z)> stairCells,
        HashSet<(int x, int z)> lootAnchorCells,
        out bool hingeOnRightJamb,
        out float openSwingDeg)
    {
        var dInfo = DirInfo[edgeDir];
        int tx = swingIntoCellA ? ax : (ax + dInfo.dx);
        int tz = swingIntoCellA ? az : (az + dInfo.dz);
        if (tx < 0 || tx >= gw || tz < 0 || tz >= gd)
        {
            hingeOnRightJamb = false;
            openSwingDeg = 93.0f;
            return;
        }

        string targetRoom = rgrid[tz][tx] ?? string.Empty;
        string wallDirFromTarget = swingIntoCellA ? edgeDir : OppositeGridDir(edgeDir);
        var wallDirVec = DirInfo[wallDirFromTarget];

        // edgeRot * (-1, 0, 0) = Left Jamb side; edgeRot * (+1, 0, 0) = Right Jamb side
        Quaternion edgeRot = Quaternion.Euler(0f, dInfo.rotY, 0f);
        Vector3 rightVec = edgeRot * Vector3.right;
        int rdx = Mathf.RoundToInt(rightVec.x);
        int rdz = Mathf.RoundToInt(rightVec.z);

        (int score, float swingDeg) EvaluateSide(int sdx, int sdz)
        {
            string sideDir = GridDirFromDelta(sdx, sdz);
            int nx = tx + sdx;
            int nz = tz + sdz;

            string sideOp = GetEdgeOpeningKind(tx, tz, sideDir, gw, gd, openings);
            bool sideHasOpening = IsBlockingOpeningKind(sideOp);
            bool sideIsOut = nx < 0 || nx >= gw || nz < 0 || nz >= gd || tiles[nz][nx] == "0";
            bool sideIsSolidBlock = !sideIsOut && tiles[nz][nx] == "SOLID";
            bool sideIsStair = !sideIsOut && (
                tiles[nz][nx].StartsWith("STAIR_", StringComparison.Ordinal) ||
                (stairCells != null && stairCells.Contains((nx, nz))));
            bool sideDiffRoom = !sideIsOut && !sideIsSolidBlock && tiles[nz][nx] == "F" && (rgrid[nz][nx] ?? string.Empty) != targetRoom;
            bool sideHasPerpWall =
                sideIsOut ||
                sideIsSolidBlock ||
                (sideDiffRoom && sideOp != "OPEN") ||
                (!sideIsOut && tiles[nz][nx] == "STAIR_VOID" && sideOp != "OPEN");

            // Guard stair-shaft walls and adjacent guardrails so folded door leaves (and their AABBs in CheckH)
            // never overlap Stair_*, StairRampCollider_*, or Railing_* across the partition wall.
            int bwx = nx + wallDirVec.dx;
            int bwz = nz + wallDirVec.dz;
            bool stairWallBehind =
                bwx >= 0 && bwx < gw && bwz >= 0 && bwz < gd &&
                tiles[bwz][bwx].StartsWith("STAIR_", StringComparison.Ordinal);
            bool contIsRailing = GetEdgeOpeningKind(nx, nz, wallDirFromTarget, gw, gd, openings) == "RAILING";
            bool oppIsRailing = GetEdgeOpeningKind(tx + wallDirVec.dx, tz + wallDirVec.dz, sideDir, gw, gd, openings) == "RAILING";
            bool nearStairOrRail = stairWallBehind || contIsRailing || oppIsRailing;

            // Case A: Perpendicular wall immediately next to hinge (WT_EXT=0.28m -> inner ±0.86m; WT_INT=0.18m -> inner ±0.91m).
            // With hinge at ±0.73m and leaf length 1.48m (panel half-thickness 0.039m):
            //   93.0° reaches ±0.846m (clear of ±0.86m ext wall & clear of ±0.76m opening).
            //   94.0° reaches ±0.872m (clear of ±0.91m int wall & clear of ±0.76m opening).
            if (sideHasPerpWall)
            {
                float perpSwing = sideIsOut ? 93.0f : 94.0f;
                if (sideIsStair || nearStairOrRail) return (-50, perpSwing);
                if (sideHasOpening) return (-40, perpSwing);
                return (20, perpSwing);
            }

            // Case B: No perpendicular wall on hinge side (same room or OPEN-connected adjacent cell).
            if (sideOp == "OPEN")
            {
                // Avoid folding the door across an adjacent OPEN passage into another room.
                return (-35, 93.5f);
            }
            if (sideIsStair)
            {
                return (-45, 93.5f);
            }

            bool sideSameRoom = !sideIsOut && tiles[nz][nx] == "F" && (rgrid[nz][nx] ?? string.Empty) == targetRoom;
            if (!sideSameRoom)
            {
                return (-15, 94.0f);
            }
            if (nearStairOrRail)
            {
                return (-40, 94.0f);
            }
            if (lootAnchorCells != null && lootAnchorCells.Contains((nx, nz)))
            {
                // Keep side cells hosting JSON LOOT_* anchors free so loot crates can snap cleanly to walls (CheckG / CheckN).
                return (-30, 94.0f);
            }

            string contOp = GetEdgeOpeningKind(nx, nz, wallDirFromTarget, gw, gd, openings);
            bool contHasBlockingOpening = IsBlockingOpeningKind(contOp);
            bool contHasWindow = IsWindowOpeningKind(contOp);
            bool contHasWall = HasWallAlongEdge(nx, nz, wallDirFromTarget, gw, gd, tiles, rgrid, openings);
            string farSideOp = GetEdgeOpeningKind(nx, nz, sideDir, gw, gd, openings);

            if (contHasWall && !contHasBlockingOpening)
            {
                // Avoid near-kissing a perpendicular door at the far edge of sideCell or an opposing door two cells away
                // that folds into the same shared sideCell along the same wall plane.
                string farWallOp = GetEdgeOpeningKind(nx + sdx, nz + sdz, wallDirFromTarget, gw, gd, openings);
                bool hasNeighborFoldConflict =
                    farSideOp == "D_INT" || farSideOp == "D_EXT" ||
                    farWallOp == "D_INT" || farWallOp == "D_EXT";
                if (hasNeighborFoldConflict)
                {
                    return (contHasWindow ? 24 : 34, 140.0f);
                }

                // Fold almost flat against the continuing wall (handle remains >= 21cm clear of wall casing!).
                float wideSwing = isExterior ? 158.0f : 162.0f;
                return (contHasWindow ? 28 : 40, wideSwing);
            }

            if (contHasBlockingOpening)
            {
                // Adjacent doorway/OPEN along the continuing wall: open generously without blocking it.
                return (5, 122.0f);
            }

            // Open-plan side cell without a continuing wall: tuck wide out of the way unless far edge has an opening.
            if (IsBlockingOpeningKind(farSideOp))
            {
                return (6, 124.0f);
            }
            return (24, 158.0f);
        }

        var left = EvaluateSide(-rdx, -rdz);
        var right = EvaluateSide(rdx, rdz);
        if (right.score > left.score)
        {
            hingeOnRightJamb = true;
            openSwingDeg = right.swingDeg;
        }
        else
        {
            hingeOnRightJamb = false;
            openSwingDeg = left.swingDeg;
        }
    }

    private static bool IsLocalBoxBlockedByDoorsOrStairs(
        Bounds localBox,
        List<DoorClearanceSpec> doors,
        List<Vector3> stairCenters,
        float doorHalfWidth = 0.90f,
        float doorHalfDepth = 1.65f,
        float leafPad = 0.42f,
        float stairClearHalf = 1.15f)
    {
        float minX = localBox.min.x;
        float maxX = localBox.max.x;
        float minZ = localBox.min.z;
        float maxZ = localBox.max.z;

        // 1. Check all stair entry/run/landing clearance zones (BUG-028)
        if (stairCenters != null)
        {
            for (int i = 0; i < stairCenters.Count; i++)
            {
                Vector3 sc = stairCenters[i];
                if (maxX > sc.x - stairClearHalf && minX < sc.x + stairClearHalf &&
                    maxZ > sc.z - stairClearHalf && minZ < sc.z + stairClearHalf)
                {
                    return true;
                }
            }
        }

        // 2. Check bilateral DoorClearanceZone (>= 1.80m wide x 1.65m deep on EACH side of frame) + open door leaf sweep!
        if (doors != null)
        {
            Vector2[] boxPts =
            {
                new Vector2(minX, minZ),
                new Vector2(maxX, minZ),
                new Vector2(minX, maxZ),
                new Vector2(maxX, maxZ),
                new Vector2(0.5f * (minX + maxX), 0.5f * (minZ + maxZ)),
            };
            for (int di = 0; di < doors.Count; di++)
            {
                DoorClearanceSpec d = doors[di];
                Vector2 dc = new Vector2(d.CenterLocal.x, d.CenterLocal.z);
                Vector2 dt = new Vector2(d.TangentLocal.x, d.TangentLocal.z);
                Vector2 dn = new Vector2(d.NormalLocal.x, d.NormalLocal.z);

                // Project box corners onto door (t, n) axes (exact 2D SAT for axis-aligned vs axis-aligned door zone)
                float minT = float.MaxValue, maxT = float.MinValue;
                float minN = float.MaxValue, maxN = float.MinValue;
                for (int pi = 0; pi < 4; pi++)
                {
                    Vector2 rel = boxPts[pi] - dc;
                    float pt = Vector2.Dot(rel, dt);
                    float pn = Vector2.Dot(rel, dn);
                    if (pt < minT) minT = pt;
                    if (pt > maxT) maxT = pt;
                    if (pn < minN) minN = pn;
                    if (pn > maxN) maxN = pn;
                }
                if (maxT > -doorHalfWidth && minT < doorHalfWidth &&
                    maxN > -doorHalfDepth && minN < doorHalfDepth)
                {
                    return true;
                }

                // Also verify clearance from the swung open door leaf segment [HingeLocal, LeafTipLocal]
                Vector2 h2 = new Vector2(d.HingeLocal.x, d.HingeLocal.z);
                Vector2 tip2 = new Vector2(d.LeafTipLocal.x, d.LeafTipLocal.z);
                // Match CheckG's axis-aligned expanded door leaf AABB (+0.18m margin + ~0.10m handle/panel half-extent)
                // so props on either side of a thin partition wall never intersect the wide-open leaf bounds.
                const float leafAabbPad = 0.28f;
                float leafMinX = Mathf.Min(h2.x, tip2.x) - leafAabbPad;
                float leafMaxX = Mathf.Max(h2.x, tip2.x) + leafAabbPad;
                float leafMinZ = Mathf.Min(h2.y, tip2.y) - leafAabbPad;
                float leafMaxZ = Mathf.Max(h2.y, tip2.y) + leafAabbPad;
                if (maxX > leafMinX && minX < leafMaxX && maxZ > leafMinZ && minZ < leafMaxZ)
                {
                    return true;
                }
                for (int pi = 0; pi < boxPts.Length; pi++)
                {
                    if (DistToSegment2D(boxPts[pi], h2, tip2) < leafPad)
                    {
                        return true;
                    }
                }
                // Check leaf endpoints against box bounds expanded by leafPad
                Vector2 midLeaf = 0.5f * (h2 + tip2);
                foreach (Vector2 lp in new[] { h2, midLeaf, tip2 })
                {
                    float clx = Mathf.Clamp(lp.x, minX, maxX);
                    float clz = Mathf.Clamp(lp.y, minZ, maxZ);
                    if (Vector2.Distance(lp, new Vector2(clx, clz)) < leafPad)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool IsLocalFootprintInsideRoom(
        Bounds localBox,
        string expectedRoom,
        float ox,
        float oz,
        float cs,
        int gw,
        int gd,
        string[][] tiles,
        string[][] rgrid,
        float wallClearanceMargin = 0.16f)
    {
        float minX = localBox.min.x - wallClearanceMargin;
        float maxX = localBox.max.x + wallClearanceMargin;
        float minZ = localBox.min.z - wallClearanceMargin;
        float maxZ = localBox.max.z + wallClearanceMargin;

        int gx0 = Mathf.FloorToInt((minX - ox) / cs);
        int gx1 = Mathf.FloorToInt((maxX - ox) / cs);
        int gz0 = Mathf.FloorToInt((minZ - oz) / cs);
        int gz1 = Mathf.FloorToInt((maxZ - oz) / cs);

        for (int gz = gz0; gz <= gz1; gz++)
        {
            for (int gx = gx0; gx <= gx1; gx++)
            {
                if (gx < 0 || gx >= gw || gz < 0 || gz >= gd) return false;
                if (tiles[gz][gx] != "F") return false;
                if (!string.IsNullOrEmpty(expectedRoom) && rgrid[gz][gx] != expectedRoom) return false;
            }
        }
        return true;
    }

    private struct LootCrateMetrics
    {
        public float WidthX;
        public float DepthZ;
        public float HeightY;
        public float HalfWidthX;
        public float HalfDepthZ;
        public float BottomOffset;
    }

    private static string ResolveLootCratePrefabPath(string kind)
    {
        if (kind == "LOOT_MED") return $"{PrefabRoot}/Interactables/LootCrate_Med.prefab";
        if (kind == "LOOT_TECH") return $"{PrefabRoot}/Interactables/LootCrate_Tech.prefab";
        return $"{PrefabRoot}/Interactables/LootCrate_Supply.prefab";
    }

    private static LootCrateMetrics MeasureLootCrateMetrics(string prefabPath, Dictionary<string, LootCrateMetrics> cache)
    {
        if (cache != null && cache.TryGetValue(prefabPath, out LootCrateMetrics cached))
        {
            return cached;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
        {
            throw new Exception($"Missing ZSE loot prefab for metrics measurement: {prefabPath}");
        }

        // Preserve prefab root scale (e.g. 0.95x0.90x0.95) while removing root position/rotation so bounds are in world-meter units relative to root!
        Matrix4x4 rootNoScaleInv = Matrix4x4.TRS(prefab.transform.position, prefab.transform.rotation, Vector3.one).inverse;
        Bounds b = new Bounds();
        bool hasBounds = false;

        foreach (MeshRenderer mr in prefab.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (mr == null || !mr.enabled) continue;
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 toRootWorldScaled = rootNoScaleInv * mf.transform.localToWorldMatrix;
            Vector3 c = mb.center;
            Vector3 e = mb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 pt = toRootWorldScaled.MultiplyPoint3x4(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z));
                        if (!hasBounds) { b = new Bounds(pt, Vector3.zero); hasBounds = true; }
                        else b.Encapsulate(pt);
                    }
                }
            }
        }

        if (!hasBounds)
        {
            BoxCollider bc = prefab.GetComponent<BoxCollider>();
            if (bc != null)
            {
                Vector3 scaledSize = Vector3.Scale(bc.size, prefab.transform.localScale);
                Vector3 scaledCenter = Vector3.Scale(bc.center, prefab.transform.localScale);
                b = new Bounds(scaledCenter, new Vector3(Mathf.Abs(scaledSize.x), Mathf.Abs(scaledSize.y), Mathf.Abs(scaledSize.z)));
            }
            else
            {
                b = new Bounds(Vector3.zero, new Vector3(1.10f, 0.75f, 0.78f));
            }
        }

        var metrics = new LootCrateMetrics
        {
            WidthX = Mathf.Max(0.40f, b.size.x),
            DepthZ = Mathf.Max(0.40f, b.size.z),
            HeightY = Mathf.Max(0.35f, b.size.y),
            HalfWidthX = Mathf.Max(0.20f, b.extents.x),
            HalfDepthZ = Mathf.Max(0.20f, b.extents.z),
            BottomOffset = -b.min.y,
        };

        if (cache != null) cache[prefabPath] = metrics;
        return metrics;
    }

    private static string OppositeDir(string dir)
    {
        if (dir == "N") return "S";
        if (dir == "S") return "N";
        if (dir == "E") return "W";
        return "E";
    }

    private static bool TryGetSolidBackingWall(
        int cx,
        int cz,
        string dir,
        int dx,
        int dz,
        string anchorRoom,
        int gw,
        int gd,
        string[][] tiles,
        string[][] rgrid,
        Dictionary<(int, int, string), string> openings,
        out float wallHalfThick,
        out bool isWindow)
    {
        wallHalfThick = 0.12f;
        isWindow = false;
        int nx = cx + dx;
        int nz = cz + dz;

        bool isExterior = nx < 0 || nx >= gw || nz < 0 || nz >= gd || tiles[nz][nx] == "0";
        bool isSolidBlock = !isExterior && tiles[nz][nx] == "SOLID";
        bool isDiffRoom = !isExterior && tiles[nz][nx] == "F" && rgrid[nz][nx] != anchorRoom;
        if (!isExterior && !isSolidBlock && !isDiffRoom)
        {
            return false;
        }

        string opKind = null;
        if (openings.TryGetValue((cx, cz, dir), out string opA)) opKind = opA;
        if (opKind == null && nx >= 0 && nx < gw && nz >= 0 && nz < gd &&
            openings.TryGetValue((nx, nz, OppositeDir(dir)), out string opB))
        {
            opKind = opB;
        }

        if (opKind == "D_EXT" || opKind == "D_INT" || opKind == "OPEN" || opKind == "WIN_SHOP" || opKind == "RAILING")
        {
            return false;
        }

        wallHalfThick = isExterior ? 0.16f : 0.12f;
        isWindow = opKind == "WIN";
        return true;
    }

    private static (Vector3 localPos, float yawDegrees, Bounds placedLocalBounds) ResolveSafeLootAnchorLocalPos(
        int ax,
        int az,
        string anchorRoom,
        float fy,
        float ox,
        float oz,
        float cs,
        int gw,
        int gd,
        string[][] tiles,
        string[][] rgrid,
        Dictionary<(int, int, string), string> openings,
        List<DoorClearanceSpec> doors,
        List<Vector3> stairCenters,
        List<Vector3> existingLoots,
        List<Bounds> existingLootBounds,
        List<Bounds> fixedPropLocalBounds,
        LootCrateMetrics metrics)
    {
        const float wallBreathingMargin = 0.08f;
        Vector3 fallback = new Vector3(ox + (ax + 0.5f) * cs, fy, oz + (az + 0.5f) * cs);
        Bounds fallbackBounds = new Bounds(fallback + Vector3.up * (metrics.HeightY * 0.5f), new Vector3(metrics.WidthX, metrics.HeightY, metrics.DepthZ));

        (string dir, int dx, int dz, float faceRoomYaw)[] wallDirs =
        {
            ("N",  0,  1, 180f), // Back against North (+Z), front latch/cross (+Z) faces South (-Z)
            ("S",  0, -1,   0f), // Back against South (-Z), front latch/cross (+Z) faces North (+Z)
            ("E",  1,  0, 270f), // Back against East (+X),  front latch/cross (+Z) faces West (-X)
            ("W", -1,  0,  90f), // Back against West (-X),  front latch/cross (+Z) faces East (+X)
        };

        (int wA, int wB)[] cornerPairs =
        {
            (0, 2), // N + E
            (0, 3), // N + W
            (1, 2), // S + E
            (1, 3), // S + W
        };

        Bounds BuildCrateBounds(Vector3 candPos, float yawDeg)
        {
            bool swapped = Mathf.Abs(Mathf.Sin(yawDeg * Mathf.Deg2Rad)) > 0.5f;
            float hx = swapped ? metrics.HalfDepthZ : metrics.HalfWidthX;
            float hz = swapped ? metrics.HalfWidthX : metrics.HalfDepthZ;
            return new Bounds(candPos + Vector3.up * (metrics.HeightY * 0.5f), new Vector3(hx * 2f, metrics.HeightY, hz * 2f));
        }

        bool IsValidLootCand(Vector3 cand, float yawDeg, bool strictDoor, out Bounds box)
        {
            box = BuildCrateBounds(cand, yawDeg);
            if (!IsLocalFootprintInsideRoom(box, anchorRoom, ox, oz, cs, gw, gd, tiles, rgrid, wallClearanceMargin: 0.14f))
                return false;
            float dw = strictDoor ? 0.90f : 0.78f;
            float dd = strictDoor ? 1.65f : 1.35f;
            if (IsLocalBoxBlockedByDoorsOrStairs(box, doors, stairCenters, doorHalfWidth: dw, doorHalfDepth: dd))
                return false;

            // Enforce radial clearance from EVERY door center AND hinge (strictly >= 1.18m strict, >= 1.06m fallback — BUG-028!)
            float minRadial = strictDoor ? 1.18f : 1.06f;
            for (int di = 0; di < doors.Count; di++)
            {
                var fd = doors[di];
                float cxC = Mathf.Clamp(fd.CenterLocal.x, box.min.x, box.max.x);
                float czC = Mathf.Clamp(fd.CenterLocal.z, box.min.z, box.max.z);
                if (Vector2.Distance(new Vector2(fd.CenterLocal.x, fd.CenterLocal.z), new Vector2(cxC, czC)) < minRadial)
                    return false;
                float cxH = Mathf.Clamp(fd.HingeLocal.x, box.min.x, box.max.x);
                float czH = Mathf.Clamp(fd.HingeLocal.z, box.min.z, box.max.z);
                if (Vector2.Distance(new Vector2(fd.HingeLocal.x, fd.HingeLocal.z), new Vector2(cxH, czH)) < minRadial)
                    return false;
            }

            // Avoid all hand-tuned fixed props (e.g. pharmacy counters/shelves/desks/exam table)
            if (fixedPropLocalBounds != null)
            {
                for (int pi = 0; pi < fixedPropLocalBounds.Count; pi++)
                {
                    Bounds pb = fixedPropLocalBounds[pi];
                    pb.Expand(new Vector3(0.16f, 0.08f, 0.16f));
                    if (box.Intersects(pb))
                        return false;
                }
            }

            // Avoid overlap with already-placed loot crates (>= 1.25m center spacing + AABB breathing room)
            for (int i = 0; i < existingLoots.Count; i++)
            {
                if (Vector2.Distance(new Vector2(cand.x, cand.z), new Vector2(existingLoots[i].x, existingLoots[i].z)) < 1.25f)
                    return false;
            }
            if (existingLootBounds != null)
            {
                for (int i = 0; i < existingLootBounds.Count; i++)
                {
                    Bounds eb = existingLootBounds[i];
                    eb.Expand(new Vector3(0.18f, 0.04f, 0.18f));
                    if (box.Intersects(eb))
                        return false;
                }
            }
            return true;
        }

        bool HasOpenRoomCellAhead(int cx, int cz, int backDx, int backDz)
        {
            int fx = cx - backDx;
            int fz = cz - backDz;
            if (fx < 0 || fx >= gw || fz < 0 || fz >= gd) return false;
            if (tiles[fz][fx] != "F") return false;
            if (!string.IsNullOrEmpty(anchorRoom) && rgrid[fz][fx] != anchorRoom) return false;
            return true;
        }

        // Gather ALL walkable cells of anchorRoom ordered by distance from anchor
        var roomCells = new List<(int x, int z)>();
        if (ax >= 0 && ax < gw && az >= 0 && az < gd && tiles[az][ax] == "F")
            roomCells.Add((ax, az));
        for (int rz = 0; rz < gd; rz++)
        {
            for (int rx = 0; rx < gw; rx++)
            {
                if (rx == ax && rz == az) continue;
                if (tiles[rz][rx] == "F" && rgrid[rz][rx] == anchorRoom)
                {
                    roomCells.Add((rx, rz));
                }
            }
        }
        if (roomCells.Count > 1)
        {
            roomCells.Sort((p1, p2) =>
            {
                int d1 = (p1.x - ax) * (p1.x - ax) + (p1.z - az) * (p1.z - az);
                int d2 = (p2.x - ax) * (p2.x - ax) + (p2.z - az) * (p2.z - az);
                return d1.CompareTo(d2);
            });
        }

        float[] wallLateralShifts = { 0f, -0.22f, 0.22f };

        foreach (bool strict in new[] { true, false })
        {
            bool foundAny = false;
            float bestScore = float.NegativeInfinity;
            Vector3 bestPos = fallback;
            float bestYaw = 0f;
            Bounds bestBounds = fallbackBounds;

            for (int ci = 0; ci < roomCells.Count; ci++)
            {
                var cell = roomCells[ci];
                Vector3 cc = new Vector3(ox + (cell.x + 0.5f) * cs, fy, oz + (cell.z + 0.5f) * cs);
                float cellDist = Mathf.Sqrt((cell.x - ax) * (cell.x - ax) + (cell.z - az) * (cell.z - az));

                bool[] isSolid = new bool[4];
                float[] halfThick = new float[4];
                bool[] isWin = new bool[4];
                for (int w = 0; w < 4; w++)
                {
                    isSolid[w] = TryGetSolidBackingWall(
                        cell.x, cell.z, wallDirs[w].dir, wallDirs[w].dx, wallDirs[w].dz,
                        anchorRoom, gw, gd, tiles, rgrid, openings,
                        out halfThick[w], out isWin[w]);
                }

                // Priority 1: Room Corners (2 perpendicular solid walls, front facing straight into room!)
                for (int p = 0; p < cornerPairs.Length; p++)
                {
                    int wA = cornerPairs[p].wA;
                    int wB = cornerPairs[p].wB;
                    if (!isSolid[wA] || !isSolid[wB]) continue;

                    // Try both orientations: back against wallA, OR back against wallB
                    int[] backOpts = { wA, wB };
                    int[] sideOpts = { wB, wA };
                    for (int oi = 0; oi < 2; oi++)
                    {
                        int bIdx = backOpts[oi];
                        int sIdx = sideOpts[oi];
                        var backW = wallDirs[bIdx];
                        var sideW = wallDirs[sIdx];

                        float backOff = Mathf.Max(0f, (cs * 0.5f) - halfThick[bIdx] - metrics.HalfDepthZ - wallBreathingMargin);
                        float sideOff = Mathf.Max(0f, (cs * 0.5f) - halfThick[sIdx] - metrics.HalfWidthX - wallBreathingMargin);
                        Vector3 cand = cc + new Vector3(
                            backW.dx * backOff + sideW.dx * sideOff,
                            0f,
                            backW.dz * backOff + sideW.dz * sideOff);

                        if (!IsValidLootCand(cand, backW.faceRoomYaw, strict, out Bounds candBox))
                            continue;

                        float score = 1000f;
                        if (!isWin[bIdx]) score += 60f;
                        if (!isWin[sIdx]) score += 40f;
                        if (HasOpenRoomCellAhead(cell.x, cell.z, backW.dx, backW.dz)) score += 25f;
                        score -= cellDist * 6f;

                        if (!foundAny || score > bestScore)
                        {
                            foundAny = true;
                            bestScore = score;
                            bestPos = cand;
                            bestYaw = backW.faceRoomYaw;
                            bestBounds = candBox;
                        }
                    }
                }

                // Priority 2: Wall-Flush (1 solid wall, rotated so front latch/cross faces straight into room!)
                for (int w = 0; w < 4; w++)
                {
                    if (!isSolid[w]) continue;
                    var wd = wallDirs[w];
                    float backOff = Mathf.Max(0f, (cs * 0.5f) - halfThick[w] - metrics.HalfDepthZ - wallBreathingMargin);
                    Vector3 tangent = new Vector3(wd.dz, 0f, wd.dx); // perpendicular horizontal axis along the wall

                    for (int si = 0; si < wallLateralShifts.Length; si++)
                    {
                        float shift = wallLateralShifts[si];
                        Vector3 cand = cc + new Vector3(wd.dx * backOff, 0f, wd.dz * backOff) + tangent * shift;
                        if (!IsValidLootCand(cand, wd.faceRoomYaw, strict, out Bounds candBox))
                            continue;

                        float score = 500f;
                        if (!isWin[w]) score += 80f;
                        if (HasOpenRoomCellAhead(cell.x, cell.z, wd.dx, wd.dz)) score += 25f;
                        if (Mathf.Abs(shift) < 0.01f) score += 5f;
                        score -= cellDist * 6f;

                        if (!foundAny || score > bestScore)
                        {
                            foundAny = true;
                            bestScore = score;
                            bestPos = cand;
                            bestYaw = wd.faceRoomYaw;
                            bestBounds = candBox;
                        }
                    }
                }
            }

            if (foundAny)
            {
                return (bestPos, bestYaw, bestBounds);
            }
        }

        // Priority 3: Center fallback ONLY if literally zero wall/corner spots exist anywhere in the room
        foreach (bool strict in new[] { true, false })
        {
            foreach (var cell in roomCells)
            {
                Vector3 cc = new Vector3(ox + (cell.x + 0.5f) * cs, fy, oz + (cell.z + 0.5f) * cs);
                if (IsValidLootCand(cc, 0f, strict, out Bounds candBox))
                {
                    return (cc, 0f, candBox);
                }
            }
        }

        return (fallback, 0f, fallbackBounds);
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
        Dictionary<int, List<Bounds>> lootLocalBoundsPerFloor,
        Dictionary<int, List<DoorClearanceSpec>> doorClearancesPerFloor,
        bool isPipelineV4 = false)
    {
        int gw = Int(data["gridWidth"]);
        int gd = Int(data["gridDepth"]);
        var roomsMeta = (Dictionary<string, object>)data["rooms"];
        var floors = (List<object>)data["floors"];
        var propBoundsCache = new Dictionary<string, Bounds>(StringComparer.OrdinalIgnoreCase);

        int placed = 0;
        for (int fi = 0; fi < floors.Count; fi++)
        {
            var fl = (Dictionary<string, object>)floors[fi];
            int floorIdx = Int(fl["floorIndex"]);
            float fy = floorIdx * fh;
            var tiles = ReadStringMatrix((List<object>)fl["tiles"]);
            var rgrid = ReadStringMatrix((List<object>)fl["roomGrid"]);

            List<Vector3> loots = lootPositions.TryGetValue(floorIdx, out var lp) ? lp : new List<Vector3>();
            List<Bounds> lootBoundsLocal = (lootLocalBoundsPerFloor != null && lootLocalBoundsPerFloor.TryGetValue(floorIdx, out var lbList)) ? lbList : null;
            List<DoorClearanceSpec> floorDoors = doorClearancesPerFloor.TryGetValue(floorIdx, out var dc) ? dc : new List<DoorClearanceSpec>();

            // Collect stair local positions and stair cell coordinates on this floor for guaranteed clearance
            var stairLocalPositions = new List<Vector3>();
            var stairCellsOnFloor = new HashSet<(int x, int z)>();
            for (int z = 0; z < gd; z++)
            {
                for (int x = 0; x < gw; x++)
                {
                    if (rgrid[z][x] == "stairwell" || tiles[z][x] == "STAIR_TOP" ||
                        tiles[z][x].StartsWith("STAIR_RUN", StringComparison.Ordinal))
                    {
                        stairCellsOnFloor.Add((x, z));
                    }
                }
            }
            if (data.TryGetValue("stairs", out object stObj) && stObj is List<object> stList)
            {
                foreach (object s in stList)
                {
                    var st = (Dictionary<string, object>)s;
                    int fromF = Int(st["fromFloor"]);
                    int toF = Int(st["toFloor"]);
                    if (fromF == floorIdx)
                    {
                        var bc = (List<object>)st["bottomEntryCell"];
                        int bx = Int(bc[0]), bz = Int(bc[1]);
                        stairCellsOnFloor.Add((bx, bz));
                        stairLocalPositions.Add(new Vector3(ox + (bx + 0.5f) * cs, fy, oz + (bz + 0.5f) * cs));
                        foreach (object rc in (List<object>)st["runCells"])
                        {
                            var rcp = (List<object>)rc;
                            int rx = Int(rcp[0]), rz = Int(rcp[1]);
                            stairCellsOnFloor.Add((rx, rz));
                            stairLocalPositions.Add(new Vector3(ox + (rx + 0.5f) * cs, fy, oz + (rz + 0.5f) * cs));
                        }
                    }
                    if (toF == floorIdx)
                    {
                        var tc = (List<object>)st["topLandingCell"];
                        int tx = Int(tc[0]), tz = Int(tc[1]);
                        stairCellsOnFloor.Add((tx, tz));
                        stairLocalPositions.Add(new Vector3(ox + (tx + 0.5f) * cs, fy, oz + (tz + 0.5f) * cs));
                    }
                }
            }

            // Group walkable cells per room to enforce wall-snapped placement & >= 1.6m central combat aisle!
            var roomCells = new Dictionary<string, List<(int x, int z)>>();
            for (int z = 0; z < gd; z++)
            {
                for (int x = 0; x < gw; x++)
                {
                    if (tiles[z][x] != "F") continue;
                    string rid = rgrid[z][x];
                    if (string.IsNullOrEmpty(rid) || rid == "stairwell" || rid == "corridor" || rid == "school_hall") continue;
                    if (!roomCells.TryGetValue(rid, out var clist))
                    {
                        clist = new List<(int, int)>();
                        roomCells[rid] = clist;
                    }
                    clist.Add((x, z));
                }
            }

            var openingsLookup = new Dictionary<(int, int, string), string>();
            var floorOpenClearances = new List<DoorClearanceSpec>();
            var seenOpenEdges = new HashSet<(int, int)>();
            if (fl.TryGetValue("openings", out object opsObj) && opsObj is List<object> opsList)
            {
                foreach (object o in opsList)
                {
                    var op = (Dictionary<string, object>)o;
                    int opx = Int(op["x"]);
                    int opz = Int(op["z"]);
                    string opd = Str(op["dir"]);
                    string opk = Str(op["kind"]);
                    openingsLookup[(opx, opz, opd)] = opk;
                    if (DirInfo.TryGetValue(opd, out var dinfo))
                    {
                        string opp = opd == "N" ? "S" : opd == "S" ? "N" : opd == "E" ? "W" : "E";
                        openingsLookup[(opx + dinfo.dx, opz + dinfo.dz, opp)] = opk;

                        // Issue #87: Track bilateral clearance specs for OPEN passages too (no swinging door leaf)
                        if (opk == "OPEN")
                        {
                            Vector3 edgeLocal = new Vector3(
                                ox + (opx + 0.5f + dinfo.dx * 0.5f) * cs,
                                fy,
                                oz + (opz + 0.5f + dinfo.dz * 0.5f) * cs);
                            var edgeKey = (Mathf.RoundToInt(edgeLocal.x * 20f), Mathf.RoundToInt(edgeLocal.z * 20f));
                            if (seenOpenEdges.Add(edgeKey))
                            {
                                Quaternion edgeRot = Quaternion.Euler(0f, dinfo.rotY, 0f);
                                floorOpenClearances.Add(new DoorClearanceSpec
                                {
                                    CenterLocal = edgeLocal,
                                    NormalLocal = edgeRot * Vector3.forward,
                                    TangentLocal = edgeRot * Vector3.right,
                                    HingeLocal = edgeLocal,
                                    LeafTipLocal = edgeLocal,
                                    FloorIndex = floorIdx,
                                    IsExterior = false,
                                });
                            }
                        }
                    }
                }
            }

            // Identify doors directly adjacent to stairwell / bottomEntryCell / topLandingCell for extra clearance
            var stairDoorIndices = new HashSet<int>();
            for (int di = 0; di < floorDoors.Count; di++)
            {
                Vector3 doorCenter = floorDoors[di].CenterLocal;
                foreach (var sc in stairCellsOnFloor)
                {
                    float scx = ox + (sc.x + 0.5f) * cs;
                    float scz = oz + (sc.z + 0.5f) * cs;
                    if (Vector2.Distance(new Vector2(doorCenter.x, doorCenter.z), new Vector2(scx, scz)) <= cs * 0.78f)
                    {
                        stairDoorIndices.Add(di);
                        break;
                    }
                }
            }

            var placedPropsFloor = new List<Vector3>();
            var placedPropBoundsFloor = new List<Bounds>();
            var placedPropLocalBoundsFloor = new List<Bounds>();
            var floorLootLocalBounds = new List<Bounds>(loots.Count);
            var worldLootBounds = new List<Bounds>(loots.Count);
            if (lootBoundsLocal != null && lootBoundsLocal.Count > 0)
            {
                Matrix4x4 buildingLocalToWorld = propsRoot.localToWorldMatrix;
                for (int i = 0; i < lootBoundsLocal.Count; i++)
                {
                    floorLootLocalBounds.Add(lootBoundsLocal[i]);
                    Bounds lb = TransformBounds(buildingLocalToWorld, lootBoundsLocal[i]);
                    lb.Expand(new Vector3(0.16f, 0.08f, 0.16f));
                    worldLootBounds.Add(lb);
                }
            }
            else
            {
                for (int i = 0; i < loots.Count; i++)
                {
                    floorLootLocalBounds.Add(new Bounds(loots[i], new Vector3(1.06f, 0.75f, 0.78f)));
                    worldLootBounds.Add(new Bounds(propsRoot.TransformPoint(loots[i]), new Vector3(1.22f, 0.85f, 1.22f)));
                }
            }
            Matrix4x4 worldToBuildingLocal = propsRoot.worldToLocalMatrix;

            foreach (var rkv in roomCells)
            {
                string rid = rkv.Key;
                List<(int x, int z)> cells = rkv.Value;
                if (cells.Count < 3) continue; // Keep tiny closets 100% open for navigation

                int minGx = int.MaxValue, maxGx = int.MinValue, minGz = int.MaxValue, maxGz = int.MinValue;
                var roomCellSet = new HashSet<(int x, int z)>(cells);
                var seenRoomPortals = new HashSet<(int, int)>();
                bool roomHasStairDoor = false;
                for (int ci = 0; ci < cells.Count; ci++)
                {
                    int rx = cells[ci].x, rz = cells[ci].z;
                    if (rx < minGx) minGx = rx;
                    if (rx > maxGx) maxGx = rx;
                    if (rz < minGz) minGz = rz;
                    if (rz > maxGz) maxGz = rz;

                    foreach (var dkv in DirInfo)
                    {
                        int nrx = rx + dkv.Value.dx;
                        int nrz = rz + dkv.Value.dz;
                        if (roomCellSet.Contains((nrx, nrz))) continue;
                        if (openingsLookup.TryGetValue((rx, rz, dkv.Key), out string opk) &&
                            (opk == "D_EXT" || opk == "D_INT" || opk == "OPEN"))
                        {
                            int mx = Mathf.RoundToInt((rx + 0.5f + dkv.Value.dx * 0.5f) * 2f);
                            int mz = Mathf.RoundToInt((rz + 0.5f + dkv.Value.dz * 0.5f) * 2f);
                            if (seenRoomPortals.Add((mx, mz)) && stairCellsOnFloor.Contains((nrx, nrz)))
                            {
                                roomHasStairDoor = true;
                            }
                        }
                    }
                }
                int roomWidthCells = maxGx - minGx + 1;
                int roomDepthCells = maxGz - minGz + 1;
                int roomPortalCount = seenRoomPortals.Count;

                string rtype = roomsMeta.TryGetValue(rid, out object rmObj) && rmObj is Dictionary<string, object> rm
                    ? Str(rm["roomType"])
                    : rid;
                string[] palette = PickPropPaletteForRoomType(rtype, isPipelineV4, cells.Count);
                bool isKitchen = rtype.IndexOf("kitchen", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isNarrowPassThroughKitchen = isKitchen &&
                    ((roomPortalCount >= 2 && (roomWidthCells <= 2 || roomDepthCells <= 2)) ||
                     (roomHasStairDoor && cells.Count <= 6));
                bool isBedroom = rtype.IndexOf("bedroom", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isClassroom = rtype.IndexOf("classroom", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isSchoolOrGym = isClassroom || rtype.IndexOf("teachers_lounge", StringComparison.OrdinalIgnoreCase) >= 0 || rtype.IndexOf("gym_court", StringComparison.OrdinalIgnoreCase) >= 0;
                int maxPropsForRoom = isSchoolOrGym && cells.Count >= 9 ? 4 : (cells.Count >= 9 ? 2 : 1);
                int roomPlaced = 0;
                bool roomHasBed = false;
                bool roomHasChalkboard = false;

                // Baseline reachable loot crates before placing furniture in this room (Issue #87)
                AreRoomPortalsWalkablyConnected(
                    null,
                    placedPropLocalBoundsFloor,
                    floorLootLocalBounds,
                    rid,
                    ox,
                    oz,
                    cs,
                    gw,
                    gd,
                    tiles,
                    rgrid,
                    openingsLookup,
                    cells,
                    null,
                    out HashSet<int> baselineReachableLoots);

                // Evaluate candidate wall-hugging slots (back/headboard flush against solid wall, front facing room interior!)
                foreach (var cell in cells)
                {
                    if (roomPlaced >= maxPropsForRoom) break;
                    int cx = cell.x;
                    int cz = cell.z;

                    (string dir, int dx, int dz, float faceRoomYaw)[] wallDirs =
                    {
                        ("N",  0,  1, 180f), // Wall on North (+Z), prop back against North, front faces South (-Z) -> yaw 180
                        ("S",  0, -1,   0f), // Wall on South (-Z), prop back against South, front faces North (+Z) -> yaw 0
                        ("E",  1,  0, 270f), // Wall on East (+X),  prop back against East,  front faces West (-X)  -> yaw 270
                        ("W", -1,  0,  90f), // Wall on West (-X),  prop back against West,  front faces East (+X)  -> yaw 90
                    };

                    foreach (var wd in wallDirs)
                    {
                        int nx = cx + wd.dx;
                        int nz = cz + wd.dz;
                        bool isExteriorWall = nx < 0 || nx >= gw || nz < 0 || nz >= gd || tiles[nz][nx] == "0";
                        bool isWall = isExteriorWall || tiles[nz][nx] == "SOLID" || (tiles[nz][nx] == "F" && !string.IsNullOrEmpty(rgrid[nz][nx]) && rgrid[nz][nx] != rid);
                        if (!isWall) continue;

                        // Never place furniture across a doorway, open passage, railing, or window!
                        if (openingsLookup.TryGetValue((cx, cz, wd.dir), out string opk) &&
                            (opk == "D_EXT" || opk == "D_INT" || opk == "OPEN" || opk == "WIN_SHOP" || opk == "RAILING"))
                        {
                            continue;
                        }

                        Vector3 cellCenter = new Vector3(ox + (cx + 0.5f) * cs, fy, oz + (cz + 0.5f) * cs);
                        float wallHalfThick = isExteriorWall ? 0.16f : 0.12f;

                        // Try room palette props in order; compute exact wall-flush offset from REAL model depth (BUG-023!)
                        bool placedHere = false;
                        int startIdx = (isBedroom || isClassroom) ? 0 : ((placed + roomPlaced) % palette.Length);
                        for (int pi = 0; pi < palette.Length; pi++)
                        {
                            string propFbx = palette[(startIdx + pi) % palette.Length];
                            bool propIsBed = propFbx.IndexOf("Bed", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool propIsChalkboard = propFbx.IndexOf("Chalkboard", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool propIsDiningTable = propFbx.IndexOf("DiningTableSet", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool propIsSofaTable = propFbx.IndexOf("SofaTable", StringComparison.OrdinalIgnoreCase) >= 0;
                            // BUG-023: never stack two beds end-to-end in the same bedroom; max 1 chalkboard per classroom!
                            if (propIsBed && roomHasBed) continue;
                            if (propIsChalkboard && roomHasChalkboard) continue;
                            // Issue #87: bulky center furniture is forbidden in compact rooms (<6 cells) or narrow pass-through kitchens!
                            if ((propIsDiningTable || propIsSofaTable) && cells.Count < 6) continue;
                            if (propIsDiningTable && isNarrowPassThroughKitchen) continue;

                            Bounds localB = GetModelLocalBounds(propFbx, propBoundsCache);
                            float halfDepth = Mathf.Max(0.24f, localB.extents.z);
                            // Place back of furniture cleanly against inner wall face with 5cm breathing margin
                            float wallDistFromCellCenter = (cs * 0.5f) - wallHalfThick - halfDepth - 0.05f;
                            Vector3 cand = cellCenter + new Vector3(wd.dx * wallDistFromCellCenter, 0f, wd.dz * wallDistFromCellCenter);

                            // Fast coarse distance filter
                            bool coarseBlocked = false;
                            for (int i = 0; i < loots.Count; i++)
                            {
                                if (Vector2.Distance(new Vector2(cand.x, cand.z), new Vector2(loots[i].x, loots[i].z)) < 1.30f) { coarseBlocked = true; break; }
                            }
                            if (!coarseBlocked)
                            {
                                for (int i = 0; i < placedPropsFloor.Count; i++)
                                {
                                    if (Vector2.Distance(new Vector2(cand.x, cand.z), new Vector2(placedPropsFloor[i].x, placedPropsFloor[i].z)) < 1.65f) { coarseBlocked = true; break; }
                                }
                            }
                            if (coarseBlocked) continue;

                            GameObject prop = SpawnModule(propFbx, $"Prop_{floorIdx}_{rid}_{placed}", propsRoot, cand, Quaternion.Euler(0f, wd.faceRoomYaw, 0f), mats, addCollider: true);
                            Physics.SyncTransforms();

                            Collider[] pCols = prop.GetComponentsInChildren<Collider>(false);
                            bool exactBlocked = pCols.Length == 0;
                            Bounds unionWorldBounds = new Bounds(prop.transform.position, Vector3.zero);
                            Bounds unionLocalBounds = new Bounds(cand, Vector3.zero);
                            bool hasBounds = false;

                            foreach (Collider pc in pCols)
                            {
                                Bounds wb = pc.bounds;
                                if (!hasBounds)
                                {
                                    unionWorldBounds = wb;
                                    unionLocalBounds = TransformBounds(worldToBuildingLocal, wb);
                                    hasBounds = true;
                                }
                                else
                                {
                                    unionWorldBounds.Encapsulate(wb);
                                    unionLocalBounds.Encapsulate(TransformBounds(worldToBuildingLocal, wb));
                                }
                            }

                            if (!exactBlocked && hasBounds)
                            {
                                // 1. Hard BUG-023 Wall-Clipping Check: entire furniture footprint must sit strictly inside room `rid` (>= 0.16m clear of walls!)
                                if (!IsLocalFootprintInsideRoom(unionLocalBounds, rid, ox, oz, cs, gw, gd, tiles, rgrid, wallClearanceMargin: 0.16f))
                                {
                                    exactBlocked = true;
                                }

                                // 2. Beds must also leave >= 0.45m walkable space in front of footboard (never wedged wall-to-wall!)
                                if (!exactBlocked && propIsBed)
                                {
                                    Vector3 footProbe = cand - new Vector3(wd.dx * (halfDepth + 0.45f), 0f, wd.dz * (halfDepth + 0.45f));
                                    Bounds probeBox = new Bounds(footProbe, new Vector3(0.40f, 0.50f, 0.40f));
                                    if (!IsLocalFootprintInsideRoom(probeBox, rid, ox, oz, cs, gw, gd, tiles, rgrid, wallClearanceMargin: 0.10f))
                                    {
                                        exactBlocked = true;
                                    }
                                }

                                // 3. Hard BUG-028 DoorClearanceZone (1.80m x 1.65m bilateral + open leaf sweep) & Stair clearance!
                                if (!exactBlocked && IsLocalBoxBlockedByDoorsOrStairs(unionLocalBounds, floorDoors, stairLocalPositions, stairClearHalf: 1.25f))
                                {
                                    exactBlocked = true;
                                }

                                // 3a. Issue #87: Bilateral clearance for OPEN passages too!
                                if (!exactBlocked && floorOpenClearances.Count > 0 &&
                                    IsLocalBoxBlockedByDoorsOrStairs(unionLocalBounds, floorOpenClearances, null, doorHalfWidth: 0.90f, doorHalfDepth: 1.50f, leafPad: 0.0f))
                                {
                                    exactBlocked = true;
                                }

                                // 3b. Hard Check-E radial clearance (>= 1.32m from EVERY doorway center/hinge, >= 1.45m at stair doors, >= 1.15m at OPEN arches!)
                                if (!exactBlocked)
                                {
                                    for (int di = 0; di < floorDoors.Count; di++)
                                    {
                                        var fd = floorDoors[di];
                                        float minDoorClear = stairDoorIndices.Contains(di) ? 1.45f : 1.32f;
                                        float cxC = Mathf.Clamp(fd.CenterLocal.x, unionLocalBounds.min.x, unionLocalBounds.max.x);
                                        float czC = Mathf.Clamp(fd.CenterLocal.z, unionLocalBounds.min.z, unionLocalBounds.max.z);
                                        if (Vector2.Distance(new Vector2(fd.CenterLocal.x, fd.CenterLocal.z), new Vector2(cxC, czC)) < minDoorClear)
                                        {
                                            exactBlocked = true;
                                            break;
                                        }
                                        float cxH = Mathf.Clamp(fd.HingeLocal.x, unionLocalBounds.min.x, unionLocalBounds.max.x);
                                        float czH = Mathf.Clamp(fd.HingeLocal.z, unionLocalBounds.min.z, unionLocalBounds.max.z);
                                        if (Vector2.Distance(new Vector2(fd.HingeLocal.x, fd.HingeLocal.z), new Vector2(cxH, czH)) < minDoorClear)
                                        {
                                            exactBlocked = true;
                                            break;
                                        }
                                    }
                                }
                                if (!exactBlocked)
                                {
                                    for (int oi = 0; oi < floorOpenClearances.Count; oi++)
                                    {
                                        var od = floorOpenClearances[oi];
                                        float cxO = Mathf.Clamp(od.CenterLocal.x, unionLocalBounds.min.x, unionLocalBounds.max.x);
                                        float czO = Mathf.Clamp(od.CenterLocal.z, unionLocalBounds.min.z, unionLocalBounds.max.z);
                                        if (Vector2.Distance(new Vector2(od.CenterLocal.x, od.CenterLocal.z), new Vector2(cxO, czO)) < 1.15f)
                                        {
                                            exactBlocked = true;
                                            break;
                                        }
                                    }
                                }

                                // 4. Zero 3D AABB overlap against every rotated loot crate footprint
                                if (!exactBlocked)
                                {
                                    for (int li = 0; li < worldLootBounds.Count; li++)
                                    {
                                        if (unionWorldBounds.Intersects(worldLootBounds[li]))
                                        {
                                            exactBlocked = true;
                                            break;
                                        }
                                    }
                                }

                                // 5. Zero overlap against already-placed props
                                if (!exactBlocked)
                                {
                                    for (int oi = 0; oi < placedPropBoundsFloor.Count; oi++)
                                    {
                                        Bounds expanded = placedPropBoundsFloor[oi];
                                        expanded.Expand(0.24f);
                                        if (unionWorldBounds.Intersects(expanded))
                                        {
                                            exactBlocked = true;
                                            break;
                                        }
                                    }
                                }

                                // 6. Issue #87: True 2D capsule BFS guard (0.20m grid, capsuleRadius=0.45m -> >= 0.90m passage!)
                                if (!exactBlocked && !AreRoomPortalsWalkablyConnected(
                                    unionLocalBounds,
                                    placedPropLocalBoundsFloor,
                                    floorLootLocalBounds,
                                    rid,
                                    ox,
                                    oz,
                                    cs,
                                    gw,
                                    gd,
                                    tiles,
                                    rgrid,
                                    openingsLookup,
                                    cells,
                                    baselineReachableLoots,
                                    out _))
                                {
                                    exactBlocked = true;
                                }
                            }

                            if (exactBlocked)
                            {
                                UnityEngine.Object.DestroyImmediate(prop);
                                continue;
                            }

                            MarkStaticModule(prop);
                            MarkNotWalkableNavMeshModifier(prop);
                            placedPropsFloor.Add(cand);
                            if (hasBounds)
                            {
                                placedPropBoundsFloor.Add(unionWorldBounds);
                                placedPropLocalBoundsFloor.Add(unionLocalBounds);
                            }
                            if (propIsBed) roomHasBed = true;
                            if (propIsChalkboard) roomHasChalkboard = true;
                            roomPlaced++;
                            placed++;
                            placedHere = true;
                            break;
                        }
                        if (placedHere) break;
                    }
                }
            }
        }
    }

    private static bool AreRoomPortalsWalkablyConnected(
        Bounds? candidateLocalBounds,
        List<Bounds> existingPropLocalBounds,
        List<Bounds> floorLootLocalBounds,
        string rid,
        float ox,
        float oz,
        float cs,
        int gw,
        int gd,
        string[][] tiles,
        string[][] rgrid,
        Dictionary<(int, int, string), string> openingsLookup,
        List<(int x, int z)> roomCells,
        HashSet<int> requiredLootIndices,
        out HashSet<int> reachableLootIndices)
    {
        reachableLootIndices = new HashSet<int>();
        if (roomCells == null || roomCells.Count == 0) return true;

        const float step = 0.20f;
        const float capsuleRadius = 0.45f; // >= 0.90m clear passable width
        const float extWallHalf = 0.16f;
        const float intWallHalf = 0.12f;
        const float doorHalfOpen = 0.76f;  // Mod_Door_Leaf DOOR_W = 1.52m
        const float openHalfOpen = 0.90f;  // OPEN arch width = 1.80m

        int minGx = int.MaxValue, maxGx = int.MinValue, minGz = int.MaxValue, maxGz = int.MinValue;
        var cellSet = new HashSet<(int x, int z)>(roomCells);
        for (int i = 0; i < roomCells.Count; i++)
        {
            var c = roomCells[i];
            if (c.x < minGx) minGx = c.x;
            if (c.x > maxGx) maxGx = c.x;
            if (c.z < minGz) minGz = c.z;
            if (c.z > maxGz) maxGz = c.z;
        }

        float roomMinX = ox + minGx * cs;
        float roomMaxX = ox + (maxGx + 1) * cs;
        float roomMinZ = oz + minGz * cs;
        float roomMaxZ = oz + (maxGz + 1) * cs;

        var portals = new List<(Vector2 center, Vector2 inward, string kind)>();
        var seenPortals = new HashSet<(int, int)>();
        var obstacles = new List<(float minX, float maxX, float minZ, float maxZ)>();

        void AddWallSegment(float ax, float az, float bx, float bz, float halfT)
        {
            float pad = halfT + capsuleRadius;
            obstacles.Add((
                Mathf.Min(ax, bx) - pad,
                Mathf.Max(ax, bx) + pad,
                Mathf.Min(az, bz) - pad,
                Mathf.Max(az, bz) + pad));
        }

        void AddInflatedBounds(Bounds b, float r)
        {
            if (b.max.x < roomMinX - r || b.min.x > roomMaxX + r || b.max.z < roomMinZ - r || b.min.z > roomMaxZ + r)
                return;
            obstacles.Add((b.min.x - r, b.max.x + r, b.min.z - r, b.max.z + r));
        }

        // Collect room wall jamb segments (with exact portal carvings) and portal inward probes
        for (int i = 0; i < roomCells.Count; i++)
        {
            int cx = roomCells[i].x;
            int cz = roomCells[i].z;
            float cellMinX = ox + cx * cs;
            float cellMaxX = cellMinX + cs;
            float cellMinZ = oz + cz * cs;
            float cellMaxZ = cellMinZ + cs;

            foreach (var dkv in DirInfo)
            {
                int dx = dkv.Value.dx;
                int dz = dkv.Value.dz;
                int nx = cx + dx;
                int nz = cz + dz;
                if (cellSet.Contains((nx, nz)) && tiles[nz][nx] == "F") continue;

                bool isExt = nx < 0 || nx >= gw || nz < 0 || nz >= gd || tiles[nz][nx] == "0";
                float halfT = isExt ? extWallHalf : intWallHalf;
                float ex = ox + (cx + 0.5f + dx * 0.5f) * cs;
                float ez = oz + (cz + 0.5f + dz * 0.5f) * cs;

                openingsLookup.TryGetValue((cx, cz, dkv.Key), out string opk);
                bool isPortal = opk == "D_EXT" || opk == "D_INT" || opk == "OPEN";
                if (isPortal)
                {
                    var pk = (Mathf.RoundToInt(ex * 20f), Mathf.RoundToInt(ez * 20f));
                    if (seenPortals.Add(pk))
                    {
                        portals.Add((new Vector2(ex, ez), new Vector2(-dx, -dz), opk));
                    }

                    float carve = opk == "OPEN" ? openHalfOpen : doorHalfOpen;
                    if (dx == 0)
                    {
                        AddWallSegment(cellMinX, ez, ex - carve, ez, halfT);
                        AddWallSegment(ex + carve, ez, cellMaxX, ez, halfT);
                    }
                    else
                    {
                        AddWallSegment(ex, cellMinZ, ex, ez - carve, halfT);
                        AddWallSegment(ex, ez + carve, ex, cellMaxZ, halfT);
                    }
                }
                else
                {
                    if (dx == 0) AddWallSegment(cellMinX, ez, cellMaxX, ez, halfT);
                    else AddWallSegment(ex, cellMinZ, ex, cellMaxZ, halfT);
                }
            }
        }

        if (candidateLocalBounds.HasValue)
            AddInflatedBounds(candidateLocalBounds.Value, capsuleRadius);

        if (existingPropLocalBounds != null)
        {
            for (int i = 0; i < existingPropLocalBounds.Count; i++)
                AddInflatedBounds(existingPropLocalBounds[i], capsuleRadius);
        }

        var roomLootIndices = new List<int>();
        if (floorLootLocalBounds != null)
        {
            for (int i = 0; i < floorLootLocalBounds.Count; i++)
            {
                Bounds lb = floorLootLocalBounds[i];
                AddInflatedBounds(lb, capsuleRadius);
                int lgx = Mathf.FloorToInt((lb.center.x - ox) / cs);
                int lgz = Mathf.FloorToInt((lb.center.z - oz) / cs);
                if (cellSet.Contains((lgx, lgz)))
                    roomLootIndices.Add(i);
            }
        }

        if (portals.Count == 0) return true;

        int gridW = Mathf.Max(1, Mathf.CeilToInt((roomMaxX - roomMinX) / step));
        int gridH = Mathf.Max(1, Mathf.CeilToInt((roomMaxZ - roomMinZ) / step));
        bool[] free = new bool[gridW * gridH];

        for (int gz = 0; gz < gridH; gz++)
        {
            float pz = roomMinZ + (gz + 0.5f) * step;
            int cellZ = Mathf.FloorToInt((pz - oz) / cs);
            for (int gx = 0; gx < gridW; gx++)
            {
                float px = roomMinX + (gx + 0.5f) * step;
                int cellX = Mathf.FloorToInt((px - ox) / cs);
                if (!cellSet.Contains((cellX, cellZ))) continue;

                bool blocked = false;
                for (int oi = 0; oi < obstacles.Count; oi++)
                {
                    var ob = obstacles[oi];
                    if (px >= ob.minX && px <= ob.maxX && pz >= ob.minZ && pz <= ob.maxZ)
                    {
                        blocked = true;
                        break;
                    }
                }
                if (!blocked) free[gz * gridW + gx] = true;
            }
        }

        int FindClosestFreeNode(Vector2 target, float maxRadius)
        {
            float maxR2 = maxRadius * maxRadius;
            int bestIdx = -1;
            float bestD2 = maxR2;
            int ix0 = Mathf.Clamp(Mathf.FloorToInt((target.x - maxRadius - roomMinX) / step), 0, gridW - 1);
            int ix1 = Mathf.Clamp(Mathf.CeilToInt((target.x + maxRadius - roomMinX) / step), 0, gridW - 1);
            int iz0 = Mathf.Clamp(Mathf.FloorToInt((target.y - maxRadius - roomMinZ) / step), 0, gridH - 1);
            int iz1 = Mathf.Clamp(Mathf.CeilToInt((target.y + maxRadius - roomMinZ) / step), 0, gridH - 1);
            for (int gz = iz0; gz <= iz1; gz++)
            {
                float pz = roomMinZ + (gz + 0.5f) * step;
                float dz = pz - target.y;
                for (int gx = ix0; gx <= ix1; gx++)
                {
                    int idx = gz * gridW + gx;
                    if (!free[idx]) continue;
                    float px = roomMinX + (gx + 0.5f) * step;
                    float dx = px - target.x;
                    float d2 = dx * dx + dz * dz;
                    if (d2 <= bestD2)
                    {
                        bestD2 = d2;
                        bestIdx = idx;
                    }
                }
            }
            return bestIdx;
        }

        var portalNodes = new int[portals.Count];
        for (int pi = 0; pi < portals.Count; pi++)
        {
            Vector2 probe = portals[pi].center + portals[pi].inward * 0.65f;
            int node = FindClosestFreeNode(probe, 0.55f);
            if (node < 0)
            {
                // Baseline check may tolerate no candidate blocking, but candidate prop must NEVER seal any portal
                if (candidateLocalBounds.HasValue) return false;
            }
            portalNodes[pi] = node;
        }

        int startNode = -1;
        for (int pi = 0; pi < portalNodes.Length; pi++)
        {
            if (portalNodes[pi] >= 0) { startNode = portalNodes[pi]; break; }
        }
        if (startNode < 0) return !candidateLocalBounds.HasValue;

        bool[] visited = new bool[gridW * gridH];
        var queue = new Queue<int>(256);
        visited[startNode] = true;
        queue.Enqueue(startNode);
        int[] dxs = { 1, -1, 0, 0 };
        int[] dzs = { 0, 0, 1, -1 };

        while (queue.Count > 0)
        {
            int cur = queue.Dequeue();
            int cgx = cur % gridW;
            int cgz = cur / gridW;
            for (int k = 0; k < 4; k++)
            {
                int ngx = cgx + dxs[k];
                int ngz = cgz + dzs[k];
                if (ngx < 0 || ngx >= gridW || ngz < 0 || ngz >= gridH) continue;
                int nIdx = ngz * gridW + ngx;
                if (!free[nIdx] || visited[nIdx]) continue;
                visited[nIdx] = true;
                queue.Enqueue(nIdx);
            }
        }

        for (int pi = 0; pi < portalNodes.Length; pi++)
        {
            if (portalNodes[pi] < 0 || !visited[portalNodes[pi]])
                return false;
        }

        // Check reachable loot crates in this room (capsule center within 0.85m of unexpanded crate XZ AABB)
        for (int li = 0; li < roomLootIndices.Count; li++)
        {
            int lootIdx = roomLootIndices[li];
            Bounds lb = floorLootLocalBounds[lootIdx];
            bool lootOk = false;
            float reachPad = 0.85f;
            int ix0 = Mathf.Clamp(Mathf.FloorToInt((lb.min.x - reachPad - roomMinX) / step), 0, gridW - 1);
            int ix1 = Mathf.Clamp(Mathf.CeilToInt((lb.max.x + reachPad - roomMinX) / step), 0, gridW - 1);
            int iz0 = Mathf.Clamp(Mathf.FloorToInt((lb.min.z - reachPad - roomMinZ) / step), 0, gridH - 1);
            int iz1 = Mathf.Clamp(Mathf.CeilToInt((lb.max.z + reachPad - roomMinZ) / step), 0, gridH - 1);
            for (int gz = iz0; gz <= iz1 && !lootOk; gz++)
            {
                float pz = roomMinZ + (gz + 0.5f) * step;
                float cz = Mathf.Clamp(pz, lb.min.z, lb.max.z);
                for (int gx = ix0; gx <= ix1; gx++)
                {
                    int idx = gz * gridW + gx;
                    if (!visited[idx]) continue;
                    float px = roomMinX + (gx + 0.5f) * step;
                    float cx = Mathf.Clamp(px, lb.min.x, lb.max.x);
                    float dx = px - cx, dz = pz - cz;
                    if (dx * dx + dz * dz <= reachPad * reachPad)
                    {
                        lootOk = true;
                        break;
                    }
                }
            }
            if (lootOk) reachableLootIndices.Add(lootIdx);
        }

        if (requiredLootIndices != null)
        {
            foreach (int reqIdx in requiredLootIndices)
            {
                if (!reachableLootIndices.Contains(reqIdx)) return false;
            }
        }

        return true;
    }

    private static Bounds TransformBounds(Matrix4x4 mat, Bounds b)
    {
        Vector3 c = b.center;
        Vector3 e = b.extents;
        Vector3 first = mat.MultiplyPoint3x4(new Vector3(c.x - e.x, c.y - e.y, c.z - e.z));
        var res = new Bounds(first, Vector3.zero);
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    res.Encapsulate(mat.MultiplyPoint3x4(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z)));
        return res;
    }

    private static string[] PickPropPaletteForRoomType(string roomType, bool isPipelineV4 = false, int roomCellCount = 999)
    {
        string rt = (roomType ?? string.Empty).ToLowerInvariant();
        if (isPipelineV4)
        {
            if (rt.Contains("bath") || rt.Contains("wc") || rt.Contains("washroom"))
                return new[] { $"{PropRoot}/Prop_BathroomVanity_V4.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx" };
            if (rt.Contains("operating") || rt.Contains("surgery") || rt.Contains("op_") || rt.Contains("shock") || rt.Contains("autopsy"))
                return new[] { $"{PropRoot}/Prop_OperatingTable_V4.fbx", $"{PropRoot}/Prop_LabBench_V4.fbx", $"{PropRoot}/Prop_MedShelf_2m.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx" };
            if (rt.Contains("lab") || rt.Contains("pathology") || rt.Contains("steril") || rt.Contains("morgue"))
                return new[] { $"{PropRoot}/Prop_LabBench_V4.fbx", $"{PropRoot}/Prop_MedShelf_2m.fbx", $"{PropRoot}/Prop_FilingCabinet_V3.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx" };
            if (rt.Contains("ward") || rt.Contains("patient") || rt.Contains("icu"))
                return new[] { $"{PropRoot}/Prop_HospitalBed_V4.fbx", $"{PropRoot}/Prop_MedShelf_2m.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx", $"{PropRoot}/Prop_FilingCabinet_V3.fbx" };
            if (rt.Contains("er_") || rt.Contains("triage") || rt.Contains("exam") || rt.Contains("clinic") || rt.Contains("isolation") || rt.Contains("xray"))
                return new[] { $"{PropRoot}/Prop_ExamTable_V4.fbx", $"{PropRoot}/Prop_HospitalBed_V4.fbx", $"{PropRoot}/Prop_LabBench_V4.fbx", $"{PropRoot}/Prop_FilingCabinet_V3.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx" };
            if (rt.Contains("pharmacy") || rt.Contains("med"))
                return new[] { $"{PropRoot}/Prop_PharmacyCounter_V4.fbx", $"{PropRoot}/Prop_MedShelf_2m.fbx", $"{PropRoot}/Prop_LabBench_V4.fbx", $"{PropRoot}/Prop_TippedShelf_V4.fbx" };
            if (rt.Contains("bedroom") || rt.Contains("apartment_bed"))
                return new[] { $"{PropRoot}/Prop_DoubleBed_V3.fbx", $"{PropRoot}/Prop_Wardrobe_V4.fbx", $"{PropRoot}/Prop_Bed_V3.fbx" };
            if (rt.Contains("kitchen"))
            {
                // Issue #87: compact kitchens (< 6 cells) only receive wall-flush counters/boxes, never Prop_DiningTableSet_V4
                if (roomCellCount < 6)
                    return new[] { $"{PropRoot}/Prop_KitchenCounter_V3.fbx", $"{PropRoot}/Prop_CardboardBoxes_V3.fbx" };
                return new[] { $"{PropRoot}/Prop_KitchenCounter_V3.fbx", $"{PropRoot}/Prop_DiningTableSet_V4.fbx", $"{PropRoot}/Prop_CardboardBoxes_V3.fbx" };
            }
            if (rt.Contains("living") || rt.Contains("residential") || rt.Contains("apartment") || rt.Contains("parish") || rt.Contains("waiting"))
            {
                if (roomCellCount < 6)
                    return new[] { $"{PropRoot}/Prop_Wardrobe_V4.fbx", $"{PropRoot}/Prop_CardboardBoxes_V3.fbx", $"{PropRoot}/Prop_FilingCabinet_V3.fbx" };
                return new[] { $"{PropRoot}/Prop_SofaTable_V3.fbx", $"{PropRoot}/Prop_DiningTableSet_V4.fbx", $"{PropRoot}/Prop_Wardrobe_V4.fbx" };
            }
            if (rt.Contains("workshop") || rt.Contains("garage") || rt.Contains("hardware") || rt.Contains("garden_shed"))
                return new[] { $"{PropRoot}/Prop_Workbench_V3.fbx", $"{PropRoot}/Prop_TippedShelf_V4.fbx", $"{PropRoot}/Prop_PalletStack_V3.fbx", $"{PropRoot}/Prop_StorageRack.fbx" };
            if (rt.Contains("storage") || rt.Contains("stock") || rt.Contains("parts") || rt.Contains("armory") || rt.Contains("electrical") || rt.Contains("pantry") || rt.Contains("alcove"))
                return new[] { $"{PropRoot}/Prop_TippedShelf_V4.fbx", $"{PropRoot}/Prop_PalletStack_V3.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx", $"{PropRoot}/Prop_CardboardBoxes_V3.fbx" };
            if (rt.Contains("market") || rt.Contains("bakery") || rt.Contains("shop") || rt.Contains("counter") || rt.Contains("post"))
                return new[] { $"{PropRoot}/Prop_PharmacyCounter_V4.fbx", $"{PropRoot}/Prop_TippedShelf_V4.fbx", $"{PropRoot}/Prop_PalletStack_V3.fbx" };
            if (rt.Contains("office") || rt.Contains("study") || rt.Contains("guard") || rt.Contains("reception"))
                return new[] { $"{PropRoot}/Prop_OfficeDesk.fbx", $"{PropRoot}/Prop_FilingCabinet_V3.fbx", $"{PropRoot}/Prop_Wardrobe_V4.fbx" };
        }
        if (rt.Contains("clinic") || rt.Contains("triage"))
            return new[] { $"{PropRoot}/Prop_ExamTable.fbx", $"{PropRoot}/Prop_FilingCabinet_V3.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx" };
        if (rt.Contains("pharmacy") || rt.Contains("med"))
            return new[] { $"{PropRoot}/Prop_MedShelf_2m.fbx", $"{PropRoot}/Prop_FilingCabinet_V3.fbx", $"{PropRoot}/Prop_CardboardBoxes_V3.fbx" };
        if (rt.Contains("bedroom"))
            return new[] { $"{PropRoot}/Prop_DoubleBed_V3.fbx", $"{PropRoot}/Prop_Bed_V3.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx" };
        if (rt.Contains("kitchen"))
            return new[] { $"{PropRoot}/Prop_KitchenCounter_V3.fbx", $"{PropRoot}/Prop_CardboardBoxes_V3.fbx" };
        if (rt.Contains("living") || rt.Contains("residential") || rt.Contains("apartment") || rt.Contains("parish"))
            return new[] { $"{PropRoot}/Prop_SofaTable_V3.fbx", $"{PropRoot}/Prop_OfficeDesk.fbx", $"{PropRoot}/Prop_Bed_V3.fbx" };
        if (rt.Contains("workshop") || rt.Contains("garage") || rt.Contains("hardware"))
            return new[] { $"{PropRoot}/Prop_Workbench_V3.fbx", $"{PropRoot}/Prop_PalletStack_V3.fbx", $"{PropRoot}/Prop_StorageRack.fbx" };
        if (rt.Contains("storage") || rt.Contains("stock") || rt.Contains("parts") || rt.Contains("armory") || rt.Contains("electrical") || rt.Contains("gym_locker"))
            return new[] { $"{PropRoot}/Prop_PalletStack_V3.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx", $"{PropRoot}/Prop_CardboardBoxes_V3.fbx", $"{PropRoot}/Prop_StorageRack.fbx" };
        if (rt.Contains("market") || rt.Contains("bakery") || rt.Contains("shop") || rt.Contains("counter") || rt.Contains("post"))
            return new[] { $"{PropRoot}/Prop_PharmacyCounter_2m.fbx", $"{PropRoot}/Prop_PalletStack_V3.fbx", $"{PropRoot}/Prop_CardboardBoxes_V3.fbx" };
        if (rt.Contains("classroom"))
            return new[] { $"{PropRoot}/Prop_SchoolChalkboard_V3.fbx", $"{PropRoot}/Prop_SchoolDeskRow_V3.fbx", $"{PropRoot}/Prop_OfficeDesk.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx" };
        if (rt.Contains("teacher"))
            return new[] { $"{PropRoot}/Prop_OfficeDesk.fbx", $"{PropRoot}/Prop_FilingCabinet_V3.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx", $"{PropRoot}/Prop_SchoolDeskRow_V3.fbx" };
        if (rt.Contains("school") || rt.Contains("class") || rt.Contains("office") || rt.Contains("civic") || rt.Contains("council") || rt.Contains("guard"))
            return new[] { $"{PropRoot}/Prop_FilingCabinet_V3.fbx", $"{PropRoot}/Prop_LockerUnit_V3.fbx", $"{PropRoot}/Prop_OfficeDesk.fbx" };
        return new[] { $"{PropRoot}/Prop_FilingCabinet_V3.fbx", $"{PropRoot}/Prop_CardboardBoxes_V3.fbx" };
    }

    private static int PopulateWorldV2Environment(
        Transform dressingRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        List<(float cx, float cz, float hw, float hd)> poiRects,
        Dictionary<string, Material> mats,
        int seed,
        WorldPlacementRegistry registry,
        Dictionary<string, Bounds> modelBoundsCache,
        Dictionary<string, Bounds> modelGroundBoundsCache,
        List<Light> outStreetLights,
        List<(Vector2 a, Vector2 b, float halfWidth)> outDrivewayPaints,
        List<(Vector2 a, Vector2 b, float halfWidth)> outWalkwayPaints,
        List<(Vector2 center, float radius)> outPavedZones,
        bool isPipelineV4 = false,
        bool zeroFakeFillers = false,
        List<Vector2[]> outV4PavedPolygons = null,
        List<(Vector2 a, Vector2 b, float halfWidth, string matKey, float uvScale)> outV4AccessDriveways = null,
        List<Vector2[]> outV4TerracePolygons = null,
        List<V4TerraceCandidate> v4TerraceCandidates = null,
        List<Vector2> exteriorDoors = null,
        SectorFeaturesData sectorFeatures = null)
    {
        var rng = new System.Random(seed ^ 0x5E7D2E55);
        float worldSize = Num(world["worldSizeMeters"]);
        string sectorId = Str(world["sectorId"]);
        bool isAltstadt = string.Equals(sectorId, "sector_02_altstadt", StringComparison.OrdinalIgnoreCase);
        int count = 0;
        int nextGroupId = 1;

        // Generic SectorFeatures (waterways, bridges, clarifierBasins) — spawned BEFORE trees, bushes, fences, vehicles & ground cover!
        if (sectorFeatures != null && sectorFeatures.HasAny)
        {
            Transform sfRoot = CreateChild(dressingRoot, "SectorFeatures").transform;
            count += PopulateSectorFeatures(sfRoot, sectorFeatures, terrain, mats, registry, modelBoundsCache);
        }

        // Read optional v2 worldDetails config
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

        // Read terrain splatmap once so bushes & greenery strictly respect grass-only terrain
        TerrainData td = terrain.terrainData;
        int alphaRes = td.alphamapResolution;
        float[,,] baseAlpha = td.GetAlphamaps(0, 0, alphaRes, alphaRes);

        var blockedSpecialZones = new List<(Vector2 pos, float radius)>();
        var blockedInfillZones = new List<(Vector2 pos, float radius)>();
        var drivewayCutouts = new List<(Vector2 pos, float radius)>();
        var placedTrees = new List<Vector2>();
        int placedParcelCount = 0;

        foreach (object o in (List<object>)world["playerSpawns"])
        {
            var p = (List<object>)((Dictionary<string, object>)o)["position"];
            Vector2 sp = new Vector2(Num(p[0]), Num(p[1]));
            blockedSpecialZones.Add((sp, 16f));
            blockedInfillZones.Add((sp, 18f));
        }
        foreach (object o in (List<object>)world["exfils"])
        {
            var p = (List<object>)((Dictionary<string, object>)o)["position"];
            Vector2 ex = new Vector2(Num(p[0]), Num(p[1]));
            blockedSpecialZones.Add((ex, 16f));
            blockedInfillZones.Add((ex, 18f));
        }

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
                    blockedInfillZones.Add((center, rad + 6f));
                    outPavedZones.Add((center, rad + 2.0f));
                }
                else if (kind == "parking_lot" || kind == "quarantine_barricade" || kind == "construction_yard")
                {
                    // Prevent BlockInfill from dropping shipping containers/houses/trees onto parking lots (BUG-002)
                    blockedInfillZones.Add((center, rad + 5.0f));
                    if (!isPipelineV4)
                    {
                        outPavedZones.Add((center, rad + 1.5f));
                    }
                }
            }
        }

        // Pipeline v4: Pre-collect pavedZones polygons & accessDriveways + archetypeBuilding driveways/walkways BEFORE curbs/sidewalks/trees/fences!
        var v4PavedZonesJson = new List<Dictionary<string, object>>();
        var v4AccessDriveways = outV4AccessDriveways ?? new List<(Vector2 a, Vector2 b, float halfWidth, string matKey, float uvScale)>();
        if (isPipelineV4 && world.TryGetValue("pavedZones", out object pzObj) && pzObj is List<object> pzList)
        {
            foreach (object pzo in pzList)
            {
                var pz = (Dictionary<string, object>)pzo;
                v4PavedZonesJson.Add(pz);
                string pzId = Str(pz["id"]);
                string pzSurface = pz.TryGetValue("surface", out object pzSurfObj) ? Str(pzSurfObj) : "asphalt";
                string pzKind = pz.TryGetValue("kind", out object pzKindObj) && pzKindObj != null ? Str(pzKindObj) : null;
                (string pzMatKey, float pzUvScale) = ResolveV4PavedZoneStyle(pzId, pzSurface, pzKind);

                if (pz.TryGetValue("polygon", out object polyObj) && polyObj is List<object> polyList && polyList.Count >= 3)
                {
                    var poly = new Vector2[polyList.Count];
                    Vector2 sum = Vector2.zero;
                    for (int pi = 0; pi < polyList.Count; pi++)
                    {
                        var pt = (List<object>)polyList[pi];
                        poly[pi] = new Vector2(Num(pt[0]), Num(pt[1]));
                        sum += poly[pi];
                    }
                    outV4PavedPolygons?.Add(poly);
                    Vector2 pc = sum / poly.Length;
                    float maxR = 4f;
                    for (int pi = 0; pi < poly.Length; pi++)
                    {
                        float d = Vector2.Distance(pc, poly[pi]);
                        if (d > maxR) maxR = d;
                    }
                    blockedInfillZones.Add((pc, maxR + 2.0f));
                }
                if (pz.TryGetValue("accessDriveways", out object adObj) && adObj is List<object> adList)
                {
                    foreach (object ado in adList)
                    {
                        var ad = (Dictionary<string, object>)ado;
                        var st = (List<object>)ad["start"];
                        var en = (List<object>)ad["end"];
                        float hw = ad.TryGetValue("widthMeters", out object wmObj) ? Num(wmObj) * 0.5f : 3.0f;
                        Vector2 aPt = new Vector2(Num(st[0]), Num(st[1]));
                        Vector2 bPt = new Vector2(Num(en[0]), Num(en[1]));
                        drivewayCutouts.Add((aPt, hw + 0.15f));
                        // Keep pavedZone entrances in dedicated v4AccessDriveways (NOT outDrivewayPaints -> zero beige paver patches in asphalt lots!)
                        v4AccessDriveways.Add((aPt, bPt, hw, pzMatKey, pzUvScale));
                    }
                }
            }
        }
        var outWalkwayPolylines = new List<(List<Vector2> pts, float halfWidth)>();
        if (isPipelineV4 && world.TryGetValue("archetypeBuildings", out object archPreObj) && archPreObj is List<object> archPreList)
        {
            foreach (object ao in archPreList)
            {
                var ab = (Dictionary<string, object>)ao;
                if (ab.TryGetValue("driveway", out object dwObj) && dwObj is Dictionary<string, object> dw)
                {
                    var st = (List<object>)dw["start"];
                    var en = (List<object>)dw["end"];
                    float hw = dw.TryGetValue("widthMeters", out object wmObj) ? Num(wmObj) * 0.5f : 1.7f;
                    Vector2 aPt = new Vector2(Num(st[0]), Num(st[1]));
                    Vector2 bPt = new Vector2(Num(en[0]), Num(en[1]));
                    drivewayCutouts.Add((aPt, hw + 0.12f));
                    outDrivewayPaints.Add((aPt, bPt, hw));
                }
                if (ab.TryGetValue("walkway", out object wkObj) && wkObj is Dictionary<string, object> wk)
                {
                    float hw = wk.TryGetValue("widthMeters", out object wmObj) ? Num(wmObj) * 0.5f : 0.75f;
                    List<Vector2> wkPts = ParseWalkwayPoints(wk);
                    if (wkPts.Count >= 2)
                    {
                        outWalkwayPolylines.Add((wkPts, hw));
                        for (int wi = 0; wi < wkPts.Count - 1; wi++)
                        {
                            outWalkwayPaints.Add((wkPts[wi], wkPts[wi + 1], hw));
                        }
                    }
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

        bool IsObbClearOfAllRoads(in WorldObb2D obb, float roadPad)
        {
            if (MinDistToAnyRoadEdge(obb.CenterX, obb.CenterZ, out _) < roadPad) return false;
            for (int c = 0; c < 4; c++)
            {
                obb.GetCorner(c, out float cx, out float cz);
                if (cx < 8f || cx > worldSize - 8f || cz < 8f || cz > worldSize - 8f) return false;
                if (MinDistToAnyRoadEdge(cx, cz, out _) < roadPad) return false;
            }
            return true;
        }

        bool IsClearOfDriveways(float x, float z, float pad)
        {
            Vector2 pt = new Vector2(x, z);
            foreach (var dw in outDrivewayPaints)
            {
                if (DistToSegment2D(pt, dw.a, dw.b) < dw.halfWidth + pad) return false;
            }
            foreach (var ad in v4AccessDriveways)
            {
                if (DistToSegment2D(pt, ad.a, ad.b) < ad.halfWidth + pad) return false;
            }
            foreach (var dc in drivewayCutouts)
            {
                if (Vector2.Distance(pt, dc.pos) < dc.radius + pad) return false;
            }
            return true;
        }

        bool IsClearOfWalkways(float x, float z, float pad)
        {
            Vector2 pt = new Vector2(x, z);
            foreach (var wk in outWalkwayPaints)
            {
                if (DistToSegment2D(pt, wk.a, wk.b) < wk.halfWidth + pad) return false;
            }
            return true;
        }

        bool IsClearOfExteriorDoors(float x, float z, float minClearance)
        {
            if (exteriorDoors == null || exteriorDoors.Count == 0) return true;
            Vector2 pt = new Vector2(x, z);
            float minSq = minClearance * minClearance;
            for (int di = 0; di < exteriorDoors.Count; di++)
            {
                if ((pt - exteriorDoors[di]).sqrMagnitude < minSq) return false;
            }
            return true;
        }

        bool IsClearOfRoadsAndPois(float x, float z, float roadPad, float poiPad)
        {
            if (x < 10f || x > worldSize - 10f || z < 10f || z > worldSize - 10f) return false;
            foreach (var r in poiRects)
            {
                if (Mathf.Abs(x - r.cx) < r.hw + poiPad && Mathf.Abs(z - r.cz) < r.hd + poiPad) return false;
            }
            return MinDistToAnyRoadEdge(x, z, out _) >= roadPad;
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

        bool IsClearOfInfillZones(float x, float z, float extraPad = 0f)
        {
            Vector2 pt = new Vector2(x, z);
            foreach (var zne in blockedInfillZones)
            {
                if (Vector2.Distance(pt, zne.pos) < zne.radius + extraPad) return false;
            }
            return true;
        }

        bool IsClearOfPavedZones(float x, float z, float extraPad = 0f)
        {
            Vector2 pt = new Vector2(x, z);
            foreach (var pz in outPavedZones)
            {
                if (Vector2.Distance(pt, pz.center) < pz.radius + extraPad) return false;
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

        bool IsGrassSplatAt(float wx, float wz, float sampleRadius)
        {
            Vector2[] offsets =
            {
                Vector2.zero,
                new Vector2(sampleRadius, 0f),
                new Vector2(-sampleRadius, 0f),
                new Vector2(0f, sampleRadius),
                new Vector2(0f, -sampleRadius),
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                float sx = wx + offsets[i].x;
                float sz = wz + offsets[i].y;
                if (sx < 4f || sx > worldSize - 4f || sz < 4f || sz > worldSize - 4f) return false;
                int ax = Mathf.Clamp(Mathf.RoundToInt((sx / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int az = Mathf.Clamp(Mathf.RoundToInt((sz / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                if (baseAlpha[az, ax, 0] > 0.06f || baseAlpha[az, ax, 2] > 0.12f) return false;
                if (baseAlpha[az, ax, 1] < 0.45f) return false;
            }
            return true;
        }

        // 100% Pipeline v3 European Vehicles — all doors cleanly closed (BUG-026, zero ajar doors / zero legacy blocky cars!)
        string[] vehicleModels =
        {
            $"{V3VehicleRoot}/Prop_Veh_Hatchback_V3.fbx",
            $"{V3VehicleRoot}/Prop_Veh_Sedan_V3.fbx",
            $"{V3VehicleRoot}/Prop_Veh_Kombi_V3.fbx",
            $"{V3VehicleRoot}/Prop_Veh_SUV_V3.fbx",
            $"{V3VehicleRoot}/Prop_Veh_DeliveryVan_V3.fbx",
        };

        // Compact cars that fit comfortably inside a 3.3m x 5.2m x 2.45m carport without clipping roof or posts
        string[] carportSafeVehicleModels =
        {
            $"{V3VehicleRoot}/Prop_Veh_Hatchback_V3.fbx",
            $"{V3VehicleRoot}/Prop_Veh_Sedan_V3.fbx",
            $"{V3VehicleRoot}/Prop_Veh_Kombi_V3.fbx",
            $"{V3VehicleRoot}/Prop_Veh_SUV_V3.fbx",
        };

        string ambulanceRtwFbx = $"{V3VehicleRoot}/Prop_Veh_AmbulanceRTW_V3.fbx";
        string[] carPaintPool =
        {
            "Mat_CarBodySilver", "Mat_CarBodySlateBlue", "Mat_CarBody",
            "Mat_CarBodyWhite", "Mat_CarBodyOlive", "Mat_CarBodyBurgundy"
        };
        string[] vanPaintPool = { "Mat_CarBodyWhite", "Mat_CarBodySilver", "Mat_CarBodySlateBlue" };
        string[] carPaintPoolV4 =
        {
            "Mat_CarBody_V4_Silver", "Mat_CarBody_V4_SlateBlue", "Mat_CarBody_V4_Charcoal",
            "Mat_CarBody_V4_White", "Mat_CarBody_V4_Olive", "Mat_CarBody_V4_Burgundy"
        };
        string[] vanPaintPoolV4 = { "Mat_CarBody_V4_White", "Mat_CarBody_V4_Silver", "Mat_CarBody_V4_SlateBlue" };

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

        // Dynamic slope foundation plinth computed from real ground-level local mesh bounds (BUG-005)
        void AttachSlopeFoundationPlinth(GameObject house, Bounds groundLocalBounds, float minCornerTerrainY, Material plinthMat)
        {
            float scaleY = Mathf.Max(0.1f, house.transform.localScale.y);
            float topLocalY = 0.02f;
            float neededBottomLocalY = (minCornerTerrainY - 0.90f - house.transform.position.y) / scaleY;
            float bottomLocalY = Mathf.Min(-1.8f, neededBottomLocalY);
            float plinthHeight = Mathf.Max(1.6f, topLocalY - bottomLocalY);
            float centerLocalY = 0.5f * (topLocalY + bottomLocalY);

            // Slight inset keeps concrete slope skirt cleanly flush under brick walls without protruding shelves
            float width = Mathf.Max(2.0f, groundLocalBounds.size.x - 0.28f);
            float depth = Mathf.Max(2.0f, groundLocalBounds.size.z - 0.28f);

            GameObject plinth = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plinth.name = "FoundationPlinth_SlopeSkirt";
            plinth.transform.SetParent(house.transform, false);
            plinth.transform.localPosition = new Vector3(groundLocalBounds.center.x, centerLocalY, groundLocalBounds.center.z);
            plinth.transform.localScale = new Vector3(width, plinthHeight, depth);
            plinth.GetComponent<MeshRenderer>().sharedMaterial = plinthMat;
            MarkStaticModule(plinth);
        }

        // Unified OBB-checked, 4-wheel slope-grounded v3 vehicle spawner with explicit surfaceElevationOffset, paint palette & subtle flat-tire tilt!
        bool TrySpawnVehicle(
            Transform parent,
            string namePrefix,
            Vector2 pos2,
            float targetHeadingYawDeg,
            string fbx,
            int groupId,
            bool mustClearAllRoads,
            float roadPad,
            float surfaceElevationOffset = 0.024f,
            bool allowFlatTireTilt = true)
        {
            if (pos2.x < 10f || pos2.x > worldSize - 10f || pos2.y < 10f || pos2.y > worldSize - 10f) return false;
            if (!IsClearOfSpecialZones(pos2.x, pos2.y, 2.0f)) return false;
            if (IsPointInsideWaterway(pos2, sectorFeatures, 1.0f) || IsPointOnBridgeCorridor(pos2, sectorFeatures, 1.5f, 1.5f) || IsPointInsideHelipad(pos2, sectorFeatures, 2.5f)) return false;

            Bounds localB = GetModelLocalBounds(fbx, modelBoundsCache);
            float finalYaw = targetHeadingYawDeg + GetVehicleYawCorrection(localB);
            Quaternion flatRot = Quaternion.Euler(0f, finalYaw, 0f);
            WorldObb2D obb = ComputeCandidateObb(new Vector3(pos2.x, 0f, pos2.y), flatRot, Vector3.one, localB);

            if (mustClearAllRoads && !IsObbClearOfAllRoads(in obb, roadPad)) return false;

            // 4-wheel terrain contact & slope check
            SampleObbCornerHeights(terrain, in obb, out float minY, out float maxY, out float avgY);
            if (maxY - minY > 0.65f) return false;
            float terrainSlope = Vector3.Angle(Vector3.up, terrain.terrainData.GetInterpolatedNormal(
                Mathf.Clamp01(pos2.x / worldSize), Mathf.Clamp01(pos2.y / worldSize)));
            if (terrainSlope > 14.5f) return false;

            // Hard check against central OBB registry (Building>=1.25m, Container>=1.05m, Vehicle>=1.05m, Fence>=0.70m!)
            if (!registry.CanPlace(in obb, PlacementCategory.Vehicle, groupId)) return false;

            Quaternion tiltedRot = AlignObbToFourCornerTerrain(terrain, in obb, finalYaw, 14f);
            // Controlled Decay: 18% subtle flat-tire lean (2.5..3.4 deg) on civilian cars
            bool isRtw = fbx.IndexOf("AmbulanceRTW", StringComparison.OrdinalIgnoreCase) >= 0;
            if (allowFlatTireTilt && !isRtw && rng.NextDouble() < 0.18)
            {
                float rollSign = rng.NextDouble() < 0.5 ? -1f : 1f;
                float flatTilt = rollSign * (2.5f + (float)(rng.NextDouble() * 0.9));
                tiltedRot = tiltedRot * Quaternion.Euler(0.8f, 0f, flatTilt);
            }

            float centerY = terrain.SampleHeight(new Vector3(pos2.x, 0f, pos2.y));
            float spawnY = Mathf.Min(centerY, avgY) + surfaceElevationOffset;
            string goName = $"{namePrefix}_{count}";

            GameObject car = SpawnModule(fbx, goName, parent, new Vector3(pos2.x, spawnY, pos2.y), tiltedRot, mats, addCollider: true);

            // Remap RTW/Police livery atlases strictly per emergency vehicle instance (ZERO livery leak onto civilian cars!)
            bool isPolice = fbx.IndexOf("PoliceTransporter", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isRtw)
            {
                if (mats.TryGetValue("Mat_CarBodyRTW_V4", out Material rtwMat))
                {
                    ReplaceWallOuterMaterial(car, "Mat_CarBodyWhite", rtwMat);
                    ReplaceWallOuterMaterial(car, "Mat_CarBodyRescueRed", rtwMat);
                }
            }
            else if (isPolice)
            {
                if (mats.TryGetValue("Mat_CarBodyPolice_V4", out Material polMat))
                {
                    ReplaceWallOuterMaterial(car, "Mat_CarBodySilver", polMat);
                    ReplaceWallOuterMaterial(car, "Mat_CarBodyPoliceBlue", polMat);
                }
            }
            else
            {
                bool isVan = fbx.IndexOf("DeliveryVan", StringComparison.OrdinalIgnoreCase) >= 0;
                string[] pool = isPipelineV4 ? (isVan ? vanPaintPoolV4 : carPaintPoolV4) : (isVan ? vanPaintPool : carPaintPool);
                string paintName = pool[Math.Abs(seed + count * 17) % pool.Length];
                if (mats.TryGetValue(paintName, out Material paintMat))
                {
                    ReplaceWallOuterMaterial(car, "Slot_CarPaint", paintMat);
                }
            }

            ZseRenderingLayers.ApplyRendererLayerMask(car.transform, ZseRenderingLayers.VehicleMask);
            MarkStaticModule(car);
            registry.Register(goName, in obb, PlacementCategory.Vehicle, groupId);
            count++;
            return true;
        }

        // Unified slope-safe tree spawner with OBB registry & 0 roof clipping
        bool TrySpawnTree(Transform parent, string namePrefix, float tx, float tz, string fbx, float minScale, float maxScale, float minTreeDist)
        {
            if (tx < 8f || tx > worldSize - 8f || tz < 8f || tz > worldSize - 8f) return false;
            if (!IsClearOfSpecialZones(tx, tz, 2.5f)) return false;
            if (!IsClearOfDriveways(tx, tz, 2.2f)) return false;
            if (!IsClearOfWalkways(tx, tz, 1.6f)) return false;
            if (!IsClearOfPavedZones(tx, tz, 1.5f)) return false;
            if (MinDistToAnyRoadEdge(tx, tz, out _) < 2.8f) return false;
            Vector2 treeCheckPt = new Vector2(tx, tz);
            if (IsPointInsideWaterway(treeCheckPt, sectorFeatures, 1.5f) || IsPointOnBridgeCorridor(treeCheckPt, sectorFeatures, 1.5f, 1.5f) || IsPointInsideHelipad(treeCheckPt, sectorFeatures, 2.0f)) return false;

            Vector2 pt = new Vector2(tx, tz);
            foreach (Vector2 ot in placedTrees)
            {
                if (Vector2.Distance(pt, ot) < minTreeDist) return false;
            }

            WorldObb2D trunkObb = WorldObb2D.FromAxisAligned(tx, tz, 0.45f, 0.45f);
            if (!registry.CanPlace(in trunkObb, PlacementCategory.Tree)) return false;

            float ty = terrain.SampleHeight(new Vector3(tx, 0f, tz)) - 0.10f;
            string goName = $"{namePrefix}_{count}";
            GameObject tree = SpawnModule(fbx, goName, parent, new Vector3(tx, ty, tz), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
            SanitizeTreeBarkMaterials(tree, fbx, mats);
            float sc = minScale + (float)(rng.NextDouble() * (maxScale - minScale));
            tree.transform.localScale = Vector3.one * sc;
            CapsuleCollider trunkCol = tree.AddComponent<CapsuleCollider>();
            trunkCol.center = new Vector3(0f, 1.5f, 0f);
            trunkCol.radius = 0.30f;
            trunkCol.height = 3.0f;
            MarkStaticModule(tree);
            registry.Register(goName, in trunkObb, PlacementCategory.Tree);
            placedTrees.Add(pt);
            count++;
            return true;
        }

        // Unified Grass-Only, slope-sunk, OBB-checked bush spawner (BUG-006)
        bool TrySpawnBush(Transform parent, string namePrefix, float bx, float bz, float minScale, float maxScale)
        {
            if (bx < 8f || bx > worldSize - 8f || bz < 8f || bz > worldSize - 8f) return false;
            if (!IsClearOfSpecialZones(bx, bz, 2.0f)) return false;
            if (!IsClearOfPavedZones(bx, bz, 1.0f)) return false;
            if (!IsClearOfDriveways(bx, bz, 1.2f)) return false;
            if (!IsClearOfWalkways(bx, bz, 1.2f)) return false;
            if (!IsClearOfExteriorDoors(bx, bz, 1.8f)) return false;
            if (MinDistToAnyRoadEdge(bx, bz, out _) < 2.8f) return false;
            Vector2 bushCheckPt = new Vector2(bx, bz);
            if (IsPointInsideWaterway(bushCheckPt, sectorFeatures, 1.2f) || IsPointOnBridgeCorridor(bushCheckPt, sectorFeatures, 1.2f, 1.2f) || IsPointInsideHelipad(bushCheckPt, sectorFeatures, 1.5f)) return false;
            if (!IsGrassSplatAt(bx, bz, 0.85f)) return false;

            string fbx = $"{V2ModelRoot}/Prop_Bush_AutumnCluster.fbx";
            Bounds localB = GetModelLocalBounds(fbx, modelBoundsCache);
            float sc = minScale + (float)(rng.NextDouble() * (maxScale - minScale));
            float yaw = (float)(rng.NextDouble() * 360.0);
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            WorldObb2D obb = ComputeCandidateObb(new Vector3(bx, 0f, bz), rot, Vector3.one * sc, localB);

            if (!registry.CanPlace(in obb, PlacementCategory.Bush)) return false;

            // Sample exact 4 OBB corners + center and sink deeply into slope so NO lobe ever floats
            SampleObbCornerHeights(terrain, in obb, out float minY, out float maxY, out _);
            if (maxY - minY > 0.95f) return false;

            float sinkY = minY - 0.14f;
            string goName = $"{namePrefix}_{count}";
            GameObject bush = SpawnModule(fbx, goName, parent, new Vector3(bx, sinkY, bz), rot, mats, addCollider: false);
            bush.transform.localScale = Vector3.one * sc;
            MarkStaticModule(bush);
            registry.Register(goName, in obb, PlacementCategory.Bush);
            count++;
            return true;
        }

        // Mathematically verified world-space orthonormal fence/hedge/wall slope spawner (BUG-004, BUG-027, BUG-014)
        bool TrySpawnFenceSegment(Transform parent, string namePrefix, Vector2 mid, Vector2 alongDir, string fbx, bool addCollider = true, int groupId = 0)
        {
            if (mid.x < 10f || mid.x > worldSize - 10f || mid.y < 10f || mid.y > worldSize - 10f) return false;
            if (!IsClearOfSpecialZones(mid.x, mid.y, 1.2f)) return false;

            Vector2 dirNorm = alongDir.sqrMagnitude > 1e-6f ? alongDir.normalized : Vector2.right;
            Vector2 pA = mid - dirNorm * 1.95f;
            Vector2 pB = mid + dirNorm * 1.95f;
            // Check midpoint AND both segment endpoints against every driveway and front-door walkway (0 blocked garages/walkways!)
            if (!IsClearOfDriveways(mid.x, mid.y, 0.35f) ||
                !IsClearOfDriveways(pA.x, pA.y, 0.25f) ||
                !IsClearOfDriveways(pB.x, pB.y, 0.25f))
            {
                return false;
            }
            if (!IsClearOfWalkways(mid.x, mid.y, 0.25f) ||
                !IsClearOfWalkways(pA.x, pA.y, 0.15f) ||
                !IsClearOfWalkways(pB.x, pB.y, 0.15f))
            {
                return false;
            }
            if (MinDistToAnyRoadEdge(mid.x, mid.y, out _) < 2.2f ||
                MinDistToAnyRoadEdge(pA.x, pA.y, out _) < 2.0f ||
                MinDistToAnyRoadEdge(pB.x, pB.y, out _) < 2.0f)
            {
                return false;
            }
            if (IsPointInsideWaterway(mid, sectorFeatures, 0.8f) ||
                IsPointInsideWaterway(pA, sectorFeatures, 0.8f) ||
                IsPointInsideWaterway(pB, sectorFeatures, 0.8f) ||
                IsPointOnBridgeCorridor(mid, sectorFeatures, 1.0f, 1.0f) ||
                IsPointInsideHelipad(mid, sectorFeatures, 1.5f) ||
                IsPointInsideHelipad(pA, sectorFeatures, 1.5f) ||
                IsPointInsideHelipad(pB, sectorFeatures, 1.5f))
            {
                return false;
            }

            float yA = terrain.SampleHeight(new Vector3(pA.x, 0f, pA.y));
            float yB = terrain.SampleHeight(new Vector3(pB.x, 0f, pB.y));
            float yMid = terrain.SampleHeight(new Vector3(mid.x, 0f, mid.y));
            float slopeDeg = Mathf.Abs(Mathf.Atan2(yB - yA, 3.9f) * Mathf.Rad2Deg);
            if (slopeDeg > 20f) return false;

            // Exact orthonormal basis: local +X maps strictly to tangent (pA -> pB) along the real terrain slope!
            Vector3 worldA = new Vector3(pA.x, yA, pA.y);
            Vector3 worldB = new Vector3(pB.x, yB, pB.y);
            Vector3 tangent = (worldB - worldA).normalized;
            Vector3 fwd = Vector3.Cross(tangent, Vector3.up);
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 orthoUp = Vector3.Cross(fwd, tangent).normalized;
            Quaternion rot = Quaternion.LookRotation(fwd, orthoUp);

            // Guarantee BOTH endpoints and midpoint sit below terrain (zero floating slats on convex crests!)
            float lineMidY = 0.5f * (yA + yB);
            float groundY = Mathf.Min(yMid, lineMidY) - 0.12f;

            Bounds localB = GetModelLocalBounds(fbx, modelBoundsCache);
            WorldObb2D obb = ComputeCandidateObb(new Vector3(mid.x, groundY, mid.y), rot, Vector3.one, localB);
            if (!registry.CanPlace(in obb, PlacementCategory.Fence, groupId)) return false;

            string goName = $"{namePrefix}_{count}";
            GameObject seg = SpawnModule(fbx, goName, parent, new Vector3(mid.x, groundY, mid.y), rot, mats, addCollider: addCollider);
            MarkStaticModule(seg);
            registry.Register(goName, in obb, PlacementCategory.Fence, groupId);
            count++;
            return true;
        }

        // Helper: 4-sided closed garden enclosure with 1 matching open walkable garden gate (BUG-019, Issue #89)
        void TrySpawnClosedGardenPlot(Transform parent, string namePrefix, Vector2 center, float halfW, float halfD, string fenceFbx, int groupId, int gateSide)
        {
            string matchingGateFbx = ResolveMatchingGardenGateFbx(fenceFbx);
            // Pre-check that the garden perimeter stays clear of roads and special zones before building walls
            Vector2[] checkCorners =
            {
                center + new Vector2(-halfW, -halfD),
                center + new Vector2(halfW, -halfD),
                center + new Vector2(halfW, halfD),
                center + new Vector2(-halfW, halfD),
            };
            for (int c = 0; c < 4; c++)
            {
                if (MinDistToAnyRoadEdge(checkCorners[c].x, checkCorners[c].y, out _) < 2.4f) return;
                if (!IsClearOfSpecialZones(checkCorners[c].x, checkCorners[c].y, 1.4f)) return;
            }

            void BuildEdge(Vector2 start, Vector2 end, bool withGate)
            {
                float edgeLen = Vector2.Distance(start, end);
                int segs = Mathf.Max(1, Mathf.RoundToInt(edgeLen / 4.0f));
                Vector2 edgeDir = (end - start) / Mathf.Max(0.001f, edgeLen);
                int gateIdx = withGate ? (segs / 2) : -1;
                for (int s = 0; s < segs; s++)
                {
                    float frac = (s + 0.5f) / segs;
                    Vector2 mid = Vector2.Lerp(start, end, frac);
                    string segFbx = (s == gateIdx) ? matchingGateFbx : fenceFbx;
                    string segName = (s == gateIdx) ? $"{namePrefix}Gate" : namePrefix;
                    TrySpawnFenceSegment(parent, segName, mid, edgeDir, segFbx, addCollider: true, groupId: groupId);
                }
            }

            Vector2 sw = center + new Vector2(-halfW, -halfD);
            Vector2 se = center + new Vector2(halfW, -halfD);
            Vector2 ne = center + new Vector2(halfW, halfD);
            Vector2 nw = center + new Vector2(-halfW, halfD);

            BuildEdge(sw, se, gateSide == 0);
            BuildEdge(se, ne, gateSide == 1);
            BuildEdge(ne, nw, gateSide == 2);
            BuildEdge(nw, sw, gateSide == 3);
        }

        // Generic OBB-checked, 4-corner slope-grounded prop spawner
        bool TrySpawnGroundedProp(
            Transform parent,
            string namePrefix,
            Vector2 pos2,
            float yawDeg,
            string fbx,
            PlacementCategory category,
            bool addCollider,
            bool alignToSlope,
            float maxCornerDelta,
            float ySink,
            float minRoadEdgePad,
            int groupId = 0)
        {
            if (pos2.x < 10f || pos2.x > worldSize - 10f || pos2.y < 10f || pos2.y > worldSize - 10f) return false;
            if (IsPointInsideWaterway(pos2, sectorFeatures, 0.8f) || IsPointOnBridgeCorridor(pos2, sectorFeatures, 1.0f, 1.0f) || IsPointInsideHelipad(pos2, sectorFeatures, 1.5f)) return false;
            Bounds localB = GetModelLocalBounds(fbx, modelBoundsCache);
            Quaternion flatRot = Quaternion.Euler(0f, yawDeg, 0f);
            WorldObb2D obb = ComputeCandidateObb(new Vector3(pos2.x, 0f, pos2.y), flatRot, Vector3.one, localB);

            if (minRoadEdgePad > -10f && !IsObbClearOfAllRoads(in obb, minRoadEdgePad)) return false;
            if (!registry.CanPlace(in obb, category, groupId)) return false;

            SampleObbCornerHeights(terrain, in obb, out float minY, out float maxY, out float avgY);
            if (maxY - minY > maxCornerDelta) return false;

            float centerY = terrain.SampleHeight(new Vector3(pos2.x, 0f, pos2.y));
            float spawnY = alignToSlope ? (Mathf.Min(centerY, avgY) - ySink) : (minY - ySink);
            Quaternion finalRot = alignToSlope ? AlignObbToFourCornerTerrain(terrain, in obb, yawDeg, 14f) : flatRot;

            string goName = $"{namePrefix}_{count}";
            GameObject go = SpawnModule(fbx, goName, parent, new Vector3(pos2.x, spawnY, pos2.y), finalRot, mats, addCollider: addCollider);
            MarkStaticModule(go);
            registry.Register(goName, in obb, category, groupId);
            count++;
            return true;
        }

        Transform parcelsNode = CreateChild(dressingRoot, "NeighborhoodParcels").transform;
        Transform streetNode = CreateChild(dressingRoot, "StreetsAndVehicles").transform;
        Transform foliageNode = CreateChild(dressingRoot, "FoliageAndWoodlands").transform;
        Transform barricadeNode = CreateChild(dressingRoot, "BarricadesAndLandmarks").transform;
        Transform infillNode = CreateChild(dressingRoot, "BlockInfill").transform;

        // =========================================================================
        // A) RESIDENTIAL & TOWN PARCELS (100% Pipeline v3: 12 Distinct Archetypes + District/Height Zoning + BuildingStylePalette)
        // =========================================================================
        string[] suburbSide12F =
        {
            $"{V3BuildingRoot}/Env_Suburb_EFH_Gable50s.fbx",
            $"{V3BuildingRoot}/Env_Suburb_Bungalow_70s.fbx",
            $"{V3BuildingRoot}/Env_Suburb_SemiDetached_HipRoof.fbx",
            $"{V3BuildingRoot}/Env_Suburb_EFH_HalfHip_Bay.fbx",
            $"{V3BuildingRoot}/Env_Suburb_Modern_ShedRoof.fbx",
        };
        string[] suburbMainMix =
        {
            $"{V3BuildingRoot}/Env_Suburb_MultiFamily_3F.fbx",
            $"{V3BuildingRoot}/Env_Suburb_SemiDetached_HipRoof.fbx",
            $"{V3BuildingRoot}/Env_Suburb_EFH_HalfHip_Bay.fbx",
            $"{V3BuildingRoot}/Env_Suburb_EFH_Gable50s.fbx",
        };
        string[] altstadtMainModels =
        {
            $"{V3BuildingRoot}/Env_Altstadt_Townhouse_Steep.fbx",
            $"{V3BuildingRoot}/Env_Altstadt_HalfTimber.fbx",
            $"{V3BuildingRoot}/Env_Altstadt_CornerShop.fbx",
        };
        string[] altstadtSideModels =
        {
            $"{V3BuildingRoot}/Env_Altstadt_HalfTimber.fbx",
            $"{V3BuildingRoot}/Env_Altstadt_Townhouse_Steep.fbx",
            $"{V3BuildingRoot}/Env_Suburb_EFH_Gable50s.fbx",
            $"{V3BuildingRoot}/Env_Suburb_SemiDetached_HipRoof.fbx",
        };
        string[] commercialPerimeterModels =
        {
            $"{V3BuildingRoot}/Env_Commercial_WorkshopHall.fbx",
            $"{V3BuildingRoot}/Env_Suburb_GarageRow.fbx",
            $"{V3BuildingRoot}/Env_Rural_BarnOrUtility.fbx",
        };
        string[] suburbInfill12F =
        {
            $"{V3BuildingRoot}/Env_Suburb_Bungalow_70s.fbx",
            $"{V3BuildingRoot}/Env_Suburb_EFH_Gable50s.fbx",
            $"{V3BuildingRoot}/Env_Suburb_Modern_ShedRoof.fbx",
        };

        string LookupDistrictTheme(Vector2 pt)
        {
            string bestTheme = isAltstadt ? "historic_market" : "residential_clinker";
            float bestD = 1e9f;
            for (int di = 0; di < districts.Count; di++)
            {
                float dd = Vector2.Distance(pt, districts[di].center);
                if (dd < bestD)
                {
                    bestD = dd;
                    bestTheme = districts[di].theme;
                }
            }
            return bestTheme;
        }

        string PickV3BuildingArchetype(Vector2 pt, string roadKind, string theme, bool isInfill)
        {
            bool isOuterPerimeter = pt.x < 78f || pt.x > worldSize - 78f || pt.y < 78f || pt.y > worldSize - 78f;
            bool isCommercialZone = theme.IndexOf("industrial", StringComparison.OrdinalIgnoreCase) >= 0
                                 || theme.IndexOf("military", StringComparison.OrdinalIgnoreCase) >= 0;

            if (isCommercialZone || (!isAltstadt && isOuterPerimeter))
            {
                return commercialPerimeterModels[rng.Next(commercialPerimeterModels.Length)];
            }

            if (isAltstadt)
            {
                if (roadKind == "main_road" && !isInfill)
                {
                    return altstadtMainModels[rng.Next(altstadtMainModels.Length)];
                }
                return altstadtSideModels[rng.Next(altstadtSideModels.Length)];
            }

            // Suburb strict height zoning: 1-2F on side streets & residential infill, 3F anchors only on main roads!
            if (isInfill)
            {
                return suburbInfill12F[rng.Next(suburbInfill12F.Length)];
            }
            if (roadKind == "main_road")
            {
                return suburbMainMix[rng.Next(suburbMainMix.Length)];
            }
            return suburbSide12F[rng.Next(suburbSide12F.Length)];
        }

        float houseSpacing = isAltstadt ? 23f : 27f;
        float setbackExtra = isAltstadt ? 11.8f : 14.5f;

        if (!(isPipelineV4 && zeroFakeFillers))
        {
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
                        if (IsNearOtherRoadIntersection(roadEdgePt, ri, 9.5f)) continue;

                        Vector2 cand = a + dir * d + toHouse * (rd.width * 0.5f + setbackExtra);
                        if (!IsClearOfSpecialZones(cand.x, cand.y, 4.5f)) continue;
                        if (!IsClearOfInfillZones(cand.x, cand.y, 4.5f)) continue;

                        string parcelTheme = LookupDistrictTheme(cand);
                        string modelPath = PickV3BuildingArchetype(cand, rd.kind, parcelTheme, isInfill: false);
                        Bounds houseLocalB = GetModelLocalBounds(modelPath, modelBoundsCache);
                        Bounds houseGroundB = GetModelGroundBounds(modelPath, modelGroundBoundsCache, maxLocalY: 1.6f);
                        float scaleVar = 0.94f + (float)(rng.NextDouble() * 0.09);
                        Vector3 houseScale = new Vector3(scaleVar, 0.96f + (float)(rng.NextDouble() * 0.08), scaleVar);
                        float houseYaw = roadYaw + (sideSign > 0 ? 90f : -90f);
                        Quaternion houseRot = Quaternion.Euler(0f, houseYaw, 0f);

                        WorldObb2D houseObb = ComputeCandidateObb(new Vector3(cand.x, 0f, cand.y), houseRot, houseScale, houseLocalB);

                        // Ensure house footprint (incl. porch & eaves) stays well clear of sidewalk/curb (BUG-005)
                        if (!IsObbClearOfAllRoads(in houseObb, roadPad: 4.2f)) continue;
                        if (!IsClearOfPoisOnly(houseObb.CenterX, houseObb.CenterZ, poiRects, 7.5f)) continue;
                        if (!registry.CanPlace(in houseObb, PlacementCategory.FillerBuilding)) continue;

                        // BUG-020 & BUG-018: Sample all 9 footprint points (4 corners + 4 edge midpoints + center);
                        // reject slopes > 1.95m (keeps downhill plinth & step skirts well within 2.80m SKIRT_DEPTH)
                        // and place house base Y >= maxFootprintTerrainY + 0.12m so terrain NEVER cuts entrances/doors!
                        SampleObbFootprintMinMaxHeights(terrain, in houseObb, out float minH, out float maxH, out float avgH);
                        if (maxH - minH > 1.95f) continue;

                        float hy = maxH + 0.12f;
                        string houseName = $"ParcelHouse_{placedParcelCount:00}";
                        GameObject house = SpawnModule(modelPath, houseName, parcelsNode, new Vector3(cand.x, hy, cand.y), houseRot, mats, addCollider: true);
                        house.transform.localScale = houseScale;
                        ApplyBuildingStylePalette(house, mats, seed, placedParcelCount, parcelTheme, isAltstadt, modelPath);
                        if (!modelPath.Contains("/V3/Buildings/"))
                        {
                            AttachSlopeFoundationPlinth(house, houseGroundB, minH, mats["Mat_Concrete"]);
                        }
                        MarkStaticModule(house);
                        registry.Register(houseName, in houseObb, PlacementCategory.FillerBuilding);
                        placedParcelCount++;
                        count++;

                        int parcelGroupId = nextGroupId++;
                        BuildingAccessSpec access = GetBuildingAccessMetadata(modelPath);
                        float swW = rd.kind == "main_road" ? 2.4f : 1.8f;
                        float swOuterDepth = curbWidth + swW;

                        // Compute exact house extent along street (+dir / -dir) and depth into parcel (+toHouse) from real OBB corners!
                        float maxPosDir = 0f;
                        float maxNegDir = 0f;
                        float maxToHouse = 0f;
                        for (int ci = 0; ci < 4; ci++)
                        {
                            houseObb.GetCorner(ci, out float cx, out float cz);
                            Vector2 rel = new Vector2(cx - cand.x, cz - cand.y);
                            float projDir = Vector2.Dot(rel, dir);
                            if (projDir > maxPosDir) maxPosDir = projDir;
                            if (-projDir > maxNegDir) maxNegDir = -projDir;
                            float projBack = Vector2.Dot(rel, toHouse);
                            if (projBack > maxToHouse) maxToHouse = projBack;
                        }

                        var parcelDriveCorridors = new List<(float lat, float halfW)>();
                        var parcelWalkwayLats = new List<float>();

                        // BUG-027: Mandatory straight paved driveway from EVERY integrated garage door to the street!
                        float preferredSide = (rng.NextDouble() < 0.5) ? 1f : -1f;
                        bool hasDriveway = false;
                        float chosenDriveSide = preferredSide;

                        if (access.GarageDoors != null && access.GarageDoors.Length > 0)
                        {
                            float driveHeading = Mathf.Atan2(toHouse.x, toHouse.y) * Mathf.Rad2Deg;
                            if (access.IsWideGarageForecourt)
                            {
                                float minLat = float.MaxValue, maxLat = float.MinValue, targetDepth = 0f;
                                foreach (var gd in access.GarageDoors)
                                {
                                    Vector2 gw = TransformLocalXZ(cand, houseRot, houseScale, gd.LocalPos);
                                    float gl = Vector2.Dot(gw - roadEdgePt, dir);
                                    float gdDepth = Vector2.Dot(gw - roadEdgePt, toHouse);
                                    if (gl < minLat) minLat = gl;
                                    if (gl > maxLat) maxLat = gl;
                                    if (gdDepth > targetDepth) targetDepth = gdDepth;
                                }
                                float midLat = 0.5f * (minLat + maxLat);
                                float dwHalfW = (maxLat - minLat) * 0.5f + 1.85f;
                                Vector2 dStart = roadEdgePt + dir * midLat;
                                Vector2 dEnd = roadEdgePt + dir * midLat + toHouse * (targetDepth + 0.35f);

                                hasDriveway = true;
                                chosenDriveSide = midLat >= 0f ? 1f : -1f;
                                drivewayCutouts.Add((dStart, dwHalfW + 0.12f));
                                outDrivewayPaints.Add((dStart + toHouse * 0.01f, dEnd, dwHalfW));
                                parcelDriveCorridors.Add((midLat, dwHalfW));
                            }
                            else
                            {
                                foreach (var gd in access.GarageDoors)
                                {
                                    Vector2 gw = TransformLocalXZ(cand, houseRot, houseScale, gd.LocalPos);
                                    float gLat = Vector2.Dot(gw - roadEdgePt, dir);
                                    float gDepth = Vector2.Dot(gw - roadEdgePt, toHouse);
                                    float dwHalfW = Mathf.Max(1.85f, gd.Width * houseScale.x * 0.5f + 0.45f);
                                    Vector2 dStart = roadEdgePt + dir * gLat;
                                    Vector2 dEnd = roadEdgePt + dir * gLat + toHouse * (gDepth + 0.35f);

                                    hasDriveway = true;
                                    chosenDriveSide = gLat >= 0f ? 1f : -1f;
                                    drivewayCutouts.Add((dStart, dwHalfW + 0.12f));
                                    outDrivewayPaints.Add((dStart + toHouse * 0.01f, dEnd, dwHalfW));
                                    parcelDriveCorridors.Add((gLat, dwHalfW));

                                    // Optional parked car in front of garage ONLY if setback allows safe road + building clearance
                                    if (gDepth > 7.6f && rng.NextDouble() < drivewayCarChance * 0.65f)
                                    {
                                        Vector2 carPt = roadEdgePt + dir * gLat + toHouse * (swOuterDepth + 3.2f);
                                        float carYaw = driveHeading + (rng.NextDouble() < 0.5 ? 0f : 180f) + (float)(rng.NextDouble() * 4.0 - 2.0);
                                        string carFbx = carportSafeVehicleModels[rng.Next(carportSafeVehicleModels.Length)];
                                        TrySpawnVehicle(streetNode, "DrivewayCar", carPt, carYaw, carFbx,
                                            groupId: parcelGroupId, mustClearAllRoads: true, roadPad: 2.6f,
                                            surfaceElevationOffset: 0.036f);
                                    }
                                }
                            }
                        }
                        else if (rng.NextDouble() < drivewayChance)
                        {
                            // No integrated garage: place side driveway cleanly beside the house with >= 1.55m clearance (BUG-001)
                            float[] trySides = { preferredSide, -preferredSide };
                            foreach (float trySide in trySides)
                            {
                                float houseExtent = trySide > 0f ? maxPosDir : maxNegDir;
                                float offset = houseExtent + 1.55f + 1.65f; // wall/porch + 1.55m clearance + half driveway width
                                Vector2 dStart = roadEdgePt + dir * (trySide * offset);
                                Vector2 dEnd = cand + dir * (trySide * offset) + toHouse * 2.0f;
                                Vector2 dMid = Vector2.Lerp(dStart + toHouse * 2.5f, dEnd, 0.55f);

                                if (IsNearOtherRoadIntersection(dStart, ri, 6.5f)) continue;
                                if (!IsClearOfPoisOnly(dEnd.x, dEnd.y, poiRects, 3.0f)) continue;
                                if (!IsClearOfSpecialZones(dMid.x, dMid.y, 2.5f)) continue;

                                float driveLen = Vector2.Distance(dStart, dEnd);
                                float driveHeading = Mathf.Atan2(toHouse.x, toHouse.y) * Mathf.Rad2Deg;
                                WorldObb2D driveProbe = WorldObb2D.FromCenterExtentsYaw(dMid.x, dMid.y, 1.55f, Mathf.Max(2.2f, driveLen * 0.35f), driveHeading);
                                if (!registry.CanPlace(in driveProbe, PlacementCategory.Vehicle, parcelGroupId)) continue;

                                hasDriveway = true;
                                chosenDriveSide = trySide;

                                drivewayCutouts.Add((dStart, 1.95f + 0.12f));
                                outDrivewayPaints.Add((dStart + toHouse * 0.01f, dEnd, 1.95f));
                                parcelDriveCorridors.Add((trySide * offset, 1.95f));

                                // Optional Carport over rear half of driveway (suburban Map01)
                                bool hasCarport = false;
                                if (!isAltstadt && rng.NextDouble() < 0.34)
                                {
                                    hasCarport = TrySpawnGroundedProp(
                                        parcelsNode, "Carport", dMid, driveHeading,
                                        $"{V2ModelRoot}/Prop_Carport.fbx",
                                        PlacementCategory.Carport,
                                        addCollider: false, alignToSlope: false,
                                        maxCornerDelta: 0.70f, ySink: -0.02f, minRoadEdgePad: 3.2f,
                                        groupId: parcelGroupId);
                                }

                                // Logically parked car centered on the paved driveway (compact car only under Carport!)
                                if (rng.NextDouble() < drivewayCarChance)
                                {
                                    float carYaw = driveHeading + (rng.NextDouble() < 0.5 ? 0f : 180f) + (float)(rng.NextDouble() * 5.0 - 2.5);
                                    string carFbx = hasCarport
                                        ? carportSafeVehicleModels[rng.Next(carportSafeVehicleModels.Length)]
                                        : vehicleModels[rng.Next(vehicleModels.Length)];
                                    TrySpawnVehicle(streetNode, "DrivewayCar", dMid, carYaw, carFbx,
                                        groupId: parcelGroupId, mustClearAllRoads: true, roadPad: 2.6f,
                                        surfaceElevationOffset: 0.036f);
                                }

                                break;
                            }
                        }

                        // BUG-014: Paved front-door walkway from outer sidewalk edge directly to every front entrance!
                        if (access.FrontDoors != null)
                        {
                            foreach (Vector2 fLocal in access.FrontDoors)
                            {
                                Vector2 fWorld = TransformLocalXZ(cand, houseRot, houseScale, fLocal);
                                float fLat = Vector2.Dot(fWorld - roadEdgePt, dir);
                                float fDepth = Vector2.Dot(fWorld - roadEdgePt, toHouse);
                                if (fDepth > swOuterDepth + 0.55f)
                                {
                                    Vector2 wStart = roadEdgePt + dir * fLat + toHouse * (swOuterDepth - 0.06f);
                                    Vector2 wEnd = roadEdgePt + dir * fLat + toHouse * (fDepth + 0.40f);
                                    outWalkwayPaints.Add((wStart, wEnd, 0.72f));
                                    parcelWalkwayLats.Add(fLat);
                                }
                            }
                        }

                        // German Mülltonnen-Box neatly on parcel front grass beside driveway (0 overlap with driveways, walkways, or sidewalks!)
                        if (hasDriveway && parcelDriveCorridors.Count > 0)
                        {
                            var primaryCorridor = parcelDriveCorridors[0];
                            float binSide = primaryCorridor.lat >= 0f ? -1f : 1f;
                            Vector2 binPt = roadEdgePt + dir * (primaryCorridor.lat + binSide * (primaryCorridor.halfW + 1.45f)) + toHouse * (swOuterDepth + 1.95f);
                            if (IsClearOfDriveways(binPt.x, binPt.y, 1.05f) && IsClearOfWalkways(binPt.x, binPt.y, 0.95f))
                            {
                                TrySpawnGroundedProp(
                                    parcelsNode, "TrashBox", binPt, houseYaw,
                                    $"{V3StreetRoot}/Prop_TrashBinEnclosure_V3.fbx",
                                    PlacementCategory.StreetProp,
                                    addCollider: false, alignToSlope: false,
                                    maxCornerDelta: 0.45f, ySink: 0.02f, minRoadEdgePad: swOuterDepth + 0.85f);
                            }
                        }

                        // Front Yard Fence / Hedge / Low Wall along sidewalk border (STRICTLY open at every garage driveway & front walkway!)
                        string parcelFence = isAltstadt
                            ? fenceModels[rng.NextDouble() < 0.55 ? 2 : (rng.NextDouble() < 0.5 ? 1 : 0)]
                            : fenceModels[rng.Next(fenceModels.Length)];
                        Vector2 fenceLineCenter = roadEdgePt + toHouse * (swOuterDepth + 0.48f);
                        float[] frontOffsets = { -8.0f, -4.0f, 0.0f, 4.0f, 8.0f };
                        foreach (float off in frontOffsets)
                        {
                            float segMin = off - 2.0f;
                            float segMax = off + 2.0f;
                            bool blocked = false;
                            foreach (var dc in parcelDriveCorridors)
                            {
                                if (segMax > dc.lat - dc.halfW - 0.35f && segMin < dc.lat + dc.halfW + 0.35f)
                                {
                                    blocked = true;
                                    break;
                                }
                            }
                            if (!blocked)
                            {
                                foreach (float wLat in parcelWalkwayLats)
                                {
                                    if (segMax > wLat - 1.15f && segMin < wLat + 1.15f)
                                    {
                                        blocked = true;
                                        break;
                                    }
                                }
                            }
                            if (blocked) continue;
                            Vector2 segPos = fenceLineCenter + dir * off;
                            TrySpawnFenceSegment(parcelsNode, "FrontFence", segPos, dir, parcelFence, addCollider: true, groupId: parcelGroupId);
                        }

                        // BUG-019 / Issue #89: Closed backyard enclosure using the SAME fence type & matching gate as the parcel front!
                        string rearFence = parcelFence;
                        string rearGateFbx = ResolveMatchingGardenGateFbx(rearFence);
                        Vector2 backyardCenter = cand + toHouse * (maxToHouse + 6.4f);
                        if (IsClearOfRoadsAndPois(backyardCenter.x, backyardCenter.y, 4.5f, 5.5f) && IsClearOfSpecialZones(backyardCenter.x, backyardCenter.y, 2f))
                        {
                            float gardenLeft = -(Mathf.Max(5.8f, maxNegDir + 0.8f));
                            float gardenRight = Mathf.Max(5.8f, maxPosDir + 0.8f);
                            float gardenStartBack = maxToHouse + 0.35f;
                            float gardenEndBack = maxToHouse + 12.2f;

                            // Left & Right side walls connecting house rear corners to backyard rear corners (3 x 4m segments each)
                            for (int s = 0; s < 3; s++)
                            {
                                float depthOff = gardenStartBack + 2.0f + s * 3.95f;
                                Vector2 leftSeg = cand + dir * gardenLeft + toHouse * depthOff;
                                Vector2 rightSeg = cand + dir * gardenRight + toHouse * depthOff;
                                TrySpawnFenceSegment(parcelsNode, "SideFence", leftSeg, toHouse, rearFence, addCollider: true, groupId: parcelGroupId);
                                TrySpawnFenceSegment(parcelsNode, "SideFence", rightSeg, toHouse, rearFence, addCollider: true, groupId: parcelGroupId);
                            }

                            // Rear wall closing the backyard completely, with 1 open walkable garden gate in the center!
                            float backSpan = gardenRight - gardenLeft;
                            int backSegs = Mathf.Max(3, Mathf.RoundToInt(backSpan / 4.0f));
                            int gateSegIdx = backSegs / 2;
                            for (int bIdx = 0; bIdx < backSegs; bIdx++)
                            {
                                float lat = Mathf.Lerp(gardenLeft, gardenRight, (bIdx + 0.5f) / backSegs);
                                Vector2 backSeg = cand + dir * lat + toHouse * gardenEndBack;
                                string segFbx = (bIdx == gateSegIdx) ? rearGateFbx : rearFence;
                                string segName = (bIdx == gateSegIdx) ? "BackGardenGate" : "BackFence";
                                TrySpawnFenceSegment(parcelsNode, segName, backSeg, dir, segFbx, addCollider: true, groupId: parcelGroupId);
                            }

                            double gRoll = rng.NextDouble();
                            if (gRoll < 0.45)
                            {
                                TrySpawnGroundedProp(
                                    parcelsNode, "GardenShed", backyardCenter, houseYaw + 180f,
                                    $"{V2ModelRoot}/Prop_GardenShed.fbx",
                                    PlacementCategory.Shed,
                                    addCollider: true, alignToSlope: false,
                                    maxCornerDelta: 0.95f, ySink: -0.05f, minRoadEdgePad: 4.5f);
                            }
                            else
                            {
                                string gProp = gRoll < 0.72 ? $"{V2ModelRoot}/Prop_RaisedGardenBed.fbx"
                                    : (gRoll < 0.88 ? $"{V2ModelRoot}/Prop_PicnicTable.fbx" : $"{V2ModelRoot}/Prop_Woodpile.fbx");
                                TrySpawnGroundedProp(
                                    parcelsNode, "GardenProp", backyardCenter, houseYaw, gProp,
                                    PlacementCategory.StructureProp,
                                    addCollider: true, alignToSlope: true,
                                    maxCornerDelta: 0.65f, ySink: 0.04f, minRoadEdgePad: 3.5f);
                            }

                            Vector2 bushPt = backyardCenter + dir * (chosenDriveSide * 3.6f) - toHouse * 1.4f;
                            TrySpawnBush(foliageNode, "GardenBush", bushPt.x, bushPt.y, 0.85f, 1.30f);

                            Vector2 treePt = backyardCenter - dir * (chosenDriveSide * 4.2f) + toHouse * 2.2f;
                            TrySpawnTree(foliageNode, "GardenTree", treePt.x, treePt.y, PickTreeForTheme("residential", allowBare: false), 0.72f, 1.05f, 6.5f);
                        }
                    }
                }
            }
        }
        } // end !(isPipelineV4 && zeroFakeFillers)

        // Pipeline v4: 56/59 Cadastral lotPolygon Parcels (fences/hedges, gaps at driveway/walkway, open garden gates, mailboxes, trash boxes, driveway cars!)
        Transform v4ParcelsNode = null;
        if (isPipelineV4)
        {
            v4ParcelsNode = CreateChild(dressingRoot, "ParcelsAndGardens").transform;
            count += PopulateV4CadastralParcels(
                v4ParcelsNode, streetNode, world, roads, outDrivewayPaints, outWalkwayPaints,
                outV4PavedPolygons, seed, drivewayCarChance,
                vehicleModels, fenceModels,
                (p, n, m, d, f, col, gid) => TrySpawnFenceSegment(p, n, m, d, f, col, gid),
                (p, n, pos, yaw, f, cat, col, align, maxD, yS, minPad, gid) => TrySpawnGroundedProp(p, n, pos, yaw, f, cat, col, align, maxD, yS, minPad, gid),
                (p, n, pos, yaw, f, gid, clr, pad, elev, tilt) => TrySpawnVehicle(p, n, pos, yaw, f, gid, clr, pad, elev, tilt),
                v4AccessDriveways);
        }

        // =========================================================================
        // B) 3D TERRAIN-CONFORMING CURBS (BORDSTEINE) + RAZOR-SHARP 3D SURFACE MESHES (AP 4 & BUG-016/014)
        // =========================================================================
        List<WorldObb2D> v4BuildingObbs = isPipelineV4 ? CollectShrunkV4BuildingObbs(world, 0.10f) : null;
        if (curbsEnabled)
        {
            count += BuildCurbsMeshForRoads(streetNode, roads, terrain, poiRects, drivewayCutouts, outDrivewayPaints, blockedSpecialZones, curbHeight, curbWidth, mats["Mat_CurbGranite"], isPipelineV4 ? v4AccessDriveways : null, v4BuildingObbs, sectorFeatures);
        }
        count += BuildSharpSurfaceMeshes(streetNode, roads, terrain, poiRects, outDrivewayPaints, outWalkwayPaints, curbWidth, mats, isPipelineV4, v4PavedZonesJson, isPipelineV4 ? v4AccessDriveways : null, outWalkwayPolylines, world, v4BuildingObbs, sectorFeatures);

        if (isPipelineV4 && v4TerraceCandidates != null && v4TerraceCandidates.Count > 0)
        {
            count += BuildV4TerracesAndFurniture(
                streetNode, v4ParcelsNode ?? dressingRoot, terrain, roads,
                outDrivewayPaints, v4AccessDriveways, outWalkwayPaints, outV4PavedPolygons,
                v4TerraceCandidates, registry, modelBoundsCache, mats, outV4TerracePolygons);
        }

        // =========================================================================
        // C) STREET LAMPS, ALLEE-BÄUME, 2-BAND STREETSCAPE MICRO-DETAILS & V3 VEHICLES (AP 5)
        //    Strict 2-Band Sidewalk Rule: thin sign posts in curb band (halfW + 0.46m),
        //    lamps/benches/mailboxes/enclosures on outer edge (halfW + 1.88m / +2.38m),
        //    Bus Stops on grass verge (halfW + 3.45m) -> >= 1.25m / 1.65m 100% clear walkway!
        // =========================================================================
        int lampLightBudget = 16;
        int busStopBudget = 4;
        int placedBusStops = 0;
        int placedRtws = 0;
        string lampFbxPath = $"{EnvModelRoot}/Prop_StreetLamp.fbx";
        Vector3 localLampArmDir = GetStreetLampLocalArmDirection(lampFbxPath);
        float localLampArmYawDeg = Mathf.Atan2(localLampArmDir.x, localLampArmDir.z) * Mathf.Rad2Deg;

        // Pipeline v4: 16 Storytelling Vignettes across all 5 categories + dense realistic dressing across ALL 8 pavedZones!
        if (isPipelineV4)
        {
            Transform vigNode = CreateChild(dressingRoot, "StorytellingVignettes").transform;
            count += PopulateV4StorytellingVignettes(
                vigNode, streetNode, world, terrain, mats, seed, registry, modelBoundsCache,
                outStreetLights, lampLightBudget, lampFbxPath, localLampArmDir, localLampArmYawDeg,
                v4PavedZonesJson, roads, sectorFeatures);
        }

        // Deterministic German RTW (Rettungswagen) spawns near medical POIs / checkpoints (guaranteed >= 1 per map!)
        if (world.TryGetValue("pois", out object rtwPoisObj) && rtwPoisObj is List<object> rtwPois)
        {
            foreach (object po in rtwPois)
            {
                if (placedRtws >= 2) break;
                var pd = (Dictionary<string, object>)po;
                bool isMedPoi = pd.TryGetValue("antidoteEligible", out object ae) && ae != null && Convert.ToBoolean(ae, CultureInfo.InvariantCulture);
                if (!isMedPoi) continue;
                var pc = (List<object>)pd["center"];
                Vector2 poiCenter = new Vector2(Num(pc[0]), Num(pc[1]));

                // Find nearest main_road or side_street curb point near this medical POI
                float bestDist = 1e9f;
                Vector2 bestCurbPt = Vector2.zero;
                float bestHeading = 0f;
                for (int ri = 0; ri < roads.Count; ri++)
                {
                    var rd = roads[ri];
                    if (rd.kind != "main_road" && rd.kind != "side_street") continue;
                    for (int si = 0; si < rd.pts.Count - 1; si++)
                    {
                        Vector2 ra = rd.pts[si];
                        Vector2 rb = rd.pts[si + 1];
                        float segL = Vector2.Distance(ra, rb);
                        if (segL < 12f) continue;
                        Vector2 rdir = (rb - ra) / segL;
                        float t = Mathf.Clamp(Vector2.Dot(poiCenter - ra, rdir), 8f, segL - 8f);
                        Vector2 proj = ra + rdir * t;
                        float d = Vector2.Distance(poiCenter, proj);
                        if (d < bestDist && d < 65f)
                        {
                            Vector2 rperp = new Vector2(-rdir.y, rdir.x);
                            float sideSign = Vector2.Dot(poiCenter - proj, rperp) >= 0f ? 1f : -1f;
                            Vector2 curbCand = proj + rperp * (sideSign * (rd.width * 0.5f - 1.35f));
                            if (!IsNearOtherRoadIntersection(curbCand, ri, 7.5f))
                            {
                                bestDist = d;
                                bestCurbPt = curbCand;
                                bestHeading = Mathf.Atan2(rdir.x, rdir.y) * Mathf.Rad2Deg + (sideSign > 0f ? 180f : 0f);
                            }
                        }
                    }
                }
                if (bestDist < 100f)
                {
                    // Try exact spot and ±8m along road if obstructed
                    Vector2 hDir = new Vector2(Mathf.Sin(bestHeading * Mathf.Deg2Rad), Mathf.Cos(bestHeading * Mathf.Deg2Rad));
                    foreach (float shift in new[] { 0f, 8f, -8f, 14f, -14f })
                    {
                        if (TrySpawnVehicle(streetNode, "CurbParkedCar_RTW", bestCurbPt + hDir * shift, bestHeading,
                            ambulanceRtwFbx, groupId: 0, mustClearAllRoads: false, roadPad: -10f,
                            surfaceElevationOffset: 0.026f, allowFlatTireTilt: false))
                        {
                            placedRtws++;
                            break;
                        }
                    }
                }
            }
        }

        string[] v3SignVariants =
        {
            $"{V3StreetRoot}/Prop_TrafficSign_Vorfahrt_V3.fbx",
            $"{V3StreetRoot}/Prop_TrafficSign_Tempo30_V3.fbx",
            $"{V3StreetRoot}/Prop_TrafficSign_Stopp_V3.fbx",
        };

        for (int ri = 0; ri < roads.Count; ri++)
        {
            var rd = roads[ri];
            if (rd.kind != "main_road" && rd.kind != "side_street") continue;
            bool isMain = rd.kind == "main_road";
            float spacing = isMain ? 40f : 56f;
            // Strict outer-verge offsets outside LawnEdging_AllRoads_3D so 100% of the 3D sidewalk stays unobstructed!
            float swOuterEdge = rd.width * 0.5f + curbWidth + (isMain ? 2.40f : 1.80f);
            float lampOffset = swOuterEdge + 0.28f;
            float outerBandOffset = swOuterEdge + 0.72f;
            float curbBandOffset = rd.width * 0.5f + 0.46f;

            for (int i = 0; i < rd.pts.Count - 1; i++)
            {
                Vector2 a = rd.pts[i];
                Vector2 b = rd.pts[i + 1];
                float len = Vector2.Distance(a, b);
                if (len < 20f) continue;
                Vector2 dir = (b - a) / len;
                Vector2 perp = new Vector2(-dir.y, dir.x);
                float angleDeg = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

                // StVO Traffic Sign in thin curb band near intersection start (or Ortseingang at perimeter entry!)
                bool nearEdge = a.x < 75f || a.x > worldSize - 75f || a.y < 75f || a.y > worldSize - 75f;
                Vector2 signPt = a + dir * 10.5f + perp * (nearEdge ? outerBandOffset + 0.35f : curbBandOffset);
                if (!IsNearOtherRoadIntersection(signPt, ri, 5.5f) && IsClearOfPoisOnly(signPt.x, signPt.y, poiRects, 2.0f)
                    && IsClearOfSpecialZones(signPt.x, signPt.y, 1.5f) && IsClearOfDriveways(signPt.x, signPt.y, 1.0f)
                    && IsClearOfWalkways(signPt.x, signPt.y, 0.8f))
                {
                    string signFbx = nearEdge && isMain
                        ? $"{V3StreetRoot}/Prop_TrafficSign_Ortseingang_V3.fbx"
                        : (isMain ? v3SignVariants[0] : v3SignVariants[(ri + i) % v3SignVariants.Length]);
                    TrySpawnGroundedProp(
                        streetNode, "StreetSign", signPt, angleDeg + 180f,
                        signFbx,
                        PlacementCategory.StreetProp,
                        addCollider: false, alignToSlope: false,
                        maxCornerDelta: 0.40f, ySink: 0.02f, minRoadEdgePad: 0.30f);
                }

                // Bus Stop Shelter on main road grass verge (halfW + 3.55m, facing road, OBB-verified!)
                if (isMain && placedBusStops < busStopBudget && len > 55f)
                {
                    float bsSide = (placedBusStops % 2 == 0) ? 1f : -1f;
                    Vector2 bsPt = a + dir * (len * 0.48f) + perp * (bsSide * (rd.width * 0.5f + 3.55f));
                    if (!IsNearOtherRoadIntersection(bsPt, ri, 12.0f)
                        && IsClearOfPoisOnly(bsPt.x, bsPt.y, poiRects, 3.0f)
                        && IsClearOfSpecialZones(bsPt.x, bsPt.y, 3.0f)
                        && IsClearOfDriveways(bsPt.x, bsPt.y, 2.5f)
                        && IsClearOfWalkways(bsPt.x, bsPt.y, 2.2f))
                    {
                        // Front of BusStopShelter is Blender -Y -> Unity +Z; rotate to face road!
                        float bsYaw = angleDeg + (bsSide > 0f ? 90f : -90f);
                        if (TrySpawnGroundedProp(
                            streetNode, "BusStop", bsPt, bsYaw,
                            $"{V3StreetRoot}/Prop_BusStopShelter_V3.fbx",
                            PlacementCategory.StructureProp,
                            addCollider: true, alignToSlope: false,
                            maxCornerDelta: 0.55f, ySink: 0.02f, minRoadEdgePad: 2.2f))
                        {
                            placedBusStops++;
                        }
                    }
                }

                for (float d = 16f; d < len - 14f; d += spacing)
                {
                    float side = (count % 2 == 0) ? 1f : -1f;
                    Vector2 roadCenterPt = a + dir * d;
                    Vector2 p = roadCenterPt + perp * (side * lampOffset);
                    if (!IsNearOtherRoadIntersection(p, ri, 5.0f) && IsClearOfPoisOnly(p.x, p.y, poiRects, 2.2f)
                        && IsClearOfDriveways(p.x, p.y, 1.2f) && IsClearOfWalkways(p.x, p.y, 0.9f)
                        && !IsPointInsideWaterway(p, sectorFeatures, 1.0f)
                        && !IsPointOnBridgeCorridor(p, sectorFeatures, 1.8f, 1.0f))
                    {
                        WorldObb2D lampObb = WorldObb2D.FromAxisAligned(p.x, p.y, 0.35f, 0.35f);
                        if (registry.CanPlace(in lampObb, PlacementCategory.StreetProp))
                        {
                            float y = terrain.SampleHeight(new Vector3(p.x, 0f, p.y)) + 0.04f;
                            string lampName = $"Lamp_{count}";
                            Vector2 toRoad2D = (roadCenterPt - p).normalized;
                            float targetYawDeg = Mathf.Atan2(toRoad2D.x, toRoad2D.y) * Mathf.Rad2Deg;
                            Quaternion lampRot = Quaternion.Euler(0f, targetYawDeg - localLampArmYawDeg, 0f);
                            GameObject lamp = SpawnModule(lampFbxPath, lampName, streetNode, new Vector3(p.x, y, p.y), lampRot, mats, addCollider: false);
                            MarkStaticModule(lamp);
                            registry.Register(lampName, in lampObb, PlacementCategory.StreetProp);
                            count++;

                            if (isMain && outStreetLights.Count < lampLightBudget)
                            {
                                var lgo = new GameObject($"StreetSpot_{outStreetLights.Count}");
                                lgo.transform.SetParent(lamp.transform, false);
                                // Position directly underneath LampBulb at the tip of the swan-neck overhang arm
                                lgo.transform.localPosition = localLampArmDir * 1.58f + Vector3.up * 6.00f;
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
                    }

                    // Outer-band Sidewalk Micro-Detail (benches, yellow German mailboxes, utility boxes, planters — walkway stays 100% clear!)
                    Vector2 detailPt = a + dir * (d + 11f) - perp * (side * outerBandOffset);
                    if (IsClearOfDriveways(detailPt.x, detailPt.y, 1.6f) && IsClearOfWalkways(detailPt.x, detailPt.y, 1.2f)
                        && !IsNearOtherRoadIntersection(detailPt, ri, 6.5f)
                        && IsClearOfPoisOnly(detailPt.x, detailPt.y, poiRects, 2.5f) && IsClearOfSpecialZones(detailPt.x, detailPt.y, 2f))
                    {
                        double dRoll = rng.NextDouble();
                        string propPrefix = "StreetProp";
                        string propPath;
                        if (dRoll < 0.30) { propPath = $"{V2ModelRoot}/Prop_ParkBench.fbx"; }
                        else if (dRoll < 0.56) { propPath = $"{V3StreetRoot}/Prop_Mailbox_V3.fbx"; propPrefix = "Mailbox"; }
                        else if (dRoll < 0.78) { propPath = $"{V2ModelRoot}/Prop_UtilityBox_DE.fbx"; }
                        else { propPath = $"{V2ModelRoot}/Prop_PlanterBox.fbx"; }

                        TrySpawnGroundedProp(
                            streetNode, propPrefix, detailPt, angleDeg + (side > 0 ? -90f : 90f), propPath,
                            PlacementCategory.StreetProp,
                            addCollider: false, alignToSlope: false,
                            maxCornerDelta: 0.45f, ySink: -0.04f, minRoadEdgePad: isMain ? 2.95f : 2.35f);
                    }

                    // Logical parallel-parked v3 vehicle along curb (OBB-checked against ALL buildings, driveways, vehicles & signs!)
                    if (rng.NextDouble() < streetCarDensity)
                    {
                        Vector2 cp = a + dir * (d + 7.5f) - perp * (side * (rd.width * 0.5f - 1.25f));
                        if (!IsNearOtherRoadIntersection(cp, ri, 9.5f)
                            && IsClearOfPoisOnly(cp.x, cp.y, poiRects, 3.8f)
                            && IsClearOfSpecialZones(cp.x, cp.y, 4.0f)
                            && IsClearOfDriveways(cp.x, cp.y, 3.4f))
                        {
                            float yawJitter = (float)(rng.NextDouble() * 4.0 - 2.0);
                            float facing = angleDeg + (side > 0 ? 0f : 180f) + yawJitter;
                            string carFbx = vehicleModels[rng.Next(vehicleModels.Length)];
                            TrySpawnVehicle(streetNode, "CurbParkedCar", cp, facing, carFbx,
                                groupId: 0, mustClearAllRoads: false, roadPad: -10f,
                                surfaceElevationOffset: 0.024f);
                        }
                    }
                }

                // Allee-Bäume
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
        // D) DRESSING ZONES (Parks, Allotments, Hedges, Barricades, Parking Lots, Marktplatz)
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

                int bushCount = Mathf.Clamp((int)(dz.radius * 0.55f), 14, 42);
                for (int k = 0; k < bushCount; k++)
                {
                    float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                    float r = Mathf.Sqrt((float)rng.NextDouble()) * dz.radius;
                    float bx = dz.center.x + Mathf.Cos(ang) * r;
                    float bz = dz.center.y + Mathf.Sin(ang) * r;
                    TrySpawnBush(foliageNode, "ParkBush", bx, bz, 0.95f, 1.55f);
                }
            }
            else if (dz.kind == "allotment_gardens")
            {
                if (isPipelineV4) continue; // Strict v4 Anti-Clutter: no random loose allotment shacks in open meadows
                float step = 17f;
                for (float ox = -dz.radius + 8f; ox <= dz.radius - 8f; ox += step)
                {
                    for (float oz = -dz.radius + 8f; oz <= dz.radius - 8f; oz += step)
                    {
                        if (ox * ox + oz * oz > dz.radius * dz.radius) continue;
                        float jx = (float)(rng.NextDouble() * 6.0 - 3.0);
                        float jz = (float)(rng.NextDouble() * 6.0 - 3.0);
                        Vector2 pc = new Vector2(dz.center.x + ox + jx, dz.center.y + oz + jz);
                        if (!IsClearOfRoadsAndPois(pc.x, pc.y, 5.5f, 6.0f) || !IsClearOfSpecialZones(pc.x, pc.y, 3f)) continue;

                        int plotGroupId = nextGroupId++;
                        double plotRoll = rng.NextDouble();
                        if (plotRoll < 0.42)
                        {
                            TrySpawnGroundedProp(
                                infillNode, "AllotmentShed", new Vector2(pc.x - 2.2f, pc.y + 2.0f), rng.Next(4) * 90f,
                                $"{V2ModelRoot}/Prop_GardenShed.fbx",
                                PlacementCategory.Shed,
                                addCollider: true, alignToSlope: false,
                                maxCornerDelta: 0.95f, ySink: -0.05f, minRoadEdgePad: 4.5f);
                        }
                        else if (plotRoll < 0.72)
                        {
                            string prop = rng.NextDouble() < 0.5 ? $"{V2ModelRoot}/Prop_PicnicTable.fbx" : $"{V2ModelRoot}/Prop_Woodpile.fbx";
                            TrySpawnGroundedProp(
                                infillNode, "AllotmentProp", new Vector2(pc.x - 1.5f, pc.y + 1.5f), rng.Next(4) * 90f, prop,
                                PlacementCategory.StructureProp,
                                addCollider: true, alignToSlope: true,
                                maxCornerDelta: 0.65f, ySink: 0.04f, minRoadEdgePad: 4.0f);
                        }

                        TrySpawnGroundedProp(
                            infillNode, "AllotmentBed", new Vector2(pc.x + 2.8f, pc.y - 1.8f), 0f,
                            $"{V2ModelRoot}/Prop_RaisedGardenBed.fbx",
                            PlacementCategory.StructureProp,
                            addCollider: true, alignToSlope: true,
                            maxCornerDelta: 0.65f, ySink: 0.04f, minRoadEdgePad: 3.5f);

                        TrySpawnBush(foliageNode, "AllotmentBush", pc.x - 2.4f, pc.y - 2.5f, 0.90f, 1.45f);

                        string pf = rng.NextDouble() < 0.55 ? $"{V2ModelRoot}/Prop_Hedge_Trimmed_4m.fbx" : $"{V2ModelRoot}/Prop_Fence_WoodPicket_4m.fbx";
                        TrySpawnClosedGardenPlot(infillNode, "AllotmentFence", pc, 6.0f, 6.0f, pf, plotGroupId, gateSide: (plotGroupId % 4));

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
                // BUG-019: Replace isolated loose rectangular hedge sticks in open meadow with natural organic bush clusters!
                for (int k = 0; k < 22; k++)
                {
                    float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                    float r = 10f + (float)(rng.NextDouble() * (dz.radius - 10f));
                    Vector2 hp = new Vector2(dz.center.x + Mathf.Cos(ang) * r, dz.center.y + Mathf.Sin(ang) * r);
                    if (!IsClearOfRoadsAndPois(hp.x, hp.y, 4.5f, 4.0f)) continue;
                    TrySpawnBush(foliageNode, "MeadowShrub", hp.x, hp.y, 1.05f, 1.55f);
                    TrySpawnBush(foliageNode, "MeadowShrub", hp.x + (float)(rng.NextDouble() * 3.0 - 1.5), hp.y + (float)(rng.NextDouble() * 3.0 - 1.5), 0.85f, 1.35f);
                }
            }
            else if (dz.kind == "quarantine_barricade")
            {
                if (isPipelineV4) continue; // Replaced by handcrafted storytellingVignettes quarantine_roadblock on v4
                for (int k = 0; k < 12; k++)
                {
                    float ang = (k / 12f) * Mathf.PI * 2f;
                    float r = 10f + (k % 3) * 6f;
                    Vector2 bp = new Vector2(dz.center.x + Mathf.Cos(ang) * r, dz.center.y + Mathf.Sin(ang) * r);
                    if (!IsClearOfPoisOnly(bp.x, bp.y, poiRects, 2.8f)) continue;
                    string fbx = (k % 3 == 0) ? $"{V3StreetRoot}/Prop_WarningBarrier_V3.fbx"
                        : ((k % 3 == 1) ? $"{EnvModelRoot}/Prop_JerseyBarrier.fbx" : $"{EnvModelRoot}/Prop_SandbagCluster.fbx");
                    string pfx = (k % 3 == 0) ? "WarnBarrier" : "Barricade";
                    TrySpawnGroundedProp(
                        barricadeNode, pfx, bp, ang * Mathf.Rad2Deg, fbx,
                        PlacementCategory.StructureProp,
                        addCollider: k % 3 != 0, alignToSlope: k % 3 != 0,
                        maxCornerDelta: 0.65f, ySink: -0.02f, minRoadEdgePad: -10f);
                }
            }
            else if (dz.kind == "parking_lot")
            {
                if (isPipelineV4) continue; // Replaced by exact polygon pz_nahkauf_parking + vig_hof_nahkauf on v4
                // Issue #33: Complete German Commercial Parking Lot (32m x 28m paved asphalt apron,
                // perimeter granite curbs with West driveway entrance, white painted parking bay lines,
                // neatly bay-aligned cars & delivery van, 4 corner streetlamps, and perimeter bushes/hedges!)
                const float lotHalfW = 16.0f;
                const float lotHalfD = 14.0f;
                const float entranceHalfGap = 3.8f; // Open West gap matching r_parkplatz_einfahrt (6.5m road)
                float lotCenterY = terrain.SampleHeight(new Vector3(dz.center.x, 0f, dz.center.y));
                Material lotAsphaltMat = mats.TryGetValue("Mat_AsphaltRoad", out Material lam) ? lam : mats["Mat_Asphalt"];
                Material lotCurbMat = mats.TryGetValue("Mat_CurbGranite", out Material lcm) ? lcm : mats["Mat_Concrete"];
                Material lotLineMat = mats.TryGetValue("Mat_ParkingLineWhite", out Material lwm) ? lwm : mats["Mat_Trim_WhitePVC"];

                // 1) 3D terrain-following Asphalt Parking Apron (subdivided 2m grid + 0.16m perimeter skirts)
                {
                    var lv = new List<Vector3>(512);
                    var lu = new List<Vector2>(512);
                    var lt = new List<int>(1536);
                    const int nx = 16;
                    const int nz = 14;
                    for (int iz = 0; iz <= nz; iz++)
                    {
                        float wz = dz.center.y + Mathf.Lerp(-lotHalfD, lotHalfD, iz / (float)nz);
                        for (int ix = 0; ix <= nx; ix++)
                        {
                            float wx = dz.center.x + Mathf.Lerp(-lotHalfW, lotHalfW, ix / (float)nx);
                            float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + 0.052f;
                            lv.Add(new Vector3(wx, wy, wz));
                            lu.Add(new Vector2(wx * 0.18f, wz * 0.18f));
                        }
                    }
                    int stride = nx + 1;
                    for (int iz = 0; iz < nz; iz++)
                    {
                        for (int ix = 0; ix < nx; ix++)
                        {
                            int i00 = iz * stride + ix;
                            int i10 = i00 + 1;
                            int i01 = i00 + stride;
                            int i11 = i01 + 1;
                            lt.Add(i00); lt.Add(i01); lt.Add(i11);
                            lt.Add(i00); lt.Add(i11); lt.Add(i10);
                        }
                    }
                    Mesh lotMesh = new Mesh { name = $"ParkingLot_Asphalt_{count}" };
                    lotMesh.SetVertices(lv);
                    lotMesh.SetUVs(0, lu);
                    lotMesh.SetTriangles(lt, 0);
                    lotMesh.RecalculateNormals();
                    lotMesh.RecalculateBounds();
                    string lotSceneName = EditorSceneManager.GetActiveScene().name;
                    string lotMeshPath = $"{MatRoot}/Mesh_ParkingLotAsphalt_{lotSceneName}.asset";
                    if (AssetDatabase.LoadAssetAtPath<Mesh>(lotMeshPath) != null) AssetDatabase.DeleteAsset(lotMeshPath);
                    AssetDatabase.CreateAsset(lotMesh, lotMeshPath);
                    var lotGo = new GameObject("ParkingLot_Asphalt_3D");
                    lotGo.transform.SetParent(streetNode, false);
                    lotGo.AddComponent<MeshFilter>().sharedMesh = lotMesh;
                    var lotMr = lotGo.AddComponent<MeshRenderer>();
                    lotMr.sharedMaterial = lotAsphaltMat;
                    lotMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    lotMr.receiveShadows = true;
                    lotGo.AddComponent<MeshCollider>().sharedMesh = lotMesh;
                    MarkStaticModule(lotGo);
                    count++;
                }

                // 2) Perimeter Granite Curbs (North, South, East, plus West wings flanking entrance opening)
                {
                    var curbRoot = CreateChild(streetNode, "ParkingLot_Curbs_3D").transform;
                    void AddCurbSegment(string cname, float cx, float cz, float sx, float sz)
                    {
                        float cy = terrain.SampleHeight(new Vector3(cx, 0f, cz)) + 0.08f;
                        GameObject cb = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        cb.name = cname;
                        cb.transform.SetParent(curbRoot, false);
                        cb.transform.position = new Vector3(cx, cy, cz);
                        cb.transform.localScale = new Vector3(sx, 0.22f, sz);
                        var mr = cb.GetComponent<MeshRenderer>();
                        mr.sharedMaterial = lotCurbMat;
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                        mr.receiveShadows = true;
                        MarkStaticModule(cb);
                    }
                    AddCurbSegment("ParkingLot_Curb_N", dz.center.x, dz.center.y + lotHalfD + 0.14f, lotHalfW * 2f + 0.56f, 0.28f);
                    AddCurbSegment("ParkingLot_Curb_S", dz.center.x, dz.center.y - lotHalfD - 0.14f, lotHalfW * 2f + 0.56f, 0.28f);
                    AddCurbSegment("ParkingLot_Curb_E", dz.center.x + lotHalfW + 0.14f, dz.center.y, 0.28f, lotHalfD * 2f);
                    float wingLen = lotHalfD - entranceHalfGap;
                    AddCurbSegment("ParkingLot_Curb_WN", dz.center.x - lotHalfW - 0.14f, dz.center.y + entranceHalfGap + wingLen * 0.5f, 0.28f, wingLen);
                    AddCurbSegment("ParkingLot_Curb_WS", dz.center.x - lotHalfW - 0.14f, dz.center.y - entranceHalfGap - wingLen * 0.5f, 0.28f, wingLen);
                    count += 5;
                }

                // 3) Crisp White Painted Parking Bay Lines (Parkbuchten: 5 North bays, 5 South bays, 1 East Bus/Van bay!)
                {
                    var lineRoot = CreateChild(streetNode, "ParkingLot_Lines_3D").transform;
                    void AddStripe(string sname, float cx, float cz, float sx, float sz)
                    {
                        float sy = terrain.SampleHeight(new Vector3(cx, 0f, cz)) + 0.064f;
                        GameObject st = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        st.name = sname;
                        st.transform.SetParent(lineRoot, false);
                        st.transform.position = new Vector3(cx, sy, cz);
                        st.transform.localScale = new Vector3(sx, 0.012f, sz);
                        Collider col = st.GetComponent<Collider>();
                        if (col != null) UnityEngine.Object.DestroyImmediate(col);
                        var mr = st.GetComponent<MeshRenderer>();
                        mr.sharedMaterial = lotLineMat;
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        mr.receiveShadows = true;
                        MarkStaticModule(st);
                    }
                    // 6 vertical divider lines creating 5 bays along North (z = +7.4..+13.2) and 5 bays along South (z = -13.2..-7.4)
                    const float bayPitch = 4.6f;
                    const float bayStartX = -11.5f;
                    for (int bi = 0; bi <= 5; bi++)
                    {
                        float lx = dz.center.x + bayStartX + bi * bayPitch;
                        AddStripe($"ParkingLot_Line_N_{bi}", lx, dz.center.y + 10.3f, 0.14f, 5.8f);
                        AddStripe($"ParkingLot_Line_S_{bi}", lx, dz.center.y - 10.3f, 0.14f, 5.8f);
                    }
                    // Front wheel-stop guide lines for North & South rows
                    AddStripe("ParkingLot_Line_N_Back", dz.center.x + bayStartX + 2.5f * bayPitch, dz.center.y + 13.15f, 5f * bayPitch + 0.14f, 0.14f);
                    AddStripe("ParkingLot_Line_S_Back", dz.center.x + bayStartX + 2.5f * bayPitch, dz.center.y - 13.15f, 5f * bayPitch + 0.14f, 0.14f);
                    // Dedicated wide Bus / Delivery Van bay on the East side
                    AddStripe("ParkingLot_Line_BusTop", dz.center.x + 12.2f, dz.center.y + 4.0f, 5.8f, 0.14f);
                    AddStripe("ParkingLot_Line_BusBot", dz.center.x + 12.2f, dz.center.y - 4.0f, 5.8f, 0.14f);
                    AddStripe("ParkingLot_Line_BusBack", dz.center.x + 15.05f, dz.center.y, 0.14f, 8.14f);
                    count += 17;
                }

                // 4) Neatly Bay-Aligned Vehicles (cars inside North/South bays + Delivery Van neatly parked in East Bus/Van bay!)
                const float bayPitchCars = 4.6f;
                const float bayStartXCars = -11.5f;
                int lotGroup = nextGroupId++;
                for (int row = -1; row <= 1; row += 2)
                {
                    for (int bi = 0; bi < 5; bi++)
                    {
                        if (rng.NextDouble() > 0.62) continue;
                        float cx = dz.center.x + bayStartXCars + (bi + 0.5f) * bayPitchCars;
                        float cz = dz.center.y + row * 10.2f;
                        Vector2 cp = new Vector2(cx, cz);
                        if (!IsClearOfPoisOnly(cp.x, cp.y, poiRects, 4.0f)) continue;
                        float yaw = (row > 0 ? 180f : 0f) + (float)(rng.NextDouble() * 4.0 - 2.0);
                        string carFbx = carportSafeVehicleModels[rng.Next(carportSafeVehicleModels.Length)];
                        TrySpawnVehicle(streetNode, "LotVehicle", cp, yaw, carFbx,
                            groupId: lotGroup, mustClearAllRoads: true, roadPad: 2.0f,
                            surfaceElevationOffset: 0.052f);
                    }
                }
                // Delivery Van / Bus aligned squarely inside the East Van/Bus Bay
                Vector2 busPt = new Vector2(dz.center.x + 12.2f, dz.center.y);
                if (IsClearOfPoisOnly(busPt.x, busPt.y, poiRects, 4.0f))
                {
                    TrySpawnVehicle(streetNode, "LotVehicle", busPt, 0f, $"{V3VehicleRoot}/Prop_Veh_DeliveryVan_V3.fbx",
                        groupId: lotGroup, mustClearAllRoads: true, roadPad: 2.0f,
                        surfaceElevationOffset: 0.052f);
                }

                // 5) 4 Corner Parking-Lot Streetlamps (illuminating the lot inward; LightShadows.None for 0 shadow-atlas overhead!)
                Vector2[] lampCorners =
                {
                    new Vector2(dz.center.x - lotHalfW - 0.8f, dz.center.y + lotHalfD + 0.8f),
                    new Vector2(dz.center.x + lotHalfW + 0.8f, dz.center.y + lotHalfD + 0.8f),
                    new Vector2(dz.center.x - lotHalfW - 0.8f, dz.center.y - lotHalfD - 0.8f),
                    new Vector2(dz.center.x + lotHalfW + 0.8f, dz.center.y - lotHalfD - 0.8f),
                };
                for (int li = 0; li < lampCorners.Length; li++)
                {
                    Vector2 lp = lampCorners[li];
                    WorldObb2D lObb = WorldObb2D.FromAxisAligned(lp.x, lp.y, 0.35f, 0.35f);
                    if (!registry.CanPlace(in lObb, PlacementCategory.StreetProp)) continue;
                    float ly = terrain.SampleHeight(new Vector3(lp.x, 0f, lp.y)) + 0.02f;
                    Vector2 toCenter = (dz.center - lp).normalized;
                    float targetYaw = Mathf.Atan2(toCenter.x, toCenter.y) * Mathf.Rad2Deg;
                    Quaternion lRot = Quaternion.Euler(0f, targetYaw - localLampArmYawDeg, 0f);
                    GameObject lotLamp = SpawnModule(lampFbxPath, $"ParkingLot_Lamp_{li}", streetNode, new Vector3(lp.x, ly, lp.y), lRot, mats, addCollider: false);
                    MarkStaticModule(lotLamp);
                    registry.Register($"ParkingLot_Lamp_{li}", in lObb, PlacementCategory.StreetProp);
                    count++;

                    if (outStreetLights.Count < lampLightBudget)
                    {
                        var lgo = new GameObject($"StreetSpot_Lot_{li}");
                        lgo.transform.SetParent(lotLamp.transform, false);
                        lgo.transform.localPosition = localLampArmDir * 1.58f + Vector3.up * 6.00f;
                        lgo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                        Light sl = lgo.AddComponent<Light>();
                        sl.type = LightType.Spot;
                        sl.color = ZseArtPalette.StreetLampWarm;
                        sl.intensity = 16f;
                        sl.range = 18f;
                        sl.spotAngle = 92f;
                        sl.shadows = LightShadows.None;
                        outStreetLights.Add(sl);
                    }
                }

                // 6) Perimeter Trimmed Hedges & Autumn Bushes framing North, East & South borders of the parking lot!
                string lotHedgeFbx = $"{V2ModelRoot}/Prop_Hedge_Trimmed_4m.fbx";
                for (float hx = -lotHalfW + 3.0f; hx <= lotHalfW - 3.0f; hx += 6.0f)
                {
                    TrySpawnFenceSegment(parcelsNode, "ParkingLotHedge", new Vector2(dz.center.x + hx, dz.center.y + lotHalfD + 1.45f), Vector2.right, lotHedgeFbx, addCollider: true, groupId: lotGroup);
                    TrySpawnFenceSegment(parcelsNode, "ParkingLotHedge", new Vector2(dz.center.x + hx, dz.center.y - lotHalfD - 1.45f), Vector2.right, lotHedgeFbx, addCollider: true, groupId: lotGroup);
                    TrySpawnBush(foliageNode, "ParkingLotBush", dz.center.x + hx + 2.8f, dz.center.y + lotHalfD + 2.2f, 0.95f, 1.35f);
                    TrySpawnBush(foliageNode, "ParkingLotBush", dz.center.x + hx - 2.8f, dz.center.y - lotHalfD - 2.2f, 0.95f, 1.35f);
                }
                for (float hz = -lotHalfD + 3.5f; hz <= lotHalfD - 3.5f; hz += 6.5f)
                {
                    TrySpawnFenceSegment(parcelsNode, "ParkingLotHedge", new Vector2(dz.center.x + lotHalfW + 1.45f, dz.center.y + hz), Vector2.up, lotHedgeFbx, addCollider: true, groupId: lotGroup);
                    TrySpawnBush(foliageNode, "ParkingLotBush", dz.center.x + lotHalfW + 2.3f, dz.center.y + hz + 2.5f, 0.95f, 1.40f);
                }
                // Flanking entrance bushes at the West driveway apron
                TrySpawnBush(foliageNode, "ParkingLotBush", dz.center.x - lotHalfW - 1.8f, dz.center.y + entranceHalfGap + 2.6f, 1.0f, 1.35f);
                TrySpawnBush(foliageNode, "ParkingLotBush", dz.center.x - lotHalfW - 1.8f, dz.center.y - entranceHalfGap - 2.6f, 1.0f, 1.35f);
            }
            else if (dz.kind == "market_stalls")
            {
                // Map02 Iconic Marktplatz Fountain + Ring of Abandoned Market Stalls + Planters & Benches
                TrySpawnGroundedProp(
                    barricadeNode, "Landmark_Marktbrunnen", dz.center, 0f,
                    $"{LandmarkRoot}/Landmark_Marktbrunnen.fbx",
                    PlacementCategory.StructureProp,
                    addCollider: true, alignToSlope: false,
                    maxCornerDelta: 0.80f, ySink: 0.05f, minRoadEdgePad: -10f);

                for (int k = 0; k < 8; k++)
                {
                    float ang = (k / 8f) * Mathf.PI * 2f + 0.25f;
                    Vector2 sp = new Vector2(dz.center.x + Mathf.Cos(ang) * 14.5f, dz.center.y + Mathf.Sin(ang) * 12.5f);
                    TrySpawnGroundedProp(
                        barricadeNode, $"MarketStall_{k}", sp, -ang * Mathf.Rad2Deg + 90f,
                        $"{LandmarkRoot}/Landmark_MarketStall.fbx",
                        PlacementCategory.StructureProp,
                        addCollider: true, alignToSlope: false,
                        maxCornerDelta: 0.65f, ySink: 0.04f, minRoadEdgePad: -10f);
                }

                for (int k = 0; k < 8; k++)
                {
                    float ang = (k / 8f) * Mathf.PI * 2f;
                    Vector2 pp = new Vector2(dz.center.x + Mathf.Cos(ang) * 21.5f, dz.center.y + Mathf.Sin(ang) * 18.5f);
                    string plazaProp = (k % 2 == 0) ? $"{V2ModelRoot}/Prop_PlanterBox.fbx" : $"{V2ModelRoot}/Prop_ParkBench.fbx";
                    TrySpawnGroundedProp(
                        barricadeNode, $"PlazaDetail_{k}", pp, -ang * Mathf.Rad2Deg + 90f, plazaProp,
                        PlacementCategory.StreetProp,
                        addCollider: false, alignToSlope: false,
                        maxCornerDelta: 0.55f, ySink: 0.03f, minRoadEdgePad: -10f);
                }
            }
        }

        // =========================================================================
        // D2) POI YARD & FORECOURT DRESSING (Entrances stay 100% clear, all props OBB & slope-grounded!)
        //     Skipped on Pipeline v4 (no stray PoiBorder_* corner walls — replaced by pavedZones & vignettes!)
        // =========================================================================
        if (!isPipelineV4)
        {
        foreach (var pr in poiRects)
        {
            int poiYardGroup = nextGroupId++;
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
                if (MinDistToAnyRoadEdge(cp.x, cp.y, out _) < 2.6f) continue;
                if (!IsClearOfSpecialZones(cp.x, cp.y, 2.0f)) continue;

                TrySpawnBush(foliageNode, "PoiYardBush", cp.x, cp.y, 0.90f, 1.35f);

                if (ci % 2 == 0)
                {
                    Vector2 treePos = cp + (cp - new Vector2(pr.cx, pr.cz)).normalized * 4.5f;
                    TrySpawnTree(foliageNode, "PoiYardTree", treePos.x, treePos.y, PickTreeForTheme("residential", allowBare: false), 0.78f, 1.12f, 5.5f);
                }
                else
                {
                    Vector2 pPt = cp + (new Vector2(pr.cx, pr.cz) - cp).normalized * 2.2f;
                    string yardProp = ci == 1 ? $"{V3StreetRoot}/Prop_BikeRack_V3.fbx"
                        : (rng.NextDouble() < 0.5 ? $"{V2ModelRoot}/Prop_PlanterBox.fbx" : $"{V2ModelRoot}/Prop_ParkBench.fbx");
                    string yardPfx = ci == 1 ? "BikeRack" : "PoiYardProp";
                    TrySpawnGroundedProp(
                        parcelsNode, yardPfx, pPt, ci * 90f, yardProp,
                        PlacementCategory.StreetProp,
                        addCollider: false, alignToSlope: false,
                        maxCornerDelta: 0.50f, ySink: 0.01f, minRoadEdgePad: 2.2f);
                }
            }

            Vector2[] hedgeAnchors =
            {
                new Vector2(pr.cx - cornerX + 2.2f, pr.cz - cornerZ - 1.2f),
                new Vector2(pr.cx + cornerX - 2.2f, pr.cz - cornerZ - 1.2f),
                new Vector2(pr.cx - cornerX + 2.2f, pr.cz + cornerZ + 1.2f),
                new Vector2(pr.cx + cornerX - 2.2f, pr.cz + cornerZ + 1.2f),
            };
            string hFbx = isAltstadt ? $"{V2ModelRoot}/Prop_Wall_GardenLow_4m.fbx" : $"{V2ModelRoot}/Prop_Hedge_Trimmed_4m.fbx";
            foreach (Vector2 ha in hedgeAnchors)
            {
                TrySpawnFenceSegment(parcelsNode, "PoiBorder", ha, Vector2.right, hFbx, addCollider: true, groupId: poiYardGroup);
            }
        }
        } // end !isPipelineV4 D2

        // =========================================================================
        // E) ANTI-VOID BLOCK INFILL ENGINE (Strictly respects parking_lot, vehicles & OBB Registry!)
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
                if (!IsClearOfInfillZones(jx, jz, 4.0f)) continue;

                string theme = "suburb";
                float bestD = 1e9f;
                Vector2 cellPt = new Vector2(jx, jz);
                foreach (var d in districts)
                {
                    float dd = Vector2.Distance(cellPt, d.center);
                    if (dd < bestD) { bestD = dd; theme = d.theme; }
                }

                float slope = Vector3.Angle(Vector3.up, terrain.terrainData.GetInterpolatedNormal(jx / worldSize, jz / worldSize));
                bool isOuterBand = jx < 85f || jx > worldSize - 85f || jz < 85f || jz > worldSize - 85f;

                if (isOuterBand || slope > 11.5f || theme.Contains("park") || theme.Contains("wall"))
                {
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
                        TrySpawnBush(foliageNode, "InfillBush", bx, bz, 0.95f, 1.60f);
                    }
                }
                else if (theme.Contains("industrial") || theme.Contains("military"))
                {
                    if (isPipelineV4) continue; // Strict v4 Anti-Clutter: no stray IndFence/IndPallet/InfillContainer on empty lots
                    double roll = rng.NextDouble();
                    if (roll < 0.44)
                    {
                        // Shipping container checked against ALL vehicles, buildings & containers in OBB registry (BUG-002!)
                        TrySpawnGroundedProp(
                            infillNode, "InfillContainer", cellPt, rng.Next(4) * 90f,
                            $"{V2ModelRoot}/Prop_ShippingContainer_6m.fbx",
                            PlacementCategory.Container,
                            addCollider: true, alignToSlope: false,
                            maxCornerDelta: 0.85f, ySink: -0.05f, minRoadEdgePad: 5.5f);
                    }
                    else if (roll < 0.72)
                    {
                        int indGroup = nextGroupId++;
                        TrySpawnFenceSegment(infillNode, "IndFence", cellPt, Vector2.right, $"{V2ModelRoot}/Prop_Fence_MetalMesh_4m.fbx", addCollider: true, groupId: indGroup);
                        TrySpawnFenceSegment(infillNode, "IndFence", cellPt + new Vector2(4.0f, 0f), Vector2.right, $"{V2ModelRoot}/Prop_Fence_MetalMesh_4m.fbx", addCollider: true, groupId: indGroup);
                        TrySpawnGroundedProp(
                            infillNode, "IndPallet", new Vector2(jx, jz + 2.5f), 90f,
                            $"{V2ModelRoot}/Prop_Woodpile.fbx",
                            PlacementCategory.StructureProp,
                            addCollider: true, alignToSlope: true,
                            maxCornerDelta: 0.65f, ySink: 0.04f, minRoadEdgePad: 4.5f);
                    }
                    else
                    {
                        TrySpawnTree(foliageNode, "IndTree", jx, jz, treeModels[3], 0.85f, 1.15f, 6.0f);
                    }
                }
                else
                {
                    if (isPipelineV4)
                    {
                        // Strict v4 Anti-Clutter: natural woodland groves only — 0 fake CourtyardInfill/BlockShed!
                        TrySpawnTree(foliageNode, "GroveTreeA", jx - 3.8f, jz - 2.8f, PickTreeForTheme("park", allowBare: true), 0.90f, 1.36f, 5.2f);
                        TrySpawnBush(foliageNode, "GroveBush", jx + 2.4f, jz + 1.8f, 0.95f, 1.55f);
                        continue;
                    }
                    double roll = rng.NextDouble();
                    if (roll < 0.28 && slope < 8.5f)
                    {
                        string infillBuilding = PickV3BuildingArchetype(cellPt, "side_street", theme, isInfill: true);
                        Bounds bLocal = GetModelLocalBounds(infillBuilding, modelBoundsCache);
                        Bounds bGround = GetModelGroundBounds(infillBuilding, modelGroundBoundsCache, maxLocalY: 1.6f);
                        float yaw = rng.Next(4) * 90f;
                        Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
                        Vector3 scale = Vector3.one * 0.88f;
                        WorldObb2D bObb = ComputeCandidateObb(new Vector3(jx, 0f, jz), rot, scale, bLocal);

                        if (IsObbClearOfAllRoads(in bObb, roadPad: 5.5f) && registry.CanPlace(in bObb, PlacementCategory.FillerBuilding))
                        {
                            SampleObbFootprintMinMaxHeights(terrain, in bObb, out float minH, out float maxH, out _);
                            if (maxH - minH <= 1.95f)
                            {
                                float hy = maxH + 0.12f;
                                string bName = $"CourtyardInfill_{count}";
                                GameObject bld = SpawnModule(infillBuilding, bName, infillNode, new Vector3(jx, hy, jz), rot, mats, addCollider: true);
                                bld.transform.localScale = scale;
                                ApplyBuildingStylePalette(bld, mats, seed, count + 1000, theme, isAltstadt, infillBuilding);
                                if (!infillBuilding.Contains("/V3/Buildings/"))
                                {
                                    AttachSlopeFoundationPlinth(bld, bGround, minH, mats["Mat_Concrete"]);
                                }
                                MarkStaticModule(bld);
                                registry.Register(bName, in bObb, PlacementCategory.FillerBuilding);
                                count++;
                            }
                        }
                    }
                    else if (roll < 0.52)
                    {
                        int blkGroup = nextGroupId++;
                        TrySpawnGroundedProp(
                            infillNode, "BlockShed", cellPt + new Vector2(-1.8f, 1.5f), rng.Next(4) * 90f,
                            $"{V2ModelRoot}/Prop_GardenShed.fbx",
                            PlacementCategory.Shed,
                            addCollider: true, alignToSlope: false,
                            maxCornerDelta: 0.95f, ySink: -0.05f, minRoadEdgePad: 5.0f);

                        string fg = rng.NextDouble() < 0.55 ? $"{V2ModelRoot}/Prop_Hedge_Trimmed_4m.fbx" : $"{V2ModelRoot}/Prop_Fence_WoodPicket_4m.fbx";
                        TrySpawnClosedGardenPlot(infillNode, "BlockGardenFence", cellPt, 6.0f, 6.0f, fg, blkGroup, gateSide: (blkGroup % 4));

                        TrySpawnGroundedProp(
                            infillNode, "BlockBed", cellPt + new Vector2(2.6f, -1.6f), 0f,
                            $"{V2ModelRoot}/Prop_RaisedGardenBed.fbx",
                            PlacementCategory.StructureProp,
                            addCollider: true, alignToSlope: true,
                            maxCornerDelta: 0.65f, ySink: 0.04f, minRoadEdgePad: 4.0f);

                        TrySpawnTree(foliageNode, "BlockTreeA", jx - 4.2f, jz + 4.0f, PickTreeForTheme("residential", allowBare: false), 0.82f, 1.24f, 4.8f);
                        TrySpawnTree(foliageNode, "BlockTreeB", jx + 4.6f, jz - 3.6f, PickTreeForTheme("park", allowBare: true), 0.78f, 1.18f, 4.8f);
                    }
                    else
                    {
                        TrySpawnTree(foliageNode, "GroveTreeA", jx - 3.8f, jz - 2.8f, PickTreeForTheme("park", allowBare: true), 0.90f, 1.36f, 4.8f);
                        TrySpawnTree(foliageNode, "GroveTreeB", jx + 3.8f, jz + 3.2f, PickTreeForTheme("park", allowBare: false), 0.84f, 1.28f, 4.8f);
                        TrySpawnTree(foliageNode, "GroveTreeC", jx + 0.6f, jz - 4.4f, PickTreeForTheme("residential", allowBare: false), 0.78f, 1.18f, 4.8f);
                        for (int b = 0; b < 3; b++)
                        {
                            float bx = jx + (float)(rng.NextDouble() * 9.0 - 4.5);
                            float bz = jz + (float)(rng.NextDouble() * 9.0 - 4.5);
                            TrySpawnBush(foliageNode, "GroveBush", bx, bz, 0.95f, 1.55f);
                        }
                    }
                }
            }
        }

        // =========================================================================
        // F) DENSE MULTI-SPECIES PERIMETER FOREST BELT & UNDERGROWTH ON OUTER HILLS
        // =========================================================================
        int outerTrees = isPipelineV4
            ? Mathf.Clamp(woodlandTreeTarget + 320, 680, 1050)
            : Mathf.Clamp(woodlandTreeTarget, 280, 620);
        for (int k = 0; k < outerTrees; k++)
        {
            int side = k % 4;
            float t = (float)rng.NextDouble();
            float band = 6f + (float)(rng.NextDouble() * (isPipelineV4 ? 58.0 : 56.0));
            float tx = side == 0 ? band : side == 1 ? worldSize - band : 12f + t * (worldSize - 24f);
            float tz = side == 2 ? band : side == 3 ? worldSize - band : 12f + t * (worldSize - 24f);
            if (!IsClearOfRoadsAndPois(tx, tz, isPipelineV4 ? 4.8f : 5.5f, 6.0f)) continue;
            TrySpawnTree(foliageNode, "PerimeterForestTree", tx, tz, PickTreeForTheme("forest", allowBare: true), isPipelineV4 ? 1.05f : 1.0f, 1.72f, isPipelineV4 ? 4.6f : 5.2f);
        }

        // Pipeline v4: Seal South & West main road termini with concrete portal/barrier walls so no hard world edge shows
        if (isPipelineV4)
        {
            string portalFbx = $"{LandmarkRoot}/Landmark_ExfilTunnel_Portal.fbx";
            if (File.Exists(portalFbx))
            {
                foreach (var rd in roads)
                {
                    if (rd.kind != "main_road" || rd.pts.Count < 2) continue;
                    (Vector2 endPt, Vector2 inward)[] ends =
                    {
                        (rd.pts[0], (rd.pts[1] - rd.pts[0]).normalized),
                        (rd.pts[rd.pts.Count - 1], (rd.pts[rd.pts.Count - 2] - rd.pts[rd.pts.Count - 1]).normalized),
                    };
                    foreach (var ep in ends)
                    {
                        if (ep.endPt.x > 48f && ep.endPt.x < worldSize - 48f && ep.endPt.y > 48f && ep.endPt.y < worldSize - 48f) continue;
                        bool nearExfil = false;
                        if (world.TryGetValue("exfils", out object exO) && exO is List<object> exL)
                        {
                            foreach (object eo in exL)
                            {
                                var exP = (List<object>)((Dictionary<string, object>)eo)["position"];
                                if (Vector2.Distance(ep.endPt, new Vector2(Num(exP[0]), Num(exP[1]))) < 18f) { nearExfil = true; break; }
                            }
                        }
                        if (nearExfil) continue;
                        float py = terrain.SampleHeight(new Vector3(ep.endPt.x, 0f, ep.endPt.y)) - 0.05f;
                        Quaternion pRot = Quaternion.LookRotation(new Vector3(ep.inward.x, 0f, ep.inward.y), Vector3.up);
                        GameObject pGo = SpawnModule(portalFbx, $"RoadEndPortal_{count}", barricadeNode, new Vector3(ep.endPt.x, py, ep.endPt.y), pRot, mats, addCollider: true);
                        MarkStaticModule(pGo);
                        count++;
                    }
                }
            }
        }

        for (int k = 0; k < bushClusterTarget; k++)
        {
            float bx = 12f + (float)(rng.NextDouble() * (worldSize - 24f));
            float bz = 12f + (float)(rng.NextDouble() * (worldSize - 24f));
            TrySpawnBush(foliageNode, "ScatterBush", bx, bz, 0.85f, 1.55f);
        }

        // Map02 Historic Stone Town Wall segments along Nordwall promenade (collision- & road-safe!)
        if (isAltstadt)
        {
            var wallExfils = new List<(Vector2 pos, float r)>();
            if (world.TryGetValue("exfils", out object wExObj) && wExObj is List<object> wExList)
            {
                foreach (object eo in wExList)
                {
                    var ex = (Dictionary<string, object>)eo;
                    var ep = (List<object>)ex["position"];
                    float er = ex.TryGetValue("radiusMeters", out object erO) && erO != null ? Num(erO) : 4.2f;
                    wallExfils.Add((new Vector2(Num(ep[0]), Num(ep[1])), er));
                }
            }
            Vector2[] wallPts =
            {
                new Vector2(180f, 515f), new Vector2(225f, 536f), new Vector2(275f, 548f),
                new Vector2(345f, 548f), new Vector2(395f, 534f), new Vector2(438f, 505f)
            };
            Vector2[] wallNudges = { Vector2.zero, new Vector2(0f, 4.5f), new Vector2(0f, 8.5f), new Vector2(0f, -4.5f) };
            string wallFbx = $"{LandmarkRoot}/Landmark_TownWall_Segment.fbx";
            if (File.Exists(wallFbx))
            {
                Bounds wb = GetModelLocalBounds(wallFbx, modelBoundsCache);
                for (int w = 0; w < wallPts.Length; w++)
                {
                    float yaw = w < 2 ? -22f : (w > 3 ? 24f : 0f);
                    Quaternion wRot = Quaternion.Euler(0f, yaw, 0f);
                    foreach (Vector2 nudge in wallNudges)
                    {
                        float wx = wallPts[w].x + nudge.x;
                        float wz = wallPts[w].y + nudge.y;
                        WorldObb2D wObb = ComputeCandidateObb(new Vector3(wx, 0f, wz), wRot, Vector3.one, wb);
                        if (!IsObbClearOfAllRoads(in wObb, roadPad: 2.2f)) continue;
                        if (!registry.CanPlace(in wObb, PlacementCategory.StructureProp)) continue;
                        bool nearExfil = false;
                        for (int ei = 0; ei < wallExfils.Count; ei++)
                        {
                            if (wObb.DistanceToPoint(wallExfils[ei].pos.x, wallExfils[ei].pos.y) < wallExfils[ei].r + 6.0f)
                            {
                                nearExfil = true;
                                break;
                            }
                        }
                        if (nearExfil) continue;

                        SampleObbCornerHeights(terrain, in wObb, out float minW, out _, out _);
                        string wallName = $"Nordwall_StoneWall_{w}";
                        GameObject seg = SpawnModule(wallFbx, wallName, barricadeNode, new Vector3(wx, minW - 0.35f, wz), wRot, mats, addCollider: true);
                        MarkStaticModule(seg);
                        registry.Register(wallName, in wObb, PlacementCategory.StructureProp);
                        count++;
                        break;
                    }
                }
            }
        }

        return count;
    }

    private static bool IsPointInPolygon2D(Vector2 p, Vector2[] poly)
    {
        if (poly == null || poly.Length < 3) return false;
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 pi = poly[i];
            Vector2 pj = poly[j];
            if (((pi.y > p.y) != (pj.y > p.y)) &&
                (p.x < (pj.x - pi.x) * (p.y - pi.y) / ((pj.y - pi.y) + 1e-9f) + pi.x))
            {
                inside = !inside;
            }
        }
        return inside;
    }

    private static List<int> TriangulatePolygonEarClip(List<Vector2> pts)
    {
        var indices = new List<int>();
        int n = pts.Count;
        if (n < 3) return indices;

        float signedArea = 0f;
        for (int i = 0; i < n; i++)
        {
            Vector2 a = pts[i];
            Vector2 b = pts[(i + 1) % n];
            signedArea += a.x * b.y - b.x * a.y;
        }
        var order = new List<int>(n);
        if (signedArea >= 0f)
        {
            for (int i = 0; i < n; i++) order.Add(i);
        }
        else
        {
            for (int i = n - 1; i >= 0; i--) order.Add(i);
        }

        static float Cross2(Vector2 a, Vector2 b, Vector2 c) =>
            (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        static bool PointInTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross2(a, b, p);
            float d2 = Cross2(b, c, p);
            float d3 = Cross2(c, a, p);
            return d1 >= -1e-5f && d2 >= -1e-5f && d3 >= -1e-5f;
        }

        int guard = n * n + 16;
        while (order.Count > 3 && guard-- > 0)
        {
            bool clipped = false;
            for (int i = 0; i < order.Count; i++)
            {
                int iPrev = order[(i + order.Count - 1) % order.Count];
                int iCurr = order[i];
                int iNext = order[(i + 1) % order.Count];
                Vector2 a = pts[iPrev], b = pts[iCurr], c = pts[iNext];
                if (Cross2(a, b, c) <= 1e-5f) continue;
                bool anyInside = false;
                for (int k = 0; k < order.Count; k++)
                {
                    int ik = order[k];
                    if (ik == iPrev || ik == iCurr || ik == iNext) continue;
                    if (PointInTri(pts[ik], a, b, c)) { anyInside = true; break; }
                }
                if (anyInside) continue;
                // Unity upward (+Y) normal in XZ requires clockwise winding (a, c, b) for CCW XZ!
                indices.Add(iPrev);
                indices.Add(iNext);
                indices.Add(iCurr);
                order.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped) break;
        }
        if (order.Count == 3)
        {
            indices.Add(order[0]);
            indices.Add(order[2]);
            indices.Add(order[1]);
        }
        return indices;
    }

    private static string ResolveMatchingGardenGateFbx(string fenceFbx)
    {
        if (!string.IsNullOrEmpty(fenceFbx))
        {
            if (fenceFbx.IndexOf("Prop_Fence_MetalMesh_4m", StringComparison.OrdinalIgnoreCase) >= 0)
                return $"{V2ModelRoot}/Prop_GardenGate_MetalMesh_Open_4m.fbx";
            if (fenceFbx.IndexOf("Prop_Wall_GardenLow_4m", StringComparison.OrdinalIgnoreCase) >= 0)
                return $"{V2ModelRoot}/Prop_GardenGate_BrickWall_Open_4m.fbx";
            if (fenceFbx.IndexOf("Prop_Hedge_Trimmed_4m", StringComparison.OrdinalIgnoreCase) >= 0)
                return $"{V2ModelRoot}/Prop_GardenGate_Hedge_Open_4m.fbx";
        }
        return $"{V2ModelRoot}/Prop_GardenGate_Open_4m.fbx";
    }

    private static int PopulateV4CadastralParcels(
        Transform parcelsNode,
        Transform streetNode,
        Dictionary<string, object> world,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        List<(Vector2 a, Vector2 b, float halfWidth)> drivewayPaints,
        List<(Vector2 a, Vector2 b, float halfWidth)> walkwayPaints,
        List<Vector2[]> pavedPolygons,
        int seed,
        float drivewayCarChance,
        string[] vehicleModels,
        string[] fenceModels,
        Func<Transform, string, Vector2, Vector2, string, bool, int, bool> trySpawnFenceSegment,
        Func<Transform, string, Vector2, float, string, PlacementCategory, bool, bool, float, float, float, int, bool> trySpawnGroundedProp,
        Func<Transform, string, Vector2, float, string, int, bool, float, float, bool, bool> trySpawnVehicle,
        List<(Vector2 a, Vector2 b, float halfWidth, string matKey, float uvScale)> v4AccessDriveways = null)
    {
        if (!world.TryGetValue("archetypeBuildings", out object archObj) || !(archObj is List<object> archList)) return 0;
        int placed = 0;
        int grpBase = 5000;
        var rng = new System.Random(seed ^ 0xCA0457);

        bool IsNearAnyRoad(Vector2 p, float pad)
        {
            foreach (var rd in roads)
            {
                if (rd.kind != "main_road" && rd.kind != "side_street") continue;
                float hw = rd.width * 0.5f + pad;
                for (int i = 0; i < rd.pts.Count - 1; i++)
                {
                    if (DistToSegment2D(p, rd.pts[i], rd.pts[i + 1]) < hw) return true;
                }
            }
            return false;
        }
        bool IsOnDrivewayOrWalkway(Vector2 p, float dwPad, float wkPad)
        {
            foreach (var dw in drivewayPaints)
                if (DistToSegment2D(p, dw.a, dw.b) < dw.halfWidth + dwPad) return true;
            if (v4AccessDriveways != null)
            {
                foreach (var ad in v4AccessDriveways)
                    if (DistToSegment2D(p, ad.a, ad.b) < ad.halfWidth + dwPad) return true;
            }
            foreach (var wk in walkwayPaints)
                if (DistToSegment2D(p, wk.a, wk.b) < wk.halfWidth + wkPad) return true;
            return false;
        }
        bool IsInsidePavedPoly(Vector2 p)
        {
            if (pavedPolygons == null) return false;
            for (int i = 0; i < pavedPolygons.Count; i++)
                if (IsPointInPolygon2D(p, pavedPolygons[i])) return true;
            return false;
        }

        string mailboxFbx = $"{V3StreetRoot}/Prop_Mailbox_V3.fbx";
        string trashBoxFbx = $"{V3StreetRoot}/Prop_TrashBinEnclosure_V3.fbx";

        for (int bi = 0; bi < archList.Count; bi++)
        {
            var ab = (Dictionary<string, object>)archList[bi];
            if (!ab.TryGetValue("lotPolygon", out object lpObj) || !(lpObj is List<object> lpList) || lpList.Count < 3) continue;
            string id = Str(ab["id"]);
            int parcelGroup = grpBase + bi;
            var poly = new Vector2[lpList.Count];
            for (int pi = 0; pi < lpList.Count; pi++)
            {
                var pt = (List<object>)lpList[pi];
                poly[pi] = new Vector2(Num(pt[0]), Num(pt[1]));
            }

            Vector2? gatePt = null;
            if (ab.TryGetValue("gardenGate", out object gObj) && gObj is List<object> gArr && gArr.Count >= 2)
                gatePt = new Vector2(Num(gArr[0]), Num(gArr[1]));

            (Vector2 a, Vector2 b, float hw)? ownDw = null;
            if (ab.TryGetValue("driveway", out object dwObj) && dwObj is Dictionary<string, object> dw)
            {
                var s = (List<object>)dw["start"]; var e = (List<object>)dw["end"];
                float hw = dw.TryGetValue("widthMeters", out object wObj) ? Num(wObj) * 0.5f : 1.7f;
                ownDw = (new Vector2(Num(s[0]), Num(s[1])), new Vector2(Num(e[0]), Num(e[1])), hw);
            }
            List<Vector2> ownWkPts = null;
            float ownWkHw = 0.75f;
            if (ab.TryGetValue("walkway", out object wkObj) && wkObj is Dictionary<string, object> wk)
            {
                ownWkHw = wk.TryGetValue("widthMeters", out object wObj) ? Num(wObj) * 0.5f : 0.75f;
                ownWkPts = ParseWalkwayPoints(wk);
            }

            string parcelFence = fenceModels[Math.Abs(seed + bi * 13) % fenceModels.Length];
            string matchingGateFbx = ResolveMatchingGardenGateFbx(parcelFence);
            bool gatePlaced = false;

            // Fence/hedge along lotPolygon edges with >= 3.8m gap at driveway, >= 2.0m gap at ALL walkway segments, open gate at gardenGate!
            for (int ei = 0; ei < poly.Length; ei++)
            {
                Vector2 eA = poly[ei];
                Vector2 eB = poly[(ei + 1) % poly.Length];
                float edgeLen = Vector2.Distance(eA, eB);
                if (edgeLen < 3.0f) continue;
                Vector2 edgeDir = (eB - eA) / edgeLen;
                int segs = Mathf.Max(1, Mathf.RoundToInt(edgeLen / 4.0f));
                for (int s = 0; s < segs; s++)
                {
                    Vector2 mid = Vector2.Lerp(eA, eB, (s + 0.5f) / segs);
                    if (IsNearAnyRoad(mid, 2.2f) || IsInsidePavedPoly(mid)) continue;

                    // Mandatory clear openings at driveway (>= 3.8m total) and ALL walkway segments (>= 2.0m total)
                    if (ownDw.HasValue && DistToSegment2D(mid, ownDw.Value.a, ownDw.Value.b) < Mathf.Max(1.9f, ownDw.Value.hw + 0.4f) + 1.8f) continue;
                    bool blocksOwnWk = false;
                    if (ownWkPts != null && ownWkPts.Count >= 2)
                    {
                        float wkGap = Mathf.Max(1.0f, ownWkHw + 0.35f) + 1.6f;
                        for (int wi = 0; wi < ownWkPts.Count - 1; wi++)
                        {
                            if (DistToSegment2D(mid, ownWkPts[wi], ownWkPts[wi + 1]) < wkGap)
                            {
                                blocksOwnWk = true;
                                break;
                            }
                        }
                    }
                    if (blocksOwnWk) continue;
                    if (IsOnDrivewayOrWalkway(mid, 0.55f, 0.35f)) continue;

                    bool isGateSeg = false;
                    if (!gatePlaced && gatePt.HasValue && Vector2.Distance(mid, gatePt.Value) < 2.4f)
                    {
                        isGateSeg = true;
                        gatePlaced = true;
                    }
                    string segFbx = isGateSeg ? matchingGateFbx : parcelFence;
                    string segName = isGateSeg ? $"ParcelGate_{id}" : $"ParcelFence_{id}";
                    if (trySpawnFenceSegment(parcelsNode, segName, mid, edgeDir, segFbx, true, parcelGroup))
                    {
                        placed++;
                    }
                }
            }

            // Mailbox beside walkway street-entrance segment (points[0] -> points[1], clear of sidewalks & driveways!)
            if (ownWkPts != null && ownWkPts.Count >= 2 && File.Exists(mailboxFbx))
            {
                Vector2 wStart = ownWkPts[0];
                Vector2 wNext = ownWkPts[1];
                Vector2 wDir = (wNext - wStart).normalized;
                Vector2 wRight = new Vector2(wDir.y, -wDir.x);
                Vector2 mbPt = wStart + wDir * 1.1f + wRight * (ownWkHw + 0.85f);
                if (!IsNearAnyRoad(mbPt, 3.0f) && !IsOnDrivewayOrWalkway(mbPt, 0.8f, 0.65f) && !IsInsidePavedPoly(mbPt))
                {
                    float mbYaw = Mathf.Atan2(-wDir.x, -wDir.y) * Mathf.Rad2Deg;
                    if (trySpawnGroundedProp(parcelsNode, "Mailbox", mbPt, mbYaw, mailboxFbx, PlacementCategory.StreetProp, false, false, 0.55f, 0.02f, 2.8f, parcelGroup))
                        placed++;
                }
            }

            // TrashBinEnclosure beside driveway (Check L: preserves Mat_PrecastConcrete_Box + Mat_TrashBox_DoorWood!)
            if (ownDw.HasValue && File.Exists(trashBoxFbx))
            {
                Vector2 dDir = (ownDw.Value.b - ownDw.Value.a).normalized;
                Vector2 dRight = new Vector2(dDir.y, -dDir.x);
                bool placedTrash = false;
                foreach (float distAlong in new[] { 4.4f, 5.8f, 3.6f })
                {
                    if (placedTrash) break;
                    foreach (float side in new[] { 1f, -1f })
                    {
                        Vector2 tbPt = ownDw.Value.a + dDir * distAlong + dRight * (side * (ownDw.Value.hw + 1.55f));
                        if (IsNearAnyRoad(tbPt, 2.75f) || IsOnDrivewayOrWalkway(tbPt, 1.15f, 1.0f) || IsInsidePavedPoly(tbPt)) continue;
                        float tbYaw = Mathf.Atan2(-dDir.x, -dDir.y) * Mathf.Rad2Deg;
                        if (trySpawnGroundedProp(parcelsNode, "TrashBox", tbPt, tbYaw, trashBoxFbx, PlacementCategory.StreetProp, false, false, 0.50f, 0.02f, 2.6f, parcelGroup))
                        {
                            placed++;
                            placedTrash = true;
                            break;
                        }
                    }
                }
            }

            // DrivewayCar aligned cleanly along the driveway (probabilistic per drivewayCarChance)
            if (ownDw.HasValue && rng.NextDouble() < drivewayCarChance)
            {
                float dLen = Vector2.Distance(ownDw.Value.a, ownDw.Value.b);
                if (dLen >= 7.0f)
                {
                    Vector2 dDir = (ownDw.Value.b - ownDw.Value.a) / dLen;
                    Vector2 carPt = Vector2.Lerp(ownDw.Value.a, ownDw.Value.b, 0.56f);
                    float carYaw = Mathf.Atan2(dDir.x, dDir.y) * Mathf.Rad2Deg + (rng.NextDouble() < 0.5 ? 0f : 180f) + (float)(rng.NextDouble() * 4.0 - 2.0);
                    string carFbx = vehicleModels[rng.Next(vehicleModels.Length)];
                    if (trySpawnVehicle(streetNode, "DrivewayCar", carPt, carYaw, carFbx, parcelGroup, false, -10f, 0.042f, true))
                        placed++;
                }
            }
        }
        return placed;
    }

    private static (string matKey, float uvScale) ResolveV4PavedZoneStyle(string pzId, string surface, string kind = null)
    {
        string id = pzId ?? string.Empty;
        if (string.Equals(kind, "plaza", StringComparison.OrdinalIgnoreCase) ||
            id.IndexOf("marktplatz", StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.IndexOf("kirchplatz", StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.IndexOf("forecourt", StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.IndexOf("apotheke", StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.IndexOf("arztpraxis", StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.IndexOf("garagenhof", StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.IndexOf("trafo", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return ("Mat_V4_Courtyard_InterlockPavers", 0.28f);
        }
        if (id.IndexOf("checkpoint_triage", StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.IndexOf("werkstatt_yard_sued", StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.IndexOf("werkstatt_hof_sued", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return ("Mat_V4_Yard_ConcreteIndustrial", 0.16f);
        }
        if (id.IndexOf("nahkauf_parking", StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.IndexOf("werkstatt_yard_nord", StringComparison.OrdinalIgnoreCase) >= 0 ||
            id.IndexOf("werkstatt_hof_nord", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return ("Mat_V4_Asphalt_Cracked", 0.18f);
        }
        if (string.Equals(surface, "cobble", StringComparison.OrdinalIgnoreCase))
            return ("Mat_V4_Courtyard_InterlockPavers", 0.28f);
        if (string.Equals(surface, "concrete", StringComparison.OrdinalIgnoreCase))
            return ("Mat_V4_Yard_ConcreteIndustrial", 0.16f);
        return ("Mat_V4_Asphalt_Cracked", 0.18f);
    }

    private static int BuildV4TerracesAndFurniture(
        Transform streetNode,
        Transform parcelsNode,
        Terrain terrain,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        List<(Vector2 a, Vector2 b, float halfWidth)> drivewayPaints,
        List<(Vector2 a, Vector2 b, float halfWidth, string matKey, float uvScale)> v4AccessDriveways,
        List<(Vector2 a, Vector2 b, float halfWidth)> walkwayPaints,
        List<Vector2[]> v4PavedPolygons,
        List<V4TerraceCandidate> candidates,
        WorldPlacementRegistry registry,
        Dictionary<string, Bounds> modelBoundsCache,
        Dictionary<string, Material> mats,
        List<Vector2[]> outTerracePolygons)
    {
        if (candidates == null || candidates.Count == 0) return 0;

        Material paverMat = mats.TryGetValue("Mat_V4_Courtyard_InterlockPavers", out Material pm4) ? pm4
            : (mats.TryGetValue("Mat_DrivewayPavers", out Material pm) ? pm : mats["Mat_Concrete"]);
        Material edgingMat = mats.TryGetValue("Mat_CurbGranite", out Material em) ? em : paverMat;

        var pv = new List<Vector3>(8192);
        var pu = new List<Vector2>(8192);
        var pt = new List<int>(24576);
        var ev = new List<Vector3>(4096);
        var eu = new List<Vector2>(4096);
        var et = new List<int>(12288);

        string picnicFbx = $"{V2ModelRoot}/Prop_PicnicTable.fbx";
        string benchFbx = $"{V2ModelRoot}/Prop_ParkBench.fbx";
        bool hasPicnic = File.Exists(picnicFbx);
        bool hasBench = File.Exists(benchFbx);
        int accepted = 0;
        int placedFurn = 0;

        bool IsPointBlockedForTerrace(Vector2 p, string ownerRootName)
        {
            // Keep clear of all roads + sidewalks (+0.35m)
            for (int ri = 0; ri < roads.Count; ri++)
            {
                var rd = roads[ri];
                float swW = rd.kind == "main_road" ? 2.68f : (rd.kind == "side_street" ? 2.08f : 0.25f);
                float lim = rd.width * 0.5f + swW + 0.35f;
                for (int si = 0; si < rd.pts.Count - 1; si++)
                {
                    if (DistToSegment2D(p, rd.pts[si], rd.pts[si + 1]) < lim) return true;
                }
            }
            if (drivewayPaints != null)
            {
                for (int i = 0; i < drivewayPaints.Count; i++)
                {
                    var dw = drivewayPaints[i];
                    if (DistToSegment2D(p, dw.a, dw.b) < dw.halfWidth + 0.25f) return true;
                }
            }
            if (v4AccessDriveways != null)
            {
                for (int i = 0; i < v4AccessDriveways.Count; i++)
                {
                    var ad = v4AccessDriveways[i];
                    if (DistToSegment2D(p, ad.a, ad.b) < ad.halfWidth + 0.25f) return true;
                }
            }
            if (walkwayPaints != null)
            {
                for (int i = 0; i < walkwayPaints.Count; i++)
                {
                    var wk = walkwayPaints[i];
                    if (DistToSegment2D(p, wk.a, wk.b) < wk.halfWidth + 0.25f) return true;
                }
            }
            if (v4PavedPolygons != null)
            {
                for (int i = 0; i < v4PavedPolygons.Count; i++)
                {
                    if (IsPointInPolygon2D(p, v4PavedPolygons[i])) return true;
                }
            }
            // Reject if inside another building's OBB
            var entries = registry.Entries;
            for (int ei = 0; ei < entries.Count; ei++)
            {
                var e = entries[ei];
                if (!WorldPlacementRegistry.IsBuilding(e.Category)) continue;
                if (string.Equals(e.Tag, ownerRootName, StringComparison.Ordinal)) continue;
                if (e.Bounds.ContainsPoint(p.x, p.y, margin: 0.25f)) return true;
            }
            return false;
        }

        void EmitEdgingBar(Vector2 a, Vector2 b, Vector2 outwardDir)
        {
            const float edgW = 0.10f;
            const float yTop = 0.056f;
            const float skirtDrop = 0.14f;
            int steps = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(a, b) / 0.85f));
            int baseV = ev.Count;
            float distAcc = 0f;
            for (int s = 0; s <= steps; s++)
            {
                float t = s / (float)steps;
                Vector2 pIn = Vector2.Lerp(a, b, t);
                Vector2 pOut = pIn + outwardDir * edgW;
                if (s > 0) distAcc += Vector2.Distance(Vector2.Lerp(a, b, (s - 1) / (float)steps), pIn);
                float yIn = terrain.SampleHeight(new Vector3(pIn.x, 0f, pIn.y));
                float yOut = terrain.SampleHeight(new Vector3(pOut.x, 0f, pOut.y));
                ev.Add(new Vector3(pIn.x, yIn - skirtDrop, pIn.y));
                ev.Add(new Vector3(pIn.x, yIn + yTop, pIn.y));
                ev.Add(new Vector3(pOut.x, yOut + yTop, pOut.y));
                ev.Add(new Vector3(pOut.x, yOut - skirtDrop, pOut.y));
                float u = distAcc * 0.5f;
                eu.Add(new Vector2(u, 0f));
                eu.Add(new Vector2(u, 0.35f));
                eu.Add(new Vector2(u, 0.70f));
                eu.Add(new Vector2(u, 1.0f));
            }
            for (int s = 0; s < steps; s++)
            {
                int i0 = baseV + s * 4;
                int i1 = baseV + (s + 1) * 4;
                et.Add(i0 + 0); et.Add(i1 + 0); et.Add(i1 + 1);
                et.Add(i0 + 0); et.Add(i1 + 1); et.Add(i0 + 1);
                et.Add(i0 + 1); et.Add(i1 + 1); et.Add(i1 + 2);
                et.Add(i0 + 1); et.Add(i1 + 2); et.Add(i0 + 2);
                et.Add(i0 + 2); et.Add(i1 + 2); et.Add(i1 + 3);
                et.Add(i0 + 2); et.Add(i1 + 3); et.Add(i0 + 3);
            }
        }

        const float uvScale = 0.28f;
        const float yOff = 0.036f;
        const float skirt = 0.14f;

        for (int ci = 0; ci < candidates.Count; ci++)
        {
            V4TerraceCandidate c = candidates[ci];
            Vector2 p0L = c.Quad[0];
            Vector2 p0R = c.Quad[1];
            Vector2 p1R = c.Quad[2];
            Vector2 p1L = c.Quad[3];

            if (IsPointBlockedForTerrace(c.Center, c.OwnerRootName) ||
                IsPointBlockedForTerrace(p0L, c.OwnerRootName) ||
                IsPointBlockedForTerrace(p0R, c.OwnerRootName) ||
                IsPointBlockedForTerrace(p1R, c.OwnerRootName) ||
                IsPointBlockedForTerrace(p1L, c.OwnerRootName) ||
                IsPointBlockedForTerrace(0.5f * (p0L + p0R), c.OwnerRootName) ||
                IsPointBlockedForTerrace(0.5f * (p1L + p1R), c.OwnerRootName) ||
                IsPointBlockedForTerrace(0.5f * (p0L + p1L), c.OwnerRootName) ||
                IsPointBlockedForTerrace(0.5f * (p0R + p1R), c.OwnerRootName))
            {
                continue;
            }

            // Ensure no overlap with previously accepted terrace
            bool overlapsPrev = false;
            if (outTerracePolygons != null)
            {
                for (int pi = 0; pi < outTerracePolygons.Count; pi++)
                {
                    if (IsPointInPolygon2D(c.Center, outTerracePolygons[pi])) { overlapsPrev = true; break; }
                }
            }
            if (overlapsPrev) continue;

            // Ensure consistent upward winding (+Y normal)
            Vector3 w0L = new Vector3(p0L.x, 0f, p0L.y);
            Vector3 w0R = new Vector3(p0R.x, 0f, p0R.y);
            Vector3 w1L = new Vector3(p1L.x, 0f, p1L.y);
            bool flipWinding = Vector3.Cross(w1L - w0L, w0R - w0L).y < 0f;

            int nx = Mathf.Max(4, Mathf.CeilToInt(c.Width / 0.80f));
            int nz = Mathf.Max(4, Mathf.CeilToInt(c.Depth / 0.80f));
            int baseV = pv.Count;
            float zStagger = (accepted % 4) * 0.001f;
            for (int iz = 0; iz <= nz; iz++)
            {
                float vz = iz / (float)nz;
                Vector2 rowL = Vector2.Lerp(p0L, p1L, vz);
                Vector2 rowR = Vector2.Lerp(p0R, p1R, vz);
                for (int ix = 0; ix <= nx; ix++)
                {
                    float ux = ix / (float)nx;
                    Vector2 p = Vector2.Lerp(rowL, rowR, ux);
                    float y = terrain.SampleHeight(new Vector3(p.x, 0f, p.y)) + yOff + zStagger;
                    pv.Add(new Vector3(p.x, y, p.y));
                    pu.Add(p * uvScale);
                }
            }
            int stride = nx + 1;
            for (int iz = 0; iz < nz; iz++)
            {
                for (int ix = 0; ix < nx; ix++)
                {
                    int i00 = baseV + iz * stride + ix;
                    int i10 = i00 + 1;
                    int i01 = i00 + stride;
                    int i11 = i01 + 1;
                    if (flipWinding)
                    {
                        pt.Add(i00); pt.Add(i11); pt.Add(i01);
                        pt.Add(i00); pt.Add(i10); pt.Add(i11);
                    }
                    else
                    {
                        pt.Add(i00); pt.Add(i01); pt.Add(i11);
                        pt.Add(i00); pt.Add(i11); pt.Add(i10);
                    }
                }
            }

            // Perimeter skirts on the 3 open edges so sloped yards show solid granite-edged slabs
            void EmitSlabSkirt(Vector2 sa, Vector2 sb)
            {
                int bIdx = pv.Count;
                float ya = terrain.SampleHeight(new Vector3(sa.x, 0f, sa.y));
                float yb = terrain.SampleHeight(new Vector3(sb.x, 0f, sb.y));
                pv.Add(new Vector3(sa.x, ya - skirt, sa.y)); pu.Add(sa * uvScale);
                pv.Add(new Vector3(sa.x, ya + yOff + zStagger, sa.y)); pu.Add(sa * uvScale);
                pv.Add(new Vector3(sb.x, yb + yOff + zStagger, sb.y)); pu.Add(sb * uvScale);
                pv.Add(new Vector3(sb.x, yb - skirt, sb.y)); pu.Add(sb * uvScale);
                pt.Add(bIdx); pt.Add(bIdx + 1); pt.Add(bIdx + 2);
                pt.Add(bIdx); pt.Add(bIdx + 2); pt.Add(bIdx + 3);
            }
            EmitSlabSkirt(p0L, p1L);
            EmitSlabSkirt(p1L, p1R);
            EmitSlabSkirt(p1R, p0R);

            // Crisp granite curb edging along the 3 open edges (left, outward far edge, right)
            Vector2 sideRDir = (p0R - p0L).normalized;
            EmitEdgingBar(p0L, p1L, -sideRDir);
            EmitEdgingBar(p1L, p1R, c.OutDir);
            EmitEdgingBar(p1R, p0R, sideRDir);

            // Register against GroundCover_3D (with tiny +0.14m expansion so grass stays outside edging!)
            Vector2 ex0L = p0L - sideRDir * 0.14f;
            Vector2 ex0R = p0R + sideRDir * 0.14f;
            Vector2 ex1R = p1R + sideRDir * 0.14f + c.OutDir * 0.14f;
            Vector2 ex1L = p1L - sideRDir * 0.14f + c.OutDir * 0.14f;
            outTerracePolygons?.Add(new[] { ex0L, ex0R, ex1R, ex1L });
            accepted++;

            // ~65% of terraces get a grounded PicnicTable or ParkBench under ParcelsAndGardens!
            var tRng = new System.Random(c.Seed ^ 0x7E44ACE);
            if (tRng.NextDouble() < 0.65 && (hasPicnic || hasBench))
            {
                bool usePicnic = hasPicnic && (!hasBench || tRng.NextDouble() < 0.60);
                string fbx = usePicnic ? picnicFbx : benchFbx;
                Bounds lb = GetModelLocalBounds(fbx, modelBoundsCache);
                float alignLongYaw = lb.size.x > lb.size.z ? 0f : 90f;
                float halfDepth = Mathf.Min(lb.extents.x, lb.extents.z);
                float tanOff = usePicnic ? 0f : (float)(tRng.NextDouble() * 0.45 - 0.225);
                float[] tryOutOffs =
                {
                    Mathf.Clamp(Mathf.Max(usePicnic ? 2.25f : 2.35f, 1.45f + halfDepth), 1.75f, c.Depth - halfDepth - 0.08f),
                    Mathf.Clamp(c.Depth - halfDepth - 0.05f, 1.85f, c.Depth + 0.10f),
                };
                for (int oi = 0; oi < tryOutOffs.Length; oi++)
                {
                    Vector2 fPos = c.DoorPos + c.OutDir * tryOutOffs[oi] + c.Tangent * tanOff;
                    float fYaw = c.YawDeg + alignLongYaw + (float)(tRng.NextDouble() * 6.0 - 3.0);

                    Quaternion flatRot = Quaternion.Euler(0f, fYaw, 0f);
                    WorldObb2D obb = ComputeCandidateObb(new Vector3(fPos.x, 0f, fPos.y), flatRot, Vector3.one, lb);
                    if (!registry.CanPlace(in obb, PlacementCategory.StreetProp)) continue;

                    SampleObbCornerHeights(terrain, in obb, out float minH, out float maxH, out float avgH);
                    if (maxH - minH > 0.45f) continue;

                    float cy = terrain.SampleHeight(new Vector3(fPos.x, 0f, fPos.y));
                    float sy = Mathf.Min(cy, avgH) + yOff - 0.015f;
                    Quaternion finalRot = AlignObbToFourCornerTerrain(terrain, in obb, fYaw, 14f);
                    string fName = $"TerraceFurniture_{accepted}_{placedFurn}";
                    GameObject go = SpawnModule(fbx, fName, parcelsNode, new Vector3(fPos.x, sy, fPos.y), finalRot, mats, addCollider: true);
                    MarkStaticModule(go);
                    registry.Register(fName, in obb, PlacementCategory.StreetProp);
                    placedFurn++;
                    break;
                }
            }
        }

        string sceneName = EditorSceneManager.GetActiveScene().name;
        int created = 0;
        GameObject AttachTerraceMesh(string goName, string suffix, List<Vector3> verts, List<Vector2> uvs, List<int> tris, Material mat, bool addCol, bool castShadows)
        {
            if (verts.Count == 0 || tris.Count == 0) return null;
            Mesh mesh = new Mesh { name = goName };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            string meshPath = $"{MatRoot}/Mesh_{suffix}_{sceneName}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);
            var go = new GameObject(goName);
            go.transform.SetParent(streetNode, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
            if (addCol)
            {
                MeshCollider mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
            }
            MarkStaticModule(go);
            created++;
            return go;
        }

        AttachTerraceMesh("Terraces_Pavers_3D", "TerracesPavers3D", pv, pu, pt, paverMat, addCol: true, castShadows: false);
        AttachTerraceMesh("Terraces_Edging_3D", "TerracesEdging3D", ev, eu, et, edgingMat, addCol: false, castShadows: true);
        return created + placedFurn;
    }

    private static int PopulateV4StorytellingVignettes(
        Transform vigNode,
        Transform streetNode,
        Dictionary<string, object> world,
        Terrain terrain,
        Dictionary<string, Material> mats,
        int seed,
        WorldPlacementRegistry registry,
        Dictionary<string, Bounds> modelBoundsCache,
        List<Light> outStreetLights,
        int lampLightBudget,
        string lampFbxPath,
        Vector3 localLampArmDir,
        float localLampArmYawDeg,
        List<Dictionary<string, object>> pavedZonesJson,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        SectorFeaturesData sectorFeatures = null)
    {
        int placed = 0;
        var rng = new System.Random(seed ^ 0x57071E);

        // Build fast lookup of pavedZone polygons and access driveways for strict containment & open entrances
        var pzPolysById = new Dictionary<string, Vector2[]>(StringComparer.OrdinalIgnoreCase);
        var pzAccessById = new Dictionary<string, List<(Vector2 a, Vector2 b, float hw)>>(StringComparer.OrdinalIgnoreCase);
        if (pavedZonesJson != null)
        {
            foreach (var pz in pavedZonesJson)
            {
                string id = Str(pz["id"]);
                if (pz.TryGetValue("polygon", out object po) && po is List<object> pList && pList.Count >= 3)
                {
                    var poly = new Vector2[pList.Count];
                    for (int i = 0; i < pList.Count; i++)
                    {
                        var p = (List<object>)pList[i];
                        poly[i] = new Vector2(Num(p[0]), Num(p[1]));
                    }
                    pzPolysById[id] = poly;
                }
                if (pz.TryGetValue("accessDriveways", out object ado) && ado is List<object> aList)
                {
                    var segs = new List<(Vector2 a, Vector2 b, float hw)>(aList.Count);
                    foreach (object axo in aList)
                    {
                        var ax = (Dictionary<string, object>)axo;
                        var s = (List<object>)ax["start"];
                        var e = (List<object>)ax["end"];
                        float hw = ax.TryGetValue("widthMeters", out object wO) ? Num(wO) * 0.5f : 3.2f;
                        segs.Add((new Vector2(Num(s[0]), Num(s[1])), new Vector2(Num(e[0]), Num(e[1])), hw));
                    }
                    pzAccessById[id] = segs;
                }
            }
        }

        void ApplyV4VehicleMaterial(GameObject go, string fbxPath)
        {
            bool isRtw = fbxPath.IndexOf("AmbulanceRTW", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isPol = fbxPath.IndexOf("PoliceTransporter", StringComparison.OrdinalIgnoreCase) >= 0;
            bool isVeh = fbxPath.IndexOf("Prop_Veh_", StringComparison.OrdinalIgnoreCase) >= 0;
            if (isRtw && mats.TryGetValue("Mat_CarBodyRTW_V4", out Material rtwMat))
            {
                ReplaceWallOuterMaterial(go, "Mat_CarBodyWhite", rtwMat);
                ReplaceWallOuterMaterial(go, "Mat_CarBodyRescueRed", rtwMat);
            }
            else if (isPol && mats.TryGetValue("Mat_CarBodyPolice_V4", out Material polMat))
            {
                ReplaceWallOuterMaterial(go, "Mat_CarBodySilver", polMat);
                ReplaceWallOuterMaterial(go, "Mat_CarBodyPoliceBlue", polMat);
            }
            else if (isVeh)
            {
                string[] pool = { "Mat_CarBody_V4_Silver", "Mat_CarBody_V4_SlateBlue", "Mat_CarBody_V4_Charcoal", "Mat_CarBody_V4_White", "Mat_CarBody_V4_Olive", "Mat_CarBody_V4_Burgundy" };
                string pName = pool[rng.Next(pool.Length)];
                if (mats.TryGetValue(pName, out Material pm)) ReplaceWallOuterMaterial(go, "Slot_CarPaint", pm);
            }
        }

        // Build fast lookup of exfil clear zones so Sector-02 pavedZone props never block extraction points
        var exfilClearZones = new List<(Vector2 pos, float r)>();
        if (world.TryGetValue("exfils", out object vigExObj) && vigExObj is List<object> vigExList)
        {
            foreach (object eo in vigExList)
            {
                var ex = (Dictionary<string, object>)eo;
                var ep = (List<object>)ex["position"];
                float er = ex.TryGetValue("radiusMeters", out object erO) && erO != null ? Num(erO) : 4.2f;
                exfilClearZones.Add((new Vector2(Num(ep[0]), Num(ep[1])), er));
            }
        }

        bool IsObbClearOfAllRoadsAndExfils(in WorldObb2D obb, float extraPad = 0f)
        {
            if (roads != null)
            {
                for (int ri = 0; ri < roads.Count; ri++)
                {
                    var rd = roads[ri];
                    float sw = rd.kind == "main_road" ? 2.8f : (rd.kind == "side_street" ? 2.2f : 0.8f);
                    float lim = rd.width * 0.5f + sw + extraPad;
                    for (int si = 0; si < rd.pts.Count - 1; si++)
                    {
                        if (DistToSegment2D(new Vector2(obb.CenterX, obb.CenterZ), rd.pts[si], rd.pts[si + 1]) < lim)
                            return false;
                        for (int ci = 0; ci < 4; ci++)
                        {
                            obb.GetCorner(ci, out float cx, out float cz);
                            if (DistToSegment2D(new Vector2(cx, cz), rd.pts[si], rd.pts[si + 1]) < lim)
                                return false;
                        }
                    }
                }
            }
            for (int ei = 0; ei < exfilClearZones.Count; ei++)
            {
                if (obb.DistanceToPoint(exfilClearZones[ei].pos.x, exfilClearZones[ei].pos.y) < exfilClearZones[ei].r + 4.0f)
                    return false;
            }
            if (IsPointInsideHelipad(new Vector2(obb.CenterX, obb.CenterZ), sectorFeatures, 1.0f))
                return false;
            for (int ci = 0; ci < 4; ci++)
            {
                obb.GetCorner(ci, out float cx, out float cz);
                if (IsPointInsideHelipad(new Vector2(cx, cz), sectorFeatures, 1.0f))
                    return false;
            }
            return true;
        }

        GameObject TryPlaceVigItem(
            Transform parent,
            string name,
            string fbxPath,
            Vector2 pos2,
            float yawDeg,
            bool addCollider,
            bool checkAndRegisterObb = true,
            PlacementCategory cat = PlacementCategory.StructureProp,
            float elevOffset = 0.032f,
            Vector2[] requireInsidePoly = null,
            List<(Vector2 a, Vector2 b, float hw)> avoidDriveways = null,
            float maxSlopeDelta = 0.65f,
            bool allowFlatTireTilt = false,
            bool avoidAllRoads = false)
        {
            if (!File.Exists(fbxPath)) return null;
            Bounds lb = GetModelLocalBounds(fbxPath, modelBoundsCache);
            float finalYaw = cat == PlacementCategory.Vehicle ? (yawDeg + GetVehicleYawCorrection(lb)) : yawDeg;
            Quaternion flatRot = Quaternion.Euler(0f, finalYaw, 0f);
            WorldObb2D obb = ComputeCandidateObb(new Vector3(pos2.x, 0f, pos2.y), flatRot, Vector3.one, lb);

            if (requireInsidePoly != null)
            {
                if (!IsPointInPolygon2D(pos2, requireInsidePoly)) return null;
                for (int ci = 0; ci < 4; ci++)
                {
                    obb.GetCorner(ci, out float cx, out float cz);
                    if (!IsPointInPolygon2D(new Vector2(cx, cz), requireInsidePoly)) return null;
                }
            }
            if (avoidAllRoads && !IsObbClearOfAllRoadsAndExfils(in obb))
            {
                return null;
            }
            if (avoidDriveways != null)
            {
                for (int di = 0; di < avoidDriveways.Count; di++)
                {
                    var ad = avoidDriveways[di];
                    if (DistToSegment2D(pos2, ad.a, ad.b) < ad.hw + 0.45f) return null;
                    for (int ci = 0; ci < 4; ci++)
                    {
                        obb.GetCorner(ci, out float cx, out float cz);
                        if (DistToSegment2D(new Vector2(cx, cz), ad.a, ad.b) < ad.hw + 0.15f) return null;
                    }
                }
            }
            if (checkAndRegisterObb && !registry.CanPlace(in obb, cat)) return null;

            SampleObbCornerHeights(terrain, in obb, out float minH, out float maxH, out float avgH);
            if (checkAndRegisterObb && (maxH - minH > maxSlopeDelta)) return null;

            float centerH = terrain.SampleHeight(new Vector3(pos2.x, 0f, pos2.y));
            Quaternion rot = flatRot;
            float y;
            if (cat == PlacementCategory.Vehicle)
            {
                rot = AlignObbToFourCornerTerrain(terrain, in obb, finalYaw, 14f);
                if (allowFlatTireTilt &&
                    fbxPath.IndexOf("AmbulanceRTW", StringComparison.OrdinalIgnoreCase) < 0 &&
                    fbxPath.IndexOf("PoliceTransporter", StringComparison.OrdinalIgnoreCase) < 0 &&
                    rng.NextDouble() < 0.22)
                {
                    float rollSign = rng.NextDouble() < 0.5 ? -1f : 1f;
                    rot = rot * Quaternion.Euler(0.6f, 0f, rollSign * (2.2f + (float)(rng.NextDouble() * 1.0)));
                }
                y = Mathf.Min(centerH, avgH) + elevOffset;
            }
            else if (checkAndRegisterObb && (cat == PlacementCategory.Container || cat == PlacementCategory.StructureProp))
            {
                rot = AlignObbToFourCornerTerrain(terrain, in obb, finalYaw, 12f);
                y = Mathf.Min(centerH, avgH) + elevOffset;
            }
            else
            {
                y = centerH + elevOffset;
            }

            GameObject go = SpawnModule(fbxPath, name, parent, new Vector3(pos2.x, y, pos2.y), rot, mats, addCollider: addCollider);
            ApplyV4VehicleMaterial(go, fbxPath);
            if (cat == PlacementCategory.Vehicle || fbxPath.IndexOf("Prop_Veh_", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ZseRenderingLayers.ApplyRendererLayerMask(go.transform, ZseRenderingLayers.VehicleMask);
            }
            MarkStaticModule(go);
            if (checkAndRegisterObb)
            {
                registry.Register(name, in obb, cat);
            }
            placed++;
            return go;
        }

        GameObject TryPlaceVigItemWithNudge(
            Transform parent,
            string name,
            string fbxPath,
            Vector2 pos2,
            float yawDeg,
            bool addCollider,
            PlacementCategory cat,
            float elevOffset = 0.032f,
            Vector2[] requireInsidePoly = null,
            List<(Vector2 a, Vector2 b, float hw)> avoidDriveways = null,
            float maxSlopeDelta = 0.65f,
            bool allowFlatTireTilt = false,
            bool avoidAllRoads = false)
        {
            Vector2[] offsets =
            {
                Vector2.zero,
                new Vector2(1.4f, 0f), new Vector2(-1.4f, 0f),
                new Vector2(0f, 1.4f), new Vector2(0f, -1.4f),
                new Vector2(2.4f, 1.6f), new Vector2(-2.4f, -1.6f),
                new Vector2(2.4f, -1.6f), new Vector2(-2.4f, 1.6f),
            };
            foreach (Vector2 off in offsets)
            {
                GameObject go = TryPlaceVigItem(parent, name, fbxPath, pos2 + off, yawDeg, addCollider, true, cat, elevOffset, requireInsidePoly, avoidDriveways, maxSlopeDelta, allowFlatTireTilt, avoidAllRoads);
                if (go != null) return go;
            }
            return null;
        }

        // Exact v4 vehicle & prop library paths
        string vHatch = $"{V3VehicleRoot}/Prop_Veh_Hatchback_V3.fbx";
        string vHatchAjar = $"{V3VehicleRoot}/Prop_Veh_Hatchback_V3_Ajar.fbx";
        string vSedan = $"{V3VehicleRoot}/Prop_Veh_Sedan_V3.fbx";
        string vKombi = $"{V3VehicleRoot}/Prop_Veh_Kombi_V3.fbx";
        string vSuv = $"{V3VehicleRoot}/Prop_Veh_SUV_V3.fbx";
        string vVan = $"{V3VehicleRoot}/Prop_Veh_DeliveryVan_V3.fbx";
        string vVanOpen = $"{V3VehicleRoot}/Prop_Veh_DeliveryVan_Open_V4.fbx";
        string vRtw = $"{V3VehicleRoot}/Prop_Veh_AmbulanceRTW_V3.fbx";
        string vPolice = $"{V3VehicleRoot}/Prop_Veh_PoliceTransporter_V4.fbx";
        string vWreck = $"{V3VehicleRoot}/Prop_Veh_WreckedCar_V4.fbx";

        string pCart = $"{V3StreetRoot}/Prop_ShoppingCart_V4.fbx";
        string pDumpster = $"{V3StreetRoot}/Prop_Dumpster_V4.fbx";
        string pChainlink = $"{V3StreetRoot}/Prop_ChainlinkFence_4m_V4.fbx";
        string pFlood = $"{V3StreetRoot}/Prop_FloodlightTower_V4.fbx";
        string pGen = $"{V3StreetRoot}/Prop_Generator_V4.fbx";
        string pTriage = $"{V3StreetRoot}/Prop_TriageTent_V4.fbx";
        string pStretcher = $"{V3StreetRoot}/Prop_MedicalStretcher_V4.fbx";
        string pDrums = $"{V3StreetRoot}/Prop_OilDrumCluster_V4.fbx";
        string pTires = $"{V3StreetRoot}/Prop_TireStack_V4.fbx";
        string pLuggage = $"{V3StreetRoot}/Prop_EvacLuggage_V4.fbx";
        string pCampTent = $"{V3StreetRoot}/Prop_CampTent_V4.fbx";
        string pWarn = $"{V3StreetRoot}/Prop_WarningBarrier_V3.fbx";
        string pBike = $"{V3StreetRoot}/Prop_BikeRack_V3.fbx";
        string pTrash = $"{V3StreetRoot}/Prop_TrashBinEnclosure_V3.fbx";
        string pBollard = $"{V2ModelRoot}/Prop_Bollard_DE.fbx";
        string pJersey = $"{EnvModelRoot}/Prop_JerseyBarrier.fbx";
        string pSandbag = $"{EnvModelRoot}/Prop_SandbagCluster.fbx";
        string pContainer = $"{V2ModelRoot}/Prop_ShippingContainer_6m.fbx";
        string pPallet = $"{PropRoot}/Prop_PalletStack_V3.fbx";
        string pBoxes = $"{PropRoot}/Prop_CardboardBoxes_V3.fbx";
        string pWoodpile = $"{V2ModelRoot}/Prop_Woodpile.fbx";
        string pBench = $"{V2ModelRoot}/Prop_ParkBench.fbx";
        string pPicnic = $"{V2ModelRoot}/Prop_PicnicTable.fbx";
        string pGlass = $"{PropRoot}/Prop_Clutter_DebrisGlass_V4.fbx";
        string pTreeBirch = $"{V2ModelRoot}/Prop_Tree_Birch_V2.fbx";
        string pBushAutumn = $"{V2ModelRoot}/Prop_Bush_AutumnCluster.fbx";
        string pBrunnen = $"{LandmarkRoot}/Landmark_Marktbrunnen.fbx";
        string pStall = $"{LandmarkRoot}/Landmark_MarketStall.fbx";
        string pStallGoods = $"{LandmarkRoot}/Landmark_MarketStall_Goods.fbx";
        string pPipeRack = $"{LandmarkRoot}/Landmark_S03_PipeRack_8m.fbx";

        void SpawnLotLamp(Transform parent, string name, Vector2 lp, Vector2 lookTarget, int idxForBudget, bool registerObb = true, bool checkRoads = false)
        {
            if (!File.Exists(lampFbxPath)) return;
            if (registerObb)
            {
                WorldObb2D lampObb = WorldObb2D.FromCenterExtentsYaw(lp.x, lp.y, 0.32f, 0.32f, 0f);
                if (checkRoads && !IsObbClearOfAllRoadsAndExfils(in lampObb)) return;
                if (!registry.CanPlace(in lampObb, PlacementCategory.StreetProp)) return;
                registry.Register(name, in lampObb, PlacementCategory.StreetProp);
            }
            float ly = terrain.SampleHeight(new Vector3(lp.x, 0f, lp.y)) + 0.032f;
            Vector2 toMid = (lookTarget - lp);
            float yaw = toMid.sqrMagnitude > 0.01f ? Mathf.Atan2(toMid.x, toMid.y) * Mathf.Rad2Deg : 0f;
            GameObject lGo = SpawnModule(lampFbxPath, name, parent, new Vector3(lp.x, ly, lp.y), Quaternion.Euler(0f, yaw - localLampArmYawDeg, 0f), mats, addCollider: false);
            MarkStaticModule(lGo);
            placed++;
            if (idxForBudget >= 0 && outStreetLights.Count < lampLightBudget)
            {
                var spGo = new GameObject($"StreetSpot_LotV4_{idxForBudget}");
                spGo.transform.SetParent(lGo.transform, false);
                spGo.transform.localPosition = localLampArmDir * 1.58f + Vector3.up * 6.00f;
                spGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Light sl = spGo.AddComponent<Light>();
                sl.type = LightType.Spot;
                sl.color = ZseArtPalette.StreetLampWarm;
                sl.intensity = 15f;
                sl.range = 18f;
                sl.spotAngle = 90f;
                sl.shadows = LightShadows.None;
                outStreetLights.Add(sl);
            }
        }

        // Bordered granite planter island with soil bed + Birch tree (or Autumn bush when close to buildings!)
        Material curbMat = mats.TryGetValue("Mat_CurbGranite", out Material cmI) ? cmI : mats["Mat_Concrete"];
        Material soilMat = mats.TryGetValue("Mat_SoilDark", out Material smI) ? smI : curbMat;
        void SpawnPlanterIsland(Transform parent, string name, Vector2 center, Vector2 size, Vector2[] requirePoly, List<(Vector2 a, Vector2 b, float hw)> avoidDw, bool preferTree = true, bool checkRoads = false)
        {
            float hx = size.x * 0.5f;
            float hz = size.y * 0.5f;
            WorldObb2D islObb = WorldObb2D.FromAxisAligned(center.x, center.y, hx, hz);
            if (requirePoly != null)
            {
                for (int ci = 0; ci < 4; ci++)
                {
                    islObb.GetCorner(ci, out float cx, out float cz);
                    if (!IsPointInPolygon2D(new Vector2(cx, cz), requirePoly)) return;
                }
            }
            if (checkRoads && !IsObbClearOfAllRoadsAndExfils(in islObb)) return;
            if (avoidDw != null)
            {
                for (int di = 0; di < avoidDw.Count; di++)
                {
                    if (DistToSegment2D(center, avoidDw[di].a, avoidDw[di].b) < avoidDw[di].hw + Mathf.Max(hx, hz) + 0.6f) return;
                }
            }
            if (!registry.CanPlace(in islObb, PlacementCategory.StructureProp)) return;

            float baseY = terrain.SampleHeight(new Vector3(center.x, 0f, center.y)) + 0.034f;
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = new Vector3(center.x, baseY, center.y);

            const float rimW = 0.18f;
            const float rimH = 0.28f; // spans -0.14..+0.14 around terrainY+0.034
            void AddRim(string rName, Vector3 localPos, Vector3 scale, Material m, bool col)
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = rName;
                cube.transform.SetParent(root.transform, false);
                cube.transform.localPosition = localPos;
                cube.transform.localScale = scale;
                cube.GetComponent<MeshRenderer>().sharedMaterial = m;
                if (!col) UnityEngine.Object.DestroyImmediate(cube.GetComponent<Collider>());
                MarkStaticModule(cube);
            }
            AddRim("Curb_N", new Vector3(0f, 0.02f, hz - rimW * 0.5f), new Vector3(size.x, rimH, rimW), curbMat, true);
            AddRim("Curb_S", new Vector3(0f, 0.02f, -hz + rimW * 0.5f), new Vector3(size.x, rimH, rimW), curbMat, true);
            AddRim("Curb_E", new Vector3(hx - rimW * 0.5f, 0.02f, 0f), new Vector3(rimW, rimH, size.y - rimW * 2f), curbMat, true);
            AddRim("Curb_W", new Vector3(-hx + rimW * 0.5f, 0.02f, 0f), new Vector3(rimW, rimH, size.y - rimW * 2f), curbMat, true);
            AddRim("SoilBed", new Vector3(0f, 0.055f, 0f), new Vector3(size.x - rimW * 2f, 0.14f, size.y - rimW * 2f), soilMat, false);

            registry.Register(name, in islObb, PlacementCategory.StructureProp);

            bool nearBuilding = false;
            var regEntries = registry.Entries;
            for (int ei = 0; ei < regEntries.Count; ei++)
            {
                if (!WorldPlacementRegistry.IsBuilding(regEntries[ei].Category)) continue;
                if (regEntries[ei].Bounds.DistanceToPoint(center.x, center.y) < 4.5f) { nearBuilding = true; break; }
            }
            string plantFbx = (preferTree && !nearBuilding && File.Exists(pTreeBirch)) ? pTreeBirch : pBushAutumn;
            if (File.Exists(plantFbx))
            {
                GameObject pl = SpawnModule(plantFbx, $"IslandPlant_{name}", root.transform, new Vector3(0f, 0.11f, 0f), Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f), mats, addCollider: false);
                float sc = (plantFbx == pTreeBirch) ? (0.82f + (float)(rng.NextDouble() * 0.16)) : 0.92f;
                pl.transform.localScale = Vector3.one * sc;
                MarkStaticModule(pl);
            }
            placed++;
        }

        // Helper: find exact road centerline & yaw for evac_traffic_jam so all 6-7 staggered cars stay strictly between curbs!
        (Vector2 pt, float yawDeg) SnapToNearestRoadCenter(Vector2 rawCenter, float fallbackYaw)
        {
            if (roads == null || roads.Count == 0) return (rawCenter, fallbackYaw);
            float bestD = float.MaxValue;
            Vector2 bestPt = rawCenter;
            float bestYaw = fallbackYaw;
            foreach (var rd in roads)
            {
                if (rd.kind != "main_road" && rd.kind != "side_street") continue;
                for (int i = 0; i < rd.pts.Count - 1; i++)
                {
                    Vector2 a = rd.pts[i];
                    Vector2 b = rd.pts[i + 1];
                    Vector2 ab = b - a;
                    float l2 = ab.sqrMagnitude;
                    if (l2 < 1e-4f) continue;
                    float t = Mathf.Clamp01(Vector2.Dot(rawCenter - a, ab) / l2);
                    Vector2 proj = a + ab * t;
                    float d = Vector2.Distance(rawCenter, proj);
                    if (d < bestD)
                    {
                        bestD = d;
                        bestPt = proj;
                        bestYaw = Mathf.Atan2(ab.x, ab.y) * Mathf.Rad2Deg;
                    }
                }
            }
            return (bestD <= 6.0f) ? (bestPt, bestYaw) : (rawCenter, fallbackYaw);
        }

        // Track which vignette groups belong to yards populated by PopulateV4CourtyardAndParkingDetails
        var yardVigGroups = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);

        if (world.TryGetValue("storytellingVignettes", out object vigObj) && vigObj is List<object> vigList)
        {
            foreach (object vo in vigList)
            {
                var v = (Dictionary<string, object>)vo;
                string vId = Str(v["id"]);
                string cat = Str(v["category"]);
                var cArr = (List<object>)v["center"];
                Vector2 center = new Vector2(Num(cArr[0]), Num(cArr[1]));
                float rotY = v.TryGetValue("rotationY", out object rObj) && rObj != null ? Num(rObj) : 0f;
                if (cat == "evac_traffic_jam")
                {
                    (center, rotY) = SnapToNearestRoadCenter(center, rotY);
                }
                Quaternion vRot = Quaternion.Euler(0f, rotY, 0f);
                Vector2 ToWorld(float lx, float lz)
                {
                    Vector3 w = vRot * new Vector3(lx, 0f, lz);
                    return new Vector2(center.x + w.x, center.y + w.z);
                }

                Transform vGroup = CreateChild(vigNode, $"Vig_{vId}").transform;

                if (cat == "evac_traffic_jam")
                {
                    // Dense 2-lane abandoned evacuation jam (7 vehicles per jam, >= 1.05m OBB spacing, road-aligned!)
                    (float lx, float lz, float yawOff, string fbx, string suffix)[] jamCars =
                    {
                        (-2.05f, -13.2f,  7f, vSedan,      "0"),
                        ( 2.00f,  -9.6f, -9f, vHatchAjar,  "Ajar"),
                        (-1.95f,  -5.8f, -5f, vKombi,      "2"),
                        ( 2.05f,  -2.0f,  8f, vSuv,        "3"),
                        (-2.00f,   1.8f,  6f, vVanOpen,    "VanOpen"),
                        ( 1.95f,   5.6f, -10f, vWreck,     "Wreck"),
                        (-1.90f,   9.4f,  4f, vHatch,      "6"),
                    };
                    for (int ji = 0; ji < jamCars.Length; ji++)
                    {
                        var jc = jamCars[ji];
                        string carName = (jc.suffix == "Ajar" || jc.suffix == "VanOpen" || jc.suffix == "Wreck")
                            ? $"VignetteVeh_{vId}_{jc.suffix}"
                            : $"LotVehicle_{vId}_{jc.suffix}";
                        TryPlaceVigItem(vGroup, carName, jc.fbx, ToWorld(jc.lx, jc.lz), rotY + jc.yawOff, true, true, PlacementCategory.Vehicle, 0.036f, allowFlatTireTilt: true);
                    }
                    // Storytelling evacuation chaos: luggage, cardboard boxes, warning barriers & shattered glass
                    TryPlaceVigItemWithNudge(vGroup, $"VignetteProp_{vId}_Lug1", pLuggage, ToWorld(0.1f, -11.2f), rotY + 25f, false, PlacementCategory.StreetProp, 0.036f);
                    TryPlaceVigItemWithNudge(vGroup, $"VignetteProp_{vId}_Lug2", pLuggage, ToWorld(-0.2f, -3.9f), rotY - 40f, false, PlacementCategory.StreetProp, 0.036f);
                    TryPlaceVigItemWithNudge(vGroup, $"VignetteProp_{vId}_Lug3", pLuggage, ToWorld(0.2f, 3.8f), rotY + 12f, false, PlacementCategory.StreetProp, 0.036f);
                    TryPlaceVigItemWithNudge(vGroup, $"VignetteProp_{vId}_Lug4", pLuggage, ToWorld(-0.1f, 7.6f), rotY - 68f, false, PlacementCategory.StreetProp, 0.036f);
                    TryPlaceVigItemWithNudge(vGroup, $"VignetteProp_{vId}_Lug5", pLuggage, ToWorld(0.3f, 11.4f), rotY + 48f, false, PlacementCategory.StreetProp, 0.036f);
                    TryPlaceVigItemWithNudge(vGroup, $"VignetteProp_{vId}_Box1", pBoxes, ToWorld(0.0f, -7.8f), rotY + 18f, false, PlacementCategory.StreetProp, 0.036f);
                    TryPlaceVigItemWithNudge(vGroup, $"VignetteProp_{vId}_Box2", pBoxes, ToWorld(0.2f, 0.0f), rotY - 22f, false, PlacementCategory.StreetProp, 0.036f);
                    TryPlaceVigItemWithNudge(vGroup, $"VignetteProp_{vId}_Box3", pBoxes, ToWorld(0.0f, 13.0f), rotY + 80f, false, PlacementCategory.StreetProp, 0.036f);
                    TryPlaceVigItemWithNudge(vGroup, $"VignetteProp_{vId}_Warn1", pWarn, ToWorld(3.2f, -14.8f), rotY + 88f, false, PlacementCategory.StreetProp, 0.036f);
                    TryPlaceVigItemWithNudge(vGroup, $"VignetteProp_{vId}_Warn2", pWarn, ToWorld(-3.2f, 13.8f), rotY + 94f, false, PlacementCategory.StreetProp, 0.036f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Glass1", pGlass, ToWorld(0.4f, -1.2f), rotY + 14f, false, false, PlacementCategory.StructureProp, 0.038f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Glass2", pGlass, ToWorld(-0.4f, 5.2f), rotY + 112f, false, false, PlacementCategory.StructureProp, 0.038f);
                }
                else if (cat == "quarantine_roadblock")
                {
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_JB1", pJersey, ToWorld(-3.2f, 0.0f), rotY + 8f, true, true, PlacementCategory.StructureProp, 0.025f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_JB2", pJersey, ToWorld(2.8f, 0.4f), rotY - 12f, true, true, PlacementCategory.StructureProp, 0.025f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_SB", pSandbag, ToWorld(-1.4f, -1.8f), rotY + 18f, true, true, PlacementCategory.StructureProp, 0.025f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Fence", pChainlink, ToWorld(-5.6f, 1.5f), rotY + 90f, true, true, PlacementCategory.Fence, 0.025f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Flood", pFlood, ToWorld(4.6f, -2.5f), rotY - 140f, true, true, PlacementCategory.StreetProp, 0.025f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Gen", pGen, ToWorld(5.8f, -1.2f), rotY + 90f, true, true, PlacementCategory.StreetProp, 0.025f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Warn", pWarn, ToWorld(0.2f, 2.8f), rotY, false, true, PlacementCategory.StreetProp, 0.025f);
                    Vector2 polA = ToWorld(-1.2f, -5.8f);
                    Vector2 polB = ToWorld(1.2f, 5.8f);
                    float spA = Mathf.Abs(terrain.SampleHeight(new Vector3(polA.x + 2.5f, 0f, polA.y)) - terrain.SampleHeight(new Vector3(polA.x - 2.5f, 0f, polA.y)))
                              + Mathf.Abs(terrain.SampleHeight(new Vector3(polA.x, 0f, polA.y + 2.5f)) - terrain.SampleHeight(new Vector3(polA.x, 0f, polA.y - 2.5f)));
                    float spB = Mathf.Abs(terrain.SampleHeight(new Vector3(polB.x + 2.5f, 0f, polB.y)) - terrain.SampleHeight(new Vector3(polB.x - 2.5f, 0f, polB.y)))
                              + Mathf.Abs(terrain.SampleHeight(new Vector3(polB.x, 0f, polB.y + 2.5f)) - terrain.SampleHeight(new Vector3(polB.x, 0f, polB.y - 2.5f)));
                    TryPlaceVigItemWithNudge(vGroup, $"LotVehicle_{vId}_Pol", vPolice, spB < spA ? polB : polA, rotY + 22f, true, PlacementCategory.Vehicle, 0.036f);
                }
                else if (cat == "triage_medical" || cat == "commercial_yard")
                {
                    yardVigGroups[vId] = vGroup;
                }
                else if (cat == "survivor_camp")
                {
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Tent1", pCampTent, ToWorld(-2.4f, 1.0f), rotY + 25f, false, true, PlacementCategory.StructureProp, 0.0f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Lug", pLuggage, ToWorld(1.4f, 1.2f), rotY - 50f, false, true, PlacementCategory.StreetProp, 0.0f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Wood", pWoodpile, ToWorld(3.0f, -2.0f), rotY + 18f, true, true, PlacementCategory.StructureProp, 0.0f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Picnic", pPicnic, ToWorld(-1.2f, -3.4f), rotY + 90f, true, true, PlacementCategory.StructureProp, 0.0f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Bench", pBench, ToWorld(1.8f, 3.6f), rotY + 160f, false, true, PlacementCategory.StreetProp, 0.0f);
                    TryPlaceVigItem(vGroup, $"VignetteProp_{vId}_Drums", pDrums, ToWorld(-4.6f, -1.5f), rotY, true, true, PlacementCategory.StructureProp, 0.0f);
                }
            }
        }

        // =========================================================================
        // Dense, collision-free detail pass for ALL 8 pavedZones (courts, parking lots, yards)
        // =========================================================================
        Transform GetYardGroup(string vigId, string fallbackName)
        {
            if (vigId != null && yardVigGroups.TryGetValue(vigId, out Transform existing)) return existing;
            return CreateChild(vigNode, fallbackName).transform;
        }
        Vector2[] PolyOf(string pzId) => pzPolysById.TryGetValue(pzId, out var p) ? p : null;
        List<(Vector2 a, Vector2 b, float hw)> AccOf(string pzId) => pzAccessById.TryGetValue(pzId, out var a) ? a : null;

        // 1) pz_nahkauf_parking (89x48m): 13 candidates (10-12+ vehicles), 3 green planter islands, 6 carts, 2 dumpsters, 2 pallets, 6 lamps, barriers/bollards!
        if (PolyOf("pz_nahkauf_parking") != null)
        {
            Transform grp = GetYardGroup("vig_hof_nahkauf", "Vig_pz_nahkauf_parking");
            Vector2[] poly = PolyOf("pz_nahkauf_parking");
            var acc = AccOf("pz_nahkauf_parking");

            // 6 parking-lot lamps (registered first so cars stay >= 0.65m clear!)
            if (poly != null && poly.Length >= 4)
            {
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (Vector2 pt in poly)
                {
                    if (pt.x < minX) minX = pt.x; if (pt.x > maxX) maxX = pt.x;
                    if (pt.y < minZ) minZ = pt.y; if (pt.y > maxZ) maxZ = pt.y;
                }
                Vector2 lotMid = new Vector2(0.5f * (minX + maxX), 0.5f * (minZ + maxZ));
                Vector2[] lampPts =
                {
                    new Vector2(minX + 1.8f, minZ + 1.8f),
                    new Vector2(maxX - 1.8f, minZ + 1.8f),
                    new Vector2(minX + 1.8f, maxZ - 1.8f),
                    new Vector2(maxX - 1.8f, maxZ - 1.8f),
                    new Vector2(226.4f, 264.5f),
                    new Vector2(248.0f, 264.5f),
                };
                for (int li = 0; li < lampPts.Length; li++)
                {
                    SpawnLotLamp(streetNode, $"ParkingLot_Lamp_{li}", lampPts[li], lotMid, li, registerObb: true);
                }
            }

            // 3 bordered granite planter islands with Birch trees / Autumn bushes
            SpawnPlanterIsland(grp, "ParkingIsland_Nahkauf_0", new Vector2(218.2f, 264.5f), new Vector2(3.4f, 2.2f), poly, acc, preferTree: true);
            SpawnPlanterIsland(grp, "ParkingIsland_Nahkauf_1", new Vector2(248.5f, 279.0f), new Vector2(3.4f, 2.2f), poly, acc, preferTree: true);
            SpawnPlanterIsland(grp, "ParkingIsland_Nahkauf_2", new Vector2(248.5f, 250.5f), new Vector2(3.4f, 2.2f), poly, acc, preferTree: true);

            // 13 realistically parked / abandoned vehicles (bay pitch 3.2m -> >= 1.2m gap between cars!)
            (Vector2 p, float yaw, string fbx, string n)[] nkCars =
            {
                (new Vector2(211.6f, 258.5f),   0f, vSuv,       "LotVehicle_nk_0"),
                (new Vector2(214.8f, 258.5f), 182f, vSedan,     "LotVehicle_nk_1"),
                (new Vector2(221.2f, 258.5f),   4f, vKombi,     "LotVehicle_nk_2"),
                (new Vector2(227.6f, 258.5f), 175f, vHatch,     "LotVehicle_nk_3"),
                (new Vector2(211.6f, 270.5f), 180f, vHatchAjar, "VignetteVeh_nk_Ajar"),
                (new Vector2(218.0f, 270.5f),   3f, vSedan,     "LotVehicle_nk_5"),
                (new Vector2(224.4f, 270.5f), 176f, vSuv,       "LotVehicle_nk_6"),
                (new Vector2(230.8f, 270.5f),   8f, vKombi,     "LotVehicle_nk_7"),
                (new Vector2(214.0f, 284.5f),  90f, vKombi,     "LotVehicle_nk_8"),
                (new Vector2(221.5f, 284.5f),  86f, vHatch,     "LotVehicle_nk_9"),
                (new Vector2(250.5f, 285.5f),  92f, vSedan,     "LotVehicle_nk_10"),
                (new Vector2(281.5f, 263.5f), 180f, vVanOpen,   "VignetteVeh_nk_VanOpen"),
                (new Vector2(265.0f, 249.5f),  88f, vSuv,       "LotVehicle_nk_12"),
            };
            foreach (var c in nkCars)
            {
                TryPlaceVigItemWithNudge(grp, c.n, c.fbx, c.p, c.yaw, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            }

            // 6 Shopping carts (3 neatly lined up + 3 scattered!)
            TryPlaceVigItem(grp, "VignetteProp_nk_Cart1", pCart, new Vector2(255.2f, 262.6f), 90f, false, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItem(grp, "VignetteProp_nk_Cart2", pCart, new Vector2(255.2f, 264.1f), 88f, false, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItem(grp, "VignetteProp_nk_Cart3", pCart, new Vector2(255.2f, 265.6f), 92f, false, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_nk_Cart4", pCart, new Vector2(236.2f, 264.5f), 32f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_nk_Cart5", pCart, new Vector2(238.5f, 255.0f), 128f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_nk_Cart6", pCart, new Vector2(226.0f, 278.0f), 215f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);

            // Delivery zone: 2 dumpsters, 2 pallet stacks, cardboard boxes, barriers & bollards
            TryPlaceVigItemWithNudge(grp, "VignetteProp_nk_Dump1", pDumpster, new Vector2(283.5f, 275.0f), 180f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_nk_Dump2", pDumpster, new Vector2(287.2f, 275.0f), 178f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_nk_Pal1", pPallet, new Vector2(282.5f, 269.5f), 12f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_nk_Pal2", pPallet, new Vector2(276.0f, 254.0f), 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_nk_Boxes", pBoxes, new Vector2(279.0f, 258.5f), 24f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_nk_Warn1", pWarn, new Vector2(232.6f, 289.2f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_nk_Warn2", pWarn, new Vector2(243.4f, 289.2f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItem(grp, "VignetteProp_nk_Bol1", pBollard, new Vector2(256.8f, 260.0f), 0f, false, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItem(grp, "VignetteProp_nk_Bol2", pBollard, new Vector2(256.8f, 271.5f), 0f, false, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
        }

        // 2) pz_apotheke_forecourt (Herringbone pavers!): 5 vehicles (RTW + Van + 3 cars), 2 islands, 2 benches, 2 bike racks, trash box, barriers, luggage/boxes, 2 lamps
        if (PolyOf("pz_apotheke_forecourt") != null)
        {
            Transform grp = GetYardGroup("vig_hof_apotheke", "Vig_pz_apotheke_forecourt");
            Vector2[] poly = PolyOf("pz_apotheke_forecourt");
            var acc = AccOf("pz_apotheke_forecourt");

            SpawnLotLamp(grp, "CourtyardLamp_Apo_0", new Vector2(307.0f, 306.0f), new Vector2(325.0f, 322.0f), -1, true);
            SpawnLotLamp(grp, "CourtyardLamp_Apo_1", new Vector2(347.5f, 320.0f), new Vector2(328.0f, 320.0f), -1, true);

            SpawnPlanterIsland(grp, "ParkingIsland_Apo_0", new Vector2(308.0f, 327.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true);
            SpawnPlanterIsland(grp, "ParkingIsland_Apo_1", new Vector2(326.5f, 344.5f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true);

            TryPlaceVigItemWithNudge(grp, "LotVehicle_apo_RTW", vRtw, new Vector2(333.0f, 314.0f), 270f, true, PlacementCategory.Vehicle, 0.036f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_apo_Van", vVan, new Vector2(330.0f, 323.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_apo_Car1", vHatch, new Vector2(344.5f, 308.5f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_apo_Car2", vSedan, new Vector2(329.5f, 305.5f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_apo_Car3", vKombi, new Vector2(317.0f, 341.5f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);

            TryPlaceVigItemWithNudge(grp, "VignetteProp_apo_Bench1", pBench, new Vector2(309.5f, 316.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_apo_Bench2", pBench, new Vector2(318.0f, 328.0f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_apo_Bike1", pBike, new Vector2(322.0f, 328.0f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_apo_Bike2", pBike, new Vector2(318.0f, 308.5f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "TrashBox_apo_yard", pTrash, new Vector2(339.5f, 304.5f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_apo_Warn1", pWarn, new Vector2(312.5f, 307.0f), 25f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_apo_Warn2", pWarn, new Vector2(307.0f, 311.5f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_apo_Lug", pLuggage, new Vector2(314.0f, 328.0f), 42f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_apo_Boxes", pBoxes, new Vector2(328.5f, 319.0f), -18f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
        }

        // 3) pz_arztpraxis_apron (Herringbone pavers!): Triage tent + 2 stretchers + RTW + 3 patient cars + Gen + Flood + Bench + Bike + Dumpster + Sandbags/Barriers (>= 1.5m from building!)
        if (PolyOf("pz_arztpraxis_apron") != null)
        {
            Transform grp = GetYardGroup("vig_triage_arztpraxis", "Vig_pz_arztpraxis_apron");
            Vector2[] poly = PolyOf("pz_arztpraxis_apron");
            var acc = AccOf("pz_arztpraxis_apron");

            TryPlaceVigItemWithNudge(grp, "VignetteProp_arzt_Tent", pTriage, new Vector2(309.5f, 446.5f), 0f, false, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_arzt_Str1", pStretcher, new Vector2(309.5f, 442.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_arzt_Str2", pStretcher, new Vector2(312.0f, 450.5f), 15f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_arzt_Gen", pGen, new Vector2(306.5f, 453.0f), 90f, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_arzt_Flood", pFlood, new Vector2(306.5f, 440.5f), 45f, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_arzt_SB", pSandbag, new Vector2(314.0f, 431.0f), 12f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_arzt_Warn", pWarn, new Vector2(310.5f, 439.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_arzt_Bench", pBench, new Vector2(321.5f, 453.2f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_arzt_Bike", pBike, new Vector2(316.5f, 453.2f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_arzt_Dump", pDumpster, new Vector2(327.0f, 453.2f), 180f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);

            TryPlaceVigItemWithNudge(grp, "LotVehicle_arzt_RTW", vRtw, new Vector2(322.5f, 432.5f), 270f, true, PlacementCategory.Vehicle, 0.036f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_arzt_Car1", vSedan, new Vector2(335.0f, 433.5f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_arzt_Car2", vHatch, new Vector2(335.0f, 442.5f), 94f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_arzt_Car3", vKombi, new Vector2(335.0f, 451.0f), 86f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
        }

        // 4) pz_werkstatt_yard_nord (Asphalt) & pz_werkstatt_yard_sued (Industriebeton)
        void PopulateWerkstattYard(string vigId, string pzId, string tag, Vector2[] carsPos, float[] carYaws, string[] carFbxs, Vector2[] containers, float[] contYaws, Vector2[] tires, Vector2[] drums, Vector2[] dumpsters, Vector2[] pallets, Vector2 floodPos, Vector2 genPos)
        {
            Vector2[] poly = PolyOf(pzId);
            if (poly == null) return;
            Transform grp = GetYardGroup(vigId, $"Vig_{pzId}");
            var acc = AccOf(pzId);

            for (int i = 0; i < containers.Length; i++)
            {
                TryPlaceVigItemWithNudge(grp, $"VignetteProp_{tag}_Cont{i}", pContainer, containers[i], contYaws[i], true, PlacementCategory.Container, 0.034f, poly, acc);
            }
            for (int i = 0; i < carsPos.Length; i++)
            {
                string fbx = carFbxs[i];
                bool isSpecial = fbx == vWreck || fbx == vVanOpen;
                string cName = isSpecial ? $"VignetteVeh_{tag}_{i}" : $"LotVehicle_{tag}_{i}";
                TryPlaceVigItemWithNudge(grp, cName, fbx, carsPos[i], carYaws[i], true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            }
            for (int i = 0; i < tires.Length; i++)
                TryPlaceVigItemWithNudge(grp, $"VignetteProp_{tag}_Tires{i}", pTires, tires[i], i * 42f + 15f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            for (int i = 0; i < drums.Length; i++)
                TryPlaceVigItemWithNudge(grp, $"VignetteProp_{tag}_Drums{i}", pDrums, drums[i], i * 55f - 20f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            for (int i = 0; i < dumpsters.Length; i++)
                TryPlaceVigItemWithNudge(grp, $"VignetteProp_{tag}_Dump{i}", pDumpster, dumpsters[i], i * 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            for (int i = 0; i < pallets.Length; i++)
                TryPlaceVigItemWithNudge(grp, $"VignetteProp_{tag}_Pal{i}", pPallet, pallets[i], i * 28f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, $"VignetteProp_{tag}_Flood", pFlood, floodPos, 135f, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, $"VignetteProp_{tag}_Gen", pGen, genPos, 0f, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
        }

        PopulateWerkstattYard(
            "vig_hof_werkstatt_nord", "pz_werkstatt_yard_nord", "wkn",
            new[] { new Vector2(492.0f, 325.0f), new Vector2(510.0f, 344.0f), new Vector2(493.0f, 362.0f), new Vector2(465.0f, 347.0f), new Vector2(514.0f, 362.0f), new Vector2(486.0f, 315.0f), new Vector2(506.0f, 317.0f) },
            new[] { 18f, 92f, 174f, 6f, 165f, 84f, 192f },
            new[] { vWreck, vVanOpen, vSuv, vSedan, vKombi, vHatchAjar, vSedan },
            new[] { new Vector2(496.0f, 374.5f), new Vector2(509.0f, 374.5f) },
            new[] { 0f, 0f },
            new[] { new Vector2(483.5f, 355.0f), new Vector2(504.0f, 333.0f), new Vector2(458.5f, 362.0f), new Vector2(494.5f, 311.5f) },
            new[] { new Vector2(503.0f, 354.5f), new Vector2(483.0f, 329.5f), new Vector2(518.0f, 334.0f), new Vector2(498.0f, 311.5f) },
            new[] { new Vector2(518.0f, 352.0f), new Vector2(518.0f, 347.5f) },
            new[] { new Vector2(486.0f, 369.0f), new Vector2(516.5f, 328.0f), new Vector2(462.5f, 356.0f), new Vector2(513.5f, 312.5f) },
            new Vector2(476.0f, 352.0f), new Vector2(478.0f, 355.0f));

        PopulateWerkstattYard(
            "vig_hof_werkstatt_sued", "pz_werkstatt_yard_sued", "wks",
            new[] { new Vector2(496.0f, 251.0f), new Vector2(509.0f, 252.0f), new Vector2(495.0f, 281.0f), new Vector2(464.0f, 281.0f), new Vector2(507.0f, 281.0f) },
            new[] { 12f, 185f, 88f, 92f, 268f },
            new[] { vWreck, vVanOpen, vKombi, vHatch, vSuv },
            new[] { new Vector2(494.0f, 237.5f), new Vector2(512.0f, 240.0f) },
            new[] { 0f, 90f },
            new[] { new Vector2(487.5f, 259.0f), new Vector2(501.0f, 246.0f), new Vector2(513.5f, 262.0f) },
            new[] { new Vector2(487.5f, 264.0f), new Vector2(513.0f, 269.0f), new Vector2(460.0f, 247.0f) },
            new[] { new Vector2(458.0f, 238.5f), new Vector2(462.0f, 238.5f) },
            new[] { new Vector2(488.0f, 246.0f), new Vector2(512.5f, 274.0f), new Vector2(461.0f, 273.0f) },
            new Vector2(489.0f, 272.0f), new Vector2(486.0f, 274.5f));

        // 5) pz_checkpoint_triage (Industriebeton!): Police + RTW + Triage tent + 2 stretchers + 3 Jerseys + 2 Sandbags + 2 Fences + 2 Floods + Gen + 2 Warnings + Crates
        if (PolyOf("pz_checkpoint_triage") != null)
        {
            Transform grp = GetYardGroup("vig_triage_checkpoint", "Vig_pz_checkpoint_triage");
            Vector2[] poly = PolyOf("pz_checkpoint_triage");
            var acc = AccOf("pz_checkpoint_triage");

            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Tent", pTriage, new Vector2(267.5f, 134.5f), 0f, false, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Str1", pStretcher, new Vector2(266.0f, 130.5f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Str2", pStretcher, new Vector2(271.5f, 131.5f), 15f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_cp_Pol", vPolice, new Vector2(282.5f, 116.0f), 16f, true, PlacementCategory.Vehicle, 0.036f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_cp_RTW", vRtw, new Vector2(276.5f, 135.5f), 8f, true, PlacementCategory.Vehicle, 0.036f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_JB1", pJersey, new Vector2(287.5f, 132.5f), 88f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_JB2", pJersey, new Vector2(287.5f, 136.0f), 92f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_JB3", pJersey, new Vector2(287.5f, 119.5f), 85f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_SB1", pSandbag, new Vector2(283.5f, 138.0f), 15f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_SB2", pSandbag, new Vector2(279.0f, 111.5f), 110f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Fence1", pChainlink, new Vector2(259.0f, 135.0f), 90f, true, PlacementCategory.Fence, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Fence2", pChainlink, new Vector2(259.0f, 128.0f), 90f, true, PlacementCategory.Fence, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Flood1", pFlood, new Vector2(262.0f, 139.0f), 130f, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Flood2", pFlood, new Vector2(285.5f, 111.5f), 315f, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Gen", pGen, new Vector2(261.5f, 113.0f), 0f, true, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Warn1", pWarn, new Vector2(285.0f, 121.5f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Warn2", pWarn, new Vector2(285.0f, 130.5f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Boxes", pBoxes, new Vector2(262.5f, 124.0f), 18f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_cp_Pal", pPallet, new Vector2(261.5f, 118.5f), 0f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
        }

        // 6) pz_garagenhof_yard (Herringbone pavers!): 3 parked cars + tires + drums + trash box + pallets + barrier + lamp
        if (PolyOf("pz_garagenhof_yard") != null)
        {
            Transform grp = GetYardGroup(null, "LotDetail_pz_garagenhof_yard");
            Vector2[] poly = PolyOf("pz_garagenhof_yard");
            var acc = AccOf("pz_garagenhof_yard");

            SpawnLotLamp(grp, "CourtyardLamp_Gar_0", new Vector2(165.0f, 191.5f), new Vector2(180.0f, 180.0f), -1, true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_gar_0", vSedan, new Vector2(182.0f, 173.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_gar_1", vHatch, new Vector2(174.5f, 172.5f), 88f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_gar_2", vKombi, new Vector2(191.0f, 175.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_gar_Tires", pTires, new Vector2(192.0f, 186.5f), 25f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_gar_Drums", pDrums, new Vector2(192.0f, 189.8f), 110f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "TrashBox_gar_yard", pTrash, new Vector2(169.0f, 191.0f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_gar_Pal", pPallet, new Vector2(186.0f, 191.2f), 8f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_gar_Warn", pWarn, new Vector2(164.0f, 174.5f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
        }

        // 7) pz_trafo_yard (Herringbone pavers!): 3 parked/utility vehicles + tires + drums + dumpster + pallets + barrier + lamp
        if (PolyOf("pz_trafo_yard") != null)
        {
            Transform grp = GetYardGroup(null, "LotDetail_pz_trafo_yard");
            Vector2[] poly = PolyOf("pz_trafo_yard");
            var acc = AccOf("pz_trafo_yard");

            SpawnLotLamp(grp, "CourtyardLamp_Trafo_0", new Vector2(402.0f, 426.0f), new Vector2(414.0f, 434.0f), -1, true);
            TryPlaceVigItemWithNudge(grp, "VignetteVeh_trafo_Van", vVanOpen, new Vector2(421.5f, 428.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_trafo_1", vSuv, new Vector2(404.5f, 444.5f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_trafo_2", vHatch, new Vector2(422.5f, 434.5f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_trafo_Tires", pTires, new Vector2(416.5f, 425.0f), 40f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_trafo_Drums", pDrums, new Vector2(401.5f, 434.0f), 0f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_trafo_Dump", pDumpster, new Vector2(409.5f, 424.8f), 0f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_trafo_Pal", pPallet, new Vector2(402.0f, 439.5f), 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_trafo_Warn", pWarn, new Vector2(414.5f, 442.0f), 45f, false, PlacementCategory.StreetProp, 0.034f, poly, acc);
        }

        // =========================================================================
        // Sector 02 Altstadt pavedZones (all guarded by PolyOf + road/exfil-safe!)
        // =========================================================================

        // S2.1) pz_altstadt_marktplatz (Interlock pavers!): Marktbrunnen + 8 modular market stalls + planter islands + lamps + benches + vehicles
        if (PolyOf("pz_altstadt_marktplatz") != null)
        {
            Transform grp = GetYardGroup("vig_markt_staende", "Vig_pz_altstadt_marktplatz");
            Vector2[] poly = PolyOf("pz_altstadt_marktplatz");
            var acc = AccOf("pz_altstadt_marktplatz");
            Vector2 mktCenter = new Vector2(306.0f, 300.0f);

            // 4 courtyard lamps strictly outside main-road sidewalks & exfil
            SpawnLotLamp(grp, "CourtyardLamp_Mkt_0", new Vector2(295.5f, 312.5f), mktCenter, 0, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_Mkt_1", new Vector2(316.5f, 312.5f), mktCenter, 1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_Mkt_2", new Vector2(295.5f, 287.5f), mktCenter, 2, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_Mkt_3", new Vector2(316.5f, 287.5f), mktCenter, 3, true, checkRoads: true);

            // Hero fountain in NW market quadrant (clear of r_marktstrasse_ew z=300 & r_rathausstrasse_ns x=306!)
            TryPlaceVigItemWithNudge(grp, "Landmark_Marktbrunnen", pBrunnen, new Vector2(286.0f, 329.0f), 0f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, maxSlopeDelta: 0.85f, avoidAllRoads: true);

            // 8 modular market stalls (alternating empty/goods variants) framing Marktbrunnen & Rathaus plaza
            (Vector2 p, float yaw, string fbx, string n)[] mktStalls =
            {
                (new Vector2(275.5f, 319.0f),  90f, pStallGoods, "MarketStall_NW0"),
                (new Vector2(275.5f, 338.0f),  90f, pStall,      "MarketStall_NW1"),
                (new Vector2(286.0f, 343.0f), 180f, pStallGoods, "MarketStall_NW2"),
                (new Vector2(323.5f, 321.0f), -90f, pStallGoods, "MarketStall_NE0"),
                (new Vector2(323.5f, 338.0f), -90f, pStall,      "MarketStall_NE1"),
                (new Vector2(334.0f, 343.0f), 180f, pStall,      "MarketStall_NE2"),
                (new Vector2(270.0f, 279.0f),   0f, pStallGoods, "MarketStall_SW0"),
                (new Vector2(338.0f, 279.0f),   0f, pStall,      "MarketStall_SE0"),
            };
            foreach (var st in mktStalls)
            {
                TryPlaceVigItemWithNudge(grp, st.n, st.fbx, st.p, st.yaw, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            }

            // 3 bordered granite planter islands
            SpawnPlanterIsland(grp, "ParkingIsland_Mkt_0", new Vector2(272.0f, 346.5f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);
            SpawnPlanterIsland(grp, "ParkingIsland_Mkt_1", new Vector2(338.5f, 326.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);
            SpawnPlanterIsland(grp, "ParkingIsland_Mkt_2", new Vector2(322.0f, 282.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);

            // Parked / abandoned market delivery van & cars around outer quadrants (0 road intrusions!)
            TryPlaceVigItemWithNudge(grp, "VignetteVeh_mkt_VanOpen", vVanOpen, new Vector2(336.0f, 315.5f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteVeh_mkt_Ajar", vHatchAjar, new Vector2(259.0f, 282.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_mkt_Car1", vSedan, new Vector2(354.0f, 282.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_mkt_Car2", vKombi, new Vector2(258.0f, 266.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);

            // Benches, bike racks, abandoned boxes/luggage & barriers
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Bench0", pBench, new Vector2(286.0f, 318.5f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Bench1", pBench, new Vector2(295.0f, 329.0f), -90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Bench2", pBench, new Vector2(329.5f, 330.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Bench3", pBench, new Vector2(280.0f, 284.0f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Bike0", pBike, new Vector2(291.5f, 348.5f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Bike1", pBike, new Vector2(321.5f, 348.5f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Pal0", pPallet, new Vector2(331.0f, 318.5f), 14f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Boxes0", pBoxes, new Vector2(278.5f, 325.0f), 22f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Boxes1", pBoxes, new Vector2(327.0f, 324.0f), -18f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Lug0", pLuggage, new Vector2(289.5f, 324.0f), 38f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Warn0", pWarn, new Vector2(293.0f, 319.5f), 45f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_mkt_Warn1", pWarn, new Vector2(319.0f, 319.5f), -45f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItem(grp, "VignetteProp_mkt_Glass", pGlass, new Vector2(283.0f, 332.5f), 19f, false, false, PlacementCategory.StructureProp, 0.038f, poly, acc, avoidAllRoads: true);
        }

        // S2.2) pz_schulcampus_hof: Turnhalle Lazarett triage zone + Grundschule courtyard (0 QuarantineStencil near Grundschule!)
        if (PolyOf("pz_schulcampus_hof") != null)
        {
            Transform grp = GetYardGroup("vig_schule_triage", "Vig_pz_schulcampus_hof");
            Vector2[] poly = PolyOf("pz_schulcampus_hof");
            var acc = AccOf("pz_schulcampus_hof");

            SpawnLotLamp(grp, "CourtyardLamp_Sch_0", new Vector2(166.0f, 394.0f), new Vector2(186.0f, 412.0f), 4, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_Sch_1", new Vector2(114.0f, 392.0f), new Vector2(106.0f, 374.0f), 5, true, checkRoads: true);

            // Turnhalle Not-Lazarett triage zone (SW apron)
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Tent", pTriage, new Vector2(106.0f, 376.0f), 0f, false, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Str1", pStretcher, new Vector2(104.0f, 370.5f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Str2", pStretcher, new Vector2(112.0f, 373.5f), 18f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_sch_RTW", vRtw, new Vector2(120.0f, 372.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Gen", pGen, new Vector2(96.0f, 381.0f), 90f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Flood", pFlood, new Vector2(96.0f, 370.0f), 45f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_SB", pSandbag, new Vector2(116.0f, 366.0f), 12f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Warn", pWarn, new Vector2(122.0f, 382.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Boxes", pBoxes, new Vector2(102.0f, 382.0f), -16f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);

            // Grundschule east schoolyard (benches, bike racks, planter island, parked cars, dumpster & pallets)
            SpawnPlanterIsland(grp, "ParkingIsland_Schule_0", new Vector2(176.0f, 398.5f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Bike1", pBike, new Vector2(176.0f, 412.5f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Bike2", pBike, new Vector2(182.0f, 412.5f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Bench1", pBench, new Vector2(168.0f, 406.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Bench2", pBench, new Vector2(196.0f, 406.0f), -90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "TrashBox_sch_yard", pTrash, new Vector2(206.0f, 414.0f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_sch_Car1", vKombi, new Vector2(194.0f, 397.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_sch_Car2", vSedan, new Vector2(162.0f, 372.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_sch_Car3", vHatch, new Vector2(172.0f, 372.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Dump", pDumpster, new Vector2(152.0f, 344.0f), 0f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sch_Pal", pPallet, new Vector2(158.0f, 344.0f), 12f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // S2.3) pz_kirchplatz_ost (Interlock pavers!): Pfarrhof medical aid station, RTW, planter islands, benches, bike rack & lamps
        if (PolyOf("pz_kirchplatz_ost") != null)
        {
            Transform grp = GetYardGroup("vig_kirch_triage", "Vig_pz_kirchplatz_ost");
            Vector2[] poly = PolyOf("pz_kirchplatz_ost");
            var acc = AccOf("pz_kirchplatz_ost");

            SpawnLotLamp(grp, "CourtyardLamp_Kirch_0", new Vector2(476.5f, 352.0f), new Vector2(494.0f, 344.0f), -1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_Kirch_1", new Vector2(517.0f, 326.0f), new Vector2(498.0f, 336.0f), -1, true, checkRoads: true);
            SpawnPlanterIsland(grp, "ParkingIsland_Kirch_0", new Vector2(492.0f, 366.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);
            SpawnPlanterIsland(grp, "ParkingIsland_Kirch_1", new Vector2(512.0f, 358.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);

            TryPlaceVigItemWithNudge(grp, "VignetteProp_kirch_Tent", pTriage, new Vector2(486.0f, 326.0f), 0f, false, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kirch_Str", pStretcher, new Vector2(492.0f, 324.5f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_kirch_RTW", vRtw, new Vector2(506.0f, 325.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kirch_Bench1", pBench, new Vector2(480.0f, 360.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kirch_Bench2", pBench, new Vector2(502.0f, 360.0f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kirch_Bike", pBike, new Vector2(480.0f, 330.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kirch_Warn", pWarn, new Vector2(476.0f, 336.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kirch_Boxes", pBoxes, new Vector2(497.0f, 326.0f), 20f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kirch_Lug", pLuggage, new Vector2(486.0f, 366.0f), -28f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "TrashBox_kirch_yard", pTrash, new Vector2(516.0f, 366.0f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // S2.4) pz_eisenwaren_hof: Locksmith / hardware yard with container, open van, wreck, pallets, drums, tires, dumpster, generator & floodlight
        if (PolyOf("pz_eisenwaren_hof") != null)
        {
            Transform grp = GetYardGroup("vig_eisen_hof", "Vig_pz_eisenwaren_hof");
            Vector2[] poly = PolyOf("pz_eisenwaren_hof");
            var acc = AccOf("pz_eisenwaren_hof");

            TryPlaceVigItemWithNudge(grp, "VignetteProp_eis_Cont0", pContainer, new Vector2(374.0f, 174.0f), 90f, true, PlacementCategory.Container, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteVeh_eis_VanOpen", vVanOpen, new Vector2(362.0f, 176.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteVeh_eis_Wreck", vWreck, new Vector2(344.0f, 172.0f), 24f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_eis_Dump", pDumpster, new Vector2(382.0f, 204.0f), 180f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_eis_Pal1", pPallet, new Vector2(366.0f, 205.0f), 16f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_eis_Pal2", pPallet, new Vector2(370.0f, 166.0f), 85f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_eis_Drums", pDrums, new Vector2(348.0f, 164.0f), 40f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_eis_Tires", pTires, new Vector2(381.0f, 181.0f), 25f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_eis_Gen", pGen, new Vector2(342.0f, 203.0f), 0f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_eis_Flood", pFlood, new Vector2(346.0f, 205.0f), 135f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_eis_Warn", pWarn, new Vector2(349.5f, 163.0f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_eis_Boxes", pBoxes, new Vector2(364.0f, 168.0f), -22f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // S2.5) pz_post_hof: Postal depot yard with 2 delivery vans, kombi, pallets, parcel boxes, dumpster, drums, trash box & lamps
        if (PolyOf("pz_post_hof") != null)
        {
            Transform grp = GetYardGroup("vig_post_hof", "Vig_pz_post_hof");
            Vector2[] poly = PolyOf("pz_post_hof");
            var acc = AccOf("pz_post_hof");

            SpawnLotLamp(grp, "CourtyardLamp_Post_0", new Vector2(413.0f, 289.0f), new Vector2(436.0f, 276.0f), -1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_Post_1", new Vector2(457.0f, 288.0f), new Vector2(440.0f, 276.0f), -1, true, checkRoads: true);

            TryPlaceVigItemWithNudge(grp, "VignetteVeh_post_VanOpen", vVanOpen, new Vector2(444.0f, 278.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_post_Van2", vVan, new Vector2(424.0f, 278.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_post_Car1", vKombi, new Vector2(415.0f, 282.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_post_Pal1", pPallet, new Vector2(438.0f, 274.0f), 8f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_post_Pal2", pPallet, new Vector2(454.0f, 284.0f), 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_post_Boxes1", pBoxes, new Vector2(440.0f, 281.0f), 20f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_post_Boxes2", pBoxes, new Vector2(419.0f, 272.0f), -15f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_post_Dump", pDumpster, new Vector2(457.0f, 271.0f), 180f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_post_Drums", pDrums, new Vector2(414.0f, 252.0f), 0f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "TrashBox_post_yard", pTrash, new Vector2(414.0f, 268.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_post_Warn", pWarn, new Vector2(427.0f, 289.0f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // =========================================================================
        // Sector 03 Klärwerk & Kleingärten pavedZones (all guarded by PolyOf + road/basin/exfil-safe!)
        // =========================================================================

        // S3.1) pz_klaerwerk_gelaende: industrial yard around 6 clarifier basins + pipe racks, vans, police, wreck, containers, drums, pallets, floodlights & lamps
        if (PolyOf("pz_klaerwerk_gelaende") != null)
        {
            Transform grp = GetYardGroup("vig_kw_hof", "Vig_pz_klaerwerk_gelaende");
            Transform pumpGrp = GetYardGroup("vig_pump_hof", "Vig_vig_pump_hof");
            Vector2[] poly = PolyOf("pz_klaerwerk_gelaende");
            var acc = AccOf("pz_klaerwerk_gelaende");
            Vector2 yardMid = new Vector2(340.0f, 412.0f);

            // 4 yard corner lamps strictly clear of roads & basins
            SpawnLotLamp(grp, "CourtyardLamp_KW_0", new Vector2(256.0f, 482.0f), yardMid, 0, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_KW_1", new Vector2(410.0f, 482.0f), yardMid, 1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_KW_2", new Vector2(256.0f, 348.0f), yardMid, 2, true, checkRoads: true);
            SpawnLotLamp(pumpGrp, "CourtyardLamp_KW_3", new Vector2(412.0f, 348.0f), yardMid, 3, true, checkRoads: true);

            // 3 modular 8m industrial pipe racks (placed around basins & process buildings — zero door/exfil blocks!)
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_PipeRack0", pPipeRack, new Vector2(302.0f, 390.0f), 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, maxSlopeDelta: 0.90f, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_PipeRack1", pPipeRack, new Vector2(348.0f, 446.0f), 0f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, maxSlopeDelta: 0.90f, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "VignetteProp_pump_PipeRack2", pPipeRack, new Vector2(388.0f, 424.0f), 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, maxSlopeDelta: 0.90f, avoidAllRoads: true);

            // Shipping containers
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Cont0", pContainer, new Vector2(256.0f, 392.0f), 90f, true, PlacementCategory.Container, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "VignetteProp_pump_Cont1", pContainer, new Vector2(410.0f, 434.0f), 90f, true, PlacementCategory.Container, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Cont2", pContainer, new Vector2(300.0f, 480.0f), 0f, true, PlacementCategory.Container, 0.034f, poly, acc, avoidAllRoads: true);

            // Industrial / utility vehicles, police transporter & wreck (clear of POI doors & clarifier basins)
            TryPlaceVigItemWithNudge(grp, "LotVehicle_kw_Van0", vVan, new Vector2(260.0f, 466.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_kw_Kombi", vKombi, new Vector2(260.0f, 476.0f), 88f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_kw_Suv", vSuv, new Vector2(294.0f, 476.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_kw_Pol", vPolice, new Vector2(262.0f, 378.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteVeh_kw_VanOpen", vVanOpen, new Vector2(294.0f, 372.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "LotVehicle_pump_Van", vVan, new Vector2(406.0f, 468.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "LotVehicle_pump_Sedan", vSedan, new Vector2(406.0f, 454.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "VignetteVeh_pump_Wreck", vWreck, new Vector2(394.0f, 372.0f), 86f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);

            // Industrial yard props: dumpsters, pallets, drums, tires, floodlights, generators, barriers
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Dump0", pDumpster, new Vector2(262.0f, 436.0f), 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "VignetteProp_pump_Dump1", pDumpster, new Vector2(412.0f, 418.0f), 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Pal0", pPallet, new Vector2(296.0f, 358.0f), 12f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "VignetteProp_pump_Pal1", pPallet, new Vector2(412.0f, 442.0f), 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Pal2", pPallet, new Vector2(286.0f, 474.0f), 4f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Drums0", pDrums, new Vector2(298.0f, 368.0f), 32f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "VignetteProp_pump_Drums1", pDrums, new Vector2(412.0f, 368.0f), 115f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Drums2", pDrums, new Vector2(288.0f, 442.0f), 18f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "VignetteProp_pump_Drums3", pDrums, new Vector2(398.0f, 458.0f), -28f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Tires0", pTires, new Vector2(264.0f, 448.0f), 25f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "VignetteProp_pump_Tires1", pTires, new Vector2(410.0f, 408.0f), 140f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Flood0", pFlood, new Vector2(296.0f, 424.0f), 45f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "VignetteProp_pump_Flood1", pFlood, new Vector2(390.0f, 408.0f), 220f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Gen0", pGen, new Vector2(300.0f, 420.0f), 90f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(pumpGrp, "VignetteProp_pump_Gen1", pGen, new Vector2(398.0f, 368.0f), 0f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Warn0", pWarn, new Vector2(262.0f, 419.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_kw_Warn1", pWarn, new Vector2(262.0f, 405.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // S3.2) pz_schleusen_hof: bridgehead checkpoint yard with barricades, sandbags, police/utility vehicle, floodlights, generator & lamps
        if (PolyOf("pz_schleusen_hof") != null)
        {
            Transform grp = GetYardGroup(null, "Vig_pz_schleusen_hof");
            Vector2[] poly = PolyOf("pz_schleusen_hof");
            var acc = AccOf("pz_schleusen_hof");

            SpawnLotLamp(grp, "CourtyardLamp_Schl_0", new Vector2(418.0f, 258.0f), new Vector2(400.0f, 240.0f), 4, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_Schl_1", new Vector2(378.0f, 194.0f), new Vector2(396.0f, 212.0f), 5, true, checkRoads: true);

            TryPlaceVigItemWithNudge(grp, "LotVehicle_schl_Pol", vPolice, new Vector2(414.0f, 244.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_schl_Suv", vSuv, new Vector2(386.0f, 196.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteVeh_schl_Wreck", vWreck, new Vector2(416.0f, 204.0f), 14f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);

            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_JB0", pJersey, new Vector2(416.0f, 250.0f), 86f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_JB1", pJersey, new Vector2(418.0f, 238.0f), 92f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_SB0", pSandbag, new Vector2(410.0f, 256.0f), 18f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_SB1", pSandbag, new Vector2(394.0f, 195.0f), 95f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_Fence", pChainlink, new Vector2(406.0f, 258.0f), 0f, true, PlacementCategory.Fence, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_Gen", pGen, new Vector2(378.0f, 258.0f), 0f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_Flood0", pFlood, new Vector2(380.0f, 254.0f), 130f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_Flood1", pFlood, new Vector2(416.0f, 210.0f), 320f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_Drums", pDrums, new Vector2(416.0f, 194.0f), 35f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_Pal", pPallet, new Vector2(378.0f, 200.0f), 8f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_schl_Warn", pWarn, new Vector2(414.0f, 238.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // S3.3) pz_vereins_parkplatz: 8 parked PKWs, RTW + triage tent + stretchers before poi_vereinsheim_triage, planter islands, benches, bike racks & lamps
        if (PolyOf("pz_vereins_parkplatz") != null)
        {
            Transform grp = GetYardGroup("vig_verein_triage", "Vig_pz_vereins_parkplatz");
            Vector2[] poly = PolyOf("pz_vereins_parkplatz");
            var acc = AccOf("pz_vereins_parkplatz");
            Vector2 lotMid = new Vector2(209.0f, 222.0f);

            SpawnLotLamp(grp, "CourtyardLamp_Ver_0", new Vector2(186.0f, 250.0f), lotMid, -1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_Ver_1", new Vector2(232.0f, 250.0f), lotMid, -1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_Ver_2", new Vector2(186.0f, 195.0f), lotMid, -1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_Ver_3", new Vector2(232.0f, 195.0f), lotMid, -1, true, checkRoads: true);

            SpawnPlanterIsland(grp, "ParkingIsland_Ver_0", new Vector2(216.0f, 246.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);
            SpawnPlanterIsland(grp, "ParkingIsland_Ver_1", new Vector2(188.0f, 224.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);

            // Triage tent + stretchers + RTW in front of poi_vereinsheim_triage
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Tent", pTriage, new Vector2(218.0f, 212.0f), 0f, false, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Str0", pStretcher, new Vector2(212.0f, 211.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Str1", pStretcher, new Vector2(223.5f, 216.5f), 18f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_ver_RTW", vRtw, new Vector2(218.0f, 200.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Gen", pGen, new Vector2(213.5f, 204.0f), 90f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Flood", pFlood, new Vector2(224.0f, 208.0f), 135f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Boxes", pBoxes, new Vector2(210.0f, 216.0f), -16f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);

            // 8 parked PKWs in east & north parking bays
            TryPlaceVigItemWithNudge(grp, "LotVehicle_ver_Car0", vSedan, new Vector2(228.0f, 200.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_ver_Car1", vHatch, new Vector2(228.0f, 206.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_ver_Car2", vKombi, new Vector2(228.0f, 218.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_ver_Car3", vSuv, new Vector2(228.0f, 224.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteVeh_ver_Ajar", vHatchAjar, new Vector2(228.0f, 234.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_ver_Car5", vSedan, new Vector2(228.0f, 240.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_ver_Car6", vKombi, new Vector2(206.0f, 248.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_ver_Car7", vHatch, new Vector2(196.0f, 248.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);

            // Benches, bike racks, trash enclosure & warning barrier
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Bench0", pBench, new Vector2(194.0f, 222.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Bench1", pBench, new Vector2(214.0f, 223.5f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Bike0", pBike, new Vector2(188.0f, 240.0f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Bike1", pBike, new Vector2(194.0f, 240.0f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "TrashBox_ver_yard", pTrash, new Vector2(230.0f, 248.0f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_ver_Warn", pWarn, new Vector2(188.0f, 214.0f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // =========================================================================
        // Sector 04 St. Elisabeth Klinik & Gewerbe pavedZones (all PolyOf + road/helipad/exfil-safe!)
        // =========================================================================

        // S4.1) pz_klinik_campus: RTWs before Hauptbau & Rettungswache, triage tents, stretchers, planter islands, lamps, cars & service props
        if (PolyOf("pz_klinik_campus") != null)
        {
            Transform erGrp = GetYardGroup("vig_notaufnahme_triage", "Vig_pz_klinik_campus_er");
            Transform hofGrp = GetYardGroup("vig_innen_hof", "Vig_pz_klinik_campus_hof");
            Vector2[] poly = PolyOf("pz_klinik_campus");
            var acc = AccOf("pz_klinik_campus");
            Vector2 erMid = new Vector2(254.0f, 290.0f);

            SpawnLotLamp(erGrp, "CourtyardLamp_KL_0", new Vector2(228.0f, 260.0f), erMid, 0, true, checkRoads: true);
            SpawnLotLamp(erGrp, "CourtyardLamp_KL_1", new Vector2(284.0f, 286.0f), erMid, 1, true, checkRoads: true);
            SpawnLotLamp(hofGrp, "CourtyardLamp_KL_2", new Vector2(228.0f, 392.0f), new Vector2(266.0f, 376.0f), 2, true, checkRoads: true);
            SpawnLotLamp(hofGrp, "CourtyardLamp_KL_3", new Vector2(310.0f, 392.0f), new Vector2(332.0f, 376.0f), 3, true, checkRoads: true);

            SpawnPlanterIsland(erGrp, "ParkingIsland_KL_0", new Vector2(298.0f, 304.0f), new Vector2(3.2f, 2.2f), poly, acc, preferTree: true, checkRoads: true);
            SpawnPlanterIsland(hofGrp, "ParkingIsland_KL_1", new Vector2(224.0f, 378.0f), new Vector2(3.2f, 2.2f), poly, acc, preferTree: true, checkRoads: true);
            SpawnPlanterIsland(hofGrp, "ParkingIsland_KL_2", new Vector2(356.0f, 312.0f), new Vector2(3.2f, 2.2f), poly, acc, preferTree: true, checkRoads: true);

            // Emergency ambulances & triage setup clear of ex_loud_notaufnahme (248, 274) and Skybridge pillars (260.5, 335/355)
            TryPlaceVigItemWithNudge(erGrp, "LotVehicle_kl_RTW_ER1", vRtw, new Vector2(238.0f, 284.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(erGrp, "LotVehicle_kl_RTW_ER2", vRtw, new Vector2(268.0f, 284.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(erGrp, "LotVehicle_kl_RTW_Wache1", vRtw, new Vector2(174.0f, 260.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(erGrp, "LotVehicle_kl_RTW_Wache2", vRtw, new Vector2(186.0f, 260.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(erGrp, "VignetteProp_kl_TentER1", pTriage, new Vector2(228.0f, 290.0f), 0f, false, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(erGrp, "VignetteProp_kl_TentER2", pTriage, new Vector2(282.0f, 294.0f), 180f, false, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(erGrp, "VignetteProp_kl_StrER1", pStretcher, new Vector2(234.0f, 292.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(erGrp, "VignetteProp_kl_StrER2", pStretcher, new Vector2(274.0f, 294.0f), -18f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(erGrp, "VignetteProp_kl_GenER", pGen, new Vector2(222.0f, 284.0f), 90f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(erGrp, "VignetteProp_kl_FloodER", pFlood, new Vector2(232.0f, 276.0f), 45f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(erGrp, "VignetteProp_kl_WarnER", pWarn, new Vector2(260.0f, 276.0f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);

            // Campus vehicles, quarantine courtyard & utility props
            TryPlaceVigItemWithNudge(erGrp, "LotVehicle_kl_Pol", vPolice, new Vector2(294.0f, 286.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "LotVehicle_kl_VanApo", vVanOpen, new Vector2(186.0f, 376.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "LotVehicle_kl_Car1", vSedan, new Vector2(312.0f, 310.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "LotVehicle_kl_Car2", vKombi, new Vector2(364.0f, 304.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "LotVehicle_kl_Car3", vSuv, new Vector2(392.0f, 304.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "LotVehicle_kl_Car4", vHatch, new Vector2(310.0f, 412.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "LotVehicle_kl_Car5", vHatchAjar, new Vector2(364.0f, 412.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "VignetteProp_kl_Cont", pContainer, new Vector2(408.0f, 386.0f), 90f, true, PlacementCategory.Container, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "VignetteProp_kl_DumpPatho", pDumpster, new Vector2(356.0f, 330.0f), 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "VignetteProp_kl_PalPatho", pPallet, new Vector2(348.0f, 320.0f), 12f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "VignetteProp_kl_DrumsEng", pDrums, new Vector2(312.0f, 434.0f), 28f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "VignetteProp_kl_SBHof", pSandbag, new Vector2(248.0f, 355.0f), 0f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "VignetteProp_kl_WarnHof", pWarn, new Vector2(274.0f, 356.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "VignetteProp_kl_Bench0", pBench, new Vector2(294.0f, 326.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(hofGrp, "VignetteProp_kl_Bike0", pBike, new Vector2(298.0f, 366.0f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // S4.2) pz_triage_parkplatz: Triage tents, stretchers, RTW, generator, floodlight, planter islands & parked cars
        if (PolyOf("pz_triage_parkplatz") != null)
        {
            Transform grp = GetYardGroup("vig_triage_parkplatz", "Vig_pz_triage_parkplatz");
            Vector2[] poly = PolyOf("pz_triage_parkplatz");
            var acc = AccOf("pz_triage_parkplatz");
            Vector2 lotMid = new Vector2(198.0f, 204.0f);

            SpawnLotLamp(grp, "CourtyardLamp_TP_0", new Vector2(158.0f, 184.0f), lotMid, 4, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_TP_1", new Vector2(236.0f, 184.0f), lotMid, 5, true, checkRoads: true);
            SpawnPlanterIsland(grp, "ParkingIsland_TP_0", new Vector2(166.0f, 198.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);
            SpawnPlanterIsland(grp, "ParkingIsland_TP_1", new Vector2(234.0f, 192.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);

            TryPlaceVigItemWithNudge(grp, "VignetteProp_tp_Tent1", pTriage, new Vector2(214.0f, 214.0f), 0f, false, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_tp_Tent2", pTriage, new Vector2(228.0f, 214.0f), 180f, false, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_tp_Str1", pStretcher, new Vector2(210.0f, 206.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_tp_Str2", pStretcher, new Vector2(222.0f, 206.0f), 16f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_tp_Str3", pStretcher, new Vector2(232.0f, 206.0f), -22f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_tp_Gen", pGen, new Vector2(218.0f, 224.0f), 90f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_tp_Flood", pFlood, new Vector2(234.0f, 222.0f), 220f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_tp_RTW", vRtw, new Vector2(196.0f, 222.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_tp_Car0", vSedan, new Vector2(160.0f, 186.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_tp_Car1", vKombi, new Vector2(172.0f, 186.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_tp_Car2", vSuv, new Vector2(218.0f, 186.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_tp_Car3", vHatch, new Vector2(230.0f, 186.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_tp_Car4", vHatchAjar, new Vector2(202.0f, 222.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
        }

        // S4.3) pz_helipad_apron: Perimeter floodlights, jersey barriers, sandbags, police transporter, RTW & warning cones (center Ø31m kept 100% clear!)
        if (PolyOf("pz_helipad_apron") != null)
        {
            Transform grp = GetYardGroup(null, "Vig_pz_helipad_apron");
            Vector2[] poly = PolyOf("pz_helipad_apron");
            var acc = AccOf("pz_helipad_apron");
            Vector2 hpMid = new Vector2(364.0f, 224.0f);

            SpawnLotLamp(grp, "CourtyardLamp_HP_0", new Vector2(334.0f, 256.0f), hpMid, -1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_HP_1", new Vector2(416.0f, 256.0f), hpMid, -1, true, checkRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_Flood0", pFlood, new Vector2(344.0f, 214.0f), 45f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_Flood1", pFlood, new Vector2(384.0f, 214.0f), 315f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_Flood2", pFlood, new Vector2(344.0f, 238.0f), 135f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_Flood3", pFlood, new Vector2(384.0f, 238.0f), 225f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_JB0", pJersey, new Vector2(350.0f, 248.0f), 0f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_JB1", pJersey, new Vector2(356.0f, 250.0f), 6f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_JB2", pJersey, new Vector2(362.0f, 248.0f), -4f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_SB0", pSandbag, new Vector2(346.0f, 244.0f), 18f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_Warn", pWarn, new Vector2(356.0f, 244.0f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_hp_Pol", vPolice, new Vector2(338.0f, 246.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_hp_RTW", vRtw, new Vector2(402.0f, 200.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_hp_Car", vSuv, new Vector2(416.0f, 240.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_Gen", pGen, new Vector2(388.0f, 204.0f), 90f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_hp_Drums", pDrums, new Vector2(416.0f, 198.0f), 32f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // S4.4) pz_gewerbehof_ost: MedTech delivery vans, shipping container, pallets, drums, dumpster & tires
        if (PolyOf("pz_gewerbehof_ost") != null)
        {
            Transform grp = GetYardGroup("vig_medtech_hof", "Vig_pz_gewerbehof_ost");
            Vector2[] poly = PolyOf("pz_gewerbehof_ost");
            var acc = AccOf("pz_gewerbehof_ost");

            SpawnLotLamp(grp, "CourtyardLamp_GW_0", new Vector2(448.0f, 314.0f), new Vector2(476.0f, 344.0f), -1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_GW_1", new Vector2(504.0f, 326.0f), new Vector2(482.0f, 344.0f), -1, true, checkRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteVeh_gw_VanOpen", vVanOpen, new Vector2(456.0f, 344.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_gw_Van2", vVan, new Vector2(456.0f, 358.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_gw_Cont0", pContainer, new Vector2(456.0f, 376.0f), 0f, true, PlacementCategory.Container, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_gw_Pal0", pPallet, new Vector2(464.0f, 336.0f), 12f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_gw_Pal1", pPallet, new Vector2(464.0f, 352.0f), 90f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_gw_Drums", pDrums, new Vector2(502.0f, 342.0f), 30f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_gw_Dump", pDumpster, new Vector2(502.0f, 360.0f), 180f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_gw_Tires", pTires, new Vector2(498.0f, 326.0f), 18f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // S4.5) pz_spedition_nord: Truck bay delivery vans, 2 shipping containers, pallets, drums, dumpster, floodlight & barrier
        if (PolyOf("pz_spedition_nord") != null)
        {
            Transform grp = GetYardGroup("vig_spedition_hof", "Vig_pz_spedition_nord");
            Vector2[] poly = PolyOf("pz_spedition_nord");
            var acc = AccOf("pz_spedition_nord");

            SpawnLotLamp(grp, "CourtyardLamp_SP_0", new Vector2(448.0f, 428.0f), new Vector2(476.0f, 464.0f), -1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_SP_1", new Vector2(506.0f, 488.0f), new Vector2(476.0f, 468.0f), -1, true, checkRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteVeh_sp_VanOpen", vVanOpen, new Vector2(452.0f, 466.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_sp_Van2", vVan, new Vector2(452.0f, 452.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sp_Cont0", pContainer, new Vector2(498.0f, 456.0f), 90f, true, PlacementCategory.Container, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sp_Cont1", pContainer, new Vector2(498.0f, 476.0f), 90f, true, PlacementCategory.Container, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sp_Pal0", pPallet, new Vector2(460.0f, 460.0f), 8f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sp_Pal1", pPallet, new Vector2(460.0f, 448.0f), 88f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sp_Dump", pDumpster, new Vector2(504.0f, 492.0f), 180f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sp_Drums", pDrums, new Vector2(476.0f, 452.0f), 42f, true, PlacementCategory.StructureProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sp_Flood", pFlood, new Vector2(446.0f, 476.0f), 45f, true, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_sp_Warn", pWarn, new Vector2(446.0f, 460.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        // S4.6) pz_verwaltung_hof: 6 parked cars, 2 planter islands, bench, bike rack, trash enclosure & lamps
        if (PolyOf("pz_verwaltung_hof") != null)
        {
            Transform grp = GetYardGroup(null, "Vig_pz_verwaltung_hof");
            Vector2[] poly = PolyOf("pz_verwaltung_hof");
            var acc = AccOf("pz_verwaltung_hof");
            Vector2 lotMid = new Vector2(478.0f, 174.0f);

            SpawnLotLamp(grp, "CourtyardLamp_VW_0", new Vector2(448.0f, 122.0f), lotMid, -1, true, checkRoads: true);
            SpawnLotLamp(grp, "CourtyardLamp_VW_1", new Vector2(508.0f, 224.0f), lotMid, -1, true, checkRoads: true);
            SpawnPlanterIsland(grp, "ParkingIsland_VW_0", new Vector2(460.0f, 196.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);
            SpawnPlanterIsland(grp, "ParkingIsland_VW_1", new Vector2(506.0f, 196.0f), new Vector2(3.0f, 2.2f), poly, acc, preferTree: true, checkRoads: true);

            TryPlaceVigItemWithNudge(grp, "LotVehicle_vw_Car0", vSedan, new Vector2(456.0f, 148.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_vw_Car1", vKombi, new Vector2(472.0f, 148.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_vw_Car2", vSuv, new Vector2(488.0f, 148.0f), 0f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_vw_Car3", vHatch, new Vector2(504.0f, 148.0f), 180f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_vw_Car4", vSedan, new Vector2(456.0f, 184.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "LotVehicle_vw_Car5", vKombi, new Vector2(456.0f, 214.0f), 90f, true, PlacementCategory.Vehicle, 0.036f, poly, acc, allowFlatTireTilt: true, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_vw_Bench", pBench, new Vector2(468.0f, 206.0f), 90f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "VignetteProp_vw_Bike", pBike, new Vector2(468.0f, 220.0f), 0f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
            TryPlaceVigItemWithNudge(grp, "TrashBox_vw_yard", pTrash, new Vector2(508.0f, 184.0f), 180f, false, PlacementCategory.StreetProp, 0.034f, poly, acc, avoidAllRoads: true);
        }

        return placed;
    }

    private static SectorFeaturesData ParseSectorFeatures(Dictionary<string, object> world)
    {
        var data = new SectorFeaturesData();
        if (world == null || !world.TryGetValue("sectorFeatures", out object sfObj) || !(sfObj is Dictionary<string, object> sf))
        {
            return data;
        }

        if (sf.TryGetValue("waterways", out object wwObj) && wwObj is List<object> wwList)
        {
            foreach (object o in wwList)
            {
                if (!(o is Dictionary<string, object> d)) continue;
                var pts = new List<Vector2>();
                if (d.TryGetValue("points", out object pObj) && pObj is List<object> pList)
                {
                    foreach (object po in pList)
                    {
                        if (po is List<object> arr && arr.Count >= 2)
                            pts.Add(new Vector2(Num(arr[0]), Num(arr[1])));
                    }
                }
                if (pts.Count < 2) continue;
                data.Waterways.Add(new WaterwayDef
                {
                    Id = Str(d["id"]),
                    Width = d.TryGetValue("widthMeters", out object wObj) && wObj != null ? Num(wObj) : 30f,
                    Depth = d.TryGetValue("depthMeters", out object depObj) && depObj != null ? Num(depObj) : 3.5f,
                    Points = pts,
                });
            }
        }

        if (sf.TryGetValue("bridges", out object brObj) && brObj is List<object> brList)
        {
            foreach (object o in brList)
            {
                if (!(o is Dictionary<string, object> d)) continue;
                if (!d.TryGetValue("start", out object sObj) || !(sObj is List<object> sArr) || sArr.Count < 2) continue;
                if (!d.TryGetValue("end", out object eObj) || !(eObj is List<object> eArr) || eArr.Count < 2) continue;
                data.Bridges.Add(new BridgeDef
                {
                    Id = Str(d["id"]),
                    RoadId = d.TryGetValue("roadId", out object rObj) && rObj != null ? Str(rObj) : string.Empty,
                    Start = new Vector2(Num(sArr[0]), Num(sArr[1])),
                    End = new Vector2(Num(eArr[0]), Num(eArr[1])),
                    Width = d.TryGetValue("widthMeters", out object wObj) && wObj != null ? Num(wObj) : 8.0f,
                });
            }
        }

        if (sf.TryGetValue("clarifierBasins", out object cbObj) && cbObj is List<object> cbList)
        {
            foreach (object o in cbList)
            {
                if (!(o is Dictionary<string, object> d)) continue;
                if (!d.TryGetValue("center", out object cObj) || !(cObj is List<object> cArr) || cArr.Count < 2) continue;
                Vector2 sz = new Vector2(26f, 13f);
                if (d.TryGetValue("sizeMeters", out object smObj) && smObj is List<object> smArr && smArr.Count >= 2)
                {
                    sz = new Vector2(Num(smArr[0]), Num(smArr[1]));
                }
                data.ClarifierBasins.Add(new ClarifierBasinDef
                {
                    Id = Str(d["id"]),
                    Kind = d.TryGetValue("kind", out object kObj) && kObj != null ? Str(kObj) : "circular",
                    Center = new Vector2(Num(cArr[0]), Num(cArr[1])),
                    Radius = d.TryGetValue("radiusMeters", out object radObj) && radObj != null ? Num(radObj) : 14.5f,
                    Size = sz,
                    RotationY = d.TryGetValue("rotationY", out object rotObj) && rotObj != null ? Num(rotObj) : 0f,
                    BridgeAngleDeg = d.TryGetValue("bridgeAngleDeg", out object baObj) && baObj != null ? Num(baObj) : 0f,
                });
            }
        }

        if (sf.TryGetValue("helipads", out object hpObj) && hpObj is List<object> hpList)
        {
            foreach (object o in hpList)
            {
                if (!(o is Dictionary<string, object> d)) continue;
                if (!d.TryGetValue("center", out object cObj) || !(cObj is List<object> cArr) || cArr.Count < 2) continue;
                data.Helipads.Add(new HelipadDef
                {
                    Id = Str(d["id"]),
                    Center = new Vector2(Num(cArr[0]), Num(cArr[1])),
                    Radius = d.TryGetValue("radiusMeters", out object radObj) && radObj != null ? Num(radObj) : 15.5f,
                    Label = d.TryGetValue("label", out object lblObj) && lblObj != null ? Str(lblObj) : "HELIPAD",
                });
            }
        }

        return data;
    }

    private static bool IsPointInsideWaterway(Vector2 pt, SectorFeaturesData sf, float pad = 0f)
    {
        if (sf == null || sf.Waterways.Count == 0) return false;
        for (int wi = 0; wi < sf.Waterways.Count; wi++)
        {
            WaterwayDef ww = sf.Waterways[wi];
            float lim = ww.Width * 0.5f + pad;
            if (lim <= 0f) continue;
            var pts = ww.Points;
            for (int si = 0; si < pts.Count - 1; si++)
            {
                if (DistToSegment2D(pt, pts[si], pts[si + 1]) < lim)
                    return true;
            }
        }
        return false;
    }

    private static bool IsPointOnBridgeCorridor(Vector2 pt, SectorFeaturesData sf, float widthPad = 0.6f, float endPad = 2.0f)
    {
        if (sf == null || sf.Bridges.Count == 0) return false;
        for (int bi = 0; bi < sf.Bridges.Count; bi++)
        {
            BridgeDef br = sf.Bridges[bi];
            Vector2 delta = br.End - br.Start;
            float len = delta.magnitude;
            if (len < 0.1f) continue;
            Vector2 dir = delta / len;
            Vector2 rel = pt - br.Start;
            float along = Vector2.Dot(rel, dir);
            if (along < -endPad || along > len + endPad) continue;
            float lat = Mathf.Abs(rel.x * (-dir.y) + rel.y * dir.x);
            if (lat <= br.Width * 0.5f + widthPad)
                return true;
        }
        return false;
    }

    private static bool IsPointInsideClarifierBasin(Vector2 pt, SectorFeaturesData sf, float extraPad = 0f)
    {
        if (sf == null || sf.ClarifierBasins.Count == 0) return false;
        for (int bi = 0; bi < sf.ClarifierBasins.Count; bi++)
        {
            ClarifierBasinDef cb = sf.ClarifierBasins[bi];
            if (string.Equals(cb.Kind, "circular", StringComparison.OrdinalIgnoreCase))
            {
                float r = Mathf.Max(0.2f, cb.Radius + extraPad);
                if ((pt - cb.Center).sqrMagnitude <= r * r)
                    return true;
            }
            else
            {
                float hw = Mathf.Max(0.2f, cb.Size.x * 0.5f + extraPad);
                float hd = Mathf.Max(0.2f, cb.Size.y * 0.5f + extraPad);
                WorldObb2D obb = WorldObb2D.FromCenterExtentsYaw(cb.Center.x, cb.Center.y, hw, hd, cb.RotationY);
                if (obb.ContainsPoint(pt.x, pt.y, margin: 0f))
                    return true;
            }
        }
        return false;
    }

    private static bool IsPointInsideHelipad(Vector2 pt, SectorFeaturesData sf, float extraPad = 0f)
    {
        if (sf == null || sf.Helipads.Count == 0) return false;
        for (int hi = 0; hi < sf.Helipads.Count; hi++)
        {
            HelipadDef hp = sf.Helipads[hi];
            float r = Mathf.Max(0.2f, hp.Radius + extraPad);
            if ((pt - hp.Center).sqrMagnitude <= r * r)
                return true;
        }
        return false;
    }

    private static int PopulateSectorFeatures(
        Transform sfRoot,
        SectorFeaturesData sf,
        Terrain terrain,
        Dictionary<string, Material> mats,
        WorldPlacementRegistry registry,
        Dictionary<string, Bounds> modelBoundsCache)
    {
        if (sf == null || !sf.HasAny) return 0;
        string sceneName = EditorSceneManager.GetActiveScene().name;
        int placed = 0;
        int notWalkableArea = NavMesh.GetAreaFromName("Not Walkable");
        if (notWalkableArea < 0) notWalkableArea = 1;

        Material waterMat = mats.TryGetValue("Mat_Water_River", out Material wm) && wm != null
            ? wm
            : (mats.TryGetValue("Mat_Concrete", out Material cm) ? cm : null);

        // 1. Waterways (smooth water-surface mesh seated inside the carved riverbed + Not Walkable NavMeshModifier + MeshCollider)
        for (int wi = 0; wi < sf.Waterways.Count; wi++)
        {
            WaterwayDef ww = sf.Waterways[wi];
            if (ww.Points == null || ww.Points.Count < 2) continue;

            // Sample centerline every 2.0m with smooth mitered rightDir
            var rawPts = new List<Vector2>(ww.Points.Count);
            for (int i = 0; i < ww.Points.Count; i++)
            {
                if (rawPts.Count == 0 || Vector2.Distance(rawPts[rawPts.Count - 1], ww.Points[i]) >= 0.5f)
                    rawPts.Add(ww.Points[i]);
            }
            if (rawPts.Count < 2) continue;

            int segCount = rawPts.Count - 1;
            var segRights = new Vector2[segCount];
            for (int i = 0; i < segCount; i++)
            {
                Vector2 d = (rawPts[i + 1] - rawPts[i]).normalized;
                segRights[i] = new Vector2(d.y, -d.x);
            }

            var samples = new List<(Vector2 pt, Vector2 rightDir)>(256);
            for (int i = 0; i < segCount; i++)
            {
                Vector2 a = rawPts[i];
                Vector2 b = rawPts[i + 1];
                float len = Vector2.Distance(a, b);
                int steps = Mathf.Max(1, Mathf.CeilToInt(len / 2.0f));
                Vector2 rStart = segRights[i];
                Vector2 rEnd = segRights[i];
                if (i > 0)
                {
                    Vector2 m = (segRights[i - 1] + segRights[i]).normalized;
                    if (m.sqrMagnitude > 0.1f)
                        rStart = m * Mathf.Clamp(1f / Mathf.Max(0.55f, Vector2.Dot(m, segRights[i])), 1.0f, 1.55f);
                }
                if (i < segCount - 1)
                {
                    Vector2 m = (segRights[i] + segRights[i + 1]).normalized;
                    if (m.sqrMagnitude > 0.1f)
                        rEnd = m * Mathf.Clamp(1f / Mathf.Max(0.55f, Vector2.Dot(m, segRights[i])), 1.0f, 1.55f);
                }
                int kStart = (i == 0) ? 0 : 1;
                for (int k = kStart; k <= steps; k++)
                {
                    float t = k / (float)steps;
                    Vector2 p = Vector2.Lerp(a, b, t);
                    Vector2 r = (k == 0) ? rStart : (k == steps ? rEnd : segRights[i]);
                    samples.Add((p, r));
                }
            }
            if (samples.Count < 2) continue;

            float halfBankCheck = ww.Width * 0.5f + 6.0f;
            float channelMin = float.MaxValue;
            var bankHeights = new List<float>(samples.Count * 2);
            for (int k = 0; k < samples.Count; k++)
            {
                Vector2 p = samples[k].pt;
                Vector2 rn = samples[k].rightDir.sqrMagnitude > 1e-4f ? samples[k].rightDir.normalized : Vector2.right;
                float cy = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                if (cy < channelMin) channelMin = cy;
                Vector2 bL = p - rn * halfBankCheck;
                Vector2 bR = p + rn * halfBankCheck;
                bankHeights.Add(terrain.SampleHeight(new Vector3(bL.x, 0f, bL.y)));
                bankHeights.Add(terrain.SampleHeight(new Vector3(bR.x, 0f, bR.y)));
            }
            bankHeights.Sort();
            float bankMed = bankHeights[bankHeights.Count / 2];
            float bankP10 = bankHeights[Mathf.Clamp(bankHeights.Count / 10, 0, bankHeights.Count - 1)];
            float waterY = Mathf.Clamp(bankMed - 1.55f, channelMin + 1.15f, bankP10 - 0.35f);

            float halfW = ww.Width * 0.5f + 1.5f;
            const int crossSubdivs = 4;
            int vertsPerRow = crossSubdivs + 1;
            var verts = new List<Vector3>(samples.Count * vertsPerRow);
            var uvs = new List<Vector2>(samples.Count * vertsPerRow);
            var tris = new List<int>((samples.Count - 1) * crossSubdivs * 6);
            float distAccum = 0f;
            for (int k = 0; k < samples.Count; k++)
            {
                if (k > 0) distAccum += Vector2.Distance(samples[k - 1].pt, samples[k].pt);
                Vector2 c = samples[k].pt;
                Vector2 r = samples[k].rightDir;
                float v = distAccum * 0.16f;
                for (int q = 0; q <= crossSubdivs; q++)
                {
                    float frac = q / (float)crossSubdivs;
                    float lat = Mathf.Lerp(-halfW, halfW, frac);
                    Vector2 pt = c + r * lat;
                    verts.Add(new Vector3(pt.x, waterY, pt.y));
                    uvs.Add(new Vector2((lat + halfW) * 0.16f, v));
                }
            }
            for (int k = 0; k < samples.Count - 1; k++)
            {
                int a = k * vertsPerRow;
                int b = (k + 1) * vertsPerRow;
                for (int q = 0; q < crossSubdivs; q++)
                {
                    // Ensure upward (+Y) triangle winding regardless of polyline direction
                    Vector3 p0 = verts[a + q];
                    Vector3 p1 = verts[b + q];
                    Vector3 p2 = verts[b + q + 1];
                    if (Vector3.Cross(p1 - p0, p2 - p0).y >= 0f)
                    {
                        tris.Add(a + q); tris.Add(b + q); tris.Add(b + q + 1);
                        tris.Add(a + q); tris.Add(b + q + 1); tris.Add(a + q + 1);
                    }
                    else
                    {
                        tris.Add(a + q); tris.Add(b + q + 1); tris.Add(b + q);
                        tris.Add(a + q); tris.Add(a + q + 1); tris.Add(b + q + 1);
                    }
                }
            }

            Mesh waterMesh = new Mesh { name = $"Waterway_{ww.Id}_3D" };
            if (verts.Count > 65000) waterMesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            waterMesh.SetVertices(verts);
            waterMesh.SetUVs(0, uvs);
            waterMesh.SetTriangles(tris, 0);
            waterMesh.RecalculateNormals();
            waterMesh.RecalculateBounds();

            string meshPath = $"{MatRoot}/Mesh_Waterway_{ww.Id}_{sceneName}.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(meshPath) != null) AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(waterMesh, meshPath);

            var waterGo = new GameObject($"Waterway_{ww.Id}_3D");
            waterGo.transform.SetParent(sfRoot, false);
            waterGo.AddComponent<MeshFilter>().sharedMesh = waterMesh;
            MeshRenderer mr = waterGo.AddComponent<MeshRenderer>();
            if (waterMat != null) mr.sharedMaterial = waterMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            // MeshCollider required so NavMeshSurface (PhysicsColliders) stamps the river channel Not Walkable!
            MeshCollider mc = waterGo.AddComponent<MeshCollider>();
            mc.sharedMesh = waterMesh;
            NavMeshModifier mod = waterGo.AddComponent<NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = notWalkableArea;
            mod.ignoreFromBuild = false;
            mod.applyToChildren = true;
            MarkStaticModule(waterGo);
            Debug.Log($"[WorldCompilerEditor] Waterway '{ww.Id}' compiled at waterY={waterY:F2}m (channelMin={channelMin:F2}m, bankMed={bankMed:F2}m, bankP10={bankP10:F2}m).");
            placed++;
        }

        // 2. Bridges (visual FBX scaled cleanly along Z + smooth walkable BoxCollider deck & ramps + Not Walkable side guardrails)
        void AddBridgeRamp(Transform bridgeRoot, string rName, float zDeckEdge, float zOuterSign, float lowYWorld, float deckYWorld, float rampWidth)
        {
            const float rampLenXZ = 3.5f;
            const float thick = 0.24f;
            float lowLocalY = lowYWorld - deckYWorld;
            float zOuter = zDeckEdge + zOuterSign * rampLenXZ;
            Vector3 pDeck = new Vector3(0f, 0f, zDeckEdge);
            Vector3 pLow = new Vector3(0f, lowLocalY, zOuter);
            Vector3 along = pLow - pDeck;
            float len = along.magnitude;
            Vector3 fwd = along / Mathf.Max(0.001f, len);
            Vector3 up = Vector3.Cross(fwd, Vector3.right);
            if (up.y < 0f) up = -up;
            up.Normalize();
            var rampGo = new GameObject(rName);
            rampGo.transform.SetParent(bridgeRoot, false);
            rampGo.transform.localPosition = 0.5f * (pDeck + pLow) - up * (thick * 0.5f);
            rampGo.transform.localRotation = Quaternion.LookRotation(fwd, up);
            BoxCollider bc = rampGo.AddComponent<BoxCollider>();
            bc.size = new Vector3(rampWidth, thick, len + 0.15f);
            MarkStaticModule(rampGo);
        }

        for (int bi = 0; bi < sf.Bridges.Count; bi++)
        {
            BridgeDef br = sf.Bridges[bi];
            Vector2 mid = (br.Start + br.End) * 0.5f;
            Vector2 delta = br.End - br.Start;
            float spanLen = delta.magnitude;
            if (spanLen < 2.0f) continue;
            Vector2 dir = delta / spanLen;
            float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

            float yStart = terrain.SampleHeight(new Vector3(br.Start.x, 0f, br.Start.y));
            float yEnd = terrain.SampleHeight(new Vector3(br.End.x, 0f, br.End.y));
            float deckY = Mathf.Max(yStart, yEnd) + 0.14f;

            bool isMainBridge = br.Width >= 7.0f || br.Id.IndexOf("schleuse", StringComparison.OrdinalIgnoreCase) >= 0;
            string bridgeFbx = isMainBridge
                ? $"{LandmarkRoot}/Landmark_S03_Bridge_Schleuse.fbx"
                : $"{LandmarkRoot}/Landmark_S03_Bridge_NordSteg.fbx";
            float nominalLen = isMainBridge ? 54.0f : 55.0f;
            float scaleZ = spanLen / nominalLen;

            var bridgeRoot = new GameObject($"Bridge_{br.Id}");
            bridgeRoot.transform.SetParent(sfRoot, false);
            bridgeRoot.transform.position = new Vector3(mid.x, deckY, mid.y);
            bridgeRoot.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            if (File.Exists(bridgeFbx))
            {
                GameObject vis = SpawnModule(bridgeFbx, $"BridgeVisual_{br.Id}", bridgeRoot.transform, Vector3.zero, Quaternion.identity, mats, addCollider: false);
                vis.transform.localScale = new Vector3(1f, 1f, scaleZ);
                MarkStaticModule(vis);
            }
            else
            {
                Debug.LogWarning($"[WorldCompilerEditor] Bridge FBX not found yet: {bridgeFbx}");
            }

            float deckColWidth = Mathf.Max(2.0f, br.Width - 0.6f);
            var deckGo = new GameObject($"BridgeDeck_{br.Id}");
            deckGo.transform.SetParent(bridgeRoot.transform, false);
            deckGo.transform.localPosition = new Vector3(0f, -0.15f, 0f);
            BoxCollider deckCol = deckGo.AddComponent<BoxCollider>();
            deckCol.size = new Vector3(deckColWidth, 0.30f, spanLen + 1.2f);
            MarkStaticModule(deckGo);

            // Smooth approach ramps connecting terrain/roadbed up onto deckY at both abutments
            AddBridgeRamp(bridgeRoot.transform, $"BridgeRamp_Start_{br.Id}", -spanLen * 0.5f, -1f, yStart - 0.15f, deckY, deckColWidth);
            AddBridgeRamp(bridgeRoot.transform, $"BridgeRamp_End_{br.Id}", spanLen * 0.5f, 1f, yEnd - 0.15f, deckY, deckColWidth);

            // Side guardrail colliders (leave roadway center 100% open for players, zombies & ex_loud_schleuse!)
            for (int side = -1; side <= 1; side += 2)
            {
                float lat = side * (br.Width * 0.5f - 0.18f);
                var railGo = new GameObject($"BridgeRail_{(side < 0 ? "L" : "R")}_{br.Id}");
                railGo.transform.SetParent(bridgeRoot.transform, false);
                railGo.transform.localPosition = new Vector3(lat, 0.675f, 0f);
                BoxCollider railCol = railGo.AddComponent<BoxCollider>();
                railCol.size = new Vector3(0.35f, 1.35f, spanLen);
                MarkNotWalkableNavMeshModifier(railGo);
                MarkStaticModule(railGo);

                Vector2 sideWorld = mid + new Vector2(dir.y, -dir.x) * lat;
                WorldObb2D sideObb = WorldObb2D.FromCenterExtentsYaw(sideWorld.x, sideWorld.y, 0.55f, spanLen * 0.5f, yaw);
                registry.Register(railGo.name, in sideObb, PlacementCategory.StructureProp);
            }

            MarkStaticModule(bridgeRoot);
            placed++;
        }

        // 3. Clarifier Basins (4x circular + 2x rectangular)
        for (int ci = 0; ci < sf.ClarifierBasins.Count; ci++)
        {
            ClarifierBasinDef cb = sf.ClarifierBasins[ci];
            float terY = terrain.SampleHeight(new Vector3(cb.Center.x, 0f, cb.Center.y));
            bool isCircular = string.Equals(cb.Kind, "circular", StringComparison.OrdinalIgnoreCase);
            string fbx = isCircular
                ? $"{LandmarkRoot}/Landmark_S03_ClarifierRound_29m.fbx"
                : $"{LandmarkRoot}/Landmark_S03_ClarifierRect_26x13m.fbx";
            float rotY = isCircular ? cb.BridgeAngleDeg : cb.RotationY;
            string goName = $"ClarifierBasin_{cb.Id}";

            if (File.Exists(fbx))
            {
                GameObject basinGo = SpawnModule(fbx, goName, sfRoot, new Vector3(cb.Center.x, terY, cb.Center.y), Quaternion.Euler(0f, rotY, 0f), mats, addCollider: true);
                MarkStaticModule(basinGo);
            }
            else
            {
                var stub = new GameObject(goName);
                stub.transform.SetParent(sfRoot, false);
                stub.transform.position = new Vector3(cb.Center.x, terY, cb.Center.y);
                Debug.LogWarning($"[WorldCompilerEditor] Clarifier basin FBX not found yet: {fbx}");
            }

            WorldObb2D basinObb = isCircular
                ? WorldObb2D.FromAxisAligned(cb.Center.x, cb.Center.y, cb.Radius + 0.5f, cb.Radius + 0.5f)
                : WorldObb2D.FromCenterExtentsYaw(cb.Center.x, cb.Center.y, cb.Size.x * 0.5f + 0.4f, cb.Size.y * 0.5f + 0.4f, rotY);
            registry.Register(goName, in basinObb, PlacementCategory.PoiBuilding);
            placed++;
        }

        // 4. Helipads (e.g. hp_st_elisabeth: Landmark_S04_Helipad_31m.fbx, deckY = terrainY + 0.28m)
        for (int hi = 0; hi < sf.Helipads.Count; hi++)
        {
            HelipadDef hp = sf.Helipads[hi];
            float terY = terrain.SampleHeight(new Vector3(hp.Center.x, 0f, hp.Center.y));
            string fbx = $"{LandmarkRoot}/Landmark_S04_Helipad_31m.fbx";
            string goName = $"Helipad_{hp.Id}";

            GameObject hpGo;
            if (File.Exists(fbx))
            {
                // Visual-only FBX (addCollider: false) so perimeter light/curb trim never blocks the smooth cardinal NavMesh ramps below.
                hpGo = SpawnModule(fbx, goName, sfRoot, new Vector3(hp.Center.x, terY, hp.Center.y), Quaternion.identity, mats, addCollider: false);
                MarkStaticModule(hpGo);
            }
            else
            {
                hpGo = new GameObject(goName);
                hpGo.transform.SetParent(sfRoot, false);
                hpGo.transform.position = new Vector3(hp.Center.x, terY, hp.Center.y);
                Debug.LogWarning($"[WorldCompilerEditor] Helipad FBX not found yet: {fbx}");
            }

            // Invisible smooth NavMesh deck & 4 cardinal approach ramps (zero MeshRenderers, exact 0.28m deck height)
            // so NavMeshSurface (0.08m) bakes seamless PathComplete connectivity onto ex_loud_helipad from all sides.
            const float deckLocalY = 0.28f;
            const float deckThick = 0.30f;
            void AddDeckSlab(string dName, float sizeX, float sizeZ)
            {
                var deckGo = new GameObject(dName);
                deckGo.transform.SetParent(hpGo.transform, false);
                deckGo.transform.localPosition = new Vector3(0f, deckLocalY - deckThick * 0.5f, 0f);
                BoxCollider dc = deckGo.AddComponent<BoxCollider>();
                dc.size = new Vector3(sizeX, deckThick, sizeZ);
                MarkStaticModule(deckGo);
            }
            float innerSq = Mathf.Max(8f, (hp.Radius - 5.5f) * 2f);
            float armLen = Mathf.Max(innerSq, (hp.Radius - 1.0f) * 2f);
            AddDeckSlab($"HelipadDeck_{hp.Id}", innerSq, innerSq);
            AddDeckSlab($"HelipadDeckArmEW_{hp.Id}", armLen, 5.2f);
            AddDeckSlab($"HelipadDeckArmNS_{hp.Id}", 5.2f, armLen);

            const float rampWidth = 4.4f;
            const float rampLenXZ = 3.6f;
            const float rampThick = 0.20f;
            (string code, Vector2 dir)[] cardinalDirs =
            {
                ("N", Vector2.up),
                ("S", Vector2.down),
                ("E", Vector2.right),
                ("W", Vector2.left),
            };
            foreach (var cd in cardinalDirs)
            {
                Vector3 pIn = new Vector3(cd.dir.x * (hp.Radius - rampLenXZ * 0.5f), deckLocalY, cd.dir.y * (hp.Radius - rampLenXZ * 0.5f));
                Vector3 pOut = new Vector3(cd.dir.x * (hp.Radius + rampLenXZ * 0.5f), -0.12f, cd.dir.y * (hp.Radius + rampLenXZ * 0.5f));
                Vector3 along = pOut - pIn;
                float len = along.magnitude;
                Vector3 fwd = along / Mathf.Max(0.001f, len);
                Vector3 right = new Vector3(cd.dir.y, 0f, -cd.dir.x);
                Vector3 up = Vector3.Cross(fwd, right);
                if (up.y < 0f) up = -up;
                up.Normalize();

                var rampGo = new GameObject($"HelipadRamp_{cd.code}_{hp.Id}");
                rampGo.transform.SetParent(hpGo.transform, false);
                rampGo.transform.localPosition = 0.5f * (pIn + pOut) - up * (rampThick * 0.5f);
                rampGo.transform.localRotation = Quaternion.LookRotation(fwd, up);
                BoxCollider rCol = rampGo.AddComponent<BoxCollider>();
                rCol.size = new Vector3(rampWidth, rampThick, len + 0.10f);
                MarkStaticModule(rampGo);
            }

            WorldObb2D hpObb = WorldObb2D.FromAxisAligned(hp.Center.x, hp.Center.y, hp.Radius + 1.0f, hp.Radius + 1.0f);
            registry.Register(goName, in hpObb, PlacementCategory.PoiBuilding);
            placed++;
        }

        return placed;
    }

    private static List<WorldObb2D> CollectShrunkV4BuildingObbs(Dictionary<string, object> world, float insetMeters)
    {
        var list = new List<WorldObb2D>();
        if (world == null) return list;
        void AddFromList(string listKey)
        {
            if (!world.TryGetValue(listKey, out object lObj) || !(lObj is List<object> bList)) return;
            foreach (object bo in bList)
            {
                if (!(bo is Dictionary<string, object> bd)) continue;
                if (!bd.TryGetValue("center", out object cObj) || !(cObj is List<object> cArr) || cArr.Count < 2) continue;
                if (!bd.TryGetValue("footprintMeters", out object fpObj) || !(fpObj is List<object> fpArr) || fpArr.Count < 2) continue;
                float cx = Num(cArr[0]);
                float cz = Num(cArr[1]);
                float hw = Mathf.Max(0.10f, Num(fpArr[0]) * 0.5f - insetMeters);
                float hd = Mathf.Max(0.10f, Num(fpArr[1]) * 0.5f - insetMeters);
                float rotY = bd.TryGetValue("rotationY", out object rObj) && rObj != null ? Num(rObj) : 0f;
                list.Add(WorldObb2D.FromCenterExtentsYaw(cx, cz, hw, hd, rotY));
            }
        }
        AddFromList("pois");
        AddFromList("archetypeBuildings");
        return list;
    }

    private static List<int> FilterTrianglesOutsideObbs(List<Vector3> verts, List<int> tris, List<WorldObb2D> obbs)
    {
        if (obbs == null || obbs.Count == 0 || tris == null || tris.Count < 3) return tris;
        var filtered = new List<int>(tris.Count);
        for (int ti = 0; ti + 2 < tris.Count; ti += 3)
        {
            int i0 = tris[ti], i1 = tris[ti + 1], i2 = tris[ti + 2];
            float cx = (verts[i0].x + verts[i1].x + verts[i2].x) * (1f / 3f);
            float cz = (verts[i0].z + verts[i1].z + verts[i2].z) * (1f / 3f);
            bool inside = false;
            for (int bi = 0; bi < obbs.Count; bi++)
            {
                WorldObb2D obb = obbs[bi];
                if (obb.ContainsPoint(cx, cz, margin: 0f))
                {
                    inside = true;
                    break;
                }
            }
            if (!inside)
            {
                filtered.Add(i0);
                filtered.Add(i1);
                filtered.Add(i2);
            }
        }
        return filtered;
    }

    private static int BuildCurbsMeshForRoads(
        Transform parent,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        Terrain terrain,
        List<(float cx, float cz, float hw, float hd)> poiRects,
        List<(Vector2 pos, float radius)> drivewayCutouts,
        List<(Vector2 a, Vector2 b, float halfWidth)> drivewayPaints,
        List<(Vector2 pos, float radius)> blockedSpecialZones,
        float curbHeight,
        float curbWidth,
        Material curbMat,
        List<(Vector2 a, Vector2 b, float halfWidth, string matKey, float uvScale)> v4AccessDriveways = null,
        List<WorldObb2D> v4BuildingObbs = null,
        SectorFeaturesData sectorFeatures = null)
    {
        var verts = new List<Vector3>(8192);
        var uvs = new List<Vector2>(8192);
        var tris = new List<int>(24576);

        static Vector2 Slerp2D(Vector2 fromDir, Vector2 toDir, float t)
        {
            float angA = Mathf.Atan2(fromDir.y, fromDir.x);
            float angB = Mathf.Atan2(toDir.y, toDir.x);
            float delta = Mathf.DeltaAngle(angA * Mathf.Rad2Deg, angB * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            float ang = angA + delta * t;
            return new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
        }

        void EmitRibbon(List<(Vector2 pt, Vector2 rightDir)> run)
        {
            if (run.Count < 2) return;
            var cumDist = new float[run.Count];
            cumDist[0] = 0f;
            for (int k = 1; k < run.Count; k++)
            {
                cumDist[k] = cumDist[k - 1] + Vector2.Distance(run[k - 1].pt, run[k].pt);
            }
            float totalLen = cumDist[run.Count - 1];
            if (totalLen < 2.2f) return; // Skip tiny isolated curb stubs

            // Build tapered profile with smooth 0.55m drop-ramps flush up to driveways & intersections (BUG-016)
            float rampLen = Mathf.Min(0.55f, totalLen * 0.30f);
            float endRampStart = totalLen - rampLen;
            var profile = new List<(Vector2 pt, Vector2 rightDir, float hFactor)>(run.Count + 4);

            void AddProfileSample(Vector2 pt, Vector2 rDir, float s)
            {
                float dEdge = Mathf.Min(s, totalLen - s);
                float h = rampLen > 1e-4f ? Mathf.Clamp01(dEdge / rampLen) : 1f;
                if (profile.Count > 0 && Vector2.Distance(profile[profile.Count - 1].pt, pt) < 0.03f)
                {
                    return;
                }
                profile.Add((pt, rDir.normalized, h));
            }

            AddProfileSample(run[0].pt, run[0].rightDir, 0f);
            for (int k = 1; k < run.Count; k++)
            {
                float sPrev = cumDist[k - 1];
                float sCurr = cumDist[k];
                float segD = sCurr - sPrev;
                if (segD > 1e-4f)
                {
                    if (sPrev < rampLen - 0.05f && sCurr > rampLen + 0.05f)
                    {
                        float t = (rampLen - sPrev) / segD;
                        AddProfileSample(Vector2.Lerp(run[k - 1].pt, run[k].pt, t), Slerp2D(run[k - 1].rightDir, run[k].rightDir, t), rampLen);
                    }
                    if (sPrev < endRampStart - 0.05f && sCurr > endRampStart + 0.05f)
                    {
                        float t = (endRampStart - sPrev) / segD;
                        AddProfileSample(Vector2.Lerp(run[k - 1].pt, run[k].pt, t), Slerp2D(run[k - 1].rightDir, run[k].rightDir, t), endRampStart);
                    }
                }
                AddProfileSample(run[k].pt, run[k].rightDir, sCurr);
            }

            if (profile.Count < 2) return;

            float hw = curbWidth * 0.5f;
            float distAccum = 0f;
            int baseStart = verts.Count;

            for (int k = 0; k < profile.Count; k++)
            {
                if (k > 0) distAccum += Vector2.Distance(profile[k - 1].pt, profile[k].pt);
                Vector2 p = profile[k].pt;
                Vector2 r = profile[k].rightDir;
                Vector2 left2 = p - r * hw;
                Vector2 right2 = p + r * hw;
                float yBase = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                float yBot = yBase - 0.14f;
                float yTop = yBase + Mathf.Lerp(-0.01f, curbHeight, profile[k].hFactor);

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

            for (int k = 0; k < profile.Count - 1; k++)
            {
                int a = baseStart + k * 4;
                int b = baseStart + (k + 1) * 4;
                // Left side face
                tris.Add(a + 0); tris.Add(b + 0); tris.Add(b + 1);
                tris.Add(a + 0); tris.Add(b + 1); tris.Add(a + 1);
                // Top face
                tris.Add(a + 1); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(a + 1); tris.Add(b + 2); tris.Add(a + 2);
                // Right side face
                tris.Add(a + 2); tris.Add(b + 2); tris.Add(b + 3);
                tris.Add(a + 2); tris.Add(b + 3); tris.Add(a + 3);
            }

            // Solid start & end cap quads so curb ends never appear hollow
            int s0 = baseStart;
            tris.Add(s0 + 0); tris.Add(s0 + 1); tris.Add(s0 + 2);
            tris.Add(s0 + 0); tris.Add(s0 + 2); tris.Add(s0 + 3);

            int e0 = baseStart + (profile.Count - 1) * 4;
            tris.Add(e0 + 0); tris.Add(e0 + 2); tris.Add(e0 + 1);
            tris.Add(e0 + 0); tris.Add(e0 + 3); tris.Add(e0 + 2);
        }

        int ribbonCount = 0;
        const float stepLen = 0.50f;
        const float innerCornerFilletRadius = 1.2f;
        float halfCurb = curbWidth * 0.5f;

        bool IsCurbSampleBlocked(int selfRoadIdx, Vector2 p, Vector2 rightDir)
        {
            Vector2 edgeL = p - rightDir * halfCurb;
            Vector2 edgeR = p + rightDir * halfCurb;

            for (int oi = 0; oi < roads.Count; oi++)
            {
                var other = roads[oi];
                float roadHalfW = other.width * 0.5f;
                float centerLimit = oi == selfRoadIdx
                    ? roadHalfW + halfCurb - 0.04f
                    : roadHalfW + 1.8f;
                float edgeLimit = roadHalfW - 0.04f;

                for (int j = 0; j < other.pts.Count - 1; j++)
                {
                    Vector2 sa = other.pts[j];
                    Vector2 sb = other.pts[j + 1];
                    if (DistToSegment2D(p, sa, sb) < centerLimit) return true;
                    if (DistToSegment2D(edgeL, sa, sb) < edgeLimit) return true;
                    if (DistToSegment2D(edgeR, sa, sb) < edgeLimit) return true;
                }
            }

            foreach (var bz in blockedSpecialZones)
            {
                if (bz.radius > 20f && Vector2.Distance(p, bz.pos) < bz.radius) return true;
            }

            if (drivewayPaints != null)
            {
                foreach (var dw in drivewayPaints)
                {
                    if (DistToSegment2D(p, dw.a, dw.b) < dw.halfWidth + 0.04f) return true;
                }
            }
            else
            {
                foreach (var dc in drivewayCutouts)
                {
                    if (Vector2.Distance(p, dc.pos) < dc.radius) return true;
                }
            }
            if (v4AccessDriveways != null)
            {
                foreach (var ad in v4AccessDriveways)
                {
                    if (DistToSegment2D(p, ad.a, ad.b) < ad.halfWidth + 0.04f) return true;
                }
            }

            if (!IsClearOfPoisOnly(p.x, p.y, poiRects, -1.5f))
            {
                return true;
            }
            if (IsPointInsideWaterway(p, sectorFeatures, 0.5f))
            {
                return true;
            }

            return false;
        }

        for (int ri = 0; ri < roads.Count; ri++)
        {
            var rd = roads[ri];
            if (rd.kind != "main_road" && rd.kind != "side_street") continue;
            float offset = rd.width * 0.5f + halfCurb;

            // Filter consecutive duplicate points so every segment has positive length
            var pts = new List<Vector2>(rd.pts.Count);
            for (int i = 0; i < rd.pts.Count; i++)
            {
                if (pts.Count == 0 || Vector2.Distance(pts[pts.Count - 1], rd.pts[i]) >= 0.5f)
                {
                    pts.Add(rd.pts[i]);
                }
            }
            int segCount = pts.Count - 1;
            if (segCount <= 0) continue;

            var segDirs = new Vector2[segCount];
            var segRights = new Vector2[segCount];
            var segLens = new float[segCount];
            for (int i = 0; i < segCount; i++)
            {
                segLens[i] = Vector2.Distance(pts[i], pts[i + 1]);
                segDirs[i] = (pts[i + 1] - pts[i]) / Mathf.Max(0.001f, segLens[i]);
                segRights[i] = new Vector2(segDirs[i].y, -segDirs[i].x);
            }

            for (int sideSign = -1; sideSign <= 1; sideSign += 2)
            {
                var trimStart = new float[segCount];
                var trimEnd = new float[segCount];
                var cornerHasArc = new bool[segCount];
                var cornerCenter = new Vector2[segCount];
                var cornerRadius = new float[segCount];
                var cornerStartVec = new Vector2[segCount];
                var cornerEndVec = new Vector2[segCount];
                var cornerIsInner = new bool[segCount];
                var cornerTheta = new float[segCount];

                for (int k = 1; k < segCount; k++)
                {
                    Vector2 dir0 = segDirs[k - 1];
                    Vector2 dir1 = segDirs[k];
                    Vector2 out0 = segRights[k - 1] * sideSign;
                    Vector2 out1 = segRights[k] * sideSign;
                    float dot = Mathf.Clamp(Vector2.Dot(dir0, dir1), -1f, 1f);
                    float theta = Mathf.Acos(dot);
                    if (theta < 0.03f || theta > 2.95f) continue;

                    float cross = dir0.x * dir1.y - dir0.y * dir1.x;
                    bool isInner = (sideSign * cross) < 0f;
                    cornerTheta[k] = theta;
                    cornerIsInner[k] = isInner;

                    if (isInner)
                    {
                        float tanHalf = Mathf.Tan(theta * 0.5f);
                        float maxSafeTrim = Mathf.Min(segLens[k - 1], segLens[k]) * 0.42f;
                        float desiredTrim = (offset + innerCornerFilletRadius) * tanHalf;
                        float trim = Mathf.Min(desiredTrim, maxSafeTrim);
                        trimEnd[k - 1] = trim;
                        trimStart[k] = trim;

                        float rEff = Mathf.Max(0f, (trim / Mathf.Max(0.001f, tanHalf)) - offset);
                        if (rEff > 0.15f)
                        {
                            Vector2 t0 = pts[k] + out0 * offset - dir0 * trim;
                            cornerHasArc[k] = true;
                            cornerCenter[k] = t0 + out0 * rEff;
                            cornerRadius[k] = rEff;
                            cornerStartVec[k] = -out0;
                            cornerEndVec[k] = -out1;
                        }
                    }
                    else
                    {
                        // Outer bend wraps cleanly around vertex pts[k] at exact road edge offset
                        cornerHasArc[k] = true;
                        cornerCenter[k] = pts[k];
                        cornerRadius[k] = offset;
                        cornerStartVec[k] = out0;
                        cornerEndVec[k] = out1;
                    }
                }

                // Assemble continuous side polyline (straight segments + rounded corner arcs)
                var polylineSamples = new List<(Vector2 pt, Vector2 rightDir)>(256);
                void AddSample(Vector2 pt, Vector2 rDir)
                {
                    if (polylineSamples.Count > 0 && Vector2.Distance(polylineSamples[polylineSamples.Count - 1].pt, pt) < 0.08f)
                    {
                        return;
                    }
                    polylineSamples.Add((pt, rDir));
                }

                for (int i = 0; i < segCount; i++)
                {
                    if (segLens[i] < 0.5f) continue;
                    Vector2 outNorm = segRights[i] * sideSign;
                    float usableStart = trimStart[i];
                    float usableEnd = segLens[i] - trimEnd[i];
                    if (usableEnd > usableStart + 0.1f)
                    {
                        Vector2 segA = pts[i] + segDirs[i] * usableStart + outNorm * offset;
                        Vector2 segB = pts[i] + segDirs[i] * usableEnd + outNorm * offset;
                        float usableLen = usableEnd - usableStart;
                        int steps = Mathf.Max(1, Mathf.CeilToInt(usableLen / stepLen));
                        for (int s = 0; s <= steps; s++)
                        {
                            float t = s / (float)steps;
                            AddSample(Vector2.Lerp(segA, segB, t), segRights[i]);
                        }
                    }

                    int nextCorner = i + 1;
                    if (nextCorner < segCount && cornerHasArc[nextCorner])
                    {
                        float arcLen = cornerRadius[nextCorner] * cornerTheta[nextCorner];
                        int arcSteps = Mathf.Clamp(Mathf.CeilToInt(arcLen / 0.75f), 3, 12);
                        for (int aIdx = 1; aIdx < arcSteps; aIdx++)
                        {
                            float u = aIdx / (float)arcSteps;
                            Vector2 radDir = Slerp2D(cornerStartVec[nextCorner], cornerEndVec[nextCorner], u);
                            Vector2 arcPt = cornerCenter[nextCorner] + radDir * cornerRadius[nextCorner];
                            Vector2 outU = cornerIsInner[nextCorner] ? -radDir : radDir;
                            Vector2 rightU = outU * sideSign;
                            AddSample(arcPt, rightU);
                        }
                    }
                }

                // Split continuous side polyline at intersections, driveways, plazas, POIs & self-overlaps
                var currentRun = new List<(Vector2 pt, Vector2 rightDir)>();
                for (int idx = 0; idx < polylineSamples.Count; idx++)
                {
                    var sample = polylineSamples[idx];
                    if (IsCurbSampleBlocked(ri, sample.pt, sample.rightDir))
                    {
                        if (currentRun.Count >= 2) { EmitRibbon(currentRun); ribbonCount++; }
                        currentRun.Clear();
                    }
                    else
                    {
                        currentRun.Add(sample);
                    }
                }
                if (currentRun.Count >= 2) { EmitRibbon(currentRun); ribbonCount++; }
            }
        }

        if (v4BuildingObbs != null && v4BuildingObbs.Count > 0)
        {
            tris = FilterTrianglesOutsideObbs(verts, tris, v4BuildingObbs);
        }
        if (sectorFeatures != null && sectorFeatures.Waterways.Count > 0 && tris.Count >= 3)
        {
            var wwFiltered = new List<int>(tris.Count);
            for (int ti = 0; ti + 2 < tris.Count; ti += 3)
            {
                int i0 = tris[ti], i1 = tris[ti + 1], i2 = tris[ti + 2];
                Vector2 cen = new Vector2(
                    (verts[i0].x + verts[i1].x + verts[i2].x) * (1f / 3f),
                    (verts[i0].z + verts[i1].z + verts[i2].z) * (1f / 3f));
                if (!IsPointInsideWaterway(cen, sectorFeatures, -1.0f))
                {
                    wwFiltered.Add(i0); wwFiltered.Add(i1); wwFiltered.Add(i2);
                }
            }
            tris = wwFiltered;
        }
        if (verts.Count == 0 || tris.Count == 0) return 0;

        Mesh mesh = new Mesh { name = "ProceduralCurbs_AllRoads" };
        if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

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

    /// <summary>
    /// Pipeline v3 (AP 4): Generates razor-sharp terrain-conforming 3D surface meshes for:
    ///   - Roads (asphalt / cobble, strictly to inner curb edge, subtle crown, zero Z-fighting)
    ///   - Alleys &amp; Plazas (cobblestone / sidewalk concrete)
    ///   - Sidewalks (closed corners, zero carriageway intrusion, drainage tilt)
    ///   - LawnEdging (0.14m flat concrete lawn border along sidewalk outer edge)
    ///   - Driveways (Mat_DrivewayPavers + 0.12m granite edging strips)
    /// All walkable surfaces carry MeshColliders with &lt;= 7cm steps for 100% NavMesh walkability.
    /// </summary>
    private static int BuildSharpSurfaceMeshes(
        Transform parent,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        Terrain terrain,
        List<(float cx, float cz, float hw, float hd)> poiRects,
        List<(Vector2 a, Vector2 b, float halfWidth)> drivewayPaints,
        List<(Vector2 a, Vector2 b, float halfWidth)> walkwayPaints,
        float curbWidth,
        Dictionary<string, Material> mats,
        bool isPipelineV4 = false,
        List<Dictionary<string, object>> v4PavedZonesJson = null,
        List<(Vector2 a, Vector2 b, float halfWidth, string matKey, float uvScale)> v4AccessDriveways = null,
        List<(List<Vector2> pts, float halfWidth)> walkwayPolylines = null,
        Dictionary<string, object> world = null,
        List<WorldObb2D> v4BuildingObbs = null,
        SectorFeaturesData sectorFeatures = null)
    {
        string sceneName = EditorSceneManager.GetActiveScene().name;
        int createdMeshes = 0;
        List<WorldObb2D> surfaceClipObbs = isPipelineV4
            ? (v4BuildingObbs ?? CollectShrunkV4BuildingObbs(world, 0.10f))
            : null;

        GameObject SaveAndAttachMesh(string goName, string assetSuffix, List<Vector3> verts, List<Vector2> uvs, List<int> tris, Material mat, bool addCollider, bool castShadows, bool clipWaterway = false, bool clipClarifierBasins = false, bool clipBuildings = true, bool clipHelipads = false)
        {
            if (clipBuildings && isPipelineV4 && surfaceClipObbs != null && surfaceClipObbs.Count > 0)
            {
                tris = FilterTrianglesOutsideObbs(verts, tris, surfaceClipObbs);
            }
            if ((clipWaterway || clipClarifierBasins || clipHelipads) && sectorFeatures != null && sectorFeatures.HasAny && tris.Count >= 3)
            {
                var sfFiltered = new List<int>(tris.Count);
                for (int ti = 0; ti + 2 < tris.Count; ti += 3)
                {
                    int i0 = tris[ti], i1 = tris[ti + 1], i2 = tris[ti + 2];
                    Vector2 cen = new Vector2(
                        (verts[i0].x + verts[i1].x + verts[i2].x) * (1f / 3f),
                        (verts[i0].z + verts[i1].z + verts[i2].z) * (1f / 3f));
                    if (clipWaterway && IsPointInsideWaterway(cen, sectorFeatures, -1.0f)) continue;
                    if (clipClarifierBasins && IsPointInsideClarifierBasin(cen, sectorFeatures, -0.05f)) continue;
                    if (clipHelipads && IsPointInsideHelipad(cen, sectorFeatures, -0.15f)) continue;
                    sfFiltered.Add(i0); sfFiltered.Add(i1); sfFiltered.Add(i2);
                }
                tris = sfFiltered;
            }
            if (verts.Count == 0 || tris.Count == 0) return null;
            Mesh mesh = new Mesh { name = goName };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            string meshPath = $"{MatRoot}/Mesh_{assetSuffix}_{sceneName}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null) AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(mesh, meshPath);

            var go = new GameObject(goName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            if (addCollider)
            {
                MeshCollider mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
            }
            MarkStaticModule(go);
            createdMeshes++;
            return go;
        }

        // Collect Plaza bounding rects for Map02 Marktplatz
        var plazaRects = new List<(float minX, float maxX, float minZ, float maxZ)>();
        foreach (var rd in roads)
        {
            if (rd.kind != "plaza" || rd.pts.Count < 2) continue;
            float hw = rd.width * 0.5f;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (Vector2 p in rd.pts)
            {
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.y < minZ) minZ = p.y;
                if (p.y > maxZ) maxZ = p.y;
            }
            plazaRects.Add((minX - hw, maxX + hw, minZ - hw, maxZ + hw));
        }

        bool IsInsideAnyPlaza(Vector2 pt, float pad = 0f)
        {
            for (int i = 0; i < plazaRects.Count; i++)
            {
                var r = plazaRects[i];
                if (pt.x >= r.minX - pad && pt.x <= r.maxX + pad && pt.y >= r.minZ - pad && pt.y <= r.maxZ + pad)
                {
                    return true;
                }
            }
            return false;
        }

        // Helper: emit a terrain-following strip with 5-vertex crowned cross-section (skirtL, edgeL, center, edgeR, skirtR)
        void EmitCrownedStrip(
            List<Vector3> verts, List<Vector2> uvs, List<int> tris,
            List<(Vector2 pt, Vector2 rightDir)> samples,
            float halfW, float edgeOffY, float crownOffY, float skirtDropY, float uvScale)
        {
            if (samples.Count < 2) return;
            int baseIdx = verts.Count;
            float distAccum = 0f;
            for (int k = 0; k < samples.Count; k++)
            {
                if (k > 0) distAccum += Vector2.Distance(samples[k - 1].pt, samples[k].pt);
                Vector2 c = samples[k].pt;
                Vector2 r = samples[k].rightDir;
                Vector2 pL = c - r * halfW;
                Vector2 pR = c + r * halfW;

                float yL = terrain.SampleHeight(new Vector3(pL.x, 0f, pL.y));
                float yC = terrain.SampleHeight(new Vector3(c.x, 0f, c.y));
                float yR = terrain.SampleHeight(new Vector3(pR.x, 0f, pR.y));

                verts.Add(new Vector3(pL.x, yL - skirtDropY, pL.y)); // 0: left skirt bottom
                verts.Add(new Vector3(pL.x, yL + edgeOffY, pL.y));   // 1: left top edge
                verts.Add(new Vector3(c.x,  yC + crownOffY, c.y));   // 2: center crown
                verts.Add(new Vector3(pR.x, yR + edgeOffY, pR.y));   // 3: right top edge
                verts.Add(new Vector3(pR.x, yR - skirtDropY, pR.y)); // 4: right skirt bottom

                float v = distAccum * uvScale;
                float uSpan = halfW * 2f * uvScale;
                uvs.Add(new Vector2(-0.1f, v));
                uvs.Add(new Vector2(0f, v));
                uvs.Add(new Vector2(uSpan * 0.5f, v));
                uvs.Add(new Vector2(uSpan, v));
                uvs.Add(new Vector2(uSpan + 0.1f, v));
            }
            for (int k = 0; k < samples.Count - 1; k++)
            {
                int a = baseIdx + k * 5;
                int b = baseIdx + (k + 1) * 5;
                for (int q = 0; q < 4; q++)
                {
                    tris.Add(a + q); tris.Add(b + q); tris.Add(b + q + 1);
                    tris.Add(a + q); tris.Add(b + q + 1); tris.Add(a + q + 1);
                }
            }
        }

        // Helper: emit a terrain-following ribbon with optional cross-width subdivision & left/right vertical skirts.
        // Cross-width subdivision (Issue #24) guarantees wide driveways/forecourts NEVER let convex terrain humps poke through!
        void EmitRibbonWithSkirts(
            List<Vector3> verts, List<Vector2> uvs, List<int> tris,
            List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)> rows,
            float skirtDropY, float uvScale, int crossSubdivs = 1)
        {
            if (rows.Count < 2) return;
            crossSubdivs = Mathf.Max(1, crossSubdivs);
            int topVertsPerRow = crossSubdivs + 1;
            int vertsPerRow = topVertsPerRow + 2; // [0]=leftSkirt, [1..topVertsPerRow]=top profile, [vertsPerRow-1]=rightSkirt
            int baseIdx = verts.Count;
            float distAccum = 0f;
            for (int k = 0; k < rows.Count; k++)
            {
                Vector2 pL = rows[k].leftPt;
                Vector2 pR = rows[k].rightPt;
                Vector2 mid = 0.5f * (pL + pR);
                if (k > 0)
                {
                    Vector2 prevMid = 0.5f * (rows[k - 1].leftPt + rows[k - 1].rightPt);
                    distAccum += Vector2.Distance(prevMid, mid);
                }
                float yL = terrain.SampleHeight(new Vector3(pL.x, 0f, pL.y));
                float yR = terrain.SampleHeight(new Vector3(pR.x, 0f, pR.y));

                float width = Vector2.Distance(pL, pR);
                float v = distAccum * uvScale;
                float uW = width * uvScale;

                verts.Add(new Vector3(pL.x, yL - skirtDropY, pL.y)); // 0: left skirt
                uvs.Add(new Vector2(-0.08f, v));

                for (int c = 0; c <= crossSubdivs; c++)
                {
                    float frac = c / (float)crossSubdivs;
                    Vector2 pc = Vector2.Lerp(pL, pR, frac);
                    float yTerrain = terrain.SampleHeight(new Vector3(pc.x, 0f, pc.y));
                    float yOff = Mathf.Lerp(rows[k].yOffLeft, rows[k].yOffRight, frac);
                    verts.Add(new Vector3(pc.x, yTerrain + yOff, pc.y));
                    uvs.Add(new Vector2(frac * uW, v));
                }

                verts.Add(new Vector3(pR.x, yR - skirtDropY, pR.y)); // last: right skirt
                uvs.Add(new Vector2(uW + 0.08f, v));
            }
            for (int k = 0; k < rows.Count - 1; k++)
            {
                int a = baseIdx + k * vertsPerRow;
                int b = baseIdx + (k + 1) * vertsPerRow;
                for (int q = 0; q < vertsPerRow - 1; q++)
                {
                    tris.Add(a + q); tris.Add(b + q); tris.Add(b + q + 1);
                    tris.Add(a + q); tris.Add(b + q + 1); tris.Add(a + q + 1);
                }
            }
            // Start & end caps
            int s0 = baseIdx;
            int sLast = s0 + vertsPerRow - 1;
            for (int q = 1; q < vertsPerRow - 1; q++)
            {
                tris.Add(s0); tris.Add(s0 + q); tris.Add(s0 + q + 1);
            }
            int e0 = baseIdx + (rows.Count - 1) * vertsPerRow;
            for (int q = 1; q < vertsPerRow - 1; q++)
            {
                tris.Add(e0); tris.Add(e0 + q + 1); tris.Add(e0 + q);
            }
        }

        // Helper: sample a polyline continuously every stepM with smooth averaged miter rightDir at bends
        List<(Vector2 pt, Vector2 rightDir)> SampleContinuousRoadPolyline(List<Vector2> rawPts, float stepM, float extendEndpointsM)
        {
            var pts = new List<Vector2>(rawPts.Count);
            for (int i = 0; i < rawPts.Count; i++)
            {
                if (pts.Count == 0 || Vector2.Distance(pts[pts.Count - 1], rawPts[i]) >= 0.4f)
                    pts.Add(rawPts[i]);
            }
            var samples = new List<(Vector2 pt, Vector2 rightDir)>();
            if (pts.Count < 2) return samples;

            // Optional endpoint extension (used for side_street tucking seamlessly under main_road)
            if (extendEndpointsM > 0.01f)
            {
                Vector2 d0 = (pts[1] - pts[0]).normalized;
                Vector2 dN = (pts[pts.Count - 1] - pts[pts.Count - 2]).normalized;
                pts[0] -= d0 * extendEndpointsM;
                pts[pts.Count - 1] += dN * extendEndpointsM;
            }

            int segCount = pts.Count - 1;
            var segRights = new Vector2[segCount];
            for (int i = 0; i < segCount; i++)
            {
                Vector2 d = (pts[i + 1] - pts[i]).normalized;
                segRights[i] = new Vector2(d.y, -d.x);
            }

            for (int i = 0; i < segCount; i++)
            {
                Vector2 a = pts[i];
                Vector2 b = pts[i + 1];
                float len = Vector2.Distance(a, b);
                int steps = Mathf.Max(1, Mathf.CeilToInt(len / stepM));

                Vector2 rStart;
                if (i > 0)
                {
                    Vector2 miter = (segRights[i - 1] + segRights[i]).normalized;
                    if (miter.sqrMagnitude < 0.1f) miter = segRights[i];
                    float miterScale = Mathf.Clamp(1f / Mathf.Max(0.55f, Vector2.Dot(miter, segRights[i])), 1.0f, 1.55f);
                    rStart = miter * miterScale;
                }
                else
                {
                    rStart = segRights[i];
                }

                Vector2 rEnd;
                if (i < segCount - 1)
                {
                    Vector2 miter = (segRights[i] + segRights[i + 1]).normalized;
                    if (miter.sqrMagnitude < 0.1f) miter = segRights[i];
                    float miterScale = Mathf.Clamp(1f / Mathf.Max(0.55f, Vector2.Dot(miter, segRights[i])), 1.0f, 1.55f);
                    rEnd = miter * miterScale;
                }
                else
                {
                    rEnd = segRights[i];
                }

                int kStart = (i == 0) ? 0 : 1;
                for (int k = kStart; k <= steps; k++)
                {
                    float t = k / (float)steps;
                    Vector2 p = Vector2.Lerp(a, b, t);
                    Vector2 r = (k == 0) ? rStart : (k == steps ? rEnd : segRights[i]);
                    samples.Add((p, r));
                }
            }
            return samples;
        }

        // 1. ROADS (Asphalt & Cobble carriageways, strictly to inner curb edge ±halfW, height-staggered for 0 Z-fighting!)
        var roadAsphaltV = new List<Vector3>(16384); var roadAsphaltU = new List<Vector2>(16384); var roadAsphaltT = new List<int>(49152);
        var roadCobbleV = new List<Vector3>(16384);  var roadCobbleU = new List<Vector2>(16384);  var roadCobbleT = new List<int>(49152);
        var alleyCobbleV = new List<Vector3>(4096);  var alleyCobbleU = new List<Vector2>(4096);  var alleyCobbleT = new List<int>(12288);
        var alleyConcV = new List<Vector3>(2048);    var alleyConcU = new List<Vector2>(2048);    var alleyConcT = new List<int>(6144);

        // Pipeline v4 exact signed clearance & boundary projection helpers (zero surface intrusion into higher-priority carriageways!)
        float SignedClearanceToRoads(Vector2 p, bool includeSideStreets, bool includeAlleys, int skipRoadIdx, out Vector2 nearestProj, out float nearestHalfW)
        {
            float bestClearance = float.MaxValue;
            nearestProj = p;
            nearestHalfW = 0f;
            for (int oi = 0; oi < roads.Count; oi++)
            {
                if (oi == skipRoadIdx) continue;
                var other = roads[oi];
                bool match = other.kind == "main_road"
                    || (includeSideStreets && other.kind == "side_street")
                    || (includeAlleys && other.kind == "alley");
                if (!match) continue;
                float ohw = other.width * 0.5f;
                for (int j = 0; j < other.pts.Count - 1; j++)
                {
                    Vector2 sa = other.pts[j];
                    Vector2 sb = other.pts[j + 1];
                    Vector2 ab = sb - sa;
                    float l2 = ab.sqrMagnitude;
                    float t = l2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - sa, ab) / l2) : 0f;
                    Vector2 proj = sa + ab * t;
                    float c = Vector2.Distance(p, proj) - ohw;
                    if (c < bestClearance)
                    {
                        bestClearance = c;
                        nearestProj = proj;
                        nearestHalfW = ohw;
                    }
                }
            }
            return bestClearance;
        }

        Vector2 ProjectPointOutOfRoads(Vector2 p, bool includeSideStreets, bool includeAlleys, int skipRoadIdx, float targetMargin)
        {
            Vector2 cur = p;
            for (int pass = 0; pass < 2; pass++)
            {
                float c = SignedClearanceToRoads(cur, includeSideStreets, includeAlleys, skipRoadIdx, out Vector2 proj, out float ohw);
                if (c >= targetMargin) break;
                Vector2 diff = cur - proj;
                float d = diff.magnitude;
                if (d < 1e-4f) break;
                cur = proj + (diff / d) * (ohw + targetMargin);
            }
            return cur;
        }

        void EmitClippedTopTri(
            List<Vector3> verts, List<Vector2> uvs, List<int> tris,
            Vector2 a2, float ya, Vector2 b2, float yb, Vector2 c2, float yc,
            float uvScale, bool includeSideStreets, bool includeAlleys, int skipRoadIdx)
        {
            float area2 = Mathf.Abs((b2.x - a2.x) * (c2.y - a2.y) - (c2.x - a2.x) * (b2.y - a2.y));
            if (area2 < 2e-4f) return;
            Vector2 centroid = (a2 + b2 + c2) * (1f / 3f);
            float cc = SignedClearanceToRoads(centroid, includeSideStreets, includeAlleys, skipRoadIdx, out _, out _);
            if (cc < -0.015f) return;

            Vector3 va = new Vector3(a2.x, ya, a2.y);
            Vector3 vb = new Vector3(b2.x, yb, b2.y);
            Vector3 vc = new Vector3(c2.x, yc, c2.y);
            int idx = verts.Count;
            verts.Add(va); uvs.Add(a2 * uvScale);
            if (Vector3.Cross(vb - va, vc - va).y >= 0f)
            {
                verts.Add(vb); uvs.Add(b2 * uvScale);
                verts.Add(vc); uvs.Add(c2 * uvScale);
            }
            else
            {
                verts.Add(vc); uvs.Add(c2 * uvScale);
                verts.Add(vb); uvs.Add(b2 * uvScale);
            }
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
        }

        int mainIdx = 0;
        int sideIdx = 0;
        for (int ri = 0; ri < roads.Count; ri++)
        {
            var rd = roads[ri];
            float halfW = rd.width * 0.5f;
            bool isCobble = string.Equals(rd.surface, "cobble", StringComparison.OrdinalIgnoreCase);

            if (rd.kind == "main_road")
            {
                float edgeY = isPipelineV4 ? (0.036f + (mainIdx % 2) * 0.004f) : (0.032f + (mainIdx % 3) * 0.005f);
                float crownY = edgeY + 0.010f;
                var samples = SampleContinuousRoadPolyline(rd.pts, 2.0f, 0.0f);
                if (isCobble)
                    EmitCrownedStrip(roadCobbleV, roadCobbleU, roadCobbleT, samples, halfW, edgeY, crownY, 0.08f, 0.28f);
                else
                    EmitCrownedStrip(roadAsphaltV, roadAsphaltU, roadAsphaltT, samples, halfW, edgeY, crownY, 0.08f, 0.18f);
                mainIdx++;
            }
            else if (rd.kind == "side_street")
            {
                float edgeY = isPipelineV4 ? (0.028f + (sideIdx % 3) * 0.002f) : (0.024f + (sideIdx % 3) * 0.002f);
                float crownY = edgeY + (isPipelineV4 ? 0.006f : 0.008f);
                float extM = isPipelineV4 ? 0.0f : 0.60f;
                var samples = SampleContinuousRoadPolyline(rd.pts, isPipelineV4 ? 1.5f : 2.0f, extM);
                if (isPipelineV4 && !isCobble)
                {
                    // Tuck side_street vertices strictly underneath main_road carriageway so sloped T-junctions NEVER poke through!
                    int baseIdx = roadAsphaltV.Count;
                    float distAccum = 0f;
                    for (int k = 0; k < samples.Count; k++)
                    {
                        if (k > 0) distAccum += Vector2.Distance(samples[k - 1].pt, samples[k].pt);
                        Vector2 c = samples[k].pt;
                        Vector2 r = samples[k].rightDir;
                        Vector2 pL = c - r * halfW;
                        Vector2 pR = c + r * halfW;
                        float cL = SignedClearanceToRoads(pL, false, false, ri, out _, out _);
                        float cC = SignedClearanceToRoads(c, false, false, ri, out _, out _);
                        float cR = SignedClearanceToRoads(pR, false, false, ri, out _, out _);
                        float oL = cL < -0.05f ? 0.016f : edgeY;
                        float oC = cC < -0.05f ? 0.018f : crownY;
                        float oR = cR < -0.05f ? 0.016f : edgeY;
                        float yL = terrain.SampleHeight(new Vector3(pL.x, 0f, pL.y));
                        float yC = terrain.SampleHeight(new Vector3(c.x, 0f, c.y));
                        float yR = terrain.SampleHeight(new Vector3(pR.x, 0f, pR.y));
                        roadAsphaltV.Add(new Vector3(pL.x, yL - 0.08f, pL.y));
                        roadAsphaltV.Add(new Vector3(pL.x, yL + oL, pL.y));
                        roadAsphaltV.Add(new Vector3(c.x,  yC + oC, c.y));
                        roadAsphaltV.Add(new Vector3(pR.x, yR + oR, pR.y));
                        roadAsphaltV.Add(new Vector3(pR.x, yR - 0.08f, pR.y));
                        float v = distAccum * 0.18f;
                        float uSpan = halfW * 2f * 0.18f;
                        roadAsphaltU.Add(new Vector2(-0.1f, v));
                        roadAsphaltU.Add(new Vector2(0f, v));
                        roadAsphaltU.Add(new Vector2(uSpan * 0.5f, v));
                        roadAsphaltU.Add(new Vector2(uSpan, v));
                        roadAsphaltU.Add(new Vector2(uSpan + 0.1f, v));
                    }
                    for (int k = 0; k < samples.Count - 1; k++)
                    {
                        int a = baseIdx + k * 5;
                        int b = baseIdx + (k + 1) * 5;
                        for (int q = 0; q < 4; q++)
                        {
                            roadAsphaltT.Add(a + q); roadAsphaltT.Add(b + q); roadAsphaltT.Add(b + q + 1);
                            roadAsphaltT.Add(a + q); roadAsphaltT.Add(b + q + 1); roadAsphaltT.Add(a + q + 1);
                        }
                    }
                }
                else if (isCobble)
                    EmitCrownedStrip(roadCobbleV, roadCobbleU, roadCobbleT, samples, halfW, edgeY, crownY, 0.08f, 0.28f);
                else
                    EmitCrownedStrip(roadAsphaltV, roadAsphaltU, roadAsphaltT, samples, halfW, edgeY, crownY, 0.08f, 0.18f);
                sideIdx++;
            }
            else if (rd.kind == "alley")
            {
                if (isPipelineV4)
                {
                    // Razor-sharp road-edge clipping for alleys meeting main_road/side_street (eliminates oblique concrete wedges!)
                    var samples = SampleContinuousRoadPolyline(rd.pts, 0.45f, 0.0f);
                    List<Vector3> tv = string.Equals(rd.surface, "asphalt", StringComparison.OrdinalIgnoreCase) ? roadAsphaltV : (isCobble ? alleyCobbleV : alleyConcV);
                    List<Vector2> tu = string.Equals(rd.surface, "asphalt", StringComparison.OrdinalIgnoreCase) ? roadAsphaltU : (isCobble ? alleyCobbleU : alleyConcU);
                    List<int> tt = string.Equals(rd.surface, "asphalt", StringComparison.OrdinalIgnoreCase) ? roadAsphaltT : (isCobble ? alleyCobbleT : alleyConcT);
                    float uvS = string.Equals(rd.surface, "asphalt", StringComparison.OrdinalIgnoreCase) ? 0.18f : (isCobble ? 0.30f : 0.26f);
                    const int crossSub = 6;
                    var gridPts = new Vector2[samples.Count, crossSub + 1];
                    var gridYs = new float[samples.Count, crossSub + 1];
                    for (int k = 0; k < samples.Count; k++)
                    {
                        Vector2 c = samples[k].pt;
                        Vector2 r = samples[k].rightDir;
                        Vector2 pL = c - r * halfW;
                        Vector2 pR = c + r * halfW;
                        for (int q = 0; q <= crossSub; q++)
                        {
                            float frac = q / (float)crossSub;
                            Vector2 rawP = Vector2.Lerp(pL, pR, frac);
                            Vector2 clipped = ProjectPointOutOfRoads(rawP, includeSideStreets: true, includeAlleys: false, skipRoadIdx: ri, targetMargin: 0.01f);
                            float crown = 1f - Mathf.Abs(frac * 2f - 1f);
                            float cl = SignedClearanceToRoads(clipped, true, false, ri, out _, out _);
                            float yOff = cl < 0.20f ? 0.022f : (0.022f + crown * 0.004f);
                            gridPts[k, q] = clipped;
                            gridYs[k, q] = terrain.SampleHeight(new Vector3(clipped.x, 0f, clipped.y)) + yOff;
                        }
                    }
                    for (int k = 0; k < samples.Count - 1; k++)
                    {
                        for (int q = 0; q < crossSub; q++)
                        {
                            EmitClippedTopTri(tv, tu, tt, gridPts[k, q], gridYs[k, q], gridPts[k + 1, q], gridYs[k + 1, q], gridPts[k + 1, q + 1], gridYs[k + 1, q + 1], uvS, true, false, ri);
                            EmitClippedTopTri(tv, tu, tt, gridPts[k, q], gridYs[k, q], gridPts[k + 1, q + 1], gridYs[k + 1, q + 1], gridPts[k, q + 1], gridYs[k, q + 1], uvS, true, false, ri);
                        }
                    }
                }
                else
                {
                    var samples = SampleContinuousRoadPolyline(rd.pts, 2.0f, 0.40f);
                    if (string.Equals(rd.surface, "asphalt", StringComparison.OrdinalIgnoreCase))
                        EmitCrownedStrip(roadAsphaltV, roadAsphaltU, roadAsphaltT, samples, halfW, 0.028f, 0.032f, 0.08f, 0.18f);
                    else if (isCobble)
                        EmitCrownedStrip(alleyCobbleV, alleyCobbleU, alleyCobbleT, samples, halfW, 0.022f, 0.024f, 0.08f, 0.30f);
                    else
                        EmitCrownedStrip(alleyConcV, alleyConcU, alleyConcT, samples, halfW, 0.022f, 0.024f, 0.08f, 0.26f);
                }
            }
        }

        Material asphaltMat = (isPipelineV4 && mats.TryGetValue("Mat_V4_Asphalt_Cracked", out Material am4))
            ? am4
            : (mats.TryGetValue("Mat_AsphaltRoad", out Material am) ? am : mats["Mat_Asphalt"]);
        Material cobbleMat = mats.TryGetValue("Mat_Cobblestone", out Material cm) ? cm : mats["Mat_Concrete"];
        Material sidewalkMat = (isPipelineV4 && mats.TryGetValue("Mat_V4_Sidewalk_Weathered", out Material swm4))
            ? swm4
            : (mats.TryGetValue("Mat_SidewalkConcrete", out Material swm) ? swm : mats["Mat_Concrete"]);
        Material paverMat = mats.TryGetValue("Mat_DrivewayPavers", out Material pm) ? pm : sidewalkMat;
        Material edgingMat = mats.TryGetValue("Mat_CurbGranite", out Material em) ? em : sidewalkMat;

        SaveAndAttachMesh("Roads_Asphalt_3D", "RoadsAsphalt3D", roadAsphaltV, roadAsphaltU, roadAsphaltT, asphaltMat, addCollider: true, castShadows: false, clipWaterway: true);
        SaveAndAttachMesh("Roads_Cobble_3D", "RoadsCobble3D", roadCobbleV, roadCobbleU, roadCobbleT, cobbleMat, addCollider: true, castShadows: false, clipWaterway: true);
        SaveAndAttachMesh("Alleys_Cobble_3D", "AlleysCobble3D", alleyCobbleV, alleyCobbleU, alleyCobbleT, cobbleMat, addCollider: true, castShadows: false, clipWaterway: true, clipHelipads: true);
        SaveAndAttachMesh("Alleys_3D", "AlleysConc3D", alleyConcV, alleyConcU, alleyConcT, sidewalkMat, addCollider: true, castShadows: false, clipWaterway: true, clipHelipads: true);

        // 2. PLAZAS (e.g. Map02 Marktplatz cobblestone grid at 1.0m resolution + 0.062m clearance so ZERO grass/terrain pokes through — Issue #15!)
        if (plazaRects.Count > 0)
        {
            var pv = new List<Vector3>(8192);
            var pu = new List<Vector2>(8192);
            var pt = new List<int>(24576);
            foreach (var pr in plazaRects)
            {
                const float step = 1.0f;
                int nx = Mathf.Max(4, Mathf.CeilToInt((pr.maxX - pr.minX) / step));
                int nz = Mathf.Max(4, Mathf.CeilToInt((pr.maxZ - pr.minZ) / step));
                int baseV = pv.Count;
                for (int iz = 0; iz <= nz; iz++)
                {
                    float z = Mathf.Lerp(pr.minZ, pr.maxZ, iz / (float)nz);
                    for (int ix = 0; ix <= nx; ix++)
                    {
                        float x = Mathf.Lerp(pr.minX, pr.maxX, ix / (float)nx);
                        float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + 0.062f;
                        pv.Add(new Vector3(x, y, z));
                        pu.Add(new Vector2(x * 0.28f, z * 0.28f));
                    }
                }
                int stride = nx + 1;
                for (int iz = 0; iz < nz; iz++)
                {
                    for (int ix = 0; ix < nx; ix++)
                    {
                        int i00 = baseV + iz * stride + ix;
                        int i10 = i00 + 1;
                        int i01 = i00 + stride;
                        int i11 = i01 + 1;
                        pt.Add(i00); pt.Add(i01); pt.Add(i11);
                        pt.Add(i00); pt.Add(i11); pt.Add(i10);
                    }
                }
            }
            SaveAndAttachMesh("Plazas_Cobble_3D", "PlazasCobble3D", pv, pu, pt, cobbleMat, addCollider: true, castShadows: false);
        }

        // 3. SIDEWALKS & LAWN EDGING (BUG-016: flush to road edge & flush to every driveway edge, 0.00m grass/gap!)
        var swV = new List<Vector3>(65536); var swU = new List<Vector2>(65536); var swT = new List<int>(196608);
        var leV = new List<Vector3>(32768); var leU = new List<Vector2>(32768); var leT = new List<int>(98304);

        bool IsPointOnAnyCarriageway(Vector2 p, int selfRoadIdx, float selfPad, float otherPad)
        {
            for (int oi = 0; oi < roads.Count; oi++)
            {
                var other = roads[oi];
                if (other.kind != "main_road" && other.kind != "side_street" && other.kind != "alley") continue;
                float pad = (oi == selfRoadIdx) ? selfPad : otherPad;
                float lim = other.width * 0.5f + pad;
                for (int j = 0; j < other.pts.Count - 1; j++)
                {
                    if (DistToSegment2D(p, other.pts[j], other.pts[j + 1]) < lim) return true;
                }
            }
            return false;
        }

        bool IsPointOnAnyDriveway(Vector2 p, float pad)
        {
            if (drivewayPaints != null)
            {
                for (int i = 0; i < drivewayPaints.Count; i++)
                {
                    var dw = drivewayPaints[i];
                    if (DistToSegment2D(p, dw.a, dw.b) < dw.halfWidth + pad) return true;
                }
            }
            if (v4AccessDriveways != null)
            {
                for (int i = 0; i < v4AccessDriveways.Count; i++)
                {
                    var ad = v4AccessDriveways[i];
                    if (DistToSegment2D(p, ad.a, ad.b) < ad.halfWidth + pad) return true;
                }
            }
            return false;
        }

        bool IsPointOnAnyWalkway(Vector2 p, float pad)
        {
            if (walkwayPaints == null) return false;
            for (int i = 0; i < walkwayPaints.Count; i++)
            {
                var wk = walkwayPaints[i];
                if (DistToSegment2D(p, wk.a, wk.b) < wk.halfWidth + pad) return true;
            }
            return false;
        }

        bool IsPointInsideOtherSidewalk(int selfRoadIdx, Vector2 p)
        {
            for (int oi = 0; oi < roads.Count; oi++)
            {
                if (oi == selfRoadIdx) continue;
                var other = roads[oi];
                if (other.kind != "main_road" && other.kind != "side_street") continue;
                float oSwW = other.kind == "main_road" ? 2.4f : 1.8f;
                float lim = other.width * 0.5f + curbWidth + oSwW - 0.08f;
                for (int j = 0; j < other.pts.Count - 1; j++)
                {
                    if (DistToSegment2D(p, other.pts[j], other.pts[j + 1]) < lim) return true;
                }
            }
            return false;
        }

        for (int ri = 0; ri < roads.Count; ri++)
        {
            var rd = roads[ri];
            if (rd.kind != "main_road" && rd.kind != "side_street") continue;
            bool isMain = rd.kind == "main_road";
            float halfW = rd.width * 0.5f;
            float swW = isMain ? 2.4f : 1.8f;
            // BUG-016: Extend sidewalk inner edge flush up to asphalt edge (halfW + 0.02m, neatly tucked under Curbs_AllRoads_3D)
            // so ZERO grass strip can ever peek between road asphalt and sidewalk!
            float innerOff = halfW + 0.02f;
            float outerOff = halfW + curbWidth + swW;
            float edgeOutOff = outerOff + 0.14f;

            // Main road sidewalks sit 6-8mm higher than side street sidewalks for 0 Z-fighting at corners!
            float yInner = isMain ? 0.096f : 0.088f;
            float yOuter = isMain ? 0.074f : 0.068f;
            float yEdging = isMain ? 0.082f : 0.076f;

            // Fine 0.45m sampling + binary-search boundary snap guarantees 0.00m gap at EVERY driveway edge!
            var roadSamples = SampleContinuousRoadPolyline(rd.pts, 0.45f, 0.0f);
            for (int sideSign = -1; sideSign <= 1; sideSign += 2)
            {
                bool EvaluateSidewalkBlocked(Vector2 cPos, Vector2 rDir, out Vector2 pIn, out Vector2 pOut, out Vector2 pEdge)
                {
                    Vector2 outDir = rDir * sideSign;
                    pIn = cPos + outDir * innerOff;
                    Vector2 pQ1 = cPos + outDir * Mathf.Lerp(innerOff, outerOff, 0.25f);
                    Vector2 pMid = cPos + outDir * (0.5f * (innerOff + outerOff));
                    Vector2 pQ3 = cPos + outDir * Mathf.Lerp(innerOff, outerOff, 0.75f);
                    pOut = cPos + outDir * outerOff;
                    pEdge = cPos + outDir * edgeOutOff;
                    return
                        IsPointOnAnyCarriageway(pIn, ri, -0.02f, 0.04f) ||
                        (isPipelineV4 && IsPointOnAnyCarriageway(pQ1, ri, 0.01f, 0.04f)) ||
                        IsPointOnAnyCarriageway(pMid, ri, 0.02f, 0.04f) ||
                        (isPipelineV4 && IsPointOnAnyCarriageway(pQ3, ri, 0.01f, 0.04f)) ||
                        IsPointOnAnyCarriageway(pOut, ri, 0.02f, 0.04f) ||
                        IsInsideAnyPlaza(pIn, 0.2f) ||
                        IsInsideAnyPlaza(pOut, 0.2f) ||
                        !IsClearOfPoisOnly(pMid.x, pMid.y, poiRects, -3.6f) ||
                        !IsClearOfPoisOnly(pOut.x, pOut.y, poiRects, -3.6f) ||
                        IsPointOnAnyDriveway(pMid, -0.02f);
                }

                void AddSwRow(List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)> rows, Vector2 pIn, Vector2 pOut)
                {
                    if (sideSign > 0) rows.Add((pIn, pOut, yInner, yOuter));
                    else rows.Add((pOut, pIn, yOuter, yInner));
                }

                var curSw = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>();
                var curLe = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>();
                bool prevSwBlocked = true;

                for (int si = 0; si < roadSamples.Count; si++)
                {
                    Vector2 c = roadSamples[si].pt;
                    Vector2 rDir = roadSamples[si].rightDir;
                    bool swBlocked = EvaluateSidewalkBlocked(c, rDir, out Vector2 pIn, out Vector2 pOut, out Vector2 pEdge);

                    if (si > 0 && swBlocked != prevSwBlocked)
                    {
                        // Binary-search exact boundary within the 0.45m step (6 iterations -> <7mm accuracy!)
                        Vector2 cPrev = roadSamples[si - 1].pt;
                        Vector2 rPrev = roadSamples[si - 1].rightDir;
                        float lo = 0f, hi = 1f;
                        for (int it = 0; it < 6; it++)
                        {
                            float midT = 0.5f * (lo + hi);
                            Vector2 cM = Vector2.Lerp(cPrev, c, midT);
                            Vector2 rM = Vector2.Lerp(rPrev, rDir, midT).normalized;
                            bool midBlocked = EvaluateSidewalkBlocked(cM, rM, out _, out _, out _);
                            if (midBlocked == prevSwBlocked) lo = midT;
                            else hi = midT;
                        }
                        float validT = prevSwBlocked ? hi : lo;
                        Vector2 cEdge = Vector2.Lerp(cPrev, c, validT);
                        Vector2 rEdge = Vector2.Lerp(rPrev, rDir, validT).normalized;
                        if (!EvaluateSidewalkBlocked(cEdge, rEdge, out Vector2 bIn, out Vector2 bOut, out _))
                        {
                            if (!prevSwBlocked && curSw.Count >= 1)
                            {
                                AddSwRow(curSw, bIn, bOut);
                            }
                            else if (prevSwBlocked)
                            {
                                AddSwRow(curSw, bIn, bOut);
                            }
                        }
                    }

                    if (swBlocked)
                    {
                        if (curSw.Count >= 2) EmitRibbonWithSkirts(swV, swU, swT, curSw, 0.14f, 0.34f);
                        curSw.Clear();
                    }
                    else
                    {
                        AddSwRow(curSw, pIn, pOut);
                    }
                    prevSwBlocked = swBlocked;

                    bool leBlocked = swBlocked || IsPointInsideOtherSidewalk(ri, pEdge)
                        || IsPointOnAnyDriveway(pEdge, 0.04f) || IsPointOnAnyWalkway(pEdge, 0.02f);
                    if (leBlocked)
                    {
                        if (curLe.Count >= 2) EmitRibbonWithSkirts(leV, leU, leT, curLe, 0.14f, 0.50f);
                        curLe.Clear();
                    }
                    else
                    {
                        if (sideSign > 0) curLe.Add((pOut, pEdge, yEdging, yEdging));
                        else curLe.Add((pEdge, pOut, yEdging, yEdging));
                    }
                }
                if (curSw.Count >= 2) EmitRibbonWithSkirts(swV, swU, swT, curSw, 0.14f, 0.34f);
                if (curLe.Count >= 2) EmitRibbonWithSkirts(leV, leU, leT, curLe, 0.14f, 0.50f);
            }
        }

        SaveAndAttachMesh("Sidewalks_AllRoads_3D", "Sidewalks3D", swV, swU, swT, sidewalkMat, addCollider: true, castShadows: false, clipWaterway: true, clipHelipads: true);
        SaveAndAttachMesh("LawnEdging_AllRoads_3D", "LawnEdging3D", leV, leU, leT, edgingMat, addCollider: false, castShadows: true, clipWaterway: true, clipHelipads: true);

        // 4. DRIVEWAYS (3D Verbundsteinpflaster Mat_DrivewayPavers + 0.12m Granite Edging Strips;
        // cross-subdivided every ~0.9m across width so wide garage forecourts NEVER let convex terrain humps poke through — Issue #24!)
        if (drivewayPaints != null && drivewayPaints.Count > 0)
        {
            var dwV = new List<Vector3>(32768); var dwU = new List<Vector2>(32768); var dwT = new List<int>(98304);
            var deV = new List<Vector3>(8192);  var deU = new List<Vector2>(8192);  var deT = new List<int>(24576);

            int dwIdx = 0;
            foreach (var dw in drivewayPaints)
            {
                float len = Vector2.Distance(dw.a, dw.b);
                if (len < 1.5f) continue;
                Vector2 dir = (dw.b - dw.a) / len;
                Vector2 right = new Vector2(dir.y, -dir.x);
                float paverHW = Mathf.Max(1.3f, dw.halfWidth - 0.12f);
                const float edgW = 0.12f;
                int crossSubdivs = Mathf.Max(2, Mathf.CeilToInt((paverHW * 2f) / 0.90f));
                float zFightStagger = (dwIdx % 4) * 0.002f;
                dwIdx++;

                int steps = Mathf.Max(2, Mathf.CeilToInt(len / 0.90f));
                var mainRows = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>(steps + 1);
                var edgLRows = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>(steps + 1);
                var edgRRows = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>(steps + 1);

                for (int s = 0; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    float dist = t * len;
                    Vector2 c = Vector2.Lerp(dw.a, dw.b, t);
                    // Smooth ramp from road edge (+0.036m) up to terrain-hugging driveway level (+0.068m)
                    float rampT = Mathf.Clamp01(dist / 1.25f);
                    float yPaver = Mathf.Lerp(0.036f, 0.068f, rampT) + zFightStagger;
                    float yEdg = Mathf.Lerp(0.044f, 0.086f, rampT) + zFightStagger;

                    Vector2 pL = c - right * paverHW;
                    Vector2 pR = c + right * paverHW;
                    mainRows.Add((pL, pR, yPaver, yPaver));
                    if (dist >= 0.25f)
                    {
                        edgLRows.Add((pL - right * edgW, pL, yEdg, yEdg));
                        edgRRows.Add((pR, pR + right * edgW, yEdg, yEdg));
                    }
                }
                EmitRibbonWithSkirts(dwV, dwU, dwT, mainRows, 0.18f, 0.52f, crossSubdivs);
                if (edgLRows.Count >= 2) EmitRibbonWithSkirts(deV, deU, deT, edgLRows, 0.14f, 0.55f);
                if (edgRRows.Count >= 2) EmitRibbonWithSkirts(deV, deU, deT, edgRRows, 0.14f, 0.55f);
            }

            SaveAndAttachMesh("Driveways_Pavers_3D", "DrivewaysPavers3D", dwV, dwU, dwT, paverMat, addCollider: true, castShadows: false, clipBuildings: false);
            SaveAndAttachMesh("Driveways_Edging_3D", "DrivewaysEdging3D", deV, deU, deT, edgingMat, addCollider: false, castShadows: true, clipBuildings: false);
        }

        // 5. FRONT-DOOR WALKWAYS (BUG-014 & Issues #79/#83: continuous mitered multi-segment 1.44m walkways — zero gap or crossing curb at L-bends!)
        if ((walkwayPolylines != null && walkwayPolylines.Count > 0) || (walkwayPaints != null && walkwayPaints.Count > 0))
        {
            var wkV = new List<Vector3>(8192); var wkU = new List<Vector2>(8192); var wkT = new List<int>(24576);
            var weV = new List<Vector3>(4096); var weU = new List<Vector2>(4096); var weT = new List<int>(12288);

            var polyList = new List<(List<Vector2> pts, float halfWidth)>();
            if (walkwayPolylines != null && walkwayPolylines.Count > 0)
            {
                polyList.AddRange(walkwayPolylines);
            }
            else if (walkwayPaints != null)
            {
                foreach (var wk in walkwayPaints)
                {
                    polyList.Add((new List<Vector2> { wk.a, wk.b }, wk.halfWidth));
                }
            }

            foreach (var wkPoly in polyList)
            {
                var pts = wkPoly.pts;
                if (pts == null || pts.Count < 2) continue;
                float paverHW = Mathf.Max(0.48f, wkPoly.halfWidth - 0.08f);
                const float edgW = 0.08f;
                const float yPaver = 0.058f;
                const float yEdg = 0.072f;

                int n = pts.Count;
                var segDirs = new Vector2[n - 1];
                var segLens = new float[n - 1];
                float totalLen = 0f;
                for (int k = 0; k < n - 1; k++)
                {
                    float sl = Vector2.Distance(pts[k], pts[k + 1]);
                    segLens[k] = sl;
                    totalLen += sl;
                    segDirs[k] = sl > 0.01f ? (pts[k + 1] - pts[k]) / sl : Vector2.right;
                }
                if (totalLen < 0.8f) continue;

                // Compute mitered left/right vertex offsets for seamless continuous L-/U-bends
                var pLNodes = new Vector2[n];
                var pRNodes = new Vector2[n];
                var eLNodes = new Vector2[n];
                var eRNodes = new Vector2[n];
                for (int k = 0; k < n; k++)
                {
                    Vector2 offDir;
                    float scale = 1f;
                    if (k == 0)
                    {
                        offDir = new Vector2(segDirs[0].y, -segDirs[0].x);
                    }
                    else if (k == n - 1)
                    {
                        offDir = new Vector2(segDirs[n - 2].y, -segDirs[n - 2].x);
                    }
                    else
                    {
                        Vector2 rIn = new Vector2(segDirs[k - 1].y, -segDirs[k - 1].x);
                        Vector2 rOut = new Vector2(segDirs[k].y, -segDirs[k].x);
                        Vector2 sum = rIn + rOut;
                        if (sum.sqrMagnitude < 0.04f)
                        {
                            offDir = rIn;
                        }
                        else
                        {
                            offDir = sum.normalized;
                            float denom = Mathf.Max(0.45f, Vector2.Dot(offDir, rIn));
                            scale = Mathf.Min(2.0f, 1f / denom);
                        }
                    }

                    Vector2 miterPaver = offDir * (paverHW * scale);
                    Vector2 miterEdge = offDir * ((paverHW + edgW) * scale);
                    pLNodes[k] = pts[k] - miterPaver;
                    pRNodes[k] = pts[k] + miterPaver;
                    eLNodes[k] = pts[k] - miterEdge;
                    eRNodes[k] = pts[k] + miterEdge;
                }

                var mainRows = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>(16);
                var edgLRows = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>(16);
                var edgRRows = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>(16);

                for (int k = 0; k < n - 1; k++)
                {
                    if (segLens[k] < 0.10f) continue;
                    // Guard against miter fold-over on ultra-short inner legs
                    Vector2 l0 = pLNodes[k], l1 = pLNodes[k + 1];
                    Vector2 r0 = pRNodes[k], r1 = pRNodes[k + 1];
                    Vector2 el0 = eLNodes[k], el1 = eLNodes[k + 1];
                    Vector2 er0 = eRNodes[k], er1 = eRNodes[k + 1];
                    Vector2 segRight = new Vector2(segDirs[k].y, -segDirs[k].x);
                    if (Vector2.Dot(l1 - l0, segDirs[k]) < 0.05f || Vector2.Dot(r1 - r0, segDirs[k]) < 0.05f)
                    {
                        l0 = pts[k] - segRight * paverHW; l1 = pts[k + 1] - segRight * paverHW;
                        r0 = pts[k] + segRight * paverHW; r1 = pts[k + 1] + segRight * paverHW;
                        el0 = l0 - segRight * edgW; el1 = l1 - segRight * edgW;
                        er0 = r0 + segRight * edgW; er1 = r1 + segRight * edgW;
                    }

                    int steps = Mathf.Max(2, Mathf.CeilToInt(segLens[k] / 0.85f));
                    int startS = (mainRows.Count == 0) ? 0 : 1;
                    for (int s = startS; s <= steps; s++)
                    {
                        float t = s / (float)steps;
                        Vector2 pL = Vector2.Lerp(l0, l1, t);
                        Vector2 pR = Vector2.Lerp(r0, r1, t);
                        Vector2 eL = Vector2.Lerp(el0, el1, t);
                        Vector2 eR = Vector2.Lerp(er0, er1, t);
                        mainRows.Add((pL, pR, yPaver, yPaver));
                        edgLRows.Add((eL, pL, yEdg, yEdg));
                        edgRRows.Add((pR, eR, yEdg, yEdg));
                    }
                }

                if (mainRows.Count >= 2)
                {
                    EmitRibbonWithSkirts(wkV, wkU, wkT, mainRows, 0.16f, 0.62f);
                    EmitRibbonWithSkirts(weV, weU, weT, edgLRows, 0.14f, 0.62f);
                    EmitRibbonWithSkirts(weV, weU, weT, edgRRows, 0.14f, 0.62f);
                }
            }

            SaveAndAttachMesh("Walkways_Pavers_3D", "WalkwaysPavers3D", wkV, wkU, wkT, paverMat, addCollider: true, castShadows: false, clipBuildings: false);
            SaveAndAttachMesh("Walkways_Edging_3D", "WalkwaysEdging3D", weV, weU, weT, edgingMat, addCollider: false, castShadows: true, clipBuildings: false);
        }

        // 6. PIPELINE V4 PAVED ZONES (8 polygon parking lots / forecourts / yards + crisp Nahkauf bay lines & curbs + seamless accessDriveways!)
        if (isPipelineV4 && v4PavedZonesJson != null && v4PavedZonesJson.Count > 0)
        {
            var pzCurbV = new List<Vector3>(2048); var pzCurbU = new List<Vector2>(2048); var pzCurbT = new List<int>(6144);
            var accessPolysById = new List<(Vector2[] poly, string matKey, float uvScale)>();
            Material lineMat = mats.TryGetValue("Mat_ParkingLineWhite", out Material plm) ? plm : mats["Mat_Trim_WhitePVC"];

            Material ResolvePzMat(string matKey)
            {
                if (!string.IsNullOrEmpty(matKey) && mats.TryGetValue(matKey, out Material m) && m != null) return m;
                if (matKey == "Mat_V4_Courtyard_InterlockPavers") return cobbleMat;
                if (matKey == "Mat_V4_Yard_ConcreteIndustrial") return sidewalkMat;
                return asphaltMat;
            }

            // Pre-collect exact building footprint OBBs shrunk inward by 0.25m for extra PavedZone interior margin (all meshes are also clipped at 0.10m in SaveAndAttachMesh)
            var shrunkBuildingObbs = surfaceClipObbs ?? CollectShrunkV4BuildingObbs(world, 0.25f);

            for (int zi = 0; zi < v4PavedZonesJson.Count; zi++)
            {
                var pz = v4PavedZonesJson[zi];
                if (!pz.TryGetValue("polygon", out object po) || !(po is List<object> pList) || pList.Count < 3) continue;
                string pzId = Str(pz["id"]);
                string surface = pz.TryGetValue("surface", out object sfObj) ? Str(sfObj) : "asphalt";
                string kind = pz.TryGetValue("kind", out object kfObj) && kfObj != null ? Str(kfObj) : null;
                bool isNahkauf = string.Equals(pzId, "pz_nahkauf_parking", StringComparison.OrdinalIgnoreCase);
                (string pzMatKey, float uvScale) = ResolveV4PavedZoneStyle(pzId, surface, kind);
                Material pzMat = ResolvePzMat(pzMatKey);

                var poly = new List<Vector2>(pList.Count);
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                for (int pi = 0; pi < pList.Count; pi++)
                {
                    var pt = (List<object>)pList[pi];
                    Vector2 v = new Vector2(Num(pt[0]), Num(pt[1]));
                    poly.Add(v);
                    if (v.x < minX) minX = v.x; if (v.x > maxX) maxX = v.x;
                    if (v.y < minZ) minZ = v.y; if (v.y > maxZ) maxZ = v.y;
                }
                accessPolysById.Add((poly.ToArray(), pzMatKey, uvScale));

                List<int> baseTris = TriangulatePolygonEarClip(poly);
                if (baseTris.Count < 3) continue;

                // Subdivide triangles recursively until max edge <= 2.0m for smooth terrain conformance & exact road clipping
                var triList = new List<(Vector2 a, Vector2 b, Vector2 c)>(baseTris.Count / 3 * 24);
                for (int ti = 0; ti + 2 < baseTris.Count; ti += 3)
                {
                    var q = new Queue<(Vector2 a, Vector2 b, Vector2 c)>();
                    q.Enqueue((poly[baseTris[ti]], poly[baseTris[ti + 1]], poly[baseTris[ti + 2]]));
                    int subGuard = 0;
                    while (q.Count > 0 && subGuard++ < 8192)
                    {
                        var tr = q.Dequeue();
                        float lab = (tr.b - tr.a).sqrMagnitude;
                        float lbc = (tr.c - tr.b).sqrMagnitude;
                        float lca = (tr.a - tr.c).sqrMagnitude;
                        if (Mathf.Max(lab, Mathf.Max(lbc, lca)) > 4.0f && subGuard < 7500)
                        {
                            if (lab >= lbc && lab >= lca)
                            {
                                Vector2 m = 0.5f * (tr.a + tr.b);
                                q.Enqueue((tr.a, m, tr.c));
                                q.Enqueue((m, tr.b, tr.c));
                            }
                            else if (lbc >= lca)
                            {
                                Vector2 m = 0.5f * (tr.b + tr.c);
                                q.Enqueue((tr.a, tr.b, m));
                                q.Enqueue((tr.a, m, tr.c));
                            }
                            else
                            {
                                Vector2 m = 0.5f * (tr.c + tr.a);
                                q.Enqueue((tr.a, tr.b, m));
                                q.Enqueue((m, tr.b, tr.c));
                            }
                        }
                        else
                        {
                            triList.Add(tr);
                        }
                    }
                }

                float yOff = 0.032f + (zi % 4) * 0.002f;
                var pv = new List<Vector3>(triList.Count * 3);
                var pu = new List<Vector2>(triList.Count * 3);
                var ptTris = new List<int>(triList.Count * 3);
                foreach (var tr in triList)
                {
                    // Clip strictly outside every carriageway (main_road, side_street, alley) so pavedZones NEVER overlap asphalt/alleys!
                    Vector2 pa = ProjectPointOutOfRoads(tr.a, includeSideStreets: true, includeAlleys: true, skipRoadIdx: -1, targetMargin: 0.02f);
                    Vector2 pb = ProjectPointOutOfRoads(tr.b, includeSideStreets: true, includeAlleys: true, skipRoadIdx: -1, targetMargin: 0.02f);
                    Vector2 pc = ProjectPointOutOfRoads(tr.c, includeSideStreets: true, includeAlleys: true, skipRoadIdx: -1, targetMargin: 0.02f);
                    if (shrunkBuildingObbs.Count > 0)
                    {
                        Vector2 cen = (pa + pb + pc) * (1f / 3f);
                        bool insideBuilding = false;
                        for (int bi = 0; bi < shrunkBuildingObbs.Count; bi++)
                        {
                            WorldObb2D bObb = shrunkBuildingObbs[bi];
                            if (bObb.ContainsPoint(cen.x, cen.y, margin: 0f))
                            {
                                insideBuilding = true;
                                break;
                            }
                        }
                        if (insideBuilding) continue;
                    }
                    float ya = terrain.SampleHeight(new Vector3(pa.x, 0f, pa.y)) + yOff;
                    float yb = terrain.SampleHeight(new Vector3(pb.x, 0f, pb.y)) + yOff;
                    float yc = terrain.SampleHeight(new Vector3(pc.x, 0f, pc.y)) + yOff;
                    EmitClippedTopTri(pv, pu, ptTris, pa, ya, pb, yb, pc, yc, uvScale, includeSideStreets: true, includeAlleys: true, skipRoadIdx: -1);
                }

                string goName = isNahkauf ? "ParkingLot_Asphalt_3D" : $"PavedZone_{pzId}_3D";
                SaveAndAttachMesh(goName, $"PavedZone_{pzId}", pv, pu, ptTris, pzMat, addCollider: true, castShadows: false, clipWaterway: true, clipClarifierBasins: true, clipHelipads: true);

                // Border curb/edging strips around polygon perimeter (with openings near accessDriveways)
                var adList = pz.TryGetValue("accessDriveways", out object ado) && ado is List<object> al ? al : null;
                var localCurbV = isNahkauf ? new List<Vector3>(512) : pzCurbV;
                var localCurbU = isNahkauf ? new List<Vector2>(512) : pzCurbU;
                var localCurbT = isNahkauf ? new List<int>(1536) : pzCurbT;
                for (int ei = 0; ei < poly.Count; ei++)
                {
                    Vector2 ea = poly[ei];
                    Vector2 eb = poly[(ei + 1) % poly.Count];
                    float eLen = Vector2.Distance(ea, eb);
                    if (eLen < 1.5f) continue;
                    Vector2 eDir = (eb - ea) / eLen;
                    Vector2 eRight = new Vector2(eDir.y, -eDir.x);
                    int eSteps = Mathf.Max(2, Mathf.CeilToInt(eLen / 2.0f));
                    var cRows = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>();
                    for (int s = 0; s <= eSteps; s++)
                    {
                        Vector2 cp = Vector2.Lerp(ea, eb, s / (float)eSteps);
                        bool atAccess = SignedClearanceToRoads(cp, includeSideStreets: true, includeAlleys: true, skipRoadIdx: -1, out _, out _) < 0.08f;
                        if (!atAccess && adList != null)
                        {
                            foreach (object axo in adList)
                            {
                                var ax = (Dictionary<string, object>)axo;
                                var aS = (List<object>)ax["start"]; var aE = (List<object>)ax["end"];
                                float ahw = ax.TryGetValue("widthMeters", out object awO) ? Num(awO) * 0.5f + 0.5f : 3.5f;
                                if (DistToSegment2D(cp, new Vector2(Num(aS[0]), Num(aS[1])), new Vector2(Num(aE[0]), Num(aE[1]))) < ahw) { atAccess = true; break; }
                            }
                        }
                        if (atAccess)
                        {
                            if (cRows.Count >= 2) EmitRibbonWithSkirts(localCurbV, localCurbU, localCurbT, cRows, 0.14f, 0.50f);
                            cRows.Clear();
                        }
                        else
                        {
                            cRows.Add((cp - eRight * 0.10f, cp + eRight * 0.10f, 0.082f, 0.082f));
                        }
                    }
                    if (cRows.Count >= 2) EmitRibbonWithSkirts(localCurbV, localCurbU, localCurbT, cRows, 0.14f, 0.50f);
                }
                if (isNahkauf)
                {
                    SaveAndAttachMesh("ParkingLot_Curbs_3D", "ParkingLotCurbs3D", localCurbV, localCurbU, localCurbT, edgingMat, addCollider: false, castShadows: true);

                    // Crisp white painted parking bay lines on West customer parking apron of Nahkauf (3.2m wide bays matching parked cars!)
                    var lnV = new List<Vector3>(256); var lnU = new List<Vector2>(256); var lnT = new List<int>(512);
                    float bayX0 = minX + 6.0f;
                    for (int row = 0; row < 2; row++)
                    {
                        float bz0 = minZ + 12.0f + row * 12.0f;
                        for (int bi = 0; bi <= 7; bi++)
                        {
                            float bx = bayX0 + bi * 3.2f;
                            var bRows = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>
                            {
                                (new Vector2(bx - 0.06f, bz0), new Vector2(bx + 0.06f, bz0), yOff + 0.012f, yOff + 0.012f),
                                (new Vector2(bx - 0.06f, bz0 + 5.0f), new Vector2(bx + 0.06f, bz0 + 5.0f), yOff + 0.012f, yOff + 0.012f),
                            };
                            EmitRibbonWithSkirts(lnV, lnU, lnT, bRows, 0.01f, 0.5f);
                        }
                    }
                    SaveAndAttachMesh("ParkingLot_Lines_3D", "ParkingLotLines3D", lnV, lnU, lnT, lineMat, addCollider: false, castShadows: false);
                }
            }
            if (pzCurbV.Count > 0)
            {
                SaveAndAttachMesh("PavedZones_Edging_3D", "PavedZonesEdging3D", pzCurbV, pzCurbU, pzCurbT, edgingMat, addCollider: false, castShadows: true);
            }

            // Seamless 3D access-driveway aprons matching EACH pavedZone's exact material & world-space UVs,
            // RAZOR-SHARP clipped strictly to the outer road curb edge (0.00m intrusion into ANY road/alley carriageway!)
            if (v4AccessDriveways != null && v4AccessDriveways.Count > 0)
            {
                var adBuckets = new Dictionary<string, (List<Vector3> v, List<Vector2> u, List<int> t, float uvScale)>(StringComparer.OrdinalIgnoreCase);
                var adEdgV = new List<Vector3>(1024); var adEdgU = new List<Vector2>(1024); var adEdgT = new List<int>(3072);

                int adIdx = 0;
                foreach (var ad in v4AccessDriveways)
                {
                    float len = Vector2.Distance(ad.a, ad.b);
                    if (len < 1.0f) continue;
                    Vector2 dir = (ad.b - ad.a) / len;
                    Vector2 right = new Vector2(dir.y, -dir.x);
                    float hw = Mathf.Max(1.6f, ad.halfWidth);
                    int steps = Mathf.Max(6, Mathf.CeilToInt(len / 0.45f));
                    int crossSubdivs = Mathf.Max(4, Mathf.CeilToInt((hw * 2f) / 0.85f));
                    float yStagger = (adIdx % 3) * 0.001f;
                    adIdx++;

                    if (!adBuckets.TryGetValue(ad.matKey, out var bucket))
                    {
                        bucket = (new List<Vector3>(2048), new List<Vector2>(2048), new List<int>(6144), ad.uvScale);
                        adBuckets[ad.matKey] = bucket;
                    }

                    var gPts = new Vector2[steps + 1, crossSubdivs + 1];
                    var gYs = new float[steps + 1, crossSubdivs + 1];
                    for (int s = 0; s <= steps; s++)
                    {
                        Vector2 c = Vector2.Lerp(ad.a, ad.b, s / (float)steps);
                        Vector2 pL = c - right * hw;
                        Vector2 pR = c + right * hw;
                        for (int k = 0; k <= crossSubdivs; k++)
                        {
                            Vector2 rawP = Vector2.Lerp(pL, pR, k / (float)crossSubdivs);
                            Vector2 clipped = ProjectPointOutOfRoads(rawP, includeSideStreets: true, includeAlleys: true, skipRoadIdx: -1, targetMargin: 0.01f);
                            float cl = SignedClearanceToRoads(clipped, includeSideStreets: true, includeAlleys: true, skipRoadIdx: -1, out _, out _);
                            float yOff = cl < 0.25f ? Mathf.Lerp(0.030f, 0.036f + yStagger, Mathf.Clamp01(cl / 0.25f)) : (0.036f + yStagger);
                            gPts[s, k] = clipped;
                            gYs[s, k] = terrain.SampleHeight(new Vector3(clipped.x, 0f, clipped.y)) + yOff;
                        }
                    }

                    for (int s = 0; s < steps; s++)
                    {
                        for (int k = 0; k < crossSubdivs; k++)
                        {
                            EmitClippedTopTri(bucket.v, bucket.u, bucket.t, gPts[s, k], gYs[s, k], gPts[s + 1, k], gYs[s + 1, k], gPts[s + 1, k + 1], gYs[s + 1, k + 1], bucket.uvScale, true, true, -1);
                            EmitClippedTopTri(bucket.v, bucket.u, bucket.t, gPts[s, k], gYs[s, k], gPts[s + 1, k + 1], gYs[s + 1, k + 1], gPts[s, k + 1], gYs[s, k + 1], bucket.uvScale, true, true, -1);
                        }
                    }

                    // Short granite edging curbs along open lateral edges outside carriageway & outside target pavedZone polygon
                    var eLRows = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>();
                    var eRRows = new List<(Vector2 leftPt, Vector2 rightPt, float yOffLeft, float yOffRight)>();
                    for (int s = 0; s <= steps; s++)
                    {
                        float dist = (s / (float)steps) * len;
                        Vector2 c = Vector2.Lerp(ad.a, ad.b, s / (float)steps);
                        Vector2 pL = c - right * hw;
                        Vector2 pR = c + right * hw;
                        bool inAnyPolyL = false; bool inAnyPolyR = false;
                        for (int pi = 0; pi < accessPolysById.Count; pi++)
                        {
                            if (IsPointInPolygon2D(pL, accessPolysById[pi].poly)) inAnyPolyL = true;
                            if (IsPointInPolygon2D(pR, accessPolysById[pi].poly)) inAnyPolyR = true;
                        }
                        bool skipL = dist < 0.35f || IsPointOnAnyCarriageway(pL, -1, 0.25f, 0.25f) || inAnyPolyL;
                        bool skipR = dist < 0.35f || IsPointOnAnyCarriageway(pR, -1, 0.25f, 0.25f) || inAnyPolyR;
                        if (skipL) { if (eLRows.Count >= 2) EmitRibbonWithSkirts(adEdgV, adEdgU, adEdgT, eLRows, 0.14f, 0.55f); eLRows.Clear(); }
                        else eLRows.Add((pL - right * 0.12f, pL, 0.068f, 0.068f));
                        if (skipR) { if (eRRows.Count >= 2) EmitRibbonWithSkirts(adEdgV, adEdgU, adEdgT, eRRows, 0.14f, 0.55f); eRRows.Clear(); }
                        else eRRows.Add((pR, pR + right * 0.12f, 0.068f, 0.068f));
                    }
                    if (eLRows.Count >= 2) EmitRibbonWithSkirts(adEdgV, adEdgU, adEdgT, eLRows, 0.14f, 0.55f);
                    if (eRRows.Count >= 2) EmitRibbonWithSkirts(adEdgV, adEdgU, adEdgT, eRRows, 0.14f, 0.55f);
                }

                foreach (var kv in adBuckets)
                {
                    string shortKey = kv.Key.Replace("Mat_V4_", string.Empty);
                    SaveAndAttachMesh($"PavedZone_Access_{shortKey}_3D", $"PavedZoneAccess_{shortKey}", kv.Value.v, kv.Value.u, kv.Value.t, ResolvePzMat(kv.Key), addCollider: true, castShadows: false);
                }
                if (adEdgV.Count > 0)
                {
                    SaveAndAttachMesh("PavedZone_Access_Edging_3D", "PavedZoneAccessEdging3D", adEdgV, adEdgU, adEdgT, edgingMat, addCollider: false, castShadows: true);
                }
            }
        }

        return createdMeshes;
    }

    private static void ApplyDrivewaySplatAndTerrainDetails(
        Transform dressingRoot,
        Terrain terrain,
        Dictionary<string, object> world,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        List<(float cx, float cz, float hw, float hd)> poiRects,
        List<(Vector2 a, Vector2 b, float halfWidth)> drivewayPaints,
        List<(Vector2 a, Vector2 b, float halfWidth)> walkwayPaints,
        List<(Vector2 center, float radius)> pavedZones,
        WorldPlacementRegistry registry,
        Dictionary<string, Material> mats,
        List<Vector2[]> v4PavedPolygons = null,
        bool isPipelineV4 = false,
        List<(Vector2 a, Vector2 b, float halfWidth, string matKey, float uvScale)> v4AccessDriveways = null,
        List<Vector2[]> v4TerracePolygons = null,
        SectorFeaturesData sectorFeatures = null)
    {
        if (terrain == null || terrain.terrainData == null) return;
        TerrainData td = terrain.terrainData;
        float worldSize = td.size.x;
        int alphaRes = td.alphamapResolution;

        // 1. Issue #80: On Pipeline v4, Driveways_Pavers_3D are closed cross-subdivided 3D paver meshes with 0.18m skirts on clean grass
        //    (and GroundCover_3D excludes drivewayPaints geometrically). Skipping terrain concrete splat eliminates rounded concrete halos!
        float[,,] alpha = td.GetAlphamaps(0, 0, alphaRes, alphaRes);
        if (!isPipelineV4 && drivewayPaints != null && drivewayPaints.Count > 0)
        {
            foreach (var dw in drivewayPaints)
            {
                float pad = isPipelineV4 ? 0.25f : 0.6f;
                float minX = Mathf.Min(dw.a.x, dw.b.x) - dw.halfWidth - pad;
                float maxX = Mathf.Max(dw.a.x, dw.b.x) + dw.halfWidth + pad;
                float minZ = Mathf.Min(dw.a.y, dw.b.y) - dw.halfWidth - pad;
                float maxZ = Mathf.Max(dw.a.y, dw.b.y) + dw.halfWidth + pad;

                int ix0 = Mathf.Clamp(Mathf.FloorToInt((minX / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int ix1 = Mathf.Clamp(Mathf.CeilToInt((maxX / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int iz0 = Mathf.Clamp(Mathf.FloorToInt((minZ / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int iz1 = Mathf.Clamp(Mathf.CeilToInt((maxZ / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);

                float edgeLim = isPipelineV4 ? Mathf.Max(0.20f, dw.halfWidth - 0.24f) : (dw.halfWidth + 0.18f);
                float fadeStart = isPipelineV4 ? Mathf.Max(0.05f, edgeLim - 0.18f) : (dw.halfWidth - 0.18f);
                float fadeSpan = Mathf.Max(0.05f, edgeLim - fadeStart);

                for (int iz = iz0; iz <= iz1; iz++)
                {
                    float wz = (iz / (float)(alphaRes - 1)) * worldSize;
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        float wx = (ix / (float)(alphaRes - 1)) * worldSize;
                        if (alpha[iz, ix, 0] > 0.15f) continue;
                        float d = DistToSegment2D(new Vector2(wx, wz), dw.a, dw.b);
                        if (d > edgeLim) continue;
                        float st = Mathf.Clamp01((d - fadeStart) / fadeSpan);
                        float w = 1f - (st * st * (3f - 2f * st));
                        float prevConcrete = alpha[iz, ix, 2];
                        float targetConcrete = Mathf.Max(prevConcrete, w * (isPipelineV4 ? 0.90f : 0.94f));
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

        // 2. Explicitly clear legacy Unity Terrain DetailPrototypes (eliminates untextured white VertexLit grass tufts — BUG-007!)
        td.detailPrototypes = Array.Empty<DetailPrototype>();
        td.SetDetailResolution(16, 16);
        td.RefreshPrototypes();
        terrain.detailObjectDistance = 0f;
        terrain.detailObjectDensity = 0f;
        terrain.drawTreesAndFoliage = false;
        EditorUtility.SetDirty(td);

        // 3. Build strict Grass-Only 3x3-chunked static 3D Ground-Cover Meshes (ShadowCastingMode.Off, double-sided URP/Lit)
        float grassDensity = 0.72f;
        if (world.TryGetValue("worldDetails", out object wdObj) && wdObj is Dictionary<string, object> wd
            && wd.TryGetValue("vegetation", out object vObj) && vObj is Dictionary<string, object> vCfg
            && vCfg.TryGetValue("terrainGrassDensity", out object gdObj))
        {
            grassDensity = Mathf.Clamp01(Num(gdObj));
        }

        BuildBatchedGroundCoverMeshes(
            dressingRoot, terrain, alpha, alphaRes, worldSize,
            roads, poiRects, drivewayPaints, walkwayPaints, pavedZones, registry,
            grassDensity, Int(world["seed"]), mats, v4PavedPolygons, v4AccessDriveways, v4TerracePolygons, sectorFeatures);
    }

    private static void BuildBatchedGroundCoverMeshes(
        Transform dressingRoot,
        Terrain terrain,
        float[,,] alpha,
        int alphaRes,
        float worldSize,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        List<(float cx, float cz, float hw, float hd)> poiRects,
        List<(Vector2 a, Vector2 b, float halfWidth)> drivewayPaints,
        List<(Vector2 a, Vector2 b, float halfWidth)> walkwayPaints,
        List<(Vector2 center, float radius)> pavedZones,
        WorldPlacementRegistry registry,
        float grassDensity,
        int seed,
        Dictionary<string, Material> mats,
        List<Vector2[]> v4PavedPolygons = null,
        List<(Vector2 a, Vector2 b, float halfWidth, string matKey, float uvScale)> v4AccessDriveways = null,
        List<Vector2[]> v4TerracePolygons = null,
        SectorFeaturesData sectorFeatures = null)
    {
        Mesh grassSrc = AssetDatabase.LoadAssetAtPath<GameObject>($"{V2ModelRoot}/Prop_GrassClump_Autumn.fbx")?.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
        Mesh fernSrc = AssetDatabase.LoadAssetAtPath<GameObject>($"{V2ModelRoot}/Prop_FernWeed_Clump.fbx")?.GetComponentInChildren<MeshFilter>(true)?.sharedMesh;
        if (grassSrc == null || fernSrc == null) return;

        Transform gcRoot = CreateChild(dressingRoot, "GroundCover_3D").transform;
        var rng = new System.Random(seed ^ 0x47524153);
        string sceneName = EditorSceneManager.GetActiveScene().name;

        // Strict Grass-Only predicate (BUG-003): 5-point 1.0m radius splat check + roads/sidewalks/driveways/pavedZones + full OBB Registry!
        bool IsStrictlyValidGrassSpot(float wx, float wz, float minGrassWeight)
        {
            if (wx < 10f || wx > worldSize - 10f || wz < 10f || wz > worldSize - 10f) return false;

            // 1. 5-point radius sampling (radius 1.0m >= 0.8m required!)
            const float sampleR = 1.0f;
            float[] ox = { 0f, sampleR, -sampleR, 0f, 0f };
            float[] oz = { 0f, 0f, 0f, sampleR, -sampleR };
            for (int s = 0; s < 5; s++)
            {
                int ax = Mathf.Clamp(Mathf.RoundToInt(((wx + ox[s]) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                int az = Mathf.Clamp(Mathf.RoundToInt(((wz + oz[s]) / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                if (alpha[az, ax, 0] > 0.04f) return false; // Asphalt
                if (alpha[az, ax, 2] > 0.08f) return false; // Concrete / Sidewalk / Cobble / Driveway / Flat-Pad
                if (alpha[az, ax, 3] > 0.38f) return false; // Gravel / Paved yard / Footpath
                if (alpha[az, ax, 1] < minGrassWeight) return false; // Must be genuine meadow/grass!
            }

            Vector2 pt = new Vector2(wx, wz);

            // 2. Explicit geometric exclusion of all roads (incl. sidewalks + 1.0m buffer) & waterways/bridges
            if (IsPointInsideWaterway(pt, sectorFeatures, 1.2f) || IsPointOnBridgeCorridor(pt, sectorFeatures, 1.0f, 1.0f)) return false;
            if (IsPointInsideClarifierBasin(pt, sectorFeatures, 0.8f)) return false;
            if (IsPointInsideHelipad(pt, sectorFeatures, 1.0f)) return false;
            foreach (var rd in roads)
            {
                float sidewalkExtra = rd.kind == "main_road" ? 3.4f : (rd.kind == "side_street" ? 2.8f : 1.4f);
                float exclDist = rd.width * 0.5f + sidewalkExtra;
                for (int i = 0; i < rd.pts.Count - 1; i++)
                {
                    if (DistToSegment2D(pt, rd.pts[i], rd.pts[i + 1]) < exclDist) return false;
                }
            }

            // 3. Explicit exclusion of all driveways (+1.0m buffer) & front-door walkways (+0.65m buffer)
            if (drivewayPaints != null)
            {
                foreach (var dw in drivewayPaints)
                {
                    if (DistToSegment2D(pt, dw.a, dw.b) < dw.halfWidth + 1.0f) return false;
                }
            }
            if (v4AccessDriveways != null)
            {
                foreach (var ad in v4AccessDriveways)
                {
                    if (DistToSegment2D(pt, ad.a, ad.b) < ad.halfWidth + 0.85f) return false;
                }
            }
            if (walkwayPaints != null)
            {
                foreach (var wk in walkwayPaints)
                {
                    if (DistToSegment2D(pt, wk.a, wk.b) < wk.halfWidth + 0.65f) return false;
                }
            }

            // 4. Explicit exclusion of paved dressing zones (parking lots, plazas, market stalls, checkpoints) & 3D terraces
            if (pavedZones != null)
            {
                foreach (var pz in pavedZones)
                {
                    if (Vector2.Distance(pt, pz.center) < pz.radius) return false;
                }
            }
            if (v4PavedPolygons != null)
            {
                for (int pi = 0; pi < v4PavedPolygons.Count; pi++)
                {
                    if (IsPointInPolygon2D(pt, v4PavedPolygons[pi])) return false;
                }
            }
            if (v4TerracePolygons != null)
            {
                for (int ti = 0; ti < v4TerracePolygons.Count; ti++)
                {
                    if (IsPointInPolygon2D(pt, v4TerracePolygons[ti])) return false;
                }
            }

            // 5. Explicit exclusion of POI flat-pads (never shrink! +0.8m buffer around real POI pad)
            foreach (var r in poiRects)
            {
                if (Mathf.Abs(wx - r.cx) < r.hw + 0.8f && Mathf.Abs(wz - r.cz) < r.hd + 0.8f) return false;
            }

            // 6. Central OBB Registry exclusion (5-point 0.65m clump radius so outer fern/grass vertices never clip sheds/buildings/vehicles!)
            if (registry != null)
            {
                const float clumpR = 0.65f;
                if (registry.IsPointBlockedForGroundCover(wx, wz) ||
                    registry.IsPointBlockedForGroundCover(wx + clumpR, wz) ||
                    registry.IsPointBlockedForGroundCover(wx - clumpR, wz) ||
                    registry.IsPointBlockedForGroundCover(wx, wz + clumpR) ||
                    registry.IsPointBlockedForGroundCover(wx, wz - clumpR))
                {
                    return false;
                }
            }

            return true;
        }

        void BakeClusterMesh(string meshName, Mesh src, Material mat, int targetCount, float minScale, float maxScale, float minGrassWeight)
        {
            Vector3[] srcVerts = src.vertices;
            Vector3[] srcNorms = src.normals;
            Vector2[] srcUvs = src.uv;
            Color[] srcCols = src.colors;
            bool hasColors = srcCols != null && srcCols.Length == srcVerts.Length;
            int[] srcTris = src.triangles;

            const int grid = 3;
            var chunkVerts = new List<Vector3>[grid * grid];
            var chunkNorms = new List<Vector3>[grid * grid];
            var chunkUvs = new List<Vector2>[grid * grid];
            var chunkCols = new List<Color>[grid * grid];
            var chunkTris = new List<int>[grid * grid];
            for (int c = 0; c < grid * grid; c++)
            {
                chunkVerts[c] = new List<Vector3>(16384);
                chunkNorms[c] = new List<Vector3>(16384);
                chunkUvs[c] = new List<Vector2>(16384);
                chunkCols[c] = new List<Color>(16384);
                chunkTris[c] = new List<int>(32768);
            }

            int placed = 0;
            int attempts = targetCount * 6;
            for (int a = 0; a < attempts && placed < targetCount; a++)
            {
                float wx = 12f + (float)(rng.NextDouble() * (worldSize - 24f));
                float wz = 12f + (float)(rng.NextDouble() * (worldSize - 24f));

                if (!IsStrictlyValidGrassSpot(wx, wz, minGrassWeight)) continue;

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
                var cols = chunkCols[cid];
                var tris = chunkTris[cid];

                int vBase = verts.Count;
                for (int i = 0; i < srcVerts.Length; i++)
                {
                    verts.Add(pos + rot * (srcVerts[i] * sc));
                    norms.Add(rot * srcNorms[i]);
                    uvs.Add(srcUvs.Length == srcVerts.Length ? srcUvs[i] : Vector2.zero);
                    cols.Add(hasColors ? srcCols[i] : Color.white);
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
                combined.SetColors(chunkCols[c]);
                combined.SetTriangles(chunkTris[c], 0);
                combined.RecalculateBounds();
                combined.RecalculateTangents();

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

        int grassClumps = Mathf.RoundToInt(28000 * Mathf.Clamp(grassDensity, 0.45f, 1.0f));
        int fernClumps = Mathf.RoundToInt(10500 * Mathf.Clamp(grassDensity, 0.45f, 1.0f));
        // BOTH GrassTufts and AutumnFerns strictly Grass-Only with v3 Alpha-Cutout Wind shader (Issue #25 richer meadow structure!)
        BakeClusterMesh("GroundCover_GrassTufts", grassSrc, mats["Mat_GroundCover_Grass"], grassClumps, 0.90f, 1.56f, minGrassWeight: 0.42f);
        BakeClusterMesh("GroundCover_AutumnFerns", fernSrc, mats["Mat_GroundCover_Fern"], fernClumps, 0.85f, 1.46f, minGrassWeight: 0.42f);
    }

    private static int SpawnExtractionZones(
        Transform exfilsRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        Dictionary<string, Material> mats,
        ref Light quietLight,
        ref Light loudLight)
    {
        GameObject quietPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Interactables/ExfilZone_Quiet.prefab");
        GameObject loudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Interactables/ExfilZone_Loud.prefab");
        if (quietPrefab == null || loudPrefab == null)
        {
            throw new Exception("Missing ExfilZone prefabs under Assets/_Project/Prefabs/Interactables/");
        }

        string tunnelPortalPath = $"{LandmarkRoot}/Landmark_ExfilTunnel_Portal.fbx";
        bool hasTunnelPortal = File.Exists(tunnelPortalPath);
        Material flareMat = mats.TryGetValue("Mat_ParticleExfilFlare", out Material fm) ? fm : null;

        var exfils = (List<object>)world["exfils"];
        Physics.SyncTransforms();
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
            float terrainY = terrain.SampleHeight(new Vector3(x, 0f, z));
            float y = terrainY;
            // Support elevated extraction zones mounted on bridges (e.g. ex_loud_schleuse on br_schleusenbruecke)
            RaycastHit[] exHits = Physics.RaycastAll(new Vector3(x, terrainY + 25f, z), Vector3.down, 50f, ~0, QueryTriggerInteraction.Ignore);
            for (int hi = 0; hi < exHits.Length; hi++)
            {
                RaycastHit h = exHits[hi];
                if (h.collider == null || h.normal.y < 0.7f) continue;
                string hn = h.collider.gameObject.name;
                bool isHelipadSurface = false;
                for (Transform cur = h.collider.transform; cur != null; cur = cur.parent)
                {
                    if (cur.name.StartsWith("Helipad_", StringComparison.Ordinal))
                    {
                        isHelipadSurface = true;
                        break;
                    }
                }
                bool isWalkSurface = h.collider is TerrainCollider ||
                    isHelipadSurface ||
                    hn.StartsWith("BridgeDeck_", StringComparison.Ordinal) ||
                    hn.StartsWith("BridgeRamp_", StringComparison.Ordinal) ||
                    hn.StartsWith("Roads_", StringComparison.Ordinal) ||
                    hn.StartsWith("PavedZone_", StringComparison.Ordinal);
                if (isWalkSurface && h.point.y > y && h.point.y <= terrainY + 8.0f)
                {
                    y = h.point.y;
                }
            }
            y += 0.035f;
            float radius = Num(ex["radiusMeters"]);

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(isLoud ? loudPrefab : quietPrefab, exfilsRoot);
            inst.name = $"Exfil_{id}";
            inst.transform.position = new Vector3(x, y, z);

            // Issue #29: Orient Quiet road-end exits straight inward along their approaching road & mount the Evacuation Tunnel Portal!
            if (!isLoud)
            {
                Vector2 exPos = new Vector2(x, z);
                Vector2 inwardDir = new Vector2(300f - x, 300f - z).normalized;
                float bestEndDist = 36f;
                if (roads != null)
                {
                    foreach (var rd in roads)
                    {
                        if (rd.kind != "main_road" && rd.kind != "side_street") continue;
                        if (rd.pts.Count < 2) continue;
                        float d0 = Vector2.Distance(exPos, rd.pts[0]);
                        if (d0 < bestEndDist)
                        {
                            bestEndDist = d0;
                            inwardDir = (rd.pts[1] - rd.pts[0]).normalized;
                        }
                        float dN = Vector2.Distance(exPos, rd.pts[rd.pts.Count - 1]);
                        if (dN < bestEndDist)
                        {
                            bestEndDist = dN;
                            inwardDir = (rd.pts[rd.pts.Count - 2] - rd.pts[rd.pts.Count - 1]).normalized;
                        }
                    }
                }
                if (inwardDir.sqrMagnitude > 0.01f)
                {
                    inst.transform.rotation = Quaternion.LookRotation(new Vector3(inwardDir.x, 0f, inwardDir.y), Vector3.up);
                }

                if (hasTunnelPortal)
                {
                    // Hide legacy thin 2-post pylon frame so the heavy concrete Evacuation Tunnel Portal takes over cleanly!
                    foreach (string legacyChild in new[] { "HeroExfilVisual", "Pylon_Left", "Pylon_Right" })
                    {
                        Transform lc = inst.transform.Find(legacyChild);
                        if (lc != null) lc.gameObject.SetActive(false);
                    }
                    GameObject portal = SpawnModule(
                        tunnelPortalPath,
                        $"ExfilTunnelPortal_{id}",
                        inst.transform,
                        new Vector3(0f, -0.05f, -3.4f),
                        Quaternion.identity,
                        mats,
                        addCollider: true);
                    MarkStaticModule(portal);
                }
            }

            // Issue #29: Rich, tall, vividly saturated glowing signal flare smoke visible from across the map!
            ParticleSystem ps = inst.GetComponentInChildren<ParticleSystem>(true);
            if (ps == null)
            {
                var psGo = new GameObject(isLoud ? "VFX_LoudExfilFlare" : "VFX_QuietExfilFlare");
                psGo.transform.SetParent(inst.transform, false);
                psGo.transform.localPosition = new Vector3(-2.3f, 0.25f, 2.0f);
                psGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                ps = psGo.AddComponent<ParticleSystem>();
                var psr = psGo.GetComponent<ParticleSystemRenderer>();
                if (psr != null && flareMat != null) psr.sharedMaterial = flareMat;
            }
            if (ps != null)
            {
                var main = ps.main;
                main.loop = true;
                main.prewarm = true;
                main.playOnAwake = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(4.6f, 6.2f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 3.1f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.95f, 2.25f);
                main.maxParticles = 140;
                main.startColor = isLoud
                    ? new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.20f, 0.10f, 0.90f), new Color(1.0f, 0.42f, 0.12f, 0.82f))
                    : new ParticleSystem.MinMaxGradient(new Color(1.0f, 0.56f, 0.06f, 0.90f), new Color(1.0f, 0.78f, 0.16f, 0.82f));

                var em = ps.emission;
                em.enabled = true;
                em.rateOverTime = 26f;

                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 11f;
                shape.radius = 0.28f;

                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                var sizeCurve = new AnimationCurve(
                    new Keyframe(0.0f, 0.45f),
                    new Keyframe(0.35f, 1.15f),
                    new Keyframe(1.0f, 2.25f));
                sol.size = new ParticleSystem.MinMaxCurve(1.0f, sizeCurve);

                var colLife = ps.colorOverLifetime;
                colLife.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(
                    isLoud
                        ? new[]
                        {
                            new GradientColorKey(new Color(1.0f, 0.30f, 0.12f), 0.0f),
                            new GradientColorKey(new Color(0.98f, 0.18f, 0.10f), 0.45f),
                            new GradientColorKey(new Color(0.75f, 0.22f, 0.16f), 1.0f),
                        }
                        : new[]
                        {
                            new GradientColorKey(new Color(1.0f, 0.72f, 0.16f), 0.0f),
                            new GradientColorKey(new Color(1.0f, 0.52f, 0.06f), 0.45f),
                            new GradientColorKey(new Color(0.92f, 0.46f, 0.10f), 1.0f),
                        },
                    new[]
                    {
                        new GradientAlphaKey(0.0f, 0.0f),
                        new GradientAlphaKey(0.92f, 0.12f),
                        new GradientAlphaKey(0.78f, 0.65f),
                        new GradientAlphaKey(0.0f, 1.0f),
                    });
                colLife.color = new ParticleSystem.MinMaxGradient(grad);
                EditorUtility.SetDirty(ps);
            }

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
        int seed,
        SectorFeaturesData sectorFeatures = null)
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
                if (IsPointInsideWaterway(new Vector2(mx, mz), sectorFeatures, 1.5f)) continue;
                if (IsPointInsideClarifierBasin(new Vector2(mx, mz), sectorFeatures, 1.5f)) continue;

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
        int seed,
        SectorFeaturesData sectorFeatures = null)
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
            if (IsPointInsideWaterway(c, sectorFeatures, 1.5f) || IsPointInsideClarifierBasin(c, sectorFeatures, 1.5f)) continue;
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

    private static void BuildWorldLootAnchorPools(
        Transform envRoot,
        Transform dressingRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        WorldPlacementRegistry registry,
        int seed,
        out List<OutdoorLootCrateAnchor> outCrateAnchors,
        out List<LooseWorldItemAnchor> outLooseAnchors,
        SectorFeaturesData sectorFeatures = null)
    {
        Physics.SyncTransforms();
        var crateAnchors = new List<OutdoorLootCrateAnchor>(44);
        var looseAnchors = new List<LooseWorldItemAnchor>(116);

        var rng = new System.Random(seed ^ 0x4C007A11);
        float worldSize = Num(world["worldSizeMeters"]);
        float halfWorld = worldSize * 0.5f;
        string sectorId = Str(world["sectorId"]);
        int sectorRiskTier = 1;
        if (sectorId.IndexOf("sector_06", StringComparison.OrdinalIgnoreCase) >= 0) sectorRiskTier = 4;
        else if (sectorId.IndexOf("sector_05", StringComparison.OrdinalIgnoreCase) >= 0) sectorRiskTier = 3;
        else if (sectorId.IndexOf("sector_04", StringComparison.OrdinalIgnoreCase) >= 0) sectorRiskTier = 3;
        else if (sectorId.IndexOf("sector_03", StringComparison.OrdinalIgnoreCase) >= 0) sectorRiskTier = 2;
        else if (sectorId.IndexOf("altstadt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 sectorId.IndexOf("sector_02", StringComparison.OrdinalIgnoreCase) >= 0) sectorRiskTier = 2;

        var playerSpawns = new List<Vector2>();
        if (world.TryGetValue("playerSpawns", out object spObj) && spObj is List<object> spList)
        {
            foreach (object o in spList)
            {
                var p = (List<object>)((Dictionary<string, object>)o)["position"];
                playerSpawns.Add(new Vector2(Num(p[0]), Num(p[1])));
            }
        }

        var exfilPositions = new List<Vector2>();
        if (world.TryGetValue("exfils", out object exObj) && exObj is List<object> exList)
        {
            foreach (object o in exList)
            {
                var p = (List<object>)((Dictionary<string, object>)o)["position"];
                exfilPositions.Add(new Vector2(Num(p[0]), Num(p[1])));
            }
        }

        var natureZones = new List<(string kind, Vector2 center, float radius)>();
        bool hasDressingZones = false;
        if (world.TryGetValue("dressingZones", out object dzObj) && dzObj is List<object> dzList && dzList.Count > 0)
        {
            hasDressingZones = true;
            foreach (object o in dzList)
            {
                var dz = (Dictionary<string, object>)o;
                string kind = Str(dz["kind"]);
                if (kind == "park_trees" || kind == "forest_edge" || kind == "allotment_gardens" || kind == "parking_lot" || kind == "market_stalls")
                {
                    var c = (List<object>)dz["center"];
                    natureZones.Add((kind, new Vector2(Num(c[0]), Num(c[1])), Num(dz["radiusMeters"])));
                }
            }
        }
        // Pipeline v4 sectors (02-06) may omit dressingZones: derive zones from pavedZones & districts!
        if (!hasDressingZones || natureZones.Count == 0)
        {
            if (world.TryGetValue("pavedZones", out object pzLootObj) && pzLootObj is List<object> pzLootList)
            {
                foreach (object po in pzLootList)
                {
                    if (!(po is Dictionary<string, object> pz)) continue;
                    if (!pz.TryGetValue("center", out object cObj) || !(cObj is List<object> c) || c.Count < 2) continue;
                    string pzKind = pz.TryGetValue("kind", out object kObj) && kObj != null ? Str(kObj) : string.Empty;
                    float rad = 24f;
                    if (pz.TryGetValue("sizeMeters", out object smObj) && smObj is List<object> sm && sm.Count >= 2)
                    {
                        rad = Mathf.Max(12f, Mathf.Max(Num(sm[0]), Num(sm[1])) * 0.5f);
                    }
                    string mappedKind = string.Equals(pzKind, "plaza", StringComparison.OrdinalIgnoreCase) ? "market_stalls" : "parking_lot";
                    natureZones.Add((mappedKind, new Vector2(Num(c[0]), Num(c[1])), rad));
                }
            }
            if (world.TryGetValue("districts", out object distLootObj) && distLootObj is List<object> distLootList)
            {
                foreach (object doObj in distLootList)
                {
                    if (!(doObj is Dictionary<string, object> dist)) continue;
                    if (!dist.TryGetValue("center", out object cObj) || !(cObj is List<object> c) || c.Count < 2) continue;
                    string theme = dist.TryGetValue("theme", out object thObj) && thObj != null ? Str(thObj) : string.Empty;
                    float rad = dist.TryGetValue("radiusMeters", out object rmObj) && rmObj != null ? Num(rmObj) : 65f;
                    string mappedKind = (theme.IndexOf("forest", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         theme.IndexOf("wood", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         theme.IndexOf("wall", StringComparison.OrdinalIgnoreCase) >= 0)
                        ? "forest_edge"
                        : "park_trees";
                    natureZones.Add((mappedKind, new Vector2(Num(c[0]), Num(c[1])), rad));
                }
            }
        }

        float MinDistToRoadEdge(Vector2 pt)
        {
            float best = float.MaxValue;
            for (int ri = 0; ri < roads.Count; ri++)
            {
                var rd = roads[ri];
                float hw = rd.width * 0.5f;
                for (int si = 0; si < rd.pts.Count - 1; si++)
                {
                    float d = DistToSegment2D(pt, rd.pts[si], rd.pts[si + 1]) - hw;
                    if (d < best) best = d;
                }
            }
            return best;
        }

        bool IsFarEnough(Vector2 pt, List<Vector2> list, float minDist)
        {
            float m2 = minDist * minDist;
            for (int i = 0; i < list.Count; i++)
            {
                if ((pt - list[i]).sqrMagnitude < m2) return false;
            }
            return true;
        }

        bool IsValidOutdoorGroundName(string hn)
        {
            return hn.StartsWith("ParkingLot_Asphalt", StringComparison.Ordinal)
                || hn.StartsWith("PavedZone_", StringComparison.Ordinal)
                || hn.StartsWith("Plazas_Cobble", StringComparison.Ordinal)
                || hn.StartsWith("Driveways_Pavers", StringComparison.Ordinal)
                || hn.StartsWith("Walkways_Pavers", StringComparison.Ordinal)
                || hn.IndexOf("Sidewalk", StringComparison.OrdinalIgnoreCase) >= 0
                || hn.IndexOf("Roads_Asphalt", StringComparison.OrdinalIgnoreCase) >= 0
                || hn.IndexOf("Roads_Cobble", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        bool IsValidIndoorFloorCollider(Collider col)
        {
            if (col == null) return false;
            if (col.gameObject.name.StartsWith("Floor_", StringComparison.Ordinal)) return true;
            return col.transform.parent != null && col.transform.parent.name.StartsWith("Floor_", StringComparison.Ordinal);
        }

        bool HasSolidLootOverlap(Vector3 center, float radius, bool ignoreIndoorFloors, Collider ignoreSurfaceCollider)
        {
            Collider[] overlaps = Physics.OverlapSphere(center, radius, ~0, QueryTriggerInteraction.Ignore);
            for (int oi = 0; oi < overlaps.Length; oi++)
            {
                Collider col = overlaps[oi];
                if (col == null || col == ignoreSurfaceCollider || col is TerrainCollider) continue;
                if (IsValidOutdoorGroundName(col.gameObject.name)) continue;
                if (ignoreIndoorFloors && IsValidIndoorFloorCollider(col)) continue;
                return true;
            }
            return false;
        }

        bool TryGroundOutdoorPoint(
            Vector2 pt,
            float halfW,
            float halfD,
            float yawDeg,
            float minSpawnDist,
            float minExfilDist,
            float minRoadEdgePad,
            out Vector3 groundedPos)
        {
            groundedPos = Vector3.zero;
            if (pt.x < 16f || pt.x > worldSize - 16f || pt.y < 16f || pt.y > worldSize - 16f) return false;
            if (!IsFarEnough(pt, playerSpawns, minSpawnDist)) return false;
            if (!IsFarEnough(pt, exfilPositions, minExfilDist)) return false;
            if (MinDistToRoadEdge(pt) < minRoadEdgePad) return false;
            if (IsPointInsideWaterway(pt, sectorFeatures, 1.5f) || IsPointInsideClarifierBasin(pt, sectorFeatures, 1.0f) || IsPointInsideHelipad(pt, sectorFeatures, 1.0f)) return false;

            float slopeDeg = Vector3.Angle(Vector3.up, terrain.terrainData.GetInterpolatedNormal(pt.x / worldSize, pt.y / worldSize));
            if (slopeDeg > 24f) return false;

            WorldObb2D obb = WorldObb2D.FromCenterExtentsYaw(pt.x, pt.y, halfW, halfD, yawDeg);
            if (!registry.CanPlace(in obb, PlacementCategory.StreetProp)) return false;

            float terrainY = terrain.SampleHeight(new Vector3(pt.x, 0f, pt.y));
            float bestY = terrainY;
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(pt.x, terrainY + 45f, pt.y), Vector3.down, 65f, ~0, QueryTriggerInteraction.Ignore);
            float highestY = float.MinValue;
            Collider highestCol = null;
            Vector3 highestNormal = Vector3.up;
            for (int hi = 0; hi < hits.Length; hi++)
            {
                RaycastHit h = hits[hi];
                if (h.collider == null) continue;
                if (h.point.y > highestY)
                {
                    highestY = h.point.y;
                    highestCol = h.collider;
                    highestNormal = h.normal;
                }
            }

            if (highestCol != null)
            {
                bool isValidGround = highestCol is TerrainCollider || IsValidOutdoorGroundName(highestCol.gameObject.name);
                if (!isValidGround) return false;
                if (highestY < terrainY - 0.12f || highestY > terrainY + 0.45f) return false;
                if (Vector3.Angle(Vector3.up, highestNormal) > 24f) return false;
                bestY = highestY;
            }

            // Issue #61: Verify the baked outdoor loose anchor is physically clear of buildings, walls, vehicles, fences, trees & props.
            float probeRadius = Mathf.Max(0.32f, Mathf.Max(halfW, halfD));
            Vector3 probeCenter = new Vector3(pt.x, bestY + probeRadius + 0.06f, pt.y);
            if (HasSolidLootOverlap(probeCenter, probeRadius, ignoreIndoorFloors: false, ignoreSurfaceCollider: null)) return false;

            groundedPos = new Vector3(pt.x, bestY, pt.y);
            return true;
        }

        Bounds ComputePropWorldBounds(Transform tr)
        {
            Bounds b = new Bounds(tr.position, new Vector3(1.0f, 1.0f, 1.0f));
            bool any = false;
            foreach (MeshRenderer mr in tr.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!mr.enabled) continue;
                if (!any) { b = mr.bounds; any = true; }
                else b.Encapsulate(mr.bounds);
            }
            return b;
        }

        bool IsUtilityBoxOrBench(Transform tr, bool wantUtilityBox, bool wantBench)
        {
            string n = tr.name;
            GameObject src = PrefabUtility.GetCorrespondingObjectFromSource(tr.gameObject);
            string arch = src != null ? src.name : string.Empty;
            if (wantUtilityBox && arch.IndexOf("UtilityBox", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (wantBench && (n.StartsWith("PlazaDetail_", StringComparison.Ordinal) || n.StartsWith("PoiYardProp_", StringComparison.Ordinal) ||
                arch.IndexOf("ParkBench", StringComparison.OrdinalIgnoreCase) >= 0 || arch.IndexOf("PlanterBox", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return true;
            }
            foreach (MeshFilter mf in tr.GetComponentsInChildren<MeshFilter>(false))
            {
                if (mf.sharedMesh == null) continue;
                string mn = mf.sharedMesh.name;
                if (wantUtilityBox && mn.IndexOf("UtilityBox", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (wantBench && (mn.IndexOf("ParkBench", StringComparison.OrdinalIgnoreCase) >= 0 || mn.IndexOf("PlanterBox", StringComparison.OrdinalIgnoreCase) >= 0)) return true;
            }
            return false;
        }

        // Collect real placed SetDressing landmarks bucketed by archetype
        var roadsideProps = new List<(Transform tr, string label)>();
        var gardenProps = new List<(Transform tr, string label)>();
        var industrialProps = new List<(Transform tr, string label)>();
        var parkProps = new List<(Transform tr, string label)>();
        var treeProps = new List<(Transform tr, string label)>();

        if (dressingRoot != null)
        {
            void ClassifyOutdoorLootProp(Transform item)
            {
                string n = item.name;
                if (n.StartsWith("CurbParkedCar_RTW", StringComparison.Ordinal)) roadsideProps.Add((item, "Rettungswagen-Depot"));
                else if (n.StartsWith("BusStop_", StringComparison.Ordinal)) roadsideProps.Add((item, "Bushaltestellen-Kiste"));
                else if (n.StartsWith("WarnBarrier_", StringComparison.Ordinal) || n.StartsWith("Barricade_", StringComparison.Ordinal)) roadsideProps.Add((item, "Sperrposten-Kiste"));
                else if (n.StartsWith("DrivewayCar_", StringComparison.Ordinal) || n.StartsWith("CurbParkedCar_", StringComparison.Ordinal)) roadsideProps.Add((item, "Straßenrand-Kiste"));
                else if (n.StartsWith("LotVehicle_", StringComparison.Ordinal) || n.StartsWith("VignetteVeh_", StringComparison.Ordinal))
                {
                    roadsideProps.Add((item, "Parkplatz-Kiste"));
                    industrialProps.Add((item, "Lieferfahrzeug-Cache"));
                }
                else if (n.StartsWith("GardenShed_", StringComparison.Ordinal) || n.StartsWith("AllotmentShed_", StringComparison.Ordinal) || n.StartsWith("BlockShed_", StringComparison.Ordinal)) gardenProps.Add((item, "Gartenhaus-Vorrat"));
                else if (n.StartsWith("AllotmentProp_", StringComparison.Ordinal) || n.StartsWith("GardenProp_", StringComparison.Ordinal) || n.StartsWith("AllotmentBed_", StringComparison.Ordinal) || n.StartsWith("BlockBed_", StringComparison.Ordinal)) gardenProps.Add((item, "Parzellen-Versteck"));
                else if (n.StartsWith("InfillContainer_", StringComparison.Ordinal)) industrialProps.Add((item, "Container-Depot"));
                else if (n.StartsWith("IndPallet_", StringComparison.Ordinal)) industrialProps.Add((item, "Lagerplatz-Kiste"));
                else if (n.StartsWith("TrashBox_", StringComparison.Ordinal)) industrialProps.Add((item, "Sammelbox-Cache"));
                else if (n.StartsWith("MarketStall_", StringComparison.Ordinal)) industrialProps.Add((item, "Marktstand-Depot"));
                else if (n.StartsWith("Nordwall_StoneWall_", StringComparison.Ordinal)) industrialProps.Add((item, "Stadtmauer-Cache"));
                else if (n.StartsWith("ParkTree_", StringComparison.Ordinal) || n.StartsWith("InfillWoodTree_", StringComparison.Ordinal) || n.StartsWith("PerimeterForestTree_", StringComparison.Ordinal) || n.StartsWith("GroveTree", StringComparison.Ordinal)) treeProps.Add((item, "Waldlager-Kiste"));
                else if (n.StartsWith("StreetProp_", StringComparison.Ordinal) || n.StartsWith("PlazaDetail_", StringComparison.Ordinal) || n.StartsWith("PoiYardProp_", StringComparison.Ordinal) || n.StartsWith("VignetteProp_", StringComparison.Ordinal))
                {
                    if (IsUtilityBoxOrBench(item, wantUtilityBox: true, wantBench: false)) industrialProps.Add((item, "Versorgungsbox-Depot"));
                    else if (IsUtilityBoxOrBench(item, wantUtilityBox: false, wantBench: true)) parkProps.Add((item, "Parkbank-Spot"));
                }
            }

            foreach (Transform grp in dressingRoot)
            {
                if (grp.name == "GroundCover_3D") continue;
                if (grp.name == "StorytellingVignettes")
                {
                    foreach (Transform vig in grp)
                    {
                        foreach (Transform item in vig)
                        {
                            ClassifyOutdoorLootProp(item);
                        }
                    }
                    continue;
                }
                foreach (Transform item in grp)
                {
                    ClassifyOutdoorLootProp(item);
                }
            }
        }

        void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        Shuffle(roadsideProps);
        Shuffle(gardenProps);
        Shuffle(industrialProps);
        Shuffle(parkProps);
        Shuffle(treeProps);

        // Issue #61: Random outdoor crates are disabled (crates belong strictly inside curated building interiors).
        // Keep natureZones for OutdoorForest loose item anchor generation below.
        var forestZones = new List<(string kind, Vector2 center, float radius)>();
        foreach (var nz in natureZones)
        {
            if (nz.kind == "park_trees" || nz.kind == "forest_edge") forestZones.Add(nz);
        }

        // =========================================================================
        // LOOSE WORLD ITEM CANDIDATE POOL (~90–120 spots: ~44–50 indoor + ~56–64 outdoor)
        // =========================================================================
        int nextLooseId = 2001;
        var placedOutdoorLooseXZ = new List<Vector2>(72);

        // A) Indoor loose spots across ALL 10 compiled buildings (both floors, zero clipping with props/crates/doors/stairs!)
        BuildingEnemySpawnZone[] allPois = UnityEngine.Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
        Array.Sort(allPois, (a, b) => string.CompareOrdinal(a.gameObject.name, b.gameObject.name));

        for (int bi = 0; bi < allPois.Length; bi++)
        {
            GameObject poi = allPois[bi].gameObject;
            string bId = poi.name.StartsWith("Compiled_", StringComparison.Ordinal) ? poi.name.Substring("Compiled_".Length) : poi.name;
            Transform structRoot = poi.transform.Find("Structure");
            Transform propsRoot = poi.transform.Find("InteriorProps");
            Transform lootRoot = poi.transform.Find("InteriorLoot");
            if (structRoot == null) continue;

            var propBounds = new List<Bounds>();
            var counterSurfaces = new List<Bounds>();
            if (propsRoot != null)
            {
                foreach (Collider pc in propsRoot.GetComponentsInChildren<Collider>(false))
                {
                    Bounds pb = pc.bounds;
                    propBounds.Add(pb);
                    Transform propOwner = pc.transform;
                    while (propOwner.parent != null && propOwner.parent != propsRoot)
                    {
                        propOwner = propOwner.parent;
                    }
                    GameObject srcObj = PrefabUtility.GetCorrespondingObjectFromSource(propOwner.gameObject);
                    string pn = propOwner.name + " " + (srcObj != null ? srcObj.name : string.Empty);
                    if (pn.IndexOf("Counter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pn.IndexOf("Desk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pn.IndexOf("LabBench", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pn.IndexOf("Workbench", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pn.IndexOf("ExamTable", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pn.IndexOf("Kitchen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pn.IndexOf("BreakTable", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        counterSurfaces.Add(pb);
                    }
                }
            }

            var crateBounds = new List<Bounds>();
            if (lootRoot != null)
            {
                foreach (Transform cr in lootRoot)
                {
                    crateBounds.Add(new Bounds(cr.position, new Vector3(1.15f, 0.90f, 1.15f)));
                }
            }

            var doorPts = new List<Vector3>();
            var stairBounds = new List<Bounds>();
            var floorSlabs = new List<Bounds>();
            foreach (Transform t in structRoot.GetComponentsInChildren<Transform>(false))
            {
                if (t.name.StartsWith("DoorLeaf_", StringComparison.Ordinal))
                {
                    doorPts.Add(t.position);
                }
                else if (t.name.StartsWith("Stair", StringComparison.Ordinal))
                {
                    Collider sc = t.GetComponent<Collider>();
                    if (sc != null)
                    {
                        Bounds sb = sc.bounds;
                        sb.Expand(new Vector3(0.45f, 0.25f, 0.45f));
                        stairBounds.Add(sb);
                    }
                }
                else if (t.name.StartsWith("Floor_", StringComparison.Ordinal) && t.GetComponent<MeshRenderer>() != null)
                {
                    floorSlabs.Add(ComputePropWorldBounds(t));
                }
            }

            var buildingLoosePts = new List<Vector3>();

            // Try up to 1 HouseCounter spot per building (verified downward raycast onto flat counter/desk top!)
            Shuffle(counterSurfaces);
            int counterAdded = 0;
            for (int ci = 0; ci < counterSurfaces.Count && counterAdded < 1 && buildingLoosePts.Count < 5; ci++)
            {
                Bounds cb = counterSurfaces[ci];
                float floorBelow = poi.transform.position.y;
                float bestDiff = float.MaxValue;
                for (int fi = 0; fi < floorSlabs.Count; fi++)
                {
                    float fy = floorSlabs[fi].max.y;
                    if (fy <= cb.min.y + 0.25f && (cb.min.y - fy) < bestDiff)
                    {
                        bestDiff = cb.min.y - fy;
                        floorBelow = fy;
                    }
                }
                float surfaceH = cb.max.y - floorBelow;
                if (surfaceH < 0.60f || surfaceH > 1.25f) continue;

                Vector3 probeTop = new Vector3(cb.center.x, cb.max.y + 0.65f, cb.center.z);
                if (!Physics.Raycast(probeTop, Vector3.down, out RaycastHit hit, 1.0f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (Vector3.Angle(Vector3.up, hit.normal) > 12f) continue;
                if (Mathf.Abs(hit.point.y - cb.max.y) > 0.14f) continue;
                // Ensure headroom and surrounding surface are physically clear of walls, shelves, and adjacent props.
                if (HasSolidLootOverlap(hit.point + Vector3.up * 0.21f, 0.16f, ignoreIndoorFloors: true, ignoreSurfaceCollider: hit.collider)) continue;

                buildingLoosePts.Add(hit.point);
                looseAnchors.Add(new LooseWorldItemAnchor
                {
                    AnchorId = nextLooseId++,
                    ZoneKind = 1, // HouseCounter
                    Position = hit.point + Vector3.up * 0.005f,
                    YawDegrees = (float)(rng.NextDouble() * 360.0),
                    BuildingId = bId,
                    SectorRiskTier = sectorRiskTier,
                });
                counterAdded++;
            }

            // Add 3–4 HouseFloor spots spread across available floor slabs (preferring upper & lower floors!)
            Shuffle(floorSlabs);
            int targetPerBuilding = (bi % 2 == 0) ? 5 : 4; // 45 indoor spots across 10 buildings!
            Vector2[] floorOffsets = { new Vector2(0.45f, 0.45f), new Vector2(-0.45f, 0.45f), new Vector2(0.45f, -0.45f), new Vector2(-0.45f, -0.45f), Vector2.zero };
            for (int fi = 0; fi < floorSlabs.Count && buildingLoosePts.Count < targetPerBuilding; fi++)
            {
                Bounds fb = floorSlabs[fi];
                float fTopY = fb.max.y;
                for (int oi = 0; oi < floorOffsets.Length; oi++)
                {
                    Vector2 off = floorOffsets[(oi + fi) % floorOffsets.Length];
                    Vector3 cand = new Vector3(fb.center.x + off.x, fTopY + 0.005f, fb.center.z + off.y);

                    // Confirm solid floor slab directly underneath (never STAIR_VOID!)
                    if (!Physics.Raycast(new Vector3(cand.x, fTopY + 0.55f, cand.z), Vector3.down, out RaycastHit fHit, 0.85f, ~0, QueryTriggerInteraction.Ignore))
                        continue;
                    if (Mathf.Abs(fHit.point.y - fTopY) > 0.12f || Vector3.Angle(Vector3.up, fHit.normal) > 15f)
                        continue;

                    Bounds itemProbe = new Bounds(cand + Vector3.up * 0.16f, new Vector3(0.48f, 0.30f, 0.48f));
                    bool blocked = false;
                    for (int pi = 0; pi < propBounds.Count; pi++)
                    {
                        Bounds exp = propBounds[pi];
                        exp.Expand(new Vector3(0.24f, 0.05f, 0.24f));
                        if (itemProbe.Intersects(exp)) { blocked = true; break; }
                    }
                    if (blocked) continue;
                    for (int ci = 0; ci < crateBounds.Count; ci++)
                    {
                        if (itemProbe.Intersects(crateBounds[ci])) { blocked = true; break; }
                    }
                    if (blocked) continue;
                    for (int si = 0; si < stairBounds.Count; si++)
                    {
                        if (itemProbe.Intersects(stairBounds[si])) { blocked = true; break; }
                    }
                    if (blocked) continue;
                    for (int di = 0; di < doorPts.Count; di++)
                    {
                        if (Mathf.Abs(doorPts[di].y - fTopY) > 1.8f) continue;
                        if (Vector2.Distance(new Vector2(cand.x, cand.z), new Vector2(doorPts[di].x, doorPts[di].z)) < 1.15f)
                        {
                            blocked = true;
                            break;
                        }
                    }
                    if (blocked) continue;
                    for (int li = 0; li < buildingLoosePts.Count; li++)
                    {
                        if (Mathf.Abs(buildingLoosePts[li].y - cand.y) < 1.5f &&
                            Vector2.Distance(new Vector2(cand.x, cand.z), new Vector2(buildingLoosePts[li].x, buildingLoosePts[li].z)) < 1.85f)
                        {
                            blocked = true;
                            break;
                        }
                    }
                    if (blocked) continue;
                    // Issue #61: Real physics clearance check against walls, doors, crates, stairs, and props.
                    if (HasSolidLootOverlap(fHit.point + Vector3.up * 0.30f, 0.24f, ignoreIndoorFloors: true, ignoreSurfaceCollider: fHit.collider)) continue;

                    buildingLoosePts.Add(cand);
                    looseAnchors.Add(new LooseWorldItemAnchor
                    {
                        AnchorId = nextLooseId++,
                        ZoneKind = 0, // HouseFloor
                        Position = fHit.point + Vector3.up * 0.005f,
                        YawDegrees = (float)(rng.NextDouble() * 360.0),
                        BuildingId = bId,
                        SectorRiskTier = sectorRiskTier,
                    });
                    break;
                }
            }
        }

        // B) Outdoor loose spots across Roadside (2), Garden (3), Forest (4), Industrial (5), Park (6) — target ~62 outdoor spots!
        void FillOutdoorLooseFromProps(List<(Transform tr, string label)> source, int zoneKind, int targetCount, float minRoadPad)
        {
            int added = 0;
            for (int i = 0; i < source.Count && added < targetCount; i++)
            {
                Bounds b = ComputePropWorldBounds(source[i].tr);
                Vector2 center = new Vector2(b.center.x, b.center.z);
                float extX = Mathf.Max(0.3f, b.extents.x);
                float extZ = Mathf.Max(0.3f, b.extents.z);
                Vector2[] dirs = { Vector2.right, Vector2.left, Vector2.up, Vector2.down };
                int sd = rng.Next(4);

                for (int di = 0; di < 4; di++)
                {
                    Vector2 dir = dirs[(sd + di) % 4];
                    float reach = (Mathf.Abs(dir.x) > 0.5f ? extX : extZ) + Mathf.Lerp(1.3f, 2.5f, (float)rng.NextDouble());
                    Vector2 cand = center + dir * reach;
                    if (!IsFarEnough(cand, placedOutdoorLooseXZ, 6.8f)) continue;
                    float yaw = (float)(rng.NextDouble() * 360.0);
                    if (TryGroundOutdoorPoint(cand, 0.28f, 0.28f, yaw, minSpawnDist: 16f, minExfilDist: 12f, minRoadEdgePad: minRoadPad, out Vector3 grounded))
                    {
                        placedOutdoorLooseXZ.Add(cand);
                        looseAnchors.Add(new LooseWorldItemAnchor
                        {
                            AnchorId = nextLooseId++,
                            ZoneKind = zoneKind,
                            Position = grounded + Vector3.up * 0.005f,
                            YawDegrees = yaw,
                            BuildingId = string.Empty,
                            SectorRiskTier = sectorRiskTier,
                        });
                        added++;
                        break;
                    }
                }
            }
        }

        FillOutdoorLooseFromProps(roadsideProps, 2, targetCount: 14, minRoadPad: 0.8f);
        FillOutdoorLooseFromProps(gardenProps, 3, targetCount: 13, minRoadPad: 1.8f);
        FillOutdoorLooseFromProps(industrialProps, 5, targetCount: 11, minRoadPad: 1.2f);
        FillOutdoorLooseFromProps(parkProps, 6, targetCount: 12, minRoadPad: 1.0f);

        // OutdoorForest (4) from park_trees / forest_edge clearings + woodland trees
        int forestLooseAdded = 0;
        for (int zi = 0; zi < forestZones.Count && forestLooseAdded < 14; zi++)
        {
            var fz = forestZones[zi];
            for (int att = 0; att < 50 && forestLooseAdded < 14; att++)
            {
                float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                float r = 6f + (float)(rng.NextDouble() * Mathf.Max(10f, fz.radius - 6f));
                Vector2 cand = fz.center + new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r);
                if (!IsFarEnough(cand, placedOutdoorLooseXZ, 7.0f)) continue;
                float yaw = (float)(rng.NextDouble() * 360.0);
                if (TryGroundOutdoorPoint(cand, 0.28f, 0.28f, yaw, minSpawnDist: 16f, minExfilDist: 12f, minRoadEdgePad: 6f, out Vector3 grounded))
                {
                    placedOutdoorLooseXZ.Add(cand);
                    looseAnchors.Add(new LooseWorldItemAnchor
                    {
                        AnchorId = nextLooseId++,
                        ZoneKind = 4, // OutdoorForest
                        Position = grounded + Vector3.up * 0.005f,
                        YawDegrees = yaw,
                        BuildingId = string.Empty,
                        SectorRiskTier = sectorRiskTier,
                    });
                    forestLooseAdded++;
                    if (forestLooseAdded % 4 == 0) break;
                }
            }
        }
        if (forestLooseAdded < 12)
        {
            FillOutdoorLooseFromProps(treeProps, 4, targetCount: 12 - forestLooseAdded, minRoadPad: 5.0f);
        }

        // Guarantee >= 100 total loose anchors even if a map has fewer street benches/industrial props
        int looseSafety = 0;
        while (looseAnchors.Count < 104 && looseSafety < 320)
        {
            looseSafety++;
            int q = looseSafety % 4;
            float bx = (q % 2 == 0) ? Mathf.Lerp(26f, halfWorld - 18f, (float)rng.NextDouble()) : Mathf.Lerp(halfWorld + 18f, worldSize - 26f, (float)rng.NextDouble());
            float bz = (q < 2) ? Mathf.Lerp(26f, halfWorld - 18f, (float)rng.NextDouble()) : Mathf.Lerp(halfWorld + 18f, worldSize - 26f, (float)rng.NextDouble());
            Vector2 cand = new Vector2(bx, bz);
            if (!IsFarEnough(cand, placedOutdoorLooseXZ, 6.5f)) continue;
            float yaw = (float)(rng.NextDouble() * 360.0);
            if (TryGroundOutdoorPoint(cand, 0.28f, 0.28f, yaw, minSpawnDist: 16f, minExfilDist: 12f, minRoadEdgePad: 2.0f, out Vector3 grounded))
            {
                placedOutdoorLooseXZ.Add(cand);
                int zk = 2 + (looseSafety % 5);
                looseAnchors.Add(new LooseWorldItemAnchor
                {
                    AnchorId = nextLooseId++,
                    ZoneKind = zk,
                    Position = grounded + Vector3.up * 0.005f,
                    YawDegrees = yaw,
                    BuildingId = string.Empty,
                    SectorRiskTier = sectorRiskTier,
                });
            }
        }

        // Issue #61: Final post-generation clearance audit guaranteeing zero baked loose anchors inside any object/obstacle.
        IReadOnlyList<WorldObb2D> bakedObstacles = WorldLootSpawnPlanner.ExtractObstacles(registry);
        int rejectedLoose = 0;
        for (int i = looseAnchors.Count - 1; i >= 0; i--)
        {
            LooseWorldItemAnchor la = looseAnchors[i];
            bool isCounter = la.ZoneKind == 1;
            bool isIndoor = la.ZoneKind == 0 || isCounter;
            bool valid;

            if (isIndoor)
            {
                if (Physics.Raycast(la.Position + Vector3.up * 0.45f, Vector3.down, out RaycastHit sHit, 0.90f, ~0, QueryTriggerInteraction.Ignore))
                {
                    float probeR = isCounter ? 0.16f : 0.24f;
                    valid = !HasSolidLootOverlap(sHit.point + Vector3.up * (probeR + 0.06f), probeR, ignoreIndoorFloors: true, ignoreSurfaceCollider: sHit.collider);
                }
                else
                {
                    valid = false;
                }
            }
            else
            {
                valid = WorldLootSpawnPlanner.IsPositionClearOfObstacles(
                            new SimVector3(la.Position.x, la.Position.y, la.Position.z),
                            0.28f,
                            bakedObstacles,
                            extraMargin: 0.15f) &&
                        !HasSolidLootOverlap(la.Position + Vector3.up * 0.38f, 0.32f, ignoreIndoorFloors: false, ignoreSurfaceCollider: null);
            }

            if (!valid)
            {
                looseAnchors.RemoveAt(i);
                rejectedLoose++;
            }
        }

        if (rejectedLoose > 0)
        {
            Debug.LogWarning($"[WorldCompilerEditor] Rejected {rejectedLoose} loose item anchor(s) failing final object-clearance audit ({sectorId}).");
        }

        outCrateAnchors = crateAnchors;
        outLooseAnchors = looseAnchors;
    }

    private static LargeMapWorldRuntime ConfigureLargeMapRuntime(
        Dictionary<string, object> world,
        Terrain terrain,
        List<OutdoorLootCrateAnchor> outdoorCrateAnchors,
        List<LooseWorldItemAnchor> looseItemAnchors)
    {
        var go = new GameObject("LargeMapWorldRuntime");
        var rt = go.AddComponent<LargeMapWorldRuntime>();

        var bal = (Dictionary<string, object>)world["balancing"];
        var horde = (Dictionary<string, object>)bal["hordeSpawnConfig"];
        GameObject walkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Zombie_Walker.prefab");
        GameObject runnerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Zombie_Runner.prefab");
        GameObject supplyCratePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Interactables/LootCrate_Supply.prefab");
        GameObject medCratePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Interactables/LootCrate_Med.prefab");
        GameObject techCratePrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Interactables/LootCrate_Tech.prefab");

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
        so.FindProperty("_supplyCratePrefab").objectReferenceValue = supplyCratePrefab;
        so.FindProperty("_medCratePrefab").objectReferenceValue = medCratePrefab;
        so.FindProperty("_techCratePrefab").objectReferenceValue = techCratePrefab;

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

        SerializedProperty spawnOutdoorCratesProp = so.FindProperty("_spawnOutdoorCrates");
        if (spawnOutdoorCratesProp != null)
        {
            spawnOutdoorCratesProp.boolValue = false;
        }

        SerializedProperty cratesProp = so.FindProperty("_outdoorCrateAnchors");
        if (cratesProp != null && outdoorCrateAnchors != null)
        {
            cratesProp.ClearArray();
            for (int i = 0; i < outdoorCrateAnchors.Count; i++)
            {
                OutdoorLootCrateAnchor ca = outdoorCrateAnchors[i];
                cratesProp.InsertArrayElementAtIndex(i);
                SerializedProperty elem = cratesProp.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("AnchorId").intValue = ca.AnchorId;
                elem.FindPropertyRelative("Label").stringValue = ca.Label ?? string.Empty;
                elem.FindPropertyRelative("Archetype").intValue = ca.Archetype;
                elem.FindPropertyRelative("Position").vector3Value = ca.Position;
                elem.FindPropertyRelative("YawDegrees").floatValue = ca.YawDegrees;
                elem.FindPropertyRelative("SectorRiskTier").intValue = ca.SectorRiskTier;
            }
        }

        SerializedProperty looseProp = so.FindProperty("_looseItemAnchors");
        if (looseProp != null && looseItemAnchors != null)
        {
            looseProp.ClearArray();
            for (int i = 0; i < looseItemAnchors.Count; i++)
            {
                LooseWorldItemAnchor la = looseItemAnchors[i];
                looseProp.InsertArrayElementAtIndex(i);
                SerializedProperty elem = looseProp.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("AnchorId").intValue = la.AnchorId;
                elem.FindPropertyRelative("ZoneKind").intValue = la.ZoneKind;
                elem.FindPropertyRelative("Position").vector3Value = la.Position;
                elem.FindPropertyRelative("YawDegrees").floatValue = la.YawDegrees;
                elem.FindPropertyRelative("BuildingId").stringValue = la.BuildingId ?? string.Empty;
                elem.FindPropertyRelative("SectorRiskTier").intValue = la.SectorRiskTier;
            }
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
            Vector3 defaultSpawnPos = worldRuntime.PlayerSpawns[0].Position;
            float defaultSpawnYaw = worldRuntime.PlayerSpawns[0].FacingDegrees;
            var so = new SerializedObject(coord);
            so.FindProperty("_raidSpawnPosition").vector3Value = defaultSpawnPos;
            so.ApplyModifiedPropertiesWithoutUndo();

            // BUG-048 safety net: place PlayerRig at _raidSpawnPosition instead of (0,0,0) under perimeter terrain.
            GameObject playerRig = GameObject.Find("PlayerRig");
            if (playerRig != null)
            {
                playerRig.transform.SetPositionAndRotation(defaultSpawnPos, Quaternion.Euler(0f, defaultSpawnYaw, 0f));
                EditorUtility.SetDirty(playerRig.transform);
            }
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
            surface = navGo.AddComponent<NavMeshSurface>();
        }
        else if (surface.transform.parent != null)
        {
            surface.transform.SetParent(null, true);
        }
        // Issue #73: Keep NavMeshSurface as the very first scene root so OnEnable() registers NavMeshData
        // before StreetPatrolEnemies and RaiderPatrolEnemies initialize their NavMeshAgents in Standalone builds.
        surface.transform.SetAsFirstSibling();

        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.overrideVoxelSize = true;
        surface.voxelSize = 0.08f; // Mandatory Phase-0 indoor 1.52m doorway clearance!
        surface.overrideTileSize = true;
        surface.tileSize = 256;    // Bounded tile memory on 600x600m terrain
        Physics.SyncTransforms();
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

    private static TerrainLayer[] EnsureTerrainLayers(string layerPreset = "suburb_autumn", bool isPipelineV4 = false)
    {
        Directory.CreateDirectory(TerrainLayerRoot);
        bool isAltstadt = string.Equals(layerPreset, "altstadt_historic", StringComparison.OrdinalIgnoreCase);

        TerrainLayer asphalt = (isPipelineV4 && !isAltstadt)
            ? LoadOrCreateTerrainLayer(
                "TL_V4_Asphalt",
                $"{TexRoot}/V4/Architecture/T_V4_Asphalt_Cracked_Albedo.png",
                $"{TexRoot}/V4/Architecture/T_V4_Asphalt_Cracked_Normal.png",
                new Vector2(6.5f, 6.5f),
                0.10f)
            : LoadOrCreateTerrainLayer(
                "TL_Asphalt",
                $"{TexRoot}/T_Asphalt_Albedo.png",
                $"{TexRoot}/T_Asphalt_Normal.png",
                new Vector2(7f, 7f),
                0.10f);

        // Dry late-autumn lawn grass (replaces legacy T_Hedge leaves!)
        TerrainLayer grass = LoadOrCreateTerrainLayer(
            "TL_GrassMoss",
            $"{TexRoot}/T_Terrain_AutumnGrass_Albedo.png",
            $"{TexRoot}/T_Terrain_AutumnGrass_Normal.png",
            new Vector2(5.5f, 5.5f),
            0.05f);

        TerrainLayer pavement = isAltstadt
            ? LoadOrCreateTerrainLayer(
                "TL_AltstadtCobble",
                $"{TexRoot}/T_Terrain_Cobblestone_Albedo.png",
                $"{TexRoot}/T_Terrain_Cobblestone_Normal.png",
                new Vector2(4.2f, 4.2f),
                0.12f)
            : (isPipelineV4
                ? LoadOrCreateTerrainLayer(
                    "TL_V4_Sidewalk",
                    $"{TexRoot}/V4/Architecture/T_V4_Sidewalk_Weathered_Albedo.png",
                    $"{TexRoot}/V4/Architecture/T_V4_Sidewalk_Weathered_Normal.png",
                    new Vector2(5.2f, 5.2f),
                    0.10f)
                : LoadOrCreateTerrainLayer(
                    "TL_ConcreteCobble",
                    $"{TexRoot}/T_Concrete_Albedo.png",
                    $"{TexRoot}/T_Concrete_Normal.png",
                    new Vector2(5.2f, 5.2f),
                    0.10f));

        // Dry forest floor & autumn humus (replaces legacy T_Plaster!)
        TerrainLayer forestFloor = LoadOrCreateTerrainLayer(
            "TL_GravelSoil",
            $"{TexRoot}/T_Terrain_ForestFloor_Albedo.png",
            $"{TexRoot}/T_Terrain_ForestFloor_Normal.png",
            new Vector2(5.5f, 5.5f),
            0.05f);

        return new[] { asphalt, grass, pavement, forestFloor };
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

    private static List<Vector2> ParseWalkwayPoints(Dictionary<string, object> wk)
    {
        var pts = new List<Vector2>();
        if (wk == null) return pts;
        if (wk.TryGetValue("points", out object ptsObj) && ptsObj is List<object> ptsList && ptsList.Count >= 2)
        {
            foreach (object po in ptsList)
            {
                if (po is List<object> pair && pair.Count >= 2)
                {
                    Vector2 v = new Vector2(Num(pair[0]), Num(pair[1]));
                    if (pts.Count == 0 || Vector2.Distance(pts[pts.Count - 1], v) >= 0.10f)
                        pts.Add(v);
                }
            }
        }
        if (pts.Count < 2 &&
            wk.TryGetValue("start", out object stObj) && stObj is List<object> st && st.Count >= 2 &&
            wk.TryGetValue("end", out object enObj) && enObj is List<object> en && en.Count >= 2)
        {
            pts.Clear();
            Vector2 a = new Vector2(Num(st[0]), Num(st[1]));
            Vector2 b = new Vector2(Num(en[0]), Num(en[1]));
            pts.Add(a);
            if (Vector2.Distance(a, b) >= 0.10f) pts.Add(b);
        }
        return pts;
    }

    private static List<(string kind, string surface, float width, List<Vector2> pts)> ParseRoadPolylines(Dictionary<string, object> world)
    {
        var result = new List<(string, string, float, List<Vector2>)>();
        foreach (object o in (List<object>)world["roads"])
        {
            var r = (Dictionary<string, object>)o;
            var pts = new List<Vector2>();
            foreach (object po in (List<object>)r["points"])
            {
                var p = (List<object>)po;
                pts.Add(new Vector2(Num(p[0]), Num(p[1])));
            }
            string surf = r.TryGetValue("surface", out object sObj) && sObj != null ? Str(sObj) : "asphalt";
            result.Add((Str(r["kind"]), surf, Num(r["widthMeters"]), pts));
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
        RenderShotSized(cam, pos, lookAt, filePath, 1280, 720);
    }

    private static void RenderShotSized(Camera cam, Vector3 pos, Vector3 lookAt, string filePath, int width, int height)
    {
        cam.transform.position = pos;
        cam.transform.LookAt(lookAt);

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
        if (openingKind == "WIN_SHOP") return $"{ModRoot}/Mod_Wall_Ext_ShopWindow_{variant}_2m.fbx";
        if (openingKind == "WIN") return $"{ModRoot}/Mod_Wall_Ext_Window_{variant}_2m.fbx";
        if (openingKind == "WIN_BROKEN") return $"{ModRoot}/Mod_Wall_Ext_WindowBroken_{variant}_2m.fbx";
        if (openingKind == "WIN_BOARDED") return $"{ModRoot}/Mod_Wall_Ext_WindowBoarded_{variant}_2m.fbx";
        return $"{ModRoot}/Mod_Wall_Ext_{variant}_2m.fbx";
    }

    private static Material ResolvePoiRoofMaterial(string roofStyle, string explicitMat, Dictionary<string, Material> mats, bool isPipelineV4 = false)
    {
        if (!string.IsNullOrEmpty(explicitMat))
        {
            string mapped = isPipelineV4 ? MapToV4MaterialName(explicitMat, mats) : explicitMat;
            if (mats.TryGetValue(mapped, out Material em) && em != null) return em;
            if (mats.TryGetValue(explicitMat, out Material em2) && em2 != null) return em2;
        }
        string rs = (roofStyle ?? string.Empty).ToLowerInvariant();
        if (rs.Contains("terracotta"))
        {
            string key = isPipelineV4 ? "Mat_V4_RoofTiles_Mossy" : "Mat_RoofTiles_Terracotta";
            if (mats.TryGetValue(key, out Material tc)) return tc;
        }
        if (rs.Contains("brown"))
        {
            string key = isPipelineV4 ? "Mat_V4_RoofTiles_WeatheredBrown" : "Mat_RoofTiles_WeatheredBrown";
            if (mats.TryGetValue(key, out Material br)) return br;
        }
        if (rs.Contains("flat") || rs.Contains("shed"))
        {
            if (mats.TryGetValue("Mat_Roof_BitumenFlat", out Material bf)) return bf;
        }
        string slKey = isPipelineV4 ? "Mat_V4_RoofSlate_Weathered" : "Mat_RoofSlate";
        return mats.TryGetValue(slKey, out Material sl) ? sl : (mats.TryGetValue("Mat_RoofSlate", out Material slFb) ? slFb : null);
    }

    private static void ApplyModularWallSlots(GameObject go, Material extMat, Material intWallMat, Material windowFrameMat, Material intTrimMat)
    {
        if (go == null) return;
        foreach (MeshRenderer mr in go.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] shared = mr.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] == null) continue;
                string raw = shared[i].name;
                int dot = raw.IndexOf('.');
                string mn = dot > 0 ? raw.Substring(0, dot) : raw;
                if ((mn.Equals("Slot_ExtWall", StringComparison.OrdinalIgnoreCase) || mn.Equals("Mat_ClinkerBrick", StringComparison.OrdinalIgnoreCase)) && extMat != null)
                {
                    shared[i] = extMat; changed = true;
                }
                else if (mn.Equals("Slot_IntWall", StringComparison.OrdinalIgnoreCase) && intWallMat != null)
                {
                    shared[i] = intWallMat; changed = true;
                }
                else if (mn.Equals("Slot_WindowFrame", StringComparison.OrdinalIgnoreCase) && windowFrameMat != null)
                {
                    shared[i] = windowFrameMat; changed = true;
                }
                else if (mn.Equals("Slot_IntTrim", StringComparison.OrdinalIgnoreCase) && intTrimMat != null)
                {
                    shared[i] = intTrimMat; changed = true;
                }
            }
            if (changed) mr.sharedMaterials = shared;
        }
    }

    private static void ApplyDormerSlots(GameObject go, Material wallMat, Material roofMat, Material frameMat)
    {
        if (go == null) return;
        foreach (MeshRenderer mr in go.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] shared = mr.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] == null) continue;
                string raw = shared[i].name;
                int dot = raw.IndexOf('.');
                string mn = dot > 0 ? raw.Substring(0, dot) : raw;
                if (mn.Equals("Slot_ExtWall", StringComparison.OrdinalIgnoreCase) && wallMat != null) { shared[i] = wallMat; changed = true; }
                else if (mn.Equals("Slot_Roof", StringComparison.OrdinalIgnoreCase) && roofMat != null) { shared[i] = roofMat; changed = true; }
                else if (mn.Equals("Slot_WindowFrame", StringComparison.OrdinalIgnoreCase) && frameMat != null) { shared[i] = frameMat; changed = true; }
            }
            if (changed) mr.sharedMaterials = shared;
        }
    }

    /// <summary>
    /// Builds a crisp procedural POI Gable, Walmdach (Hip), or Industrial Shed roof with exact 0.40m overhangs,
    /// real-world meter UVs (0.42/m, zero texture stretching!), and flush exterior gable walls (submesh 1).
    /// </summary>
    private static GameObject BuildProceduralPoiRoof(
        Transform parent,
        string buildingId,
        float bw,
        float bd,
        float roofY,
        float roofH,
        float overhang,
        bool isHip,
        bool isShed,
        Material roofMat,
        Material gableWallMat)
    {
        var verts = new List<Vector3>(128);
        var uvs = new List<Vector2>(128);
        var trisRoof = new List<int>(192);
        var trisGable = new List<int>(64);
        const float uvRoof = 0.42f;
        const float uvWall = 0.36f;

        void AddTri(List<int> targetTris, Vector3 a, Vector3 b, Vector3 c, float uvScale)
        {
            int idx = verts.Count;
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            Vector3 ax = Mathf.Abs(n.y) > 0.85f ? Vector3.right : Vector3.Cross(Vector3.up, n).normalized;
            if (ax.sqrMagnitude < 0.01f) ax = Vector3.right;
            Vector3 ay = Vector3.Cross(n, ax).normalized;

            verts.Add(a); verts.Add(b); verts.Add(c);
            uvs.Add(new Vector2(Vector3.Dot(a, ax) * uvScale, Vector3.Dot(a, ay) * uvScale));
            uvs.Add(new Vector2(Vector3.Dot(b, ax) * uvScale, Vector3.Dot(b, ay) * uvScale));
            uvs.Add(new Vector2(Vector3.Dot(c, ax) * uvScale, Vector3.Dot(c, ay) * uvScale));
            targetTris.Add(idx); targetTris.Add(idx + 1); targetTris.Add(idx + 2);
        }

        void AddQuad(List<int> targetTris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uvScale)
        {
            AddTri(targetTris, a, b, c, uvScale);
            AddTri(targetTris, a, c, d, uvScale);
        }

        float hx = bw * 0.5f;
        float hz = bd * 0.5f;
        float ohx = hx + overhang;
        float ohz = hz + overhang;
        bool ridgeAlongX = bw >= bd;

        if (isShed)
        {
            // Mono-pitch shed roof rising toward +Z (North) — closed watertight thick slab with soffit & fascia caps (BUG-025!)
            float yLow = -0.08f;
            float yHigh = roofH;
            float tShed = 0.16f;
            Vector3 r0 = new Vector3(-ohx, yLow + tShed, -ohz);
            Vector3 r1 = new Vector3(ohx, yLow + tShed, -ohz);
            Vector3 r2 = new Vector3(ohx, yHigh + tShed, ohz);
            Vector3 r3 = new Vector3(-ohx, yHigh + tShed, ohz);
            Vector3 r0b = r0 - Vector3.up * tShed;
            Vector3 r1b = r1 - Vector3.up * tShed;
            Vector3 r2b = r2 - Vector3.up * tShed;
            Vector3 r3b = r3 - Vector3.up * tShed;
            AddQuad(trisRoof, r0, r3, r2, r1, uvRoof);       // Top slope (+Y,-Z)
            AddQuad(trisRoof, r0b, r1b, r2b, r3b, uvRoof);   // Bottom soffit (-Y,+Z)
            AddQuad(trisRoof, r0, r1, r1b, r0b, uvRoof);     // South eaves fascia (-Z)
            AddQuad(trisRoof, r2, r3, r3b, r2b, uvRoof);     // North high fascia (+Z)
            AddQuad(trisRoof, r3, r0, r0b, r3b, uvRoof);     // West verge (-X)
            AddQuad(trisRoof, r1, r2, r2b, r1b, uvRoof);     // East verge (+X)
            // Flush gable side wedges & tall back wall matching wall plane (±hx, ±hz)
            float wLow = 0f;
            float wHigh = roofH - 0.04f;
            float gx = hx + 0.14f;
            float gz = hz + 0.14f;
            AddTri(trisGable, new Vector3(-gx, wLow, -gz), new Vector3(-gx, wLow, gz), new Vector3(-gx, wHigh, gz), uvWall);
            AddTri(trisGable, new Vector3(gx, wLow, gz), new Vector3(gx, wLow, -gz), new Vector3(gx, wHigh, gz), uvWall);
            AddQuad(trisGable, new Vector3(-gx, wLow, gz), new Vector3(gx, wLow, gz), new Vector3(gx, wHigh, gz), new Vector3(-gx, wHigh, gz), uvWall);
        }
        else if (isHip)
        {
            // True 4-sided Central European Walmdach (Hip Roof) — watertight outward normals on BOTH orientations (BUG-025!)
            float eaveY = -0.10f;
            float rx = ridgeAlongX ? Mathf.Max(0.4f, hx * 0.46f) : 0f;
            float rz = ridgeAlongX ? 0f : Mathf.Max(0.4f, hz * 0.46f);

            Vector3 cSW = new Vector3(-ohx, eaveY, -ohz);
            Vector3 cSE = new Vector3(ohx, eaveY, -ohz);
            Vector3 cNE = new Vector3(ohx, eaveY, ohz);
            Vector3 cNW = new Vector3(-ohx, eaveY, ohz);
            Vector3 topA = new Vector3(-rx, roofH, -rz);
            Vector3 topB = new Vector3(rx, roofH, rz);

            if (ridgeAlongX)
            {
                AddQuad(trisRoof, cSW, topA, topB, cSE, uvRoof); // South slope (+Y,-Z)
                AddQuad(trisRoof, cNE, topB, topA, cNW, uvRoof); // North slope (+Y,+Z)
                AddTri(trisRoof, cNW, topA, cSW, uvRoof);        // West hip (-X,+Y)
                AddTri(trisRoof, cSE, topB, cNE, uvRoof);        // East hip (+X,+Y)
            }
            else
            {
                AddQuad(trisRoof, cNW, topB, topA, cSW, uvRoof); // West slope (-X,+Y) — fixed outward winding!
                AddQuad(trisRoof, cSE, topA, topB, cNE, uvRoof); // East slope (+X,+Y) — fixed outward winding!
                AddTri(trisRoof, cSW, topA, cSE, uvRoof);        // South hip (+Y,-Z)
                AddTri(trisRoof, cNE, topB, cNW, uvRoof);        // North hip (+Y,+Z)
            }
            // Closed horizontal soffit underside (-Y down)
            AddQuad(trisRoof, cSW, cSE, cNE, cNW, uvRoof);
        }
        else
        {
            // Pitched Gable Roof: flush gable triangles on building exterior walls + watertight overhanging thick roof slabs (BUG-025!)
            float eaveDrop = ridgeAlongX ? (overhang * (roofH / Mathf.Max(1f, hz))) : (overhang * (roofH / Mathf.Max(1f, hx)));
            float eaveY = -eaveDrop;
            float tRoof = 0.16f;

            if (ridgeAlongX)
            {
                // Ridge along X; eaves on South (-Z) and North (+Z); flush gable walls on West (-X) and East (+X)
                Vector3 sW = new Vector3(-ohx, eaveY + tRoof, -ohz);
                Vector3 sE = new Vector3(ohx, eaveY + tRoof, -ohz);
                Vector3 nE = new Vector3(ohx, eaveY + tRoof, ohz);
                Vector3 nW = new Vector3(-ohx, eaveY + tRoof, ohz);
                Vector3 rW = new Vector3(-ohx, roofH + tRoof, 0f);
                Vector3 rE = new Vector3(ohx, roofH + tRoof, 0f);
                // Top slopes
                AddQuad(trisRoof, sW, rW, rE, sE, uvRoof);
                AddQuad(trisRoof, nE, rE, rW, nW, uvRoof);
                // Soffits underside (shifted down by tRoof)
                Vector3 sWb = sW - Vector3.up * tRoof; Vector3 sEb = sE - Vector3.up * tRoof;
                Vector3 nEb = nE - Vector3.up * tRoof; Vector3 nWb = nW - Vector3.up * tRoof;
                Vector3 rWb = rW - Vector3.up * tRoof; Vector3 rEb = rE - Vector3.up * tRoof;
                AddQuad(trisRoof, sWb, sEb, rEb, rWb, uvRoof);
                AddQuad(trisRoof, nEb, nWb, rWb, rEb, uvRoof);
                // Eaves fascia caps (South -Z & North +Z)
                AddQuad(trisRoof, sW, sE, sEb, sWb, uvRoof);
                AddQuad(trisRoof, nE, nW, nWb, nEb, uvRoof);
                // Verge edge caps (West -X & East +X)
                AddQuad(trisRoof, sW, sWb, rWb, rW, uvRoof);
                AddQuad(trisRoof, rW, rWb, nWb, nW, uvRoof);
                AddQuad(trisRoof, sEb, sE, rE, rEb, uvRoof);
                AddQuad(trisRoof, rEb, rE, nE, nEb, uvRoof);
                // Flush exterior gable triangles sitting EXACTLY on x = ±(hx + 0.14)
                float gx = hx + 0.14f;
                float gz = hz + 0.14f;
                AddTri(trisGable, new Vector3(-gx, -0.04f, gz), new Vector3(-gx, roofH + 0.04f, 0f), new Vector3(-gx, -0.04f, -gz), uvWall);
                AddTri(trisGable, new Vector3(gx, -0.04f, -gz), new Vector3(gx, roofH + 0.04f, 0f), new Vector3(gx, -0.04f, gz), uvWall);
            }
            else
            {
                Vector3 wS = new Vector3(-ohx, eaveY + tRoof, -ohz);
                Vector3 wN = new Vector3(-ohx, eaveY + tRoof, ohz);
                Vector3 eN = new Vector3(ohx, eaveY + tRoof, ohz);
                Vector3 eS = new Vector3(ohx, eaveY + tRoof, -ohz);
                Vector3 rS = new Vector3(0f, roofH + tRoof, -ohz);
                Vector3 rN = new Vector3(0f, roofH + tRoof, ohz);
                AddQuad(trisRoof, wN, rN, rS, wS, uvRoof);
                AddQuad(trisRoof, eS, rS, rN, eN, uvRoof);
                Vector3 wSb = wS - Vector3.up * tRoof; Vector3 wNb = wN - Vector3.up * tRoof;
                Vector3 eNb = eN - Vector3.up * tRoof; Vector3 eSb = eS - Vector3.up * tRoof;
                Vector3 rSb = rS - Vector3.up * tRoof; Vector3 rNb = rN - Vector3.up * tRoof;
                AddQuad(trisRoof, wNb, wSb, rSb, rNb, uvRoof);
                AddQuad(trisRoof, eSb, eNb, rNb, rSb, uvRoof);
                // Eaves fascia caps (West -X & East +X)
                AddQuad(trisRoof, wN, wS, wSb, wNb, uvRoof);
                AddQuad(trisRoof, eS, eN, eNb, eSb, uvRoof);
                // Verge edge caps (South -Z & North +Z — previously missing!)
                AddQuad(trisRoof, wS, rS, rSb, wSb, uvRoof);
                AddQuad(trisRoof, rS, eS, eSb, rSb, uvRoof);
                AddQuad(trisRoof, rN, wN, wNb, rNb, uvRoof);
                AddQuad(trisRoof, eN, rN, rNb, eNb, uvRoof);
                float gx = hx + 0.14f;
                float gz = hz + 0.14f;
                AddTri(trisGable, new Vector3(-gx, -0.04f, -gz), new Vector3(0f, roofH + 0.04f, -gz), new Vector3(gx, -0.04f, -gz), uvWall);
                AddTri(trisGable, new Vector3(gx, -0.04f, gz), new Vector3(0f, roofH + 0.04f, gz), new Vector3(-gx, -0.04f, gz), uvWall);
            }
        }

        string roofTag = isHip ? "HipRoof" : (isShed ? "ShedRoof" : "GableRoof");
        Mesh mesh = new Mesh { name = $"Mesh_PoiRoof_{buildingId}_{roofTag}" };
        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = trisGable.Count > 0 ? 2 : 1;
        mesh.SetTriangles(trisRoof, 0);
        if (trisGable.Count > 0) mesh.SetTriangles(trisGable, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        string sceneName = EditorSceneManager.GetActiveScene().name;
        string meshPath = $"{MatRoot}/Mesh_PoiRoof_{sceneName}_{buildingId}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (existing != null) AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);

        var go = new GameObject($"PoiRoof_{roofTag}_V3");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, roofY + 0.14f, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = trisGable.Count > 0
            ? new[] { roofMat, gableWallMat ?? roofMat }
            : new[] { roofMat };
        return go;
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

    private static DoorClearanceSpec SpawnAjarDoorLeaf(
        Transform parent,
        Vector3 edgeLocal,
        Quaternion edgeRot,
        Dictionary<string, Material> mats,
        bool swingIntoLocalPlusZ,
        bool hingeOnRightJamb,
        float openSwingDeg,
        int floorIdx,
        bool isExterior,
        string leafName = "DoorLeaf_Ajar")
    {
        // Exact Mod_Door_Leaf.fbx geometry: DOOR_W = 1.52m (±0.76m), leaf length = 1.48m along local +X, pivot X = 0.
        // Unity Y-up left-handed: Quaternion.Euler(0, a, 0) * Vector3.right = (cos(a), 0, -sin(a)).
        //   Left jamb  (-0.73, closed = +X at 0°):   +Z -> -openSwingDeg;         -Z -> +openSwingDeg.
        //   Right jamb (+0.73, closed = -X at 180°): +Z -> openSwingDeg - 180f;   -Z -> 180f - openSwingDeg.
        const float doorJambHalfOffset = 0.73f;
        const float doorLeafLength = 1.48f;

        float clampedSwing = Mathf.Clamp(openSwingDeg, 93.0f, 165.0f);
        float jambX = hingeOnRightJamb ? doorJambHalfOffset : -doorJambHalfOffset;
        float openAngleDeg = hingeOnRightJamb
            ? (swingIntoLocalPlusZ ? (clampedSwing - 180f) : (180f - clampedSwing))
            : (swingIntoLocalPlusZ ? -clampedSwing : clampedSwing);

        Vector3 hingeOffset = edgeRot * new Vector3(jambX, 0f, 0f);
        Vector3 hingePos = edgeLocal + hingeOffset;
        Quaternion leafRot = edgeRot * Quaternion.Euler(0f, openAngleDeg, 0f);
        GameObject leaf = SpawnModule($"{ModRoot}/Mod_Door_Leaf.fbx", leafName, parent, hingePos, leafRot, mats, addCollider: false);
        if (mats.TryGetValue("Mat_Wood_PaintedDoor", out Material doorMat))
        {
            ReplaceWallOuterMaterial(leaf, "Mat_WoodWeathered", doorMat);
        }
        MarkStaticModule(leaf);

        Vector3 leafTipLocal = hingePos + (leafRot * new Vector3(doorLeafLength, 0f, 0f));
        return new DoorClearanceSpec
        {
            CenterLocal = edgeLocal,
            NormalLocal = edgeRot * Vector3.forward,
            TangentLocal = edgeRot * Vector3.right,
            HingeLocal = hingePos,
            LeafTipLocal = leafTipLocal,
            FloorIndex = floorIdx,
            IsExterior = isExterior,
        };
    }

    private static void PopulatePharmacyInteriorProps(Transform propsRoot, float ox, float oz, float cs, float fh, Dictionary<string, Material> mats)
    {
        Vector3 At(float gx, float fy, float gz) => new Vector3(ox + gx * cs, fy, oz + gz * cs);

        void PlaceProp(string fbx, string name, Vector3 pos, float yaw)
        {
            GameObject prop = SpawnModule($"{PropRoot}/{fbx}", name, propsRoot, pos, Quaternion.Euler(0f, yaw, 0f), mats, true);
            MarkStaticModule(prop);
            MarkNotWalkableNavMeshModifier(prop);
        }

        PlaceProp("Prop_PharmacyCounter_2m.fbx", "Prop_SalesCounter_A", At(1.65f, 0f, 2.35f), 90f);
        PlaceProp("Prop_MedShelf_2m.fbx", "Prop_SalesShelf_A", At(0.32f, 0f, 5.25f), 90f);
        PlaceProp("Prop_MedShelf_2m.fbx", "Prop_SalesShelf_B", At(1.55f, 0f, 5.62f), 180f);

        PlaceProp("Prop_PharmacyCounter_2m.fbx", "Prop_LabBench", At(5.52f, 0f, 1.65f), 270f);
        PlaceProp("Prop_MedShelf_2m.fbx", "Prop_LabShelf", At(4.25f, 0f, 1.24f), 0f);

        PlaceProp("Prop_StorageRack.fbx", "Prop_StorageRack_B", At(5.60f, 0f, 4.67f), 270f);

        PlaceProp("Prop_ExamTable.fbx", "Prop_ClinicExamTable", At(0.85f, fh, 5.45f), 0f);
        PlaceProp("Prop_MedShelf_2m.fbx", "Prop_ClinicShelf", At(2.74f, fh, 5.40f), 270f);

        PlaceProp("Prop_OfficeDesk.fbx", "Prop_ArchiveDesk", At(3.70f, fh, 5.42f), 180f);
        PlaceProp("Prop_StorageRack.fbx", "Prop_ArchiveRack", At(5.56f, fh, 4.48f), 270f);

        PlaceProp("Prop_OfficeDesk.fbx", "Prop_BreakTable", At(1.42f, fh, 0.62f), 0f);
    }

    /// <summary>
    /// Marks solid interior furniture &amp; loot crates as NavMesh Not Walkable (area 1) so NavMeshSurface.BuildNavMesh()
    /// never bakes isolated walkable islands on top of beds, tables, counters, shelves, or crates (BUG-029).
    /// </summary>
    private static void MarkNotWalkableNavMeshModifier(GameObject go)
    {
        if (go == null) return;
        int notWalkableArea = NavMesh.GetAreaFromName("Not Walkable");
        if (notWalkableArea < 0) notWalkableArea = 1;

        NavMeshModifier mod = go.GetComponent<NavMeshModifier>();
        if (mod == null) mod = go.AddComponent<NavMeshModifier>();
        mod.overrideArea = true;
        mod.area = notWalkableArea;
        mod.applyToChildren = true;
        mod.ignoreFromBuild = false;
        EditorUtility.SetDirty(mod);
    }

    private static bool IsHighValueWeaponOrTechPoi(string buildingId)
    {
        if (string.IsNullOrEmpty(buildingId)) return false;
        return buildingId.IndexOf("wachposten", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("nordtor_wache", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("rathaus", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("apotheke", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("arztpraxis", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("sanitaetsstation", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("lazarett", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("nahkauf", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("postamt", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("werkstatt", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("trafo", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("eisenwaren", StringComparison.OrdinalIgnoreCase) >= 0 ||
               buildingId.IndexOf("garagenhof", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static void SpawnLootCrateFromAnchor(
        Transform lootRoot,
        string buildingId,
        string kind,
        string label,
        Vector3 localPos,
        float yawDegrees,
        LootCrateMetrics crateMetrics,
        int floorIdx,
        ref int medCrateOrdinal,
        ref int techVehicleOrdinal,
        ref int techHighValueOrdinal,
        ref int techStandardOrdinal,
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
            if (isVehicleSpot && ((techVehicleOrdinal++) % 2 == 0))
            {
                itemId = "loot_vehicle_parts";
                qty = 1;
            }
            else if (IsHighValueWeaponOrTechPoi(buildingId))
            {
                // High-value POIs (police, townhall, pharmacy, commercial, workshop, industrial)
                // deterministically distribute all 7 Sprint 4 firearms & base weapon attachments
                // across the 2–4 crates/building cap (loot_electronics stays guaranteed in standard tech crates).
                int hvBucket = (techHighValueOrdinal++) % 7;
                switch (hvBucket)
                {
                    case 0:
                        itemId = "gun_smg_9mm";
                        qty = 1;
                        break;
                    case 1:
                        itemId = "mod_suppressor";
                        qty = 1;
                        preferSecure = true;
                        break;
                    case 2:
                        itemId = "gun_shotgun_12g";
                        qty = 1;
                        break;
                    case 3:
                        itemId = "mod_red_dot";
                        qty = 1;
                        preferSecure = true;
                        break;
                    case 4:
                        itemId = "gun_carbine_556";
                        qty = 1;
                        break;
                    case 5:
                        itemId = "mod_extended_mag";
                        qty = 1;
                        preferSecure = true;
                        break;
                    default:
                        itemId = "mod_tactical_light";
                        qty = 1;
                        preferSecure = true;
                        break;
                }
            }
            else
            {
                int stdBucket = (techStandardOrdinal++) % 3;
                if (stdBucket == 0)
                {
                    itemId = "loot_vehicle_parts";
                    qty = 1;
                }
                else if (stdBucket == 1)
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
        }
        else
        {
            prefabPath = $"{PrefabRoot}/Interactables/LootCrate_Supply.prefab";
            // Deterministic round-robin ensures every sector contains the full survival, ammo & melee loot pool
            int bucket = (supplyCrateOrdinal++) % 9;
            switch (bucket)
            {
                case 0:
                    itemId = "loot_water_bottle";
                    qty = 2;
                    break;
                case 1:
                    itemId = "loot_canned_food";
                    qty = 2;
                    break;
                case 2:
                    itemId = "med_bandage";
                    qty = 2;
                    break;
                case 3:
                    itemId = "ammo_9mm";
                    qty = 14;
                    break;
                case 4:
                    itemId = "loot_scrap_metal";
                    qty = 3;
                    break;
                case 5:
                    itemId = "ammo_12g";
                    qty = 8;
                    break;
                case 6:
                    itemId = "melee_combat_knife";
                    qty = 1;
                    break;
                case 7:
                    itemId = "ammo_556";
                    qty = 16;
                    break;
                default:
                    itemId = "melee_fire_axe";
                    qty = 1;
                    break;
            }
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) throw new Exception($"Missing ZSE loot prefab: {prefabPath}");

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, lootRoot);
        inst.name = $"Loot_{floorIdx}_{label.Replace(" ", "_")}";
        inst.transform.localPosition = new Vector3(localPos.x, localPos.y + crateMetrics.BottomOffset + 0.005f, localPos.z);
        inst.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
        MarkNotWalkableNavMeshModifier(inst);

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
        int enemyIdBase,
        string overrideBuildingId = null,
        int overrideMinEnemies = -1,
        int overrideMaxEnemies = -1)
    {
        if (!data.TryGetValue("enemySpawnZones", out object ezObj) || !(ezObj is Dictionary<string, object> ez))
        {
            return;
        }

        var spawner = buildingRoot.AddComponent<BuildingEnemySpawnZone>();
        GameObject walkerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Zombie_Walker.prefab");
        GameObject runnerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabRoot}/Enemies/Zombie_Runner.prefab");

        var so = new SerializedObject(spawner);
        so.FindProperty("_buildingId").stringValue = !string.IsNullOrEmpty(overrideBuildingId) ? overrideBuildingId : Str(data["buildingId"]);
        so.FindProperty("_buildingMinEnemies").intValue = overrideMinEnemies >= 0 ? overrideMinEnemies : Int(ez["buildingMinEnemies"]);
        so.FindProperty("_buildingMaxEnemies").intValue = overrideMaxEnemies >= 0 ? overrideMaxEnemies : Int(ez["buildingMaxEnemies"]);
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

    private static void ConfigureV3TextureImporters()
    {
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { TexRoot });
        int modified = 0;
        AssetDatabase.StartAssetEditing();
        try
        {
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.IndexOf("/Characters/", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                string fileName = Path.GetFileName(path);
                if (!fileName.StartsWith("T_", StringComparison.Ordinal)) continue;

                // Configure both v3 textures/atlases AND Pipeline v4 Textures/V4/* assets (incl. T_V4_Courtyard_InterlockPavers & T_V4_Yard_ConcreteIndustrial; RTX 3070 8 GB VRAM guardrail!)
                bool isV4Asset = path.IndexOf("/Textures/V4/", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isV3 =
                    fileName.StartsWith("T_Terrain_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_DrivewayPavers", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_Plaster_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_Clinker_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_HalfTimber_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_CorrugatedMetal", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_RoofTiles_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_Roof_BitumenFlat", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_Bark_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_Interior_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_Wood_PaintedDoor", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_CarPaint_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_WindowGlass_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_Foliage_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_GroundCover_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_Decal_", StringComparison.Ordinal) ||
                    fileName.StartsWith("T_StreetSigns_", StringComparison.Ordinal);

                if (!isV3 && !isV4Asset) continue;

                TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;

                bool isAtlas = fileName.IndexOf("Atlas", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isCutoutAtlas = fileName.StartsWith("T_Foliage_", StringComparison.Ordinal) ||
                                     fileName.StartsWith("T_GroundCover_", StringComparison.Ordinal);
                bool isDecalAtlas = fileName.StartsWith("T_Decal_", StringComparison.Ordinal);
                bool isV4ApocOrDecal = isV4Asset && (path.IndexOf("/ApocDressing/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                     path.IndexOf("/Decals/", StringComparison.OrdinalIgnoreCase) >= 0);
                bool isNormal = fileName.EndsWith("_Normal.png", StringComparison.OrdinalIgnoreCase);
                bool isLinearAux = fileName.EndsWith("_AO.png", StringComparison.OrdinalIgnoreCase) ||
                                   fileName.EndsWith("_MetallicSmoothness.png", StringComparison.OrdinalIgnoreCase) ||
                                   fileName.EndsWith("_MaskMap.png", StringComparison.OrdinalIgnoreCase);

                bool dirty = false;
                TextureImporterType targetType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != targetType) { ti.textureType = targetType; dirty = true; }

                bool targetSrgb = !isNormal && !isLinearAux;
                if (ti.sRGBTexture != targetSrgb) { ti.sRGBTexture = targetSrgb; dirty = true; }

                if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; dirty = true; }
                if (!ti.streamingMipmaps) { ti.streamingMipmaps = true; dirty = true; }

                int targetMax;
                if (isV4Asset)
                {
                    if (isLinearAux) targetMax = 1024;
                    else if (isNormal) targetMax = isV4ApocOrDecal ? 1024 : 2048;
                    else targetMax = 2048;
                }
                else
                {
                    targetMax = isAtlas ? ((isLinearAux || isNormal) ? 1024 : 2048) : (isLinearAux ? 512 : 1024);
                    if (fileName.StartsWith("T_WindowGlass_", StringComparison.Ordinal) ||
                        fileName.StartsWith("T_StreetSigns_", StringComparison.Ordinal)) targetMax = 512;
                }
                if (ti.maxTextureSize != targetMax) { ti.maxTextureSize = targetMax; dirty = true; }

                if (ti.textureCompression != TextureImporterCompression.Compressed)
                {
                    ti.textureCompression = TextureImporterCompression.Compressed;
                    dirty = true;
                }
                if (ti.crunchedCompression)
                {
                    ti.crunchedCompression = false;
                    dirty = true;
                }

                int targetAniso = isLinearAux ? 1 : 8;
                if (ti.anisoLevel != targetAniso) { ti.anisoLevel = targetAniso; dirty = true; }

                if ((isCutoutAtlas || isDecalAtlas || isV4ApocOrDecal) && !isNormal && !isLinearAux)
                {
                    if (!ti.alphaIsTransparency) { ti.alphaIsTransparency = true; dirty = true; }
                    if (isCutoutAtlas && !ti.mipMapsPreserveCoverage)
                    {
                        ti.mipMapsPreserveCoverage = true;
                        ti.alphaTestReferenceValue = 0.45f;
                        dirty = true;
                    }
                    else if (isV4Asset && path.IndexOf("/ApocDressing/", StringComparison.OrdinalIgnoreCase) >= 0 && !ti.mipMapsPreserveCoverage)
                    {
                        ti.mipMapsPreserveCoverage = true;
                        ti.alphaTestReferenceValue = 0.38f;
                        dirty = true;
                    }
                }

                if (dirty)
                {
                    ti.SaveAndReimport();
                    modified++;
                }
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
        }
        if (modified > 0) AssetDatabase.Refresh();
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

        // Issue #16: Dedicated Grundschule Am Wall civic enamel sign material (T_Sign_Grundschule.png)
        {
            string signPath = $"{MatRoot}/Mat_SignSchule.mat";
            Texture2D signTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/T_Sign_Grundschule.png");
            Material signMat = AssetDatabase.LoadAssetAtPath<Material>(signPath);
            if (signMat == null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                signMat = new Material(urpLit) { name = "Mat_SignSchule", enableInstancing = true };
                AssetDatabase.CreateAsset(signMat, signPath);
            }
            if (signTex != null)
            {
                signMat.SetTexture("_BaseMap", signTex);
                signMat.SetTexture("_MainTex", signTex);
            }
            signMat.SetColor("_BaseColor", Color.white);
            signMat.SetFloat("_Metallic", 0.12f);
            signMat.SetFloat("_Smoothness", 0.32f);
            EditorUtility.SetDirty(signMat);
            dict["Mat_SignSchule"] = signMat;
        }

        // Issue #33: Crisp matte off-white traffic paint material for parking bay lines
        {
            string linePath = $"{MatRoot}/Mat_ParkingLineWhite.mat";
            Material lineMat = AssetDatabase.LoadAssetAtPath<Material>(linePath);
            if (lineMat == null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                lineMat = new Material(urpLit) { name = "Mat_ParkingLineWhite", enableInstancing = true };
                AssetDatabase.CreateAsset(lineMat, linePath);
            }
            lineMat.SetColor("_BaseColor", new Color(0.87f, 0.86f, 0.82f, 1f));
            lineMat.SetFloat("_Metallic", 0.0f);
            lineMat.SetFloat("_Smoothness", 0.14f);
            EditorUtility.SetDirty(lineMat);
            dict["Mat_ParkingLineWhite"] = lineMat;
        }

        // Sector 03+ River & Clarifier Basin Water Material (0 MB extra VRAM — reuses T_Plaster_Normal micro-bump!)
        {
            string waterPath = $"{MatRoot}/Mat_Water_River.mat";
            Material waterMat = AssetDatabase.LoadAssetAtPath<Material>(waterPath);
            if (waterMat == null)
            {
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                waterMat = new Material(urpLit) { name = "Mat_Water_River", enableInstancing = true };
                AssetDatabase.CreateAsset(waterMat, waterPath);
            }
            waterMat.enableInstancing = true;
            waterMat.SetColor("_BaseColor", new Color(0.11f, 0.16f, 0.15f, 1f));
            waterMat.SetFloat("_Smoothness", 0.78f);
            waterMat.SetFloat("_Metallic", 0.08f);
            Texture2D fineNormal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/T_Plaster_Normal.png");
            if (fineNormal != null)
            {
                waterMat.SetTexture("_BumpMap", fineNormal);
                waterMat.SetFloat("_BumpScale", 0.08f);
                waterMat.SetTextureScale("_BumpMap", new Vector2(2.0f, 2.0f));
                waterMat.EnableKeyword("_NORMALMAP");
            }
            EditorUtility.SetDirty(waterMat);
            dict["Mat_Water_River"] = waterMat;
        }

        // WorldGen Pipeline v3 dedicated PBR materials (dry late-autumn palette, GPU instanced, zero material misassignment!)
        // Facades & Masonry (upgraded to ZSE/EnvironmentPBR: world-space macro-grunge, dry plinth dirt/moss & close-range detail normal!)
        EnsureEnvPbrMaterial(dict, "Mat_Plaster", "T_Plaster", Color.white, 0.14f, 0.0f, usePlinth: true, macroVar: 0.16f, dirtStrength: 0.44f, mossStrength: 0.20f);
        EnsureEnvPbrMaterial(dict, "Mat_ClinkerBrick", "T_ClinkerBrick", Color.white, 0.16f, 0.0f, usePlinth: true, macroVar: 0.14f, dirtStrength: 0.42f, mossStrength: 0.18f);
        EnsureEnvPbrMaterial(dict, "Mat_Concrete", "T_Concrete", Color.white, 0.14f, 0.0f, usePlinth: true, macroVar: 0.15f, dirtStrength: 0.34f, mossStrength: 0.16f);
        EnsureEnvPbrMaterial(dict, "Mat_Plaster_WarmSand", "T_Plaster_WarmSand", Color.white, 0.14f, 0.0f, usePlinth: true, macroVar: 0.16f, dirtStrength: 0.45f, mossStrength: 0.20f);
        EnsureEnvPbrMaterial(dict, "Mat_Plaster_MutedSage", "T_Plaster_MutedSage", Color.white, 0.14f, 0.0f, usePlinth: true, macroVar: 0.16f, dirtStrength: 0.45f, mossStrength: 0.20f);
        EnsureEnvPbrMaterial(dict, "Mat_Plaster_OldTownCream", "T_Plaster_OldTownCream", Color.white, 0.14f, 0.0f, usePlinth: true, macroVar: 0.16f, dirtStrength: 0.46f, mossStrength: 0.22f);
        EnsureEnvPbrMaterial(dict, "Mat_Clinker_DarkBrown", "T_Clinker_DarkBrown", Color.white, 0.16f, 0.0f, usePlinth: true, macroVar: 0.14f, dirtStrength: 0.42f, mossStrength: 0.18f);
        EnsureEnvPbrMaterial(dict, "Mat_HalfTimber_Altstadt", "T_HalfTimber_Altstadt", Color.white, 0.15f, 0.0f, usePlinth: true, macroVar: 0.14f, dirtStrength: 0.40f, mossStrength: 0.18f);
        EnsureEnvPbrMaterial(dict, "Mat_CorrugatedMetal", "T_CorrugatedMetal", Color.white, 0.36f, 0.55f, usePlinth: true, macroVar: 0.14f, dirtStrength: 0.35f, mossStrength: 0.10f);

        // Roofs (ZSE/EnvironmentPBR macro-grunge breakup, no ground plinth!)
        EnsureEnvPbrMaterial(dict, "Mat_RoofSlate", "T_RoofSlate", Color.white, 0.16f, 0.0f, usePlinth: false, macroVar: 0.14f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_RoofTiles_Terracotta", "T_RoofTiles_Terracotta", Color.white, 0.16f, 0.0f, usePlinth: false, macroVar: 0.16f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_RoofTiles_WeatheredBrown", "T_RoofTiles_WeatheredBrown", Color.white, 0.16f, 0.0f, usePlinth: false, macroVar: 0.16f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_Roof_BitumenFlat", "T_Roof_BitumenFlat", Color.white, 0.12f, 0.0f, usePlinth: false, macroVar: 0.18f, dirtStrength: 0.0f, mossStrength: 0.0f);

        // Tree Barks (3 new sets; also upgrade Mat_BirchBark so zero plaster on trunks!)
        EnsurePbrMaterial(dict, "Mat_Bark_OakDark", "T_Bark_OakDark", Color.white, 0.14f, 0.0f);
        EnsurePbrMaterial(dict, "Mat_Bark_Birch", "T_Bark_Birch", Color.white, 0.16f, 0.0f);
        EnsurePbrMaterial(dict, "Mat_BirchBark", "T_Bark_Birch", Color.white, 0.16f, 0.0f);
        EnsurePbrMaterial(dict, "Mat_Bark_Pine", "T_Bark_Pine", Color.white, 0.14f, 0.0f);

        // Ground, Pavers, Sharp 3D Roads/Sidewalks & Soil (all usePlinth: false -> zero exterior plinth moss on roads/sidewalks!)
        EnsureEnvPbrMaterial(dict, "Mat_AsphaltRoad", "T_Asphalt", Color.white, 0.11f, 0.0f, usePlinth: false, macroVar: 0.16f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_SidewalkConcrete", "T_Concrete", new Color(0.84f, 0.84f, 0.81f), 0.12f, 0.0f, usePlinth: false, macroVar: 0.12f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_DrivewayPavers", "T_DrivewayPavers", Color.white, 0.14f, 0.0f, usePlinth: false, macroVar: 0.14f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_Cobblestone", "T_Terrain_Cobblestone", Color.white, 0.15f, 0.0f, usePlinth: false, macroVar: 0.14f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsurePbrMaterial(dict, "Mat_SoilDark", "T_Terrain_ForestFloor", new Color(0.75f, 0.72f, 0.68f), 0.10f, 0.0f);

        // Interiors (room-specific walls, floors, painted doors — subtle macro breakup, zero exterior plinth dirt!)
        EnsureEnvPbrMaterial(dict, "Mat_Interior_WallPlaster", "T_Interior_WallPlaster", Color.white, 0.16f, 0.0f, usePlinth: false, macroVar: 0.09f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_Interior_WallSage", "T_Interior_WallPlaster", new Color(0.84f, 0.90f, 0.85f), 0.16f, 0.0f, usePlinth: false, macroVar: 0.09f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_Interior_WallWarm", "T_Interior_WallPlaster", new Color(0.95f, 0.92f, 0.85f), 0.16f, 0.0f, usePlinth: false, macroVar: 0.09f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_Interior_WallCool", "T_Interior_WallPlaster", new Color(0.86f, 0.89f, 0.92f), 0.16f, 0.0f, usePlinth: false, macroVar: 0.09f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_Interior_FloorTile", "T_Interior_FloorTile", Color.white, 0.30f, 0.0f, usePlinth: false, macroVar: 0.08f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_Interior_WoodFloor", "T_Interior_WoodFloor", Color.white, 0.24f, 0.0f, usePlinth: false, macroVar: 0.10f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureEnvPbrMaterial(dict, "Mat_Interior_FloorConcrete", "T_Concrete", new Color(0.76f, 0.76f, 0.74f), 0.15f, 0.0f, usePlinth: false, macroVar: 0.09f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsurePbrMaterial(dict, "Mat_Wood_PaintedDoor", "T_Wood_PaintedDoor", Color.white, 0.32f, 0.0f);

        // Architectural Trim & Contrast Anchors (0 new textures — reuses existing PaintedDoor / MetalDark PBR maps!)
        EnsurePbrMaterial(dict, "Mat_Trim_WhitePVC", "T_Wood_PaintedDoor", new Color(0.94f, 0.93f, 0.90f), 0.42f, 0.0f);
        EnsurePbrMaterial(dict, "Mat_Trim_WarmWood", "T_Wood_PaintedDoor", new Color(0.58f, 0.42f, 0.28f), 0.34f, 0.0f);
        EnsurePbrMaterial(dict, "Mat_Trim_Zinc", "T_MetalDark", new Color(0.58f, 0.61f, 0.64f), 0.46f, 0.62f);

        // Reflective Suburban Window Glass (houses only — subtle sky/street reflection!)
        EnsurePbrMaterial(dict, "Mat_WindowDark", "T_WindowGlass_Suburb", new Color(0.86f, 0.92f, 0.98f), 0.90f, 0.30f);

        // Pass 2 dedicated shared materials (0 new VRAM textures — reuses existing PBR maps for BUG-015, BUG-021, BUG-026!)
        // Clean dark automotive glass (zero house-blind stripes & zero dusty paint blotches — BUG-026)
        EnsureV2Material(dict, "Mat_VehicleGlass_Dark", new Color(0.04f, 0.06f, 0.08f), smoothness: 0.84f, metallic: 0.22f, doubleSided: false, diffuseTexPath: null, normalTexPath: null);
        // Precast concrete (Waschbeton) for Mülltonnen-Garagen without sidewalk tile seams (BUG-015)
        EnsureEnvPbrMaterial(dict, "Mat_PrecastConcrete_Box", "T_Plaster", new Color(0.67f, 0.68f, 0.65f), 0.14f, 0.0f, usePlinth: false, macroVar: 0.12f, dirtStrength: 0.0f, mossStrength: 0.0f);
        // Slatted weathered timber doors for Mülltonnen-Garagen (BUG-015)
        EnsurePbrMaterial(dict, "Mat_TrashBox_DoorWood", "T_WoodWeathered", new Color(0.76f, 0.63f, 0.49f), 0.22f, 0.0f);
        // Clearly readable weathered timber door planks for Gartenhütten (BUG-021)
        EnsurePbrMaterial(dict, "Mat_ShedDoorWood", "T_WoodWeathered", new Color(0.88f, 0.76f, 0.60f), 0.20f, 0.0f);

        // Vehicles (metallic paint + dry road dust — zero flat untextured toy paint!)
        EnsurePbrMaterial(dict, "Mat_CarBody", "T_CarPaint_Detail", new Color(0.42f, 0.46f, 0.50f), 0.70f, 0.48f);
        EnsurePbrMaterial(dict, "Mat_CarBodySilver", "T_CarPaint_Detail", new Color(0.74f, 0.77f, 0.80f), 0.76f, 0.58f);
        EnsurePbrMaterial(dict, "Mat_CarBodyOlive", "T_CarPaint_Detail", new Color(0.42f, 0.49f, 0.38f), 0.68f, 0.42f);
        EnsurePbrMaterial(dict, "Mat_CarBodyWhite", "T_CarPaint_Detail", new Color(0.88f, 0.87f, 0.83f), 0.66f, 0.28f);
        EnsurePbrMaterial(dict, "Mat_CarBodyBurgundy", "T_CarPaint_Detail", new Color(0.54f, 0.24f, 0.24f), 0.72f, 0.50f);
        EnsurePbrMaterial(dict, "Mat_CarBodySlateBlue", "T_CarPaint_Detail", new Color(0.32f, 0.42f, 0.52f), 0.72f, 0.50f);
        EnsurePbrMaterial(dict, "Mat_CarBodyRescueRed", "T_CarPaint_Detail", new Color(0.78f, 0.17f, 0.15f), 0.72f, 0.42f);

        // German StVO Street Signs, Bus Stop H & EU-D License Plates compact 512x512 atlas (~0.34 MB BC7)
        EnsurePbrMaterial(dict, "Mat_StreetSigns_DE_Atlas", "T_StreetSigns_DE_Atlas", Color.white, 0.36f, 0.08f);

        // Muted matte interior furniture shared materials (0 new textures — ensures Loot Crates pop visually while furniture stays readable indoors!)
        EnsurePbrMaterial(dict, "Mat_Furn_MutedWood", "T_Wood_PaintedDoor", new Color(0.56f, 0.46f, 0.36f), 0.18f, 0.0f);
        EnsurePbrMaterial(dict, "Mat_Furn_MutedFabric", "T_Interior_WallPlaster", new Color(0.50f, 0.51f, 0.48f), 0.08f, 0.0f);
        EnsurePbrMaterial(dict, "Mat_Furn_SteelGrey", "T_Interior_WallPlaster", new Color(0.56f, 0.60f, 0.64f), 0.24f, 0.14f);
        EnsurePbrMaterial(dict, "Mat_Furn_Cardboard", "T_Interior_WallPlaster", new Color(0.62f, 0.52f, 0.38f), 0.06f, 0.0f);

        // Pipeline v3 Alpha-Cutout Foliage & GroundCover materials (ZSE/FoliageWind shader + 2K cutout atlases!)
        EnsureFoliageWindMaterial(dict, "Mat_Foliage_Oak", "T_Foliage_AutumnBranchAtlas", new Color(1.00f, 0.95f, 0.90f), 0.42f, 0.12f, 0.48f, new Color(0.95f, 0.68f, 0.30f), 0.075f, 0.032f, 0.0f, Color.black);
        EnsureFoliageWindMaterial(dict, "Mat_Foliage_Birch", "T_Foliage_AutumnBranchAtlas", new Color(1.04f, 0.98f, 0.88f), 0.40f, 0.14f, 0.55f, new Color(1.00f, 0.84f, 0.36f), 0.095f, 0.040f, 0.0f, Color.black);
        EnsureFoliageWindMaterial(dict, "Mat_Foliage_Spruce", "T_Foliage_AutumnBranchAtlas", new Color(0.88f, 0.94f, 0.86f), 0.38f, 0.10f, 0.25f, new Color(0.55f, 0.66f, 0.44f), 0.045f, 0.018f, 0.0f, Color.black);
        EnsureFoliageWindMaterial(dict, "Mat_Foliage_Bush", "T_Foliage_AutumnBranchAtlas", new Color(0.90f, 0.93f, 0.85f), 0.40f, 0.10f, 0.32f, new Color(0.75f, 0.66f, 0.38f), 0.055f, 0.022f, 0.30f, new Color(0.24f, 0.27f, 0.18f));
        EnsureFoliageWindMaterial(dict, "Mat_GroundCover_Grass", "T_GroundCover_Atlas", new Color(0.88f, 0.90f, 0.78f), 0.36f, 0.06f, 0.36f, new Color(0.84f, 0.76f, 0.44f), 0.065f, 0.025f, 0.55f, new Color(0.28f, 0.31f, 0.19f));
        EnsureFoliageWindMaterial(dict, "Mat_GroundCover_Fern", "T_GroundCover_Atlas", new Color(0.94f, 0.88f, 0.80f), 0.38f, 0.06f, 0.32f, new Color(0.90f, 0.62f, 0.32f), 0.055f, 0.022f, 0.45f, new Color(0.27f, 0.24f, 0.17f));
        EnsureFoliageWindMaterial(dict, "Mat_GrassTuft", "T_GroundCover_Atlas", new Color(0.88f, 0.90f, 0.78f), 0.36f, 0.06f, 0.36f, new Color(0.84f, 0.76f, 0.44f), 0.065f, 0.025f, 0.55f, new Color(0.28f, 0.31f, 0.19f));
        EnsureFoliageWindMaterial(dict, "Mat_WeedRust", "T_GroundCover_Atlas", new Color(0.94f, 0.88f, 0.80f), 0.38f, 0.06f, 0.32f, new Color(0.90f, 0.62f, 0.32f), 0.055f, 0.022f, 0.45f, new Color(0.27f, 0.24f, 0.17f));

        // Pipeline v3 Dry Street & Decay URP Decal Atlas material
        EnsureDecalMaterial(dict, "Mat_Decal_StreetAndDecay", "T_Decal_StreetAndDecay_Atlas");

        // Legacy v2 Foliage & Prop materials kept for remaining non-v3 props
        EnsureV2Material(dict, "Mat_AutumnFoliageGold", new Color(0.76f, 0.56f, 0.19f), 0.14f, 0.0f, doubleSided: false, diffuseTexPath: null, normalTexPath: null);
        EnsureEnvPbrMaterial(dict, "Mat_CurbGranite", "T_Concrete", new Color(0.76f, 0.77f, 0.74f), 0.14f, 0.0f, usePlinth: false, macroVar: 0.14f, dirtStrength: 0.0f, mossStrength: 0.0f);
        EnsureV2Material(dict, "Mat_ContainerRust", new Color(0.24f, 0.35f, 0.37f), 0.28f, 0.35f, doubleSided: false, diffuseTexPath: $"{TexRoot}/T_CorrugatedMetal_Albedo.png", normalTexPath: $"{TexRoot}/T_CorrugatedMetal_Normal.png");

        // =====================================================================
        // WorldGen Pipeline v4 Materials (2K Architecture + Color Variants, Apoc Cutouts/Decals, Props & Vehicles)
        // Existing Map02 v3 materials above remain 100% untouched!
        // =====================================================================
        string v4Arch = $"{TexRoot}/V4/Architecture";
        // Roads, Sidewalks, Courtyards & Industrial Yards (no vertical streaks, no plinth dirt)
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Asphalt_Cracked", $"{v4Arch}/T_V4_Asphalt_Cracked", Color.white, 0.45f, 0.0f, usePlinth: false, macroVar: 0.14f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.65f, streakStrength: 0.0f, moistureVar: 0.06f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Sidewalk_Weathered", $"{v4Arch}/T_V4_Sidewalk_Weathered", Color.white, 0.45f, 0.0f, usePlinth: false, macroVar: 0.12f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.65f, streakStrength: 0.0f, moistureVar: 0.06f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Courtyard_InterlockPavers", $"{v4Arch}/T_V4_Courtyard_InterlockPavers", Color.white, 0.13f, 0.0f, usePlinth: false, macroVar: 0.14f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.65f, streakStrength: 0.0f, moistureVar: 0.05f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Yard_ConcreteIndustrial", $"{v4Arch}/T_V4_Yard_ConcreteIndustrial", Color.white, 0.12f, 0.0f, usePlinth: false, macroVar: 0.16f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.65f, streakStrength: 0.0f, moistureVar: 0.07f);
        // Exterior Walls (vertical streaks = 0.24, ground dirt = 0.48, dry moss = 0.24, vertex weathering = 0.65)
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Plaster_Weathered", $"{v4Arch}/T_V4_Plaster_Weathered", Color.white, 0.45f, 0.0f, usePlinth: true, macroVar: 0.16f, dirtStrength: 0.48f, mossStrength: 0.24f, vwStrength: 0.65f, streakStrength: 0.24f, moistureVar: 0.04f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Plaster_WarmSand", $"{v4Arch}/T_V4_Plaster_Weathered", new Color(0.95f, 0.89f, 0.78f), 0.45f, 0.0f, usePlinth: true, macroVar: 0.16f, dirtStrength: 0.48f, mossStrength: 0.24f, vwStrength: 0.65f, streakStrength: 0.24f, moistureVar: 0.04f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Plaster_MutedSage", $"{v4Arch}/T_V4_Plaster_Weathered", new Color(0.79f, 0.85f, 0.78f), 0.45f, 0.0f, usePlinth: true, macroVar: 0.16f, dirtStrength: 0.48f, mossStrength: 0.24f, vwStrength: 0.65f, streakStrength: 0.24f, moistureVar: 0.04f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Plaster_OldTownCream", $"{v4Arch}/T_V4_Plaster_Weathered", new Color(0.96f, 0.93f, 0.86f), 0.45f, 0.0f, usePlinth: true, macroVar: 0.16f, dirtStrength: 0.48f, mossStrength: 0.24f, vwStrength: 0.65f, streakStrength: 0.24f, moistureVar: 0.04f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Clinker_Aged", $"{v4Arch}/T_V4_Clinker_Aged", Color.white, 0.45f, 0.0f, usePlinth: true, macroVar: 0.14f, dirtStrength: 0.48f, mossStrength: 0.24f, vwStrength: 0.65f, streakStrength: 0.24f, moistureVar: 0.04f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Clinker_DarkBrown", $"{v4Arch}/T_V4_Clinker_Aged", new Color(0.62f, 0.50f, 0.44f), 0.45f, 0.0f, usePlinth: true, macroVar: 0.14f, dirtStrength: 0.48f, mossStrength: 0.24f, vwStrength: 0.65f, streakStrength: 0.24f, moistureVar: 0.04f);
        // Roofs (no vertical streaks, no ground plinth!)
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_RoofTiles_Mossy", $"{v4Arch}/T_V4_RoofTiles_Mossy", Color.white, 0.45f, 0.0f, usePlinth: false, macroVar: 0.15f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.65f, streakStrength: 0.0f, moistureVar: 0.05f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_RoofTiles_WeatheredBrown", $"{v4Arch}/T_V4_RoofTiles_Mossy", new Color(0.66f, 0.58f, 0.52f), 0.45f, 0.0f, usePlinth: false, macroVar: 0.15f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.65f, streakStrength: 0.0f, moistureVar: 0.05f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_RoofSlate_Weathered", $"{v4Arch}/T_V4_RoofSlate_Weathered", Color.white, 0.45f, 0.0f, usePlinth: false, macroVar: 0.14f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.65f, streakStrength: 0.0f, moistureVar: 0.05f);
        // Interiors (no vertical streaks, no exterior plinth!)
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Interior_WallPeeling", $"{v4Arch}/T_V4_Interior_WallPeeling", Color.white, 0.45f, 0.0f, usePlinth: false, macroVar: 0.10f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.45f, streakStrength: 0.0f, moistureVar: 0.02f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Interior_WallWarm", $"{v4Arch}/T_V4_Interior_WallPeeling", new Color(0.95f, 0.91f, 0.84f), 0.45f, 0.0f, usePlinth: false, macroVar: 0.10f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.45f, streakStrength: 0.0f, moistureVar: 0.02f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Interior_WallSage", $"{v4Arch}/T_V4_Interior_WallPeeling", new Color(0.84f, 0.90f, 0.84f), 0.45f, 0.0f, usePlinth: false, macroVar: 0.10f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.45f, streakStrength: 0.0f, moistureVar: 0.02f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Interior_WallCool", $"{v4Arch}/T_V4_Interior_WallPeeling", new Color(0.86f, 0.89f, 0.92f), 0.45f, 0.0f, usePlinth: false, macroVar: 0.10f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.45f, streakStrength: 0.0f, moistureVar: 0.02f);
        EnsureEnvPbrMaterialV4(dict, "Mat_V4_Interior_WoodWorn", $"{v4Arch}/T_V4_Interior_WoodWorn", Color.white, 0.48f, 0.0f, usePlinth: false, macroVar: 0.10f, dirtStrength: 0.0f, mossStrength: 0.0f, vwStrength: 0.35f, streakStrength: 0.0f, moistureVar: 0.02f);

        // Clear Transparent Window Glass (URP Lit Transparent, RenderQueue 3000)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (!dict.TryGetValue("Mat_WindowGlass_Clear", out Material glassMat) || glassMat == null)
            {
                glassMat = new Material(urpLit) { name = "Mat_WindowGlass_Clear", enableInstancing = true };
                AssetDatabase.CreateAsset(glassMat, $"{MatRoot}/Mat_WindowGlass_Clear.mat");
                dict["Mat_WindowGlass_Clear"] = glassMat;
            }
            glassMat.SetFloat("_Surface", 1f);
            glassMat.SetFloat("_Blend", 0f);
            glassMat.SetFloat("_ZWrite", 0f);
            glassMat.SetFloat("_AlphaClip", 0f);
            glassMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            glassMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            glassMat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            glassMat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            glassMat.SetColor("_BaseColor", new Color(0.68f, 0.74f, 0.76f, 0.30f));
            glassMat.SetFloat("_Smoothness", 0.88f);
            glassMat.SetFloat("_Metallic", 0.15f);
            glassMat.SetOverrideTag("RenderType", "Transparent");
            glassMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glassMat.DisableKeyword("_ALPHATEST_ON");
            glassMat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            glassMat.renderQueue = 3000;
            EditorUtility.SetDirty(glassMat);
        }

        // Apocalypse Ivy & Asphalt Crack Weeds (URP Lit Alpha-Clipped double-sided)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (!dict.TryGetValue("Mat_Apoc_IvyWeeds_V4", out Material ivyMat) || ivyMat == null)
            {
                ivyMat = new Material(urpLit) { name = "Mat_Apoc_IvyWeeds_V4", enableInstancing = true };
                AssetDatabase.CreateAsset(ivyMat, $"{MatRoot}/Mat_Apoc_IvyWeeds_V4.mat");
                dict["Mat_Apoc_IvyWeeds_V4"] = ivyMat;
            }
            ivyMat.SetColor("_BaseColor", new Color(0.56f, 0.60f, 0.48f, 1f));
            ivyMat.SetFloat("_AlphaClip", 1f);
            ivyMat.SetFloat("_Cutoff", 0.38f);
            ivyMat.SetFloat("_Cull", 0f);
            ivyMat.SetFloat("_Smoothness", 0.12f);
            ivyMat.SetFloat("_Metallic", 0.0f);
            Texture2D ivyAlb = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/V4/ApocDressing/T_V4_Apoc_IvyAndWeeds_Atlas_Albedo.png");
            Texture2D ivyNrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/V4/ApocDressing/T_V4_Apoc_IvyAndWeeds_Atlas_Normal.png");
            if (ivyAlb != null) ivyMat.SetTexture("_BaseMap", ivyAlb);
            if (ivyNrm != null) { ivyMat.SetTexture("_BumpMap", ivyNrm); ivyMat.EnableKeyword("_NORMALMAP"); }
            ivyMat.EnableKeyword("_ALPHATEST_ON");
            ivyMat.SetOverrideTag("RenderType", "TransparentCutout");
            ivyMat.renderQueue = 2450;
            EditorUtility.SetDirty(ivyMat);
        }

        // Apocalypse Decals Atlas (URP Shader Graphs/Decal)
        EnsureDecalMaterialFromPath(dict, "Mat_Decal_ApocV4", $"{TexRoot}/V4/Decals/T_V4_Apoc_Decals_Atlas");

        // Props v4 2K Cycles Atlases & School Chalkboard Bugfix Material
        EnsurePbrMaskMaterial(dict, "Mat_Props_Ext_V4", $"{TexRoot}/V4/Props/T_Props_Ext_V4", Color.white, 1.0f, 1.0f);
        EnsurePbrMaskMaterial(dict, "Mat_Props_Int_V4", $"{TexRoot}/V4/Props/T_Props_Int_V4", Color.white, 1.0f, 1.0f);
        EnsureV2Material(dict, "Mat_Furn_Chalkboard", new Color(0.059f, 0.141f, 0.094f, 1f), 0.12f, 0.0f, doubleSided: false, diffuseTexPath: null, normalTexPath: null);

        // Vehicles v4 Trim, RTW/Police Livery Atlases & Clean Civilian BodyWear Paints (zero livery leak onto civilian cars!)
        EnsurePbrMaskMaterial(dict, "Mat_Veh_V4_Trim", $"{TexRoot}/V4/Vehicles/T_Veh_V4_Details", Color.white, 1.0f, 1.0f);
        EnsurePbrMaskMaterial(dict, "Mat_CarBodyPoliceBlue", $"{TexRoot}/V4/Vehicles/T_Veh_V4_Police", Color.white, 0.90f, 1.0f);
        EnsurePbrMaskMaterial(dict, "Mat_CarBodyPolice_V4", $"{TexRoot}/V4/Vehicles/T_Veh_V4_Police", Color.white, 0.90f, 1.0f);
        EnsurePbrMaskMaterial(dict, "Mat_CarBodyRTW_V4", $"{TexRoot}/V4/Vehicles/T_Veh_V4_RTW", Color.white, 0.90f, 1.0f);
        EnsurePbrMaskMaterial(dict, "Mat_CarBody_V4_Charcoal", $"{TexRoot}/V4/Vehicles/T_Veh_V4_BodyWear", new Color(0.32f, 0.35f, 0.39f), 0.88f, 0.65f);
        EnsurePbrMaskMaterial(dict, "Mat_CarBody_V4_Silver", $"{TexRoot}/V4/Vehicles/T_Veh_V4_BodyWear", new Color(0.76f, 0.78f, 0.81f), 0.92f, 0.72f);
        EnsurePbrMaskMaterial(dict, "Mat_CarBody_V4_Olive", $"{TexRoot}/V4/Vehicles/T_Veh_V4_BodyWear", new Color(0.38f, 0.45f, 0.34f), 0.86f, 0.55f);
        EnsurePbrMaskMaterial(dict, "Mat_CarBody_V4_White", $"{TexRoot}/V4/Vehicles/T_Veh_V4_BodyWear", new Color(0.90f, 0.89f, 0.85f), 0.86f, 0.38f);
        EnsurePbrMaskMaterial(dict, "Mat_CarBody_V4_Burgundy", $"{TexRoot}/V4/Vehicles/T_Veh_V4_BodyWear", new Color(0.52f, 0.21f, 0.22f), 0.90f, 0.62f);
        EnsurePbrMaskMaterial(dict, "Mat_CarBody_V4_SlateBlue", $"{TexRoot}/V4/Vehicles/T_Veh_V4_BodyWear", new Color(0.27f, 0.38f, 0.49f), 0.90f, 0.62f);

        return dict;
    }

    private static void ConfigureUrpRendererAndQualitySettings()
    {
        // 1. PC_Renderer.asset: Enable DecalRendererFeature (DBuffer) + refine SSAO contact shadows
        string rendererPath = "Assets/Settings/PC_Renderer.asset";
        ScriptableRendererData rendererData = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(rendererPath);
        if (rendererData != null)
        {
            bool hasDecals = false;
            for (int i = 0; i < rendererData.rendererFeatures.Count; i++)
            {
                ScriptableRendererFeature feat = rendererData.rendererFeatures[i];
                if (feat == null) continue;
                string typeName = feat.GetType().Name;
                if (typeName == "DecalRendererFeature")
                {
                    hasDecals = true;
                    ConfigureDecalFeatureSerialized(feat);
                }
                else if (typeName == "ScreenSpaceAmbientOcclusion")
                {
                    var so = new SerializedObject(feat);
                    SerializedProperty settings = so.FindProperty("m_Settings");
                    if (settings != null)
                    {
                        SetPropFloat(settings, "Intensity", 0.56f);
                        SetPropFloat(settings, "Radius", 0.38f);
                        SetPropFloat(settings, "DirectLightingStrength", 0.30f);
                        SetPropBool(settings, "Downsample", false);
                        SetPropInt(settings, "Samples", 2);
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(feat);
                }
            }

            if (!hasDecals)
            {
                Type decalFeatType = typeof(UniversalRenderPipeline).Assembly.GetType("UnityEngine.Rendering.Universal.DecalRendererFeature");
                if (decalFeatType != null)
                {
                    var decalFeat = ScriptableObject.CreateInstance(decalFeatType) as ScriptableRendererFeature;
                    if (decalFeat != null)
                    {
                        decalFeat.name = "DecalRendererFeature";
                        AssetDatabase.AddObjectToAsset(decalFeat, rendererData);
                        ConfigureDecalFeatureSerialized(decalFeat);
                        var rso = new SerializedObject(rendererData);
                        SerializedProperty featsProp = rso.FindProperty("m_RendererFeatures");
                        int idx = featsProp.arraySize;
                        featsProp.InsertArrayElementAtIndex(idx);
                        featsProp.GetArrayElementAtIndex(idx).objectReferenceValue = decalFeat;
                        SerializedProperty mapProp = rso.FindProperty("m_RendererFeatureMap");
                        if (mapProp != null && mapProp.isArray)
                        {
                            mapProp.InsertArrayElementAtIndex(mapProp.arraySize);
                            mapProp.GetArrayElementAtIndex(mapProp.arraySize - 1).longValue = unchecked((long)GlobalObjectId.GetGlobalObjectIdSlow(decalFeat).targetObjectId);
                        }
                        rso.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
            }

            rendererData.SetDirty();
            EditorUtility.SetDirty(rendererData);
        }

        // 2. PC_RPAsset.asset: Tighten near shadow cascades for crisp first-person contact shadows + 2x MSAA
        string rpPath = "Assets/Settings/PC_RPAsset.asset";
        UniversalRenderPipelineAsset rpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(rpPath);
        if (rpAsset != null)
        {
            var so = new SerializedObject(rpAsset);
            SetPropFloat(so, "m_ShadowDistance", 110f);
            SerializedProperty casc4 = so.FindProperty("m_Cascade4Split");
            if (casc4 != null) casc4.vector3Value = new Vector3(0.075f, 0.20f, 0.46f);
            SetPropInt(so, "m_MSAA", 2);
            SetPropInt(so, "m_ReflectionProbeBlending", 1);
            SetPropInt(so, "m_ReflectionProbeBoxProjection", 1);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rpAsset);
        }

        AssetDatabase.SaveAssets();
    }

    private static void ConfigureDecalFeatureSerialized(ScriptableRendererFeature decalFeat)
    {
        var so = new SerializedObject(decalFeat);
        SetPropBool(so, "m_Active", true);
        SerializedProperty settings = so.FindProperty("m_Settings");
        if (settings != null)
        {
            // 0=Automatic, 1=DBuffer, 2=ScreenSpace -> DBuffer blends Albedo+Normal cleanly on Terrain & EnvironmentPBR
            SetPropEnum(settings, "technique", 1);
            SetPropFloat(settings, "maxDrawDistance", 68f);
            SetPropBool(settings, "useRenderingLayers", false);
            SerializedProperty db = settings.FindPropertyRelative("dBufferSettings");
            if (db != null)
            {
                // 0=Albedo, 1=AlbedoNormal, 2=AlbedoNormalMAOS -> AlbedoNormal keeps strictly dry matte surface!
                SetPropEnum(db, "surfaceData", 1);
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(decalFeat);
    }

    private static void SetPropFloat(SerializedObject so, string name, float val)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.floatValue = val;
    }

    private static void SetPropFloat(SerializedProperty parent, string name, float val)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null) p.floatValue = val;
    }

    private static void SetPropInt(SerializedObject so, string name, int val)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.intValue = val;
    }

    private static void SetPropInt(SerializedProperty parent, string name, int val)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null) p.intValue = val;
    }

    private static void SetPropBool(SerializedObject so, string name, bool val)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.boolValue = val;
    }

    private static void SetPropBool(SerializedProperty parent, string name, bool val)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null) p.boolValue = val;
    }

    private static void SetPropEnum(SerializedProperty parent, string name, int idx)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null) p.enumValueIndex = idx;
    }

    private static void EnsureEnvPbrMaterial(
        Dictionary<string, Material> dict,
        string matName,
        string texPrefix,
        Color baseColor,
        float smoothness,
        float metallic,
        bool usePlinth,
        float macroVar,
        float dirtStrength,
        float mossStrength)
    {
        Shader envShader = Shader.Find("ZSE/EnvironmentPBR");
        if (envShader == null) envShader = Shader.Find("Universal Render Pipeline/Lit");

        if (!dict.TryGetValue(matName, out Material mat) || mat == null)
        {
            mat = new Material(envShader) { name = matName, enableInstancing = true };
            AssetDatabase.CreateAsset(mat, $"{MatRoot}/{matName}.mat");
            dict[matName] = mat;
        }
        else
        {
            if (mat.shader != envShader) mat.shader = envShader;
            mat.enableInstancing = true;
        }

        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{texPrefix}_Albedo.png");
        if (albedo != null) mat.SetTexture("_BaseMap", albedo);

        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{texPrefix}_Normal.png");
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1.0f);
            mat.EnableKeyword("_NORMALMAP");
        }

        Texture2D ms = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{texPrefix}_MetallicSmoothness.png");
        if (ms != null)
        {
            mat.SetTexture("_MetallicGlossMap", ms);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }

        Texture2D ao = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{texPrefix}_AO.png");
        if (ao != null)
        {
            mat.SetTexture("_OcclusionMap", ao);
            mat.SetFloat("_OcclusionStrength", 0.72f);
        }

        // Dry late-autumn shader properties (macro breakup, dry plinth dirt/moss, close-range detail normal)
        if (mat.HasProperty("_MacroNoiseScale")) mat.SetFloat("_MacroNoiseScale", 0.085f);
        if (mat.HasProperty("_MacroVariation")) mat.SetFloat("_MacroVariation", macroVar);
        if (mat.HasProperty("_MicroRoughnessVar")) mat.SetFloat("_MicroRoughnessVar", 0.07f);
        if (mat.HasProperty("_UseObjectYPlinth")) mat.SetFloat("_UseObjectYPlinth", usePlinth ? 1.0f : 0.0f);
        if (mat.HasProperty("_GroundDirtHeight")) mat.SetFloat("_GroundDirtHeight", 0.85f);
        if (mat.HasProperty("_GroundDirtStrength")) mat.SetFloat("_GroundDirtStrength", dirtStrength);
        if (mat.HasProperty("_GroundDirtColor")) mat.SetColor("_GroundDirtColor", new Color(0.28f, 0.26f, 0.22f, 1f));
        if (mat.HasProperty("_DryMossStrength")) mat.SetFloat("_DryMossStrength", mossStrength);
        if (mat.HasProperty("_DryMossColor")) mat.SetColor("_DryMossColor", new Color(0.24f, 0.29f, 0.20f, 1f));

        Texture2D detNorm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/T_Plaster_Normal.png");
        if (detNorm != null && mat.HasProperty("_DetailBumpMap"))
        {
            mat.SetTexture("_DetailBumpMap", detNorm);
            mat.SetFloat("_DetailTiling", 4.5f);
            mat.SetFloat("_DetailBumpScale", 0.22f);
        }

        EditorUtility.SetDirty(mat);
    }

    private static void EnsureDecalMaterial(Dictionary<string, Material> dict, string matName, string atlasPrefix)
    {
        EnsureDecalMaterialFromPath(dict, matName, $"{TexRoot}/{atlasPrefix}");
    }

    private static void EnsureDecalMaterialFromPath(Dictionary<string, Material> dict, string matName, string texPrefixPath)
    {
        Shader decalShader = Shader.Find("Shader Graphs/Decal") ?? Shader.Find("Universal Render Pipeline/Decal");
        if (decalShader == null) return;

        if (!dict.TryGetValue(matName, out Material mat) || mat == null)
        {
            mat = new Material(decalShader) { name = matName, enableInstancing = true };
            AssetDatabase.CreateAsset(mat, $"{MatRoot}/{matName}.mat");
            dict[matName] = mat;
        }
        else
        {
            if (mat.shader != decalShader) mat.shader = decalShader;
            mat.enableInstancing = true;
        }

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texPrefixPath}_Albedo.png");
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texPrefixPath}_Normal.png");
        if (albedo != null && mat.HasProperty("Base_Map")) mat.SetTexture("Base_Map", albedo);
        if (normal != null && mat.HasProperty("Normal_Map")) mat.SetTexture("Normal_Map", normal);
        if (mat.HasProperty("Normal_Blend")) mat.SetFloat("Normal_Blend", 0.55f);
        EditorUtility.SetDirty(mat);
    }

    private static void EnsureEnvPbrMaterialV4(
        Dictionary<string, Material> dict,
        string matName,
        string texPrefixPath,
        Color baseColor,
        float smoothness,
        float metallic,
        bool usePlinth,
        float macroVar,
        float dirtStrength,
        float mossStrength,
        float vwStrength,
        float streakStrength,
        float moistureVar)
    {
        Shader envShader = Shader.Find("ZSE/EnvironmentPBR");
        if (envShader == null) envShader = Shader.Find("Universal Render Pipeline/Lit");

        if (!dict.TryGetValue(matName, out Material mat) || mat == null)
        {
            mat = new Material(envShader) { name = matName, enableInstancing = true };
            AssetDatabase.CreateAsset(mat, $"{MatRoot}/{matName}.mat");
            dict[matName] = mat;
        }
        else
        {
            if (mat.shader != envShader) mat.shader = envShader;
            mat.enableInstancing = true;
        }

        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texPrefixPath}_Albedo.png");
        if (albedo != null) mat.SetTexture("_BaseMap", albedo);

        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texPrefixPath}_Normal.png");
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1.0f);
            mat.EnableKeyword("_NORMALMAP");
        }

        Texture2D ms = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texPrefixPath}_MetallicSmoothness.png");
        if (ms != null)
        {
            mat.SetTexture("_MetallicGlossMap", ms);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }

        Texture2D ao = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texPrefixPath}_AO.png");
        if (ao != null)
        {
            mat.SetTexture("_OcclusionMap", ao);
            mat.SetFloat("_OcclusionStrength", 0.78f);
        }

        if (mat.HasProperty("_MacroNoiseScale")) mat.SetFloat("_MacroNoiseScale", 0.085f);
        if (mat.HasProperty("_MacroVariation")) mat.SetFloat("_MacroVariation", macroVar);
        if (mat.HasProperty("_MicroRoughnessVar")) mat.SetFloat("_MicroRoughnessVar", 0.07f);
        if (mat.HasProperty("_UseObjectYPlinth")) mat.SetFloat("_UseObjectYPlinth", usePlinth ? 1.0f : 0.0f);
        if (mat.HasProperty("_GroundDirtHeight")) mat.SetFloat("_GroundDirtHeight", 0.85f);
        if (mat.HasProperty("_GroundDirtStrength")) mat.SetFloat("_GroundDirtStrength", dirtStrength);
        if (mat.HasProperty("_GroundDirtColor")) mat.SetColor("_GroundDirtColor", new Color(0.28f, 0.26f, 0.22f, 1f));
        if (mat.HasProperty("_DryMossStrength")) mat.SetFloat("_DryMossStrength", mossStrength);
        if (mat.HasProperty("_DryMossColor")) mat.SetColor("_DryMossColor", new Color(0.22f, 0.28f, 0.18f, 1f));
        if (mat.HasProperty("_VertexWeatheringStrength")) mat.SetFloat("_VertexWeatheringStrength", vwStrength);
        if (mat.HasProperty("_StreakScale")) mat.SetFloat("_StreakScale", 0.42f);
        if (mat.HasProperty("_StreakStrength")) mat.SetFloat("_StreakStrength", streakStrength);
        if (mat.HasProperty("_MoistureVar")) mat.SetFloat("_MoistureVar", moistureVar);

        Texture2D detNorm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/T_Plaster_Normal.png");
        if (detNorm != null && mat.HasProperty("_DetailBumpMap"))
        {
            mat.SetTexture("_DetailBumpMap", detNorm);
            mat.SetFloat("_DetailTiling", 4.5f);
            mat.SetFloat("_DetailBumpScale", 0.20f);
        }

        EditorUtility.SetDirty(mat);
    }

    private static void EnsurePbrMaskMaterial(
        Dictionary<string, Material> dict,
        string matName,
        string texPrefixPath,
        Color baseColor,
        float smoothness,
        float metallic)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (!dict.TryGetValue(matName, out Material mat) || mat == null)
        {
            mat = new Material(urpLit) { name = matName, enableInstancing = true };
            AssetDatabase.CreateAsset(mat, $"{MatRoot}/{matName}.mat");
            dict[matName] = mat;
        }
        else
        {
            if (mat.shader != urpLit) mat.shader = urpLit;
            mat.enableInstancing = true;
        }

        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_SmoothnessTextureChannel")) mat.SetFloat("_SmoothnessTextureChannel", 0f);

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texPrefixPath}_Albedo.png");
        if (albedo != null) mat.SetTexture("_BaseMap", albedo);

        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texPrefixPath}_Normal.png");
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1.0f);
            mat.EnableKeyword("_NORMALMAP");
        }

        Texture2D maskMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{texPrefixPath}_MaskMap.png");
        if (maskMap != null)
        {
            mat.SetTexture("_MetallicGlossMap", maskMap);
            mat.SetTexture("_OcclusionMap", maskMap);
            mat.SetFloat("_OcclusionStrength", 0.85f);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }

        EditorUtility.SetDirty(mat);
    }

    private static int PopulateWorldDecals(
        Transform dressingRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        Dictionary<string, Material> mats,
        int seed,
        bool isPipelineV4 = false,
        SectorFeaturesData sectorFeatures = null)
    {
        if (!mats.TryGetValue("Mat_Decal_StreetAndDecay", out Material decalMat) || decalMat == null) return 0;

        Transform decalRoot = CreateChild(dressingRoot, "Decals").transform;
        var rng = new System.Random(seed ^ 0xDEC415);
        int count = 0;

        // 4x2 atlas tile helper: row 0 = top (v: 0.5..1.0), row 1 = bottom (v: 0.0..0.5)
        void SpawnDecal(string name, Vector3 worldPos, float yawDeg, Vector3 size, int col, int row, float fade = 0.88f, float drawDist = 64f, float pitchDeg = 90f, float yLift = 0.42f)
        {
            Vector2 decalPt = new Vector2(worldPos.x, worldPos.z);
            if (IsPointInsideWaterway(decalPt, sectorFeatures, 1.5f) || IsPointOnBridgeCorridor(decalPt, sectorFeatures, 0.5f, 0.5f) || IsPointInsideHelipad(decalPt, sectorFeatures, 1.0f)) return;
            var go = new GameObject(name);
            go.transform.SetParent(decalRoot, false);
            go.transform.position = worldPos + new Vector3(0f, yLift, 0f);
            go.transform.rotation = Quaternion.Euler(pitchDeg, yawDeg, 0f);
            DecalProjector dp = go.AddComponent<DecalProjector>();
            dp.material = decalMat;
            dp.renderingLayerMask = ZseRenderingLayers.DecalMask;
            dp.size = size;
            dp.uvScale = new Vector2(0.242f, 0.484f);
            dp.uvBias = new Vector2(col * 0.25f + 0.004f, (1 - row) * 0.50f + 0.008f);
            dp.fadeFactor = fade;
            dp.drawDistance = drawDist;
            dp.fadeScale = 0.85f;
            count++;
        }

        // Collect Plaza bounding rects so painted asphalt road markings never land inside cobblestone plazas (Marktplatz!)
        var decalPlazaRects = new List<(float minX, float maxX, float minZ, float maxZ)>();
        for (int ri = 0; ri < roads.Count; ri++)
        {
            var prd = roads[ri];
            if (prd.kind != "plaza" || prd.pts.Count < 2) continue;
            float hw = prd.width * 0.5f;
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (Vector2 pt in prd.pts)
            {
                if (pt.x < minX) minX = pt.x;
                if (pt.x > maxX) maxX = pt.x;
                if (pt.y < minZ) minZ = pt.y;
                if (pt.y > maxZ) maxZ = pt.y;
            }
            decalPlazaRects.Add((minX - hw, maxX + hw, minZ - hw, maxZ + hw));
        }

        bool IsInsideDecalPlaza(Vector2 pt, float pad = 1.5f)
        {
            for (int pi = 0; pi < decalPlazaRects.Count; pi++)
            {
                var r = decalPlazaRects[pi];
                if (pt.x >= r.minX - pad && pt.x <= r.maxX + pad && pt.y >= r.minZ - pad && pt.y <= r.maxZ + pad)
                    return true;
            }
            return false;
        }

        // Collect exfil positions so crosswalks NEVER appear on or right beside an extraction tunnel/pad (Issue #29)
        var exfilPositions = new List<Vector2>();
        if (world.TryGetValue("exfils", out object exObj) && exObj is List<object> exList)
        {
            foreach (object eo in exList)
            {
                var exDict = (Dictionary<string, object>)eo;
                var ep = (List<object>)exDict["position"];
                exfilPositions.Add(new Vector2(Num(ep[0]), Num(ep[1])));
            }
        }
        bool IsNearAnyExfil(Vector2 pt, float radius)
        {
            for (int i = 0; i < exfilPositions.Count; i++)
            {
                if (Vector2.Distance(pt, exfilPositions[i]) < radius) return true;
            }
            return false;
        }
        bool IsRealRoadIntersection(Vector2 nodePt, int selfRoadIdx)
        {
            for (int oi = 0; oi < roads.Count; oi++)
            {
                if (oi == selfRoadIdx) continue;
                var other = roads[oi];
                if (other.kind != "main_road" && other.kind != "side_street") continue;
                for (int j = 0; j < other.pts.Count - 1; j++)
                {
                    if (DistToSegment2D(nodePt, other.pts[j], other.pts[j + 1]) < 6.0f) return true;
                }
            }
            return false;
        }

        // Pre-collect ALL parked vehicles before road decals so Decal_Manhole_* & Decal_DryLeaves_* never sit on/under parked cars (Issue #81)
        Transform streetsNode = dressingRoot.Find("StreetsAndVehicles");
        Transform parcelsNode = dressingRoot.Find("NeighborhoodParcels");
        Transform vigRoot = dressingRoot.Find("StorytellingVignettes");
        var parkedVehicles = new List<(Vector2 pos, float yawDeg, WorldObb2D obb, bool isJam)>();
        void CollectVehicleTransform(Transform child, bool isJam)
        {
            Vector3 pos = child.position;
            WorldObb2D obb = WorldObb2D.FromCenterExtentsYaw(pos.x, pos.z, 1.05f, 2.45f, child.eulerAngles.y);
            Bounds rb = new Bounds();
            bool hasRb = false;
            foreach (MeshRenderer mr in child.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!hasRb) { rb = mr.bounds; hasRb = true; }
                else rb.Encapsulate(mr.bounds);
            }
            if (hasRb)
            {
                float radX = Mathf.Max(1.05f, rb.extents.x);
                float radZ = Mathf.Max(1.05f, rb.extents.z);
                // Use world-axis bounds conservatively or oriented center extents matching vehicle size
                obb = WorldObb2D.FromAxisAligned(rb.center.x, rb.center.z, radX, radZ);
            }
            parkedVehicles.Add((new Vector2(pos.x, pos.z), child.eulerAngles.y, obb, isJam));
        }
        foreach (Transform container in new[] { streetsNode, parcelsNode })
        {
            if (container == null) continue;
            foreach (Transform child in container)
            {
                string n = child.name;
                if (n.StartsWith("DrivewayCar_", StringComparison.Ordinal) ||
                    n.StartsWith("CurbParkedCar_", StringComparison.Ordinal) ||
                    n.StartsWith("LotVehicle_", StringComparison.Ordinal))
                {
                    CollectVehicleTransform(child, isJam: false);
                }
            }
        }
        if (vigRoot != null)
        {
            foreach (Transform vig in vigRoot)
            {
                bool isJam = vig.name.IndexOf("stau", StringComparison.OrdinalIgnoreCase) >= 0;
                foreach (Transform child in vig)
                {
                    string n = child.name;
                    if (n.StartsWith("LotVehicle_", StringComparison.Ordinal) || n.StartsWith("VignetteVeh_", StringComparison.Ordinal))
                    {
                        CollectVehicleTransform(child, isJam);
                    }
                }
            }
        }
        bool IsNearAnyParkedVehicle(Vector2 pt, float minCenterDist, float obbPad)
        {
            for (int vi = 0; vi < parkedVehicles.Count; vi++)
            {
                var pv = parkedVehicles[vi];
                if (Vector2.Distance(pt, pv.pos) < minCenterDist || pv.obb.DistanceToPoint(pt.x, pt.y) < obbPad)
                    return true;
            }
            return false;
        }

        // 1. Roads: crosswalks near real intersections only, dashed centerlines, manhole covers, asphalt cracks & curb dry autumn leaves
        for (int ri = 0; ri < roads.Count; ri++)
        {
            var rd = roads[ri];
            if (rd.kind != "main_road" && rd.kind != "side_street") continue;
            bool isMain = rd.kind == "main_road";
            bool isAsphalt = string.Equals(rd.surface, "asphalt", StringComparison.OrdinalIgnoreCase);

            for (int si = 0; si < rd.pts.Count - 1; si++)
            {
                Vector2 a = rd.pts[si];
                Vector2 b = rd.pts[si + 1];
                float len = Vector2.Distance(a, b);
                if (len < 12f) continue;
                Vector2 dir = (b - a) / len;
                Vector2 right = new Vector2(dir.y, -dir.x);
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;

                // Crosswalk strictly near REAL main-road intersections (NEVER at dead-end road termini or within 24m of an Exfil — Issue #29!)
                if (isMain && isAsphalt && len > 28f)
                {
                    bool aIsIntersection = IsRealRoadIntersection(a, ri);
                    bool bIsIntersection = IsRealRoadIntersection(b, ri);
                    foreach (var pair in new[] { (tDist: 9.5f, ok: aIsIntersection), (tDist: len - 9.5f, ok: bIsIntersection) })
                    {
                        if (!pair.ok) continue;
                        Vector2 p = a + dir * pair.tDist;
                        if (IsInsideDecalPlaza(p, 2.0f) || IsNearAnyExfil(p, 24.0f)) continue;
                        float py = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                        SpawnDecal($"Decal_Crosswalk_{count}", new Vector3(p.x, py, p.y), yaw + 90f, new Vector3(3.2f, rd.width * 0.84f, 0.8f), col: 1, row: 0, fade: 0.84f, drawDist: 66f);
                    }
                }

                // Dashed German road centerlines on asphalt main roads only (never on cobbles or plazas!)
                if (isMain && isAsphalt)
                {
                    for (float d = 18f; d < len - 18f; d += 12.5f)
                    {
                        Vector2 p = a + dir * d;
                        if (IsInsideDecalPlaza(p, 2.0f)) continue;
                        float py = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                        SpawnDecal($"Decal_RoadLine_{count}", new Vector3(p.x, py, p.y), yaw + 90f, new Vector3(3.4f, 0.34f, 1.2f), col: 2, row: 0, fade: 0.80f, drawDist: 62f);
                    }
                }

                // Manhole covers (Kanaldeckel) spaced realistically along carriageway (outside plazas & parked vehicles — Issue #81)
                for (float d = 16f + (ri % 3) * 6f; d < len - 14f; d += 36f)
                {
                    float sideOff = (rng.NextDouble() < 0.5 ? -1f : 1f) * (rd.width * 0.22f);
                    Vector2 p = a + dir * d + right * sideOff;
                    if (IsInsideDecalPlaza(p, 1.5f) || IsNearAnyParkedVehicle(p, 2.8f, 0.55f)) continue;
                    float py = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                    SpawnDecal($"Decal_Manhole_{count}", new Vector3(p.x, py, p.y), (float)(rng.NextDouble() * 360.0), new Vector3(0.95f, 0.95f, 1.0f), col: 3, row: 0, fade: 0.94f, drawDist: 48f);
                }

                // Dry asphalt cracks & tar patches breaking up tiling (asphalt surfaces only!)
                if (isAsphalt)
                {
                    for (float d = 10f; d < len - 10f; d += 21f)
                    {
                        float sideOff = (float)(rng.NextDouble() * 2.0 - 1.0) * (rd.width * 0.34f);
                        Vector2 p = a + dir * d + right * sideOff;
                        if (IsInsideDecalPlaza(p, 1.5f)) continue;
                        float py = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                        float sc = 2.8f + (float)(rng.NextDouble() * 2.4);
                        SpawnDecal($"Decal_Crack_{count}", new Vector3(p.x, py, p.y), (float)(rng.NextDouble() * 360.0), new Vector3(sc, sc, 1.2f), col: 0, row: 0, fade: 0.82f, drawDist: 52f);
                    }
                }

                // Dry autumn fallen leaf drifts swept naturally inside road gutters (clear of vertical 3D curb face, plazas & parked vehicles — Issue #81!)
                for (float d = 8f; d < len - 8f; d += 14.5f)
                {
                    float sideSign = (rng.NextDouble() < 0.5 ? -1f : 1f);
                    Vector2 p = a + dir * d + right * (sideSign * (rd.width * 0.5f - 1.25f));
                    if (IsInsideDecalPlaza(p, 1.0f) || IsNearAnyParkedVehicle(p, 2.8f, 0.55f)) continue;
                    float py = terrain.SampleHeight(new Vector3(p.x, 0f, p.y));
                    float lw = 1.9f + (float)(rng.NextDouble() * 1.2);
                    float ld = 1.15f + (float)(rng.NextDouble() * 0.65);
                    SpawnDecal($"Decal_DryLeaves_{count}", new Vector3(p.x, py, p.y), yaw + (float)(rng.NextDouble() * 26.0 - 13.0), new Vector3(lw, ld, 0.48f), col: 0, row: 1, fade: 0.92f, drawDist: 54f);
                }
            }
        }

        // 2. Dry oil / soot stains centered underneath every parked vehicle!
        for (int vi = 0; vi < parkedVehicles.Count; vi++)
        {
            var pv = parkedVehicles[vi];
            float py = terrain.SampleHeight(new Vector3(pv.pos.x, 0f, pv.pos.y));
            float yawJit = (float)(rng.NextDouble() * (pv.isJam ? 24.0 : 30.0) - (pv.isJam ? 12.0 : 15.0));
            SpawnDecal($"Decal_OilSoot_{count}", new Vector3(pv.pos.x, py, pv.pos.y), pv.yawDeg + yawJit, new Vector3(1.85f, 2.35f, 1.15f), col: 1, row: 1, fade: 0.72f, drawDist: 44f);
            if (isPipelineV4 && pv.isJam)
            {
                float lx = pv.pos.x + (float)(rng.NextDouble() * 3.0 - 1.5);
                float lz = pv.pos.y + (float)(rng.NextDouble() * 3.0 - 1.5);
                float ly = terrain.SampleHeight(new Vector3(lx, 0f, lz));
                SpawnDecal($"Decal_JamLeaves_{count}", new Vector3(lx, ly, lz), (float)(rng.NextDouble() * 360.0), new Vector3(2.1f, 1.45f, 0.50f), col: 0, row: 1, fade: 0.88f, drawDist: 52f);
            }
        }

        // 3. Faded Quarantine hazard stencils, dry moss & subtle interior wear decals (size.z = 0.12m < 0.18m wall thickness!)
        if (world.TryGetValue("pois", out object poisObj) && poisObj is List<object> poisList)
        {
            foreach (object po in poisList)
            {
                var p = (Dictionary<string, object>)po;
                var c = (List<object>)p["center"];
                var fp = (List<object>)p["footprintMeters"];
                float cx = Num(c[0]);
                float cz = Num(c[1]);
                float fw = Num(fp[0]);
                float fd = Num(fp[1]);
                float cy = terrain.SampleHeight(new Vector3(cx, 0f, cz));

                // Subtle interior floor wear/grime near POI center (dry scuff/dust)
                SpawnDecal($"Decal_InteriorFloorWear_{count}", new Vector3(cx - 1.0f, cy + 0.04f, cz + 0.5f), (float)(rng.NextDouble() * 360.0), new Vector3(2.2f, 2.2f, 0.24f), col: 1, row: 1, fade: 0.42f, drawDist: 32f, pitchDeg: 90f, yLift: 0.14f);
                // Subtle interior wall scuff on inner face of north perimeter wall (size.z = 0.12m -> zero bleed through 0.18m/0.28m walls!)
                SpawnDecal($"Decal_InteriorWallWear_{count}", new Vector3(cx + 1.0f, cy + 1.25f, cz + fd * 0.5f - 0.16f), 0f, new Vector3(1.6f, 1.1f, 0.12f), col: 2, row: 1, fade: 0.36f, drawDist: 28f, pitchDeg: 0f, yLift: 0f);

                if (!string.Equals(Str(p["tier"]), "main", StringComparison.OrdinalIgnoreCase)) continue;
                string poiId = Str(p["id"]);
                // Issue #16: Never stamp industrial yellow quarantine hazard stripes onto the Grundschule schoolyard!
                if (!string.Equals(poiId, "poi_grundschule", StringComparison.OrdinalIgnoreCase))
                {
                    float px = cx - fw * 0.5f - 2.4f;
                    float pz = cz;
                    float py = terrain.SampleHeight(new Vector3(px, 0f, pz));
                    SpawnDecal($"Decal_QuarantineStencil_{count}", new Vector3(px, py, pz), 90f, new Vector3(2.8f, 2.2f, 1.2f), col: 3, row: 1, fade: 0.82f, drawDist: 58f);
                }

                // Dry moss weathering near back corner
                float mx = cx + fw * 0.5f + 0.6f;
                float mz = cz + fd * 0.35f;
                float my = terrain.SampleHeight(new Vector3(mx, 0f, mz));
                SpawnDecal($"Decal_DryMoss_{count}", new Vector3(mx, my, mz), 45f, new Vector3(2.4f, 2.4f, 1.2f), col: 2, row: 1, fade: 0.72f, drawDist: 48f);
            }
        }

        // 4. Issue #25: Organic autumn leaf-drift & moss-patch decals across open grassy meadows (v3 only — disabled on v4 anti-clutter!)
        if (isPipelineV4) return count;
        float worldSizeDecal = terrain.terrainData != null ? terrain.terrainData.size.x : 600f;
        int meadowDecalsPlaced = 0;
        for (int attempt = 0; attempt < 320 && meadowDecalsPlaced < 95; attempt++)
        {
            float mx = 42f + (float)(rng.NextDouble() * (worldSizeDecal - 84f));
            float mz = 42f + (float)(rng.NextDouble() * (worldSizeDecal - 84f));
            Vector2 mp = new Vector2(mx, mz);
            if (IsInsideDecalPlaza(mp, 4.0f) || IsNearAnyExfil(mp, 12.0f)) continue;
            bool nearRoad = false;
            for (int ri = 0; ri < roads.Count; ri++)
            {
                var rd = roads[ri];
                float excl = rd.width * 0.5f + 5.0f;
                for (int si = 0; si < rd.pts.Count - 1; si++)
                {
                    if (DistToSegment2D(mp, rd.pts[si], rd.pts[si + 1]) < excl) { nearRoad = true; break; }
                }
                if (nearRoad) break;
            }
            if (nearRoad) continue;
            float my = terrain.SampleHeight(new Vector3(mx, 0f, mz));
            bool useLeaves = (meadowDecalsPlaced % 3 != 2);
            float sz = useLeaves ? (3.2f + (float)(rng.NextDouble() * 3.0)) : (2.8f + (float)(rng.NextDouble() * 2.4));
            SpawnDecal(
                useLeaves ? $"Decal_MeadowLeaves_{count}" : $"Decal_MeadowMoss_{count}",
                new Vector3(mx, my, mz),
                (float)(rng.NextDouble() * 360.0),
                new Vector3(sz, sz * 0.82f, 0.9f),
                col: useLeaves ? 0 : 2,
                row: 1,
                fade: useLeaves ? 0.80f : 0.56f,
                drawDist: 64f);
            meadowDecalsPlaced++;
        }

        return count;
    }

    private static int PopulatePipelineV4ApocDressing(
        Transform dressingRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        List<(string kind, string surface, float width, List<Vector2> pts)> roads,
        List<(Vector2 a, Vector2 b, float halfWidth)> drivewayPaints,
        List<Vector2[]> v4PavedPolygons,
        Dictionary<string, Material> mats,
        int seed,
        List<(string id, Vector3 center, float rotY, int widthCells, int depthCells, string damageLevel)> walkableBuildingsMeta,
        List<(Vector2 a, Vector2 b, float halfWidth)> walkwayPaints = null,
        List<(Vector2 a, Vector2 b, float halfWidth, string matKey, float uvScale)> v4AccessDriveways = null,
        List<(float cx, float cz, float hw, float hd)> poiRects = null,
        float curbWidth = 0.28f,
        SectorFeaturesData sectorFeatures = null)
    {
        Transform apocRoot = CreateChild(dressingRoot, "ApocalypseDressing").transform;
        Transform decalRoot = dressingRoot.Find("Decals") ?? CreateChild(dressingRoot, "Decals").transform;
        var rng = new System.Random(seed ^ 0xA90C44);
        int count = 0;

        string weedFbx = $"{V4ApocModelRoot}/Prop_Apoc_AsphaltWeeds_V4.fbx";
        string weedPatchFbx = $"{V4ApocModelRoot}/Prop_Apoc_AsphaltWeedPatch_V4.fbx";
        string ivy2mFbx = $"{V4ApocModelRoot}/Prop_Apoc_WallIvy_2m_V4.fbx";
        string ivyCornerFbx = $"{V4ApocModelRoot}/Prop_Apoc_WallIvy_Corner_V4.fbx";
        bool hasWeeds = File.Exists(weedFbx) && File.Exists(weedPatchFbx);
        bool hasIvy = File.Exists(ivy2mFbx) && File.Exists(ivyCornerFbx);
        mats.TryGetValue("Mat_Decal_ApocV4", out Material apocDecalMat);

        // Issue #82: Strict exclusion so zero ApocWeed_* ever lands on carriageways, sidewalks, driveways, aprons, walkways, pavedZones, or buildings!
        var buildingObbs = new List<WorldObb2D>(walkableBuildingsMeta != null ? walkableBuildingsMeta.Count : 0);
        if (walkableBuildingsMeta != null)
        {
            for (int wi = 0; wi < walkableBuildingsMeta.Count; wi++)
            {
                var wb = walkableBuildingsMeta[wi];
                buildingObbs.Add(WorldObb2D.FromCenterExtentsYaw(wb.center.x, wb.center.z, wb.widthCells * 1.0f, wb.depthCells * 1.0f, wb.rotY));
            }
        }

        bool IsBlockedForApocWeed(Vector2 pt)
        {
            if (IsPointInsideWaterway(pt, sectorFeatures, 1.2f) || IsPointOnBridgeCorridor(pt, sectorFeatures, 0.8f, 0.8f)) return true;
            if (IsPointInsideClarifierBasin(pt, sectorFeatures, 0.5f)) return true;
            if (IsPointInsideHelipad(pt, sectorFeatures, 1.0f)) return true;
            if (roads != null)
            {
                for (int ri = 0; ri < roads.Count; ri++)
                {
                    var rd = roads[ri];
                    float swExtra = rd.kind == "main_road" ? (curbWidth + 2.40f + 0.02f)
                        : (rd.kind == "side_street" ? (curbWidth + 1.80f + 0.02f) : 0.35f);
                    float excl = rd.width * 0.5f + swExtra;
                    for (int si = 0; si < rd.pts.Count - 1; si++)
                    {
                        if (DistToSegment2D(pt, rd.pts[si], rd.pts[si + 1]) < excl) return true;
                    }
                }
            }
            if (drivewayPaints != null)
            {
                for (int i = 0; i < drivewayPaints.Count; i++)
                {
                    var dw = drivewayPaints[i];
                    if (DistToSegment2D(pt, dw.a, dw.b) < dw.halfWidth + 0.22f) return true;
                }
            }
            if (v4AccessDriveways != null)
            {
                for (int i = 0; i < v4AccessDriveways.Count; i++)
                {
                    var ad = v4AccessDriveways[i];
                    if (DistToSegment2D(pt, ad.a, ad.b) < ad.halfWidth + 0.35f) return true;
                }
            }
            if (walkwayPaints != null)
            {
                for (int i = 0; i < walkwayPaints.Count; i++)
                {
                    var wk = walkwayPaints[i];
                    if (DistToSegment2D(pt, wk.a, wk.b) < wk.halfWidth + 0.25f) return true;
                }
            }
            if (v4PavedPolygons != null)
            {
                for (int pi = 0; pi < v4PavedPolygons.Count; pi++)
                {
                    if (IsPointInPolygon2D(pt, v4PavedPolygons[pi])) return true;
                }
            }
            if (poiRects != null)
            {
                for (int i = 0; i < poiRects.Count; i++)
                {
                    var r = poiRects[i];
                    if (Mathf.Abs(pt.x - r.cx) < r.hw + 0.35f && Mathf.Abs(pt.y - r.cz) < r.hd + 0.35f) return true;
                }
            }
            for (int bi = 0; bi < buildingObbs.Count; bi++)
            {
                if (buildingObbs[bi].ContainsPoint(pt.x, pt.y, margin: 0.35f)) return true;
            }
            return false;
        }

        void SpawnWeed(Vector2 pt, float yawDeg, bool patch)
        {
            if (!hasWeeds) return;
            string fbx = patch ? weedPatchFbx : weedFbx;
            float y = terrain.SampleHeight(new Vector3(pt.x, 0f, pt.y)) + 0.005f;
            GameObject go = SpawnModule(fbx, $"ApocWeed_{count}", apocRoot, new Vector3(pt.x, y, pt.y), Quaternion.Euler(0f, yawDeg, 0f), mats, addCollider: false);
            float sc = patch
                ? (0.55f + (float)(rng.NextDouble() * 0.27))
                : (0.65f + (float)(rng.NextDouble() * 0.30));
            go.transform.localScale = Vector3.one * sc;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            MarkStaticModule(go);
            count++;
        }

        // 2x2 Atlas layout for T_V4_Apoc_Decals_Atlas:
        //   (col=0, row=0) Quarantine Poster | (col=1, row=0) Moss/Grime
        //   (col=0, row=1) Blood/Combat Drag | (col=1, row=1) Glass Shards & Debris
        void SpawnApocDecal(string name, Vector3 worldPos, float pitchDeg, float yawDeg, Vector3 size, int col, int row, float fade = 0.86f, float drawDist = 52f)
        {
            if (apocDecalMat == null) return;
            var go = new GameObject(name);
            go.transform.SetParent(decalRoot, false);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.Euler(pitchDeg, yawDeg, 0f);
            DecalProjector dp = go.AddComponent<DecalProjector>();
            dp.material = apocDecalMat;
            dp.renderingLayerMask = ZseRenderingLayers.DecalMask;
            dp.size = size;
            dp.uvScale = new Vector2(0.49f, 0.49f);
            dp.uvBias = new Vector2(col * 0.50f + 0.005f, (1 - row) * 0.50f + 0.005f);
            dp.fadeFactor = fade;
            dp.drawDistance = drawDist;
            dp.fadeScale = 0.85f;
            count++;
        }

        // 1. Subtle outer-lawn-edge weeds (strictly OUTSIDE carriageways, sidewalks, driveways, walkways & pavedZones — Issue #82!)
        int weedsPlaced = 0;
        if (hasWeeds)
        {
            for (int ri = 0; ri < roads.Count && weedsPlaced < 105; ri++)
            {
                var rd = roads[ri];
                if (rd.kind != "main_road" && rd.kind != "side_street") continue;
                float swOuterEdge = rd.width * 0.5f + curbWidth + (rd.kind == "main_road" ? 2.40f : 1.80f);
                for (int si = 0; si < rd.pts.Count - 1 && weedsPlaced < 105; si++)
                {
                    Vector2 a = rd.pts[si];
                    Vector2 b = rd.pts[si + 1];
                    float len = Vector2.Distance(a, b);
                    if (len < 12f) continue;
                    Vector2 dir = (b - a) / len;
                    Vector2 right = new Vector2(dir.y, -dir.x);
                    for (float d = 8f; d < len - 8f && weedsPlaced < 105; d += 19f)
                    {
                        float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                        // Place outside LawnEdging_AllRoads_3D (swOuterEdge + 0.14m) and align long X axis parallel to road edge!
                        Vector2 wp = a + dir * d + right * (side * (swOuterEdge + 0.30f));
                        if (IsBlockedForApocWeed(wp)) continue;
                        float edgeYaw = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg + (float)(rng.NextDouble() * 14.0 - 7.0);
                        SpawnWeed(wp, edgeYaw, patch: (weedsPlaced % 3 == 0));
                        weedsPlaced++;
                    }
                }
            }
            if (v4PavedPolygons != null)
            {
                foreach (var poly in v4PavedPolygons)
                {
                    for (int ei = 0; ei < poly.Length && weedsPlaced < 140; ei++)
                    {
                        Vector2 ea = poly[ei];
                        Vector2 eb = poly[(ei + 1) % poly.Length];
                        float el = Vector2.Distance(ea, eb);
                        if (el < 8f) continue;
                        Vector2 eDir = (eb - ea) / el;
                        Vector2 outN = new Vector2(eDir.y, -eDir.x);
                        Vector2 mid = Vector2.Lerp(ea, eb, 0.25f + (float)(rng.NextDouble() * 0.5));
                        if (IsPointInPolygon2D(mid + outN * 0.35f, poly)) outN = -outN;
                        Vector2 wp = mid + outN * 0.32f;
                        if (IsBlockedForApocWeed(wp)) continue;
                        float edgeYaw = Mathf.Atan2(-eDir.y, eDir.x) * Mathf.Rad2Deg + (float)(rng.NextDouble() * 14.0 - 7.0);
                        SpawnWeed(wp, edgeYaw, patch: true);
                        weedsPlaced++;
                    }
                }
            }
            if (drivewayPaints != null)
            {
                for (int di = 0; di < drivewayPaints.Count && weedsPlaced < 156; di += 3)
                {
                    var dw = drivewayPaints[di];
                    Vector2 dDir = (dw.b - dw.a).normalized;
                    Vector2 dR = new Vector2(dDir.y, -dDir.x);
                    Vector2 wp = Vector2.Lerp(dw.a, dw.b, 0.48f) + dR * (dw.halfWidth + 0.28f);
                    if (IsBlockedForApocWeed(wp)) continue;
                    float edgeYaw = Mathf.Atan2(-dDir.y, dDir.x) * Mathf.Rad2Deg + (float)(rng.NextDouble() * 14.0 - 7.0);
                    SpawnWeed(wp, edgeYaw, patch: false);
                    weedsPlaced++;
                }
            }
        }

        // 2. ~35-50 climbing wall ivy & corner vines flush on POI & walkable house facades (ZERO colliders!)
        int ivyPlaced = 0;
        if (hasIvy && world.TryGetValue("pois", out object poisO) && poisO is List<object> poisL)
        {
            foreach (object po in poisL)
            {
                if (ivyPlaced >= 20) break;
                var p = (Dictionary<string, object>)po;
                var cArr = (List<object>)p["center"];
                var fp = (List<object>)p["footprintMeters"];
                float cx = Num(cArr[0]); float cz = Num(cArr[1]);
                float hw = Num(fp[0]) * 0.5f; float hd = Num(fp[1]) * 0.5f;
                float cy = terrain.SampleHeight(new Vector3(cx, 0f, cz));
                GameObject iv1 = SpawnModule(ivy2mFbx, $"ApocIvy_{count}", apocRoot, new Vector3(cx + hw * 0.35f, cy, cz + hd + 0.16f), Quaternion.Euler(0f, 0f, 0f), mats, false);
                foreach (Renderer r in iv1.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
                MarkStaticModule(iv1); ivyPlaced++; count++;

                GameObject iv2 = SpawnModule(ivyCornerFbx, $"ApocIvy_{count}", apocRoot, new Vector3(cx - hw - 0.08f, cy, cz + hd + 0.08f), Quaternion.Euler(0f, 90f, 0f), mats, false);
                foreach (Renderer r in iv2.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
                MarkStaticModule(iv2); ivyPlaced++; count++;

                if (string.Equals(Str(p["tier"]), "main", StringComparison.OrdinalIgnoreCase))
                {
                    SpawnApocDecal($"Decal_ApocPoster_{count}", new Vector3(cx - hw * 0.45f, cy + 1.55f, cz - hd - 0.08f), 0f, 180f, new Vector3(1.15f, 1.35f, 0.38f), col: 0, row: 0, fade: 0.90f, drawDist: 44f);
                    SpawnApocDecal($"Decal_ApocMoss_{count}", new Vector3(cx + hw + 0.10f, cy + 0.65f, cz - hd * 0.25f), 0f, 270f, new Vector3(2.4f, 1.6f, 0.50f), col: 1, row: 0, fade: 0.78f, drawDist: 46f);
                }
            }
        }
        if (walkableBuildingsMeta != null)
        {
            for (int wi = 0; wi < walkableBuildingsMeta.Count; wi++)
            {
                var wb = walkableBuildingsMeta[wi];
                float hw = wb.widthCells * 1.0f;
                float hd = wb.depthCells * 1.0f;
                Quaternion wRot = Quaternion.Euler(0f, wb.rotY, 0f);
                if (hasIvy && ivyPlaced < 46 && wi % 2 == 0)
                {
                    Vector3 off = wRot * new Vector3(hw * 0.25f, 0f, hd + 0.16f);
                    GameObject iv = SpawnModule(wi % 4 == 0 ? ivyCornerFbx : ivy2mFbx, $"ApocIvy_{count}", apocRoot, wb.center + off, wRot, mats, false);
                    foreach (Renderer r in iv.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
                    MarkStaticModule(iv); ivyPlaced++; count++;
                }
                if (!string.Equals(wb.damageLevel, "intact", StringComparison.OrdinalIgnoreCase) && wi % 2 == 0)
                {
                    Vector3 gOff = wRot * new Vector3(0f, 0f, -hd - 0.85f);
                    Vector3 gp = wb.center + gOff;
                    gp.y = terrain.SampleHeight(new Vector3(gp.x, 0f, gp.z)) + 0.35f;
                    SpawnApocDecal($"Decal_ApocGlass_{count}", gp, 90f, wb.rotY, new Vector3(1.8f, 1.5f, 0.9f), col: 1, row: 1, fade: 0.88f, drawDist: 40f);
                }
            }
        }

        // 3. Subtle blood/combat drags at triage/roadblock vignettes
        if (world.TryGetValue("storytellingVignettes", out object vigObj) && vigObj is List<object> vigList)
        {
            foreach (object vo in vigList)
            {
                var v = (Dictionary<string, object>)vo;
                string cat = Str(v["category"]);
                if (cat != "triage_medical" && cat != "quarantine_roadblock") continue;
                var cArr = (List<object>)v["center"];
                float cx = Num(cArr[0]); float cz = Num(cArr[1]);
                float cy = terrain.SampleHeight(new Vector3(cx, 0f, cz)) + 0.35f;
                float ry = v.TryGetValue("rotationY", out object rO) && rO != null ? Num(rO) : 0f;
                SpawnApocDecal($"Decal_ApocBlood_{count}", new Vector3(cx + 1.4f, cy, cz - 0.8f), 90f, ry + 28f, new Vector3(1.9f, 1.3f, 0.9f), col: 0, row: 1, fade: 0.72f, drawDist: 42f);
            }
        }

        return count;
    }

    private static int PopulateReflectionProbesAndInteriorVolumes(
        Transform envRoot,
        Dictionary<string, object> world,
        Terrain terrain,
        string sectorDirRel,
        string sectorId,
        bool isPipelineV4 = false)
    {
        Transform probesRoot = CreateChild(envRoot, "LightingAndProbes").transform;
        float worldSize = Num(world["worldSizeMeters"]);
        int probeCount = 0;

        string probeDir = $"{sectorDirRel}/Probes";
        Directory.CreateDirectory(probeDir);

        ReflectionProbe CreateAndBakeProbe(string name, Vector3 pos, Vector3 boxSize, int resolution, bool boxProj, int importance, float intensity, float farClip)
        {
            var go = new GameObject(name);
            go.transform.SetParent(probesRoot, false);
            go.transform.position = pos;
            ReflectionProbe rp = go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Baked;
            rp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            rp.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            rp.resolution = resolution;
            rp.hdr = true;
            rp.boxProjection = boxProj;
            rp.size = boxSize;
            rp.importance = importance;
            rp.intensity = intensity;
            rp.nearClipPlane = 0.25f;
            rp.farClipPlane = farClip;
            rp.cullingMask = ~0;
            rp.blendDistance = boxProj ? 4.0f : 0.0f;

            string exrPath = $"{probeDir}/{name}_{sectorId}.exr";
            try
            {
                if (Lightmapping.BakeReflectionProbe(rp, exrPath))
                {
                    Texture bakedTex = AssetDatabase.LoadAssetAtPath<Texture>(exrPath);
                    if (bakedTex != null)
                    {
                        rp.mode = ReflectionProbeMode.Custom;
                        rp.customBakedTexture = bakedTex;
                    }
                }
            }
            catch (Exception)
            {
                // Keep baked probe reference cleanly if headless batch cannot bake cubemap
            }
            probeCount++;
            return rp;
        }

        // 1. Global Sky + Horizon Reflection Probe covering the entire 600x600m sector
        float midY = terrain.SampleHeight(new Vector3(worldSize * 0.5f, 0f, worldSize * 0.5f)) + 16f;
        CreateAndBakeProbe(
            "ReflProbe_GlobalSky",
            new Vector3(worldSize * 0.5f, midY, worldSize * 0.5f),
            new Vector3(worldSize + 80f, 140f, worldSize + 80f),
            resolution: 128, boxProj: false, importance: 1, intensity: 1.05f, farClip: 450f);

        // 2. Local Box-Projected Reflection Probes at key street districts (crisp car paint, glass & metal reflections!)
        if (world.TryGetValue("districts", out object distObj) && distObj is List<object> distList)
        {
            for (int i = 0; i < distList.Count && i < 4; i++)
            {
                var d = (Dictionary<string, object>)distList[i];
                var c = (List<object>)d["center"];
                float cx = Num(c[0]);
                float cz = Num(c[1]);
                float cy = terrain.SampleHeight(new Vector3(cx, 0f, cz)) + 3.2f;
                CreateAndBakeProbe(
                    $"ReflProbe_District_{i + 1:00}",
                    new Vector3(cx, cy, cz),
                    new Vector3(95f, 28f, 95f),
                    resolution: 64, boxProj: true, importance: 5, intensity: 1.0f, farClip: 180f);
            }
        }

        // 3. Shared Local Interior Volume Profile + Interior Reflection Probes inside Main Walkable POIs
        VolumeProfile interiorProfile = EnsureInteriorVolumeProfile();
        if (world.TryGetValue("pois", out object poisObj) && poisObj is List<object> poisList)
        {
            int interiorProbes = 0;
            foreach (object po in poisList)
            {
                var p = (Dictionary<string, object>)po;
                bool isMain = string.Equals(Str(p["tier"]), "main", StringComparison.OrdinalIgnoreCase);
                if (!isPipelineV4 && !isMain) continue;
                var c = (List<object>)p["center"];
                var fp = (List<object>)p["footprintMeters"];
                float cx = Num(c[0]);
                float cz = Num(c[1]);
                float fw = Num(fp[0]);
                float fd = Num(fp[1]);
                float rotY = p.TryGetValue("rotationY", out object prObj) && prObj != null ? Num(prObj) : 0f;
                float cy = terrain.SampleHeight(new Vector3(cx, 0f, cz));

                // Local Interior Post-Processing Volume (subtle contrast/shadow grounding indoors, rotationY applied!)
                var volGo = new GameObject($"InteriorVolume_{Str(p["id"])}");
                volGo.transform.SetParent(probesRoot, false);
                volGo.transform.position = new Vector3(cx, cy + 3.6f, cz);
                volGo.transform.rotation = Quaternion.Euler(0f, rotY, 0f);
                BoxCollider bc = volGo.AddComponent<BoxCollider>();
                bc.isTrigger = true;
                bc.size = new Vector3(Mathf.Max(6f, fw - 0.6f), 7.2f, Mathf.Max(6f, fd - 0.6f));
                Volume vol = volGo.AddComponent<Volume>();
                vol.isGlobal = false;
                vol.priority = 5f;
                vol.blendDistance = 1.2f;
                vol.sharedProfile = interiorProfile;

                // Local Interior Reflection Probe (prevents bright outdoor sky reflections on interior fixtures!)
                int probeLimit = isPipelineV4 ? 10 : 3;
                if (interiorProbes < probeLimit && (isMain || isPipelineV4))
                {
                    CreateAndBakeProbe(
                        $"ReflProbe_Interior_{Str(p["id"])}",
                        new Vector3(cx, cy + 1.9f, cz),
                        new Vector3(Mathf.Max(6f, fw - 0.4f), 7.0f, Mathf.Max(6f, fd - 0.4f)),
                        resolution: 64, boxProj: true, importance: 12, intensity: isPipelineV4 ? 0.58f : 0.75f, farClip: 45f);
                    interiorProbes++;
                }
            }
        }

        return probeCount;
    }

    private static VolumeProfile EnsureInteriorVolumeProfile()
    {
        const string path = "Assets/_Project/Settings/InteriorVolumeProfile.asset";
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }

        // Purge any orphaned null entries left by previous un-persisted sub-assets
        profile.components.RemoveAll(c => c == null);

        if (!profile.TryGet(out ColorAdjustments ca))
        {
            ca = profile.Add<ColorAdjustments>(true);
            ca.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(ca, profile);
        }
        ca.postExposure.overrideState = true;
        ca.postExposure.value = 0.24f;
        ca.contrast.overrideState = true;
        ca.contrast.value = 8f;

        if (!profile.TryGet(out Vignette vig))
        {
            vig = profile.Add<Vignette>(true);
            vig.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(vig, profile);
        }
        vig.intensity.overrideState = true;
        vig.intensity.value = 0.24f;

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    private static void EnsureFoliageWindMaterial(
        Dictionary<string, Material> dict,
        string matName,
        string atlasPrefix,
        Color baseColor,
        float cutoff,
        float smoothness,
        float translucencyStrength,
        Color translucencyColor,
        float windStrength,
        float windTurbulence,
        float groundTintStrength,
        Color groundTintColor)
    {
        Shader foliageShader = Shader.Find("ZSE/FoliageWind");
        if (foliageShader == null) foliageShader = Shader.Find("Universal Render Pipeline/Lit");

        if (!dict.TryGetValue(matName, out Material mat) || mat == null)
        {
            mat = new Material(foliageShader) { name = matName, enableInstancing = true };
            AssetDatabase.CreateAsset(mat, $"{MatRoot}/{matName}.mat");
            dict[matName] = mat;
        }
        else
        {
            if (mat.shader != foliageShader) mat.shader = foliageShader;
            mat.enableInstancing = true;
        }

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{atlasPrefix}_Albedo.png");
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{atlasPrefix}_Normal.png");

        if (albedo != null) mat.SetTexture("_BaseMap", albedo);
        if (normal != null) mat.SetTexture("_BumpMap", normal);
        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_BumpScale", 0.60f);
        mat.SetFloat("_Cutoff", cutoff);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_TranslucencyStrength", translucencyStrength);
        mat.SetColor("_TranslucencyColor", translucencyColor);
        mat.SetFloat("_WindSpeed", 1.35f);
        mat.SetFloat("_WindStrength", windStrength);
        mat.SetFloat("_WindTurbulence", windTurbulence);
        mat.SetFloat("_GroundTintStrength", groundTintStrength);
        mat.SetColor("_GroundTintColor", groundTintColor);
        EditorUtility.SetDirty(mat);
    }

    private static void EnsurePbrMaterial(
        Dictionary<string, Material> dict,
        string matName,
        string texPrefix,
        Color baseColor,
        float smoothness,
        float metallic)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (!dict.TryGetValue(matName, out Material mat) || mat == null)
        {
            mat = new Material(urpLit) { name = matName, enableInstancing = true };
            AssetDatabase.CreateAsset(mat, $"{MatRoot}/{matName}.mat");
            dict[matName] = mat;
        }
        else
        {
            mat.enableInstancing = true;
        }

        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);

        Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{texPrefix}_Albedo.png");
        if (albedo != null) mat.SetTexture("_BaseMap", albedo);

        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{texPrefix}_Normal.png");
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1.0f);
            mat.EnableKeyword("_NORMALMAP");
        }

        Texture2D ms = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{texPrefix}_MetallicSmoothness.png");
        if (ms != null)
        {
            mat.SetTexture("_MetallicGlossMap", ms);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }

        Texture2D ao = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}/{texPrefix}_AO.png");
        if (ao != null)
        {
            mat.SetTexture("_OcclusionMap", ao);
            mat.SetFloat("_OcclusionStrength", 0.72f);
        }

        EditorUtility.SetDirty(mat);
    }

    private static void SanitizeTreeBarkMaterials(GameObject tree, string fbxPath, Dictionary<string, Material> mats)
    {
        if (tree == null) return;
        bool isSpruce = fbxPath.IndexOf("Spruce", StringComparison.OrdinalIgnoreCase) >= 0;
        bool isBirch = fbxPath.IndexOf("Birch", StringComparison.OrdinalIgnoreCase) >= 0;
        Material targetBark = isSpruce
            ? (mats.TryGetValue("Mat_Bark_Pine", out Material pine) ? pine : null)
            : (isBirch
                ? (mats.TryGetValue("Mat_Bark_Birch", out Material birch) ? birch : null)
                : (mats.TryGetValue("Mat_Bark_OakDark", out Material oak) ? oak : null));

        if (targetBark == null) return;

        foreach (MeshRenderer mr in tree.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] shared = mr.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] == null) continue;
                string mn = shared[i].name;
                if (mn.Equals("Mat_WoodWeathered", StringComparison.OrdinalIgnoreCase) ||
                    mn.Equals("Mat_Plaster", StringComparison.OrdinalIgnoreCase) ||
                    mn.Equals("Mat_MetalDark", StringComparison.OrdinalIgnoreCase) ||
                    mn.Equals("Mat_BirchBark", StringComparison.OrdinalIgnoreCase))
                {
                    shared[i] = targetBark;
                    changed = true;
                }
            }
            if (changed) mr.sharedMaterials = shared;
        }
    }

    private static Material PickInteriorFloorMaterial(string buildingId, string roomId, string roomType, Dictionary<string, Material> mats, bool isPipelineV4 = false)
    {
        string rt = $"{roomType}_{roomId}".ToLowerInvariant();
        if (rt.Contains("medical") || rt.Contains("pharmacy") || rt.Contains("clinic") || rt.Contains("triage") || rt.Contains("bath") || rt.Contains("wc"))
        {
            return mats.TryGetValue("Mat_Interior_FloorTile", out Material medTile) ? medTile : null;
        }
        if (rt.Contains("living") || rt.Contains("bedroom") || rt.Contains("residential") || rt.Contains("kitchen") ||
            rt.Contains("apartment") || rt.Contains("parish") || rt.Contains("study"))
        {
            string woodKey = isPipelineV4 && mats.ContainsKey("Mat_V4_Interior_WoodWorn") ? "Mat_V4_Interior_WoodWorn" : "Mat_Interior_WoodFloor";
            return mats.TryGetValue(woodKey, out Material wood) ? wood : null;
        }
        if (rt.Contains("workshop") || rt.Contains("garage") || rt.Contains("storage") || rt.Contains("stock") ||
            rt.Contains("parts") || rt.Contains("industrial") || rt.Contains("electrical") || rt.Contains("armory") ||
            rt.Contains("guard") || rt.Contains("gym_court") || rt.Contains("hardware") || rt.Contains("shed"))
        {
            return mats.TryGetValue("Mat_Interior_FloorConcrete", out Material conc) ? conc : null;
        }
        if (rt.Contains("school") || rt.Contains("class") || rt.Contains("teacher") || rt.Contains("office") ||
            rt.Contains("civic") || rt.Contains("council") || rt.Contains("post") || rt.Contains("mail") ||
            rt.Contains("corridor") || rt.Contains("stair") || rt.Contains("market") || rt.Contains("bakery") ||
            rt.Contains("lobby") || rt.Contains("hall") || rt.Contains("entry") || rt.Contains("shop"))
        {
            return mats.TryGetValue("Mat_Interior_FloorTile", out Material tile) ? tile : null;
        }
        string bLow = (buildingId ?? string.Empty).ToLowerInvariant();
        if (bLow.Contains("werkstatt") || bLow.Contains("garage") || bLow.Contains("trafo"))
            return mats.TryGetValue("Mat_Interior_FloorConcrete", out Material c2) ? c2 : null;
        string defKey = isPipelineV4 && mats.ContainsKey("Mat_V4_Interior_WoodWorn") ? "Mat_V4_Interior_WoodWorn" : "Mat_Interior_WoodFloor";
        return mats.TryGetValue(defKey, out Material defWood) ? defWood : null;
    }

    private static Material PickInteriorWallMaterial(string buildingId, string roomId, string roomType, Dictionary<string, Material> mats, bool isPipelineV4 = false)
    {
        string rt = $"{roomType}_{roomId}".ToLowerInvariant();
        if (rt.Contains("medical") || rt.Contains("pharmacy") || rt.Contains("clinic") || rt.Contains("triage") || rt.Contains("bath") || rt.Contains("wc"))
        {
            string k = isPipelineV4 && mats.ContainsKey("Mat_V4_Interior_WallSage") ? "Mat_V4_Interior_WallSage" : "Mat_Interior_WallSage";
            return mats.TryGetValue(k, out Material sage) ? sage : null;
        }
        if (rt.Contains("living") || rt.Contains("bedroom") || rt.Contains("residential") || rt.Contains("kitchen") ||
            rt.Contains("apartment") || rt.Contains("parish") || rt.Contains("bakery") || rt.Contains("study"))
        {
            string k = isPipelineV4 && mats.ContainsKey("Mat_V4_Interior_WallWarm") ? "Mat_V4_Interior_WallWarm" : "Mat_Interior_WallWarm";
            return mats.TryGetValue(k, out Material warm) ? warm : null;
        }
        if (rt.Contains("school") || rt.Contains("class") || rt.Contains("teacher") || rt.Contains("office") ||
            rt.Contains("civic") || rt.Contains("council") || rt.Contains("post") || rt.Contains("corridor") ||
            rt.Contains("stair") || rt.Contains("hall") || rt.Contains("entry"))
        {
            string k = isPipelineV4 && mats.ContainsKey("Mat_V4_Interior_WallCool") ? "Mat_V4_Interior_WallCool" : "Mat_Interior_WallCool";
            return mats.TryGetValue(k, out Material cool) ? cool : null;
        }
        string defKey = isPipelineV4 && mats.ContainsKey("Mat_V4_Interior_WallPeeling") ? "Mat_V4_Interior_WallPeeling" : "Mat_Interior_WallPlaster";
        return mats.TryGetValue(defKey, out Material plain) ? plain : null;
    }

    /// <summary>
    /// Pipeline v3 (AP 4) BuildingStylePalette: deterministically assigns all 8 semantic material slots
    /// per house instance according to district theme &amp; contrast anchors (bright PVC/wood frames against dark clinker!).
    /// </summary>
    private static void ApplyBuildingStylePalette(
        GameObject house,
        Dictionary<string, Material> mats,
        int worldSeed,
        int parcelIndex,
        string districtTheme,
        bool isAltstadt,
        string fbxPath)
    {
        if (house == null) return;
        int h = Math.Abs(worldSeed * 31 + parcelIndex * 997 + (fbxPath?.GetHashCode() ?? 0));
        string fileName = Path.GetFileNameWithoutExtension(fbxPath ?? string.Empty);

        bool isCommercial = fileName.Contains("WorkshopHall") || fileName.Contains("GarageRow") || fileName.Contains("BarnOrUtility")
                         || (districtTheme != null && (districtTheme.Contains("industrial") || districtTheme.Contains("military")));
        bool isFlatRoofModel = fileName.Contains("Bungalow_70s") || fileName.Contains("GarageRow") || fileName.Contains("WorkshopHall");
        bool isHalfTimberModel = fileName.Contains("HalfTimber");

        string wallGName, wallUName, roofName, frameName, doorName;

        if (isCommercial)
        {
            string[] gOpts = { "Mat_Concrete", "Mat_ClinkerBrick", "Mat_CorrugatedMetal", "Mat_Plaster_WarmSand" };
            string[] uOpts = { "Mat_CorrugatedMetal", "Mat_Concrete", "Mat_Plaster_OldTownCream" };
            string[] rOpts = { "Mat_Roof_BitumenFlat", "Mat_RoofSlate", "Mat_RoofTiles_WeatheredBrown" };
            wallGName = gOpts[h % gOpts.Length];
            wallUName = uOpts[(h / 3) % uOpts.Length];
            roofName = isFlatRoofModel ? "Mat_Roof_BitumenFlat" : rOpts[(h / 5) % rOpts.Length];
            frameName = (wallGName == "Mat_ClinkerBrick") ? "Mat_Trim_WhitePVC" : "Mat_Trim_Zinc";
            doorName = fileName.Contains("Barn") ? "Mat_Trim_WarmWood" : "Mat_MetalDark";
        }
        else if (isAltstadt || fileName.Contains("Altstadt_"))
        {
            // Altstadt: Fachwerk / OldTownCream / MutedSage / WarmSand + Terracotta/Brown/Slate roofs
            (string g, string u, string fr)[] altRecipes =
            {
                ("Mat_Plaster_OldTownCream", "Mat_HalfTimber_Altstadt", "Mat_Trim_WarmWood"),
                ("Mat_ClinkerBrick",         "Mat_Plaster_OldTownCream", "Mat_Trim_WhitePVC"),
                ("Mat_Plaster_MutedSage",    "Mat_HalfTimber_Altstadt", "Mat_Trim_WhitePVC"),
                ("Mat_Plaster_WarmSand",     "Mat_Plaster_OldTownCream", "Mat_Trim_WarmWood"),
                ("Mat_Clinker_DarkBrown",    "Mat_Plaster_OldTownCream", "Mat_Trim_WhitePVC"),
                ("Mat_Plaster_OldTownCream", "Mat_Plaster_MutedSage",   "Mat_Trim_WarmWood"),
            };
            var rec = isHalfTimberModel ? altRecipes[h % 3] : altRecipes[h % altRecipes.Length];
            wallGName = rec.g;
            wallUName = isHalfTimberModel ? "Mat_HalfTimber_Altstadt" : rec.u;
            frameName = rec.fr;
            string[] rOpts = { "Mat_RoofTiles_Terracotta", "Mat_RoofTiles_WeatheredBrown", "Mat_RoofTiles_Terracotta", "Mat_RoofSlate" };
            roofName = rOpts[(h / 7) % rOpts.Length];
            doorName = "Mat_Wood_PaintedDoor";
        }
        else
        {
            // Suburb: WarmSand / OldTownCream / KlinkerRot / MutedSage + Terracotta/Slate/Brown + bright PVC/Wood contrast anchors!
            (string g, string u, string fr)[] subRecipes =
            {
                ("Mat_Plaster_WarmSand",     "Mat_Plaster_WarmSand",     "Mat_Trim_WhitePVC"),
                ("Mat_ClinkerBrick",         "Mat_Plaster_OldTownCream", "Mat_Trim_WhitePVC"),
                ("Mat_Plaster_OldTownCream", "Mat_Plaster_OldTownCream", "Mat_Trim_WarmWood"),
                ("Mat_Plaster_MutedSage",    "Mat_Plaster_OldTownCream", "Mat_Trim_WhitePVC"),
                ("Mat_Clinker_DarkBrown",    "Mat_Plaster_WarmSand",     "Mat_Trim_WhitePVC"),
                ("Mat_ClinkerBrick",         "Mat_ClinkerBrick",         "Mat_Trim_WhitePVC"),
                ("Mat_Plaster_WarmSand",     "Mat_Plaster_MutedSage",    "Mat_Trim_WarmWood"),
            };
            var rec = subRecipes[h % subRecipes.Length];
            wallGName = rec.g;
            wallUName = rec.u;
            frameName = rec.fr;
            string[] rOpts = { "Mat_RoofTiles_Terracotta", "Mat_RoofSlate", "Mat_RoofTiles_WeatheredBrown", "Mat_RoofTiles_Terracotta" };
            roofName = isFlatRoofModel ? "Mat_Roof_BitumenFlat" : rOpts[(h / 7) % rOpts.Length];
            doorName = ((h / 11) % 2 == 0) ? "Mat_Wood_PaintedDoor" : "Mat_Trim_WarmWood";
        }

        // Hard contrast rule: dark clinker ground ALWAYS gets bright white PVC window frames!
        if (wallGName == "Mat_Clinker_DarkBrown" || wallGName == "Mat_ClinkerBrick")
        {
            frameName = "Mat_Trim_WhitePVC";
        }

        Material GetM(string name, string fallback) => mats.TryGetValue(name, out Material m) ? m : mats[fallback];
        Material mWallG = GetM(wallGName, "Mat_Plaster_WarmSand");
        Material mWallU = GetM(wallUName, "Mat_Plaster_OldTownCream");
        Material mPlinth = GetM("Mat_Concrete", "Mat_Concrete");
        Material mRoof = GetM(roofName, "Mat_RoofTiles_Terracotta");
        Material mFrame = GetM(frameName, "Mat_Trim_WhitePVC");
        Material mGlass = GetM("Mat_WindowDark", "Mat_WindowDark");
        Material mTrim = GetM("Mat_Trim_Zinc", "Mat_MetalDark");
        Material mDoor = GetM(doorName, "Mat_Wood_PaintedDoor");

        foreach (MeshRenderer mr in house.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] shared = mr.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] == null) continue;
                string raw = shared[i].name;
                int dot = raw.IndexOf('.');
                string mn = dot > 0 ? raw.Substring(0, dot) : raw;
                if (mn.Equals("Slot_WallGround", StringComparison.OrdinalIgnoreCase)) { shared[i] = mWallG; changed = true; }
                else if (mn.Equals("Slot_WallUpper", StringComparison.OrdinalIgnoreCase)) { shared[i] = mWallU; changed = true; }
                else if (mn.Equals("Slot_Plinth", StringComparison.OrdinalIgnoreCase)) { shared[i] = mPlinth; changed = true; }
                else if (mn.Equals("Slot_Roof", StringComparison.OrdinalIgnoreCase)) { shared[i] = mRoof; changed = true; }
                else if (mn.Equals("Slot_WindowFrame", StringComparison.OrdinalIgnoreCase)) { shared[i] = mFrame; changed = true; }
                else if (mn.Equals("Slot_WindowGlass", StringComparison.OrdinalIgnoreCase)) { shared[i] = mGlass; changed = true; }
                else if (mn.Equals("Slot_TrimGutter", StringComparison.OrdinalIgnoreCase)) { shared[i] = mTrim; changed = true; }
                else if (mn.Equals("Slot_Door", StringComparison.OrdinalIgnoreCase)) { shared[i] = mDoor; changed = true; }
            }
            if (changed) mr.sharedMaterials = shared;
        }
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

        // Never wrap open pass-through structures (shelters, triage tents, carports, canopies, open camp tents) in blocking AABB BoxColliders!
        bool skipCoarseBoxCollider =
            assetPath.IndexOf("Prop_BusStopShelter_V3", StringComparison.OrdinalIgnoreCase) >= 0 ||
            assetPath.IndexOf("Prop_TriageTent_V4", StringComparison.OrdinalIgnoreCase) >= 0 ||
            assetPath.IndexOf("Prop_Carport", StringComparison.OrdinalIgnoreCase) >= 0 ||
            assetPath.IndexOf("Prop_EntranceCanopy", StringComparison.OrdinalIgnoreCase) >= 0 ||
            assetPath.IndexOf("Prop_CampTent_V4", StringComparison.OrdinalIgnoreCase) >= 0;
        bool useMeshCollider = assetPath.IndexOf("/Architecture/Modules/", StringComparison.OrdinalIgnoreCase) >= 0
                            || assetPath.IndexOf("Prop_GardenGate_", StringComparison.OrdinalIgnoreCase) >= 0;
        if (skipCoarseBoxCollider) addCollider = false;
        Bounds localBounds = new Bounds();
        bool hasLocalBounds = false;
        Matrix4x4 rootInv = inst.transform.worldToLocalMatrix;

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

            if (addCollider && useMeshCollider && mr.GetComponent<Collider>() == null)
            {
                MeshCollider mc = mr.gameObject.AddComponent<MeshCollider>();
                mc.convex = false;
            }
            else if (addCollider && !useMeshCollider)
            {
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Bounds mb = mf.sharedMesh.bounds;
                    Matrix4x4 toRoot = rootInv * mf.transform.localToWorldMatrix;
                    Vector3 c = mb.center;
                    Vector3 e = mb.extents;
                    for (int sx = -1; sx <= 1; sx += 2)
                    {
                        for (int sy = -1; sy <= 1; sy += 2)
                        {
                            for (int sz = -1; sz <= 1; sz += 2)
                            {
                                Vector3 pt = toRoot.MultiplyPoint3x4(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z));
                                if (!hasLocalBounds) { localBounds = new Bounds(pt, Vector3.zero); hasLocalBounds = true; }
                                else localBounds.Encapsulate(pt);
                            }
                        }
                    }
                }
            }
        }

        if (addCollider && !useMeshCollider && hasLocalBounds && inst.GetComponent<Collider>() == null)
        {
            BoxCollider bc = inst.AddComponent<BoxCollider>();
            bc.center = localBounds.center;
            bc.size = localBounds.size;
        }

        return inst;
    }

    /// <summary>
    /// Attaches distance-culling LODGroups and disables unnecessary shadow casting on small clutter &amp; undergrowth
    /// to keep 600–1000m maps well within the RTX 3070 / 8 GB VRAM frame budget.
    /// </summary>
    private static void ApplyDistanceCullingAndShadowDiscipline(Transform dressingRoot)
    {
        if (dressingRoot == null) return;
        foreach (Transform group in dressingRoot)
        {
            if (group.name == "GroundCover_3D" || group.name == "Decals") continue;
            foreach (Transform item in group)
            {
                string n = item.name;
                if (n.StartsWith("ParcelHouse_", StringComparison.Ordinal) ||
                    n.StartsWith("CourtyardInfill_", StringComparison.Ordinal) ||
                    n.StartsWith("Curbs_", StringComparison.Ordinal) ||
                    n.StartsWith("Roads_", StringComparison.Ordinal) ||
                    n.StartsWith("Alleys_", StringComparison.Ordinal) ||
                    n.StartsWith("Plazas_", StringComparison.Ordinal) ||
                    n.StartsWith("Sidewalks_", StringComparison.Ordinal) ||
                    n.StartsWith("LawnEdging_", StringComparison.Ordinal) ||
                    n.StartsWith("Driveways_", StringComparison.Ordinal) ||
                    n.StartsWith("Terraces_", StringComparison.Ordinal) ||
                    n.StartsWith("PavedZone_", StringComparison.Ordinal) ||
                    n.StartsWith("PavedZones_", StringComparison.Ordinal) ||
                    n.StartsWith("Walkways_", StringComparison.Ordinal) ||
                    n.StartsWith("ParkingLot_", StringComparison.Ordinal) ||
                    n.StartsWith("ParkingIsland_", StringComparison.Ordinal) ||
                    n.StartsWith("Lamp_", StringComparison.Ordinal) ||
                    n.StartsWith("Nordwall_", StringComparison.Ordinal) ||
                    n.StartsWith("RoadEndPortal_", StringComparison.Ordinal) ||
                    n.StartsWith("Landmark_Marktbrunnen", StringComparison.Ordinal))
                {
                    continue;
                }

                float cullHeight = -1f;
                bool disableShadows = false;

                if (n.Contains("Bush_"))
                {
                    cullHeight = 0.024f;
                    disableShadows = true;
                }
                else if (n.StartsWith("ApocWeed_", StringComparison.Ordinal))
                {
                    cullHeight = 0.026f;
                    disableShadows = true;
                }
                else if (n.StartsWith("ApocIvy_", StringComparison.Ordinal))
                {
                    cullHeight = 0.018f;
                    disableShadows = true;
                }
                else if (n.StartsWith("Muelltonne_", StringComparison.Ordinal) ||
                         n.StartsWith("TrashBox_", StringComparison.Ordinal) ||
                         n.StartsWith("Mailbox_", StringComparison.Ordinal) ||
                         n.StartsWith("BikeRack_", StringComparison.Ordinal) ||
                         n.StartsWith("WarnBarrier_", StringComparison.Ordinal) ||
                         n.StartsWith("StreetSign_", StringComparison.Ordinal) ||
                         n.StartsWith("StreetProp_", StringComparison.Ordinal) ||
                         n.StartsWith("PlazaDetail_", StringComparison.Ordinal) ||
                         n.StartsWith("PoiYardProp_", StringComparison.Ordinal) ||
                         n.StartsWith("GardenProp_", StringComparison.Ordinal) ||
                         n.StartsWith("AllotmentProp_", StringComparison.Ordinal) ||
                         n.StartsWith("AllotmentBed_", StringComparison.Ordinal) ||
                         n.StartsWith("BlockBed_", StringComparison.Ordinal) ||
                         n.StartsWith("IndPallet_", StringComparison.Ordinal))
                {
                    cullHeight = 0.018f;
                    disableShadows = true;
                }
                else if (n.Contains("Fence_") || n.StartsWith("ParcelFence_", StringComparison.Ordinal) || n.StartsWith("ParcelGate_", StringComparison.Ordinal) || n.StartsWith("HedgeRow_", StringComparison.Ordinal) || n.StartsWith("PoiBorder_", StringComparison.Ordinal))
                {
                    cullHeight = 0.012f;
                }
                else if (n.Contains("Tree"))
                {
                    cullHeight = 0.009f;
                }
                else if (n.StartsWith("DrivewayCar_", StringComparison.Ordinal) ||
                         n.StartsWith("CurbParkedCar_", StringComparison.Ordinal) ||
                         n.StartsWith("LotVehicle_", StringComparison.Ordinal) ||
                         n.StartsWith("BusStop_", StringComparison.Ordinal) ||
                         n.StartsWith("InfillContainer_", StringComparison.Ordinal) ||
                         n.Contains("Shed_") ||
                         n.StartsWith("Carport_", StringComparison.Ordinal) ||
                         n.StartsWith("Barricade_", StringComparison.Ordinal) ||
                         n.StartsWith("MarketStall_", StringComparison.Ordinal))
                {
                    cullHeight = 0.010f;
                }

                if (cullHeight > 0f)
                {
                    Renderer[] rends = item.GetComponentsInChildren<Renderer>(true);
                    if (rends.Length > 0)
                    {
                        if (disableShadows)
                        {
                            for (int i = 0; i < rends.Length; i++)
                            {
                                rends[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                            }
                        }

                        LODGroup lod = item.GetComponent<LODGroup>();
                        if (lod != null && lod.lodCount > 1)
                        {
                            // Preserve true multi-level LOD0/LOD1/LOD2 tree geometry from Blender v3 FBXs!
                            LOD[] levels = lod.GetLODs();
                            if (levels.Length == 3)
                            {
                                levels[0].screenRelativeTransitionHeight = 0.20f;
                                levels[1].screenRelativeTransitionHeight = 0.065f;
                                levels[2].screenRelativeTransitionHeight = cullHeight;
                            }
                            else if (levels.Length == 2)
                            {
                                levels[0].screenRelativeTransitionHeight = 0.11f;
                                levels[1].screenRelativeTransitionHeight = cullHeight;
                            }
                            else
                            {
                                levels[levels.Length - 1].screenRelativeTransitionHeight = cullHeight;
                            }
                            lod.fadeMode = LODFadeMode.CrossFade;
                            lod.animateCrossFading = true;
                            lod.SetLODs(levels);
                            lod.RecalculateBounds();
                        }
                        else
                        {
                            if (lod == null) lod = item.gameObject.AddComponent<LODGroup>();
                            lod.SetLODs(new[] { new LOD(cullHeight, rends) });
                            lod.RecalculateBounds();
                        }
                    }
                }
            }
        }
    }

    private static void PersistGeneratedV4Mesh(Mesh mesh, string sceneName)
    {
        if (mesh == null) return;
        string bundlePath = $"{MatRoot}/MeshBundle_V4_{sceneName}.asset";
        if (AssetDatabase.LoadMainAssetAtPath(bundlePath) == null)
        {
            AssetDatabase.CreateAsset(mesh, bundlePath);
        }
        else
        {
            AssetDatabase.AddObjectToAsset(mesh, bundlePath);
        }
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
