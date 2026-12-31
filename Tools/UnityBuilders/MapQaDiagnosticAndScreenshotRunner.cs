using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

/// <summary>
/// Non-destructive CLI diagnostic scanner &amp; visual screenshot runner for Map01..Map06 + Hub_Bunker.
/// Runs via:
///   unity command script run --file Tools/UnityBuilders/MapQaDiagnosticAndScreenshotRunner.cs --entry MapQaDiagnosticAndScreenshotRunner.RunFullDiagnosticAndCapture
///   unity command script run --file Tools/UnityBuilders/MapQaDiagnosticAndScreenshotRunner.cs --entry MapQaDiagnosticAndScreenshotRunner.RunAfterFixCapture
/// Never modifies or saves any scene; temporary debug collider wireframes use HideFlags.DontSave and are destroyed immediately.
/// </summary>
public static class MapQaDiagnosticAndScreenshotRunner
{
    private const int ShotWidth = 1280;
    private const int ShotHeight = 720;
    private const float PlayerRadius = 0.38f;
    private const float PlayerHeight = 1.80f;
    private const float PlayerStepOffset = 0.30f;
    private const float MarginToleranceMeters = 0.25f;
    private const float BoundsToleranceMeters = 0.05f;
    private const int MaxHotspotsPerMap = 4;

    private static readonly string[] GhostWhitelistTokens =
    {
        "StairRamp", "BridgeDeck", "BridgeRamp", "BridgeRail",
        "HelipadDeck", "HelipadRamp",
        "BoxcarFloor", "BoxcarRoof", "BoxcarEnd", "BoxcarSide", "BoxcarRamp",
        "PipeBridgeLeg", "PipeLeg_", "PipeBridgeDeck",
        "Waterway_", "Terrain", "CharacterController", "HeadHitbox", "BodyHitbox", "NavMesh",
    };

    private static readonly string[] ConvexCheckTokens =
    {
        "Mod_Wall_Door", "ExtWall_", "IntWall_", "Mod_Wall_Window",
        "Prop_GardenGate", "ParcelGate_", "BackGardenGate_", "AllotmentFenceGate_", "BlockGardenFenceGate_", "GardenGate",
        "Arch", "Bridge", "Skybridge", "PipeBridge", "Boxcar", "DeliveryVan_Open",
        "BusStop", "Checkpoint", "Watchtower", "Clarifier", "Stair", "Fence", "Gate",
        "Canopy", "Carport", "Tent", "Shelter", "Gantry", "Overpass", "Pier",
    };

    private static readonly string[] HollowStructureTokens =
    {
        "ClarifierBasin", "Nordtor_StoneArch", "Landmark_Nordtor", "Checkpoint_Arch", "Checkpoint_QuarantineArch", "WatchtowerGate",
        "Skybridge", "DeliveryVan_Open", "SignGantry", "B54GantrySign",
        "Canopy", "Carport", "Tent", "Shelter", "Arch", "Gantry", "Overpass", "Pier",
        "Prop_GardenGate", "ParcelGate_", "BackGardenGate_", "AllotmentFenceGate_", "BlockGardenFenceGate_", "BusStop",
    };

    private static readonly string[] AlphaCutoutDecoTokens =
    {
        "GroundCover_3D", "ApocIvy_", "ApocWeed_", "Bush", "Fern", "Grass", "Leaf", "Decal", "Poster", "Banner", "Cable",
    };

    private static readonly string[] StructuralRendererTokens =
    {
        "CombinedShell", "Mod_Wall", "ExtWall_", "IntWall_", "Mod_Floor", "Floor_", "Ceiling_", "Roof",
        "V6_Floor", "V6_ExtWall", "V6_IntWall", "V6_Ceiling", "V6_Roof", "V6_Plinth", "V6_HeroSolid", "POI_V6_Shell",
        "Bridge", "Silo", "RailCar", "Landmark", "Road", "Sidewalk", "PavedZone", "Terrace", "Walkway", "Driveway", "BallastBed",
    };

    private static readonly string[] ForbiddenRootBoxColliderTokens =
    {
        "ExfilTunnelPortal_", "RoadEndPortal_", "ClarifierBasin_", "Silo_",
        "Prop_FloodlightTower_V4", "Prop_Veh_DeliveryVan_Open_V4", "Prop_Veh_Hatchback_V3_Ajar",
        "Landmark_S05_MilitaryWatchtower", "Landmark_S03_PipeRack_8m",
        "Landmark_Marktbrunnen", "Landmark_MarketStall",
    };

    private static readonly string[] WalkableGroundSurfacePrefixes =
    {
        "Roads_", "Sidewalks_", "Alleys_", "Plazas_", "PavedZone_",
        "Driveways_", "Walkways_", "Terraces_", "Railyard_BallastBed_3D", "Waterway_",
    };

    private static readonly string[] WalkableSurfaceColliderPrefixes =
    {
        "Terraces_Pavers_3D", "Walkways_", "Sidewalks_", "Plazas_", "Alleys_",
        "PavedZone_", "Roads_", "Driveways_", "Railyard_BallastBed_3D",
    };

    private static readonly string[] NoOverlayMeshPrefixes =
    {
        "Terraces_Pavers_3D", "PavedZone_", "Roads_", "Sidewalks_", "Alleys_",
        "Plazas_", "Driveways_", "Walkways_", "Railyard_BallastBed_3D", "Waterway_", "Terrain",
    };

    private static readonly string[] LegitAlphaMatTokens =
    {
        "glass", "window", "water", "chainlink", "meshfence", "fence_metal", "grate", "grille",
        "foliage", "leaf", "leaves", "ivy", "bush", "weed", "hedge", "decal", "netting", "wire",
        "sign", "poster", "banner", "tarp", "transparent", "cutout", "railing", "rail_bar", "truss", "scaffold", "ladder",
    };

    private static readonly string[] PrimitiveMeshNames = { "Cube", "Sphere", "Cylinder", "Capsule" };

    private static readonly string[] PrimitiveWhitelistTokens =
    {
        "Trigger", "Marker", "Beacon", "Smoke", "Vfx", "Particle", "Debug", "Helper",
        "Volume", "Anchor", "Spawn", "Hitbox", "Glow", "Light", "Bulb", "Lamp", "Flare", "Laser",
    };

    private static readonly string[] LargeContainerNames =
    {
        "Environment", "SetDressing", "WalkableNeighborhood", "POIs", "SectorFeatures",
        "ApocalypseDressing", "StorytellingVignettes", "PavedZones", "GroundCover_3D",
        "ExfilZones", "ExtractionZones", "LightingAndProbes", "BunkerDiorama", "BunkerV3Props",
        "Env_HubBunker", "Terrain", "Roads", "RoadNetwork",
    };

    private sealed class MapShotSpec
    {
        public string MapName;
        public string ScenePath;
        public string WorldMasterPath;
        public string SectorId;
        public bool IsRaidMap;
        public string InteriorPoiToken;
        public Vector3 OverviewPos;
        public Vector3 OverviewLook;
        public Vector3 MainRoadPos;
        public Vector3 MainRoadLook;
        public Vector3 LandmarkPos;
        public Vector3 LandmarkLook;
        public Vector3 InteriorPos;
        public Vector3 InteriorLook;
        public bool InteriorRelativeToPoiRoot;
        public bool InteriorRelativeToTerrain;
    }

    private sealed class RoadDef
    {
        public string Kind;
        public float Width;
        public readonly List<Vector2> Points = new List<Vector2>();
    }

    private sealed class PoiDef
    {
        public string Id;
        public Vector2 Center;
        public Vector2 Size;
        public float YawDeg;
        public int FloorsPlanned = 1;
    }

    private sealed class WorldSummary
    {
        public readonly List<RoadDef> Roads = new List<RoadDef>();
        public readonly List<PoiDef> Pois = new List<PoiDef>();
    }

    [Serializable]
    public sealed class AuditFinding
    {
        public string mapName = string.Empty;
        public string category = string.Empty;
        public string severity = "Mittel";
        public string path = string.Empty;
        public float x;
        public float y;
        public float z;
        public string component = string.Empty;
        public string detail = string.Empty;
        public string rootCause = string.Empty;
        public bool hasDebugBounds;
        public float boundsCenterX;
        public float boundsCenterY;
        public float boundsCenterZ;
        public float boundsSizeX;
        public float boundsSizeY;
        public float boundsSizeZ;
    }

    [Serializable]
    public sealed class RootCauseSummary
    {
        public string rootCause = string.Empty;
        public string category = string.Empty;
        public string severity = string.Empty;
        public int count;
        public string samplePath = string.Empty;
        public string samplePos = string.Empty;
    }

    [Serializable]
    public sealed class MapAuditReport
    {
        public string mapName = string.Empty;
        public string scenePath = string.Empty;
        public int totalFindings;
        public int blockerCount;
        public int highCount;
        public int mediumCount;
        public int lowCount;
        public int screenshotsCaptured;
        public List<AuditFinding> findings = new List<AuditFinding>();
    }

    [Serializable]
    public sealed class FullAuditReport
    {
        public string runMode = "baseline";
        public string capturedAtUtc = string.Empty;
        public int totalFindings;
        public int totalBlocker;
        public int totalHigh;
        public int totalMedium;
        public int totalLow;
        public List<MapAuditReport> maps = new List<MapAuditReport>();
        public List<RootCauseSummary> topRootCauses = new List<RootCauseSummary>();
    }

    private static MapShotSpec[] BuildSpecs()
    {
        return new[]
        {
            new MapShotSpec
            {
                MapName = "Map01_Lindenstrasse",
                ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
                WorldMasterPath = "Assets/_Project/Data/Maps/sector_01_lindenstrasse/world_master.json",
                SectorId = "sector_01_lindenstrasse",
                IsRaidMap = true,
                InteriorPoiToken = "poi_linden_apotheke",
                OverviewPos = new Vector3(72f, 64f, 524f), OverviewLook = new Vector3(310f, 4f, 290f),
                MainRoadPos = new Vector3(304f, 2.2f, 168f), MainRoadLook = new Vector3(297f, 1.3f, 194f),
                LandmarkPos = new Vector3(286f, 2.6f, 290f), LandmarkLook = new Vector3(318f, 3.8f, 318f),
                InteriorPos = new Vector3(313.4f, 1.72f, 322.2f), InteriorLook = new Vector3(322.5f, 1.35f, 316.0f),
                InteriorRelativeToTerrain = true,
            },
            new MapShotSpec
            {
                MapName = "Map02_Altstadt",
                ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity",
                WorldMasterPath = "Assets/_Project/Data/Maps/sector_02_altstadt/world_master.json",
                SectorId = "sector_02_altstadt",
                IsRaidMap = true,
                InteriorPoiToken = "rathaus",
                OverviewPos = new Vector3(78f, 66f, 518f), OverviewLook = new Vector3(308f, 4f, 298f),
                MainRoadPos = new Vector3(224f, 2.4f, 178f), MainRoadLook = new Vector3(228f, 2.6f, 250f),
                LandmarkPos = new Vector3(272f, 2.5f, 316f), LandmarkLook = new Vector3(298f, 4.8f, 344f),
                InteriorPos = new Vector3(301.2f, 1.72f, 358.2f), InteriorLook = new Vector3(310.8f, 1.35f, 363.6f),
                InteriorRelativeToTerrain = true,
            },
            new MapShotSpec
            {
                MapName = "Map03_Klaerwerk",
                ScenePath = "Assets/_Project/Scenes/Map03_Klaerwerk.unity",
                WorldMasterPath = "Assets/_Project/Data/Maps/sector_03_klaerwerk/world_master.json",
                SectorId = "sector_03_klaerwerk",
                IsRaidMap = true,
                InteriorPoiToken = "poi_klaerwerk_labor",
                OverviewPos = new Vector3(80f, 68f, 520f), OverviewLook = new Vector3(345f, 2f, 300f),
                MainRoadPos = new Vector3(418f, 9f, 178f), MainRoadLook = new Vector3(472f, 2f, 234f),
                LandmarkPos = new Vector3(304f, 14f, 342f), LandmarkLook = new Vector3(358f, 3f, 412f),
                InteriorPos = new Vector3(271.5f, 1.72f, 410.5f), InteriorLook = new Vector3(281.5f, 1.35f, 414.5f),
                InteriorRelativeToTerrain = true,
            },
            new MapShotSpec
            {
                MapName = "Map04_Klinik",
                ScenePath = "Assets/_Project/Scenes/Map04_Klinik.unity",
                WorldMasterPath = "Assets/_Project/Data/Maps/sector_04_klinik/world_master.json",
                SectorId = "sector_04_klinik",
                IsRaidMap = true,
                InteriorPoiToken = "poi_klinik_hauptbau",
                OverviewPos = new Vector3(60f, 72f, 540f), OverviewLook = new Vector3(325f, 4f, 300f),
                MainRoadPos = new Vector3(226f, 2.2f, 234f), MainRoadLook = new Vector3(252f, 0.5f, 250f),
                LandmarkPos = new Vector3(226f, 9f, 258f), LandmarkLook = new Vector3(258f, 6f, 320f),
                InteriorPos = new Vector3(241.0f, 8.72f, 315.5f), InteriorLook = new Vector3(246.5f, 8.05f, 309.5f),
                InteriorRelativeToPoiRoot = true,
            },
            new MapShotSpec
            {
                MapName = "Map05_Bahnhof",
                ScenePath = "Assets/_Project/Scenes/Map05_Bahnhof.unity",
                WorldMasterPath = "Assets/_Project/Data/Maps/sector_05_bahnhof/world_master.json",
                SectorId = "sector_05_bahnhof",
                IsRaidMap = true,
                InteriorPoiToken = "poi_stellwerk",
                OverviewPos = new Vector3(58f, 78f, 542f), OverviewLook = new Vector3(335f, 4f, 295f),
                MainRoadPos = new Vector3(294f, 16f, 232f), MainRoadLook = new Vector3(356f, 4.5f, 300f),
                LandmarkPos = new Vector3(244f, 9f, 438f), LandmarkLook = new Vector3(272f, 7.5f, 474f),
                InteriorPos = new Vector3(266.8f, 8.70f, 471.2f), InteriorLook = new Vector3(275.5f, 8.15f, 475.5f),
                InteriorRelativeToPoiRoot = true,
            },
            new MapShotSpec
            {
                MapName = "Map06_Chemiepark",
                ScenePath = "Assets/_Project/Scenes/Map06_Chemiepark.unity",
                WorldMasterPath = "Assets/_Project/Data/Maps/sector_06_chemiepark/world_master.json",
                SectorId = "sector_06_chemiepark",
                IsRaidMap = true,
                InteriorPoiToken = "poi_leitstand",
                OverviewPos = new Vector3(58f, 80f, 542f), OverviewLook = new Vector3(325f, 4f, 290f),
                MainRoadPos = new Vector3(414f, 10.5f, 86f), MainRoadLook = new Vector3(468f, 4.0f, 148f),
                LandmarkPos = new Vector3(262f, 18f, 298f), LandmarkLook = new Vector3(200f, 5.0f, 250f),
                InteriorPos = new Vector3(180.2f, 8.65f, 360.2f), InteriorLook = new Vector3(191.5f, 8.10f, 357.8f),
                InteriorRelativeToPoiRoot = true,
            },
            new MapShotSpec
            {
                MapName = "Hub_Bunker",
                ScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity",
                WorldMasterPath = string.Empty,
                SectorId = string.Empty,
                IsRaidMap = false,
                OverviewPos = new Vector3(-3.75f, 2.65f, 1.35f), OverviewLook = new Vector3(0.0f, 1.25f, 0.20f),
                MainRoadPos = new Vector3(2.85f, 1.85f, -3.15f), MainRoadLook = new Vector3(0.0f, 1.30f, 0.25f),
            },
        };
    }

    public static void CapturePoiV6ShowcaseMap01() => CapturePoiV6ShowcaseForMap(1);
    public static void CapturePoiV6ShowcaseMap02() => CapturePoiV6ShowcaseForMap(2);
    public static void CapturePoiV6ShowcaseMap03() => CapturePoiV6ShowcaseForMap(3);
    public static void CapturePoiV6ShowcaseMap04() => CapturePoiV6ShowcaseForMap(4);
    public static void CapturePoiV6ShowcaseMap05() => CapturePoiV6ShowcaseForMap(5);
    public static void CapturePoiV6ShowcaseMap06() => CapturePoiV6ShowcaseForMap(6);

    private static void CapturePoiV6ShowcaseForMap(int mapIndex)
    {
        const int width = 1920;
        const int height = 1080;

        MapShotSpec[] specs = BuildSpecs();
        if (mapIndex < 1 || mapIndex > 6 || mapIndex > specs.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(mapIndex), $"Expected mapIndex 1..6, got {mapIndex}");
        }

        MapShotSpec spec = specs[mapIndex - 1];
        if (!File.Exists(spec.ScenePath))
        {
            throw new FileNotFoundException($"Scene not found: {spec.ScenePath}");
        }

        string outDir = Path.Combine("Docs", "Art", "POI_V6", "Showcase", $"Map{mapIndex:00}");
        Directory.CreateDirectory(outDir);

        Scene scene = EditorSceneManager.OpenScene(spec.ScenePath, OpenSceneMode.Single);
        Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
        string sectorDir = Path.GetDirectoryName(spec.WorldMasterPath)?.Replace('\\', '/') ?? string.Empty;

        Vector3 SampleTerrainOffset(Vector3 pos)
        {
            if (terrain == null) return pos;
            float ty = terrain.SampleHeight(new Vector3(pos.x, 0f, pos.z));
            return new Vector3(pos.x, ty + pos.y, pos.z);
        }

        var allTfs = new List<Transform>(8192);
        GetAllSceneObjects(scene, allTfs);

        Transform FindBuildingRoot(string buildingId, string poiId)
        {
            string targetA = $"Compiled_{buildingId}";
            string targetB = $"Compiled_{poiId}";
            for (int i = 0; i < allTfs.Count; i++)
            {
                Transform tf = allTfs[i];
                if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                if (string.Equals(tf.name, targetA, StringComparison.OrdinalIgnoreCase)) return tf;
            }
            for (int i = 0; i < allTfs.Count; i++)
            {
                Transform tf = allTfs[i];
                if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                if (string.Equals(tf.name, targetB, StringComparison.OrdinalIgnoreCase)) return tf;
            }
            return null;
        }

        Vector3 FrontSideWorldDir(Transform tf, string frontSide)
        {
            switch ((frontSide ?? "S").ToUpperInvariant())
            {
                case "N": return tf.forward;
                case "E": return tf.right;
                case "W": return -tf.right;
                default:  return -tf.forward;
            }
        }

        bool TryPickInteriorShot(Dictionary<string, object> bData, Transform root, out Vector3 camPos, out Vector3 lookAt)
        {
            camPos = Vector3.zero;
            lookAt = Vector3.zero;
            if (bData == null || root == null) return false;
            if (!bData.TryGetValue("floors", out object flObj) || !(flObj is List<object> flList) || flList.Count == 0)
                return false;
            var f0 = flList[0] as Dictionary<string, object>;
            if (f0 == null) return false;
            var tilesObj = f0.TryGetValue("tiles", out object tO) ? tO as List<object> : null;
            var rgObj = f0.TryGetValue("roomGrid", out object rO) ? rO as List<object> : null;
            if (tilesObj == null || rgObj == null) return false;

            int gw = Mathf.RoundToInt(ToFloat(bData["gridWidth"]));
            int gd = Mathf.RoundToInt(ToFloat(bData["gridDepth"]));
            float cs = ToFloat(bData["gridCellSizeMeters"]);
            float fh = ToFloat(bData["floorHeightMeters"]);
            float ox = -gw * cs * 0.5f;
            float oz = -gd * cs * 0.5f;

            var roomCells = new Dictionary<string, List<Vector2Int>>(StringComparer.Ordinal);
            for (int z = 0; z < gd && z < tilesObj.Count && z < rgObj.Count; z++)
            {
                var tRow = tilesObj[z] as List<object>;
                var rRow = rgObj[z] as List<object>;
                if (tRow == null || rRow == null) continue;
                for (int x = 0; x < gw && x < tRow.Count && x < rRow.Count; x++)
                {
                    string tVal = Convert.ToString(tRow[x], CultureInfo.InvariantCulture);
                    if (tVal != "F") continue;
                    string rId = Convert.ToString(rRow[x], CultureInfo.InvariantCulture) ?? string.Empty;
                    if (string.IsNullOrEmpty(rId) || rId == "stairwell") continue;
                    if (!roomCells.TryGetValue(rId, out var list))
                    {
                        list = new List<Vector2Int>();
                        roomCells[rId] = list;
                    }
                    list.Add(new Vector2Int(x, z));
                }
            }

            List<Vector2Int> bestCells = null;
            foreach (var kv in roomCells)
            {
                if (bestCells == null || kv.Value.Count > bestCells.Count) bestCells = kv.Value;
            }
            if (bestCells == null || bestCells.Count == 0) return false;

            Vector2 avg = Vector2.zero;
            for (int i = 0; i < bestCells.Count; i++) avg += new Vector2(bestCells[i].x, bestCells[i].y);
            avg /= bestCells.Count;

            // Choose a walkable corner tile pulled slightly toward room centroid to avoid wall clipping
            Vector2Int startCell = bestCells[0];
            float maxDist = -1f;
            for (int i = 0; i < bestCells.Count; i++)
            {
                float d = (new Vector2(bestCells[i].x, bestCells[i].y) - avg).sqrMagnitude;
                if (d > maxDist) { maxDist = d; startCell = bestCells[i]; }
            }
            Vector2Int farCell = startCell;
            float maxSpan = -1f;
            for (int i = 0; i < bestCells.Count; i++)
            {
                float d = (new Vector2(bestCells[i].x - startCell.x, bestCells[i].y - startCell.y)).sqrMagnitude;
                if (d > maxSpan) { maxSpan = d; farCell = bestCells[i]; }
            }

            Vector3 startLocal = new Vector3(ox + (startCell.x + 0.5f) * cs, 1.70f, oz + (startCell.y + 0.5f) * cs);
            Vector3 avgLocal = new Vector3(ox + (avg.x + 0.5f) * cs, 1.70f, oz + (avg.y + 0.5f) * cs);
            Vector3 pulledStart = Vector3.Lerp(startLocal, avgLocal, bestCells.Count >= 4 ? 0.18f : 0.0f);
            float lookY = Mathf.Clamp(fh * 0.54f, 1.85f, 3.15f);
            Vector3 farLocal = new Vector3(ox + (farCell.x + 0.5f) * cs, lookY, oz + (farCell.y + 0.5f) * cs);
            if ((farLocal - pulledStart).sqrMagnitude < 1.0f)
            {
                farLocal = avgLocal + new Vector3(2.0f, lookY - 1.70f, 2.0f);
            }

            camPos = root.TransformPoint(pulledStart);
            lookAt = root.TransformPoint(farLocal);
            return true;
        }

        int shotCount = 0;
        var camGo = new GameObject("__PoiV6ShowcaseCam") { hideFlags = HideFlags.DontSave };
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 58f;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 900f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            // 1) Oblique 3/4 aerial overview
            RenderShot(cam, SampleTerrainOffset(spec.OverviewPos), SampleTerrainOffset(spec.OverviewLook), Path.Combine(outDir, "00_overview_aerial.png"), width, height);
            shotCount++;

            if (!File.Exists(spec.WorldMasterPath))
            {
                Debug.LogWarning($"[POI_V6 Showcase] Missing world_master.json at {spec.WorldMasterPath}");
                return;
            }
            var wm = MiniJson.Parse(File.ReadAllText(spec.WorldMasterPath)) as Dictionary<string, object>;
            var pois = wm != null && wm.TryGetValue("pois", out object po) ? po as List<object> : null;
            if (pois == null) return;

            for (int i = 0; i < pois.Count; i++)
            {
                var poi = pois[i] as Dictionary<string, object>;
                if (poi == null) continue;
                string poiId = poi.TryGetValue("id", out object idO) ? Convert.ToString(idO, CultureInfo.InvariantCulture) : $"poi_{i:00}";
                string tier = poi.TryGetValue("tier", out object tierO) ? Convert.ToString(tierO, CultureInfo.InvariantCulture) : "secondary";
                bool isMain = string.Equals(tier, "main", StringComparison.OrdinalIgnoreCase);
                string bRef = poi.TryGetValue("buildingRef", out object brO) ? Convert.ToString(brO, CultureInfo.InvariantCulture) : string.Empty;
                string bPath = !string.IsNullOrEmpty(bRef) ? $"{sectorDir}/{bRef}" : string.Empty;

                Dictionary<string, object> bData = null;
                string buildingId = poiId;
                string frontSide = "S";
                if (!string.IsNullOrEmpty(bPath) && File.Exists(bPath))
                {
                    bData = MiniJson.Parse(File.ReadAllText(bPath)) as Dictionary<string, object>;
                    if (bData != null)
                    {
                        if (bData.TryGetValue("buildingId", out object bidO) && bidO != null)
                            buildingId = Convert.ToString(bidO, CultureInfo.InvariantCulture);
                        if (bData.TryGetValue("worldPlacement", out object wpO) && wpO is Dictionary<string, object> wp &&
                            wp.TryGetValue("frontSide", out object fsO) && fsO != null)
                            frontSide = Convert.ToString(fsO, CultureInfo.InvariantCulture);
                    }
                }

                Transform root = FindBuildingRoot(buildingId, poiId);
                if (root == null)
                {
                    Debug.LogWarning($"[POI_V6 Showcase] Building root not found in {spec.MapName} for '{poiId}' / '{buildingId}'.");
                    continue;
                }

                Transform structTf = root.Find("Structure") ?? root;
                if (!TryComputeRendererBounds(structTf, out Bounds b))
                {
                    b = new Bounds(root.position + Vector3.up * 3f, new Vector3(12f, 6f, 12f));
                }

                Vector3 frontDir = FrontSideWorldDir(root, frontSide);
                frontDir.y = 0f;
                if (frontDir.sqrMagnitude < 1e-4f) frontDir = Vector3.back;
                frontDir.Normalize();

                float maxHoriz = Mathf.Max(b.size.x, b.size.z);
                float dist = Mathf.Clamp(Mathf.Max(maxHoriz * 1.15f, b.size.y * 1.95f), 11f, 52f);
                float groundY = terrain != null ? terrain.SampleHeight(new Vector3(b.center.x, 0f, b.center.z)) : b.min.y;
                float camHeight = Mathf.Max(groundY + 2.8f, b.min.y + Mathf.Clamp(b.size.y * 0.48f, 2.8f, 14f));
                Vector3 lookTarget = b.center + Vector3.up * (b.size.y * 0.08f);

                bool IsClear(Vector3 from, Vector3 to)
                {
                    if (terrain != null && from.y < terrain.SampleHeight(new Vector3(from.x, 0f, from.z)) + 1.8f)
                        return false;
                    if (Physics.CheckSphere(from, 0.6f, ~0, QueryTriggerInteraction.Ignore))
                        return false;
                    if (!Physics.Linecast(from, to, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
                        return true;
                    return hit.transform != null && hit.transform.IsChildOf(root);
                }

                // Try front-3/4 first, then alternative azimuths (+35/-35/+90/-90/+145/-145/0/180) and elevated passes to avoid adjacent roofs/sheds
                float[] azimuthDegs = { 30f, -30f, 35f, -35f, 90f, -90f, 145f, -145f, 0f, 180f };
                float[] elevOffsets = { 0f, Mathf.Max(4.5f, b.size.y * 0.45f), Mathf.Max(9.5f, b.size.y * 0.85f) };
                float[] distScales = { 1.0f, 0.92f, 0.86f };

                Vector3 defaultDir = Quaternion.AngleAxis(35f, Vector3.up) * frontDir;
                Vector3 extCamPos = new Vector3(b.center.x + defaultDir.x * dist, camHeight + elevOffsets[2], b.center.z + defaultDir.z * dist);
                Vector3 firstSphereClear = Vector3.zero;
                bool hasSphereClear = false;
                bool foundClear = false;

                for (int ei = 0; ei < elevOffsets.Length && !foundClear; ei++)
                {
                    float eDist = dist * distScales[ei];
                    float eY = camHeight + elevOffsets[ei];
                    for (int ai = 0; ai < azimuthDegs.Length; ai++)
                    {
                        Vector3 candDir = Quaternion.AngleAxis(azimuthDegs[ai], Vector3.up) * frontDir;
                        Vector3 candPos = new Vector3(b.center.x + candDir.x * eDist, eY, b.center.z + candDir.z * eDist);
                        if (terrain != null)
                        {
                            candPos.y = Mathf.Max(candPos.y, terrain.SampleHeight(new Vector3(candPos.x, 0f, candPos.z)) + 2.2f);
                        }
                        if (!hasSphereClear && !Physics.CheckSphere(candPos, 0.6f, ~0, QueryTriggerInteraction.Ignore))
                        {
                            firstSphereClear = candPos;
                            hasSphereClear = true;
                        }
                        if (IsClear(candPos, lookTarget))
                        {
                            extCamPos = candPos;
                            foundClear = true;
                            break;
                        }
                    }
                }
                if (!foundClear && hasSphereClear) extCamPos = firstSphereClear;

                string safePoi = SanitizeFileToken(poiId);
                RenderShot(cam, extCamPos, lookTarget, Path.Combine(outDir, $"{safePoi}_01_ext_day.png"), width, height);
                shotCount++;

                if (!TryPickInteriorShot(bData, root, out Vector3 intPos, out Vector3 intLook))
                {
                    intPos = b.center + new Vector3(-3f, 1.7f - b.extents.y * 0.65f, -3f);
                    intLook = b.center + new Vector3(3f, 1.9f - b.extents.y * 0.45f, 3f);
                }
                RenderShot(cam, intPos, intLook, Path.Combine(outDir, $"{safePoi}_02_int_day.png"), width, height);
                shotCount++;

                if (isMain)
                {
                    using (new NightPresetScope())
                    {
                        RenderShot(cam, extCamPos, lookTarget, Path.Combine(outDir, $"{safePoi}_03_ext_night.png"), width, height);
                        shotCount++;
                    }
                }
            }

            if (mapIndex == 4)
            {
                RenderShot(
                    cam,
                    SampleTerrainOffset(new Vector3(216f, 11.5f, 344f)),
                    SampleTerrainOffset(new Vector3(264f, 6.0f, 346f)),
                    Path.Combine(outDir, "poi_klinik_skybridge_span_day.png"),
                    width,
                    height);
                shotCount++;

                RenderShot(
                    cam,
                    SampleTerrainOffset(new Vector3(312f, 11.5f, 344f)),
                    SampleTerrainOffset(new Vector3(262f, 6.0f, 346f)),
                    Path.Combine(outDir, "poi_klinik_skybridge_span_east_day.png"),
                    width,
                    height);
                shotCount++;

                Transform nfRoot = FindBuildingRoot("building_klinik_nordfluegel", "poi_klinik_nordfluegel");
                Transform hbRoot = FindBuildingRoot("building_klinik_hauptbau", "poi_klinik_hauptbau");
                if (nfRoot != null)
                {
                    float nfY = nfRoot.position.y;
                    RenderShot(
                        cam,
                        new Vector3(263.0f, nfY + 5.70f, 367.5f),
                        new Vector3(262.0f, nfY + 5.55f, 323.0f),
                        Path.Combine(outDir, "poi_klinik_skybridge_interior_day.png"),
                        width,
                        height);
                    shotCount++;
                }

                if (hbRoot != null)
                {
                    float hbY = hbRoot.position.y;
                    RenderShot(
                        cam,
                        new Vector3(262.0f, hbY + 5.70f, 321.8f),
                        new Vector3(263.0f, hbY + 5.55f, 355.0f),
                        Path.Combine(outDir, "poi_klinik_skybridge_hauptbau_portal_day.png"),
                        width,
                        height);
                    shotCount++;
                }
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        Debug.Log($"[POI_V6 Showcase] Captured {shotCount} 1920x1080 screenshots for {spec.MapName} -> {outDir}");
    }

    public static string RunFullDiagnosticAndCapture()
    {
        return RunInternal(
            runMode: "baseline",
            jsonPath: "Temp/MapQA/baseline_audit_report.json",
            summaryPath: "Temp/MapQA/baseline_audit_summary.md",
            screenshotRoot: "Temp/MapQA/Screenshots");
    }

    public static string RunAfterFixCapture()
    {
        return RunInternal(
            runMode: "after",
            jsonPath: "Temp/MapQA/after_audit_report.json",
            summaryPath: "Temp/MapQA/after_audit_summary.md",
            screenshotRoot: "Temp/MapQA/Screenshots_After");
    }

    private static string RunInternal(string runMode, string jsonPath, string summaryPath, string screenshotRoot)
    {
        Directory.CreateDirectory("Temp/MapQA");
        Directory.CreateDirectory(screenshotRoot);

        var full = new FullAuditReport
        {
            runMode = runMode,
            capturedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
        };

        MapShotSpec[] specs = BuildSpecs();
        for (int i = 0; i < specs.Length; i++)
        {
            MapShotSpec spec = specs[i];
            Scene scene = EditorSceneManager.OpenScene(spec.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            var mapReport = new MapAuditReport
            {
                mapName = spec.MapName,
                scenePath = spec.ScenePath,
            };

            WorldSummary world = spec.IsRaidMap ? LoadWorldMaster(spec.WorldMasterPath) : null;
            RunAllChecks(scene, spec, world, mapReport.findings);

            // Tally severities
            mapReport.totalFindings = mapReport.findings.Count;
            for (int f = 0; f < mapReport.findings.Count; f++)
            {
                switch (mapReport.findings[f].severity)
                {
                    case "Blocker": mapReport.blockerCount++; break;
                    case "Hoch": mapReport.highCount++; break;
                    case "Mittel": mapReport.mediumCount++; break;
                    default: mapReport.lowCount++; break;
                }
            }

            string mapShotDir = Path.Combine(screenshotRoot, spec.MapName);
            Directory.CreateDirectory(mapShotDir);
            mapReport.screenshotsCaptured = CaptureMapScreenshots(scene, spec, mapReport.findings, mapShotDir, runMode == "after");

            full.maps.Add(mapReport);
            full.totalFindings += mapReport.totalFindings;
            full.totalBlocker += mapReport.blockerCount;
            full.totalHigh += mapReport.highCount;
            full.totalMedium += mapReport.mediumCount;
            full.totalLow += mapReport.lowCount;
        }

        // Group top root causes across all maps
        full.topRootCauses = BuildTopRootCauses(full.maps);

        File.WriteAllText(jsonPath, BuildReportJson(full), Encoding.UTF8);
        File.WriteAllText(summaryPath, BuildMarkdownSummary(full, screenshotRoot), Encoding.UTF8);

        string msg = string.Format(
            CultureInfo.InvariantCulture,
            "MapQaDiagnosticAndScreenshotRunner ({0}) DONE: {1} findings (Blocker={2}, Hoch={3}, Mittel={4}, Niedrig={5}) -> {6} & {7}",
            runMode, full.totalFindings, full.totalBlocker, full.totalHigh, full.totalMedium, full.totalLow, jsonPath, summaryPath);
        Debug.Log("[ZSE] " + msg);
        return msg;
    }

    private static List<RootCauseSummary> BuildTopRootCauses(List<MapAuditReport> maps)
    {
        var groups = new Dictionary<string, RootCauseSummary>(StringComparer.OrdinalIgnoreCase);
        for (int m = 0; m < maps.Count; m++)
        {
            List<AuditFinding> list = maps[m].findings;
            for (int f = 0; f < list.Count; f++)
            {
                AuditFinding item = list[f];
                string key = $"{item.category}|{item.rootCause}";
                if (!groups.TryGetValue(key, out RootCauseSummary rc))
                {
                    rc = new RootCauseSummary
                    {
                        category = item.category,
                        rootCause = item.rootCause,
                        severity = item.severity,
                        samplePath = $"[{item.mapName}] {item.path}",
                        samplePos = string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", item.x, item.y, item.z),
                    };
                    groups[key] = rc;
                }
                else if (SeverityRank(item.severity) < SeverityRank(rc.severity))
                {
                    rc.severity = item.severity;
                }

                rc.count++;
            }
        }

        return groups.Values
            .OrderBy(g => SeverityRank(g.severity))
            .ThenByDescending(g => g.count)
            .Take(35)
            .ToList();
    }

    private static string BuildMarkdownSummary(FullAuditReport report, string screenshotRoot)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Map QA Diagnostic Summary (`{report.runMode}`)");
        sb.AppendLine();
        sb.AppendLine($"- Captured UTC: `{report.capturedAtUtc}`");
        sb.AppendLine($"- Screenshots: `{screenshotRoot}`");
        sb.AppendLine($"- Total findings: **{report.totalFindings}** (Blocker: **{report.totalBlocker}**, Hoch: **{report.totalHigh}**, Mittel: **{report.totalMedium}**, Niedrig: **{report.totalLow}**)");
        sb.AppendLine();
        sb.AppendLine("## Übersicht pro Map");
        sb.AppendLine();
        sb.AppendLine("| Map | Gesamt | Blocker | Hoch | Mittel | Niedrig | Shots |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|");
        for (int i = 0; i < report.maps.Count; i++)
        {
            MapAuditReport m = report.maps[i];
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "| `{0}` | {1} | {2} | {3} | {4} | {5} | {6} |\n",
                m.mapName, m.totalFindings, m.blockerCount, m.highCount, m.mediumCount, m.lowCount, m.screenshotsCaptured);
        }

        sb.AppendLine();
        sb.AppendLine("## Kategorie-Matrix");
        sb.AppendLine();
        var allCats = report.maps
            .SelectMany(m => m.findings.Select(f => f.category))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToList();
        if (allCats.Count == 0)
        {
            sb.AppendLine("Keine Verstöße gefunden.");
        }
        else
        {
            sb.Append("| Kategorie |");
            for (int m = 0; m < report.maps.Count; m++) sb.Append($" {report.maps[m].mapName.Split('_')[0]} |");
            sb.AppendLine(" Summe |");
            sb.Append("|---|");
            for (int m = 0; m < report.maps.Count; m++) sb.Append("---:|");
            sb.AppendLine("---:|");
            for (int c = 0; c < allCats.Count; c++)
            {
                string cat = allCats[c];
                int sum = 0;
                sb.Append($"| `{cat}` |");
                for (int m = 0; m < report.maps.Count; m++)
                {
                    int cnt = report.maps[m].findings.Count(f => string.Equals(f.category, cat, StringComparison.Ordinal));
                    sum += cnt;
                    sb.Append($" {cnt} |");
                }
                sb.AppendLine($" {sum} |");
            }
        }

        sb.AppendLine();
        sb.AppendLine("## Top Root Causes");
        sb.AppendLine();
        sb.AppendLine("| Schweregrad | Kategorie | Root Cause | Anzahl | Beispiel |");
        sb.AppendLine("|---|---|---|---:|---|");
        for (int i = 0; i < report.topRootCauses.Count; i++)
        {
            RootCauseSummary rc = report.topRootCauses[i];
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "| {0} | `{1}` | {2} | {3} | `{4}` @ `{5}` |\n",
                rc.severity, rc.category, rc.rootCause, rc.count, rc.samplePath, rc.samplePos);
        }

        return sb.ToString();
    }

    private static int SeverityRank(string severity)
    {
        switch (severity)
        {
            case "Blocker": return 0;
            case "Hoch": return 1;
            case "Mittel": return 2;
            default: return 3;
        }
    }

    // =========================================================================
    // CHECKS (non-aborting collectors mirroring MapFullQaAndInvisibleWallAuditTests)
    // =========================================================================

    private static string JsonEscape(string s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        var sb = new StringBuilder(s.Length + 8);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 32) sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:X4}", (int)c);
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    private static string BuildReportJson(FullAuditReport report)
    {
        var sb = new StringBuilder(8192);
        sb.AppendLine("{");
        sb.AppendLine($"  \"runMode\": \"{JsonEscape(report.runMode)}\",");
        sb.AppendLine($"  \"capturedAtUtc\": \"{JsonEscape(report.capturedAtUtc)}\",");
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  \"totalFindings\": {0},", report.totalFindings));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  \"totalBlocker\": {0},", report.totalBlocker));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  \"totalHigh\": {0},", report.totalHigh));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  \"totalMedium\": {0},", report.totalMedium));
        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  \"totalLow\": {0},", report.totalLow));

        sb.AppendLine("  \"maps\": [");
        for (int m = 0; m < report.maps.Count; m++)
        {
            MapAuditReport mr = report.maps[m];
            sb.AppendLine("    {");
            sb.AppendLine($"      \"mapName\": \"{JsonEscape(mr.mapName)}\",");
            sb.AppendLine($"      \"scenePath\": \"{JsonEscape(mr.scenePath)}\",");
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "      \"totalFindings\": {0},", mr.totalFindings));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "      \"blockerCount\": {0},", mr.blockerCount));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "      \"highCount\": {0},", mr.highCount));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "      \"mediumCount\": {0},", mr.mediumCount));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "      \"lowCount\": {0},", mr.lowCount));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "      \"screenshotsCaptured\": {0},", mr.screenshotsCaptured));
            sb.AppendLine("      \"findings\": [");
            for (int f = 0; f < mr.findings.Count; f++)
            {
                AuditFinding af = mr.findings[f];
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "        {{\"mapName\":\"{0}\",\"category\":\"{1}\",\"severity\":\"{2}\",\"path\":\"{3}\",\"x\":{4:F3},\"y\":{5:F3},\"z\":{6:F3},\"component\":\"{7}\",\"detail\":\"{8}\",\"rootCause\":\"{9}\",\"hasDebugBounds\":{10}}}{11}\n",
                    JsonEscape(af.mapName), JsonEscape(af.category), JsonEscape(af.severity), JsonEscape(af.path),
                    af.x, af.y, af.z, JsonEscape(af.component), JsonEscape(af.detail), JsonEscape(af.rootCause),
                    af.hasDebugBounds ? "true" : "false",
                    f + 1 < mr.findings.Count ? "," : string.Empty);
            }
            sb.AppendLine("      ]");
            sb.AppendLine(m + 1 < report.maps.Count ? "    }," : "    }");
        }
        sb.AppendLine("  ],");

        sb.AppendLine("  \"topRootCauses\": [");
        for (int i = 0; i < report.topRootCauses.Count; i++)
        {
            RootCauseSummary rc = report.topRootCauses[i];
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "    {{\"rootCause\":\"{0}\",\"category\":\"{1}\",\"severity\":\"{2}\",\"count\":{3},\"samplePath\":\"{4}\",\"samplePos\":\"{5}\"}}{6}\n",
                JsonEscape(rc.rootCause), JsonEscape(rc.category), JsonEscape(rc.severity), rc.count,
                JsonEscape(rc.samplePath), JsonEscape(rc.samplePos),
                i + 1 < report.topRootCauses.Count ? "," : string.Empty);
        }
        sb.AppendLine("  ]");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static void RunAllChecks(Scene scene, MapShotSpec spec, WorldSummary world, List<AuditFinding> findings)
    {
        string mapName = spec.MapName;
        CheckGhostColliders(scene, mapName, world, findings);
        CheckConvexAndCoarseBoxBlockers(scene, mapName, findings);
        CheckAlphaCutoutAndDecoSolidColliders(scene, mapName, findings);
        CheckColliderMatchesVisualBounds(scene, mapName, findings);
        CheckNormalsAlphaScaleAndFrustumBounds(scene, mapName, findings);
        CheckShadersMaterialsPrimitivesProbesAndLods(scene, mapName, spec.IsRaidMap, findings);
        CheckMissingScriptsBrokenPrefabsAndSingletons(scene, mapName, findings);

        if (spec.IsRaidMap)
        {
            CheckWalkthroughCapsules(scene, mapName, findings);
            CheckRaidVisualDetails(scene, mapName, world, findings);
            CheckNavMeshContractsExfilsAndLoot(scene, mapName, spec.SectorId, findings);
        }
    }

    private static void AddFinding(
        List<AuditFinding> findings,
        string mapName,
        string category,
        string severity,
        string path,
        Vector3 pos,
        string component,
        string detail,
        string rootCause,
        Bounds? debugBounds = null)
    {
        var f = new AuditFinding
        {
            mapName = mapName,
            category = category,
            severity = severity,
            path = path,
            x = pos.x,
            y = pos.y,
            z = pos.z,
            component = component,
            detail = detail,
            rootCause = rootCause,
        };
        if (debugBounds.HasValue)
        {
            Bounds b = debugBounds.Value;
            f.hasDebugBounds = true;
            f.boundsCenterX = b.center.x;
            f.boundsCenterY = b.center.y;
            f.boundsCenterZ = b.center.z;
            f.boundsSizeX = Mathf.Max(0.25f, b.size.x);
            f.boundsSizeY = Mathf.Max(0.25f, b.size.y);
            f.boundsSizeZ = Mathf.Max(0.25f, b.size.z);
        }

        findings.Add(f);
    }

    private static void CheckGhostColliders(Scene scene, string mapName, WorldSummary world, List<AuditFinding> findings)
    {
        var colliders = new List<Collider>(4096);
        GetAllSceneObjects(scene, colliders);
        var bridgeDecks = new List<BoxCollider>();
        var bridgeRails = new List<BoxCollider>();
        var pipeLegs = new List<Collider>();
        var waterways = new List<Collider>();

        for (int i = 0; i < colliders.Count; i++)
        {
            Collider col = colliders[i];
            if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;

            string n = col.gameObject.name;
            if (n.StartsWith("BridgeDeck_", StringComparison.Ordinal) && col is BoxCollider db) bridgeDecks.Add(db);
            else if (n.StartsWith("BridgeRail_", StringComparison.Ordinal) && col is BoxCollider rb) bridgeRails.Add(rb);
            else if (n.StartsWith("PipeLeg_", StringComparison.Ordinal) || n.IndexOf("PipeBridgeLeg", StringComparison.OrdinalIgnoreCase) >= 0) pipeLegs.Add(col);
            else if (n.StartsWith("Waterway_", StringComparison.Ordinal)) waterways.Add(col);

            if (IsWhitelistedGhostCollider(col)) continue;
            if (!(col is BoxCollider) && !(col is MeshCollider) && !(col is CapsuleCollider) && !(col is SphereCollider)) continue;

            if (!HasVisibleBackingRenderer(col))
            {
                AddFinding(
                    findings, mapName, "CatA1_GhostCollider", "Blocker",
                    GetPath(col.transform), col.bounds.center, col.GetType().Name,
                    $"Unsichtbarer aktiver Collider ({col.bounds.size.x:F2}x{col.bounds.size.y:F2}x{col.bounds.size.z:F2}m).",
                    $"Ghost {col.GetType().Name} ohne sichtbaren Renderer",
                    col.bounds);
            }
        }

        for (int i = 0; i < bridgeRails.Count; i++)
        {
            BoxCollider rail = bridgeRails[i];
            Transform brParent = rail.transform.parent;
            if (brParent == null) continue;
            BoxCollider deck = bridgeDecks.FirstOrDefault(d => d.transform.parent == brParent);
            if (deck == null) continue;
            float halfW = deck.size.x * 0.5f;
            Vector3 lp = brParent.InverseTransformPoint(rail.bounds.center);
            float innerEdge = Mathf.Abs(lp.x) - rail.size.x * 0.5f;
            if (innerEdge < halfW - 0.65f)
            {
                AddFinding(
                    findings, mapName, "CatA1_WhitelistBlocksBridge", "Blocker",
                    GetPath(rail.transform), rail.bounds.center, "BoxCollider",
                    $"BridgeRail ragt in Fahrbahn (|x|={innerEdge:F2}m < {halfW - 0.65f:F2}m).",
                    "BridgeRail encroaches BridgeDeck",
                    rail.bounds);
            }
        }

        if (world != null)
        {
            for (int i = 0; i < pipeLegs.Count; i++)
            {
                Collider leg = pipeLegs[i];
                Vector2 p2 = new Vector2(leg.bounds.center.x, leg.bounds.center.z);
                for (int r = 0; r < world.Roads.Count; r++)
                {
                    RoadDef rd = world.Roads[r];
                    if (rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "highway") continue;
                    float lim = Math.Max(0.8f, rd.Width * 0.5f - 0.25f);
                    bool hit = false;
                    for (int pi = 0; pi < rd.Points.Count - 1; pi++)
                    {
                        if (DistToSegment2D(p2, rd.Points[pi], rd.Points[pi + 1]) < lim)
                        {
                            AddFinding(
                                findings, mapName, "CatA1_PipeLegOnRoad", "Blocker",
                                GetPath(leg.transform), leg.bounds.center, leg.GetType().Name,
                                $"PipeBridge-Stütze auf {rd.Kind}.",
                                "PipeBridgeLeg on road carriageway",
                                leg.bounds);
                            hit = true;
                            break;
                        }
                    }
                    if (hit) break;
                }

                for (int pi = 0; pi < world.Pois.Count; pi++)
                {
                    PoiDef poi = world.Pois[pi];
                    if (IsPointInsideObb(p2, poi.Center, poi.Size * 0.5f - Vector2.one * 0.35f, poi.YawDeg))
                    {
                        AddFinding(
                            findings, mapName, "CatA1_PipeLegInPoi", "Blocker",
                            GetPath(leg.transform), leg.bounds.center, leg.GetType().Name,
                            $"PipeBridge-Stütze ragt in POI-Innenraum '{poi.Id}'.",
                            "PipeBridgeLeg inside POI interior",
                            leg.bounds);
                    }
                }
            }

            for (int wi = 0; wi < waterways.Count; wi++)
            {
                Collider wc = waterways[wi];
                for (int pi = 0; pi < world.Pois.Count; pi++)
                {
                    PoiDef poi = world.Pois[pi];
                    Vector3 probe = new Vector3(poi.Center.x, wc.bounds.center.y + 5f, poi.Center.y);
                    if (wc.Raycast(new Ray(probe, Vector3.down), out _, 12f))
                    {
                        AddFinding(
                            findings, mapName, "CatA1_WaterwayInPoi", "Blocker",
                            GetPath(wc.transform), probe, wc.GetType().Name,
                            $"Waterway schneidet POI-Zentrum '{poi.Id}'.",
                            "Waterway intersects POI interior",
                            new Bounds(probe, new Vector3(3f, 1.5f, 3f)));
                    }
                }

                for (int r = 0; r < world.Roads.Count; r++)
                {
                    RoadDef rd = world.Roads[r];
                    if (rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "highway") continue;
                    for (int pi = 0; pi < rd.Points.Count - 1; pi++)
                    {
                        Vector2 a = rd.Points[pi];
                        Vector2 b = rd.Points[pi + 1];
                        int samples = Math.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 6f));
                        for (int s = 0; s <= samples; s++)
                        {
                            Vector2 pt = Vector2.Lerp(a, b, s / (float)samples);
                            Vector3 origin = new Vector3(pt.x, wc.bounds.max.y + 2.5f, pt.y);
                            if (!wc.Raycast(new Ray(origin, Vector3.down), out RaycastHit wHit, 8f)) continue;
                            bool covered = bridgeDecks.Any(bd =>
                                pt.x >= bd.bounds.min.x - 1.5f && pt.x <= bd.bounds.max.x + 1.5f &&
                                pt.y >= bd.bounds.min.z - 1.5f && pt.y <= bd.bounds.max.z + 1.5f &&
                                bd.bounds.max.y >= wHit.point.y - 0.1f);
                            if (!covered)
                            {
                                AddFinding(
                                    findings, mapName, "CatA1_WaterwayBlocksRoad", "Blocker",
                                    GetPath(wc.transform), wHit.point, wc.GetType().Name,
                                    $"Waterway schneidet {rd.Kind} ohne Brücke.",
                                    "Waterway blocks road without bridge",
                                    new Bounds(wHit.point, new Vector3(3f, 1.5f, 3f)));
                            }
                        }
                    }
                }
            }
        }
    }

    private static void CheckConvexAndCoarseBoxBlockers(Scene scene, string mapName, List<AuditFinding> findings)
    {
        var colliders = new List<Collider>(4096);
        GetAllSceneObjects(scene, colliders);
        for (int i = 0; i < colliders.Count; i++)
        {
            Collider col = colliders[i];
            if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;

            string name = col.gameObject.name;
            string parentName = col.transform.parent != null ? col.transform.parent.name : string.Empty;
            string pref = GetPrefabAssetName(col.gameObject);
            string combined = $"{name} {parentName} {pref}";

            if (col is MeshCollider mc && mc.convex && ContainsAnyIgnoreCase(combined, ConvexCheckTokens))
            {
                AddFinding(
                    findings, mapName, "CatA2_ConvexMeshCollider", "Blocker",
                    GetPath(col.transform), col.bounds.center, "MeshCollider(convex=true)",
                    $"Konvexer MeshCollider schließt Öffnung ('{pref}').",
                    $"Convex MeshCollider on {ExtractPrefix(name)}",
                    col.bounds);
            }

            if (col is BoxCollider bc)
            {
                if (MatchesForbiddenRootBoxCollider(bc))
                {
                    Vector3 wsr = Vector3.Scale(bc.size, AbsVec(bc.transform.lossyScale));
                    if (wsr.x > 0.6f && wsr.y > 0.6f && wsr.z > 0.6f)
                    {
                        AddFinding(
                            findings, mapName, "CatA2_ForbiddenRootBoxCollider", "Blocker",
                            GetPath(bc.transform), bc.bounds.center, "BoxCollider",
                            $"Verbotener grober Root-AABB-BoxCollider ({wsr.x:F2}x{wsr.y:F2}x{wsr.z:F2}m).",
                            $"Forbidden root BoxCollider on {ExtractPrefix(name)}",
                            bc.bounds);
                        continue;
                    }
                }
            }

            if (col is BoxCollider bc2 && ContainsAnyIgnoreCase(combined, HollowStructureTokens))
            {
                bool isDocBoxcar = name.StartsWith("BoxcarFloor", StringComparison.Ordinal)
                    || name.StartsWith("BoxcarRoof", StringComparison.Ordinal)
                    || name.StartsWith("BoxcarEnd_", StringComparison.Ordinal)
                    || name.StartsWith("BoxcarSide_", StringComparison.Ordinal)
                    || name.StartsWith("BoxcarRamp_", StringComparison.Ordinal);
                if (isDocBoxcar) continue;

                Vector3 ws = Vector3.Scale(bc2.size, AbsVec(bc2.transform.lossyScale));
                if (ws.x <= 1.5f || ws.y <= 1.5f || ws.z <= 1.5f) continue;

                Renderer[] childRends = col.GetComponentsInChildren<Renderer>(false);
                float boxVol = ws.x * ws.y * ws.z;
                float sumSubVol = 0f;
                int subCount = 0;
                for (int ri = 0; ri < childRends.Length; ri++)
                {
                    if (!IsVisibleRenderer(childRends[ri])) continue;
                    Vector3 rs = childRends[ri].bounds.size;
                    sumSubVol += rs.x * rs.y * rs.z;
                    subCount++;
                }

                bool hasOverhead = subCount >= 2 && boxVol > sumSubVol * 1.45f;
                bool isRootBox = bc2.gameObject.GetComponent<MeshFilter>() == null && subCount >= 1;
                bool isLandmarkBox = ContainsAnyIgnoreCase(name, new[] { "ClarifierBasin", "Nordtor_StoneArch", "Landmark_Nordtor", "Checkpoint_Arch", "Checkpoint_QuarantineArch", "WatchtowerGate", "Skybridge", "DeliveryVan_Open", "SignGantry", "B54GantrySign", "Canopy", "Carport", "Tent", "Shelter", "BusStop" });
                if (hasOverhead || isRootBox || isLandmarkBox)
                {
                    AddFinding(
                        findings, mapName, "CatA2_CoarseBoxBlocker", "Blocker",
                        GetPath(col.transform), bc2.bounds.center, "BoxCollider",
                        $"Grober AABB-BoxCollider ({ws.x:F2}x{ws.y:F2}x{ws.z:F2}m, boxVol={boxVol:F1}m3, subVol={sumSubVol:F1}m3) blockiert hohle Struktur.",
                        $"Coarse BoxCollider on {ExtractPrefix(name)}",
                        bc2.bounds);
                }
            }
        }
    }

    private static void CheckAlphaCutoutAndDecoSolidColliders(Scene scene, string mapName, List<AuditFinding> findings)
    {
        var colliders = new List<Collider>(4096);
        GetAllSceneObjects(scene, colliders);
        for (int i = 0; i < colliders.Count; i++)
        {
            Collider col = colliders[i];
            if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
            if (col is TerrainCollider || col is CharacterController) continue;

            string name = col.gameObject.name;
            string pref = GetPrefabAssetName(col.gameObject);
            string combined = $"{name} {pref}";
            bool isTree = combined.IndexOf("Tree_", StringComparison.OrdinalIgnoreCase) >= 0
                || (col.transform.parent != null && col.transform.parent.name.StartsWith("Tree_", StringComparison.Ordinal));
            if (isTree && col is CapsuleCollider cap)
            {
                float r = cap.radius * Math.Max(Math.Abs(cap.transform.lossyScale.x), Math.Abs(cap.transform.lossyScale.z));
                if (r <= 0.45f) continue;
                AddFinding(findings, mapName, "CatA3_OversizedTreeTrunkCollider", "Hoch", GetPath(col.transform), col.bounds.center, "CapsuleCollider",
                    $"Baumstamm-Collider radius={r:F2}m > 0.45m.", "Oversized tree trunk CapsuleCollider", col.bounds);
                continue;
            }

            bool hasFoliageShader = false;
            string hitShader = string.Empty;
            Renderer[] rends = col.GetComponentsInChildren<Renderer>(false);
            for (int ri = 0; ri < rends.Length; ri++)
            {
                Material[] mats = rends[ri].sharedMaterials;
                for (int mi = 0; mi < mats.Length; mi++)
                {
                    Material m = mats[mi];
                    if (m == null || m.shader == null) continue;
                    string sn = m.shader.name ?? string.Empty;
                    if (sn.IndexOf("ZSE/FoliageWind", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sn.IndexOf("ZSE/FoliageCutout", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        hasFoliageShader = true;
                        hitShader = sn;
                        break;
                    }
                }
                if (hasFoliageShader) break;
            }

            bool isChain = combined.IndexOf("Chain", StringComparison.OrdinalIgnoreCase) >= 0
                && combined.IndexOf("Chainlink", StringComparison.OrdinalIgnoreCase) < 0;
            // MAP-QA-01: Solid tactical-cover V5 props ("Composter" contains "Poster", "CableSpool" contains "Cable")
            // match MapFullQaAndInvisibleWallAuditTests whitelist so they are not misclassified as alpha-cutout deco.
            bool isSolidV5CoverProp =
                combined.IndexOf("Composter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("CompostBin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("CableSpool", StringComparison.OrdinalIgnoreCase) >= 0 ||
                combined.IndexOf("WireSpool", StringComparison.OrdinalIgnoreCase) >= 0;
            bool decoName = !isSolidV5CoverProp && (isChain || HasAncestorToken(col.transform, AlphaCutoutDecoTokens));
            if (!hasFoliageShader && !decoName) continue;
            if (!decoName && hasFoliageShader && col.transform.GetComponent<MeshRenderer>() == null && name.StartsWith("Walkable_", StringComparison.Ordinal))
                continue;

            AddFinding(
                findings, mapName, "CatA3_AlphaOrDecoSolidCollider", "Hoch",
                GetPath(col.transform), col.bounds.center, col.GetType().Name,
                hasFoliageShader ? $"Solid Collider auf '{hitShader}'." : $"Solid Collider auf Deko '{name}'.",
                hasFoliageShader ? $"Solid collider on {hitShader}" : $"Solid collider on deco {ExtractPrefix(name)}",
                col.bounds);
        }
    }

    private static void CheckColliderMatchesVisualBounds(Scene scene, string mapName, List<AuditFinding> findings)
    {
        var colliders = new List<Collider>(4096);
        GetAllSceneObjects(scene, colliders);
        for (int i = 0; i < colliders.Count; i++)
        {
            Collider col = colliders[i];
            if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
            if (col is TerrainCollider || col is CharacterController || IsWhitelistedGhostCollider(col)) continue;

            string name = col.gameObject.name;
            if (name.IndexOf("HeadHitbox", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("BodyHitbox", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("InteriorVolume", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("ExfilZone", StringComparison.OrdinalIgnoreCase) >= 0) continue;

            if (!TryComputeRendererBounds(col.transform, out Bounds visWorld, includeParentIfNone: true)) continue;

            float overMinX, overMaxX, overMinZ, overMaxZ, overMaxY;
            if (col is BoxCollider bc)
            {
                Bounds vl = TransformWorldBoundsToLocal(visWorld, bc.transform);
                Bounds cl = new Bounds(bc.center, bc.size);
                Vector3 sa = AbsVec(bc.transform.lossyScale);
                overMinX = (vl.min.x - cl.min.x) * sa.x;
                overMaxX = (cl.max.x - vl.max.x) * sa.x;
                overMinZ = (vl.min.z - cl.min.z) * sa.z;
                overMaxZ = (cl.max.z - vl.max.z) * sa.z;
                overMaxY = (cl.max.y - vl.max.y) * sa.y;
            }
            else
            {
                Bounds cb = col.bounds;
                overMinX = visWorld.min.x - cb.min.x;
                overMaxX = cb.max.x - visWorld.max.x;
                overMinZ = visWorld.min.z - cb.min.z;
                overMaxZ = cb.max.z - visWorld.max.z;
                overMaxY = cb.max.y - visWorld.max.y;
            }

            float maxOver = Math.Max(overMaxY, Math.Max(Math.Max(overMinX, overMaxX), Math.Max(overMinZ, overMaxZ)));
            if (maxOver > MarginToleranceMeters)
            {
                string sev = maxOver > 1.0f ? "Blocker" : "Hoch";
                AddFinding(
                    findings, mapName, "CatA4_OversizedColliderMargin", sev,
                    GetPath(col.transform), col.bounds.center, col.GetType().Name,
                    $"Collider steht {maxOver:F2}m (>0.25m) über sichtbares Mesh über (dx-={overMinX:F2}, dx+={overMaxX:F2}, dz-={overMinZ:F2}, dz+={overMaxZ:F2}, dy+={overMaxY:F2}).",
                    $"Oversized collider margin on {ExtractPrefix(name)}",
                    col.bounds);
            }
        }
    }

    private static void CheckNormalsAlphaScaleAndFrustumBounds(Scene scene, string mapName, List<AuditFinding> findings)
    {
        var renderers = new List<MeshRenderer>(8192);
        GetAllSceneObjects(scene, renderers);
        var meshBoundsCache = new Dictionary<Mesh, string>();
        var groundChecked = new HashSet<MeshRenderer>();

        for (int i = 0; i < renderers.Count; i++)
        {
            MeshRenderer mr = renderers[i];
            if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
            MeshFilter mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Mesh mesh = mf.sharedMesh;
            string name = mr.gameObject.name;
            string path = GetPath(mr.transform);
            bool isStructural = ContainsAnyIgnoreCase(name, StructuralRendererTokens)
                || (mr.transform.parent != null && ContainsAnyIgnoreCase(mr.transform.parent.name, StructuralRendererTokens));
            bool isWaterway = name.StartsWith("Waterway_", StringComparison.Ordinal);

            if (!meshBoundsCache.TryGetValue(mesh, out string bErr))
            {
                bErr = ComputeMeshBoundsDiscrepancy(mesh);
                meshBoundsCache[mesh] = bErr;
            }
            if (!string.IsNullOrEmpty(bErr) && (isStructural || isWaterway))
            {
                AddFinding(findings, mapName, "CatA5_BadFrustumBounds", "Hoch", path, mr.bounds.center, $"MeshFilter({mesh.name})",
                    bErr, "Bad mesh.bounds frustum culling AABB", mr.bounds);
            }

            if (!isStructural && !isWaterway) continue;

            Material[] mats = mr.sharedMaterials;
            bool backCull = false;
            if (!isWaterway && mats != null)
            {
                for (int mi = 0; mi < mats.Length; mi++)
                {
                    Material mat = mats[mi];
                    if (mat == null || mat.shader == null) continue;
                    if (!mat.HasProperty("_Cull") || Mathf.RoundToInt(mat.GetFloat("_Cull")) == 2) backCull = true;
                    string mn = mat.name ?? string.Empty;
                    string sn = mat.shader.name ?? string.Empty;
                    if (ContainsAnyIgnoreCase(mn, LegitAlphaMatTokens) || ContainsAnyIgnoreCase(name, LegitAlphaMatTokens)) continue;
                    bool isAlpha = mat.renderQueue >= 2450
                        || (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") >= 0.5f)
                        || (mat.HasProperty("_AlphaClip") && mat.GetFloat("_AlphaClip") >= 0.5f)
                        || sn.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0
                        || sn.IndexOf("Cutout", StringComparison.OrdinalIgnoreCase) >= 0
                        || sn.IndexOf("Foliage", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isAlpha)
                    {
                        AddFinding(findings, mapName, "CatA5_UnwantedAlphaMaterial", "Hoch", path, mr.bounds.center, mn,
                            $"Ungewolltes Alpha-/Transparent-Material auf solider Struktur (shader={sn}, q={mat.renderQueue}).",
                            $"Unwanted alpha material {mn}", mr.bounds);
                    }
                }
            }

            Vector3 ls = mr.transform.lossyScale;
            if (!isWaterway && ls.x * ls.y * ls.z < 0f && backCull)
            {
                AddFinding(findings, mapName, "CatA5_NegativeScaleFlip", "Blocker", path, mr.bounds.center, "Transform",
                    $"Negative scale determinant ({ls.x:F2},{ls.y:F2},{ls.z:F2}) mit Backface-Culling.",
                    "Negative scale determinant flips normals", mr.bounds);
            }

            bool isGroundSurface = IsTrueGroundSurfaceMeshName(name);
            if ((isGroundSurface || !isWaterway) && groundChecked.Add(mr))
            {
                Vector3[] verts = mesh.vertices;
                if (verts == null || verts.Length < 3) continue;
                bool isFlat = isGroundSurface && mr.bounds.size.y < 0.08f;
                float topY = mr.bounds.max.y - (isGroundSurface ? 0.08f : 0.02f);
                int bad = 0, up = 0, top = 0;
                Matrix4x4 l2w = mr.transform.localToWorldMatrix;
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    int[] tris = mesh.GetTriangles(sm);
                    for (int ti = 0; ti + 2 < tris.Length; ti += 3)
                    {
                        Vector3 v0 = l2w.MultiplyPoint3x4(verts[tris[ti]]);
                        Vector3 v1 = l2w.MultiplyPoint3x4(verts[tris[ti + 1]]);
                        Vector3 v2 = l2w.MultiplyPoint3x4(verts[tris[ti + 2]]);
                        Vector3 cross = Vector3.Cross(v1 - v0, v2 - v0);
                        float mag = cross.magnitude;
                        if (mag < 1e-4f) continue;
                        Vector3 wn = cross / mag;
                        if (Mathf.Abs(wn.y) < 0.7f) continue;
                        if (!isFlat && (v0.y + v1.y + v2.y) / 3f < topY) continue;
                        top++;
                        if (wn.y < -0.7f) bad++;
                        else up++;
                    }
                }
                bool failed = isGroundSurface
                    ? (top > 0 && bad > 0 && (isFlat ? bad * 2 >= top : bad * 4 >= top))
                    : (top > 0 && bad > 0 && up == 0);
                if (failed)
                {
                    AddFinding(findings, mapName, "CatA5_InvertedGroundNormals", "Blocker", path, mr.bounds.center, $"Mesh({mesh.name})",
                        isGroundSurface ? $"{bad}/{top} horizontale Top-Dreiecke zeigen nach unten." : $"{bad}/{top} oberste Dreiecke ausschließlich nach unten.",
                        $"Inverted ground winding on {ExtractPrefix(name)}", mr.bounds);
                }
            }
        }
    }

    private static void CheckWalkthroughCapsules(Scene scene, string mapName, List<AuditFinding> findings)
    {
        Physics.SyncTransforms();
        var tfs = new List<Transform>(8192);
        GetAllSceneObjects(scene, tfs);
        var siloZones = new List<(Vector2 center, float radius)>();
        for (int si = 0; si < tfs.Count; si++)
        {
            Transform st = tfs[si];
            if (st == null || !st.gameObject.activeInHierarchy || !st.name.StartsWith("Silo_", StringComparison.Ordinal)) continue;
            if (TryComputeRendererBounds(st, out Bounds sb))
                siloZones.Add((new Vector2(sb.center.x, sb.center.z), Math.Max(sb.extents.x, sb.extents.z)));
        }
        for (int i = 0; i < tfs.Count; i++)
        {
            Transform tf = tfs[i];
            if (tf == null || !tf.gameObject.activeInHierarchy) continue;
            string n = tf.name;

            if (n.StartsWith("DoorLeaf_", StringComparison.Ordinal))
            {
                CheckDoorWalkthrough(mapName, tf, findings);
            }
            else if (n.StartsWith("ParcelGate_", StringComparison.Ordinal) ||
                     n.StartsWith("BackGardenGate_", StringComparison.Ordinal) ||
                     n.StartsWith("AllotmentFenceGate_", StringComparison.Ordinal) ||
                     n.StartsWith("BlockGardenFenceGate_", StringComparison.Ordinal) ||
                     n.StartsWith("Prop_GardenGate", StringComparison.OrdinalIgnoreCase))
            {
                Vector3 baseCenter = tf.position;
                if (TryComputeRendererBounds(tf, out Bounds gb)) baseCenter = new Vector3(gb.center.x, gb.min.y, gb.center.z);
                Vector3 s = baseCenter - tf.forward * 1.15f;
                Vector3 e = baseCenter + tf.forward * 1.15f;
                s.y = SampleWalkableHeight(s, baseCenter.y);
                e.y = SampleWalkableHeight(e, baseCenter.y);
                CheckCapsuleSegment(mapName, "CatA6_GateBlocked", GetPath(tf), s, e, findings, allowWalkableSurfaceSlope: true);
            }
            else if (n.StartsWith("BridgeDeck_", StringComparison.Ordinal) && tf.TryGetComponent(out BoxCollider deck))
            {
                float topY = deck.center.y + deck.size.y * 0.5f;
                float halfLen = Math.Max(0.5f, deck.size.z * 0.5f - 0.5f);
                if (deck.size.x >= 6.0f)
                {
                    float maxLane = Math.Max(0.4f, deck.size.x * 0.5f - 1.35f);
                    float[] lanes = { -maxLane, 0f, maxLane };
                    bool anyClear = false;
                    RaycastHit firstHit = default;
                    float firstDist = 0f;
                    bool hasFirstHit = false;
                    for (int li = 0; li < lanes.Length; li++)
                    {
                        bool laneClear = true;
                        float[] subs = { lanes[li] - 0.62f, lanes[li], lanes[li] + 0.62f };
                        for (int si = 0; si < subs.Length; si++)
                        {
                            Vector3 s = tf.TransformPoint(new Vector3(deck.center.x + subs[si], topY, -halfLen));
                            Vector3 e = tf.TransformPoint(new Vector3(deck.center.x + subs[si], topY, halfLen));
                            if (TryFindCapsuleSegmentHit(s, e, false, PlayerHeight, out RaycastHit bh, out float bd))
                            {
                                laneClear = false;
                                if (!hasFirstHit) { firstHit = bh; firstDist = bd; hasFirstHit = true; }
                                break;
                            }
                        }
                        if (laneClear) { anyClear = true; break; }
                    }
                    if (!anyClear && hasFirstHit)
                    {
                        AddFinding(findings, mapName, "CatA6_BridgeBlocked", "Blocker", GetPath(tf), firstHit.point, firstHit.collider.GetType().Name,
                            $"Alle Spuren der Brücke ({deck.size.x:F1}m) blockiert durch '{GetPath(firstHit.collider.transform)}' bei d={firstHit.distance:F2}m/{firstDist:F2}m.",
                            $"CatA6_BridgeBlocked hit by {ExtractPrefix(firstHit.collider.gameObject.name)}", firstHit.collider.bounds);
                    }
                }
                else
                {
                    CheckCapsuleSegment(mapName, "CatA6_BridgeBlocked", GetPath(tf),
                        tf.TransformPoint(new Vector3(deck.center.x, topY, -halfLen)),
                        tf.TransformPoint(new Vector3(deck.center.x, topY, halfLen)), findings);
                }
            }
            else if (n.StartsWith("PipeBridge_", StringComparison.Ordinal))
            {
                foreach (Transform seg in tf)
                {
                    if (!seg.name.StartsWith("PipeBridgeSeg_", StringComparison.Ordinal)) continue;
                    Vector3 midPos = seg.position;
                    Vector2 midXZ = new Vector2(midPos.x, midPos.z);
                    bool inSilo = false;
                    for (int si = 0; si < siloZones.Count; si++)
                        if (Vector2.Distance(midXZ, siloZones[si].center) < siloZones[si].radius + 0.6f) { inSilo = true; break; }
                    if (inSilo) continue;

                    if (!Physics.Raycast(midPos + Vector3.up * 2.5f, Vector3.down, out RaycastHit gHit, 8.0f, ~0, QueryTriggerInteraction.Ignore))
                        continue;
                    float gy = gHit.point.y;
                    Vector3 s = new Vector3(midPos.x, gy, midPos.z) - seg.right * 1.4f;
                    Vector3 e = new Vector3(midPos.x, gy, midPos.z) + seg.right * 1.4f;
                    if (TryFindCapsuleSegmentHit(s, e, true, 2.20f, out RaycastHit hit, out float dist))
                    {
                        AddFinding(findings, mapName, "CatA6_PipeBridgeLowClearance", "Hoch", GetPath(seg), hit.point, hit.collider.GetType().Name,
                            $"Under-span CapsuleCast (r=0.38, h=2.20m) trifft '{GetPath(hit.collider.transform)}' bei d={hit.distance:F2}m/{dist:F2}m.",
                            "PipeBridge low clearance", hit.collider.bounds);
                    }
                }
            }
            else if (n.IndexOf("Skybridge", StringComparison.OrdinalIgnoreCase) >= 0 &&
                     n.IndexOf("Pier", StringComparison.OrdinalIgnoreCase) < 0 &&
                     tf.GetComponentInChildren<Renderer>() != null)
            {
                if (TryComputeRendererBounds(tf, out Bounds sb))
                {
                    RaycastHit[] hits = Physics.RaycastAll(new Vector3(sb.center.x, sb.min.y + 0.5f, sb.center.z), Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
                    bool foundGround = false;
                    RaycastHit bestHit = default;
                    float bestY = float.NegativeInfinity;
                    for (int hi = 0; hi < hits.Length; hi++)
                    {
                        RaycastHit h = hits[hi];
                        if (h.collider == null || h.point.y > sb.min.y + 0.05f) continue;
                        bool isSkybridgeSelf = false;
                        for (Transform p = h.collider.transform; p != null; p = p.parent)
                        {
                            if (p.name.IndexOf("Skybridge", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                isSkybridgeSelf = true;
                                break;
                            }
                        }
                        if (isSkybridgeSelf) continue;
                        if (h.point.y > bestY)
                        {
                            bestY = h.point.y;
                            bestHit = h;
                            foundGround = true;
                        }
                    }
                    if (foundGround)
                    {
                        float clearH = sb.min.y - bestHit.point.y;
                        if (clearH < 2.2f)
                        {
                            AddFinding(findings, mapName, "CatA6_SkybridgeLowClearance", "Hoch", GetPath(tf), bestHit.point, "Skybridge",
                                $"Lichte Höhe unter Skybridge {clearH:F2}m < 2.20m.", "Skybridge low clearance", sb);
                        }
                    }
                }
            }
            else if (n.StartsWith("RailCar_", StringComparison.Ordinal) && n.EndsWith("_boxcar", StringComparison.OrdinalIgnoreCase))
            {
                Transform fTf = tf.Find("BoxcarFloor");
                float floorY = fTf != null && fTf.TryGetComponent(out BoxCollider fbc)
                    ? fTf.TransformPoint(new Vector3(0f, fbc.size.y * 0.5f, 0f)).y
                    : tf.position.y + 0.85f;
                Vector3 pW = tf.TransformPoint(new Vector3(-1.15f, 0f, 0f));
                Vector3 pE = tf.TransformPoint(new Vector3(1.15f, 0f, 0f));
                pW.y = floorY;
                pE.y = floorY;
                CheckCapsuleSegment(mapName, "CatA6_BoxcarDoorwayBlocked", GetPath(tf), pW, pE, findings);
            }
        }

        List<Vector3> spawns = ExtractPlayerSpawns(scene);
        for (int i = 0; i < spawns.Count; i++)
        {
            Vector3 sp = spawns[i];
            if (!Physics.Raycast(sp + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 3.0f, ~0, QueryTriggerInteraction.Ignore))
                AddFinding(findings, mapName, "CatA6_SpawnNotGrounded", "Blocker", $"PlayerSpawn_{i}", sp, "LargeMapWorldRuntime", "Kein Boden unter PlayerSpawn.", "Ungrounded PlayerSpawn", new Bounds(sp, Vector3.one));
            else
                CheckCapsuleOverlap(mapName, "CatA6_SpawnBlocked", $"PlayerSpawn_{i}", hit.point, findings);
        }
    }

    private static void CheckDoorWalkthrough(string mapName, Transform leaf, List<AuditFinding> findings)
    {
        string[] parts = leaf.name.Split('_');
        if (parts.Length < 6) return;
        float edgeRotY;
        switch (parts[4])
        {
            case "N": edgeRotY = 180f; break;
            case "E": edgeRotY = 270f; break;
            case "S": edgeRotY = 0f; break;
            case "W": edgeRotY = 90f; break;
            default: return;
        }
        Transform bldRoot = leaf.parent;
        while (bldRoot != null)
        {
            if (bldRoot.name.StartsWith("Floor_", StringComparison.Ordinal) && bldRoot.parent != null)
            {
                bldRoot = bldRoot.parent;
                break;
            }
            if (bldRoot.name.StartsWith("Walkable_", StringComparison.Ordinal) ||
                bldRoot.name.StartsWith("Poi_", StringComparison.OrdinalIgnoreCase) ||
                (bldRoot.parent != null && IsLargeContainer(bldRoot.parent)))
                break;
            bldRoot = bldRoot.parent;
        }
        if (bldRoot == null) return;

        Quaternion edgeRot = Quaternion.Euler(0f, edgeRotY, 0f);
        Vector3 worldTan = bldRoot.TransformDirection(edgeRot * Vector3.right).normalized;
        Vector3 worldNorm = bldRoot.TransformDirection(edgeRot * Vector3.forward).normalized;
        Vector3 rayOrigin = leaf.position + Vector3.up * 1.15f;
        float dR = RaycastWallJamb(rayOrigin, worldTan, 1.90f, bldRoot);
        float dL = RaycastWallJamb(rayOrigin, -worldTan, 1.90f, bldRoot);
        if (dR > 1.85f || dL > 1.85f) return;
        Vector3 center = leaf.position + worldTan * (dR < dL ? -0.73f : 0.73f);
        CheckCapsuleSegment(mapName, "CatA6_DoorBlocked", GetPath(leaf), center - worldNorm * 1.05f, center + worldNorm * 1.05f, findings);
    }

    private static float RaycastWallJamb(Vector3 origin, Vector3 dir, float maxDist, Transform bldRoot)
    {
        RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
        float best = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || !c.transform.IsChildOf(bldRoot)) continue;
            string hn = c.gameObject.name;
            bool isWall = hn.StartsWith("CombinedShell_ExtWall", StringComparison.Ordinal)
                || hn.StartsWith("CombinedShell_IntWall", StringComparison.Ordinal)
                || hn.StartsWith("ExtWall_", StringComparison.Ordinal)
                || hn.StartsWith("IntWall_", StringComparison.Ordinal);
            if (!isWall && c.transform.parent != null)
            {
                string pn = c.transform.parent.name;
                isWall = pn.StartsWith("ExtWall_", StringComparison.Ordinal) || pn.StartsWith("IntWall_", StringComparison.Ordinal);
            }
            if (isWall && hits[i].distance < best) best = hits[i].distance;
        }
        return best;
    }

    private static float SampleWalkableHeight(Vector3 probe, float fallbackY)
    {
        RaycastHit[] hits = Physics.RaycastAll(new Vector3(probe.x, fallbackY + 2.5f, probe.z), Vector3.down, 5.5f, ~0, QueryTriggerInteraction.Ignore);
        float bestY = fallbackY;
        float bestDist = float.MaxValue;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.isTrigger || c is CharacterController) continue;
            if (c is TerrainCollider || IsWalkableSurfaceColliderName(c.gameObject.name))
            {
                float d = Math.Abs(hits[i].point.y - fallbackY);
                if (d < bestDist) { bestDist = d; bestY = hits[i].point.y; }
            }
        }
        return bestY;
    }

    private static bool TryFindCapsuleSegmentHit(Vector3 start, Vector3 end, bool allowWalkableSurfaceSlope, float capsuleHeight, out RaycastHit blockingHit, out float dist)
    {
        blockingHit = default;
        Vector3 delta = end - start;
        dist = delta.magnitude;
        if (dist < 0.05f) return false;
        Vector3 dir = delta / dist;
        Vector3 p1 = start + Vector3.up * (PlayerStepOffset + PlayerRadius);
        Vector3 p2 = start + Vector3.up * Math.Max(PlayerStepOffset + PlayerRadius + 0.05f, capsuleHeight - PlayerRadius);
        float maxSurfaceY = Math.Max(start.y, end.y) + PlayerStepOffset;
        RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, PlayerRadius, dir, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.isTrigger || c is TerrainCollider || c is CharacterController) continue;
            string cn = c.gameObject.name;
            if (cn.StartsWith("BoxcarFloor", StringComparison.Ordinal) || cn.StartsWith("BridgeDeck_", StringComparison.Ordinal) ||
                cn.StartsWith("BridgeRamp_", StringComparison.Ordinal) || cn.StartsWith("HelipadDeck", StringComparison.Ordinal) ||
                cn.StartsWith("HelipadRamp", StringComparison.Ordinal)) continue;
            if (allowWalkableSurfaceSlope && IsWalkableSurfaceColliderName(cn) && hits[i].normal.y > 0.65f && hits[i].point.y <= maxSurfaceY)
                continue;
            blockingHit = hits[i];
            return true;
        }
        return false;
    }

    private static void CheckCapsuleSegment(string mapName, string category, string path, Vector3 start, Vector3 end, List<AuditFinding> findings, bool allowWalkableSurfaceSlope = false)
    {
        if (TryFindCapsuleSegmentHit(start, end, allowWalkableSurfaceSlope, PlayerHeight, out RaycastHit hit, out float dist))
        {
            AddFinding(findings, mapName, category, "Blocker", path, hit.point, hit.collider.GetType().Name,
                $"Kapsel blockiert durch '{GetPath(hit.collider.transform)}' bei d={hit.distance:F2}m/{dist:F2}m.",
                $"{category} hit by {ExtractPrefix(hit.collider.gameObject.name)}", hit.collider.bounds);
        }
    }

    private static void CheckCapsuleOverlap(string mapName, string category, string path, Vector3 groundPos, List<AuditFinding> findings)
    {
        Vector3 p1 = groundPos + Vector3.up * (PlayerStepOffset + PlayerRadius);
        Vector3 p2 = groundPos + Vector3.up * (PlayerHeight - PlayerRadius);
        Collider[] cols = Physics.OverlapCapsule(p1, p2, PlayerRadius, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < cols.Length; i++)
        {
            Collider c = cols[i];
            if (c == null || c.isTrigger || c is TerrainCollider || c is CharacterController) continue;
            AddFinding(findings, mapName, category, "Blocker", path, groundPos, c.GetType().Name,
                $"Kapsel überlappt '{GetPath(c.transform)}'.", $"{category} overlap {ExtractPrefix(c.gameObject.name)}", c.bounds);
            return;
        }
    }

    private static void CheckShadersMaterialsPrimitivesProbesAndLods(Scene scene, string mapName, bool isRaidMap, List<AuditFinding> findings)
    {
        var rends = new List<Renderer>(8192);
        GetAllSceneObjects(scene, rends);
        for (int i = 0; i < rends.Count; i++)
        {
            Renderer r = rends[i];
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer) continue;
            if (string.Equals(r.GetType().Name, "PanelRenderer", StringComparison.Ordinal)) continue;
            string path = GetPath(r.transform);
            string name = r.gameObject.name;

            if (r is MeshRenderer mr && mr.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
            {
                string mn = mf.sharedMesh.name ?? string.Empty;
                bool isDefault = string.Equals(AssetDatabase.GetAssetPath(mf.sharedMesh), "Library/unity default resources", StringComparison.OrdinalIgnoreCase);
                bool isPrim = PrimitiveMeshNames.Any(p => string.Equals(mn, p, StringComparison.OrdinalIgnoreCase));
                if (isDefault && isPrim && !HasAncestorToken(mr.transform, PrimitiveWhitelistTokens))
                {
                    AddFinding(findings, mapName, "CatB_UnityPrimitive", "Mittel", path, mr.bounds.center, $"MeshFilter({mn})",
                        "Sichtbares Unity-Primitive in Szene.", $"Unity primitive {mn}", mr.bounds);
                }
            }

            Material[] mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0)
            {
                AddFinding(findings, mapName, "CatB_NullMaterial", "Hoch", path, r.bounds.center, r.GetType().Name, "Leere sharedMaterials.", "Empty sharedMaterials", r.bounds);
                continue;
            }

            bool isInterior = HasAncestorToken(r.transform, new[] { "IntWall_", "DoorLeaf_", "InteriorProps", "InteriorLoot" })
                || name.StartsWith("Floor_", StringComparison.Ordinal) || name.StartsWith("Ceiling_", StringComparison.Ordinal);
            bool isPolice = HasAncestorToken(r.transform, new[] { "Police", "Polizei", "RTW" });
            bool isLargePaved = name.StartsWith("PavedZone_", StringComparison.Ordinal) && (r.bounds.size.x * r.bounds.size.z > 40f || Math.Max(r.bounds.size.x, r.bounds.size.z) > 8f);
            bool isVeh = IsUnderVehicleRoot(r.transform);

            for (int mi = 0; mi < mats.Length; mi++)
            {
                Material m = mats[mi];
                if (m == null)
                {
                    AddFinding(findings, mapName, "CatB_NullMaterial", "Hoch", path, r.bounds.center, r.GetType().Name, $"Material slot {mi} ist null.", "Null material slot", r.bounds);
                    continue;
                }
                if (m.shader == null || string.Equals(m.shader.name, "Hidden/InternalErrorShader", StringComparison.Ordinal))
                {
                    AddFinding(findings, mapName, "CatB_ErrorShader", "Blocker", path, r.bounds.center, m.name, "Hidden/InternalErrorShader oder null Shader.", "Error shader material", r.bounds);
                }
                if (!isRaidMap) continue;
                if (string.Equals(m.name, "Mat_CarBodyPoliceBlue", StringComparison.OrdinalIgnoreCase) && !isPolice)
                    AddFinding(findings, mapName, "CatB_WrongPoliceMat", "Mittel", path, r.bounds.center, m.name, "Polizei-Lack außerhalb Polizei-Fahrzeug.", "Mat_CarBodyPoliceBlue misuse", r.bounds);
                if (string.Equals(m.name, "Mat_WoodWeathered", StringComparison.OrdinalIgnoreCase) && isInterior && name.IndexOf("Boarded", StringComparison.OrdinalIgnoreCase) < 0)
                    AddFinding(findings, mapName, "CatB_WoodWeatheredInterior", "Mittel", path, r.bounds.center, m.name, "Außenholz im Innenraum.", "Mat_WoodWeathered interior", r.bounds);
                if (string.Equals(m.name, "Mat_V4_Sidewalk_Weathered", StringComparison.OrdinalIgnoreCase) && isLargePaved)
                    AddFinding(findings, mapName, "CatB_SidewalkMatOnPavedZone", "Mittel", path, r.bounds.center, m.name, "Gehweg-Material auf großer PavedZone.", "Mat_V4_Sidewalk_Weathered on PavedZone", r.bounds);
            }

            if (isRaidMap && isVeh)
            {
                uint mask = r.renderingLayerMask;
                if ((mask & ZseRenderingLayers.VehicleMask) == 0u || (mask & ZseRenderingLayers.DecalMask) != 0u)
                {
                    AddFinding(findings, mapName, "CatB_VehicleLayerMask", "Mittel", path, r.bounds.center, "Renderer",
                        $"Vehicle renderingLayerMask=0x{mask:X}.", "Vehicle missing VehicleMask / Decal excluded", r.bounds);
                }
            }
        }

        var probes = new List<ReflectionProbe>(64);
        GetAllSceneObjects(scene, probes);
        for (int i = 0; i < probes.Count; i++)
        {
            ReflectionProbe rp = probes[i];
            if (rp == null || !rp.enabled || !rp.gameObject.activeInHierarchy) continue;
            bool unbaked = (rp.mode == ReflectionProbeMode.Baked && rp.bakedTexture == null)
                || (rp.mode == ReflectionProbeMode.Custom && rp.customBakedTexture == null);
            if (unbaked)
            {
                AddFinding(findings, mapName, "CatB_UnbakedReflectionProbe", "Hoch", GetPath(rp.transform), rp.transform.position,
                    $"ReflectionProbe({rp.mode})", "Ungebackene Cubemap.", "Unbaked ReflectionProbe");
            }
        }

        if (isRaidMap)
        {
            var cams = new List<Camera>(8);
            GetAllSceneObjects(scene, cams);
            for (int i = 0; i < cams.Count; i++)
            {
                Camera c = cams[i];
                if (c != null && c.gameObject.activeInHierarchy && (c.CompareTag("MainCamera") || string.Equals(c.name, "Main Camera", StringComparison.Ordinal)) && c.farClipPlane < 650f)
                {
                    AddFinding(findings, mapName, "CatB_CameraFarClip", "Mittel", GetPath(c.transform), c.transform.position, "Camera",
                        $"farClipPlane={c.farClipPlane:F1}m < 650m.", "Main Camera farClipPlane < 650m");
                }
            }
        }

        var lods = new List<LODGroup>(1024);
        GetAllSceneObjects(scene, lods);
        for (int i = 0; i < lods.Count; i++)
        {
            LODGroup lg = lods[i];
            if (lg == null || !lg.enabled || !lg.gameObject.activeInHierarchy) continue;
            LOD[] arr = lg.GetLODs();
            if (arr == null || arr.Length == 0 || arr[0].renderers == null || arr[0].renderers.All(x => x == null))
            {
                AddFinding(findings, mapName, "CatB_BrokenLodGroup", "Hoch", GetPath(lg.transform), lg.transform.position, "LODGroup",
                    "Leere LOD0-Renderer.", "Broken LODGroup (empty LOD0)");
                continue;
            }
            for (int li = 1; li < arr.Length; li++)
            {
                if (arr[li].screenRelativeTransitionHeight >= arr[li - 1].screenRelativeTransitionHeight)
                {
                    AddFinding(findings, mapName, "CatB_BrokenLodGroup", "Mittel", GetPath(lg.transform), lg.transform.position, "LODGroup",
                        $"LOD{li} transitionHeight nicht monoton.", "Non-monotonic LODGroup transition heights");
                }
            }
        }
    }

    private static void CheckRaidVisualDetails(Scene scene, string mapName, WorldSummary world, List<AuditFinding> findings)
    {
        var tfs = new List<Transform>(8192);
        GetAllSceneObjects(scene, tfs);
        var occ = new Dictionary<string, string>(4096, StringComparer.Ordinal);
        var wallBounds = new List<Bounds>(4096);
        var corners = new List<Vector2>(1024);
        var ivies = new List<Transform>(512);
        var downspouts = new List<Transform>(256);

        for (int i = 0; i < tfs.Count; i++)
        {
            Transform t = tfs[i];
            if (t == null || !t.gameObject.activeInHierarchy) continue;
            string n = t.name;
            if (n.StartsWith("ExtWall_", StringComparison.Ordinal))
            {
                Renderer r = t.GetComponentInChildren<Renderer>(false);
                if (r != null) wallBounds.Add(r.bounds);
            }
            else if (n.StartsWith("Corner_", StringComparison.Ordinal))
            {
                corners.Add(new Vector2(t.position.x, t.position.z));
                Renderer r = t.GetComponentInChildren<Renderer>(false);
                if (r != null) wallBounds.Add(r.bounds);
            }
            else if (n.StartsWith("ApocIvy_", StringComparison.Ordinal)) ivies.Add(t);
            else if (n.StartsWith("Downspout_", StringComparison.Ordinal)) downspouts.Add(t);

            if ((n.StartsWith("ExtWall_", StringComparison.Ordinal) || n.StartsWith("IntWall_", StringComparison.Ordinal) ||
                 n.StartsWith("Floor_", StringComparison.Ordinal) || n.StartsWith("Ceiling_", StringComparison.Ordinal) ||
                 n.StartsWith("Roof_", StringComparison.Ordinal)) && t.GetComponent<MeshRenderer>() != null)
            {
                string prefix = n.Substring(0, n.IndexOf('_'));
                Vector3 p = t.position;
                string key = $"{prefix}|{Mathf.RoundToInt(p.x * 100f)}|{Mathf.RoundToInt(p.y * 100f)}|{Mathf.RoundToInt(p.z * 100f)}|{(Mathf.RoundToInt(t.eulerAngles.y / 5f) * 5) % 360}";
                if (occ.TryGetValue(key, out string dup))
                {
                    AddFinding(findings, mapName, "CatB_DuplicateModuleZFighting", "Mittel", GetPath(t), p, prefix,
                        $"Doppelt platziert mit '{dup}'.", $"Coplanar duplicate {prefix}", new Bounds(p, Vector3.one * 2f));
                }
                else occ[key] = GetPath(t);
            }
        }

        for (int i = 0; i < ivies.Count; i++)
        {
            Transform ivy = ivies[i];
            Vector3 p = ivy.position;
            float bestSq = float.MaxValue;
            for (int wi = 0; wi < wallBounds.Count; wi++)
            {
                Bounds b = wallBounds[wi];
                if (p.y < b.min.y - 1.2f || p.y > b.max.y + 0.5f) continue;
                float dx = p.x < b.min.x ? b.min.x - p.x : (p.x > b.max.x ? p.x - b.max.x : 0f);
                float dz = p.z < b.min.z ? b.min.z - p.z : (p.z > b.max.z ? p.z - b.max.z : 0f);
                float dSq = dx * dx + dz * dz;
                if (dSq < bestSq) bestSq = dSq;
            }
            float best = Mathf.Sqrt(bestSq);
            if (best > 0.45f)
                AddFinding(findings, mapName, "CatB_FloatingIvy", "Mittel", GetPath(ivy), p, "ApocIvy", $"Abstand {best:F2}m > 0.45m zur Wand.", "Floating ApocIvy", new Bounds(p, Vector3.one * 1.2f));
        }

        for (int i = 0; i < downspouts.Count; i++)
        {
            Transform ds = downspouts[i];
            Vector2 dp = new Vector2(ds.position.x, ds.position.z);
            float bestSq = float.MaxValue;
            for (int ci = 0; ci < corners.Count; ci++)
            {
                float dSq = (dp - corners[ci]).sqrMagnitude;
                if (dSq < bestSq) bestSq = dSq;
            }
            float best = Mathf.Sqrt(bestSq);
            if (best > 0.35f)
                AddFinding(findings, mapName, "CatB_FloatingDownspout", "Mittel", GetPath(ds), ds.position, "Downspout", $"Abstand {best:F2}m > 0.35m zum Eckpfeiler.", "Floating Downspout", new Bounds(ds.position, Vector3.one));
        }

        if (world != null)
        {
            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            var zones = new List<BuildingEnemySpawnZone>(64);
            GetAllSceneObjects(scene, zones);
            for (int i = 0; i < world.Pois.Count; i++)
            {
                PoiDef poi = world.Pois[i];
                if (poi.FloorsPlanned < 3) continue;
                string norm = ContractService.NormalizePoiId(poi.Id);
                float floorY = terrain != null ? terrain.SampleHeight(new Vector3(poi.Center.x, 0f, poi.Center.y)) : 0f;
                BuildingEnemySpawnZone match = zones.FirstOrDefault(z => string.Equals(ContractService.NormalizePoiId(z.BuildingId), norm, StringComparison.OrdinalIgnoreCase));
                if (match != null) floorY = match.transform.position.y;
                float reqY = floorY + 10.2f;

                Transform volTf = tfs.FirstOrDefault(t => t != null && t.gameObject.activeInHierarchy && string.Equals(t.name, $"InteriorVolume_{poi.Id}", StringComparison.Ordinal));
                if (volTf == null || !volTf.TryGetComponent(out Collider vc))
                    AddFinding(findings, mapName, "CatB_3GVolumeMissing", "Hoch", $"InteriorVolume_{poi.Id}", new Vector3(poi.Center.x, floorY, poi.Center.y), "Volume", "3G-POI InteriorVolume fehlt.", "Missing 3G InteriorVolume");
                else if (vc.bounds.max.y < reqY)
                    AddFinding(findings, mapName, "CatB_3GVolumeTooLow", "Hoch", GetPath(volTf), vc.bounds.center, "Volume", $"max.y={vc.bounds.max.y:F2}m < {reqY:F2}m.", "3G InteriorVolume too low", vc.bounds);

                Transform rpTf = tfs.FirstOrDefault(t => t != null && t.gameObject.activeInHierarchy && string.Equals(t.name, $"ReflProbe_Interior_{poi.Id}", StringComparison.Ordinal));
                if (rpTf == null || !rpTf.TryGetComponent(out ReflectionProbe rp))
                    AddFinding(findings, mapName, "CatB_3GProbeMissing", "Hoch", $"ReflProbe_Interior_{poi.Id}", new Vector3(poi.Center.x, floorY, poi.Center.y), "ReflectionProbe", "3G-POI ReflProbe_Interior fehlt.", "Missing 3G ReflProbe_Interior");
                else
                {
                    float rpMaxY = rp.transform.TransformPoint(rp.center + new Vector3(0f, rp.size.y * 0.5f, 0f)).y;
                    if (rpMaxY < reqY)
                        AddFinding(findings, mapName, "CatB_3GProbeTooLow", "Hoch", GetPath(rpTf), rp.transform.position, "ReflectionProbe", $"max.y={rpMaxY:F2}m < {reqY:F2}m.", "3G ReflProbe_Interior too low");
                }
            }
        }
    }

    private static void CheckMissingScriptsBrokenPrefabsAndSingletons(Scene scene, string mapName, List<AuditFinding> findings)
    {
        var gos = new List<GameObject>(8192);
        GetAllSceneGameObjects(scene, gos);
        var listeners = new List<AudioListener>();
        var events = new List<Behaviour>();

        for (int i = 0; i < gos.Count; i++)
        {
            GameObject go = gos[i];
            if (go == null) continue;
            int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
            if (missing > 0)
                AddFinding(findings, mapName, "CatC_MissingScript", "Blocker", GetPath(go.transform), go.transform.position, "GameObject", $"{missing} fehlende Skript-Komponente(n).", "Missing MonoBehaviour script");

            if (PrefabUtility.GetPrefabInstanceStatus(go) == PrefabInstanceStatus.MissingAsset && PrefabUtility.GetOutermostPrefabInstanceRoot(go) == go)
                AddFinding(findings, mapName, "CatC_BrokenPrefab", "Blocker", GetPath(go.transform), go.transform.position, "PrefabInstance", "Prefab MissingAsset.", "Broken prefab asset");

            if (go.activeInHierarchy)
            {
                if (go.TryGetComponent(out AudioListener al) && al.enabled) listeners.Add(al);
                Component[] comps = go.GetComponents<Component>();
                for (int ci = 0; ci < comps.Length; ci++)
                {
                    if (comps[ci] is Behaviour b && b.enabled && string.Equals(b.GetType().Name, "EventSystem", StringComparison.Ordinal))
                        events.Add(b);
                }
            }
        }
        if (listeners.Count > 1)
            AddFinding(findings, mapName, "CatC_DuplicateAudioListener", "Hoch", GetPath(listeners[1].transform), listeners[1].transform.position, "AudioListener", $"{listeners.Count} aktive AudioListener.", "Duplicate AudioListener");
        if (events.Count > 1)
            AddFinding(findings, mapName, "CatC_DuplicateEventSystem", "Hoch", GetPath(events[1].transform), events[1].transform.position, "EventSystem", $"{events.Count} aktive EventSystems.", "Duplicate EventSystem");
    }

    private static void CheckNavMeshContractsExfilsAndLoot(Scene scene, string mapName, string sectorId, List<AuditFinding> findings)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        Transform navRoot = roots.FirstOrDefault(r => r.GetComponents<Component>().Any(c => c != null && string.Equals(c.GetType().Name, "NavMeshSurface", StringComparison.Ordinal)))?.transform;
        if (navRoot == null)
            AddFinding(findings, mapName, "CatC_NavMeshSurfaceOrder", "Blocker", "<scene>", Vector3.zero, "NavMeshSurface", "NavMeshSurface fehlt.", "Missing NavMeshSurface");
        else if (navRoot.GetSiblingIndex() != 0)
            AddFinding(findings, mapName, "CatC_NavMeshSurfaceOrder", "Blocker", navRoot.name, navRoot.position, "NavMeshSurface", $"SiblingIndex={navRoot.GetSiblingIndex()} != 0.", "NavMeshSurface not at root index 0");

        List<Vector3> spawns = ExtractPlayerSpawns(scene);
        var sampledSpawns = new List<Vector3>(spawns.Count);
        for (int si = 0; si < spawns.Count; si++)
        {
            if (NavMesh.SamplePosition(spawns[si], out NavMeshHit spHit, 4.0f, NavMesh.AllAreas))
                sampledSpawns.Add(spHit.position);
        }

        var zoneMap = new Dictionary<string, List<BuildingEnemySpawnZone>>(StringComparer.OrdinalIgnoreCase);
        var zones = new List<BuildingEnemySpawnZone>(128);
        GetAllSceneObjects(scene, zones);
        for (int i = 0; i < zones.Count; i++)
        {
            string norm = ContractService.NormalizePoiId(zones[i].BuildingId);
            if (string.IsNullOrEmpty(norm)) continue;
            if (!zoneMap.TryGetValue(norm, out List<BuildingEnemySpawnZone> l)) { l = new List<BuildingEnemySpawnZone>(); zoneMap[norm] = l; }
            l.Add(zones[i]);
        }

        List<string> expectedPois = LoadContractVisitPoisForSector(sectorId);
        for (int i = 0; i < expectedPois.Count; i++)
        {
            string norm = ContractService.NormalizePoiId(expectedPois[i]);
            if (!zoneMap.TryGetValue(norm, out List<BuildingEnemySpawnZone> matches) || matches.Count == 0)
                AddFinding(findings, mapName, "CatC_MissingContractPoi", "Blocker", norm, Vector3.zero, "contracts.json", $"VisitPoi '{norm}' fehlt in Szene.", "Missing VisitPoi contract anchor");
            else if (matches.Count > 1)
                AddFinding(findings, mapName, "CatC_DuplicateContractPoi", "Hoch", norm, matches[0].transform.position, "BuildingEnemySpawnZone", $"{matches.Count} Duplikate.", "Duplicate VisitPoi anchor");
            else if (!NavMesh.SamplePosition(matches[0].transform.position, out NavMeshHit pHit, 12.0f, NavMesh.AllAreas))
                AddFinding(findings, mapName, "CatC_ContractPoiOffNavMesh", "Hoch", GetPath(matches[0].transform), matches[0].transform.position, "NavMesh", "Kein NavMesh im 12m-Radius.", "VisitPoi off NavMesh");
            else if (sampledSpawns.Count > 0)
            {
                Vector3 nearestSpawn = sampledSpawns[0];
                float bestSq = (nearestSpawn - pHit.position).sqrMagnitude;
                for (int si = 1; si < sampledSpawns.Count; si++)
                {
                    float dSq = (sampledSpawns[si] - pHit.position).sqrMagnitude;
                    if (dSq < bestSq) { bestSq = dSq; nearestSpawn = sampledSpawns[si]; }
                }

                float straightDist = Mathf.Sqrt(bestSq);
                var path = new NavMeshPath();
                bool directOk = NavMesh.CalculatePath(nearestSpawn, pHit.position, NavMesh.AllAreas, path)
                    && path.status == NavMeshPathStatus.PathComplete;
                bool twoLegOk = !directOk && straightDist > 180f
                    && IsReachableViaExteriorDoor(nearestSpawn, pHit.position, matches[0].transform);
                if (!directOk && !twoLegOk)
                    AddFinding(findings, mapName, "CatC_ContractPoiUnreachable", "Blocker", GetPath(matches[0].transform), matches[0].transform.position, "NavMesh",
                        $"nearestSpawn={straightDist:F1}m, status={path.status}", "VisitPoi unreachable on NavMesh");
            }
        }

        var monos = new List<MonoBehaviour>(256);
        GetAllSceneObjects(scene, monos);
        for (int i = 0; i < monos.Count; i++)
        {
            MonoBehaviour mb = monos[i];
            if (mb == null || !mb.gameObject.activeInHierarchy) continue;
            bool isExfil = mb is ExtractionZoneBehaviour || mb.gameObject.name.StartsWith("ExfilZone_", StringComparison.Ordinal);
            bool isLoot = mb is LootContainerInteractable || mb is RaiderOutpostChestInteractable;
            if (!isExfil && !isLoot) continue;
            Vector3 p = mb.transform.position;
            if (!Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out RaycastHit gHit, 2.0f, ~0, QueryTriggerInteraction.Ignore) || p.y - gHit.point.y > 0.35f)
            {
                AddFinding(findings, mapName, "CatC_InteractableFloating", "Hoch", GetPath(mb.transform), p, mb.GetType().Name,
                    "Interactable/Exfil schwebt oder ohne Bodenkontakt.", "Floating interactable/exfil", new Bounds(p, Vector3.one));
            }
        }
    }

    // =========================================================================
    // SCREENSHOTS & COLLIDER DEBUG WIREFRAMES
    // =========================================================================

    private static int CaptureMapScreenshots(Scene scene, MapShotSpec spec, List<AuditFinding> findings, string outDir, bool includeAfterProofs)
    {
        int captured = 0;
        Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();

        Vector3 SampleTerrainOffset(Vector3 pos, bool relTerrain)
        {
            if (!relTerrain || terrain == null) return pos;
            float ty = terrain.SampleHeight(new Vector3(pos.x, 0f, pos.z));
            return new Vector3(pos.x, ty + pos.y, pos.z);
        }

        float poiRootY = 0f;
        if (spec.InteriorRelativeToPoiRoot && !string.IsNullOrEmpty(spec.InteriorPoiToken))
        {
            var zones = new List<BuildingEnemySpawnZone>(64);
            GetAllSceneObjects(scene, zones);
            BuildingEnemySpawnZone match = zones.FirstOrDefault(z => z.BuildingId != null && z.BuildingId.IndexOf(spec.InteriorPoiToken, StringComparison.OrdinalIgnoreCase) >= 0);
            if (match != null) poiRootY = match.transform.position.y;
            else if (terrain != null) poiRootY = terrain.SampleHeight(new Vector3(spec.InteriorPos.x, 0f, spec.InteriorPos.z)) + 0.04f;
        }

        var camGo = new GameObject("__MapQaDiagCam") { hideFlags = HideFlags.DontSave };
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 760f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            Light flash = camGo.AddComponent<Light>();
            flash.type = LightType.Spot;
            flash.color = ZseArtPalette.FlashlightBeamWarm;
            // VIS-01: Calibrated indoor night flashlight intensity matching SuburbAtmosphereController close-range attenuation
            flash.intensity = 42f;
            flash.range = 34f;
            flash.spotAngle = 56f;
            flash.innerSpotAngle = 22f;
            flash.shadows = LightShadows.None;
            flash.enabled = false;

            if (!spec.IsRaidMap)
            {
                RenderShot(cam, spec.OverviewPos, spec.OverviewLook, Path.Combine(outDir, "01_overview.png"));
                captured++;
                RenderShot(cam, spec.MainRoadPos, spec.MainRoadLook, Path.Combine(outDir, "02_hero_close.png"));
                captured++;
            }
            else
            {
                RenderShot(cam, SampleTerrainOffset(spec.OverviewPos, true), SampleTerrainOffset(spec.OverviewLook, true), Path.Combine(outDir, "01_overview.png"));
                captured++;
                RenderShot(cam, SampleTerrainOffset(spec.MainRoadPos, true), SampleTerrainOffset(spec.MainRoadLook, true), Path.Combine(outDir, "02_main_road.png"));
                captured++;
                RenderShot(cam, SampleTerrainOffset(spec.LandmarkPos, true), SampleTerrainOffset(spec.LandmarkLook, true), Path.Combine(outDir, "03_sector_landmark.png"));
                captured++;

                Vector3 iPos = spec.InteriorRelativeToPoiRoot
                    ? new Vector3(spec.InteriorPos.x, poiRootY + spec.InteriorPos.y, spec.InteriorPos.z)
                    : SampleTerrainOffset(spec.InteriorPos, spec.InteriorRelativeToTerrain);
                Vector3 iLook = spec.InteriorRelativeToPoiRoot
                    ? new Vector3(spec.InteriorLook.x, poiRootY + spec.InteriorLook.y, spec.InteriorLook.z)
                    : SampleTerrainOffset(spec.InteriorLook, spec.InteriorRelativeToTerrain);

                RenderShot(cam, iPos, iLook, Path.Combine(outDir, "04_interior_day.png"));
                captured++;

                using (new NightPresetScope())
                {
                    // VIS-01: Match SuburbAtmosphereController close-range proximity dampening for interior night proof shots
                    Vector3 lookDir = (iLook - iPos).normalized;
                    float proxDist = 5.5f;
                    if (Physics.SphereCast(iPos, 0.22f, lookDir, out RaycastHit flashHit, 5.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        proxDist = Mathf.Max(0.75f, flashHit.distance);
                    }
                    float proxScale = proxDist < 5.49f ? Mathf.Clamp((3.60f * proxDist * proxDist) / 72.0f, 0.08f, 1.0f) : 1.0f;
                    flash.intensity = 72.0f * proxScale;
                    flash.enabled = true;
                    RenderShot(cam, iPos, iLook, Path.Combine(outDir, "05_interior_night.png"));
                    flash.enabled = false;
                    captured++;
                }
            }

            // Up to 4 spatially distinct worst-severity hotspots + collider debug overlays
            List<AuditFinding> hotspots = SelectDistinctHotspots(findings, MaxHotspotsPerMap);
            for (int h = 0; h < hotspots.Count; h++)
            {
                AuditFinding hf = hotspots[h];
                string safeCat = SanitizeFileToken(hf.category);
                Vector3 target = new Vector3(hf.x, hf.y, hf.z);
                Bounds box = hf.hasDebugBounds
                    ? new Bounds(new Vector3(hf.boundsCenterX, hf.boundsCenterY, hf.boundsCenterZ), new Vector3(hf.boundsSizeX, hf.boundsSizeY, hf.boundsSizeZ))
                    : new Bounds(target, new Vector3(1.5f, 1.5f, 1.5f));
                Vector3 camPos = PickUnobstructedCameraPosition(box);

                string cleanFile = Path.Combine(outDir, $"hotspot_{h + 1:00}_{safeCat}.png");
                string colFile = Path.Combine(outDir, $"hotspot_{h + 1:00}_{safeCat}_collider.png");
                RenderShot(cam, camPos, box.center, cleanFile);
                captured++;

                GameObject overlayRoot = ShouldSuppressOverlay(hf) ? null : BuildDebugBoxOverlay(box, hf.severity);
                try
                {
                    if (overlayRoot != null)
                    {
                        RenderShot(cam, camPos, box.center, colFile);
                        captured++;
                    }
                }
                finally
                {
                    DestroyDebugOverlay(overlayRoot);
                }
            }

            if (includeAfterProofs)
            {
                captured += CaptureAfterFixProofShots(scene, spec, terrain, cam, flash, outDir);
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        return captured;
    }

    private static List<AuditFinding> SelectDistinctHotspots(List<AuditFinding> findings, int maxCount)
    {
        var sorted = findings
            .OrderBy(f => SeverityRank(f.severity))
            .ThenByDescending(f => f.hasDebugBounds ? 1 : 0)
            .ToList();
        var picked = new List<AuditFinding>(maxCount);
        var usedCats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Pass 1: prefer distinct categories & >= 6m spacing
        for (int i = 0; i < sorted.Count && picked.Count < maxCount; i++)
        {
            AuditFinding f = sorted[i];
            if (Mathf.Abs(f.x) < 0.01f && Mathf.Abs(f.y) < 0.01f && Mathf.Abs(f.z) < 0.01f) continue;
            Vector3 p = new Vector3(f.x, f.y, f.z);
            if (usedCats.Contains(f.category)) continue;
            if (picked.Any(x => Vector3.Distance(new Vector3(x.x, x.y, x.z), p) < 6f)) continue;
            picked.Add(f);
            usedCats.Add(f.category);
        }

        // Pass 2: fill remaining slots by spatial separation
        for (int i = 0; i < sorted.Count && picked.Count < maxCount; i++)
        {
            AuditFinding f = sorted[i];
            if (picked.Contains(f)) continue;
            if (Mathf.Abs(f.x) < 0.01f && Mathf.Abs(f.y) < 0.01f && Mathf.Abs(f.z) < 0.01f) continue;
            Vector3 p = new Vector3(f.x, f.y, f.z);
            if (picked.Any(x => Vector3.Distance(new Vector3(x.x, x.y, x.z), p) < 6f)) continue;
            picked.Add(f);
        }

        return picked;
    }

    private static Vector3 PickUnobstructedCameraPosition(Bounds box)
    {
        float radius = Mathf.Clamp(box.extents.magnitude * 2.1f, 3.8f, 22.0f);
        Vector3 best = box.center + new Vector3(radius * 0.72f, Mathf.Clamp(radius * 0.48f, 1.8f, 10.0f), -radius * 0.72f);

        for (int i = 0; i < 8; i++)
        {
            float ang = (i * 45f + 35f) * Mathf.Deg2Rad;
            float elev = Mathf.Clamp(radius * 0.42f, 1.6f, 8.5f);
            Vector3 cand = box.center + new Vector3(Mathf.Cos(ang) * radius, elev, Mathf.Sin(ang) * radius);
            if (!Physics.Linecast(cand, box.center, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore) ||
                Vector3.Distance(hit.point, box.center) <= box.extents.magnitude + 0.6f)
            {
                return cand;
            }
        }

        return best;
    }

    private static GameObject BuildDebugBoxOverlay(Bounds box, string severity)
    {
        var root = new GameObject("__TempQaDebugColliderBox") { hideFlags = HideFlags.DontSave };
        Color wireColor = severity == "Blocker"
            ? new Color(1.0f, 0.12f, 0.55f, 1.0f)
            : new Color(1.0f, 0.85f, 0.08f, 1.0f);
        Color fillColor = new Color(wireColor.r, wireColor.g, wireColor.b, 0.24f);

        Shader fillShader = Shader.Find("Universal Render Pipeline/Unlit");
        bool isUrp = fillShader != null;
        if (fillShader == null) fillShader = Shader.Find("Sprites/Default");
        if (fillShader == null) fillShader = Shader.Find("Unlit/Color");

        var fillMat = new Material(fillShader) { hideFlags = HideFlags.DontSave };
        if (isUrp)
        {
            if (fillMat.HasProperty("_Surface")) fillMat.SetFloat("_Surface", 1f);
            if (fillMat.HasProperty("_Blend")) fillMat.SetFloat("_Blend", 0f);
            if (fillMat.HasProperty("_ZWrite")) fillMat.SetFloat("_ZWrite", 0f);
            if (fillMat.HasProperty("_SrcBlend")) fillMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (fillMat.HasProperty("_DstBlend")) fillMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (fillMat.HasProperty("_BaseColor")) fillMat.SetColor("_BaseColor", fillColor);
            fillMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            fillMat.renderQueue = (int)RenderQueue.Transparent;
        }
        else if (fillMat.HasProperty("_Color"))
        {
            fillMat.SetColor("_Color", fillColor);
        }

        var wireMat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color")) { hideFlags = HideFlags.DontSave };
        if (wireMat.HasProperty("_BaseColor")) wireMat.SetColor("_BaseColor", wireColor);
        if (wireMat.HasProperty("_Color")) wireMat.SetColor("_Color", wireColor);

        GameObject fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
        fill.hideFlags = HideFlags.DontSave;
        UnityEngine.Object.DestroyImmediate(fill.GetComponent<Collider>());
        fill.transform.SetParent(root.transform, false);
        fill.transform.position = box.center;
        fill.transform.localScale = box.size;
        MeshRenderer fmr = fill.GetComponent<MeshRenderer>();
        fmr.sharedMaterial = fillMat;
        fmr.shadowCastingMode = ShadowCastingMode.Off;
        fmr.receiveShadows = false;

        // 12 crisp wireframe edge bars so the debug box reads clearly in daylight and night
        float thickness = Mathf.Clamp(box.extents.magnitude * 0.028f, 0.03f, 0.14f);
        Vector3 min = box.min;
        Vector3 max = box.max;
        Vector3[] c =
        {
            new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z),
            new Vector3(max.x, min.y, max.z), new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z),
            new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z),
        };
        int[,] edges =
        {
            {0,1},{1,2},{2,3},{3,0},
            {4,5},{5,6},{6,7},{7,4},
            {0,4},{1,5},{2,6},{3,7},
        };
        for (int e = 0; e < 12; e++)
        {
            Vector3 a = c[edges[e, 0]];
            Vector3 b = c[edges[e, 1]];
            Vector3 delta = b - a;
            float len = delta.magnitude;
            if (len < 0.01f) continue;
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.hideFlags = HideFlags.DontSave;
            UnityEngine.Object.DestroyImmediate(bar.GetComponent<Collider>());
            bar.transform.SetParent(root.transform, false);
            bar.transform.position = 0.5f * (a + b);
            bar.transform.rotation = Quaternion.LookRotation(delta / len);
            bar.transform.localScale = new Vector3(thickness, thickness, len + thickness);
            MeshRenderer bmr = bar.GetComponent<MeshRenderer>();
            bmr.sharedMaterial = wireMat;
            bmr.shadowCastingMode = ShadowCastingMode.Off;
            bmr.receiveShadows = false;
        }

        return root;
    }

    private static void DestroyDebugOverlay(GameObject root)
    {
        if (root == null) return;
        var mats = new HashSet<Material>();
        foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (mr != null && mr.sharedMaterial != null) mats.Add(mr.sharedMaterial);
        }
        UnityEngine.Object.DestroyImmediate(root);
        foreach (Material m in mats)
        {
            if (m != null) UnityEngine.Object.DestroyImmediate(m);
        }
    }

    private static void RenderShot(Camera cam, Vector3 pos, Vector3 lookAt, string filePath)
    {
        RenderShot(cam, pos, lookAt, filePath, ShotWidth, ShotHeight);
    }

    private static void RenderShot(Camera cam, Vector3 pos, Vector3 lookAt, string filePath, int width, int height)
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

    private sealed class NightPresetScope : IDisposable
    {
        private readonly Light _sun;
        private readonly float _sunInt;
        private readonly Color _sunCol;
        private readonly Quaternion _sunRot;
        private readonly float _sunStr;
        private readonly Color _sky;
        private readonly Color _eq;
        private readonly Color _gr;
        private readonly Color _fog;
        private readonly float _fogDens;
        private readonly Material _skyMat;
        private readonly float _skyExp;
        private readonly Color _skyTint;
        private readonly List<(Light l, bool en, float inten, float rng)> _lamps = new List<(Light, bool, float, float)>();

        public NightPresetScope()
        {
            _sun = GameObject.Find("SunLight")?.GetComponent<Light>();
            if (_sun != null)
            {
                _sunInt = _sun.intensity;
                _sunCol = _sun.color;
                _sunRot = _sun.transform.rotation;
                _sunStr = _sun.shadowStrength;
                _sun.color = ZseArtPalette.NightMoonKey;
                _sun.intensity = 0.72f;
                _sun.transform.rotation = Quaternion.Euler(44f, 212f, 0f);
                _sun.shadowStrength = 0.62f;
            }
            _sky = RenderSettings.ambientSkyColor;
            _eq = RenderSettings.ambientEquatorColor;
            _gr = RenderSettings.ambientGroundColor;
            _fog = RenderSettings.fogColor;
            _fogDens = RenderSettings.fogDensity;
            _skyMat = RenderSettings.skybox;
            _skyExp = _skyMat != null && _skyMat.HasProperty("_Exposure") ? _skyMat.GetFloat("_Exposure") : 1.15f;
            _skyTint = _skyMat != null && _skyMat.HasProperty("_Tint") ? _skyMat.GetColor("_Tint") : Color.gray;

            RenderSettings.ambientSkyColor = ZseArtPalette.NightSkyAmbient;
            RenderSettings.ambientEquatorColor = ZseArtPalette.NightEquatorAmbient;
            RenderSettings.ambientGroundColor = ZseArtPalette.NightGroundAmbient;
            RenderSettings.fogColor = ZseArtPalette.NightFogDeep;
            RenderSettings.fogDensity = 0.022f;
            if (_skyMat != null)
            {
                if (_skyMat.HasProperty("_Exposure")) _skyMat.SetFloat("_Exposure", 0.42f);
                if (_skyMat.HasProperty("_Tint")) _skyMat.SetColor("_Tint", new Color(0.32f, 0.44f, 0.62f, 1f));
            }

            foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l == null || !l.name.StartsWith("StreetSpot_", StringComparison.Ordinal)) continue;
                _lamps.Add((l, l.enabled, l.intensity, l.range));
                l.enabled = true;
                l.intensity = 92f;
                l.range = 24f;
            }
        }

        public void Dispose()
        {
            if (_sun != null)
            {
                _sun.intensity = _sunInt;
                _sun.color = _sunCol;
                _sun.transform.rotation = _sunRot;
                _sun.shadowStrength = _sunStr;
            }
            RenderSettings.ambientSkyColor = _sky;
            RenderSettings.ambientEquatorColor = _eq;
            RenderSettings.ambientGroundColor = _gr;
            RenderSettings.fogColor = _fog;
            RenderSettings.fogDensity = _fogDens;
            if (_skyMat != null)
            {
                if (_skyMat.HasProperty("_Exposure")) _skyMat.SetFloat("_Exposure", _skyExp);
                if (_skyMat.HasProperty("_Tint")) _skyMat.SetColor("_Tint", _skyTint);
            }
            for (int i = 0; i < _lamps.Count; i++)
            {
                var e = _lamps[i];
                if (e.l == null) continue;
                e.l.enabled = e.en;
                e.l.intensity = e.inten;
                e.l.range = e.rng;
            }
        }
    }

    // =========================================================================
    // HELPERS
    // =========================================================================

    private static string SanitizeFileToken(string s)
    {
        if (string.IsNullOrEmpty(s)) return "issue";
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            sb.Append(char.IsLetterOrDigit(c) || c == '_' ? c : '_');
        }
        return sb.ToString().ToLowerInvariant();
    }

    private static string ExtractPrefix(string name)
    {
        if (string.IsNullOrEmpty(name)) return "<unnamed>";
        int us = name.IndexOf('_');
        if (us <= 0) return name;
        int us2 = name.IndexOf('_', us + 1);
        return us2 > us ? name.Substring(0, us2) : name.Substring(0, us);
    }

    private static string GetPath(Transform t)
    {
        if (t == null) return "<null>";
        var parts = new Stack<string>();
        Transform cur = t;
        while (cur != null) { parts.Push(cur.name); cur = cur.parent; }
        return string.Join("/", parts);
    }

    private static bool ContainsAnyIgnoreCase(string text, string[] tokens)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (int i = 0; i < tokens.Length; i++)
            if (text.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    private static bool IsLargeContainer(Transform t)
    {
        if (t == null) return true;
        string n = t.name;
        for (int i = 0; i < LargeContainerNames.Length; i++)
            if (string.Equals(n, LargeContainerNames[i], StringComparison.OrdinalIgnoreCase)) return true;
        return n.StartsWith("Walkable_", StringComparison.Ordinal) || n.StartsWith("Floor_", StringComparison.Ordinal)
            || n.StartsWith("Bridge_", StringComparison.Ordinal) || n.StartsWith("PipeBridge_", StringComparison.Ordinal)
            || n.StartsWith("Helipad_", StringComparison.Ordinal) || n.StartsWith("RailCar_", StringComparison.Ordinal)
            || n.StartsWith("RailTrack_", StringComparison.Ordinal) || n.StartsWith("Building_", StringComparison.Ordinal)
            || n.StartsWith("Poi_", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Vig_", StringComparison.Ordinal);
    }

    private static string GetPrefabAssetName(GameObject go)
    {
        if (go == null) return string.Empty;
        UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(go);
        return src != null ? src.name : string.Empty;
    }

    private static bool HasAncestorToken(Transform t, string[] tokens)
    {
        Transform cur = t;
        while (cur != null)
        {
            if (ContainsAnyIgnoreCase(cur.name, tokens)) return true;
            if (ContainsAnyIgnoreCase(GetPrefabAssetName(cur.gameObject), tokens)) return true;
            cur = cur.parent;
        }
        return false;
    }

    private static int CaptureAfterFixProofShots(Scene scene, MapShotSpec spec, Terrain terrain, Camera cam, Light flash, string outDir)
    {
        int count = 0;
        var allTfs = new List<Transform>(8192);
        GetAllSceneObjects(scene, allTfs);

        Transform FindFirstByPrefix(string prefix)
        {
            for (int i = 0; i < allTfs.Count; i++)
                if (allTfs[i] != null && allTfs[i].gameObject.activeInHierarchy && allTfs[i].name.StartsWith(prefix, StringComparison.Ordinal))
                    return allTfs[i];
            return null;
        }

        float TerY(float x, float z) => terrain != null ? terrain.SampleHeight(new Vector3(x, 0f, z)) : 0f;

        if (spec.MapName == "Map02_Altstadt")
        {
            float nfY = TerY(310.47f, 469.34f);
            RenderShot(cam, new Vector3(315.5f, nfY + 2.2f, 463.0f), new Vector3(309.5f, nfY + 1.4f, 471.0f), Path.Combine(outDir, "proof_01_nordtor_floodlight.png"));
            count++;

            Transform turnhalle = FindFirstByPrefix("Compiled_building_turnhalle_lazarett");
            Vector3 thPos = turnhalle != null ? turnhalle.position : new Vector3(100f, TerY(100f, 356f), 356f);
            RenderShot(cam, thPos + new Vector3(14f, 3.2f, -15f), thPos + new Vector3(0f, 2.2f, 0f), Path.Combine(outDir, "proof_02_turnhalle_lazarett.png"));
            count++;

            Transform baeck = FindFirstByPrefix("Compiled_building_baeckerei_sw");
            Transform stairRamp = baeck != null ? baeck.GetComponentsInChildren<Transform>(false).FirstOrDefault(t => t.name.StartsWith("StairRampCollider_", StringComparison.Ordinal)) : null;
            if (stairRamp != null)
            {
                Vector3 srPos = stairRamp.position;
                Vector3 srFwd = stairRamp.forward;
                RenderShot(cam, srPos - srFwd * 3.0f + Vector3.up * 0.6f, srPos + srFwd * 2.5f + Vector3.up * 1.4f, Path.Combine(outDir, "proof_03_baeckerei_stair.png"));
            }
            else
            {
                float by = TerY(185f, 188f);
                RenderShot(cam, new Vector3(181.5f, by + 1.75f, 187.5f), new Vector3(186.5f, by + 2.6f, 188.5f), Path.Combine(outDir, "proof_03_baeckerei_stair.png"));
            }
            count++;
        }
        else if (spec.MapName == "Map03_Klaerwerk")
        {
            float cy = TerY(326f, 412f);
            RenderShot(cam, new Vector3(346f, cy + 7.5f, 392f), new Vector3(326f, cy + 1.5f, 412f), Path.Combine(outDir, "proof_01_clarifier_nw.png"));
            count++;
        }
        else if (spec.MapName == "Map04_Klinik")
        {
            Transform hb = FindFirstByPrefix("Compiled_building_klinik_hauptbau");
            float hbY = hb != null ? hb.position.y : TerY(254f, 314f) + 0.04f;
            Vector3 p = new Vector3(241.0f, hbY + 8.72f, 315.5f);
            Vector3 look = new Vector3(246.5f, hbY + 8.45f, 309.5f);
            RenderShot(cam, p, look, Path.Combine(outDir, "proof_01_klinik_f2_ceiling_window.png"));
            count++;
            using (new NightPresetScope())
            {
                flash.enabled = true;
                RenderShot(cam, p, look, Path.Combine(outDir, "proof_02_klinik_f2_ceiling_night.png"));
                flash.enabled = false;
                count++;
            }
        }
        else if (spec.MapName == "Map05_Bahnhof")
        {
            Transform st = FindFirstByPrefix("Compiled_building_stellwerk");
            float stY = st != null ? st.position.y : TerY(272f, 474f) + 0.04f;
            RenderShot(cam, new Vector3(266.8f, stY + 8.65f, 471.2f), new Vector3(275.5f, stY + 8.55f, 475.5f), Path.Combine(outDir, "proof_01_stellwerk_f2_ceiling.png"));
            count++;

            Transform portal = FindFirstByPrefix("ExfilTunnelPortal_");
            if (portal != null)
            {
                Vector3 fwd = portal.forward;
                Vector3 cA = portal.position + fwd * 14f + Vector3.up * 2.8f;
                Vector3 cB = portal.position - fwd * 14f + Vector3.up * 2.8f;
                Vector3 chosen = !Physics.Linecast(cA, portal.position + Vector3.up * 2.2f, ~0, QueryTriggerInteraction.Ignore) ? cA : cB;
                RenderShot(cam, chosen, portal.position + Vector3.up * 2.0f, Path.Combine(outDir, "proof_02_exfil_tunnel_portal.png"));
                count++;
            }
        }
        else if (spec.MapName == "Map06_Chemiepark")
        {
            float sy = TerY(242f, 266f);
            RenderShot(cam, new Vector3(258f, sy + 5.0f, 286f), new Vector3(242f, sy + 4.2f, 267f), Path.Combine(outDir, "proof_01_silo_tanklager.png"));
            count++;

            Transform gantry = FindFirstByPrefix("B54GantrySign_0");
            if (gantry != null)
            {
                Vector3 northCam = gantry.position + gantry.forward * 15.0f + Vector3.up * 4.8f;
                RenderShot(cam, northCam, gantry.position + Vector3.up * 6.0f, Path.Combine(outDir, "proof_02_b54_gantry_north.png"));
                count++;
            }
        }

        return count;
    }

    private static bool ShouldSuppressOverlay(AuditFinding hf)
    {
        if (hf == null) return true;
        if (IsNoOverlayPath(hf.path)) return true;
        if (!string.IsNullOrEmpty(hf.detail))
        {
            for (int i = 0; i < NoOverlayMeshPrefixes.Length; i++)
            {
                if (hf.detail.IndexOf(NoOverlayMeshPrefixes[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
        }
        if (hf.hasDebugBounds && (hf.boundsSizeX > 120f || hf.boundsSizeZ > 120f))
            return true;
        return false;
    }

    private static bool IsNoOverlayPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        string leaf = path.Contains("/") ? path.Substring(path.LastIndexOf('/') + 1) : path;
        for (int i = 0; i < NoOverlayMeshPrefixes.Length; i++)
        {
            if (leaf.StartsWith(NoOverlayMeshPrefixes[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsWhitelistedGhostCollider(Collider col)
    {
        if (col is TerrainCollider || col is CharacterController) return true;
        if (ContainsAnyIgnoreCase(col.gameObject.name, GhostWhitelistTokens)) return true;
        if (col.transform.parent != null && ContainsAnyIgnoreCase(col.transform.parent.name, GhostWhitelistTokens)) return true;
        if (IsBackedGantryPillar(col)) return true;
        return false;
    }

    private static bool IsBackedGantryPillar(Collider col)
    {
        if (col == null || !col.gameObject.name.StartsWith("GantryPillar_", StringComparison.Ordinal)) return false;
        Transform parent = col.transform.parent;
        if (parent == null || !parent.name.StartsWith("B54GantrySign_", StringComparison.Ordinal)) return false;
        Renderer[] rends = parent.GetComponentsInChildren<Renderer>(false);
        Bounds cb = col.bounds;
        for (int i = 0; i < rends.Length; i++)
            if (IsVisibleRenderer(rends[i]) && rends[i].bounds.Intersects(cb)) return true;
        return false;
    }

    private static bool IsTrueGroundSurfaceMeshName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        for (int i = 0; i < WalkableGroundSurfacePrefixes.Length; i++)
            if (name.StartsWith(WalkableGroundSurfacePrefixes[i], StringComparison.Ordinal) && name.EndsWith("_3D", StringComparison.Ordinal))
                return true;
        return false;
    }

    private static bool IsWalkableSurfaceColliderName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        for (int i = 0; i < WalkableSurfaceColliderPrefixes.Length; i++)
            if (name.StartsWith(WalkableSurfaceColliderPrefixes[i], StringComparison.Ordinal))
                return true;
        return false;
    }

    private static bool MatchesForbiddenRootBoxCollider(Collider col)
    {
        string name = col.gameObject.name;
        string combined = $"{name} {GetPrefabAssetName(col.gameObject)}";
        if (ContainsAnyIgnoreCase(combined, ForbiddenRootBoxColliderTokens)) return true;
        return name.StartsWith("RailCar_", StringComparison.Ordinal) &&
            (name.EndsWith("_tanker", StringComparison.OrdinalIgnoreCase) || name.EndsWith("_flatbed", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsMaterialVisiblyAlphaZero(Material mat)
    {
        if (mat == null || mat.shader == null) return true;
        string sn = mat.shader.name ?? string.Empty;
        bool isTrans = mat.renderQueue >= 3000 || (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") >= 0.5f)
            || sn.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0;
        if (!isTrans) return false;
        if (mat.HasProperty("_BaseColor")) return mat.GetColor("_BaseColor").a <= 0.01f;
        if (mat.HasProperty("_Color")) return mat.GetColor("_Color").a <= 0.01f;
        return false;
    }

    private static bool IsVisibleRenderer(Renderer r)
    {
        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
        if (r is MeshRenderer mr)
        {
            if (!mr.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null) return false;
        }
        else if (r is SkinnedMeshRenderer smr)
        {
            if (smr.sharedMesh == null) return false;
        }
        else return false;

        Material[] mats = r.sharedMaterials;
        if (mats == null || mats.Length == 0) return false;
        for (int i = 0; i < mats.Length; i++)
            if (mats[i] != null && !IsMaterialVisiblyAlphaZero(mats[i])) return true;
        return false;
    }

    private static bool HasVisibleBackingRenderer(Collider col)
    {
        Renderer[] rends = col.GetComponentsInChildren<Renderer>(false);
        for (int i = 0; i < rends.Length; i++)
            if (IsVisibleRenderer(rends[i])) return true;
        Transform parent = col.transform.parent;
        if (parent != null && !IsLargeContainer(parent))
        {
            if (IsVisibleRenderer(parent.GetComponent<Renderer>())) return true;
            GameObject pref = PrefabUtility.GetNearestPrefabInstanceRoot(col.gameObject);
            if (pref != null && pref != col.gameObject && !IsLargeContainer(pref.transform))
            {
                Renderer[] pr = pref.GetComponentsInChildren<Renderer>(false);
                for (int i = 0; i < pr.Length; i++)
                    if (IsVisibleRenderer(pr[i])) return true;
            }
        }
        return false;
    }

    private static bool TryComputeRendererBounds(Transform root, out Bounds bounds, bool includeParentIfNone = false)
    {
        bounds = default;
        bool any = false;
        Renderer[] rends = root.GetComponentsInChildren<Renderer>(false);
        for (int i = 0; i < rends.Length; i++)
        {
            if (!IsVisibleRenderer(rends[i])) continue;
            if (!any) { bounds = rends[i].bounds; any = true; }
            else bounds.Encapsulate(rends[i].bounds);
        }
        if (!any && includeParentIfNone && root.parent != null && !IsLargeContainer(root.parent))
        {
            Renderer pr = root.parent.GetComponent<Renderer>();
            if (IsVisibleRenderer(pr)) { bounds = pr.bounds; any = true; }
        }
        return any;
    }

    private static bool IsUnderVehicleRoot(Transform t)
    {
        Transform cur = t;
        while (cur != null)
        {
            string n = cur.name;
            if (n.StartsWith("DrivewayCar_", StringComparison.Ordinal) || n.StartsWith("CurbParkedCar_", StringComparison.Ordinal) ||
                n.StartsWith("LotVehicle_", StringComparison.Ordinal) || n.StartsWith("VignetteVeh_", StringComparison.Ordinal) ||
                n.IndexOf("Prop_Veh_", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            cur = cur.parent;
        }
        return false;
    }

    private static string ComputeMeshBoundsDiscrepancy(Mesh mesh)
    {
        Vector3[] verts = mesh.vertices;
        if (verts == null || verts.Length == 0) return string.Empty;
        Vector3 min = verts[0], max = verts[0];
        for (int i = 1; i < verts.Length; i++)
        {
            Vector3 v = verts[i];
            if (v.x < min.x) min.x = v.x;
            if (v.y < min.y) min.y = v.y;
            if (v.z < min.z) min.z = v.z;
            if (v.x > max.x) max.x = v.x;
            if (v.y > max.y) max.y = v.y;
            if (v.z > max.z) max.z = v.z;
        }
        Bounds actual = new Bounds((min + max) * 0.5f, max - min);
        Bounds stored = mesh.bounds;
        Vector3 dc = AbsVec(actual.center - stored.center);
        Vector3 de = AbsVec(actual.extents - stored.extents);
        float maxDiff = Math.Max(Math.Max(dc.x, Math.Max(dc.y, dc.z)), Math.Max(de.x, Math.Max(de.y, de.z)));
        return maxDiff > BoundsToleranceMeters ? $"mesh.bounds drift={maxDiff:F3}m (>0.05m)." : string.Empty;
    }

    private static Bounds TransformWorldBoundsToLocal(Bounds wb, Transform tf)
    {
        Vector3 c = wb.center, e = wb.extents;
        Vector3[] corners =
        {
            new Vector3(c.x - e.x, c.y - e.y, c.z - e.z), new Vector3(c.x + e.x, c.y - e.y, c.z - e.z),
            new Vector3(c.x - e.x, c.y + e.y, c.z - e.z), new Vector3(c.x + e.x, c.y + e.y, c.z - e.z),
            new Vector3(c.x - e.x, c.y - e.y, c.z + e.z), new Vector3(c.x + e.x, c.y - e.y, c.z + e.z),
            new Vector3(c.x - e.x, c.y + e.y, c.z + e.z), new Vector3(c.x + e.x, c.y + e.y, c.z + e.z),
        };
        Bounds local = new Bounds(tf.InverseTransformPoint(corners[0]), Vector3.zero);
        for (int i = 1; i < corners.Length; i++) local.Encapsulate(tf.InverseTransformPoint(corners[i]));
        return local;
    }

    private static Vector3 AbsVec(Vector3 v) => new Vector3(Math.Abs(v.x), Math.Abs(v.y), Math.Abs(v.z));

    private static float DistToSegment2D(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float ls = ab.sqrMagnitude;
        if (ls < 1e-6f) return Vector2.Distance(p, a);
        return Vector2.Distance(p, a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / ls));
    }

    private static bool IsPointInsideObb(Vector2 pt, Vector2 center, Vector2 halfExtents, float yawDeg)
    {
        if (halfExtents.x <= 0f || halfExtents.y <= 0f) return false;
        float rad = -yawDeg * Mathf.Deg2Rad;
        float cs = Mathf.Cos(rad);
        float sn = Mathf.Sin(rad);
        Vector2 d = pt - center;
        float lx = d.x * cs - d.y * sn;
        float lz = d.x * sn + d.y * cs;
        return Math.Abs(lx) <= halfExtents.x && Math.Abs(lz) <= halfExtents.y;
    }

    private static void GetAllSceneObjects<T>(Scene scene, List<T> results) where T : Component
    {
        results.Clear();
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++) results.AddRange(roots[i].GetComponentsInChildren<T>(true));
    }

    private static void GetAllSceneGameObjects(Scene scene, List<GameObject> results)
    {
        results.Clear();
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] tfs = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < tfs.Length; j++) results.Add(tfs[j].gameObject);
        }
    }

    private static bool IsReachableViaExteriorDoor(Vector3 nearestSpawn, Vector3 poiNavPos, Transform buildingRoot)
    {
        if (buildingRoot == null) return false;
        var leg1 = new NavMeshPath();
        var leg2 = new NavMeshPath();
        Transform[] children = buildingRoot.GetComponentsInChildren<Transform>(false);
        for (int i = 0; i < children.Length; i++)
        {
            Transform ch = children[i];
            if (ch == null || !ch.name.StartsWith("DoorLeaf_F0_", StringComparison.Ordinal) ||
                !ch.name.EndsWith("_ExtIn", StringComparison.Ordinal))
                continue;
            if (!NavMesh.SamplePosition(ch.position, out NavMeshHit doorHit, 3.0f, NavMesh.AllAreas))
                continue;
            if (NavMesh.CalculatePath(nearestSpawn, doorHit.position, NavMesh.AllAreas, leg1)
                && leg1.status == NavMeshPathStatus.PathComplete
                && NavMesh.CalculatePath(doorHit.position, poiNavPos, NavMesh.AllAreas, leg2)
                && leg2.status == NavMeshPathStatus.PathComplete)
                return true;
        }
        return false;
    }

    private static List<Vector3> ExtractPlayerSpawns(Scene scene)
    {
        var list = new List<Vector3>();
        var runtimes = new List<LargeMapWorldRuntime>(4);
        GetAllSceneObjects(scene, runtimes);
        if (runtimes.Count == 0) return list;
        var so = new SerializedObject(runtimes[0]);
        SerializedProperty prop = so.FindProperty("_playerSpawns");
        if (prop == null || !prop.isArray) return list;
        for (int s = 0; s < prop.arraySize; s++)
        {
            SerializedProperty pos = prop.GetArrayElementAtIndex(s).FindPropertyRelative("Position");
            if (pos != null) list.Add(pos.vector3Value);
        }
        return list;
    }

    private static List<string> LoadContractVisitPoisForSector(string sectorId)
    {
        var result = new List<string>();
        const string path = "Assets/_Project/Data/contracts.json";
        if (!File.Exists(path)) return result;
        ContractCatalogConfigData catalog = JsonUtility.FromJson<ContractCatalogConfigData>(File.ReadAllText(path));
        if (catalog == null) return result;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Scan(List<ContractObjectiveData> objs)
        {
            if (objs == null) return;
            for (int i = 0; i < objs.Count; i++)
            {
                ContractObjectiveData o = objs[i];
                if (o == null || !string.Equals(o.type, "VisitPoi", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.Equals(o.sectorId, sectorId, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(o.targetId) && seen.Add(o.targetId)) result.Add(o.targetId);
            }
        }
        if (catalog.storyContracts != null) for (int i = 0; i < catalog.storyContracts.Count; i++) Scan(catalog.storyContracts[i]?.objectives);
        if (catalog.repeatableTemplates != null) for (int i = 0; i < catalog.repeatableTemplates.Count; i++) Scan(catalog.repeatableTemplates[i]?.objectives);
        return result;
    }

    private static WorldSummary LoadWorldMaster(string path)
    {
        var summary = new WorldSummary();
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return summary;
        if (!(MiniJson.Parse(File.ReadAllText(path)) is Dictionary<string, object> root)) return summary;

        if (root.TryGetValue("roads", out object ro) && ro is List<object> rl)
        {
            for (int i = 0; i < rl.Count; i++)
            {
                if (!(rl[i] is Dictionary<string, object> rd)) continue;
                float width = rd.TryGetValue("widthMeters", out object wm) ? ToFloat(wm) : (rd.TryGetValue("width", out object w) ? ToFloat(w) : 6f);
                var def = new RoadDef
                {
                    Kind = rd.TryGetValue("kind", out object k) ? Convert.ToString(k, CultureInfo.InvariantCulture) : string.Empty,
                    Width = width,
                };
                if (rd.TryGetValue("points", out object po) && po is List<object> pl)
                    for (int p = 0; p < pl.Count; p++)
                        if (pl[p] is List<object> arr && arr.Count >= 2)
                            def.Points.Add(new Vector2(ToFloat(arr[0]), ToFloat(arr[1])));
                summary.Roads.Add(def);
            }
        }

        if (root.TryGetValue("pois", out object poObj) && poObj is List<object> pList)
        {
            for (int i = 0; i < pList.Count; i++)
            {
                if (!(pList[i] is Dictionary<string, object> pd)) continue;
                var def = new PoiDef
                {
                    Id = pd.TryGetValue("id", out object id) ? Convert.ToString(id, CultureInfo.InvariantCulture) : string.Empty,
                    YawDeg = pd.TryGetValue("rotationY", out object ry) && ry != null ? ToFloat(ry) : 0f,
                    FloorsPlanned = pd.TryGetValue("floorsPlanned", out object fl) && fl != null ? Math.Max(1, Mathf.RoundToInt(ToFloat(fl))) : 1,
                };
                if (pd.TryGetValue("center", out object cObj) && cObj is List<object> cArr && cArr.Count >= 2)
                    def.Center = new Vector2(ToFloat(cArr[0]), ToFloat(cArr[1]));
                if (pd.TryGetValue("footprintMeters", out object fObj) && fObj is List<object> fArr && fArr.Count >= 2)
                    def.Size = new Vector2(ToFloat(fArr[0]), ToFloat(fArr[1]));
                summary.Pois.Add(def);
            }
        }

        return summary;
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
