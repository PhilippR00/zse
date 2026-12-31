using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Non-destructive CLI ballistic-collider audit, visual-bounds snapshot &amp; 3D wireframe screenshot runner
/// for Map01..Map06, Hub_Bunker and Resources runtime prefabs.
/// Runs via:
///   unity command script run --file Tools/UnityBuilders/MapBallisticColliderDiagnosticRunner.cs --entry MapBallisticColliderDiagnosticRunner.RunBaselineDiagnosticAndCapture
///   unity command script run --file Tools/UnityBuilders/MapBallisticColliderDiagnosticRunner.cs --entry MapBallisticColliderDiagnosticRunner.RunAfterFixDiagnosticAndCapture
///   unity command script run --file Tools/UnityBuilders/MapBallisticColliderDiagnosticRunner.cs --entry MapBallisticColliderDiagnosticRunner.RunQuickSummaryOnly
/// Never modifies or saves scenes or assets; all temporary debug visuals use HideFlags.DontSave and are destroyed immediately.
/// </summary>
public static class MapBallisticColliderDiagnosticRunner
{
    private const int ShotWidth = 1280;
    private const int ShotHeight = 720;
    private const float AirHitToleranceMeters = 0.10f;
    private const float AirHitRatioThreshold = 0.12f;
    private const int MinAirHitsToFlag = 2;
    private const float TightOverhangToleranceMeters = 0.06f;
    private const float XRayToleranceMeters = 0.12f;
    private const float TreeRadiusToleranceMeters = 0.08f;
    private const float TreeCenterToleranceMeters = 0.08f;
    private const float PlayerCapsuleRadius = 0.38f;
    private const float PlayerCapsuleHeight = 1.80f;
    private const int MaxFindingsStoredPerMap = 1200;
    private const int MaxVisualEntriesPerMap = 5000;
    private const int MaxVertsForExactLocalBounds = 12000;

    private const string BaselineDir = "Temp/BallisticColliderQA/baseline";
    private const string AfterFixDir = "Temp/BallisticColliderQA/after_fix";
    private const string SummaryDir = "Temp/BallisticColliderQA/summary";

    private static readonly string[] CatOrder =
    {
        "Vehicles",
        "FurnitureAndInterior",
        "StreetAndIndustrialProps",
        "LootContainers",
        "FencesAndHedges",
        "Trees",
        "RailingsAndGameplayColliders",
        "WindowsAndDoors",
        "RuntimePrefabs",
        "OtherStructure",
    };

    private static readonly string[] VehicleTokens =
    {
        "Prop_Veh_", "RoadCar_", "DrivewayCar_", "CurbParkedCar_", "LotVehicle_", "VignetteVeh_",
        "PoliceTransporter", "AmbulanceRTW", "Ambulance", "Pickup", "Sedan", "Hatchback",
        "Kombi", "SUV", "DeliveryVan", "Van_", "Truck", "Bus_", "Tractor", "WreckedCar", "TankerWreck",
    };

    private static readonly string[] LootTokens =
    {
        "Prop_Loot_", "Prop_LootCrate_", "Loot_", "OutpostChest", "LootBag",
    };

    private static readonly string[] OpaqueSolidFenceWallTokens =
    {
        "Prop_Fence_MetalWall", "Prop_Wall_GardenLow", "Prop_GardenGate_BrickWall",
    };

    private static readonly string[] FenceHedgeTokens =
    {
        "Chainlink", "MetalMesh", "RoadEndFence", "IndFence", "GasCylinderCage", "Hedge", "PoiBorder",
        "Fence_WoodPicket", "Fence_MetalWall", "Wall_GardenLow", "GardenGate_BrickWall",
        "GardenGate_Hedge", "GardenGate_MetalMesh",
    };

    private static readonly string[] GameplayColliderTokens =
    {
        "BridgeRail_", "Mod_Railing", "Railing_", "StairRampCollider_", "SolidUnderStair_",
        "BridgeDeck_", "BridgeRamp_", "Helipad", "Boxcar", "PipeLeg_", "PipeBridge",
        "Waterway_", "V6_HeroSolid_Skybridge", "Skybridge",
    };

    private static readonly string[] WindowDoorTokens =
    {
        "DoorLeaf_", "PoiDoor_", "V6_Glass", "WindowBoarded", "WindowBroken", "ShopWindow",
        "Mod_Wall_Ext_Window", "Mod_Wall_Ext_Door", "Mod_Wall_Int_Door", "Mod_Door_",
        "GardenGate", "ParcelGate_", "BackGardenGate_", "AllotmentFenceGate_", "BlockGardenFenceGate_",
        "ExfilTunnelPortal_", "RoadEndPortal_", "Window", "Door",
    };

    private static readonly string[] FurnitureTokens =
    {
        "InteriorProps", "Table", "Chair", "Bed", "Sofa", "Couch", "Armchair", "Bench",
        "Shelf", "Bookshelf", "Counter", "Cabinet", "Vanity", "Desk", "OperatingTable",
        "ExamTable", "Wardrobe", "Locker", "PottingTable", "LabBench", "ApothecaryWall",
        "CarLift", "CoolerIsland", "Altar", "StoneOven", "ChalkWall", "GymHoop",
        "NursingStation", "OrLamp", "AmmoCrateRack", "SignalLever", "FloorLamp", "CeilingLamp",
        "OfficeChair", "SchoolDesk", "CafeTable", "DiningTable", "KitchenCounter", "TavernBar",
        "MedCart", "FilingCabinet", "PatioTable", "PicnicTable", "ParkBench",
    };

    private static readonly string[] StreetIndustrialTokens =
    {
        "OilDrum", "Pallet", "Sandbag", "Barrier", "Dumpster", "Generator", "Sign",
        "Bollard", "Mailbox", "Trash", "BusStop", "Tent", "Crane", "Silo", "Pipe",
        "Wagon", "Waggon", "RailCar", "RailTrack", "Landmark", "Clarifier", "Watchtower",
        "Checkpoint", "MarketStall", "Marktbrunnen", "Hesco", "ShoppingCart", "Barrel",
        "Cardboard", "StreetLamp", "Floodlight", "TreeStump", "Bush", "Transformer",
        "SignalRelay", "Gantry", "Overpass", "Carport", "IbcPallet", "TankLarge",
        "DekonArch", "TownWall", "ToolCart", "RaisedGardenBed", "Chimney", "Dormer",
        "Downspout", "EavesGutter", "TippedChair", "TippedShelf", "BurnBarrel", "Banner",
        "TripwireCan", "Prop_",
    };

    private static readonly string[] IgnoredColliderTokens =
    {
        "HeadHitbox", "BodyHitbox", "Hitbox_", "InteriorVolume", "ExfilZone", "ExtractionZone",
        "NavMesh", "Trigger", "SpawnAnchor",
    };

    private static readonly string[] NonSolidMatTokens =
    {
        "glass", "windowglass", "vehicleglass", "opticglass", "foliage", "leaf", "leaves",
        "ivy", "bush", "weed", "hedge", "chainlink", "meshfence", "fence_metal", "decal",
        "water", "netting", "wire", "cutout", "transparent", "grate", "grille", "banner",
        "poster", "tarp",
    };

    private static readonly string[] BarkMatTokens =
    {
        "bark", "trunk", "stem",
    };

    private static readonly string[] CanopyExcludeTokens =
    {
        "foliage", "leaf", "leaves", "needle", "canopy", "crown", "twig",
    };

    private static readonly string[] XRayDecoExcludeTokens =
    {
        "GroundCover_3D", "ApocWeed_", "ApocIvy_", "Roads_", "Sidewalks_", "Alleys_",
        "Plazas_", "PavedZone_", "Driveways_", "Walkways_", "Terraces_", "Railyard_BallastBed_3D",
        "BallastBed", "Waterway_", "Terrain",
        "Mod_EavesGutter_", "Mod_CornerDownspout_", "Mod_WindowShutters_", "Mod_WindowShutters_2m", "Shutters_",
        "Mod_BeltCornice_", "Mod_CornerPillar_", "IntCornerPatch_", "Mod_RoofParapet_", "Mod_EntranceCanopy_",
        "CulDeSacBeacon", "RoadEndBeacon",
        "Prop_WindowCurtain_", "Prop_WallFramesMirror_", "Prop_Clutter_",
        "Prop_Rug_", "Prop_TreeStumpCluster_", "Prop_TreeStumpCluster_V5", "InteriorClutter",
        "Prop_Mailbox_V3", "Prop_Bollard_DE", "Prop_TrafficConesCluster_V5", "Prop_TrashBagPile_V5",
        "Prop_KiddiePoolToys_V5", "Prop_EvacLuggage_V4", "Prop_CampfireRing_V5",
        "Prop_GardenPlanterCluster_V5", "Prop_BikeRack_V3", "Prop_ShoppingCart_V4",
        "Portal_Beacon", "Tunnel_CableTray", "S05_RailTrack",
        "S05_CheckpointGate_Arch_Mat_AmberEmissive", "Fountain_BeaconBand", "Fountain_BeaconCageBase", "Fountain_BeaconCap", "Heli_WindTopBeacon", "BrS_Cutwater_", "vig_bruecke_barrikade_Warn",
        "V6_Detail", "V6_Glass", "Heli_CardinalTick", "HeroExfilVisual",
        "Door_Frame", "auto_slide_glass", "glass_alu_double", "tent_vestibule",
        "Railing", "BridgeRail", "Downspout", "Gutter", "Trim", "Curb",
        "Glass", "Decal", "Poster", "Banner", "Lamp", "Bulb",
        "Grass", "Fern", "Bush", "Weed",
    };

    private const float WindowHeightScanStart = 0.80f;
    private const float WindowHeightScanStep = 0.20f;
    private const float WindowHeightTopMargin = 0.25f;
    private static readonly float[] WindowLateralOffsets = { 0f, -0.32f, 0.32f };
    private static readonly float[] TwoCellPortalLateralOffsets = { 0f, -0.40f, 0.40f };
    private static readonly float[] SingleDoorLateralOffsets = { 0f };
    private const float WindowWallProbeHalfSpan = 0.45f;
    private const double VisualScaleDeltaTol = 0.0005;
    private const double VisualSizeDeltaTol = 0.001;

    private static readonly string[] MapLevelContainerNames =
    {
        "Environment", "SetDressing", "WalkableNeighborhood", "POIs", "SectorFeatures",
        "ApocalypseDressing", "StorytellingVignettes", "PavedZones", "GroundCover_3D",
        "ExfilZones", "ExtractionZones", "LightingAndProbes", "BunkerDiorama", "BunkerV3Props",
        "Env_HubBunker", "Terrain", "Roads", "RoadNetwork",
    };

    private static bool IsMapLevelContainer(Transform t)
    {
        if (t == null) return true;
        string n = t.name;
        for (int i = 0; i < MapLevelContainerNames.Length; i++)
            if (string.Equals(n, MapLevelContainerNames[i], StringComparison.OrdinalIgnoreCase)) return true;
        return n.StartsWith("Walkable_", StringComparison.Ordinal)
            || n.StartsWith("Building_", StringComparison.Ordinal)
            || n.StartsWith("Poi_", StringComparison.OrdinalIgnoreCase)
            || n.StartsWith("Vig_", StringComparison.Ordinal);
    }

    private static readonly string[] SolidWallOnlyNoXRayTokens =
    {
        "Prop_Fence_MetalWall", "Prop_Wall_GardenLow", "Prop_GardenGate_BrickWall",
    };

    private sealed class MapSpec
    {
        public string MapName;
        public string ScenePath;
        public string SectorId;
        public bool IsRaidMap;
    }

    private static MapSpec[] BuildSpecs()
    {
        return new[]
        {
            new MapSpec { MapName = "Map01_Lindenstrasse", ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity", SectorId = "sector_01_lindenstrasse", IsRaidMap = true },
            new MapSpec { MapName = "Map02_Altstadt",      ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity",      SectorId = "sector_02_altstadt",      IsRaidMap = true },
            new MapSpec { MapName = "Map03_Klaerwerk",     ScenePath = "Assets/_Project/Scenes/Map03_Klaerwerk.unity",     SectorId = "sector_03_klaerwerk",     IsRaidMap = true },
            new MapSpec { MapName = "Map04_Klinik",        ScenePath = "Assets/_Project/Scenes/Map04_Klinik.unity",        SectorId = "sector_04_klinik",        IsRaidMap = true },
            new MapSpec { MapName = "Map05_Bahnhof",       ScenePath = "Assets/_Project/Scenes/Map05_Bahnhof.unity",       SectorId = "sector_05_bahnhof",       IsRaidMap = true },
            new MapSpec { MapName = "Map06_Chemiepark",    ScenePath = "Assets/_Project/Scenes/Map06_Chemiepark.unity",    SectorId = "sector_06_chemiepark",    IsRaidMap = true },
            new MapSpec { MapName = "Hub_Bunker",          ScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity",          SectorId = string.Empty,              IsRaidMap = false },
        };
    }

    // =========================================================================
    // PUBLIC CLI ENTRY POINTS
    // =========================================================================

    public static string RunBaselineDiagnosticAndCapture()
    {
        return RunInternal("baseline", BaselineDir, captureScreenshots: true, writeVisualBounds: true);
    }

    public static string RunAfterFixDiagnosticAndCapture()
    {
        return RunInternal("after_fix", AfterFixDir, captureScreenshots: true, writeVisualBounds: true);
    }

    public static string RunQuickSummaryOnly()
    {
        return RunInternal("summary", SummaryDir, captureScreenshots: false, writeVisualBounds: true);
    }

    // =========================================================================
    // SERIALIZABLE REPORT DTOs
    // =========================================================================

    [Serializable]
    public sealed class CategoryCount
    {
        public string category = string.Empty;
        public int totalFindings;
        public int airWallCount;
        public int overhangCount;
        public int xrayCount;
        public int fenceOrHedgeBlockedCount;
        public int treeMismatchCount;
        public int windowDoorBlockedCount;
        public int gameplayAirTrapCount;
    }

    [Serializable]
    public sealed class PhysxStats
    {
        public int boxColliderCount;
        public int meshColliderCount;
        public int meshColliderConvexCount;
        public int meshColliderConcaveCount;
        public int capsuleColliderCount;
        public int sphereColliderCount;
        public int triggerColliderCount;
        public int movementOnlyColliderCount;
        public long meshColliderTotalTriangles;
        public int maxTrianglesOnSingleMeshCollider;
        public string maxMeshColliderPath = string.Empty;
    }

    [Serializable]
    public sealed class BallisticFinding
    {
        public string mapName = string.Empty;
        public string checkId = string.Empty;
        public string category = string.Empty;
        public string assetKey = string.Empty;
        public string path = string.Empty;
        public string colliderType = string.Empty;
        public string layerName = string.Empty;
        public float x;
        public float y;
        public float z;
        public int totalRaysHit;
        public int airHits;
        public float airHitRatio;
        public float maxAirGapMeters;
        public float maxOverhangMeters;
        public string detail = string.Empty;
    }

    [Serializable]
    public sealed class FbxProblemClassSummary
    {
        public string assetKey = string.Empty;
        public string category = string.Empty;
        public int instanceCount;
        public int problemInstanceCount;
        public int meshTriangles;
        public int submeshCount;
        public List<string> materialNames = new List<string>();
        public List<string> colliderTypes = new List<string>();
        public float avgAirHitRatio;
        public float maxAirHitRatio;
        public float maxOverhangMeters;
        public List<string> mapsSeen = new List<string>();
        public string samplePath = string.Empty;
    }

    [Serializable]
    public sealed class MapReport
    {
        public string mapName = string.Empty;
        public string scenePath = string.Empty;
        public PhysxStats physx = new PhysxStats();
        public int totalFindings;
        public int airWallFindings;
        public int overhangFindings;
        public int xrayFindings;
        public int fenceHedgeChecked;
        public int fenceHedgeBallisticBlocked;
        public int fenceHedgeMovementOpen;
        public int treesChecked;
        public int treesMismatch;
        public int treesCanopySolid;
        public int windowsChecked;
        public int windowsBlocked;
        public int doorsChecked;
        public int doorsBlocked;
        public int solidWallsChecked;
        public int solidWallsXRay;
        public int gameplayCollidersChecked;
        public int gameplayAirTraps;
        public int findingsTruncatedCount;
        public List<CategoryCount> categories = new List<CategoryCount>();
        public List<BallisticFinding> findings = new List<BallisticFinding>();
    }

    [Serializable]
    public sealed class RuntimePrefabsReport
    {
        public int prefabsScanned;
        public int propsScanned;
        public int itemsScanned;
        public int enemiesScanned;
        public int collidersChecked;
        public int enemyHitboxesSkipped;
        public int problemFindings;
        public List<BallisticFinding> findings = new List<BallisticFinding>();
    }

    [Serializable]
    public sealed class ScreenshotMeta
    {
        public string fileName = string.Empty;
        public string mapName = string.Empty;
        public string targetPath = string.Empty;
        public string category = string.Empty;
        public string colliderType = string.Empty;
        public string layerName = string.Empty;
        public float camX;
        public float camY;
        public float camZ;
        public float lookX;
        public float lookY;
        public float lookZ;
        public int solidRays;
        public int airRays;
        public float airHitRatio;
        public bool captured;
        public string note = string.Empty;
    }

    [Serializable]
    public sealed class ScreenshotTargetFile
    {
        public List<ScreenshotMeta> targets = new List<ScreenshotMeta>();
    }

    [Serializable]
    public sealed class BallisticAuditReport
    {
        public string runMode = string.Empty;
        public string capturedAtUtc = string.Empty;
        public string outputDir = string.Empty;
        public int movementOnlyLayerIndex = -1;
        public bool movementOnlyLayerExists;
        public int ballisticMask;
        public int totalFindings;
        public int totalAirWalls;
        public int totalOverhangs;
        public int totalXRays;
        public int totalFenceHedgeBlocked;
        public int totalTreeMismatches;
        public int totalWindowDoorBlocked;
        public int totalGameplayAirTraps;
        public List<CategoryCount> globalCategories = new List<CategoryCount>();
        public List<MapReport> maps = new List<MapReport>();
        public RuntimePrefabsReport runtimePrefabs = new RuntimePrefabsReport();
        public List<FbxProblemClassSummary> fbxProblemClasses = new List<FbxProblemClassSummary>();
        public List<ScreenshotMeta> screenshots = new List<ScreenshotMeta>();
    }

    [Serializable]
    public sealed class VisualCategorySnapshot
    {
        public string category = string.Empty;
        public int count;
        public double sumScaleX;
        public double sumScaleY;
        public double sumScaleZ;
        public double sumSizeX;
        public double sumSizeY;
        public double sumSizeZ;
        public string scaleHash = string.Empty;
        public string boundsHash = string.Empty;
    }

    [Serializable]
    public sealed class VisualEntry
    {
        public string path = string.Empty;
        public string cat = string.Empty;
        public float sx;
        public float sy;
        public float sz;
        public float bx;
        public float by;
        public float bz;
        public float cx;
        public float cy;
        public float cz;
    }

    [Serializable]
    public sealed class MapVisualSnapshot
    {
        public string mapName = string.Empty;
        public int allRenderersCount;
        public double sumScaleX;
        public double sumScaleY;
        public double sumScaleZ;
        public double sumSizeX;
        public double sumSizeY;
        public double sumSizeZ;
        public string allRenderersScaleHash = string.Empty;
        public string allRenderersBoundsHash = string.Empty;
        public int entriesStored;
        public List<VisualCategorySnapshot> categories = new List<VisualCategorySnapshot>();
        public List<VisualEntry> entries = new List<VisualEntry>();
    }

    [Serializable]
    public sealed class VisualBoundsSnapshotFile
    {
        public string runMode = string.Empty;
        public string capturedAtUtc = string.Empty;
        public List<MapVisualSnapshot> maps = new List<MapVisualSnapshot>();
    }

    public sealed class VisualEntryDelta
    {
        public string path = string.Empty;
        public string status = string.Empty;
        public double scaleDelta;
        public double sizeDelta;
    }

    public sealed class VisualMapDiff
    {
        public string mapName = string.Empty;
        public bool foundInBaseline;
        public int baselineCount;
        public int afterFixCount;
        public int countDelta;
        public bool scaleHashMatch;
        public bool boundsHashMatch;
        public double sumScaleDeltaX;
        public double sumScaleDeltaY;
        public double sumScaleDeltaZ;
        public double sumSizeDeltaX;
        public double sumSizeDeltaY;
        public double sumSizeDeltaZ;
        public double maxScaleDelta;
        public double maxSizeDelta;
        public int entriesCompared;
        public int entriesChanged;
        public int entriesMissing;
        public int entriesAdded;
        public bool invariant;
        public List<VisualEntryDelta> topDeltas = new List<VisualEntryDelta>();
    }

    public sealed class VisualBoundsDiffReport
    {
        public string baselinePath = string.Empty;
        public string afterFixPath = string.Empty;
        public bool visualSizeInvariant;
        public bool allScaleHashesMatch;
        public bool allBoundsHashesMatch;
        public double maxScaleDelta;
        public double maxSizeDelta;
        public int mapsCompared;
        public int mapsMissingInBaseline;
        public List<VisualMapDiff> maps = new List<VisualMapDiff>();
    }

    // =========================================================================
    // INTERNAL AGGREGATOR & RAY STRUCTURES
    // =========================================================================

    private sealed class FbxAgg
    {
        public string AssetKey;
        public string Category;
        public int InstanceCount;
        public int ProblemInstanceCount;
        public int MeshTriangles;
        public int SubmeshCount;
        public readonly HashSet<string> MaterialNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly HashSet<string> ColliderTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public double AirHitRatioSum;
        public int AirHitRatioSamples;
        public float MaxAirHitRatio;
        public float MaxOverhangMeters;
        public readonly HashSet<string> MapsSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string SamplePath = string.Empty;
    }

    private struct RayMarker
    {
        public Vector3 Start;
        public Vector3 Hit;
        public bool IsAirHit;
    }

    private struct SilEvalResult
    {
        public int TotalHits;
        public int AirHits;
        public float AirHitRatio;
        public float MaxAirGap;
        public bool HasShotHeightAirHit;
        public float MaxOverhang;
        public List<RayMarker> Markers;
    }

    private sealed class MeshBvhNode
    {
        public Vector3 Min;
        public Vector3 Max;
        public int Left = -1;
        public int Right = -1;
        public int Start;
        public int Count;
    }

    private sealed class CachedMeshData
    {
        public Vector3[] Vertices;
        public Vector3[] LocalCornerSamples;
        public int TriangleCount;
        public int SubmeshCount;
        public Vector3[] TriA;
        public Vector3[] TriB;
        public Vector3[] TriC;
        public int[] TriSubmesh;
        public int[] TriOrder;
        public List<MeshBvhNode> Nodes;
        public bool Valid;
    }

    private sealed class SolidMeshBinding
    {
        public Transform Transform;
        public CachedMeshData MeshData;
        public bool[] SolidSubmeshMask;
        public bool[] BarkSubmeshMask;
        public Matrix4x4 WorldToLocal;
        public Matrix4x4 LocalToWorld;
    }

    private static readonly Dictionary<Mesh, CachedMeshData> MeshCache = new Dictionary<Mesh, CachedMeshData>();
    private static readonly Dictionary<string, MaterialInfo> MatInfoCache = new Dictionary<string, MaterialInfo>(StringComparer.Ordinal);
    private static readonly int[] BvhStack = new int[256];

    private struct MaterialInfo
    {
        public bool IsAlphaZero;
        public bool IsNonSolid;
        public bool IsBark;
    }

    // =========================================================================
    // MAIN EXECUTION PIPELINE
    // =========================================================================

    private static string RunInternal(string runMode, string outputDir, bool captureScreenshots, bool writeVisualBounds)
    {
        Directory.CreateDirectory(outputDir);
        MeshCache.Clear();
        MatInfoCache.Clear();

        int movLayer = LayerMask.NameToLayer("MovementOnly");
        int ballisticMask = movLayer >= 0 ? (Physics.DefaultRaycastLayers & ~(1 << movLayer)) : Physics.DefaultRaycastLayers;

        var report = new BallisticAuditReport
        {
            runMode = runMode,
            capturedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            outputDir = outputDir.Replace('\\', '/'),
            movementOnlyLayerIndex = movLayer,
            movementOnlyLayerExists = movLayer >= 0,
            ballisticMask = ballisticMask,
        };

        var visualFile = new VisualBoundsSnapshotFile
        {
            runMode = runMode,
            capturedAtUtc = report.capturedAtUtc,
        };

        var fbxAggs = new Dictionary<string, FbxAgg>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, ScreenshotMeta> savedTargets = captureScreenshots && string.Equals(runMode, "after_fix", StringComparison.OrdinalIgnoreCase)
            ? LoadSavedScreenshotTargets(Path.Combine(BaselineDir, "screenshot_targets.json"))
            : null;

        MapSpec[] specs = BuildSpecs();
        for (int i = 0; i < specs.Length; i++)
        {
            MapSpec spec = specs[i];
            if (!File.Exists(spec.ScenePath))
            {
                Debug.LogWarning($"[BallisticAudit] Missing scene: {spec.ScenePath}");
                continue;
            }

            Scene scene = EditorSceneManager.OpenScene(spec.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            if (writeVisualBounds)
            {
                visualFile.maps.Add(BuildVisualSnapshot(scene, spec.MapName));
            }

            MapReport mapRep = AuditScene(scene, spec, movLayer, ballisticMask, fbxAggs);
            report.maps.Add(mapRep);

            if (captureScreenshots)
            {
                CaptureMapDiagnosticShots(scene, spec, movLayer, ballisticMask, outputDir, savedTargets, report.screenshots);
            }
        }

        // Runtime prefabs under Resources/
        report.runtimePrefabs = AuditRuntimePrefabs(movLayer, fbxAggs);

        // Build global category summary & top-level counters
        BuildGlobalRollups(report, fbxAggs);

        string utf8NoBomReport = SerializeAuditReportJson(report);
        string reportPath = Path.Combine(outputDir, "ballistic_audit_report.json").Replace('\\', '/');
        File.WriteAllText(reportPath, utf8NoBomReport, new UTF8Encoding(false));

        if (writeVisualBounds)
        {
            string snapPath = Path.Combine(outputDir, "visual_bounds_snapshot.json").Replace('\\', '/');
            File.WriteAllText(snapPath, SerializeVisualSnapshotJson(visualFile), new UTF8Encoding(false));
        }

        VisualBoundsDiffReport visualDiff = null;
        if (writeVisualBounds && string.Equals(runMode, "after_fix", StringComparison.OrdinalIgnoreCase))
        {
            string baseSnapPath = Path.Combine(BaselineDir, "visual_bounds_snapshot.json").Replace('\\', '/');
            if (File.Exists(baseSnapPath))
            {
                string afterSnapPath = Path.Combine(outputDir, "visual_bounds_snapshot.json").Replace('\\', '/');
                visualDiff = ComputeVisualBoundsDiff(baseSnapPath, afterSnapPath, visualFile);
                string diffPath = Path.Combine(outputDir, "visual_bounds_diff.json").Replace('\\', '/');
                File.WriteAllText(diffPath, SerializeVisualBoundsDiffJson(visualDiff), new UTF8Encoding(false));
            }
        }

        if (captureScreenshots && string.Equals(runMode, "baseline", StringComparison.OrdinalIgnoreCase))
        {
            File.WriteAllText(Path.Combine(outputDir, "screenshot_targets.json"), SerializeScreenshotTargetsJson(report.screenshots), new UTF8Encoding(false));
        }

        MeshCache.Clear();
        MatInfoCache.Clear();

        string summary = FormatCompactSummary(report, visualDiff);
        Debug.Log("[ZSE BallisticAudit]\n" + summary);
        return summary;
    }

    // =========================================================================
    // SCENE AUDIT
    // =========================================================================

    private static MapReport AuditScene(
        Scene scene,
        MapSpec spec,
        int movLayer,
        int ballisticMask,
        Dictionary<string, FbxAgg> fbxAggs)
    {
        var mapRep = new MapReport
        {
            mapName = spec.MapName,
            scenePath = spec.ScenePath,
        };
        var catMap = InitCategoryMap();
        var colliders = new List<Collider>(8192);
        GetAllSceneObjects(scene, colliders);

        var treeRootsChecked = new HashSet<Transform>();
        var fenceRootsChecked = new HashSet<Transform>();

        for (int i = 0; i < colliders.Count; i++)
        {
            Collider col = colliders[i];
            if (col == null || !col.enabled || !col.gameObject.activeInHierarchy) continue;

            // PhysX inventory (count triggers separately, include active non-triggers)
            if (col.isTrigger)
            {
                mapRep.physx.triggerColliderCount++;
                continue;
            }

            if (col.gameObject.layer == movLayer && movLayer >= 0)
                mapRep.physx.movementOnlyColliderCount++;

            if (col is BoxCollider) mapRep.physx.boxColliderCount++;
            else if (col is CapsuleCollider) mapRep.physx.capsuleColliderCount++;
            else if (col is SphereCollider) mapRep.physx.sphereColliderCount++;
            else if (col is MeshCollider mc)
            {
                mapRep.physx.meshColliderCount++;
                if (mc.convex) mapRep.physx.meshColliderConvexCount++;
                else mapRep.physx.meshColliderConcaveCount++;
                if (mc.sharedMesh != null)
                {
                    CachedMeshData md = GetCachedMesh(mc.sharedMesh);
                    int tris = md.Valid ? md.TriangleCount : 0;
                    mapRep.physx.meshColliderTotalTriangles += tris;
                    if (tris > mapRep.physx.maxTrianglesOnSingleMeshCollider)
                    {
                        mapRep.physx.maxTrianglesOnSingleMeshCollider = tris;
                        mapRep.physx.maxMeshColliderPath = GetPath(mc.transform);
                    }
                }
            }

            if (col is TerrainCollider || col is CharacterController) continue;
            if (ShouldIgnoreCollider(col)) continue;

            string path = GetPath(col.transform);
            string category = ClassifyTransform(col.transform, col);
            string assetKey = ResolveAssetKey(col.gameObject);
            string colType = DescribeColliderType(col);
            bool onBallistic = (ballisticMask & (1 << col.gameObject.layer)) != 0;

            List<SolidMeshBinding> bindings = CollectSolidBindingsForCollider(col, category == "RailingsAndGameplayColliders");

            // Track FBX class aggregate for every non-Other active collider
            FbxAgg agg = GetOrCreateFbxAgg(fbxAggs, assetKey, category, colType, spec.MapName, path, bindings);

            // Tree trunk audit (handled once per tree root + capsule checks)
            if (category == "Trees")
            {
                Transform treeRoot = FindCategoryRoot(col.transform, "Trees");
                if (treeRoot != null && treeRootsChecked.Add(treeRoot))
                {
                    AuditTree(treeRoot, spec.MapName, ballisticMask, mapRep, catMap, fbxAggs);
                }
                continue;
            }

            // Fence / Hedge transparency + movement block check
            if (category == "FencesAndHedges")
            {
                Transform fRoot = FindCategoryRoot(col.transform, "FencesAndHedges");
                if (fRoot != null && fenceRootsChecked.Add(fRoot))
                {
                    AuditFenceOrHedge(fRoot, spec.MapName, ballisticMask, mapRep, catMap, agg);
                }
                continue;
            }

            // Gameplay whitelisted colliders (StairRamp, BridgeRail, Waterway, Boxcar, Helipad, PipeLeg, etc.)
            if (category == "RailingsAndGameplayColliders")
            {
                mapRep.gameplayCollidersChecked++;
                if (onBallistic && col.gameObject.name.StartsWith("StairRampCollider_", StringComparison.Ordinal))
                {
                    string suffix = col.gameObject.name.Substring("StairRampCollider_".Length);
                    Transform stairTf = col.transform.parent != null ? col.transform.parent.Find("Stair_" + suffix) : null;
                    List<SolidMeshBinding> stairBindings = stairTf != null
                        ? CollectAllSubtreeBindings(stairTf, excludeLod1Plus: true)
                        : new List<SolidMeshBinding>();
                    if (stairBindings.Count == 0)
                    {
                        mapRep.gameplayAirTraps++;
                        agg.ProblemInstanceCount++;
                        RecordFinding(mapRep, catMap, spec.MapName, "GameplayAirTrap", category, assetKey, path, colType,
                            LayerMask.LayerToName(col.gameObject.layer), col.bounds.center, 0, 0, 1.0f,
                            col.bounds.extents.magnitude, 0f, $"StairRampCollider_{suffix} has no sibling solid mesh Stair_{suffix}.");
                    }
                    else
                    {
                        Bounds stairBounds = ComputeVisualBounds(stairBindings, col.bounds);
                        float topFloat = col.bounds.max.y - stairBounds.max.y;
                        if (topFloat > 0.06f)
                        {
                            mapRep.gameplayAirTraps++;
                            agg.ProblemInstanceCount++;
                            RecordFinding(mapRep, catMap, spec.MapName, "GameplayAirTrap", category, assetKey, path, colType,
                                LayerMask.LayerToName(col.gameObject.layer), col.bounds.center, 1, 1, 1.0f,
                                topFloat, topFloat, $"StairRampCollider_{suffix} top ({col.bounds.max.y:F2}m) floats {topFloat:F3}m above Stair_{suffix} ({stairBounds.max.y:F2}m).");
                        }
                    }
                    continue;
                }

                if (onBallistic && (col is BoxCollider || col is CapsuleCollider || col is SphereCollider))
                {
                    if (bindings.Count == 0)
                    {
                        mapRep.gameplayAirTraps++;
                        agg.ProblemInstanceCount++;
                        RecordFinding(mapRep, catMap, spec.MapName, "GameplayAirTrap", category, assetKey, path, colType,
                            LayerMask.LayerToName(col.gameObject.layer), col.bounds.center, 0, 0, 1.0f,
                            col.bounds.extents.magnitude, 0f, "Whitelisted gameplay collider has no visible solid mesh on ballisticMask.");
                        continue;
                    }

                    SilEvalResult gRes = EvaluateColliderSilhouette(col, bindings, recordMarkers: false, isVehicle: false);
                    UpdateAggWithEval(agg, gRes);
                    bool isAirTrap = (gRes.TotalHits > 0 && gRes.AirHits >= MinAirHitsToFlag && gRes.AirHitRatio > AirHitRatioThreshold)
                        || gRes.MaxOverhang > TightOverhangToleranceMeters;
                    if (isAirTrap)
                    {
                        mapRep.gameplayAirTraps++;
                        agg.ProblemInstanceCount++;
                        RecordFinding(mapRep, catMap, spec.MapName, "GameplayAirTrap", category, assetKey, path, colType,
                            LayerMask.LayerToName(col.gameObject.layer), col.bounds.center, gRes.TotalHits, gRes.AirHits,
                            gRes.AirHitRatio, gRes.MaxAirGap, gRes.MaxOverhang,
                            $"airHits={gRes.AirHits}/{gRes.TotalHits} ({gRes.AirHitRatio * 100f:F0}%) maxGap={gRes.MaxAirGap:F2}m overhang={gRes.MaxOverhang:F2}m");
                    }
                }
                continue;
            }

            // Skip generic primitive silhouette test on MovementOnly layer (already excluded from ballistics)
            if (!onBallistic) continue;

            // Only silhouette-test Box/Capsule/Sphere against solid visible meshes
            if (col is BoxCollider || col is CapsuleCollider || col is SphereCollider)
            {
                if (bindings.Count == 0)
                {
                    // Skip invisible road/wall support slabs already excluded by token list
                    if (category == "OtherStructure") continue;
                    mapRep.airWallFindings++;
                    agg.ProblemInstanceCount++;
                    RecordFinding(mapRep, catMap, spec.MapName, "ShootingAlphaWall_NoMesh", category, assetKey, path, colType,
                        LayerMask.LayerToName(col.gameObject.layer), col.bounds.center, 0, 1, 1.0f,
                        col.bounds.extents.magnitude, 0f, "Ballistic primitive collider without visible solid mesh.");
                    continue;
                }

                bool isVeh = category == "Vehicles";
                SilEvalResult eval = EvaluateColliderSilhouette(col, bindings, recordMarkers: false, isVehicle: isVeh);
                UpdateAggWithEval(agg, eval);

                bool airFail = (eval.AirHits >= MinAirHitsToFlag && eval.AirHitRatio > AirHitRatioThreshold)
                    || (isVeh && eval.HasShotHeightAirHit);
                bool overhangFail = eval.MaxOverhang > TightOverhangToleranceMeters;

                if (airFail)
                {
                    mapRep.airWallFindings++;
                    agg.ProblemInstanceCount++;
                    RecordFinding(mapRep, catMap, spec.MapName, "ShootingAlphaWall", category, assetKey, path, colType,
                        LayerMask.LayerToName(col.gameObject.layer), col.bounds.center, eval.TotalHits, eval.AirHits,
                        eval.AirHitRatio, eval.MaxAirGap, eval.MaxOverhang,
                        $"airHits={eval.AirHits}/{eval.TotalHits} ({eval.AirHitRatio * 100f:F0}%) maxGap={eval.MaxAirGap:F2}m overhang={eval.MaxOverhang:F2}m shotHeightAir={eval.HasShotHeightAirHit}");
                }
                else if (overhangFail)
                {
                    mapRep.overhangFindings++;
                    agg.ProblemInstanceCount++;
                    RecordFinding(mapRep, catMap, spec.MapName, "TightBoundsOverhang", category, assetKey, path, colType,
                        LayerMask.LayerToName(col.gameObject.layer), col.bounds.center, eval.TotalHits, eval.AirHits,
                        eval.AirHitRatio, eval.MaxAirGap, eval.MaxOverhang,
                        $"overhang={eval.MaxOverhang:F3}m (>0.06m) airHits={eval.AirHits}/{eval.TotalHits} ({eval.AirHitRatio * 100f:F0}%)");
                }
            }
        }

        // Solid coverage / 0-X-Ray check across visible key solid renderers
        AuditXRayCoverage(scene, spec.MapName, ballisticMask, mapRep, catMap, fbxAggs);

        // Building JSON windows & doors ballistic pass + solid exterior wall X-Ray check
        if (spec.IsRaidMap && !string.IsNullOrEmpty(spec.SectorId))
        {
            AuditWindowsAndDoorsFromJson(scene, spec, ballisticMask, mapRep, catMap, fbxAggs);
        }

        mapRep.categories = BuildSortedCategories(catMap);
        return mapRep;
    }

    private static void AuditTree(
        Transform treeRoot,
        string mapName,
        int ballisticMask,
        MapReport mapRep,
        Dictionary<string, CategoryCount> catMap,
        Dictionary<string, FbxAgg> fbxAggs)
    {
        mapRep.treesChecked++;
        string path = GetPath(treeRoot);
        string assetKey = ResolveAssetKey(treeRoot.gameObject);
        List<SolidMeshBinding> bindings = CollectAllSubtreeBindings(treeRoot, excludeLod1Plus: true);
        // Prefer explicit LOD0 bindings if present (matches WorldCompilerEditor.GetTreeBarkVerticesLocal).
        var lod0Bindings = new List<SolidMeshBinding>(bindings.Count);
        for (int b = 0; b < bindings.Count; b++)
        {
            if (bindings[b].Transform != null && bindings[b].Transform.name.IndexOf("_LOD0", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                lod0Bindings.Add(bindings[b]);
            }
        }
        List<SolidMeshBinding> barkBindings = lod0Bindings.Count > 0 ? lod0Bindings : bindings;
        FbxAgg agg = GetOrCreateFbxAgg(fbxAggs, assetKey, "Trees", "CapsuleCollider", mapName, path, bindings);

        // Deduplicate unique bark vertices per SolidMeshBinding (matches WorldCompilerEditor.GetTreeBarkVerticesLocal
        // and MapBallisticColliderAndAlphaWallAuditTests so triangle-valence multiplicity never skews centroid/p85).
        float minY = float.MaxValue;
        var barkPts = new List<Vector3>(128);
        var uniqueBarkPerBinding = new List<List<Vector3>>(barkBindings.Count);
        for (int b = 0; b < barkBindings.Count; b++)
        {
            SolidMeshBinding bd = barkBindings[b];
            var bindingVerts = new List<Vector3>(64);
            uniqueBarkPerBinding.Add(bindingVerts);
            if (!bd.MeshData.Valid) continue;
            bool hasBark = false;
            for (int s = 0; s < bd.BarkSubmeshMask.Length; s++) if (bd.BarkSubmeshMask[s]) { hasBark = true; break; }
            if (!hasBark) continue;

            MeshFilter mf = bd.Transform != null ? bd.Transform.GetComponent<MeshFilter>() : null;
            Mesh mesh = mf != null ? mf.sharedMesh : null;
            if (mesh != null && bd.MeshData.Vertices != null && bd.MeshData.Vertices.Length > 0)
            {
                Vector3[] verts = bd.MeshData.Vertices;
                var visited = new bool[verts.Length];
                for (int sm = 0; sm < mesh.subMeshCount && sm < bd.BarkSubmeshMask.Length; sm++)
                {
                    if (!bd.BarkSubmeshMask[sm] || mesh.GetTopology(sm) != MeshTopology.Triangles) continue;
                    int[] idx = mesh.GetTriangles(sm);
                    for (int k = 0; k < idx.Length; k++)
                    {
                        int vi = idx[k];
                        if ((uint)vi >= (uint)verts.Length || visited[vi]) continue;
                        visited[vi] = true;
                        Vector3 wp = bd.LocalToWorld.MultiplyPoint3x4(verts[vi]);
                        if (wp.y < minY) minY = wp.y;
                        bindingVerts.Add(wp);
                    }
                }
            }
            else
            {
                var seen = new HashSet<(int, int, int)>();
                for (int t = 0; t < bd.MeshData.TriangleCount; t++)
                {
                    int sm = bd.MeshData.TriSubmesh[t];
                    if (sm >= bd.BarkSubmeshMask.Length || !bd.BarkSubmeshMask[sm]) continue;
                    Vector3[] tri = { bd.MeshData.TriA[t], bd.MeshData.TriB[t], bd.MeshData.TriC[t] };
                    for (int c = 0; c < 3; c++)
                    {
                        Vector3 lv = tri[c];
                        if (!seen.Add((Mathf.RoundToInt(lv.x * 10000f), Mathf.RoundToInt(lv.y * 10000f), Mathf.RoundToInt(lv.z * 10000f))))
                            continue;
                        Vector3 wp = bd.LocalToWorld.MultiplyPoint3x4(lv);
                        if (wp.y < minY) minY = wp.y;
                        bindingVerts.Add(wp);
                    }
                }
            }
        }
        if (minY == float.MaxValue) minY = treeRoot.position.y;

        for (int b = 0; b < uniqueBarkPerBinding.Count; b++)
        {
            List<Vector3> bindingVerts = uniqueBarkPerBinding[b];
            for (int vi = 0; vi < bindingVerts.Count; vi++)
            {
                Vector3 wp = bindingVerts[vi];
                if (wp.y >= minY + 0.25f && wp.y <= minY + 2.60f) barkPts.Add(wp);
            }
        }

        if (barkPts.Count < 4) return;
        float cx = 0f, cz = 0f;
        for (int i = 0; i < barkPts.Count; i++) { cx += barkPts[i].x; cz += barkPts[i].z; }
        cx /= barkPts.Count;
        cz /= barkPts.Count;

        var radii = new List<float>(barkPts.Count);
        for (int i = 0; i < barkPts.Count; i++)
        {
            float dx = barkPts[i].x - cx;
            float dz = barkPts[i].z - cz;
            radii.Add(Mathf.Sqrt(dx * dx + dz * dz));
        }
        radii.Sort();
        float trunkRadius = radii[Mathf.Clamp((int)(radii.Count * 0.85f), 0, radii.Count - 1)];

        Collider[] cols = treeRoot.GetComponentsInChildren<Collider>(false);
        for (int i = 0; i < cols.Length; i++)
        {
            Collider col = cols[i];
            if (col == null || !col.enabled || col.isTrigger) continue;
            bool onBal = (ballisticMask & (1 << col.gameObject.layer)) != 0;
            if (!onBal) continue;

            if (col is CapsuleCollider cap)
            {
                Vector3 sc = cap.transform.lossyScale;
                float worldR = cap.radius * Mathf.Max(Mathf.Abs(sc.x), Mathf.Abs(sc.z));
                Vector3 wc = cap.transform.TransformPoint(cap.center);
                float overhang = worldR - trunkRadius;
                float offsetXz = Mathf.Sqrt((wc.x - cx) * (wc.x - cx) + (wc.z - cz) * (wc.z - cz));
                if (Mathf.Abs(overhang) > agg.MaxOverhangMeters) agg.MaxOverhangMeters = Mathf.Abs(overhang);
                if (Mathf.Abs(overhang) > TreeRadiusToleranceMeters || offsetXz > TreeCenterToleranceMeters)
                {
                    mapRep.treesMismatch++;
                    agg.ProblemInstanceCount++;
                    RecordFinding(mapRep, catMap, mapName, "TreeTrunkCapsuleMismatch", "Trees", assetKey, GetPath(cap.transform),
                        "CapsuleCollider", LayerMask.LayerToName(cap.gameObject.layer), wc, 0, 0,
                        overhang > 0f ? Mathf.Clamp01(overhang / Mathf.Max(0.05f, worldR)) : 0f,
                        Mathf.Max(0f, overhang), Mathf.Max(Mathf.Abs(overhang), offsetXz),
                        $"capsuleR={worldR:F3}m vs barkR(p85)={trunkRadius:F3}m (diff={overhang:+0.000;-0.000}m), centerOffsetXZ={offsetXz:F3}m");
                }
            }
            else if (col is BoxCollider || col is SphereCollider)
            {
                if (col.bounds.center.y > minY + 2.5f)
                {
                    mapRep.treesCanopySolid++;
                    agg.ProblemInstanceCount++;
                    RecordFinding(mapRep, catMap, mapName, "TreeCanopySolidCollider", "Trees", assetKey, GetPath(col.transform),
                        DescribeColliderType(col), LayerMask.LayerToName(col.gameObject.layer), col.bounds.center, 0, 1, 1.0f,
                        col.bounds.extents.magnitude, 0f, "Solid ballistic collider on tree canopy/foliage.");
                }
            }
        }
    }

    private static void AuditFenceOrHedge(
        Transform root,
        string mapName,
        int ballisticMask,
        MapReport mapRep,
        Dictionary<string, CategoryCount> catMap,
        FbxAgg agg)
    {
        mapRep.fenceHedgeChecked++;
        Collider[] cols = root.GetComponentsInChildren<Collider>(false);
        bool hasAnyCollider = false;
        Bounds combined = default;
        Collider mainCol = null;
        for (int i = 0; i < cols.Length; i++)
        {
            Collider c = cols[i];
            if (c == null || !c.enabled || c.isTrigger) continue;
            if (!hasAnyCollider) { combined = c.bounds; hasAnyCollider = true; mainCol = c; }
            else combined.Encapsulate(c.bounds);
        }
        if (!hasAnyCollider || mainCol == null) return;

        string rootSig = BuildAncestorSignature(root);
        if (ContainsAnyIgnoreCase(rootSig, OpaqueSolidFenceWallTokens))
        {
            AuditOpaqueSolidFenceWall(root, rootSig, combined, mainCol, mapName, ballisticMask, mapRep, catMap, agg);
            return;
        }

        // Shoot perpendicular across the fence/hedge at heights 0.80m and 1.40m across [-0.8, 0, +0.8]
        Vector3 right = root.right; right.y = 0f; if (right.sqrMagnitude < 1e-4f) right = Vector3.right; right.Normalize();
        Vector3 fwd = root.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
        float spanR = Mathf.Abs(Vector3.Dot(combined.size, right));
        float spanF = Mathf.Abs(Vector3.Dot(combined.size, fwd));
        Vector3 longDir = spanR >= spanF ? right : fwd;
        Vector3 crossDir = spanR >= spanF ? fwd : right;
        float halfSpan = Mathf.Min(Mathf.Max(spanR, spanF) * 0.35f, 0.8f);
        float halfDepth = Mathf.Max(0.8f, Mathf.Min(spanR, spanF) * 0.5f + 0.55f);

        float[] lateral = { -halfSpan, 0f, halfSpan };
        float[] heights = { 0.80f, 1.40f };
        int totalRays = 0;
        int blockedRays = 0;
        string blockingPath = string.Empty;
        string blockingLayer = string.Empty;
        for (int hi = 0; hi < heights.Length; hi++)
        {
            float y = combined.min.y + heights[hi];
            if (y > combined.max.y - 0.12f) continue;
            for (int li = 0; li < lateral.Length; li++)
            {
                Vector3 center = new Vector3(combined.center.x, y, combined.center.z) + longDir * lateral[li];
                Vector3 origin = center - crossDir * halfDepth;
                totalRays++;
                if (Physics.Raycast(origin, crossDir, out RaycastHit hit, halfDepth * 2f, ballisticMask, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.transform == root || hit.collider.transform.IsChildOf(root))
                    {
                        blockedRays++;
                        if (string.IsNullOrEmpty(blockingPath))
                        {
                            blockingPath = GetPath(hit.collider.transform);
                            blockingLayer = LayerMask.LayerToName(hit.collider.gameObject.layer);
                        }
                    }
                }
            }
        }

        // Check movement blocking with player capsule on DefaultRaycastLayers
        bool isOpenGate = rootSig.IndexOf("Open_4m", StringComparison.OrdinalIgnoreCase) >= 0
            && rootSig.IndexOf("GardenGate", StringComparison.OrdinalIgnoreCase) >= 0;
        Vector3[] movOffsets = isOpenGate
            ? new[] { Vector3.zero, longDir * (Mathf.Max(spanR, spanF) * 0.36f), -longDir * (Mathf.Max(spanR, spanF) * 0.36f) }
            : new[] { Vector3.zero };
        bool movementBlocked = false;
        for (int mi = 0; mi < movOffsets.Length && !movementBlocked; mi++)
        {
            Vector3 capP0 = new Vector3(combined.center.x, combined.min.y + 0.45f, combined.center.z) + movOffsets[mi];
            Vector3 capP1 = capP0 + Vector3.up * Mathf.Max(0.2f, PlayerCapsuleHeight - 2f * PlayerCapsuleRadius);
            Collider[] overlaps = Physics.OverlapCapsule(capP0, capP1, PlayerCapsuleRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlaps.Length; i++)
            {
                if (overlaps[i] != null && (overlaps[i].transform == root || overlaps[i].transform.IsChildOf(root)))
                {
                    movementBlocked = true;
                    break;
                }
            }
        }
        if (!movementBlocked) mapRep.fenceHedgeMovementOpen++;

        float ratio = totalRays > 0 ? (float)blockedRays / totalRays : 0f;
        UpdateAggRatioOnly(agg, ratio);
        if (blockedRays >= 2 && ratio >= 0.34f)
        {
            mapRep.fenceHedgeBallisticBlocked++;
            agg.ProblemInstanceCount++;
            RecordFinding(mapRep, catMap, mapName, "FenceHedgeBallisticWall", "FencesAndHedges",
                ResolveAssetKey(root.gameObject), string.IsNullOrEmpty(blockingPath) ? GetPath(root) : blockingPath,
                DescribeColliderType(mainCol), string.IsNullOrEmpty(blockingLayer) ? LayerMask.LayerToName(mainCol.gameObject.layer) : blockingLayer,
                combined.center, totalRays, blockedRays, ratio, 0f, 0f,
                $"Ballistic rays blocked={blockedRays}/{totalRays} ({ratio * 100f:F0}%), movementBlocked={movementBlocked}");
        }
    }

    private static void AuditOpaqueSolidFenceWall(
        Transform root,
        string rootSig,
        Bounds combined,
        Collider mainCol,
        string mapName,
        int ballisticMask,
        MapReport mapRep,
        Dictionary<string, CategoryCount> catMap,
        FbxAgg agg)
    {
        bool isMetalWall = rootSig.IndexOf("Prop_Fence_MetalWall", StringComparison.OrdinalIgnoreCase) >= 0;
        bool isGardenLow = rootSig.IndexOf("Prop_Wall_GardenLow", StringComparison.OrdinalIgnoreCase) >= 0;
        if (!isMetalWall && !isGardenLow)
        {
            return;
        }

        // Use root.forward directly as wall normal so 45-degree rotated walls are never probed lengthwise via AABB projection.
        Vector3 crossDir = root.forward; crossDir.y = 0f; if (crossDir.sqrMagnitude < 1e-4f) crossDir = Vector3.forward; crossDir.Normalize();
        float halfDepth = 1.20f;

        Bounds visBounds = combined;
        MeshRenderer[] mrs = root.GetComponentsInChildren<MeshRenderer>(false);
        bool hasVis = false;
        for (int i = 0; i < mrs.Length; i++)
        {
            if (mrs[i] == null || !mrs[i].enabled) continue;
            if (!hasVis) { visBounds = mrs[i].bounds; hasVis = true; }
            else visBounds.Encapsulate(mrs[i].bounds);
        }

        // Use root-local heights so buried foundations (e.g. -0.55m on MetalWall) never shift probe height into the wall body.
        // GardenLow over-top uses 1.10m (16cm above the 0.94m wall crown, centered between the 1.20m end pillars at ±1.92m).
        float localSolidH = isMetalWall ? 1.20f : 0.50f;
        float localOverH = isMetalWall ? 2.82f : 1.10f;
        float rootBaseY = root.TransformPoint(Vector3.zero).y;
        float solidY = root.TransformPoint(new Vector3(0f, localSolidH, 0f)).y;
        Vector3 solidCenter = new Vector3(visBounds.center.x, solidY, visBounds.center.z);
        bool stopped = false;
        RaycastHit[] solidHits = Physics.RaycastAll(solidCenter - crossDir * halfDepth, crossDir, halfDepth * 2f, ballisticMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < solidHits.Length; i++)
        {
            Collider c = solidHits[i].collider;
            if (c != null && !c.isTrigger && (c.transform == root || c.transform.IsChildOf(root)))
            {
                stopped = true;
                break;
            }
        }

        if (!stopped)
        {
            mapRep.xrayFindings++;
            agg.ProblemInstanceCount++;
            RecordFinding(mapRep, catMap, mapName, "SolidFenceXRay", "FencesAndHedges",
                ResolveAssetKey(root.gameObject), GetPath(root), DescribeColliderType(mainCol),
                LayerMask.LayerToName(mainCol.gameObject.layer), solidCenter, 1, 1, 1.0f, 0f, 0f,
                $"Opaque wall did not stop ballistic ray @ localY={localSolidH:F2}m (worldY={solidY:F2}m, 0-X-Ray violation).");
        }

        float overY = root.TransformPoint(new Vector3(0f, localOverH, 0f)).y;
        Vector3 overCenter = new Vector3(visBounds.center.x, overY, visBounds.center.z);
        RaycastHit[] overHits = Physics.RaycastAll(overCenter - crossDir * halfDepth, crossDir, halfDepth * 2f, ballisticMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < overHits.Length; i++)
        {
            Collider c = overHits[i].collider;
            if (c != null && !c.isTrigger && (c.transform == root || c.transform.IsChildOf(root)))
            {
                mapRep.airWallFindings++;
                agg.ProblemInstanceCount++;
                RecordFinding(mapRep, catMap, mapName, "MetalWallOverTopBlocked", "FencesAndHedges",
                    ResolveAssetKey(root.gameObject), GetPath(c.transform), DescribeColliderType(c),
                    LayerMask.LayerToName(c.gameObject.layer), overHits[i].point, 1, 1, 1.0f, 0f, 0f,
                    $"Shot over solid wall top @ localY={localOverH:F2}m (worldY={overY:F2}m, rootY={rootBaseY:F2}m) unexpectedly blocked (collider maxY={c.bounds.max.y:F2}m).");
                break;
            }
        }
    }

    private static void AuditXRayCoverage(
        Scene scene,
        string mapName,
        int ballisticMask,
        MapReport mapRep,
        Dictionary<string, CategoryCount> catMap,
        Dictionary<string, FbxAgg> fbxAggs)
    {
        var rends = new List<MeshRenderer>(8192);
        GetAllSceneObjects(scene, rends);
        var checkedRoots = new HashSet<Transform>();
        int totalLegacyDoorLeaves = 0;
        int coveredLegacyDoorLeaves = 0;
        int totalPoiDoorLeaves = 0;
        int coveredPoiDoorLeaves = 0;

        for (int i = 0; i < rends.Count; i++)
        {
            MeshRenderer mr = rends[i];
            if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
            if (IsLowLodSibling(mr.transform)) continue;
            if (!mr.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
            string mrPath = GetPath(mr.transform);
            if (IsSkippedForXRay(mapName, mr.transform, mrPath, mr)) continue;

            // Stair_* (Mod_Stair_Flight_6m): solid flight slab is covered by sibling Layer-0 StairRampCollider_<id>;
            // thin stair handrails remain open for realistic shooting over railings.
            if (HasSiblingBallisticStairRampCollider(mr.transform, ballisticMask))
            {
                continue;
            }

            bool isLegacyDoorLeaf = mr.name.StartsWith("DoorLeaf_", StringComparison.Ordinal);
            bool isOpaquePoiLeaf = (string.Equals(mr.name, "Door_Leaf_L", StringComparison.Ordinal) || string.Equals(mr.name, "Door_Leaf_R", StringComparison.Ordinal)
                || mrPath.IndexOf("/Door_Leaf_L", StringComparison.Ordinal) >= 0 || mrPath.IndexOf("/Door_Leaf_R", StringComparison.Ordinal) >= 0)
                && IsOpaquePoiDoorPath(mrPath);

            // Fast-path: identical (or normalized-equivalent) non-trigger concave MeshCollider on a ballistic layer guarantees 0-X-Ray geometrically.
            bool hasMatchingDefaultMc = false;
            if (mr.TryGetComponent(out MeshCollider ownMc)
                && ownMc.enabled && !ownMc.isTrigger && !ownMc.convex
                && ownMc.sharedMesh != null
                && (ballisticMask & (1 << ownMc.gameObject.layer)) != 0
                && IsEquivalentMesh(ownMc.sharedMesh, mf.sharedMesh))
            {
                hasMatchingDefaultMc = true;
            }

            if (isLegacyDoorLeaf)
            {
                totalLegacyDoorLeaves++;
                if (hasMatchingDefaultMc)
                {
                    coveredLegacyDoorLeaves++;
                }
                continue;
            }

            if (isOpaquePoiLeaf)
            {
                totalPoiDoorLeaves++;
                if (hasMatchingDefaultMc)
                {
                    coveredPoiDoorLeaves++;
                }
                continue;
            }

            if (hasMatchingDefaultMc)
            {
                continue;
            }

            string cat = ClassifyTransform(mr.transform, null);
            bool isSolidFenceWall = ContainsAnyIgnoreCase(mrPath, SolidWallOnlyNoXRayTokens);

            if (!isSolidFenceWall)
            {
                if (cat == "Trees" || cat == "FencesAndHedges" || cat == "OtherStructure") continue;
                if (cat == "StreetAndIndustrialProps" && mr.bounds.size.magnitude < 0.45f) continue;
                if (mr.bounds.size.magnitude < 0.35f) continue;
            }

            // Check representative solid triangles per object root (avoid checking 20 tiny sub-parts on one car)
            Transform checkKey = FindCategoryRoot(mr.transform, cat) ?? mr.transform;
            if (!checkedRoots.Add(checkKey)) continue;

            // Sample solid visible centroid from first solid mesh binding on this renderer
            SolidMeshBinding bd = TryBuildBinding(mr, mf);
            if (bd == null || !bd.MeshData.Valid) continue;

            bool isSolidMesh = false;
            for (int s = 0; s < bd.SolidSubmeshMask.Length; s++) if (bd.SolidSubmeshMask[s]) { isSolidMesh = true; break; }
            if (!isSolidMesh) continue;

            Bounds wb = mr.bounds;
            Vector3 target = wb.center;
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
            int sampled = 0;
            int missed = 0;
            float maxDist = wb.extents.magnitude + 0.8f;

            for (int di = 0; di < dirs.Length; di++)
            {
                Vector3 d = dirs[di];
                Vector3 start = target - d * maxDist;
                if (!RaycastSolidBinding(bd, start, d, maxDist * 2f, out float meshHitDist)) continue;
                sampled++;
                Vector3 meshPt = start + d * meshHitDist;
                Vector3 rayStart = meshPt - d * 0.35f;
                if (Physics.Raycast(rayStart, d, out RaycastHit pHit, 0.35f + XRayToleranceMeters + 0.15f, ballisticMask, QueryTriggerInteraction.Ignore))
                {
                    if (pHit.distance <= 0.35f + XRayToleranceMeters) continue;
                }
                missed++;
            }

            if (sampled > 0 && missed == sampled)
            {
                mapRep.xrayFindings++;
                string assetKey = ResolveAssetKey(mr.gameObject);
                FbxAgg agg = GetOrCreateFbxAgg(fbxAggs, assetKey, cat, "None/Missing", mapName, GetPath(mr.transform), new List<SolidMeshBinding> { bd });
                agg.ProblemInstanceCount++;
                RecordFinding(mapRep, catMap, mapName, "XRay_UncoveredSolidMesh", cat, assetKey, GetPath(mr.transform),
                    "None", LayerMask.LayerToName(mr.gameObject.layer), target, sampled, missed, 1.0f, 0f, 0f,
                    $"0/{sampled} ballistic rays stopped within {XRayToleranceMeters:F2}m of solid visible mesh.");
            }
        }

        if (totalLegacyDoorLeaves > 0 && coveredLegacyDoorLeaves * 10 < totalLegacyDoorLeaves * 9)
        {
            mapRep.xrayFindings++;
            RecordFinding(mapRep, catMap, mapName, "XRay_UncoveredSolidMesh", "WindowsAndDoors",
                "DoorLeaf", mapName, "None", "Default", Vector3.zero, totalLegacyDoorLeaves,
                totalLegacyDoorLeaves - coveredLegacyDoorLeaves,
                (float)(totalLegacyDoorLeaves - coveredLegacyDoorLeaves) / totalLegacyDoorLeaves, 0f, 0f,
                $"Only {coveredLegacyDoorLeaves}/{totalLegacyDoorLeaves} ({coveredLegacyDoorLeaves * 100f / totalLegacyDoorLeaves:F1}%) residential DoorLeaf_* have a ballistic collider (min 90%).");
        }

        if (totalPoiDoorLeaves > 0 && coveredPoiDoorLeaves * 20 < totalPoiDoorLeaves * 17)
        {
            mapRep.xrayFindings++;
            RecordFinding(mapRep, catMap, mapName, "XRay_UncoveredSolidMesh", "WindowsAndDoors",
                "PoiDoor_Leaf", mapName, "None", "Default", Vector3.zero, totalPoiDoorLeaves,
                totalPoiDoorLeaves - coveredPoiDoorLeaves,
                (float)(totalPoiDoorLeaves - coveredPoiDoorLeaves) / totalPoiDoorLeaves, 0f, 0f,
                $"Only {coveredPoiDoorLeaves}/{totalPoiDoorLeaves} ({coveredPoiDoorLeaves * 100f / totalPoiDoorLeaves:F1}%) opaque PoiDoor_* leaves have a ballistic collider (min 85%).");
        }
    }

    private static bool HasSiblingBallisticStairRampCollider(Transform t, int ballisticMask)
    {
        for (Transform cur = t; cur != null; cur = cur.parent)
        {
            if (cur.name.StartsWith("Stair_", StringComparison.Ordinal))
            {
                string suffix = cur.name.Substring("Stair_".Length);
                Transform rampTf = cur.parent != null ? cur.parent.Find("StairRampCollider_" + suffix) : null;
                if (rampTf != null && rampTf.gameObject.activeInHierarchy)
                {
                    Collider rc = rampTf.GetComponent<Collider>();
                    if (rc != null && rc.enabled && !rc.isTrigger && (ballisticMask & (1 << rc.gameObject.layer)) != 0)
                    {
                        return true;
                    }
                }
                break;
            }
            if (IsMapLevelContainer(cur) || cur.name.StartsWith("Compiled_", StringComparison.Ordinal)) break;
        }
        return false;
    }

    private static bool IsEquivalentMesh(Mesh a, Mesh b)
    {
        if (a == b) return true;
        if (a == null || b == null) return false;
        if (a.vertexCount != b.vertexCount) return false;
        Bounds ba = a.bounds;
        Bounds bb = b.bounds;
        return (ba.center - bb.center).magnitude <= 0.002f && (ba.size - bb.size).magnitude <= 0.002f;
    }

    private static void AuditWindowsAndDoorsFromJson(
        Scene scene,
        MapSpec spec,
        int ballisticMask,
        MapReport mapRep,
        Dictionary<string, CategoryCount> catMap,
        Dictionary<string, FbxAgg> fbxAggs)
    {
        string buildingsDir = $"Assets/_Project/Data/Maps/{spec.SectorId}/buildings";
        string archetypesDir = Path.Combine(buildingsDir, "archetypes");
        if (!Directory.Exists(buildingsDir)) return;

        var buildingEntries = new List<(Transform root, string bId, string jsonPath)>();
        var visitedRoots = new HashSet<Transform>();

        // 1. Primary path: BuildingEnemySpawnZone._buildingId (supports shared archetypes/)
        var monos = new List<MonoBehaviour>(2048);
        GetAllSceneObjects(scene, monos);
        for (int i = 0; i < monos.Count; i++)
        {
            MonoBehaviour mb = monos[i];
            if (mb == null || !mb.gameObject.activeInHierarchy) continue;
            if (!string.Equals(mb.GetType().Name, "BuildingEnemySpawnZone", StringComparison.Ordinal)) continue;
            var so = new SerializedObject(mb);
            string bId = so.FindProperty("_buildingId")?.stringValue ?? string.Empty;
            if (string.IsNullOrEmpty(bId)) continue;
            string jp = ResolveBuildingJsonPath(buildingsDir, archetypesDir, bId);
            if (string.IsNullOrEmpty(jp)) continue;
            if (visitedRoots.Add(mb.transform))
                buildingEntries.Add((mb.transform, bId, jp));
        }

        // 2. Fallback: direct Compiled_<buildingId> lookup for buildings without spawn zone
        var allTfs = new List<Transform>(8192);
        GetAllSceneObjects(scene, allTfs);
        var byName = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < allTfs.Count; i++)
        {
            Transform t = allTfs[i];
            if (t != null && t.gameObject.activeInHierarchy && t.name.StartsWith("Compiled_", StringComparison.Ordinal))
                byName[t.name] = t;
        }

        string[] files = Directory.GetFiles(buildingsDir, "*.json");
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        for (int fi = 0; fi < files.Length; fi++)
        {
            if (!(MiniJson.Parse(File.ReadAllText(files[fi])) is Dictionary<string, object> preview)) continue;
            string bId = preview.TryGetValue("buildingId", out object bidO) ? Convert.ToString(bidO, CultureInfo.InvariantCulture) : Path.GetFileNameWithoutExtension(files[fi]);
            if (byName.TryGetValue("Compiled_" + bId, out Transform root) && visitedRoots.Add(root))
                buildingEntries.Add((root, bId, files[fi]));
        }

        for (int bi = 0; bi < buildingEntries.Count; bi++)
        {
            var entry = buildingEntries[bi];
            Transform root = entry.root;
            string bId = entry.bId;
            if (!(MiniJson.Parse(File.ReadAllText(entry.jsonPath)) is Dictionary<string, object> bData)) continue;

            int gw = Mathf.RoundToInt(ToFloat(GetDictVal(bData, "gridWidth")));
            int gd = Mathf.RoundToInt(ToFloat(GetDictVal(bData, "gridDepth")));
            float cs = ToFloat(GetDictVal(bData, "gridCellSizeMeters"));
            float fh = ToFloat(GetDictVal(bData, "floorHeightMeters"));
            if (gw <= 0 || gd <= 0 || cs <= 0f || fh <= 0f) continue;

            float ox = -gw * cs * 0.5f;
            float oz = -gd * cs * 0.5f;

            if (!(GetDictVal(bData, "floors") is List<object> floors)) continue;
            for (int fli = 0; fli < floors.Count; fli++)
            {
                if (!(floors[fli] is Dictionary<string, object> fl)) continue;
                int floorIdx = Mathf.RoundToInt(ToFloat(GetDictVal(fl, "floorIndex")));
                float fy = floorIdx * fh;

                var openingSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (GetDictVal(fl, "openings") is List<object> ops)
                {
                    // Populate opening edge lookup including opposite edges first.
                    for (int oi = 0; oi < ops.Count; oi++)
                    {
                        if (!(ops[oi] is Dictionary<string, object> opPre)) continue;
                        int txPre = Mathf.RoundToInt(ToFloat(GetDictVal(opPre, "x")));
                        int tzPre = Mathf.RoundToInt(ToFloat(GetDictVal(opPre, "z")));
                        string dirPre = (Convert.ToString(GetDictVal(opPre, "dir"), CultureInfo.InvariantCulture) ?? "N").Trim().ToUpperInvariant();
                        if (!TryDirVec(dirPre, out float pdx, out float pdz)) continue;
                        openingSet.Add($"{txPre},{tzPre},{dirPre}");
                        string oppDir = GetOppositeDir(dirPre);
                        if (!string.IsNullOrEmpty(oppDir))
                            openingSet.Add($"{txPre + Mathf.RoundToInt(pdx)},{tzPre + Mathf.RoundToInt(pdz)},{oppDir}");
                    }

                    var pairedPortalIndices = new HashSet<int>();
                    for (int oi = 0; oi < ops.Count; oi++)
                    {
                        if (pairedPortalIndices.Contains(oi)) continue;
                        if (!(ops[oi] is Dictionary<string, object> op)) continue;
                        int tx = Mathf.RoundToInt(ToFloat(GetDictVal(op, "x")));
                        int tz = Mathf.RoundToInt(ToFloat(GetDictVal(op, "z")));
                        string dir = (Convert.ToString(GetDictVal(op, "dir"), CultureInfo.InvariantCulture) ?? "N").Trim().ToUpperInvariant();
                        string kind = (Convert.ToString(GetDictVal(op, "kind"), CultureInfo.InvariantCulture) ?? string.Empty).Trim().ToUpperInvariant();
                        string portalGroup = Convert.ToString(GetDictVal(op, "portalGroup"), CultureInfo.InvariantCulture) ?? string.Empty;

                        if (!TryDirVec(dir, out float dx, out float dz)) continue;

                        bool isDoor = kind == "D_EXT" || kind == "D_INT" || kind == "OPEN";
                        bool isWindow = kind == "WIN" || kind == "WIN_BROKEN" || kind == "WIN_SHOP" || kind == "SHOP_WIN" || kind == "W" || kind == "W_LARGE" || kind == "WINDOW";
                        if (!isDoor && !isWindow) continue;

                        float edgeCx = tx + 0.5f + dx * 0.5f;
                        float edgeCz = tz + 0.5f + dz * 0.5f;
                        bool isTwoCell = false;

                        if (isDoor && !string.IsNullOrEmpty(portalGroup))
                        {
                            for (int oj = oi + 1; oj < ops.Count; oj++)
                            {
                                if (pairedPortalIndices.Contains(oj)) continue;
                                if (!(ops[oj] is Dictionary<string, object> op2)) continue;
                                string kind2 = (Convert.ToString(GetDictVal(op2, "kind"), CultureInfo.InvariantCulture) ?? string.Empty).Trim().ToUpperInvariant();
                                if (!(kind2 == "D_EXT" || kind2 == "D_INT" || kind2 == "OPEN")) continue;
                                string pg2 = Convert.ToString(GetDictVal(op2, "portalGroup"), CultureInfo.InvariantCulture) ?? string.Empty;
                                string dir2 = (Convert.ToString(GetDictVal(op2, "dir"), CultureInfo.InvariantCulture) ?? string.Empty).Trim().ToUpperInvariant();
                                int tx2 = Mathf.RoundToInt(ToFloat(GetDictVal(op2, "x")));
                                int tz2 = Mathf.RoundToInt(ToFloat(GetDictVal(op2, "z")));
                                if (!string.Equals(portalGroup, pg2, StringComparison.OrdinalIgnoreCase)
                                    || !string.Equals(dir, dir2, StringComparison.OrdinalIgnoreCase)
                                    || Mathf.Abs(tx - tx2) + Mathf.Abs(tz - tz2) != 1)
                                {
                                    continue;
                                }
                                pairedPortalIndices.Add(oj);
                                edgeCx = 0.5f * ((tx + 0.5f + dx * 0.5f) + (tx2 + 0.5f + dx * 0.5f));
                                edgeCz = 0.5f * ((tz + 0.5f + dz * 0.5f) + (tz2 + 0.5f + dz * 0.5f));
                                isTwoCell = true;
                                break;
                            }
                        }

                        Vector3 edgeBaseLocal = new Vector3(ox + edgeCx * cs, fy, oz + edgeCz * cs);
                        Vector3 outLocal = new Vector3(dx, 0f, dz);
                        Vector3 tangentLocal = new Vector3(-dz, 0f, dx);
                        Vector3 outWorld = root.TransformDirection(outLocal).normalized;

                        if (isDoor)
                        {
                            float[] doorHeights = { 0.60f, 1.20f, 1.65f };
                            float[] latOffsets = isTwoCell ? TwoCellPortalLateralOffsets : SingleDoorLateralOffsets;
                            for (int hi = 0; hi < doorHeights.Length; hi++)
                            {
                                for (int li = 0; li < latOffsets.Length; li++)
                                {
                                    Vector3 edgePt = root.TransformPoint(edgeBaseLocal + Vector3.up * doorHeights[hi] + tangentLocal * latOffsets[li]);
                                    Vector3 rayStart = edgePt + outWorld * 0.70f;
                                    mapRep.doorsChecked++;

                                    if (Physics.Raycast(rayStart, -outWorld, out RaycastHit hit, 1.40f, ballisticMask, QueryTriggerInteraction.Ignore))
                                    {
                                        if (Mathf.Abs(hit.distance - 0.70f) <= 0.35f)
                                        {
                                            mapRep.doorsBlocked++;
                                            string hPath = GetPath(hit.collider.transform);
                                            string hKey = ResolveAssetKey(hit.collider.gameObject);
                                            FbxAgg agg = GetOrCreateFbxAgg(fbxAggs, hKey, "WindowsAndDoors", DescribeColliderType(hit.collider), spec.MapName, hPath, new List<SolidMeshBinding>());
                                            agg.ProblemInstanceCount++;
                                            RecordFinding(mapRep, catMap, spec.MapName, "BlockedDoorOpening",
                                                "WindowsAndDoors", hKey, hPath, DescribeColliderType(hit.collider),
                                                LayerMask.LayerToName(hit.collider.gameObject.layer), hit.point, 1, 1, 1.0f, 0f, 0f,
                                                $"{bId} F{floorIdx} ({tx},{tz},{dir}) kind={kind} 2cell={isTwoCell} u={latOffsets[li]:F2}m y={doorHeights[hi]:F2}m blocked by {hit.collider.name}");
                                        }
                                    }
                                }
                            }
                        }
                        else
                        {
                            // Multi-height + lateral window scan (0.80..fh-0.25m step 0.20m, u=0/±0.32m) with wall-focused ±0.45m ray.
                            // At least one ray must pass unobstructed through the opening.
                            mapRep.windowsChecked++;
                            float maxWinH = Mathf.Max(WindowHeightScanStart, fh - WindowHeightTopMargin);
                            int tested = 0;
                            bool anyClear = false;
                            RaycastHit firstHit = default;
                            float firstHitH = 0f;
                            bool hasFirstHit = false;

                            for (float wh = WindowHeightScanStart; wh <= maxWinH + 0.001f && !anyClear; wh += WindowHeightScanStep)
                            {
                                for (int li = 0; li < WindowLateralOffsets.Length; li++)
                                {
                                    tested++;
                                    Vector3 edgePt = root.TransformPoint(edgeBaseLocal + Vector3.up * wh + tangentLocal * WindowLateralOffsets[li]);
                                    Vector3 rayStart = edgePt + outWorld * WindowWallProbeHalfSpan;
                                    if (!TryFindClosestBallisticHit(rayStart, -outWorld, WindowWallProbeHalfSpan * 2f, ballisticMask, out RaycastHit hit))
                                    {
                                        anyClear = true;
                                        break;
                                    }
                                    if (!hasFirstHit) { hasFirstHit = true; firstHit = hit; firstHitH = wh; }
                                }
                            }

                            if (!anyClear)
                            {
                                mapRep.windowsBlocked++;
                                string hPath = hasFirstHit && firstHit.collider != null ? GetPath(firstHit.collider.transform) : "<unknown>";
                                string hKey = hasFirstHit && firstHit.collider != null ? ResolveAssetKey(firstHit.collider.gameObject) : bId;
                                string hType = hasFirstHit && firstHit.collider != null ? DescribeColliderType(firstHit.collider) : "Unknown";
                                string hLayer = hasFirstHit && firstHit.collider != null ? LayerMask.LayerToName(firstHit.collider.gameObject.layer) : "Unknown";
                                FbxAgg agg = GetOrCreateFbxAgg(fbxAggs, hKey, "WindowsAndDoors", hType, spec.MapName, hPath, new List<SolidMeshBinding>());
                                agg.ProblemInstanceCount++;
                                RecordFinding(mapRep, catMap, spec.MapName, "BlockedWindowOpening",
                                    "WindowsAndDoors", hKey, hPath, hType, hLayer, firstHit.point, tested, tested, 1.0f, 0f, 0f,
                                    $"{bId} F{floorIdx} ({tx},{tz},{dir}) kind={kind} blocked at all {tested} ray(s) (h={WindowHeightScanStart:F2}..{maxWinH:F2}m, u=0/±0.32m); first y={firstHitH:F2}m by {(hasFirstHit && firstHit.collider != null ? firstHit.collider.name : "<unknown>")}");
                            }
                        }
                    }
                }

                // Sample up to 6 true exterior solid walls on floor 0 for 0-X-Ray verification
                if (floorIdx == 0 && GetDictVal(fl, "tiles") is List<object> tiles)
                {
                    int wallsChecked = 0;
                    string[] dirs = { "N", "E", "S", "W" };
                    for (int tz = 0; tz < gd && tz < tiles.Count && wallsChecked < 6; tz++)
                    {
                        if (!(tiles[tz] is List<object> row)) continue;
                        for (int tx = 0; tx < gw && tx < row.Count && wallsChecked < 6; tx++)
                        {
                            if (!string.Equals(Convert.ToString(row[tx], CultureInfo.InvariantCulture), "F", StringComparison.OrdinalIgnoreCase)) continue;
                            for (int di = 0; di < dirs.Length && wallsChecked < 6; di++)
                            {
                                string d = dirs[di];
                                if (openingSet.Contains($"{tx},{tz},{d}")) continue;
                                if (!TryDirVec(d, out float dx, out float dz)) continue;
                                int nx = tx + Mathf.RoundToInt(dx);
                                int nz = tz + Mathf.RoundToInt(dz);
                                if (!IsEmptyVoidTile(tiles, nx, nz, gw, gd)) continue;

                                wallsChecked++;
                                mapRep.solidWallsChecked++;
                                Vector3 edgePt = root.TransformPoint(new Vector3(ox + (tx + 0.5f + dx * 0.5f) * cs, fy + 1.20f, oz + (tz + 0.5f + dz * 0.5f) * cs));
                                Vector3 outWorld = root.TransformDirection(new Vector3(dx, 0f, dz)).normalized;
                                if (!TryHitBuildingWall(edgePt + outWorld * 0.75f, -outWorld, 1.50f, ballisticMask, root))
                                {
                                    mapRep.solidWallsXRay++;
                                    mapRep.xrayFindings++;
                                    RecordFinding(mapRep, catMap, spec.MapName, "XRay_SolidExteriorWall", "WindowsAndDoors",
                                        bId, GetPath(root), "None", "Default", edgePt, 1, 1, 1.0f, 0f, 0f,
                                        $"Solid exterior wall {bId} F0 ({tx},{tz},{d}) did not stop ballistic ray.");
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    private static bool TryFindClosestBallisticHit(Vector3 origin, Vector3 dir, float dist, int ballisticMask, out RaycastHit bestHit)
    {
        bestHit = default;
        RaycastHit[] hits = Physics.RaycastAll(origin, dir, dist, ballisticMask, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        bool found = false;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.isTrigger || c is TerrainCollider || c is CharacterController) continue;
            if (hits[i].distance < best)
            {
                best = hits[i].distance;
                bestHit = hits[i];
                found = true;
            }
        }
        return found;
    }

    private static bool TryHitBuildingWall(Vector3 origin, Vector3 dir, float dist, int ballisticMask, Transform buildingRoot)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, dir, dist, ballisticMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.isTrigger || c is TerrainCollider || c is CharacterController) continue;
            if (c.transform.IsChildOf(buildingRoot)) return true;
        }
        return false;
    }

    // =========================================================================
    // RUNTIME PREFABS AUDIT (Resources/Props, Items/World, Enemies)
    // =========================================================================

    private static RuntimePrefabsReport AuditRuntimePrefabs(int movLayer, Dictionary<string, FbxAgg> fbxAggs)
    {
        var rep = new RuntimePrefabsReport();
        var dirs = new[]
        {
            ("Assets/_Project/Resources/Props", "props"),
            ("Assets/_Project/Resources/Items/World", "items"),
            ("Assets/_Project/Resources/Enemies", "enemies"),
        };

        for (int di = 0; di < dirs.Length; di++)
        {
            string dir = dirs[di].Item1;
            string kind = dirs[di].Item2;
            if (!Directory.Exists(dir)) continue;

            string[] files = Directory.GetFiles(dir, "*.prefab");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int fi = 0; fi < files.Length; fi++)
            {
                string assetPath = files[fi].Replace('\\', '/');
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (prefab == null) continue;
                rep.prefabsScanned++;
                if (kind == "props") rep.propsScanned++;
                else if (kind == "items") rep.itemsScanned++;
                else rep.enemiesScanned++;

                Collider[] cols = prefab.GetComponentsInChildren<Collider>(true);
                for (int ci = 0; ci < cols.Length; ci++)
                {
                    Collider col = cols[ci];
                    if (col == null || !col.enabled || col.isTrigger) continue;
                    if (movLayer >= 0 && col.gameObject.layer == movLayer) continue;

                    string cName = col.gameObject.name;
                    if (kind == "enemies" && (cName.IndexOf("Hitbox", StringComparison.OrdinalIgnoreCase) >= 0 || col is CharacterController))
                    {
                        rep.enemyHitboxesSkipped++;
                        continue;
                    }
                    if (ShouldIgnoreCollider(col)) continue;

                    rep.collidersChecked++;
                    if (!(col is BoxCollider || col is CapsuleCollider || col is SphereCollider)) continue;

                    List<SolidMeshBinding> bindings = CollectAllSubtreeBindings(prefab.transform, excludeLod1Plus: true);
                    if (bindings.Count == 0) continue;

                    string assetKey = prefab.name;
                    string colType = DescribeColliderType(col);
                    FbxAgg agg = GetOrCreateFbxAgg(fbxAggs, assetKey, "RuntimePrefabs", colType, "RuntimePrefabs", assetPath, bindings);

                    SilEvalResult eval = EvaluateColliderSilhouette(col, bindings, recordMarkers: false, isVehicle: false);
                    UpdateAggWithEval(agg, eval);
                    bool bad = (eval.AirHits >= MinAirHitsToFlag && eval.AirHitRatio > AirHitRatioThreshold) || eval.MaxOverhang > TightOverhangToleranceMeters;
                    if (bad)
                    {
                        rep.problemFindings++;
                        agg.ProblemInstanceCount++;
                        rep.findings.Add(new BallisticFinding
                        {
                            mapName = "RuntimePrefabs",
                            checkId = eval.AirHitRatio > AirHitRatioThreshold ? "RuntimePrefab_AlphaBox" : "RuntimePrefab_Overhang",
                            category = "RuntimePrefabs",
                            assetKey = assetKey,
                            path = assetPath + "::" + GetRelativePath(prefab.transform, col.transform),
                            colliderType = colType,
                            layerName = LayerMask.LayerToName(col.gameObject.layer),
                            totalRaysHit = eval.TotalHits,
                            airHits = eval.AirHits,
                            airHitRatio = eval.AirHitRatio,
                            maxAirGapMeters = eval.MaxAirGap,
                            maxOverhangMeters = eval.MaxOverhang,
                            detail = $"airHits={eval.AirHits}/{eval.TotalHits} ({eval.AirHitRatio * 100f:F0}%) maxGap={eval.MaxAirGap:F2}m overhang={eval.MaxOverhang:F3}m",
                        });
                    }
                }
            }
        }

        return rep;
    }

    // =========================================================================
    // VISUAL BOUNDS SNAPSHOT
    // =========================================================================

    private static MapVisualSnapshot BuildVisualSnapshot(Scene scene, string mapName)
    {
        var snap = new MapVisualSnapshot { mapName = mapName };
        var rends = new List<MeshRenderer>(8192);
        GetAllSceneObjects(scene, rends);

        var items = new List<(string path, string cat, Vector3 sc, Vector3 sz, Vector3 ct)>(rends.Count);
        for (int i = 0; i < rends.Count; i++)
        {
            MeshRenderer mr = rends[i];
            if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
            if (!mr.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
            string p = GetPath(mr.transform);
            string cat = ClassifyTransform(mr.transform, null);
            items.Add((p, cat, mr.transform.lossyScale, mr.bounds.size, mr.bounds.center));
        }
        items.Sort((a, b) => string.CompareOrdinal(a.path, b.path));

        ulong allScaleHash = 14695981039346656037UL;
        ulong allBoundsHash = 14695981039346656037UL;
        var catAcc = new Dictionary<string, (int cnt, double sx, double sy, double sz, double bx, double by, double bz, ulong sh, ulong bh)>(StringComparer.Ordinal);

        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            string sLine = string.Format(CultureInfo.InvariantCulture, "{0}|{1:F4},{2:F4},{3:F4}", it.path, it.sc.x, it.sc.y, it.sc.z);
            string bLine = string.Format(CultureInfo.InvariantCulture, "{0}|{1:F4},{2:F4},{3:F4}", it.path, it.sz.x, it.sz.y, it.sz.z);
            allScaleHash = Fnv1a(allScaleHash, sLine);
            allBoundsHash = Fnv1a(allBoundsHash, bLine);

            snap.sumScaleX += it.sc.x;
            snap.sumScaleY += it.sc.y;
            snap.sumScaleZ += it.sc.z;
            snap.sumSizeX += it.sz.x;
            snap.sumSizeY += it.sz.y;
            snap.sumSizeZ += it.sz.z;

            if (!catAcc.TryGetValue(it.cat, out var ca))
                ca = (0, 0, 0, 0, 0, 0, 0, 14695981039346656037UL, 14695981039346656037UL);
            ca.cnt++;
            ca.sx += it.sc.x; ca.sy += it.sc.y; ca.sz += it.sc.z;
            ca.bx += it.sz.x; ca.by += it.sz.y; ca.bz += it.sz.z;
            ca.sh = Fnv1a(ca.sh, sLine);
            ca.bh = Fnv1a(ca.bh, bLine);
            catAcc[it.cat] = ca;

            if (snap.entries.Count < MaxVisualEntriesPerMap && !ContainsAnyIgnoreCase(it.path, new[] { "GroundCover_3D", "ApocWeed_", "ApocIvy_" }))
            {
                snap.entries.Add(new VisualEntry
                {
                    path = it.path,
                    cat = it.cat,
                    sx = Round4(it.sc.x), sy = Round4(it.sc.y), sz = Round4(it.sc.z),
                    bx = Round4(it.sz.x), by = Round4(it.sz.y), bz = Round4(it.sz.z),
                    cx = Round4(it.ct.x), cy = Round4(it.ct.y), cz = Round4(it.ct.z),
                });
            }
        }

        snap.allRenderersCount = items.Count;
        snap.allRenderersScaleHash = allScaleHash.ToString("X16", CultureInfo.InvariantCulture);
        snap.allRenderersBoundsHash = allBoundsHash.ToString("X16", CultureInfo.InvariantCulture);
        snap.entriesStored = snap.entries.Count;

        foreach (string c in CatOrder)
        {
            if (!catAcc.TryGetValue(c, out var ca)) continue;
            snap.categories.Add(new VisualCategorySnapshot
            {
                category = c,
                count = ca.cnt,
                sumScaleX = Math.Round(ca.sx, 4),
                sumScaleY = Math.Round(ca.sy, 4),
                sumScaleZ = Math.Round(ca.sz, 4),
                sumSizeX = Math.Round(ca.bx, 4),
                sumSizeY = Math.Round(ca.by, 4),
                sumSizeZ = Math.Round(ca.bz, 4),
                scaleHash = ca.sh.ToString("X16", CultureInfo.InvariantCulture),
                boundsHash = ca.bh.ToString("X16", CultureInfo.InvariantCulture),
            });
        }

        return snap;
    }

    // =========================================================================
    // DIAGNOSTIC SCREENSHOTS (9 FIXED SLOTS, 1280x720, URP 3D DEBUG VISUALS)
    // =========================================================================

    private struct ShotSlot
    {
        public string FileName;
        public string MapName;
        public string Category;
        public string[] PrimaryTokens;
        public string[] FallbackTokens;
        public string[] RequiredPathTokens;
        public string[] ExcludedPathTokens;
        public bool Side34View;
        public bool PreferInterior;
        public bool IsTreeShot;
        public bool IsFenceShot;
        public bool IsGroundFloorExteriorShot;
    }

    private static readonly ShotSlot[] DiagnosticSlots =
    {
        new ShotSlot { FileName = "01_map01_vehicle_hood_pickup.png",     MapName = "Map01_Lindenstrasse", Category = "Vehicles",                     PrimaryTokens = new[] { "Pickup", "Prop_Veh_Sedan_V3", "Prop_Veh_Kombi_V3", "Prop_Veh_SUV_V3" }, FallbackTokens = new[] { "Prop_Veh_", "DrivewayCar_", "CurbParkedCar_", "RoadCar_" }, Side34View = true },
        new ShotSlot { FileName = "02_map01_fence_chainlink_hedge.png",    MapName = "Map01_Lindenstrasse", Category = "FencesAndHedges",              PrimaryTokens = new[] { "Chainlink", "MetalMesh" }, FallbackTokens = new[] { "Hedge", "Fence" }, IsFenceShot = true },
        new ShotSlot { FileName = "03_map01_tree_trunk_capsule.png",       MapName = "Map01_Lindenstrasse", Category = "Trees",                        PrimaryTokens = new[] { "Prop_Tree_AutumnOak", "Prop_Tree_Birch", "Prop_Tree_Spruce" }, FallbackTokens = new[] { "Tree_" }, IsTreeShot = true },
        new ShotSlot { FileName = "04_map01_interior_furniture_loot.png",  MapName = "Map01_Lindenstrasse", Category = "FurnitureAndInterior",         PrimaryTokens = new[] { "Prop_PharmacyCounter", "Prop_Loot_Med", "Prop_Loot_", "Prop_OfficeDesk" }, FallbackTokens = new[] { "Counter", "Desk", "Table", "Loot_" }, PreferInterior = true },
        new ShotSlot { FileName = "05_map02_window_door_v6.png",           MapName = "Map02_Altstadt",      Category = "WindowsAndDoors",              PrimaryTokens = new[] { "PoiDoor_F0", "Compiled_building_altstadt_rathaus" }, FallbackTokens = new[] { "POI_V6_Shell", "V6_ExtWall", "Door_Leaf" }, RequiredPathTokens = new[] { "Compiled_building_" }, ExcludedPathTokens = new[] { "ExfilTunnelPortal", "RoadEndPortal", "Tunnel", "Gate" }, IsGroundFloorExteriorShot = true },
        new ShotSlot { FileName = "06_map03_bridge_rail_waterway.png",     MapName = "Map03_Klaerwerk",     Category = "RailingsAndGameplayColliders", PrimaryTokens = new[] { "BridgeRail_", "Landmark_S03_Bridge" }, FallbackTokens = new[] { "Bridge", "Waterway_" } },
        new ShotSlot { FileName = "07_map04_skybridge_ambulance.png",      MapName = "Map04_Klinik",        Category = "Vehicles",                     PrimaryTokens = new[] { "AmbulanceRTW", "Ambulance" }, FallbackTokens = new[] { "Skybridge", "HospitalBed" }, Side34View = true },
        new ShotSlot { FileName = "08_map05_boxcar_railyard_fence.png",    MapName = "Map05_Bahnhof",       Category = "RailingsAndGameplayColliders", PrimaryTokens = new[] { "Waggon_Boxcar", "Boxcar", "RailCar_" }, FallbackTokens = new[] { "IndFence", "Chainlink", "PipeRack" }, Side34View = true },
        new ShotSlot { FileName = "09_map06_industrial_silo_pipes_veh.png",MapName = "Map06_Chemiepark",    Category = "StreetAndIndustrialProps",     PrimaryTokens = new[] { "TankerWreck", "PipeBridge", "SiloMed", "TankLarge" }, FallbackTokens = new[] { "Silo", "Pipe", "Barrier" }, Side34View = true },
    };

    private static void CaptureMapDiagnosticShots(
        Scene scene,
        MapSpec spec,
        int movLayer,
        int ballisticMask,
        string outputDir,
        Dictionary<string, ScreenshotMeta> savedTargets,
        List<ScreenshotMeta> results)
    {
        var matchingSlots = new List<ShotSlot>();
        for (int i = 0; i < DiagnosticSlots.Length; i++)
            if (string.Equals(DiagnosticSlots[i].MapName, spec.MapName, StringComparison.OrdinalIgnoreCase))
                matchingSlots.Add(DiagnosticSlots[i]);
        if (matchingSlots.Count == 0) return;

        var allCols = new List<Collider>(8192);
        GetAllSceneObjects(scene, allCols);

        var camGo = new GameObject("__BallisticAuditCam") { hideFlags = HideFlags.DontSave };
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 52f;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.cullingMask = ~0;
            var urp = camGo.AddComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;
            urp.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            for (int si = 0; si < matchingSlots.Count; si++)
            {
                ShotSlot slot = matchingSlots[si];
                ScreenshotMeta saved = null;
                savedTargets?.TryGetValue(slot.FileName, out saved);

                var meta = new ScreenshotMeta
                {
                    fileName = slot.FileName,
                    mapName = spec.MapName,
                    category = slot.Category,
                };

                Collider target;
                Vector3 camPos;
                Vector3 lookAt;
                List<RayMarker> markers;
                List<SolidMeshBinding> bindings;
                int solidCnt;
                int airCnt;

                if (slot.IsGroundFloorExteriorShot)
                {
                    bool reuseSavedF0 = saved != null && saved.captured && string.Equals(saved.note, "f0_exterior_v4", StringComparison.Ordinal);
                    if (TryPickGroundFloorExteriorOpeningShot(scene, spec, allCols, ballisticMask,
                        out target, out camPos, out lookAt, out markers, out solidCnt, out airCnt, out string f0Note))
                    {
                        if (reuseSavedF0)
                        {
                            camPos = new Vector3(saved.camX, saved.camY, saved.camZ);
                            lookAt = new Vector3(saved.lookX, saved.lookY, saved.lookZ);
                        }
                        meta.note = f0Note;
                        bindings = target != null ? CollectSolidBindingsForCollider(target, includeParentFallback: true) : new List<SolidMeshBinding>();
                    }
                    else
                    {
                        target = FindDeterministicShotTarget(allCols, slot, null);
                        if (target == null)
                        {
                            meta.captured = false;
                            meta.note = "No matching F0 exterior portal/window collider found.";
                            results.Add(meta);
                            continue;
                        }
                        bindings = CollectSolidBindingsForCollider(target, includeParentFallback: true);
                        Bounds vb = ComputeVisualBounds(bindings, target.bounds);
                        markers = BuildShotMarkers(target, bindings, slot, movLayer, ballisticMask, out solidCnt, out airCnt);
                        PickShotCamera(target, vb, slot, out camPos, out lookAt);
                    }
                }
                else
                {
                    target = FindDeterministicShotTarget(allCols, slot, saved?.targetPath);
                    if (target == null)
                    {
                        meta.captured = false;
                        meta.note = "No matching target collider found in scene.";
                        results.Add(meta);
                        continue;
                    }

                    bindings = CollectSolidBindingsForCollider(target, includeParentFallback: true);
                    if (bindings.Count == 0 && slot.IsTreeShot)
                        bindings = CollectAllSubtreeBindings(FindCategoryRoot(target.transform, "Trees") ?? target.transform, excludeLod1Plus: true);
                    Bounds visualBounds = ComputeVisualBounds(bindings, target.bounds);

                    markers = BuildShotMarkers(target, bindings, slot, movLayer, ballisticMask, out solidCnt, out airCnt);
                    if (saved != null && saved.captured)
                    {
                        camPos = new Vector3(saved.camX, saved.camY, saved.camZ);
                        lookAt = new Vector3(saved.lookX, saved.lookY, saved.lookZ);
                    }
                    else
                    {
                        PickShotCamera(target, visualBounds, slot, out camPos, out lookAt);
                    }
                }

                meta.targetPath = GetPath(target.transform);
                meta.colliderType = DescribeColliderType(target);
                meta.layerName = LayerMask.LayerToName(target.gameObject.layer);
                meta.solidRays = solidCnt;
                meta.airRays = airCnt;
                meta.airHitRatio = (solidCnt + airCnt) > 0 ? (float)airCnt / (solidCnt + airCnt) : 0f;

                meta.camX = Round4(camPos.x); meta.camY = Round4(camPos.y); meta.camZ = Round4(camPos.z);
                meta.lookX = Round4(lookAt.x); meta.lookY = Round4(lookAt.y); meta.lookZ = Round4(lookAt.z);

                bool isCyan = (movLayer >= 0 && target.gameObject.layer == movLayer) || target is MeshCollider;
                GameObject overlayRoot = BuildDiagnosticOverlay(target, bindings, markers, isCyan);
                try
                {
                    RenderShot(cam, camPos, lookAt, Path.Combine(outputDir, slot.FileName));
                    meta.captured = true;
                }
                finally
                {
                    DestroyHierarchyAndMaterials(overlayRoot);
                }

                results.Add(meta);
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo);
        }
    }

    private static bool TryPickGroundFloorExteriorOpeningShot(
        Scene scene,
        MapSpec spec,
        List<Collider> allCols,
        int ballisticMask,
        out Collider targetCol,
        out Vector3 camPos,
        out Vector3 lookAt,
        out List<RayMarker> markers,
        out int solidCnt,
        out int airCnt,
        out string note)
    {
        targetCol = null;
        camPos = Vector3.zero;
        lookAt = Vector3.zero;
        markers = new List<RayMarker>();
        solidCnt = 0;
        airCnt = 0;
        note = "f0_exterior_v4";

        var allTfs = new List<Transform>(8192);
        GetAllSceneObjects(scene, allTfs);
        var compiled = new List<Transform>();
        for (int i = 0; i < allTfs.Count; i++)
        {
            Transform t = allTfs[i];
            if (t != null && t.gameObject.activeInHierarchy && t.name.StartsWith("Compiled_building_", StringComparison.Ordinal))
                compiled.Add(t);
        }

        compiled.Sort((a, b) =>
        {
            bool aRathaus = a.name.IndexOf("altstadt_rathaus", StringComparison.OrdinalIgnoreCase) >= 0;
            bool bRathaus = b.name.IndexOf("altstadt_rathaus", StringComparison.OrdinalIgnoreCase) >= 0;
            if (aRathaus != bRathaus) return aRathaus ? -1 : 1;
            return string.CompareOrdinal(a.name, b.name);
        });

        string buildingsDir = $"Assets/_Project/Data/Maps/{spec.SectorId}/buildings";
        string archetypesDir = Path.Combine(buildingsDir, "archetypes");

        for (int bi = 0; bi < compiled.Count; bi++)
        {
            Transform root = compiled[bi];
            string bId = root.name.Substring("Compiled_".Length);
            string jp = ResolveBuildingJsonPath(buildingsDir, archetypesDir, bId);
            if (string.IsNullOrEmpty(jp)) continue;
            if (!(MiniJson.Parse(File.ReadAllText(jp)) is Dictionary<string, object> bData)) continue;

            int gw = Mathf.RoundToInt(ToFloat(GetDictVal(bData, "gridWidth")));
            int gd = Mathf.RoundToInt(ToFloat(GetDictVal(bData, "gridDepth")));
            float cs = ToFloat(GetDictVal(bData, "gridCellSizeMeters"));
            float fh = ToFloat(GetDictVal(bData, "floorHeightMeters"));
            if (gw <= 0 || gd <= 0 || cs <= 0f || fh <= 0f) continue;

            float ox = -gw * cs * 0.5f;
            float oz = -gd * cs * 0.5f;
            if (!(GetDictVal(bData, "floors") is List<object> floors)) continue;

            Dictionary<string, object> f0 = null;
            for (int fi = 0; fi < floors.Count; fi++)
            {
                if (floors[fi] is Dictionary<string, object> fd && Mathf.RoundToInt(ToFloat(GetDictVal(fd, "floorIndex"))) == 0)
                {
                    f0 = fd;
                    break;
                }
            }
            if (f0 == null) continue;
            var tiles = GetDictVal(f0, "tiles") as List<object>;
            if (!(GetDictVal(f0, "openings") is List<object> ops)) continue;

            var candidates = new List<(int rank, Vector3 edgeWorld, Vector3 outWorld, bool isDoor)>();
            var pairedPortal = new HashSet<int>();
            for (int oi = 0; oi < ops.Count; oi++)
            {
                if (pairedPortal.Contains(oi)) continue;
                if (!(ops[oi] is Dictionary<string, object> op)) continue;
                int tx = Mathf.RoundToInt(ToFloat(GetDictVal(op, "x")));
                int tz = Mathf.RoundToInt(ToFloat(GetDictVal(op, "z")));
                string dir = (Convert.ToString(GetDictVal(op, "dir"), CultureInfo.InvariantCulture) ?? string.Empty).Trim().ToUpperInvariant();
                string kind = (Convert.ToString(GetDictVal(op, "kind"), CultureInfo.InvariantCulture) ?? string.Empty).Trim().ToUpperInvariant();
                string pg = Convert.ToString(GetDictVal(op, "portalGroup"), CultureInfo.InvariantCulture) ?? string.Empty;
                if (!TryDirVec(dir, out float dx, out float dz)) continue;
                if (tiles != null && !IsEmptyVoidTile(tiles, tx + Mathf.RoundToInt(dx), tz + Mathf.RoundToInt(dz), gw, gd)) continue;

                bool isDoor = kind == "D_EXT";
                bool isWin = kind == "WIN_SHOP" || kind == "WIN" || kind == "W_LARGE" || kind == "WINDOW";
                if (!isDoor && !isWin) continue;

                float edgeCx = tx + 0.5f + dx * 0.5f;
                float edgeCz = tz + 0.5f + dz * 0.5f;
                if (isDoor && !string.IsNullOrEmpty(pg))
                {
                    for (int oj = oi + 1; oj < ops.Count; oj++)
                    {
                        if (pairedPortal.Contains(oj)) continue;
                        if (!(ops[oj] is Dictionary<string, object> op2)) continue;
                        string kind2 = (Convert.ToString(GetDictVal(op2, "kind"), CultureInfo.InvariantCulture) ?? string.Empty).Trim().ToUpperInvariant();
                        string pg2 = Convert.ToString(GetDictVal(op2, "portalGroup"), CultureInfo.InvariantCulture) ?? string.Empty;
                        string dir2 = (Convert.ToString(GetDictVal(op2, "dir"), CultureInfo.InvariantCulture) ?? string.Empty).Trim().ToUpperInvariant();
                        int tx2 = Mathf.RoundToInt(ToFloat(GetDictVal(op2, "x")));
                        int tz2 = Mathf.RoundToInt(ToFloat(GetDictVal(op2, "z")));
                        if (kind2 == "D_EXT"
                            && string.Equals(pg, pg2, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(dir, dir2, StringComparison.OrdinalIgnoreCase)
                            && Mathf.Abs(tx - tx2) + Mathf.Abs(tz - tz2) == 1)
                        {
                            pairedPortal.Add(oj);
                            edgeCx = 0.5f * ((tx + 0.5f + dx * 0.5f) + (tx2 + 0.5f + dx * 0.5f));
                            edgeCz = 0.5f * ((tz + 0.5f + dz * 0.5f) + (tz2 + 0.5f + dz * 0.5f));
                            break;
                        }
                    }
                }

                Vector3 edgeWorld = root.TransformPoint(new Vector3(ox + edgeCx * cs, 0f, oz + edgeCz * cs));
                Vector3 outWorld = root.TransformDirection(new Vector3(dx, 0f, dz)).normalized;
                int rank = isDoor ? 0 : (kind == "WIN_SHOP" ? 1 : 2);
                candidates.Add((rank, edgeWorld, outWorld, isDoor));
            }

            candidates.Sort((a, b) => a.rank.CompareTo(b.rank));
            float[] dists = { 3.5f, 4.5f, 5.5f, 6.5f };
            float[] yaws = { 0f, 16f, -16f };

            for (int ci = 0; ci < candidates.Count; ci++)
            {
                var c = candidates[ci];
                float baseY = c.edgeWorld.y;
                Vector3 lookPt = new Vector3(c.edgeWorld.x, baseY + 1.40f, c.edgeWorld.z);

                for (int di = 0; di < dists.Length; di++)
                {
                    for (int yi = 0; yi < yaws.Length; yi++)
                    {
                        Vector3 dir = Quaternion.Euler(0f, yaws[yi], 0f) * c.outWorld;
                        Vector3 candCam = new Vector3(c.edgeWorld.x, baseY + 1.70f, c.edgeWorld.z) + dir * dists[di];
                        if (Physics.CheckSphere(candCam, 0.25f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        // Ensure camera is truly outside (no attic/ceiling/roof slab directly overhead within 2.5m)
                        if (Physics.Raycast(candCam, Vector3.up, 2.5f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        if (Physics.Linecast(candCam, lookPt, out RaycastHit lHit, ~0, QueryTriggerInteraction.Ignore)
                            && Vector3.Distance(lHit.point, lookPt) > 0.65f)
                        {
                            continue;
                        }

                        // Find closest collider near this F0 portal/window (prefer PoiDoor_F0_*)
                        Collider bestCol = null;
                        float bestDist = float.MaxValue;
                        for (int ki = 0; ki < allCols.Count; ki++)
                        {
                            Collider col = allCols[ki];
                            if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
                            if (col is TerrainCollider || col is CharacterController) continue;
                            if (!col.transform.IsChildOf(root)) continue;
                            bool isPoiDoor = GetPath(col.transform).IndexOf("PoiDoor_F0_", StringComparison.Ordinal) >= 0;
                            float d = Vector3.Distance(col.bounds.center, lookPt) - (isPoiDoor ? 1.0f : 0f);
                            if (d < bestDist) { bestDist = d; bestCol = col; }
                        }

                        if (bestCol == null) continue;

                        targetCol = bestCol;
                        camPos = candCam;
                        lookAt = lookPt;
                        float[] hs = c.isDoor ? new[] { 0.60f, 1.20f, 1.65f } : new[] { 1.10f, 1.45f, 1.85f };
                        float halfSpan = c.isDoor ? 0.70f : WindowWallProbeHalfSpan;
                        for (int hi = 0; hi < hs.Length; hi++)
                        {
                            Vector3 pt = new Vector3(c.edgeWorld.x, baseY + hs[hi], c.edgeWorld.z);
                            Vector3 start = pt + c.outWorld * halfSpan;
                            bool blocked = TryFindClosestBallisticHit(start, -c.outWorld, halfSpan * 2f, ballisticMask, out RaycastHit bh);
                            markers.Add(new RayMarker
                            {
                                Start = start,
                                Hit = blocked ? bh.point : (pt - c.outWorld * halfSpan),
                                IsAirHit = blocked,
                            });
                            if (blocked) airCnt++; else solidCnt++;
                        }
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static Collider FindDeterministicShotTarget(List<Collider> allCols, ShotSlot slot, string forcedPath)
    {
        if (!string.IsNullOrEmpty(forcedPath))
        {
            Collider bestExact = null;
            for (int i = 0; i < allCols.Count; i++)
            {
                Collider c = allCols[i];
                if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                if (string.Equals(GetPath(c.transform), forcedPath, StringComparison.Ordinal))
                    return c;
                if (bestExact == null && string.Equals(c.transform.name, forcedPath.Substring(forcedPath.LastIndexOf('/') + 1), StringComparison.Ordinal))
                    bestExact = c;
            }
            // If exact path disappeared (e.g. replaced root box by child mesh colliders), match parent prefix!
            int lastSlash = forcedPath.LastIndexOf('/');
            string parentPrefix = lastSlash > 0 ? forcedPath.Substring(0, lastSlash) : forcedPath;
            for (int i = 0; i < allCols.Count; i++)
            {
                Collider c = allCols[i];
                if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                if (GetPath(c.transform).StartsWith(parentPrefix, StringComparison.Ordinal))
                    return c;
            }
            if (bestExact != null) return bestExact;
        }

        // Deterministic sorted candidate selection (independent of error state!)
        var candidates = new List<(string path, int rank, Collider col)>();
        for (int i = 0; i < allCols.Count; i++)
        {
            Collider c = allCols[i];
            if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
            if (c is TerrainCollider || c is CharacterController || ShouldIgnoreCollider(c)) continue;
            string p = GetPath(c.transform);
            if (slot.ExcludedPathTokens != null && ContainsAnyIgnoreCase(p, slot.ExcludedPathTokens)) continue;
            if (slot.RequiredPathTokens != null && !ContainsAnyIgnoreCase(p, slot.RequiredPathTokens)) continue;
            bool hitPrimary = ContainsAnyIgnoreCase(p, slot.PrimaryTokens);
            bool hitFallback = !hitPrimary && ContainsAnyIgnoreCase(p, slot.FallbackTokens);
            if (!hitPrimary && !hitFallback) continue;
            if (slot.IsTreeShot && !(c is CapsuleCollider)) continue;
            if (slot.PreferInterior && p.IndexOf("Compiled_", StringComparison.OrdinalIgnoreCase) < 0) continue;
            int rank = hitPrimary ? 0 : 1;
            candidates.Add((p, rank, c));
        }
        if (candidates.Count == 0 && slot.PreferInterior)
        {
            for (int i = 0; i < allCols.Count; i++)
            {
                Collider c = allCols[i];
                if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                string p = GetPath(c.transform);
                if (ContainsAnyIgnoreCase(p, slot.PrimaryTokens) || ContainsAnyIgnoreCase(p, slot.FallbackTokens))
                    candidates.Add((p, 1, c));
            }
        }
        if (candidates.Count == 0) return null;

        candidates.Sort((a, b) =>
        {
            int r = a.rank.CompareTo(b.rank);
            if (r != 0) return r;
            return string.CompareOrdinal(a.path, b.path);
        });
        return candidates[0].col;
    }

    private static List<RayMarker> BuildShotMarkers(
        Collider col,
        List<SolidMeshBinding> bindings,
        ShotSlot slot,
        int movLayer,
        int ballisticMask,
        out int solidCount,
        out int airCount)
    {
        solidCount = 0;
        airCount = 0;
        var markers = new List<RayMarker>(48);

        // On MovementOnly helpers (e.g. BridgeRail_*, BoxcarEnd_N, PipeLeg_* after fix),
        // shoot real ballistic rays with ballisticMask so GREEN = bullets pass cleanly or hit real solid geometry behind it.
        if (movLayer >= 0 && col.gameObject.layer == movLayer && !slot.IsFenceShot)
        {
            Bounds cb = col.bounds;
            Transform tf = col.transform;
            Vector3 right = tf.right; right.y = 0f; if (right.sqrMagnitude < 1e-4f) right = Vector3.right; right.Normalize();
            Vector3 fwd = tf.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
            bool rLong = Mathf.Abs(Vector3.Dot(cb.size, right)) >= Mathf.Abs(Vector3.Dot(cb.size, fwd));
            Vector3 longDir = rLong ? right : fwd;
            Vector3 crossDir = rLong ? fwd : right;
            float longSpan = Mathf.Max(0.4f, Mathf.Abs(Vector3.Dot(cb.size, longDir)));
            float halfDepth = Mathf.Max(0.9f, Mathf.Abs(Vector3.Dot(cb.size, crossDir)) * 0.5f + 0.75f);
            float[] yFracs = { 0.25f, 0.55f, 0.85f };
            float[] lFracs = { -0.35f, -0.175f, 0f, 0.175f, 0.35f };
            for (int yi = 0; yi < yFracs.Length; yi++)
            {
                float y = Mathf.Lerp(cb.min.y, cb.max.y, yFracs[yi]);
                for (int li = 0; li < lFracs.Length; li++)
                {
                    Vector3 center = new Vector3(cb.center.x, y, cb.center.z) + longDir * (longSpan * lFracs[li]);
                    Vector3 origin = center - crossDir * halfDepth;
                    bool hitBallistic = Physics.Raycast(origin, crossDir, out RaycastHit bHit, halfDepth * 2f, ballisticMask, QueryTriggerInteraction.Ignore);
                    bool hitSelfUnexpectedly = hitBallistic && bHit.collider == col;
                    markers.Add(new RayMarker
                    {
                        Start = origin,
                        Hit = hitBallistic ? bHit.point : (origin + crossDir * (halfDepth * 2f)),
                        IsAirHit = hitSelfUnexpectedly,
                    });
                    if (hitSelfUnexpectedly) airCount++; else solidCount++;
                }
            }
            return markers;
        }

        if (slot.IsTreeShot && col is CapsuleCollider cap)
        {
            Vector3 wc = cap.transform.TransformPoint(cap.center);
            Vector3 sc = cap.transform.lossyScale;
            float r = cap.radius * Mathf.Max(Mathf.Abs(sc.x), Mathf.Abs(sc.z));
            float[] hs = { -0.45f, 0.35f };
            for (int hi = 0; hi < hs.Length; hi++)
            {
                for (int ai = 0; ai < 10; ai++)
                {
                    float ang = ai * 36f * Mathf.Deg2Rad;
                    Vector3 dir = new Vector3(-Mathf.Cos(ang), 0f, -Mathf.Sin(ang));
                    Vector3 origin = new Vector3(wc.x, wc.y + hs[hi], wc.z) - dir * (r + 0.65f);
                    bool hitCol = TryRaycastColliderLocal(col, origin, dir, r + 1.2f, out float colDist);
                    if (!hitCol) continue;
                    bool hitMesh = false;
                    float bestMesh = float.MaxValue;
                    for (int b = 0; b < bindings.Count; b++)
                    {
                        if (RaycastSolidBinding(bindings[b], origin, dir, r + 1.2f, out float md) && md < bestMesh)
                        {
                            bestMesh = md;
                            hitMesh = true;
                        }
                    }
                    bool isAir = !hitMesh || (bestMesh - colDist > AirHitToleranceMeters);
                    markers.Add(new RayMarker { Start = origin, Hit = origin + dir * colDist, IsAirHit = isAir });
                    if (isAir) airCount++; else solidCount++;
                }
            }
            return markers;
        }

        if (slot.IsFenceShot)
        {
            Transform root = FindCategoryRoot(col.transform, "FencesAndHedges") ?? col.transform;
            Bounds cb = col.bounds;
            Vector3 right = root.right; right.y = 0f; if (right.sqrMagnitude < 1e-4f) right = Vector3.right; right.Normalize();
            Vector3 fwd = root.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
            bool rLong = Mathf.Abs(Vector3.Dot(cb.size, right)) >= Mathf.Abs(Vector3.Dot(cb.size, fwd));
            Vector3 longDir = rLong ? right : fwd;
            Vector3 crossDir = rLong ? fwd : right;
            for (int hi = 0; hi < 3; hi++)
            {
                float y = cb.min.y + 0.45f + hi * 0.45f;
                for (int li = -2; li <= 2; li++)
                {
                    Vector3 center = new Vector3(cb.center.x, y, cb.center.z) + longDir * (li * 0.55f);
                    Vector3 origin = center - crossDir * 1.4f;
                    bool blocked = Physics.Raycast(origin, crossDir, out RaycastHit hit, 2.8f, ballisticMask, QueryTriggerInteraction.Ignore);
                    markers.Add(new RayMarker { Start = origin, Hit = blocked ? hit.point : (origin + crossDir * 2.8f), IsAirHit = blocked });
                    if (blocked) airCount++; else solidCount++;
                }
            }
            return markers;
        }

        SilEvalResult eval = EvaluateColliderSilhouette(col, bindings, recordMarkers: true, isVehicle: slot.Category == "Vehicles");
        if (eval.Markers != null)
        {
            for (int i = 0; i < eval.Markers.Count; i++)
            {
                RayMarker m = eval.Markers[i];
                markers.Add(m);
                if (m.IsAirHit) airCount++; else solidCount++;
            }
        }
        return markers;
    }

    private static void PickShotCamera(Collider target, Bounds visualBounds, ShotSlot slot, out Vector3 camPos, out Vector3 lookAt)
    {
        Transform tf = target.transform;
        lookAt = visualBounds.center;
        float radius = Mathf.Max(0.8f, visualBounds.extents.magnitude);
        float baseDist = Mathf.Clamp(Mathf.Max(3.5f, radius * 2.4f), 3.5f, slot.PreferInterior ? 3.5f : 26f);

        Vector3 right = tf.right; right.y = 0f; if (right.sqrMagnitude < 1e-4f) right = Vector3.right; right.Normalize();
        Vector3 fwd = tf.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();

        Vector3[] azimuthDirs = new Vector3[8];
        float startYaw = slot.Side34View ? 60f : 35f;
        for (int i = 0; i < 8; i++)
        {
            float ang = (startYaw + i * 45f) * Mathf.Deg2Rad;
            azimuthDirs[i] = (fwd * Mathf.Cos(ang) + right * Mathf.Sin(ang)).normalized;
        }

        float[] distances = slot.PreferInterior
            ? new[] { 3.4f, 2.8f, 2.3f, 1.85f }
            : new[] { baseDist, Mathf.Max(3.5f, baseDist * 0.78f), Mathf.Max(2.8f, baseDist * 0.60f) };
        float[] elevations = slot.PreferInterior
            ? new[] { 0.45f, 0.72f, 0.25f }
            : new[] { 0.90f + Mathf.Clamp(radius * 0.14f, 0f, 3.2f) };

        Transform targetRoot = FindCategoryRoot(tf, slot.Category) ?? tf;
        bool IsUnobstructed(Vector3 cand, Vector3 look)
        {
            if (Physics.CheckSphere(cand, 0.22f, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (!Physics.Linecast(cand, look, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore)) return true;
            if (hit.collider == target) return true;
            if (hit.collider.transform == targetRoot || hit.collider.transform.IsChildOf(targetRoot)) return true;
            return Vector3.Distance(hit.point, look) <= 0.35f;
        }

        camPos = lookAt + azimuthDirs[0] * distances[0] + Vector3.up * elevations[0];
        for (int ei = 0; ei < elevations.Length; ei++)
        {
            for (int di = 0; di < distances.Length; di++)
            {
                for (int ai = 0; ai < azimuthDirs.Length; ai++)
                {
                    Vector3 cand = lookAt + azimuthDirs[ai] * distances[di] + Vector3.up * elevations[ei];
                    if (IsUnobstructed(cand, lookAt))
                    {
                        camPos = cand;
                        return;
                    }
                }
            }
        }

        // Fallback: choose longest unobstructed ray inside room / near target
        float bestClearDist = -1f;
        Vector3 bestPullback = camPos;
        for (int ai = 0; ai < azimuthDirs.Length; ai++)
        {
            Vector3 dir = (azimuthDirs[ai] + Vector3.up * (slot.PreferInterior ? 0.18f : 0.24f)).normalized;
            float maxRay = distances[0];
            if (Physics.Raycast(lookAt, dir, out RaycastHit wallHit, maxRay, ~0, QueryTriggerInteraction.Ignore))
            {
                float usable = wallHit.distance - 0.35f;
                if (usable > bestClearDist)
                {
                    Vector3 cand = lookAt + dir * Mathf.Max(1.35f, usable);
                    if (!Physics.CheckSphere(cand, 0.18f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        bestClearDist = usable;
                        bestPullback = cand;
                    }
                }
            }
            else
            {
                bestPullback = lookAt + dir * maxRay;
                break;
            }
        }
        camPos = bestPullback;
    }

    private static GameObject BuildDiagnosticOverlay(Collider col, List<SolidMeshBinding> bindings, List<RayMarker> markers, bool isCyan)
    {
        var root = new GameObject("__TempBallisticDiagOverlay") { hideFlags = HideFlags.DontSave };
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        Material wireMat = CreateUnlitMat(unlit, isCyan ? new Color(0.08f, 0.92f, 1.0f, 1f) : new Color(1.0f, 0.90f, 0.08f, 1f));
        Material redMat = CreateUnlitMat(unlit, new Color(1.0f, 0.12f, 0.12f, 1f));
        Material greenMat = CreateUnlitMat(unlit, new Color(0.12f, 1.0f, 0.25f, 1f));

        float scaleRef = Mathf.Clamp(col.bounds.extents.magnitude, 0.6f, 12f);
        float barThick = Mathf.Clamp(scaleRef * 0.018f, 0.018f, 0.085f);
        float sphereDia = Mathf.Clamp(scaleRef * 0.055f, 0.055f, 0.22f);
        float rayThick = barThick * 0.55f;

        if (col is BoxCollider box)
        {
            DrawOrientedBoxWire(root.transform, box.transform, box.center, box.size, barThick, wireMat);
        }
        else if (col is CapsuleCollider cap)
        {
            DrawCapsuleWire(root.transform, cap, barThick, wireMat);
        }
        else if (col is SphereCollider sph)
        {
            DrawSphereWire(root.transform, sph, barThick, wireMat);
        }
        else
        {
            Bounds wb = col.bounds;
            DrawAxisAlignedBoxWire(root.transform, wb, barThick, wireMat);
        }

        // Also outline any additional sibling colliders on the same visual root softly when MeshCollider replaced box
        if (bindings.Count > 0 && col is MeshCollider)
        {
            DrawAxisAlignedBoxWire(root.transform, col.bounds, barThick * 0.85f, wireMat);
        }

        int maxDraw = Math.Min(markers.Count, 64);
        for (int i = 0; i < maxDraw; i++)
        {
            RayMarker m = markers[i];
            Material mat = m.IsAirHit ? redMat : greenMat;
            CreateBar(root.transform, m.Start, m.Hit, rayThick, mat);
            CreateMarkerSphere(root.transform, m.Hit, sphereDia, mat);
        }

        return root;
    }

    private static Material CreateUnlitMat(Shader shader, Color col)
    {
        var m = new Material(shader) { hideFlags = HideFlags.DontSave };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
        if (m.HasProperty("_Color")) m.SetColor("_Color", col);
        return m;
    }

    private static void DrawOrientedBoxWire(Transform parent, Transform tf, Vector3 center, Vector3 size, float thick, Material mat)
    {
        Vector3 e = size * 0.5f;
        Vector3[] c =
        {
            tf.TransformPoint(center + new Vector3(-e.x, -e.y, -e.z)),
            tf.TransformPoint(center + new Vector3( e.x, -e.y, -e.z)),
            tf.TransformPoint(center + new Vector3( e.x, -e.y,  e.z)),
            tf.TransformPoint(center + new Vector3(-e.x, -e.y,  e.z)),
            tf.TransformPoint(center + new Vector3(-e.x,  e.y, -e.z)),
            tf.TransformPoint(center + new Vector3( e.x,  e.y, -e.z)),
            tf.TransformPoint(center + new Vector3( e.x,  e.y,  e.z)),
            tf.TransformPoint(center + new Vector3(-e.x,  e.y,  e.z)),
        };
        DrawCubeEdges(parent, c, thick, mat);
    }

    private static void DrawAxisAlignedBoxWire(Transform parent, Bounds b, float thick, Material mat)
    {
        Vector3 mn = b.min, mx = b.max;
        Vector3[] c =
        {
            new Vector3(mn.x, mn.y, mn.z), new Vector3(mx.x, mn.y, mn.z),
            new Vector3(mx.x, mn.y, mx.z), new Vector3(mn.x, mn.y, mx.z),
            new Vector3(mn.x, mx.y, mn.z), new Vector3(mx.x, mx.y, mn.z),
            new Vector3(mx.x, mx.y, mx.z), new Vector3(mn.x, mx.y, mx.z),
        };
        DrawCubeEdges(parent, c, thick, mat);
    }

    private static void DrawCubeEdges(Transform parent, Vector3[] c, float thick, Material mat)
    {
        int[,] e = { {0,1},{1,2},{2,3},{3,0},{4,5},{5,6},{6,7},{7,4},{0,4},{1,5},{2,6},{3,7} };
        for (int i = 0; i < 12; i++) CreateBar(parent, c[e[i, 0]], c[e[i, 1]], thick, mat);
    }

    private static void DrawCapsuleWire(Transform parent, CapsuleCollider cap, float thick, Material mat)
    {
        Transform tf = cap.transform;
        Vector3 sc = tf.lossyScale;
        Vector3 axis = cap.direction == 0 ? Vector3.right : (cap.direction == 2 ? Vector3.forward : Vector3.up);
        Vector3 u = cap.direction == 0 ? Vector3.up : Vector3.right;
        Vector3 v = cap.direction == 2 ? Vector3.up : Vector3.forward;
        float rScale = cap.direction == 0 ? Mathf.Max(Mathf.Abs(sc.y), Mathf.Abs(sc.z))
            : (cap.direction == 2 ? Mathf.Max(Mathf.Abs(sc.x), Mathf.Abs(sc.y)) : Mathf.Max(Mathf.Abs(sc.x), Mathf.Abs(sc.z)));
        float hScale = cap.direction == 0 ? Mathf.Abs(sc.x) : (cap.direction == 2 ? Mathf.Abs(sc.z) : Mathf.Abs(sc.y));
        float worldR = cap.radius * rScale;
        float worldH = Mathf.Max(worldR * 2f, cap.height * hScale);
        float halfCyl = Mathf.Max(0f, worldH * 0.5f - worldR);

        Vector3 wAxis = tf.TransformDirection(axis).normalized;
        Vector3 wU = tf.TransformDirection(u).normalized;
        Vector3 wV = tf.TransformDirection(v).normalized;
        Vector3 wc = tf.TransformPoint(cap.center);
        Vector3 bot = wc - wAxis * halfCyl;
        Vector3 top = wc + wAxis * halfCyl;

        DrawRing(parent, bot, wU, wV, worldR, 16, thick, mat);
        DrawRing(parent, wc, wU, wV, worldR, 16, thick, mat);
        DrawRing(parent, top, wU, wV, worldR, 16, thick, mat);
        Vector3[] ribDirs = { wU, -wU, wV, -wV };
        for (int i = 0; i < 4; i++)
            CreateBar(parent, bot + ribDirs[i] * worldR, top + ribDirs[i] * worldR, thick, mat);
    }

    private static void DrawSphereWire(Transform parent, SphereCollider sph, float thick, Material mat)
    {
        Vector3 sc = sph.transform.lossyScale;
        float r = sph.radius * Mathf.Max(Mathf.Abs(sc.x), Mathf.Max(Mathf.Abs(sc.y), Mathf.Abs(sc.z)));
        Vector3 c = sph.transform.TransformPoint(sph.center);
        DrawRing(parent, c, Vector3.right, Vector3.forward, r, 16, thick, mat);
        DrawRing(parent, c, Vector3.right, Vector3.up, r, 16, thick, mat);
        DrawRing(parent, c, Vector3.forward, Vector3.up, r, 16, thick, mat);
    }

    private static void DrawRing(Transform parent, Vector3 center, Vector3 u, Vector3 v, float radius, int segs, float thick, Material mat)
    {
        for (int i = 0; i < segs; i++)
        {
            float a0 = (i / (float)segs) * Mathf.PI * 2f;
            float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
            Vector3 p0 = center + (u * Mathf.Cos(a0) + v * Mathf.Sin(a0)) * radius;
            Vector3 p1 = center + (u * Mathf.Cos(a1) + v * Mathf.Sin(a1)) * radius;
            CreateBar(parent, p0, p1, thick, mat);
        }
    }

    private static void CreateBar(Transform parent, Vector3 a, Vector3 b, float thick, Material mat)
    {
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.005f) return;
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.hideFlags = HideFlags.DontSave;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = 0.5f * (a + b);
        go.transform.rotation = Quaternion.LookRotation(d / len);
        go.transform.localScale = new Vector3(thick, thick, len + thick * 0.5f);
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    private static void CreateMarkerSphere(Transform parent, Vector3 pos, float dia, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.hideFlags = HideFlags.DontSave;
        UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * dia;
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    private static void DestroyHierarchyAndMaterials(GameObject root)
    {
        if (root == null) return;
        var mats = new HashSet<Material>();
        foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
            if (mr != null && mr.sharedMaterial != null) mats.Add(mr.sharedMaterial);
        UnityEngine.Object.DestroyImmediate(root);
        foreach (Material m in mats)
            if (m != null) UnityEngine.Object.DestroyImmediate(m);
    }

    private static void RenderShot(Camera cam, Vector3 pos, Vector3 lookAt, string filePath)
    {
        cam.transform.position = pos;
        cam.transform.LookAt(lookAt);
        var rt = new RenderTexture(ShotWidth, ShotHeight, 24, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.DontSave };
        var tex = new Texture2D(ShotWidth, ShotHeight, TextureFormat.RGB24, false) { hideFlags = HideFlags.DontSave };
        try
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, ShotWidth, ShotHeight), 0, 0);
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

    // =========================================================================
    // SILHOUETTE RAY EVALUATION & LOCAL OVERHANG MATH
    // =========================================================================

    private static SilEvalResult EvaluateColliderSilhouette(
        Collider col,
        List<SolidMeshBinding> bindings,
        bool recordMarkers,
        bool isVehicle)
    {
        var res = new SilEvalResult { Markers = recordMarkers ? new List<RayMarker>(48) : null };
        res.MaxOverhang = ComputeLocalOverhangMeters(col, bindings);

        var rays = new List<(Vector3 origin, Vector3 dir, float maxDist, bool isShotHeight)>(96);
        BuildLocalSilhouetteRays(col, isVehicle, rays);

        for (int i = 0; i < rays.Count; i++)
        {
            var r = rays[i];
            if (!TryRaycastColliderLocal(col, r.origin, r.dir, r.maxDist, out float colDist)) continue;
            res.TotalHits++;

            bool hitMesh = false;
            float bestMeshDist = float.MaxValue;
            for (int b = 0; b < bindings.Count; b++)
            {
                if (RaycastSolidBinding(bindings[b], r.origin, r.dir, r.maxDist, out float md) && md < bestMeshDist)
                {
                    bestMeshDist = md;
                    hitMesh = true;
                }
            }

            float gap;
            bool isAir;
            if (!hitMesh)
            {
                isAir = true;
                gap = Mathf.Min(col.bounds.size.magnitude, 2.0f);
            }
            else
            {
                gap = bestMeshDist - colDist;
                isAir = gap > AirHitToleranceMeters;
            }

            if (isAir)
            {
                res.AirHits++;
                if (gap > res.MaxAirGap) res.MaxAirGap = gap;
                if (r.isShotHeight && gap > 0.12f) res.HasShotHeightAirHit = true;
            }

            if (recordMarkers && res.Markers.Count < 60 && (isAir || res.Markers.Count % 2 == 0))
            {
                res.Markers.Add(new RayMarker
                {
                    Start = r.origin,
                    Hit = r.origin + r.dir * colDist,
                    IsAirHit = isAir,
                });
            }
        }

        res.AirHitRatio = res.TotalHits > 0 ? (float)res.AirHits / res.TotalHits : 0f;
        return res;
    }

    private static void BuildLocalSilhouetteRays(
        Collider col,
        bool isVehicle,
        List<(Vector3 origin, Vector3 dir, float maxDist, bool isShotHeight)> rays)
    {
        Transform tf = col.transform;
        Vector3 lCenter;
        Vector3 lSize;
        if (col is BoxCollider box) { lCenter = box.center; lSize = box.size; }
        else if (col is CapsuleCollider cap)
        {
            lCenter = cap.center;
            float d = cap.radius * 2f;
            lSize = cap.direction == 0 ? new Vector3(cap.height, d, d)
                : (cap.direction == 2 ? new Vector3(d, d, cap.height) : new Vector3(d, cap.height, d));
        }
        else if (col is SphereCollider sph) { lCenter = sph.center; lSize = Vector3.one * (sph.radius * 2f); }
        else return;

        Vector3 e = lSize * 0.5f;
        float pad = 0.25f;
        float[] g = { -0.75f, -0.25f, 0.25f, 0.75f };
        Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        for (int ni = 0; ni < normals.Length; ni++)
        {
            Vector3 n = normals[ni];
            Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
            Vector3 v = Vector3.Cross(n, u);
            float nExt = Mathf.Abs(Vector3.Dot(e, n));
            float uExt = Mathf.Abs(Vector3.Dot(e, u));
            float vExt = Mathf.Abs(Vector3.Dot(e, v));
            float maxD = (nExt + pad) * 2.2f * MaxScale(tf.lossyScale);

            for (int ui = 0; ui < g.Length; ui++)
            {
                for (int vi = 0; vi < g.Length; vi++)
                {
                    Vector3 localOrigin = lCenter + n * (nExt + pad) + u * (uExt * g[ui]) + v * (vExt * g[vi]);
                    Vector3 worldOrigin = tf.TransformPoint(localOrigin);
                    Vector3 worldDir = tf.TransformDirection(-n).normalized;
                    rays.Add((worldOrigin, worldDir, maxD, false));
                }
            }
        }

        // Extra horizontal shot-height rays (0.50m, 1.10m, 1.55m above base) for vehicles & cover
        if (isVehicle || lSize.y * Mathf.Abs(tf.lossyScale.y) >= 0.9f)
        {
            Bounds wb = ComputeColliderWorldBounds(col);
            float[] heights = { 0.50f, 1.10f, 1.55f };
            Vector3 right = tf.right; right.y = 0f; if (right.sqrMagnitude < 1e-4f) right = Vector3.right; right.Normalize();
            Vector3 fwd = tf.forward; fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
            float wLen = Mathf.Max(0.4f, Mathf.Abs(Vector3.Dot(wb.size, fwd)));
            float wWid = Mathf.Max(0.4f, Mathf.Abs(Vector3.Dot(wb.size, right)));
            for (int hi = 0; hi < heights.Length; hi++)
            {
                float y = wb.min.y + heights[hi];
                if (y > wb.max.y - 0.05f) continue;
                for (int s = -2; s <= 2; s++)
                {
                    Vector3 ctr = new Vector3(wb.center.x, y, wb.center.z) + fwd * (wLen * 0.18f * s);
                    rays.Add((ctr - right * (wWid * 0.5f + 0.35f), right, wWid + 0.75f, true));
                    rays.Add((ctr + right * (wWid * 0.5f + 0.35f), -right, wWid + 0.75f, true));
                }
            }
        }
    }

    private static float ComputeLocalOverhangMeters(Collider col, List<SolidMeshBinding> bindings)
    {
        if (bindings.Count == 0) return 0f;
        Transform tf = col.transform;
        Bounds solidLocal = default;
        bool hasAny = false;

        int totalVerts = 0;
        for (int b = 0; b < bindings.Count; b++) totalVerts += bindings[b].MeshData.Vertices != null ? bindings[b].MeshData.Vertices.Length : 0;
        bool exactVerts = totalVerts <= MaxVertsForExactLocalBounds;

        for (int b = 0; b < bindings.Count; b++)
        {
            SolidMeshBinding bd = bindings[b];
            if (!bd.MeshData.Valid) continue;
            if (exactVerts)
            {
                Vector3[] verts = bd.MeshData.Vertices;
                for (int vi = 0; vi < verts.Length; vi++)
                {
                    Vector3 lp = tf.InverseTransformPoint(bd.LocalToWorld.MultiplyPoint3x4(verts[vi]));
                    if (!hasAny) { solidLocal = new Bounds(lp, Vector3.zero); hasAny = true; }
                    else solidLocal.Encapsulate(lp);
                }
            }
            else
            {
                Vector3[] corners = bd.MeshData.LocalCornerSamples;
                for (int ci = 0; ci < corners.Length; ci++)
                {
                    Vector3 lp = tf.InverseTransformPoint(bd.LocalToWorld.MultiplyPoint3x4(corners[ci]));
                    if (!hasAny) { solidLocal = new Bounds(lp, Vector3.zero); hasAny = true; }
                    else solidLocal.Encapsulate(lp);
                }
            }
        }

        if (!hasAny) return 0f;

        Vector3 cMin, cMax;
        if (col is BoxCollider box)
        {
            cMin = box.center - box.size * 0.5f;
            cMax = box.center + box.size * 0.5f;
        }
        else if (col is CapsuleCollider cap)
        {
            float d = cap.radius * 2f;
            Vector3 sz = cap.direction == 0 ? new Vector3(cap.height, d, d)
                : (cap.direction == 2 ? new Vector3(d, d, cap.height) : new Vector3(d, cap.height, d));
            cMin = cap.center - sz * 0.5f;
            cMax = cap.center + sz * 0.5f;
        }
        else if (col is SphereCollider sph)
        {
            Vector3 sz = Vector3.one * sph.radius;
            cMin = sph.center - sz;
            cMax = sph.center + sz;
        }
        else return 0f;

        Vector3 sc = AbsVec(tf.lossyScale);
        float ox = Mathf.Max(0f, Mathf.Max(solidLocal.min.x - cMin.x, cMax.x - solidLocal.max.x)) * sc.x;
        float oy = Mathf.Max(0f, Mathf.Max(solidLocal.min.y - cMin.y, cMax.y - solidLocal.max.y)) * sc.y;
        float oz = Mathf.Max(0f, Mathf.Max(solidLocal.min.z - cMin.z, cMax.z - solidLocal.max.z)) * sc.z;
        return Mathf.Max(ox, Mathf.Max(oy, oz));
    }

    private static bool TryRaycastColliderLocal(Collider col, Vector3 worldOrigin, Vector3 worldDir, float maxWorldDist, out float hitWorldDist)
    {
        hitWorldDist = 0f;
        Transform tf = col.transform;
        Vector3 lOrigin = tf.InverseTransformPoint(worldOrigin);
        Vector3 lDirUnnorm = tf.InverseTransformVector(worldDir);
        float lDirLen = lDirUnnorm.magnitude;
        if (lDirLen < 1e-6f) return false;
        Vector3 lDir = lDirUnnorm / lDirLen;
        float maxLocalDist = maxWorldDist * lDirLen;

        bool hit;
        float tLocal = 0f;
        if (col is BoxCollider box)
        {
            hit = IntersectRayAabb(lOrigin, lDir, box.center - box.size * 0.5f, box.center + box.size * 0.5f, maxLocalDist, out tLocal);
        }
        else if (col is SphereCollider sph)
        {
            hit = IntersectRaySphere(lOrigin, lDir, sph.center, sph.radius, maxLocalDist, out tLocal);
        }
        else if (col is CapsuleCollider cap)
        {
            hit = IntersectRayCapsule(lOrigin, lDir, cap.center, cap.direction, cap.radius, cap.height, maxLocalDist, out tLocal);
        }
        else return false;

        if (!hit) return false;
        hitWorldDist = tLocal / lDirLen;
        return hitWorldDist >= 0f && hitWorldDist <= maxWorldDist;
    }

    private static bool IntersectRayAabb(Vector3 ro, Vector3 rd, Vector3 mn, Vector3 mx, float maxDist, out float tHit)
    {
        tHit = 0f;
        float tmin = 0f;
        float tmax = maxDist;
        for (int a = 0; a < 3; a++)
        {
            float o = a == 0 ? ro.x : (a == 1 ? ro.y : ro.z);
            float d = a == 0 ? rd.x : (a == 1 ? rd.y : rd.z);
            float b0 = a == 0 ? mn.x : (a == 1 ? mn.y : mn.z);
            float b1 = a == 0 ? mx.x : (a == 1 ? mx.y : mx.z);
            if (Mathf.Abs(d) < 1e-7f)
            {
                if (o < b0 || o > b1) return false;
            }
            else
            {
                float inv = 1f / d;
                float t0 = (b0 - o) * inv;
                float t1 = (b1 - o) * inv;
                if (t0 > t1) { float tmp = t0; t0 = t1; t1 = tmp; }
                if (t0 > tmin) tmin = t0;
                if (t1 < tmax) tmax = t1;
                if (tmin > tmax) return false;
            }
        }
        tHit = tmin;
        return tmin >= 0f && tmin <= maxDist;
    }

    private static bool IntersectRaySphere(Vector3 ro, Vector3 rd, Vector3 center, float radius, float maxDist, out float tHit)
    {
        tHit = 0f;
        Vector3 oc = ro - center;
        float b = Vector3.Dot(oc, rd);
        float c = Vector3.Dot(oc, oc) - radius * radius;
        float disc = b * b - c;
        if (disc < 0f) return false;
        float sqrtD = Mathf.Sqrt(disc);
        float t = -b - sqrtD;
        if (t < 0f) t = -b + sqrtD;
        if (t < 0f || t > maxDist) return false;
        tHit = t;
        return true;
    }

    private static bool IntersectRayCapsule(Vector3 ro, Vector3 rd, Vector3 center, int dirAxis, float radius, float height, float maxDist, out float tHit)
    {
        tHit = float.MaxValue;
        float halfCyl = Mathf.Max(0f, height * 0.5f - radius);
        Vector3 ax = dirAxis == 0 ? Vector3.right : (dirAxis == 2 ? Vector3.forward : Vector3.up);
        Vector3 pA = center - ax * halfCyl;
        Vector3 pB = center + ax * halfCyl;

        bool any = false;
        if (IntersectRaySphere(ro, rd, pA, radius, maxDist, out float tA) && tA < tHit) { tHit = tA; any = true; }
        if (IntersectRaySphere(ro, rd, pB, radius, maxDist, out float tB) && tB < tHit) { tHit = tB; any = true; }

        if (halfCyl > 1e-4f)
        {
            Vector3 roL = ro - center;
            float rdA = Vector3.Dot(rd, ax);
            float roA = Vector3.Dot(roL, ax);
            Vector3 rdP = rd - ax * rdA;
            Vector3 roP = roL - ax * roA;
            float qa = Vector3.Dot(rdP, rdP);
            if (qa > 1e-7f)
            {
                float qb = 2f * Vector3.Dot(roP, rdP);
                float qc = Vector3.Dot(roP, roP) - radius * radius;
                float disc = qb * qb - 4f * qa * qc;
                if (disc >= 0f)
                {
                    float sd = Mathf.Sqrt(disc);
                    for (int k = 0; k < 2; k++)
                    {
                        float t = k == 0 ? (-qb - sd) / (2f * qa) : (-qb + sd) / (2f * qa);
                        if (t >= 0f && t <= maxDist && t < tHit)
                        {
                            float y = roA + t * rdA;
                            if (Mathf.Abs(y) <= halfCyl) { tHit = t; any = true; }
                        }
                    }
                }
            }
        }
        return any;
    }

    // =========================================================================
    // CACHED MESH BVH & MÖLLER-TRUMBORE INTERSECTION
    // =========================================================================

    private static CachedMeshData GetCachedMesh(Mesh mesh)
    {
        if (mesh == null) return new CachedMeshData { Valid = false };
        if (MeshCache.TryGetValue(mesh, out CachedMeshData cached)) return cached;

        var data = new CachedMeshData();
        try
        {
            Vector3[] verts = mesh.vertices;
            if (verts == null || verts.Length == 0 || mesh.subMeshCount == 0)
            {
                data.Valid = false;
                MeshCache[mesh] = data;
                return data;
            }

            data.Vertices = verts;
            Bounds mb = mesh.bounds;
            Vector3 mn = mb.min, mx = mb.max;
            data.LocalCornerSamples = new[]
            {
                new Vector3(mn.x, mn.y, mn.z), new Vector3(mx.x, mn.y, mn.z),
                new Vector3(mx.x, mn.y, mx.z), new Vector3(mn.x, mn.y, mx.z),
                new Vector3(mn.x, mx.y, mn.z), new Vector3(mx.x, mx.y, mn.z),
                new Vector3(mx.x, mx.y, mx.z), new Vector3(mn.x, mx.y, mx.z),
            };

            data.SubmeshCount = mesh.subMeshCount;
            int totalTris = 0;
            var subIndices = new int[data.SubmeshCount][];
            for (int s = 0; s < data.SubmeshCount; s++)
            {
                if (mesh.GetTopology(s) != MeshTopology.Triangles) { subIndices[s] = Array.Empty<int>(); continue; }
                int[] idx = mesh.GetIndices(s);
                subIndices[s] = idx ?? Array.Empty<int>();
                totalTris += subIndices[s].Length / 3;
            }

            if (totalTris == 0)
            {
                data.Valid = false;
                MeshCache[mesh] = data;
                return data;
            }

            data.TriangleCount = totalTris;
            data.TriA = new Vector3[totalTris];
            data.TriB = new Vector3[totalTris];
            data.TriC = new Vector3[totalTris];
            data.TriSubmesh = new int[totalTris];
            data.TriOrder = new int[totalTris];

            int cursor = 0;
            for (int s = 0; s < data.SubmeshCount; s++)
            {
                int[] idx = subIndices[s];
                for (int i = 0; i + 2 < idx.Length; i += 3)
                {
                    int ia = idx[i], ib = idx[i + 1], ic = idx[i + 2];
                    if (ia < 0 || ib < 0 || ic < 0 || ia >= verts.Length || ib >= verts.Length || ic >= verts.Length)
                        continue;
                    data.TriA[cursor] = verts[ia];
                    data.TriB[cursor] = verts[ib];
                    data.TriC[cursor] = verts[ic];
                    data.TriSubmesh[cursor] = s;
                    data.TriOrder[cursor] = cursor;
                    cursor++;
                }
            }
            data.TriangleCount = cursor;
            if (cursor == 0)
            {
                data.Valid = false;
                MeshCache[mesh] = data;
                return data;
            }

            data.Nodes = new List<MeshBvhNode>(Math.Max(1, cursor / 4));
            BuildBvhNode(data, 0, cursor);
            data.Valid = true;
        }
        catch
        {
            data.Valid = false;
        }

        MeshCache[mesh] = data;
        return data;
    }

    private static int BuildBvhNode(CachedMeshData data, int start, int count)
    {
        var node = new MeshBvhNode { Start = start, Count = count };
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        for (int i = start; i < start + count; i++)
        {
            int ti = data.TriOrder[i];
            EncapsulateTri(ref min, ref max, data.TriA[ti], data.TriB[ti], data.TriC[ti]);
        }
        node.Min = min;
        node.Max = max;
        int myIdx = data.Nodes.Count;
        data.Nodes.Add(node);

        if (count <= 8) return myIdx;

        Vector3 ext = max - min;
        int axis = ext.x >= ext.y && ext.x >= ext.z ? 0 : (ext.y >= ext.z ? 1 : 2);
        float split = axis == 0 ? 0.5f * (min.x + max.x) : (axis == 1 ? 0.5f * (min.y + max.y) : 0.5f * (min.z + max.z));

        int l = start, r = start + count - 1;
        while (l <= r)
        {
            int ti = data.TriOrder[l];
            Vector3 cen = (data.TriA[ti] + data.TriB[ti] + data.TriC[ti]) * 0.3333333f;
            float val = axis == 0 ? cen.x : (axis == 1 ? cen.y : cen.z);
            if (val < split) l++;
            else
            {
                int tmp = data.TriOrder[l];
                data.TriOrder[l] = data.TriOrder[r];
                data.TriOrder[r] = tmp;
                r--;
            }
        }
        int mid = l - start;
        if (mid == 0 || mid == count) mid = count / 2;

        node.Left = BuildBvhNode(data, start, mid);
        node.Right = BuildBvhNode(data, start + mid, count - mid);
        node.Count = 0;
        return myIdx;
    }

    private static void EncapsulateTri(ref Vector3 min, ref Vector3 max, Vector3 a, Vector3 b, Vector3 c)
    {
        if (a.x < min.x) min.x = a.x; if (a.y < min.y) min.y = a.y; if (a.z < min.z) min.z = a.z;
        if (a.x > max.x) max.x = a.x; if (a.y > max.y) max.y = a.y; if (a.z > max.z) max.z = a.z;
        if (b.x < min.x) min.x = b.x; if (b.y < min.y) min.y = b.y; if (b.z < min.z) min.z = b.z;
        if (b.x > max.x) max.x = b.x; if (b.y > max.y) max.y = b.y; if (b.z > max.z) max.z = b.z;
        if (c.x < min.x) min.x = c.x; if (c.y < min.y) min.y = c.y; if (c.z < min.z) min.z = c.z;
        if (c.x > max.x) max.x = c.x; if (c.y > max.y) max.y = c.y; if (c.z > max.z) max.z = c.z;
    }

    private static bool RaycastSolidBinding(SolidMeshBinding bd, Vector3 worldOrigin, Vector3 worldDir, float maxWorldDist, out float hitWorldDist)
    {
        hitWorldDist = float.MaxValue;
        CachedMeshData d = bd.MeshData;
        if (!d.Valid || d.Nodes == null || d.Nodes.Count == 0) return false;

        Vector3 lo = bd.WorldToLocal.MultiplyPoint3x4(worldOrigin);
        Vector3 ldUn = bd.WorldToLocal.MultiplyVector(worldDir);
        float len = ldUn.magnitude;
        if (len < 1e-6f) return false;
        Vector3 ld = ldUn / len;
        float bestLocal = maxWorldDist * len;
        bool any = false;

        int sp = 0;
        BvhStack[sp++] = 0;
        while (sp > 0)
        {
            MeshBvhNode node = d.Nodes[BvhStack[--sp]];
            if (!IntersectRayAabb(lo, ld, node.Min, node.Max, bestLocal, out _)) continue;
            if (node.Count > 0)
            {
                for (int i = node.Start; i < node.Start + node.Count; i++)
                {
                    int ti = d.TriOrder[i];
                    int sm = d.TriSubmesh[ti];
                    if (sm >= bd.SolidSubmeshMask.Length || !bd.SolidSubmeshMask[sm]) continue;
                    if (IntersectMollerTrumboreTwoSided(lo, ld, d.TriA[ti], d.TriB[ti], d.TriC[ti], bestLocal, out float t))
                    {
                        bestLocal = t;
                        any = true;
                    }
                }
            }
            else
            {
                if (sp + 2 < BvhStack.Length)
                {
                    if (node.Left >= 0) BvhStack[sp++] = node.Left;
                    if (node.Right >= 0) BvhStack[sp++] = node.Right;
                }
            }
        }

        if (!any) return false;
        hitWorldDist = bestLocal / len;
        return true;
    }

    private static bool IntersectMollerTrumboreTwoSided(Vector3 ro, Vector3 rd, Vector3 v0, Vector3 v1, Vector3 v2, float maxDist, out float t)
    {
        t = 0f;
        Vector3 e1 = v1 - v0;
        Vector3 e2 = v2 - v0;
        Vector3 pvec = Vector3.Cross(rd, e2);
        float det = Vector3.Dot(e1, pvec);
        if (Mathf.Abs(det) < 1e-7f) return false;
        float invDet = 1f / det;
        Vector3 tvec = ro - v0;
        float u = Vector3.Dot(tvec, pvec) * invDet;
        if (u < -0.0001f || u > 1.0001f) return false;
        Vector3 qvec = Vector3.Cross(tvec, e1);
        float v = Vector3.Dot(rd, qvec) * invDet;
        if (v < -0.0001f || u + v > 1.0001f) return false;
        float dist = Vector3.Dot(e2, qvec) * invDet;
        if (dist < 0f || dist > maxDist) return false;
        t = dist;
        return true;
    }

    // =========================================================================
    // BINDINGS, MATERIALS & CLASSIFICATION HELPERS
    // =========================================================================

    private static List<SolidMeshBinding> CollectSolidBindingsForCollider(Collider col, bool includeParentFallback)
    {
        var list = CollectAllSubtreeBindings(col.transform, excludeLod1Plus: true);
        if (list.Count > 0) return list;

        Transform parent = col.transform.parent;
        if (parent != null && !IsLargeContainer(parent))
        {
            MeshRenderer pmr = parent.GetComponent<MeshRenderer>();
            if (pmr != null && pmr.TryGetComponent(out MeshFilter pmf) && pmf.sharedMesh != null)
            {
                SolidMeshBinding b = TryBuildBinding(pmr, pmf);
                if (b != null) list.Add(b);
            }
            if (list.Count == 0 && includeParentFallback)
            {
                Bounds exp = col.bounds;
                exp.Expand(0.12f);
                MeshRenderer[] sibs = parent.GetComponentsInChildren<MeshRenderer>(false);
                for (int i = 0; i < sibs.Length; i++)
                {
                    if (sibs[i] == null || !sibs[i].enabled || !sibs[i].bounds.Intersects(exp)) continue;
                    if (!sibs[i].TryGetComponent(out MeshFilter smf) || smf.sharedMesh == null) continue;
                    SolidMeshBinding b = TryBuildBinding(sibs[i], smf);
                    if (b != null) list.Add(b);
                }
            }
        }

        if (list.Count == 0)
        {
            GameObject pref = PrefabUtility.GetNearestPrefabInstanceRoot(col.gameObject);
            if (pref != null && pref != col.gameObject && !IsLargeContainer(pref.transform))
                list = CollectAllSubtreeBindings(pref.transform, excludeLod1Plus: true);
        }

        return list;
    }

    private static List<SolidMeshBinding> CollectAllSubtreeBindings(Transform root, bool excludeLod1Plus)
    {
        var excluded = excludeLod1Plus ? CollectLod1PlusRenderers(root) : null;
        var results = new List<SolidMeshBinding>(4);
        MeshRenderer[] rends = root.GetComponentsInChildren<MeshRenderer>(false);
        for (int i = 0; i < rends.Length; i++)
        {
            MeshRenderer mr = rends[i];
            if (mr == null || !mr.enabled) continue;
            if (excluded != null && excluded.Contains(mr)) continue;
            if (!mr.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) continue;
            SolidMeshBinding b = TryBuildBinding(mr, mf);
            if (b != null) results.Add(b);
        }
        return results;
    }

    private static HashSet<Renderer> CollectLod1PlusRenderers(Transform root)
    {
        var lods = root.GetComponentsInChildren<LODGroup>(false);
        if (lods.Length == 0) return null;
        var lod0 = new HashSet<Renderer>();
        var lodOther = new HashSet<Renderer>();
        for (int i = 0; i < lods.Length; i++)
        {
            LOD[] arr = lods[i].GetLODs();
            if (arr == null) continue;
            for (int li = 0; li < arr.Length; li++)
            {
                Renderer[] rs = arr[li].renderers;
                if (rs == null) continue;
                for (int ri = 0; ri < rs.Length; ri++)
                {
                    if (rs[ri] == null) continue;
                    if (li == 0) lod0.Add(rs[ri]);
                    else lodOther.Add(rs[ri]);
                }
            }
        }
        lodOther.ExceptWith(lod0);
        return lodOther;
    }

    private static SolidMeshBinding TryBuildBinding(MeshRenderer mr, MeshFilter mf)
    {
        CachedMeshData md = GetCachedMesh(mf.sharedMesh);
        if (!md.Valid) return null;
        Material[] mats = mr.sharedMaterials;
        var solidMask = new bool[md.SubmeshCount];
        var barkMask = new bool[md.SubmeshCount];
        for (int s = 0; s < md.SubmeshCount; s++)
        {
            Material mat = mats != null && s < mats.Length ? mats[s] : null;
            MaterialInfo info = GetMaterialInfo(mat);
            solidMask[s] = !info.IsAlphaZero && !info.IsNonSolid;
            barkMask[s] = !info.IsAlphaZero && info.IsBark;
        }
        return new SolidMeshBinding
        {
            Transform = mr.transform,
            MeshData = md,
            SolidSubmeshMask = solidMask,
            BarkSubmeshMask = barkMask,
            LocalToWorld = mr.transform.localToWorldMatrix,
            WorldToLocal = mr.transform.worldToLocalMatrix,
        };
    }

    private static MaterialInfo GetMaterialInfo(Material mat)
    {
        if (mat == null || mat.shader == null)
            return new MaterialInfo { IsAlphaZero = true, IsNonSolid = true };
        string key = mat.name + "|" + mat.shader.name;
        if (MatInfoCache.TryGetValue(key, out MaterialInfo cached)) return cached;

        string mn = mat.name ?? string.Empty;
        string sn = mat.shader.name ?? string.Empty;
        bool isTrans = mat.renderQueue >= 3000 || (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") >= 0.5f)
            || sn.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0;
        bool alphaZero = false;
        if (isTrans)
        {
            if (mat.HasProperty("_BaseColor")) alphaZero = mat.GetColor("_BaseColor").a <= 0.01f;
            else if (mat.HasProperty("_Color")) alphaZero = mat.GetColor("_Color").a <= 0.01f;
        }

        bool isNonSolid = isTrans || ContainsAnyIgnoreCase(mn, NonSolidMatTokens)
            || sn.IndexOf("Foliage", StringComparison.OrdinalIgnoreCase) >= 0;
        bool isBark = ContainsAnyIgnoreCase(mn, BarkMatTokens) && !ContainsAnyIgnoreCase(mn, CanopyExcludeTokens);
        var info = new MaterialInfo { IsAlphaZero = alphaZero, IsNonSolid = isNonSolid, IsBark = isBark };
        MatInfoCache[key] = info;
        return info;
    }

    private static Bounds ComputeVisualBounds(List<SolidMeshBinding> bindings, Bounds fallback)
    {
        bool any = false;
        Bounds b = default;
        for (int i = 0; i < bindings.Count; i++)
        {
            SolidMeshBinding bd = bindings[i];
            if (!bd.MeshData.Valid) continue;
            for (int c = 0; c < bd.MeshData.LocalCornerSamples.Length; c++)
            {
                Vector3 wp = bd.LocalToWorld.MultiplyPoint3x4(bd.MeshData.LocalCornerSamples[c]);
                if (!any) { b = new Bounds(wp, Vector3.zero); any = true; }
                else b.Encapsulate(wp);
            }
        }
        return any ? b : fallback;
    }

    private static string ClassifyTransform(Transform tf, Collider col)
    {
        string chain = BuildAncestorSignature(tf);
        if (ContainsAnyIgnoreCase(chain, VehicleTokens)) return "Vehicles";
        if (ContainsAnyIgnoreCase(chain, LootTokens)) return "LootContainers";
        if (ContainsAnyIgnoreCase(chain, FenceHedgeTokens)) return "FencesAndHedges";
        if (ContainsAnyIgnoreCase(chain, GameplayColliderTokens)) return "RailingsAndGameplayColliders";
        if (chain.IndexOf("TreeStump", StringComparison.OrdinalIgnoreCase) < 0 &&
            (chain.IndexOf("Prop_Tree_", StringComparison.OrdinalIgnoreCase) >= 0 || chain.IndexOf("/Tree_", StringComparison.OrdinalIgnoreCase) >= 0 || tf.name.StartsWith("Tree_", StringComparison.OrdinalIgnoreCase)))
            return "Trees";
        if (ContainsAnyIgnoreCase(tf.name, WindowDoorTokens) || ContainsAnyIgnoreCase(GetPrefabAssetName(tf.gameObject), WindowDoorTokens))
            return "WindowsAndDoors";
        if (ContainsAnyIgnoreCase(chain, FurnitureTokens)) return "FurnitureAndInterior";
        if (col != null && IsBuildingShellName(tf.name)) return "OtherStructure";
        if (IsBuildingShellName(tf.name)) return "OtherStructure";
        if (ContainsAnyIgnoreCase(chain, StreetIndustrialTokens)) return "StreetAndIndustrialProps";
        return "OtherStructure";
    }

    private static bool IsBuildingShellName(string name)
    {
        return name.StartsWith("ExtWall_", StringComparison.Ordinal) || name.StartsWith("IntWall_", StringComparison.Ordinal)
            || name.StartsWith("Floor_", StringComparison.Ordinal) || name.StartsWith("Ceiling_", StringComparison.Ordinal)
            || name.StartsWith("Roof_", StringComparison.Ordinal) || name.StartsWith("V6_Floor", StringComparison.Ordinal)
            || name.StartsWith("V6_ExtWall", StringComparison.Ordinal) || name.StartsWith("V6_IntWall", StringComparison.Ordinal)
            || name.StartsWith("V6_Ceiling", StringComparison.Ordinal) || name.StartsWith("V6_Roof", StringComparison.Ordinal)
            || name.StartsWith("V6_Plinth", StringComparison.Ordinal) || name.StartsWith("Roads_", StringComparison.Ordinal)
            || name.StartsWith("Sidewalks_", StringComparison.Ordinal) || name.StartsWith("PavedZone_", StringComparison.Ordinal)
            || name.StartsWith("Walkways_", StringComparison.Ordinal) || name.StartsWith("Driveways_", StringComparison.Ordinal)
            || name.StartsWith("Terraces_", StringComparison.Ordinal) || name.StartsWith("Plazas_", StringComparison.Ordinal)
            || name.StartsWith("Alleys_", StringComparison.Ordinal) || name.StartsWith("CombinedShell", StringComparison.Ordinal);
    }

    private static string BuildAncestorSignature(Transform tf)
    {
        var sb = new StringBuilder(128);
        Transform cur = tf;
        int depth = 0;
        while (cur != null && depth < 5)
        {
            if (IsMapLevelContainer(cur)) break;
            sb.Append('/').Append(cur.name);
            string pn = GetPrefabAssetName(cur.gameObject);
            if (!string.IsNullOrEmpty(pn)) sb.Append('[').Append(pn).Append(']');
            cur = cur.parent;
            depth++;
        }
        return sb.ToString();
    }

    private static Transform FindCategoryRoot(Transform tf, string cat)
    {
        Transform cur = tf;
        Transform best = tf;
        int depth = 0;
        while (cur != null && depth < 5)
        {
            if (IsMapLevelContainer(cur)) break;
            if (ClassifyTransform(cur, null) == cat) best = cur;
            cur = cur.parent;
            depth++;
        }
        return best;
    }

    private static Bounds ComputeColliderWorldBounds(Collider col)
    {
        Transform tf = col.transform;
        if (col is BoxCollider box)
        {
            Vector3 e = box.size * 0.5f;
            Vector3[] c =
            {
                tf.TransformPoint(box.center + new Vector3(-e.x, -e.y, -e.z)),
                tf.TransformPoint(box.center + new Vector3( e.x, -e.y, -e.z)),
                tf.TransformPoint(box.center + new Vector3( e.x, -e.y,  e.z)),
                tf.TransformPoint(box.center + new Vector3(-e.x, -e.y,  e.z)),
                tf.TransformPoint(box.center + new Vector3(-e.x,  e.y, -e.z)),
                tf.TransformPoint(box.center + new Vector3( e.x,  e.y, -e.z)),
                tf.TransformPoint(box.center + new Vector3( e.x,  e.y,  e.z)),
                tf.TransformPoint(box.center + new Vector3(-e.x,  e.y,  e.z)),
            };
            Bounds b = new Bounds(c[0], Vector3.zero);
            for (int i = 1; i < 8; i++) b.Encapsulate(c[i]);
            return b;
        }
        if (col is CapsuleCollider cap)
        {
            float d = cap.radius * 2f;
            Vector3 sz = cap.direction == 0 ? new Vector3(cap.height, d, d)
                : (cap.direction == 2 ? new Vector3(d, d, cap.height) : new Vector3(d, cap.height, d));
            Vector3 sc = AbsVec(tf.lossyScale);
            return new Bounds(tf.TransformPoint(cap.center), new Vector3(sz.x * sc.x, sz.y * sc.y, sz.z * sc.z));
        }
        if (col is SphereCollider sph)
        {
            float d = sph.radius * 2f * MaxScale(tf.lossyScale);
            return new Bounds(tf.TransformPoint(sph.center), new Vector3(d, d, d));
        }
        return col.bounds;
    }

    private static string ResolveAssetKey(GameObject go)
    {
        string pref = GetPrefabAssetName(go);
        if (!string.IsNullOrEmpty(pref)) return pref;
        if (go.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) return mf.sharedMesh.name;
        string n = go.name;
        int idx = n.IndexOf('_');
        if (idx > 0 && idx + 1 < n.Length)
        {
            int idx2 = n.IndexOf('_', idx + 1);
            if (idx2 > idx) return n.Substring(0, idx2);
        }
        return n;
    }

    private static bool ShouldIgnoreCollider(Collider col)
    {
        if (ContainsAnyIgnoreCase(col.gameObject.name, IgnoredColliderTokens)) return true;
        if (col.transform.parent != null && ContainsAnyIgnoreCase(col.transform.parent.name, IgnoredColliderTokens)) return true;
        return false;
    }

    private static bool IsSkippedForXRay(string mapName, Transform tf, string path, MeshRenderer mr)
    {
        if (string.Equals(mapName, "Hub_Bunker", StringComparison.OrdinalIgnoreCase)
            && path.IndexOf("BunkerDiorama", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        string n = tf.name;
        if (ContainsAnyIgnoreCase(path, XRayDecoExcludeTokens)) return true;
        string prefabName = GetPrefabAssetName(tf.gameObject);
        string parentPrefabName = tf.parent != null ? GetPrefabAssetName(tf.parent.gameObject) : string.Empty;
        if (ContainsAnyIgnoreCase(prefabName, XRayDecoExcludeTokens) || ContainsAnyIgnoreCase(parentPrefabName, XRayDecoExcludeTokens)) return true;
        if (n.IndexOf("Sign", StringComparison.OrdinalIgnoreCase) >= 0 && n.IndexOf("Gantry", StringComparison.OrdinalIgnoreCase) < 0) return true;
        if (path.IndexOf("PoiDoor_", StringComparison.Ordinal) >= 0 && !IsOpaquePoiDoorPath(path)) return true;

        if (mr != null && path.IndexOf("PoiDoor_", StringComparison.Ordinal) >= 0)
        {
            Material[] mats = mr.sharedMaterials;
            bool anyOpaque = false;
            if (mats != null)
            {
                for (int i = 0; i < mats.Length; i++)
                {
                    MaterialInfo info = GetMaterialInfo(mats[i]);
                    if (!info.IsAlphaZero && !info.IsNonSolid) { anyOpaque = true; break; }
                }
            }
            if (!anyOpaque) return true;
        }

        return false;
    }

    private static bool IsOpaquePoiDoorPath(string path)
    {
        return path.IndexOf("PoiDoor_", StringComparison.Ordinal) >= 0
            && path.IndexOf("auto_slide_glass", StringComparison.OrdinalIgnoreCase) < 0
            && path.IndexOf("glass_alu_double", StringComparison.OrdinalIgnoreCase) < 0
            && path.IndexOf("tent_vestibule", StringComparison.OrdinalIgnoreCase) < 0;
    }

    private static bool IsLowLodSibling(Transform t)
    {
        string n = t.name;
        if (!(n.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase)
            || n.EndsWith("_LOD3", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        Transform parent = t.parent;
        if (parent == null) return false;
        string baseName = n.Substring(0, n.Length - 5);
        return parent.Find(baseName + "_LOD0") != null || parent.Find(baseName) != null;
    }

    // =========================================================================
    // ROLLUPS, AGGREGATES & FORMATTING
    // =========================================================================

    private static FbxAgg GetOrCreateFbxAgg(
        Dictionary<string, FbxAgg> dict,
        string assetKey,
        string category,
        string colliderType,
        string mapName,
        string samplePath,
        List<SolidMeshBinding> bindings)
    {
        string key = category + "|" + assetKey;
        if (!dict.TryGetValue(key, out FbxAgg agg))
        {
            agg = new FbxAgg { AssetKey = assetKey, Category = category, SamplePath = samplePath };
            dict[key] = agg;
        }
        agg.InstanceCount++;
        agg.ColliderTypes.Add(colliderType);
        agg.MapsSeen.Add(mapName);

        int tris = 0;
        int subs = 0;
        for (int b = 0; b < bindings.Count; b++)
        {
            SolidMeshBinding bd = bindings[b];
            if (bd.MeshData.Valid)
            {
                tris += bd.MeshData.TriangleCount;
                subs += bd.MeshData.SubmeshCount;
            }
            if (bd.Transform != null && bd.Transform.TryGetComponent(out MeshRenderer mr) && mr.sharedMaterials != null)
            {
                for (int mi = 0; mi < mr.sharedMaterials.Length && agg.MaterialNames.Count < 12; mi++)
                    if (mr.sharedMaterials[mi] != null) agg.MaterialNames.Add(mr.sharedMaterials[mi].name);
            }
        }
        if (tris > agg.MeshTriangles) agg.MeshTriangles = tris;
        if (subs > agg.SubmeshCount) agg.SubmeshCount = subs;
        return agg;
    }

    private static void UpdateAggWithEval(FbxAgg agg, SilEvalResult eval)
    {
        UpdateAggRatioOnly(agg, eval.AirHitRatio);
        if (eval.MaxOverhang > agg.MaxOverhangMeters) agg.MaxOverhangMeters = eval.MaxOverhang;
    }

    private static void UpdateAggRatioOnly(FbxAgg agg, float ratio)
    {
        agg.AirHitRatioSum += ratio;
        agg.AirHitRatioSamples++;
        if (ratio > agg.MaxAirHitRatio) agg.MaxAirHitRatio = ratio;
    }

    private static Dictionary<string, CategoryCount> InitCategoryMap()
    {
        var d = new Dictionary<string, CategoryCount>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < CatOrder.Length; i++)
            d[CatOrder[i]] = new CategoryCount { category = CatOrder[i] };
        return d;
    }

    private static void RecordFinding(
        MapReport mapRep,
        Dictionary<string, CategoryCount> catMap,
        string mapName,
        string checkId,
        string category,
        string assetKey,
        string path,
        string colliderType,
        string layerName,
        Vector3 pos,
        int totalRaysHit,
        int airHits,
        float airHitRatio,
        float maxAirGap,
        float maxOverhang,
        string detail)
    {
        mapRep.totalFindings++;
        if (!catMap.TryGetValue(category, out CategoryCount cc))
        {
            cc = new CategoryCount { category = category };
            catMap[category] = cc;
        }
        cc.totalFindings++;
        switch (checkId)
        {
            case "ShootingAlphaWall":
            case "ShootingAlphaWall_NoMesh":
            case "MetalWallOverTopBlocked": cc.airWallCount++; break;
            case "TightBoundsOverhang": cc.overhangCount++; break;
            case "XRay_UncoveredSolidMesh":
            case "XRay_SolidExteriorWall":
            case "SolidFenceXRay": cc.xrayCount++; break;
            case "FenceHedgeBallisticWall": cc.fenceOrHedgeBlockedCount++; break;
            case "TreeTrunkCapsuleMismatch":
            case "TreeCanopySolidCollider": cc.treeMismatchCount++; break;
            case "BlockedDoorOpening":
            case "BlockedWindowOpening": cc.windowDoorBlockedCount++; break;
            case "GameplayAirTrap": cc.gameplayAirTrapCount++; break;
        }

        if (mapRep.findings.Count >= MaxFindingsStoredPerMap)
        {
            mapRep.findingsTruncatedCount++;
            return;
        }

        mapRep.findings.Add(new BallisticFinding
        {
            mapName = mapName,
            checkId = checkId,
            category = category,
            assetKey = assetKey,
            path = path,
            colliderType = colliderType,
            layerName = layerName,
            x = Round4(pos.x), y = Round4(pos.y), z = Round4(pos.z),
            totalRaysHit = totalRaysHit,
            airHits = airHits,
            airHitRatio = Round4(airHitRatio),
            maxAirGapMeters = Round4(maxAirGap),
            maxOverhangMeters = Round4(maxOverhang),
            detail = detail,
        });
    }

    private static List<CategoryCount> BuildSortedCategories(Dictionary<string, CategoryCount> catMap)
    {
        var list = new List<CategoryCount>(CatOrder.Length);
        for (int i = 0; i < CatOrder.Length; i++)
            if (catMap.TryGetValue(CatOrder[i], out CategoryCount cc))
                list.Add(cc);
        return list;
    }

    private static void BuildGlobalRollups(BallisticAuditReport report, Dictionary<string, FbxAgg> fbxAggs)
    {
        var globalCats = InitCategoryMap();
        for (int m = 0; m < report.maps.Count; m++)
        {
            MapReport mr = report.maps[m];
            report.totalFindings += mr.totalFindings;
            report.totalAirWalls += mr.airWallFindings;
            report.totalOverhangs += mr.overhangFindings;
            report.totalXRays += mr.xrayFindings;
            report.totalFenceHedgeBlocked += mr.fenceHedgeBallisticBlocked;
            report.totalTreeMismatches += mr.treesMismatch + mr.treesCanopySolid;
            report.totalWindowDoorBlocked += mr.windowsBlocked + mr.doorsBlocked;
            report.totalGameplayAirTraps += mr.gameplayAirTraps;

            for (int c = 0; c < mr.categories.Count; c++)
            {
                CategoryCount src = mr.categories[c];
                if (!globalCats.TryGetValue(src.category, out CategoryCount dst)) continue;
                dst.totalFindings += src.totalFindings;
                dst.airWallCount += src.airWallCount;
                dst.overhangCount += src.overhangCount;
                dst.xrayCount += src.xrayCount;
                dst.fenceOrHedgeBlockedCount += src.fenceOrHedgeBlockedCount;
                dst.treeMismatchCount += src.treeMismatchCount;
                dst.windowDoorBlockedCount += src.windowDoorBlockedCount;
                dst.gameplayAirTrapCount += src.gameplayAirTrapCount;
            }
        }

        CategoryCount rtCat = globalCats["RuntimePrefabs"];
        rtCat.totalFindings += report.runtimePrefabs.problemFindings;
        report.totalFindings += report.runtimePrefabs.problemFindings;
        report.globalCategories = BuildSortedCategories(globalCats);

        report.fbxProblemClasses = fbxAggs.Values
            .OrderByDescending(a => a.ProblemInstanceCount)
            .ThenByDescending(a => a.MaxAirHitRatio)
            .ThenByDescending(a => a.InstanceCount)
            .Select(a => new FbxProblemClassSummary
            {
                assetKey = a.AssetKey,
                category = a.Category,
                instanceCount = a.InstanceCount,
                problemInstanceCount = a.ProblemInstanceCount,
                meshTriangles = a.MeshTriangles,
                submeshCount = a.SubmeshCount,
                materialNames = a.MaterialNames.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(),
                colliderTypes = a.ColliderTypes.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(),
                avgAirHitRatio = a.AirHitRatioSamples > 0 ? Round4((float)(a.AirHitRatioSum / a.AirHitRatioSamples)) : 0f,
                maxAirHitRatio = Round4(a.MaxAirHitRatio),
                maxOverhangMeters = Round4(a.MaxOverhangMeters),
                mapsSeen = a.MapsSeen.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(),
                samplePath = a.SamplePath,
            })
            .ToList();
    }

    private static string FormatCompactSummary(BallisticAuditReport report, VisualBoundsDiffReport visualDiff)
    {
        var sb = new StringBuilder();
        sb.AppendFormat(CultureInfo.InvariantCulture,
            "MapBallisticColliderDiagnosticRunner ({0}) -> {1} | MovementOnly={2} (exists={3})\n",
            report.runMode, report.outputDir, report.movementOnlyLayerIndex, report.movementOnlyLayerExists);
        sb.AppendFormat(CultureInfo.InvariantCulture,
            "TOTAL findings={0} | AirWalls={1} | Overhang={2} | XRay={3} | FenceHedge={4} | Trees={5} | WinDoor={6} | GameplayTraps={7} | RuntimePrefabs={8}\n",
            report.totalFindings, report.totalAirWalls, report.totalOverhangs, report.totalXRays,
            report.totalFenceHedgeBlocked, report.totalTreeMismatches, report.totalWindowDoorBlocked,
            report.totalGameplayAirTraps, report.runtimePrefabs.problemFindings);

        for (int i = 0; i < report.maps.Count; i++)
        {
            MapReport m = report.maps[i];
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "  {0}: findings={1} (air={2}, over={3}, xray={4}, fence={5}/{6}, tree={7}/{8}, win={9}/{10}, door={11}/{12}, gpTrap={13}) | PhysX Box={14} Mesh={15}({16}tris, max={17}) Cap={18} MovOnly={19}\n",
                m.mapName, m.totalFindings, m.airWallFindings, m.overhangFindings, m.xrayFindings,
                m.fenceHedgeBallisticBlocked, m.fenceHedgeChecked, m.treesMismatch + m.treesCanopySolid, m.treesChecked,
                m.windowsBlocked, m.windowsChecked, m.doorsBlocked, m.doorsChecked, m.gameplayAirTraps,
                m.physx.boxColliderCount, m.physx.meshColliderCount, m.physx.meshColliderTotalTriangles,
                m.physx.maxTrianglesOnSingleMeshCollider, m.physx.capsuleColliderCount, m.physx.movementOnlyColliderCount);
        }

        sb.Append("  Categories: ");
        var parts = new List<string>();
        for (int i = 0; i < report.globalCategories.Count; i++)
        {
            CategoryCount c = report.globalCategories[i];
            if (c.totalFindings > 0 || c.category != "OtherStructure")
                parts.Add($"{c.category}={c.totalFindings}");
        }
        sb.Append(string.Join(", ", parts));
        sb.AppendFormat(CultureInfo.InvariantCulture, "\n  Screenshots={0}/{1}",
            report.screenshots.Count(s => s.captured), report.screenshots.Count);
        if (visualDiff != null)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "\n  VisualSizeInvariant={0}, maxScaleDelta={1:F4}, maxSizeDelta={2:F4}, scaleHashesMatch={3}, boundsHashesMatch={4}, maps={5} (missing={6})",
                visualDiff.visualSizeInvariant,
                visualDiff.maxScaleDelta,
                visualDiff.maxSizeDelta,
                visualDiff.allScaleHashesMatch,
                visualDiff.allBoundsHashesMatch,
                visualDiff.mapsCompared,
                visualDiff.mapsMissingInBaseline);
        }
        return sb.ToString();
    }

    // =========================================================================
    // SMALL UTILITIES & MINI JSON
    // =========================================================================

    // =========================================================================
    // MANUAL DETERMINISTIC JSON WRITERS / PARSERS (dynamic Roslyn-safe)
    // =========================================================================

    private static string SerializeAuditReportJson(BallisticAuditReport r)
    {
        var sb = new StringBuilder(65536);
        sb.Append("{\n");
        AppendKvStr(sb, 1, "runMode", r.runMode, true);
        AppendKvStr(sb, 1, "capturedAtUtc", r.capturedAtUtc, true);
        AppendKvStr(sb, 1, "outputDir", r.outputDir, true);
        AppendKvInt(sb, 1, "movementOnlyLayerIndex", r.movementOnlyLayerIndex, true);
        AppendKvBool(sb, 1, "movementOnlyLayerExists", r.movementOnlyLayerExists, true);
        AppendKvInt(sb, 1, "ballisticMask", r.ballisticMask, true);
        AppendKvInt(sb, 1, "totalFindings", r.totalFindings, true);
        AppendKvInt(sb, 1, "totalAirWalls", r.totalAirWalls, true);
        AppendKvInt(sb, 1, "totalOverhangs", r.totalOverhangs, true);
        AppendKvInt(sb, 1, "totalXRays", r.totalXRays, true);
        AppendKvInt(sb, 1, "totalFenceHedgeBlocked", r.totalFenceHedgeBlocked, true);
        AppendKvInt(sb, 1, "totalTreeMismatches", r.totalTreeMismatches, true);
        AppendKvInt(sb, 1, "totalWindowDoorBlocked", r.totalWindowDoorBlocked, true);
        AppendKvInt(sb, 1, "totalGameplayAirTraps", r.totalGameplayAirTraps, true);

        AppendIndent(sb, 1); sb.Append("\"globalCategories\": ");
        AppendCategoryArray(sb, 1, r.globalCategories); sb.Append(",\n");

        AppendIndent(sb, 1); sb.Append("\"maps\": [\n");
        for (int i = 0; i < r.maps.Count; i++)
        {
            MapReport m = r.maps[i];
            AppendIndent(sb, 2); sb.Append("{\n");
            AppendKvStr(sb, 3, "mapName", m.mapName, true);
            AppendKvStr(sb, 3, "scenePath", m.scenePath, true);
            AppendIndent(sb, 3); sb.Append("\"physx\": {\n");
            AppendKvInt(sb, 4, "boxColliderCount", m.physx.boxColliderCount, true);
            AppendKvInt(sb, 4, "meshColliderCount", m.physx.meshColliderCount, true);
            AppendKvInt(sb, 4, "meshColliderConvexCount", m.physx.meshColliderConvexCount, true);
            AppendKvInt(sb, 4, "meshColliderConcaveCount", m.physx.meshColliderConcaveCount, true);
            AppendKvInt(sb, 4, "capsuleColliderCount", m.physx.capsuleColliderCount, true);
            AppendKvInt(sb, 4, "sphereColliderCount", m.physx.sphereColliderCount, true);
            AppendKvInt(sb, 4, "triggerColliderCount", m.physx.triggerColliderCount, true);
            AppendKvInt(sb, 4, "movementOnlyColliderCount", m.physx.movementOnlyColliderCount, true);
            AppendKvLong(sb, 4, "meshColliderTotalTriangles", m.physx.meshColliderTotalTriangles, true);
            AppendKvInt(sb, 4, "maxTrianglesOnSingleMeshCollider", m.physx.maxTrianglesOnSingleMeshCollider, true);
            AppendKvStr(sb, 4, "maxMeshColliderPath", m.physx.maxMeshColliderPath, false);
            AppendIndent(sb, 3); sb.Append("},\n");
            AppendKvInt(sb, 3, "totalFindings", m.totalFindings, true);
            AppendKvInt(sb, 3, "airWallFindings", m.airWallFindings, true);
            AppendKvInt(sb, 3, "overhangFindings", m.overhangFindings, true);
            AppendKvInt(sb, 3, "xrayFindings", m.xrayFindings, true);
            AppendKvInt(sb, 3, "fenceHedgeChecked", m.fenceHedgeChecked, true);
            AppendKvInt(sb, 3, "fenceHedgeBallisticBlocked", m.fenceHedgeBallisticBlocked, true);
            AppendKvInt(sb, 3, "fenceHedgeMovementOpen", m.fenceHedgeMovementOpen, true);
            AppendKvInt(sb, 3, "treesChecked", m.treesChecked, true);
            AppendKvInt(sb, 3, "treesMismatch", m.treesMismatch, true);
            AppendKvInt(sb, 3, "treesCanopySolid", m.treesCanopySolid, true);
            AppendKvInt(sb, 3, "windowsChecked", m.windowsChecked, true);
            AppendKvInt(sb, 3, "windowsBlocked", m.windowsBlocked, true);
            AppendKvInt(sb, 3, "doorsChecked", m.doorsChecked, true);
            AppendKvInt(sb, 3, "doorsBlocked", m.doorsBlocked, true);
            AppendKvInt(sb, 3, "solidWallsChecked", m.solidWallsChecked, true);
            AppendKvInt(sb, 3, "solidWallsXRay", m.solidWallsXRay, true);
            AppendKvInt(sb, 3, "gameplayCollidersChecked", m.gameplayCollidersChecked, true);
            AppendKvInt(sb, 3, "gameplayAirTraps", m.gameplayAirTraps, true);
            AppendKvInt(sb, 3, "findingsTruncatedCount", m.findingsTruncatedCount, true);
            AppendIndent(sb, 3); sb.Append("\"categories\": ");
            AppendCategoryArray(sb, 3, m.categories); sb.Append(",\n");
            List<BallisticFinding> topFindings = SelectTopFindingsPerMap(m.findings, 200);
            AppendIndent(sb, 3); sb.Append("\"findings\": ");
            AppendFindingArray(sb, 3, topFindings); sb.Append("\n");
            AppendIndent(sb, 2); sb.Append(i + 1 < r.maps.Count ? "},\n" : "}\n");
        }
        AppendIndent(sb, 1); sb.Append("],\n");

        AppendIndent(sb, 1); sb.Append("\"runtimePrefabs\": {\n");
        AppendKvInt(sb, 2, "prefabsScanned", r.runtimePrefabs.prefabsScanned, true);
        AppendKvInt(sb, 2, "propsScanned", r.runtimePrefabs.propsScanned, true);
        AppendKvInt(sb, 2, "itemsScanned", r.runtimePrefabs.itemsScanned, true);
        AppendKvInt(sb, 2, "enemiesScanned", r.runtimePrefabs.enemiesScanned, true);
        AppendKvInt(sb, 2, "collidersChecked", r.runtimePrefabs.collidersChecked, true);
        AppendKvInt(sb, 2, "enemyHitboxesSkipped", r.runtimePrefabs.enemyHitboxesSkipped, true);
        AppendKvInt(sb, 2, "problemFindings", r.runtimePrefabs.problemFindings, true);
        AppendIndent(sb, 2); sb.Append("\"findings\": ");
        AppendFindingArray(sb, 2, SelectTopFindingsPerMap(r.runtimePrefabs.findings, 200)); sb.Append("\n");
        AppendIndent(sb, 1); sb.Append("},\n");

        AppendIndent(sb, 1); sb.Append("\"fbxProblemClasses\": [\n");
        for (int i = 0; i < r.fbxProblemClasses.Count; i++)
        {
            FbxProblemClassSummary f = r.fbxProblemClasses[i];
            AppendIndent(sb, 2); sb.Append("{\n");
            AppendKvStr(sb, 3, "assetKey", f.assetKey, true);
            AppendKvStr(sb, 3, "category", f.category, true);
            AppendKvInt(sb, 3, "instanceCount", f.instanceCount, true);
            AppendKvInt(sb, 3, "problemInstanceCount", f.problemInstanceCount, true);
            AppendKvInt(sb, 3, "meshTriangles", f.meshTriangles, true);
            AppendKvInt(sb, 3, "submeshCount", f.submeshCount, true);
            AppendIndent(sb, 3); sb.Append("\"materialNames\": "); AppendStringArray(sb, f.materialNames); sb.Append(",\n");
            AppendIndent(sb, 3); sb.Append("\"colliderTypes\": "); AppendStringArray(sb, f.colliderTypes); sb.Append(",\n");
            AppendKvFloat(sb, 3, "avgAirHitRatio", f.avgAirHitRatio, true);
            AppendKvFloat(sb, 3, "maxAirHitRatio", f.maxAirHitRatio, true);
            AppendKvFloat(sb, 3, "maxOverhangMeters", f.maxOverhangMeters, true);
            AppendIndent(sb, 3); sb.Append("\"mapsSeen\": "); AppendStringArray(sb, f.mapsSeen); sb.Append(",\n");
            AppendKvStr(sb, 3, "samplePath", f.samplePath, false);
            AppendIndent(sb, 2); sb.Append(i + 1 < r.fbxProblemClasses.Count ? "},\n" : "}\n");
        }
        AppendIndent(sb, 1); sb.Append("],\n");

        AppendIndent(sb, 1); sb.Append("\"screenshots\": ");
        AppendScreenshotMetaArray(sb, 1, r.screenshots); sb.Append("\n");
        sb.Append("}\n");
        return sb.ToString();
    }

    private static string SerializeVisualSnapshotJson(VisualBoundsSnapshotFile v)
    {
        var sb = new StringBuilder(65536);
        sb.Append("{\n");
        AppendKvStr(sb, 1, "runMode", v.runMode, true);
        AppendKvStr(sb, 1, "capturedAtUtc", v.capturedAtUtc, true);
        AppendIndent(sb, 1); sb.Append("\"maps\": [\n");
        for (int i = 0; i < v.maps.Count; i++)
        {
            MapVisualSnapshot m = v.maps[i];
            AppendIndent(sb, 2); sb.Append("{\n");
            AppendKvStr(sb, 3, "mapName", m.mapName, true);
            AppendKvInt(sb, 3, "allRenderersCount", m.allRenderersCount, true);
            AppendKvDouble(sb, 3, "sumScaleX", m.sumScaleX, true);
            AppendKvDouble(sb, 3, "sumScaleY", m.sumScaleY, true);
            AppendKvDouble(sb, 3, "sumScaleZ", m.sumScaleZ, true);
            AppendKvDouble(sb, 3, "sumSizeX", m.sumSizeX, true);
            AppendKvDouble(sb, 3, "sumSizeY", m.sumSizeY, true);
            AppendKvDouble(sb, 3, "sumSizeZ", m.sumSizeZ, true);
            AppendKvStr(sb, 3, "allRenderersScaleHash", m.allRenderersScaleHash, true);
            AppendKvStr(sb, 3, "allRenderersBoundsHash", m.allRenderersBoundsHash, true);
            AppendKvInt(sb, 3, "entriesStored", m.entriesStored, true);
            AppendIndent(sb, 3); sb.Append("\"categories\": [\n");
            for (int c = 0; c < m.categories.Count; c++)
            {
                VisualCategorySnapshot vc = m.categories[c];
                AppendIndent(sb, 4); sb.Append("{\n");
                AppendKvStr(sb, 5, "category", vc.category, true);
                AppendKvInt(sb, 5, "count", vc.count, true);
                AppendKvDouble(sb, 5, "sumScaleX", vc.sumScaleX, true);
                AppendKvDouble(sb, 5, "sumScaleY", vc.sumScaleY, true);
                AppendKvDouble(sb, 5, "sumScaleZ", vc.sumScaleZ, true);
                AppendKvDouble(sb, 5, "sumSizeX", vc.sumSizeX, true);
                AppendKvDouble(sb, 5, "sumSizeY", vc.sumSizeY, true);
                AppendKvDouble(sb, 5, "sumSizeZ", vc.sumSizeZ, true);
                AppendKvStr(sb, 5, "scaleHash", vc.scaleHash, true);
                AppendKvStr(sb, 5, "boundsHash", vc.boundsHash, false);
                AppendIndent(sb, 4); sb.Append(c + 1 < m.categories.Count ? "},\n" : "}\n");
            }
            AppendIndent(sb, 3); sb.Append("],\n");
            AppendIndent(sb, 3); sb.Append("\"entries\": [\n");
            for (int e = 0; e < m.entries.Count; e++)
            {
                VisualEntry ve = m.entries[e];
                AppendIndent(sb, 4);
                sb.Append("{\"path\":"); AppendJsonStr(sb, ve.path);
                sb.Append(",\"cat\":"); AppendJsonStr(sb, ve.cat);
                sb.Append(",\"sx\":"); AppendJsonFloat(sb, ve.sx);
                sb.Append(",\"sy\":"); AppendJsonFloat(sb, ve.sy);
                sb.Append(",\"sz\":"); AppendJsonFloat(sb, ve.sz);
                sb.Append(",\"bx\":"); AppendJsonFloat(sb, ve.bx);
                sb.Append(",\"by\":"); AppendJsonFloat(sb, ve.by);
                sb.Append(",\"bz\":"); AppendJsonFloat(sb, ve.bz);
                sb.Append(",\"cx\":"); AppendJsonFloat(sb, ve.cx);
                sb.Append(",\"cy\":"); AppendJsonFloat(sb, ve.cy);
                sb.Append(",\"cz\":"); AppendJsonFloat(sb, ve.cz);
                sb.Append(e + 1 < m.entries.Count ? "},\n" : "}\n");
            }
            AppendIndent(sb, 3); sb.Append("]\n");
            AppendIndent(sb, 2); sb.Append(i + 1 < v.maps.Count ? "},\n" : "}\n");
        }
        AppendIndent(sb, 1); sb.Append("]\n");
        sb.Append("}\n");
        return sb.ToString();
    }

    private static VisualBoundsDiffReport ComputeVisualBoundsDiff(
        string baselinePath,
        string afterFixPath,
        VisualBoundsSnapshotFile afterFixSnap)
    {
        var diff = new VisualBoundsDiffReport
        {
            baselinePath = baselinePath,
            afterFixPath = afterFixPath,
            allScaleHashesMatch = true,
            allBoundsHashesMatch = true,
            visualSizeInvariant = true,
        };

        if (!(MiniJson.Parse(File.ReadAllText(baselinePath)) is Dictionary<string, object> baseRoot)
            || !(GetDictVal(baseRoot, "maps") is List<object> baseMaps))
        {
            diff.visualSizeInvariant = false;
            diff.allScaleHashesMatch = false;
            diff.allBoundsHashesMatch = false;
            return diff;
        }

        var baseByMap = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < baseMaps.Count; i++)
        {
            if (!(baseMaps[i] is Dictionary<string, object> bm)) continue;
            string mn = Convert.ToString(GetDictVal(bm, "mapName"), CultureInfo.InvariantCulture) ?? string.Empty;
            if (!string.IsNullOrEmpty(mn)) baseByMap[mn] = bm;
        }

        for (int mi = 0; mi < afterFixSnap.maps.Count; mi++)
        {
            MapVisualSnapshot am = afterFixSnap.maps[mi];
            var md = new VisualMapDiff { mapName = am.mapName, afterFixCount = am.allRenderersCount };
            diff.maps.Add(md);

            if (!baseByMap.TryGetValue(am.mapName, out Dictionary<string, object> bm))
            {
                md.foundInBaseline = false;
                md.invariant = false;
                diff.mapsMissingInBaseline++;
                diff.visualSizeInvariant = false;
                diff.allScaleHashesMatch = false;
                diff.allBoundsHashesMatch = false;
                continue;
            }

            diff.mapsCompared++;
            md.foundInBaseline = true;
            md.baselineCount = Mathf.RoundToInt(ToFloat(GetDictVal(bm, "allRenderersCount")));
            md.countDelta = am.allRenderersCount - md.baselineCount;

            string baseScaleHash = Convert.ToString(GetDictVal(bm, "allRenderersScaleHash"), CultureInfo.InvariantCulture) ?? string.Empty;
            string baseBoundsHash = Convert.ToString(GetDictVal(bm, "allRenderersBoundsHash"), CultureInfo.InvariantCulture) ?? string.Empty;
            md.scaleHashMatch = string.Equals(baseScaleHash, am.allRenderersScaleHash, StringComparison.OrdinalIgnoreCase);
            md.boundsHashMatch = string.Equals(baseBoundsHash, am.allRenderersBoundsHash, StringComparison.OrdinalIgnoreCase);
            if (!md.scaleHashMatch) diff.allScaleHashesMatch = false;
            if (!md.boundsHashMatch) diff.allBoundsHashesMatch = false;

            md.sumScaleDeltaX = Math.Round(am.sumScaleX - ToDouble(GetDictVal(bm, "sumScaleX")), 6);
            md.sumScaleDeltaY = Math.Round(am.sumScaleY - ToDouble(GetDictVal(bm, "sumScaleY")), 6);
            md.sumScaleDeltaZ = Math.Round(am.sumScaleZ - ToDouble(GetDictVal(bm, "sumScaleZ")), 6);
            md.sumSizeDeltaX = Math.Round(am.sumSizeX - ToDouble(GetDictVal(bm, "sumSizeX")), 6);
            md.sumSizeDeltaY = Math.Round(am.sumSizeY - ToDouble(GetDictVal(bm, "sumSizeY")), 6);
            md.sumSizeDeltaZ = Math.Round(am.sumSizeZ - ToDouble(GetDictVal(bm, "sumSizeZ")), 6);

            // Entry-level diff
            var baseEntries = new Dictionary<string, (double sx, double sy, double sz, double bx, double by, double bz)>(StringComparer.Ordinal);
            if (GetDictVal(bm, "entries") is List<object> bList)
            {
                for (int ei = 0; ei < bList.Count; ei++)
                {
                    if (!(bList[ei] is Dictionary<string, object> ed)) continue;
                    string ep = Convert.ToString(GetDictVal(ed, "path"), CultureInfo.InvariantCulture) ?? string.Empty;
                    if (string.IsNullOrEmpty(ep)) continue;
                    baseEntries[ep] = (
                        ToDouble(GetDictVal(ed, "sx")), ToDouble(GetDictVal(ed, "sy")), ToDouble(GetDictVal(ed, "sz")),
                        ToDouble(GetDictVal(ed, "bx")), ToDouble(GetDictVal(ed, "by")), ToDouble(GetDictVal(ed, "bz")));
                }
            }

            var seenAfter = new HashSet<string>(StringComparer.Ordinal);
            var deltas = new List<VisualEntryDelta>();
            for (int ei = 0; ei < am.entries.Count; ei++)
            {
                VisualEntry ae = am.entries[ei];
                seenAfter.Add(ae.path);
                if (!baseEntries.TryGetValue(ae.path, out var be))
                {
                    md.entriesAdded++;
                    deltas.Add(new VisualEntryDelta { path = ae.path, status = "added" });
                    continue;
                }

                md.entriesCompared++;
                double sd = Math.Max(Math.Abs(ae.sx - be.sx), Math.Max(Math.Abs(ae.sy - be.sy), Math.Abs(ae.sz - be.sz)));
                double bd = Math.Max(Math.Abs(ae.bx - be.bx), Math.Max(Math.Abs(ae.by - be.by), Math.Abs(ae.bz - be.bz)));
                if (sd > md.maxScaleDelta) md.maxScaleDelta = sd;
                if (bd > md.maxSizeDelta) md.maxSizeDelta = bd;
                if (sd > VisualScaleDeltaTol || bd > VisualSizeDeltaTol)
                {
                    md.entriesChanged++;
                    deltas.Add(new VisualEntryDelta { path = ae.path, status = "changed", scaleDelta = Math.Round(sd, 6), sizeDelta = Math.Round(bd, 6) });
                }
            }

            foreach (string bp in baseEntries.Keys)
            {
                if (!seenAfter.Contains(bp))
                {
                    md.entriesMissing++;
                    deltas.Add(new VisualEntryDelta { path = bp, status = "missing" });
                }
            }

            // Aggregate deltas also factor into maxScaleDelta/maxSizeDelta if hashes differ without entry diff
            double sumScaleMax = Math.Max(Math.Abs(md.sumScaleDeltaX), Math.Max(Math.Abs(md.sumScaleDeltaY), Math.Abs(md.sumScaleDeltaZ)));
            double sumSizeMax = Math.Max(Math.Abs(md.sumSizeDeltaX), Math.Max(Math.Abs(md.sumSizeDeltaY), Math.Abs(md.sumSizeDeltaZ)));
            if (md.maxScaleDelta < sumScaleMax && !md.scaleHashMatch) md.maxScaleDelta = sumScaleMax;
            if (md.maxSizeDelta < sumSizeMax && !md.boundsHashMatch) md.maxSizeDelta = sumSizeMax;

            md.topDeltas = deltas
                .OrderByDescending(x => x.status == "changed" ? Math.Max(x.scaleDelta, x.sizeDelta) : double.MaxValue)
                .ThenBy(x => x.path, StringComparer.Ordinal)
                .Take(50)
                .ToList();

            md.invariant = md.countDelta == 0
                && md.entriesMissing == 0
                && md.entriesAdded == 0
                && md.entriesChanged == 0
                && md.maxScaleDelta <= VisualScaleDeltaTol
                && md.maxSizeDelta <= VisualSizeDeltaTol;

            if (md.maxScaleDelta > diff.maxScaleDelta) diff.maxScaleDelta = md.maxScaleDelta;
            if (md.maxSizeDelta > diff.maxSizeDelta) diff.maxSizeDelta = md.maxSizeDelta;
            if (!md.invariant) diff.visualSizeInvariant = false;
        }

        if (diff.mapsCompared < baseByMap.Count)
        {
            diff.visualSizeInvariant = false;
        }

        return diff;
    }

    private static string SerializeVisualBoundsDiffJson(VisualBoundsDiffReport d)
    {
        var sb = new StringBuilder(16384);
        sb.Append("{\n");
        AppendKvStr(sb, 1, "baselinePath", d.baselinePath, true);
        AppendKvStr(sb, 1, "afterFixPath", d.afterFixPath, true);
        AppendKvBool(sb, 1, "visualSizeInvariant", d.visualSizeInvariant, true);
        AppendKvBool(sb, 1, "allScaleHashesMatch", d.allScaleHashesMatch, true);
        AppendKvBool(sb, 1, "allBoundsHashesMatch", d.allBoundsHashesMatch, true);
        AppendKvDouble(sb, 1, "maxScaleDelta", Math.Round(d.maxScaleDelta, 6), true);
        AppendKvDouble(sb, 1, "maxSizeDelta", Math.Round(d.maxSizeDelta, 6), true);
        AppendKvInt(sb, 1, "mapsCompared", d.mapsCompared, true);
        AppendKvInt(sb, 1, "mapsMissingInBaseline", d.mapsMissingInBaseline, true);
        AppendIndent(sb, 1); sb.Append("\"maps\": [\n");
        for (int i = 0; i < d.maps.Count; i++)
        {
            VisualMapDiff m = d.maps[i];
            AppendIndent(sb, 2); sb.Append("{\n");
            AppendKvStr(sb, 3, "mapName", m.mapName, true);
            AppendKvBool(sb, 3, "foundInBaseline", m.foundInBaseline, true);
            AppendKvInt(sb, 3, "baselineCount", m.baselineCount, true);
            AppendKvInt(sb, 3, "afterFixCount", m.afterFixCount, true);
            AppendKvInt(sb, 3, "countDelta", m.countDelta, true);
            AppendKvBool(sb, 3, "scaleHashMatch", m.scaleHashMatch, true);
            AppendKvBool(sb, 3, "boundsHashMatch", m.boundsHashMatch, true);
            AppendKvDouble(sb, 3, "sumScaleDeltaX", m.sumScaleDeltaX, true);
            AppendKvDouble(sb, 3, "sumScaleDeltaY", m.sumScaleDeltaY, true);
            AppendKvDouble(sb, 3, "sumScaleDeltaZ", m.sumScaleDeltaZ, true);
            AppendKvDouble(sb, 3, "sumSizeDeltaX", m.sumSizeDeltaX, true);
            AppendKvDouble(sb, 3, "sumSizeDeltaY", m.sumSizeDeltaY, true);
            AppendKvDouble(sb, 3, "sumSizeDeltaZ", m.sumSizeDeltaZ, true);
            AppendKvDouble(sb, 3, "maxScaleDelta", Math.Round(m.maxScaleDelta, 6), true);
            AppendKvDouble(sb, 3, "maxSizeDelta", Math.Round(m.maxSizeDelta, 6), true);
            AppendKvInt(sb, 3, "entriesCompared", m.entriesCompared, true);
            AppendKvInt(sb, 3, "entriesChanged", m.entriesChanged, true);
            AppendKvInt(sb, 3, "entriesMissing", m.entriesMissing, true);
            AppendKvInt(sb, 3, "entriesAdded", m.entriesAdded, true);
            AppendKvBool(sb, 3, "invariant", m.invariant, true);
            AppendIndent(sb, 3); sb.Append("\"topDeltas\": [\n");
            for (int di = 0; di < m.topDeltas.Count; di++)
            {
                VisualEntryDelta ed = m.topDeltas[di];
                AppendIndent(sb, 4);
                sb.Append("{\"path\":"); AppendJsonStr(sb, ed.path);
                sb.Append(",\"status\":"); AppendJsonStr(sb, ed.status);
                sb.Append(",\"scaleDelta\":"); AppendJsonDouble(sb, ed.scaleDelta);
                sb.Append(",\"sizeDelta\":"); AppendJsonDouble(sb, ed.sizeDelta);
                sb.Append(di + 1 < m.topDeltas.Count ? "},\n" : "}\n");
            }
            AppendIndent(sb, 3); sb.Append("]\n");
            AppendIndent(sb, 2); sb.Append(i + 1 < d.maps.Count ? "},\n" : "}\n");
        }
        AppendIndent(sb, 1); sb.Append("]\n");
        sb.Append("}\n");
        return sb.ToString();
    }

    private static string SerializeScreenshotTargetsJson(List<ScreenshotMeta> targets)
    {
        var sb = new StringBuilder(4096);
        sb.Append("{\n");
        AppendIndent(sb, 1); sb.Append("\"targets\": ");
        AppendScreenshotMetaArray(sb, 1, targets);
        sb.Append("\n}\n");
        return sb.ToString();
    }

    private static List<BallisticFinding> SelectTopFindingsPerMap(List<BallisticFinding> src, int maxCount)
    {
        if (src == null || src.Count <= maxCount) return src ?? new List<BallisticFinding>();
        var selected = new List<BallisticFinding>(maxCount);
        var used = new HashSet<BallisticFinding>();
        // Pass 1: keep up to 15 samples per (checkId, category) pair so every failure class is represented
        var perBucket = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var ordered = src.OrderByDescending(f => f.airHitRatio)
            .ThenByDescending(f => f.maxOverhangMeters)
            .ThenBy(f => f.path, StringComparer.Ordinal)
            .ToList();
        for (int i = 0; i < ordered.Count && selected.Count < maxCount; i++)
        {
            BallisticFinding f = ordered[i];
            string bk = f.checkId + "|" + f.category;
            perBucket.TryGetValue(bk, out int cnt);
            if (cnt >= 15) continue;
            perBucket[bk] = cnt + 1;
            selected.Add(f);
            used.Add(f);
        }
        for (int i = 0; i < ordered.Count && selected.Count < maxCount; i++)
        {
            if (used.Add(ordered[i])) selected.Add(ordered[i]);
        }
        return selected;
    }

    private static void AppendCategoryArray(StringBuilder sb, int indent, List<CategoryCount> list)
    {
        sb.Append("[\n");
        for (int i = 0; i < list.Count; i++)
        {
            CategoryCount c = list[i];
            AppendIndent(sb, indent + 1);
            sb.Append("{\"category\":"); AppendJsonStr(sb, c.category);
            sb.Append(",\"totalFindings\":"); sb.Append(c.totalFindings.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"airWallCount\":"); sb.Append(c.airWallCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"overhangCount\":"); sb.Append(c.overhangCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"xrayCount\":"); sb.Append(c.xrayCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"fenceOrHedgeBlockedCount\":"); sb.Append(c.fenceOrHedgeBlockedCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"treeMismatchCount\":"); sb.Append(c.treeMismatchCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"windowDoorBlockedCount\":"); sb.Append(c.windowDoorBlockedCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"gameplayAirTrapCount\":"); sb.Append(c.gameplayAirTrapCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(i + 1 < list.Count ? "},\n" : "}\n");
        }
        AppendIndent(sb, indent); sb.Append(']');
    }

    private static void AppendFindingArray(StringBuilder sb, int indent, List<BallisticFinding> list)
    {
        sb.Append("[\n");
        for (int i = 0; i < list.Count; i++)
        {
            BallisticFinding f = list[i];
            AppendIndent(sb, indent + 1);
            sb.Append("{\"mapName\":"); AppendJsonStr(sb, f.mapName);
            sb.Append(",\"checkId\":"); AppendJsonStr(sb, f.checkId);
            sb.Append(",\"category\":"); AppendJsonStr(sb, f.category);
            sb.Append(",\"assetKey\":"); AppendJsonStr(sb, f.assetKey);
            sb.Append(",\"path\":"); AppendJsonStr(sb, f.path);
            sb.Append(",\"colliderType\":"); AppendJsonStr(sb, f.colliderType);
            sb.Append(",\"layerName\":"); AppendJsonStr(sb, f.layerName);
            sb.Append(",\"x\":"); AppendJsonFloat(sb, f.x);
            sb.Append(",\"y\":"); AppendJsonFloat(sb, f.y);
            sb.Append(",\"z\":"); AppendJsonFloat(sb, f.z);
            sb.Append(",\"totalRaysHit\":"); sb.Append(f.totalRaysHit.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"airHits\":"); sb.Append(f.airHits.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"airHitRatio\":"); AppendJsonFloat(sb, f.airHitRatio);
            sb.Append(",\"maxAirGapMeters\":"); AppendJsonFloat(sb, f.maxAirGapMeters);
            sb.Append(",\"maxOverhangMeters\":"); AppendJsonFloat(sb, f.maxOverhangMeters);
            sb.Append(",\"detail\":"); AppendJsonStr(sb, f.detail);
            sb.Append(i + 1 < list.Count ? "},\n" : "}\n");
        }
        AppendIndent(sb, indent); sb.Append(']');
    }

    private static void AppendScreenshotMetaArray(StringBuilder sb, int indent, List<ScreenshotMeta> list)
    {
        sb.Append("[\n");
        for (int i = 0; i < list.Count; i++)
        {
            ScreenshotMeta s = list[i];
            AppendIndent(sb, indent + 1);
            sb.Append("{\"fileName\":"); AppendJsonStr(sb, s.fileName);
            sb.Append(",\"mapName\":"); AppendJsonStr(sb, s.mapName);
            sb.Append(",\"targetPath\":"); AppendJsonStr(sb, s.targetPath);
            sb.Append(",\"category\":"); AppendJsonStr(sb, s.category);
            sb.Append(",\"colliderType\":"); AppendJsonStr(sb, s.colliderType);
            sb.Append(",\"layerName\":"); AppendJsonStr(sb, s.layerName);
            sb.Append(",\"camX\":"); AppendJsonFloat(sb, s.camX);
            sb.Append(",\"camY\":"); AppendJsonFloat(sb, s.camY);
            sb.Append(",\"camZ\":"); AppendJsonFloat(sb, s.camZ);
            sb.Append(",\"lookX\":"); AppendJsonFloat(sb, s.lookX);
            sb.Append(",\"lookY\":"); AppendJsonFloat(sb, s.lookY);
            sb.Append(",\"lookZ\":"); AppendJsonFloat(sb, s.lookZ);
            sb.Append(",\"solidRays\":"); sb.Append(s.solidRays.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"airRays\":"); sb.Append(s.airRays.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"airHitRatio\":"); AppendJsonFloat(sb, s.airHitRatio);
            sb.Append(",\"captured\":"); sb.Append(s.captured ? "true" : "false");
            sb.Append(",\"note\":"); AppendJsonStr(sb, s.note);
            sb.Append(i + 1 < list.Count ? "},\n" : "}\n");
        }
        AppendIndent(sb, indent); sb.Append(']');
    }

    private static void AppendStringArray(StringBuilder sb, List<string> list)
    {
        sb.Append('[');
        if (list != null)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(',');
                AppendJsonStr(sb, list[i]);
            }
        }
        sb.Append(']');
    }

    private static void AppendIndent(StringBuilder sb, int level)
    {
        for (int i = 0; i < level; i++) sb.Append("  ");
    }

    private static void AppendKvStr(StringBuilder sb, int indent, string key, string val, bool comma)
    {
        AppendIndent(sb, indent); AppendJsonStr(sb, key); sb.Append(": "); AppendJsonStr(sb, val); sb.Append(comma ? ",\n" : "\n");
    }

    private static void AppendKvInt(StringBuilder sb, int indent, string key, int val, bool comma)
    {
        AppendIndent(sb, indent); AppendJsonStr(sb, key); sb.Append(": "); sb.Append(val.ToString(CultureInfo.InvariantCulture)); sb.Append(comma ? ",\n" : "\n");
    }

    private static void AppendKvLong(StringBuilder sb, int indent, string key, long val, bool comma)
    {
        AppendIndent(sb, indent); AppendJsonStr(sb, key); sb.Append(": "); sb.Append(val.ToString(CultureInfo.InvariantCulture)); sb.Append(comma ? ",\n" : "\n");
    }

    private static void AppendKvBool(StringBuilder sb, int indent, string key, bool val, bool comma)
    {
        AppendIndent(sb, indent); AppendJsonStr(sb, key); sb.Append(": "); sb.Append(val ? "true" : "false"); sb.Append(comma ? ",\n" : "\n");
    }

    private static void AppendKvFloat(StringBuilder sb, int indent, string key, float val, bool comma)
    {
        AppendIndent(sb, indent); AppendJsonStr(sb, key); sb.Append(": "); AppendJsonFloat(sb, val); sb.Append(comma ? ",\n" : "\n");
    }

    private static void AppendKvDouble(StringBuilder sb, int indent, string key, double val, bool comma)
    {
        AppendIndent(sb, indent); AppendJsonStr(sb, key); sb.Append(": "); AppendJsonDouble(sb, val); sb.Append(comma ? ",\n" : "\n");
    }

    private static void AppendJsonFloat(StringBuilder sb, float v)
    {
        if (float.IsNaN(v) || float.IsInfinity(v)) { sb.Append('0'); return; }
        sb.Append(v.ToString("0.####", CultureInfo.InvariantCulture));
    }

    private static void AppendJsonDouble(StringBuilder sb, double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) { sb.Append('0'); return; }
        sb.Append(v.ToString("0.####", CultureInfo.InvariantCulture));
    }

    private static void AppendJsonStr(StringBuilder sb, string s)
    {
        sb.Append('"');
        if (!string.IsNullOrEmpty(s))
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)c);
                        else sb.Append(c);
                        break;
                }
            }
        }
        sb.Append('"');
    }

    private static Dictionary<string, ScreenshotMeta> LoadSavedScreenshotTargets(string path)
    {
        if (!File.Exists(path)) return null;
        if (!(MiniJson.Parse(File.ReadAllText(path)) is Dictionary<string, object> root)) return null;
        if (!(GetDictVal(root, "targets") is List<object> list)) return null;
        var dict = new Dictionary<string, ScreenshotMeta>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < list.Count; i++)
        {
            if (!(list[i] is Dictionary<string, object> d)) continue;
            string fn = Convert.ToString(GetDictVal(d, "fileName"), CultureInfo.InvariantCulture) ?? string.Empty;
            if (string.IsNullOrEmpty(fn)) continue;
            dict[fn] = new ScreenshotMeta
            {
                fileName = fn,
                mapName = Convert.ToString(GetDictVal(d, "mapName"), CultureInfo.InvariantCulture) ?? string.Empty,
                targetPath = Convert.ToString(GetDictVal(d, "targetPath"), CultureInfo.InvariantCulture) ?? string.Empty,
                category = Convert.ToString(GetDictVal(d, "category"), CultureInfo.InvariantCulture) ?? string.Empty,
                colliderType = Convert.ToString(GetDictVal(d, "colliderType"), CultureInfo.InvariantCulture) ?? string.Empty,
                layerName = Convert.ToString(GetDictVal(d, "layerName"), CultureInfo.InvariantCulture) ?? string.Empty,
                camX = ToFloat(GetDictVal(d, "camX")),
                camY = ToFloat(GetDictVal(d, "camY")),
                camZ = ToFloat(GetDictVal(d, "camZ")),
                lookX = ToFloat(GetDictVal(d, "lookX")),
                lookY = ToFloat(GetDictVal(d, "lookY")),
                lookZ = ToFloat(GetDictVal(d, "lookZ")),
                solidRays = Mathf.RoundToInt(ToFloat(GetDictVal(d, "solidRays"))),
                airRays = Mathf.RoundToInt(ToFloat(GetDictVal(d, "airRays"))),
                airHitRatio = ToFloat(GetDictVal(d, "airHitRatio")),
                captured = GetDictVal(d, "captured") is bool b && b,
                note = Convert.ToString(GetDictVal(d, "note"), CultureInfo.InvariantCulture) ?? string.Empty,
            };
        }
        return dict;
    }

    private static string DescribeColliderType(Collider c)
    {
        if (c is BoxCollider) return "BoxCollider";
        if (c is CapsuleCollider) return "CapsuleCollider";
        if (c is SphereCollider) return "SphereCollider";
        if (c is MeshCollider mc) return mc.convex ? "MeshCollider(Convex)" : "MeshCollider(Concave)";
        return c != null ? c.GetType().Name : "None";
    }

    private static bool TryDirVec(string dir, out float dx, out float dz)
    {
        dx = 0f; dz = 0f;
        switch (dir)
        {
            case "N": dz = 1f; return true;
            case "S": dz = -1f; return true;
            case "E": dx = 1f; return true;
            case "W": dx = -1f; return true;
            default: return false;
        }
    }

    private static bool IsEmptyVoidTile(List<object> tiles, int x, int z, int gw, int gd)
    {
        if (x < 0 || z < 0 || x >= gw || z >= gd || z >= tiles.Count) return true;
        if (!(tiles[z] is List<object> row) || x >= row.Count) return true;
        string v = Convert.ToString(row[x], CultureInfo.InvariantCulture) ?? string.Empty;
        return string.IsNullOrEmpty(v) || v == "0" || v == "." || v == " ";
    }

    private static string GetOppositeDir(string dir)
    {
        switch ((dir ?? string.Empty).Trim().ToUpperInvariant())
        {
            case "N": return "S";
            case "S": return "N";
            case "E": return "W";
            case "W": return "E";
            default: return string.Empty;
        }
    }

    private static string ResolveBuildingJsonPath(string buildingsDir, string archetypesDir, string buildingId)
    {
        string direct = Path.Combine(buildingsDir, $"{buildingId}.json");
        if (File.Exists(direct)) return direct;
        string arch = Path.Combine(archetypesDir, $"{buildingId}.json");
        if (File.Exists(arch)) return arch;
        return null;
    }

    private static object GetDictVal(Dictionary<string, object> d, string key)
    {
        return d != null && d.TryGetValue(key, out object v) ? v : null;
    }

    private static double ToDouble(object o)
    {
        if (o == null) return 0.0;
        if (o is double d) return d;
        if (o is float f) return f;
        if (o is long l) return l;
        if (o is int iv) return iv;
        double.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed);
        return parsed;
    }

    private static float ToFloat(object o)
    {
        if (o == null) return 0f;
        if (o is double d) return (float)d;
        if (o is float f) return f;
        if (o is long l) return l;
        if (o is int iv) return iv;
        float.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed);
        return parsed;
    }

    private static float Round4(float v) => (float)Math.Round(v, 4);
    private static float MaxScale(Vector3 s) => Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)));
    private static Vector3 AbsVec(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

    private static ulong Fnv1a(ulong hash, string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            hash ^= text[i];
            hash *= 1099511628211UL;
        }
        return hash;
    }

    private static string GetPath(Transform t)
    {
        if (t == null) return "<null>";
        var parts = new Stack<string>();
        Transform cur = t;
        while (cur != null) { parts.Push(cur.name); cur = cur.parent; }
        return string.Join("/", parts);
    }

    private static string GetRelativePath(Transform root, Transform t)
    {
        if (t == null || t == root) return root != null ? root.name : "<null>";
        var parts = new Stack<string>();
        Transform cur = t;
        while (cur != null && cur != root) { parts.Push(cur.name); cur = cur.parent; }
        return string.Join("/", parts);
    }

    private static string GetPrefabAssetName(GameObject go)
    {
        if (go == null) return string.Empty;
        UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(go);
        return src != null ? src.name : string.Empty;
    }

    private static bool IsLargeContainer(Transform t)
    {
        if (t == null) return true;
        if (IsMapLevelContainer(t)) return true;
        string n = t.name;
        return n.StartsWith("Floor_", StringComparison.Ordinal)
            || n.StartsWith("Bridge_", StringComparison.Ordinal) || n.StartsWith("PipeBridge_", StringComparison.Ordinal)
            || n.StartsWith("Helipad_", StringComparison.Ordinal) || n.StartsWith("RailCar_", StringComparison.Ordinal)
            || n.StartsWith("RailTrack_", StringComparison.Ordinal);
    }

    private static bool ContainsAnyIgnoreCase(string text, string[] tokens)
    {
        if (string.IsNullOrEmpty(text) || tokens == null) return false;
        for (int i = 0; i < tokens.Length; i++)
            if (text.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static void GetAllSceneObjects<T>(Scene scene, List<T> results) where T : Component
    {
        results.Clear();
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++) results.AddRange(roots[i].GetComponentsInChildren<T>(true));
    }

    private static class MiniJson
    {
        public static object Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            int idx = 0;
            return ParseVal(json, ref idx);
        }
        private static void SkipWs(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
        private static object ParseVal(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{') return ParseObj(s, ref i);
            if (c == '[') return ParseArr(s, ref i);
            if (c == '"') return ParseStr(s, ref i);
            if (c == 't' && i + 4 <= s.Length) { i += 4; return true; }
            if (c == 'f' && i + 5 <= s.Length) { i += 5; return false; }
            if (c == 'n' && i + 4 <= s.Length) { i += 4; return null; }
            int st = i;
            while (i < s.Length && "0123456789+-.eE".IndexOf(s[i]) >= 0) i++;
            double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out double val);
            return val;
        }
        private static Dictionary<string, object> ParseObj(string s, ref int i)
        {
            var d = new Dictionary<string, object>(StringComparer.Ordinal);
            i++;
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == '}') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                string k = ParseStr(s, ref i);
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ':') i++;
                d[k] = ParseVal(s, ref i);
            }
            return d;
        }
        private static List<object> ParseArr(string s, ref int i)
        {
            var l = new List<object>();
            i++;
            while (true)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) break;
                if (s[i] == ']') { i++; break; }
                if (s[i] == ',') { i++; continue; }
                l.Add(ParseVal(s, ref i));
            }
            return l;
        }
        private static string ParseStr(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'u':
                            if (i + 4 <= s.Length && int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int cp))
                            { sb.Append((char)cp); i += 4; }
                            break;
                        default: sb.Append(e); break;
                    }
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
