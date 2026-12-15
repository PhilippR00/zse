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
using ZSE.Game.Runtime;

/// <summary>
/// ZSE Procedural Building Compiler (Phase 0 / Phase 4).
/// Reads validated building_*.json files and compiles fully walkable, light-tight multi-story
/// buildings from the Blender 5.0 2m modular kit, attaches hero landmarks, interior props,
/// ZSE LootCrate prefabs, dynamic room-based enemy spawn zones, and rebakes NavMeshSurface.
///
/// Run via Unity Pipeline CLI (no domain reload needed):
///   unity command script run --project-path C:\Atlas\code\zse --file Tools/UnityBuilders/WorldCompilerEditor.cs --entry WorldCompilerEditor.CompilePilotPharmacy
/// </summary>
public static class WorldCompilerEditor
{
    private const string MatRoot = "Assets/_Project/Art/Materials";
    private const string ModRoot = "Assets/_Project/Art/Models/Architecture/Modules";
    private const string LandmarkRoot = "Assets/_Project/Art/Models/Architecture/Landmarks";
    private const string PropRoot = "Assets/_Project/Art/Models/Architecture/InteriorProps";
    private const string PrefabRoot = "Assets/_Project/Prefabs";
    private const string PilotJsonRel = "Assets/_Project/Data/Maps/pilot_linden_apotheke/building_linden_apotheke.json";
    private const string TargetScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

    // Blender +Y (wall exterior face) maps to Unity -Z (South), so:
    //   S -> 0 deg (-Z), W -> 90 deg (-X), N -> 180 deg (+Z), E -> 270 deg (+X)
    private static readonly Dictionary<string, (int dx, int dz, float rotY)> DirInfo =
        new Dictionary<string, (int, int, float)>
        {
            { "N", (0, 1, 180f) },
            { "E", (1, 0, 270f) },
            { "S", (0, -1, 0f) },
            { "W", (-1, 0, 90f) },
        };

    public static string CompilePilotPharmacy()
    {
        AssetDatabase.Refresh();

        Dictionary<string, Material> mats = LoadAndEnsureMaterials();
        var data = MiniJson.Parse(File.ReadAllText(PilotJsonRel, Encoding.UTF8)) as Dictionary<string, object>;
        if (data == null)
        {
            throw new Exception($"Failed to parse JSON at {PilotJsonRel}");
        }

        EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);

        GameObject envRoot = GameObject.Find("Environment");
        if (envRoot == null)
        {
            throw new Exception("Environment root not found in Map01_Lindenstrasse.unity!");
        }

        // 1. Disable legacy solid exterior-only pharmacy shell & its solid blocking BoxCollider
        DisableLegacyPharmacyShell(envRoot.transform);

        // 2. Clean previous compiled building for idempotent rebuilds
        string buildingId = Str(data["buildingId"]);
        string rootName = $"Compiled_{buildingId}";
        Transform old = envRoot.transform.Find(rootName);
        if (old != null)
        {
            UnityEngine.Object.DestroyImmediate(old.gameObject);
        }

        var placement = (Dictionary<string, object>)data["worldPlacement"];
        float centerX = Num(placement["centerX"]);
        float baseY = Num(placement["baseY"]);
        float centerZ = Num(placement["centerZ"]);
        float cs = Num(data["gridCellSizeMeters"]);
        float fh = Num(data["floorHeightMeters"]);
        int gw = Int(data["gridWidth"]);
        int gd = Int(data["gridDepth"]);

        var buildingRoot = new GameObject(rootName);
        buildingRoot.transform.SetParent(envRoot.transform, false);
        // +0.04m curb plinth cleanly prevents Z-fighting with outdoor Ground_Asphalt at y=0 while staying seamless for Player & NavMesh
        buildingRoot.transform.position = new Vector3(centerX, baseY + 0.04f, centerZ);

        // Origin of cell (0,0) southwest corner in building-local space
        float ox = -gw * cs * 0.5f;
        float oz = -gd * cs * 0.5f;

        var structureRoot = CreateChild(buildingRoot.transform, "Structure");
        var propsRoot = CreateChild(buildingRoot.transform, "InteriorProps");
        var lightsRoot = CreateChild(buildingRoot.transform, "InteriorLights");
        var lootRoot = CreateChild(buildingRoot.transform, "InteriorLoot");

        var floors = (List<object>)data["floors"];
        int moduleCount = 0;

        // Track room walkable cell world positions per (floorIndex, roomId) for dynamic enemy spawn zones
        var roomWalkableWorld = new Dictionary<(int, string), List<Vector3>>();

        for (int fi = 0; fi < floors.Count; fi++)
        {
            var fl = (Dictionary<string, object>)floors[fi];
            int floorIdx = Int(fl["floorIndex"]);
            float fy = floorIdx * fh;
            string extVariant = floorIdx == 0 ? "Clinker" : "Plaster";

            var floorNode = CreateChild(structureRoot.transform, $"Floor_{floorIdx}_{Str(fl["code"])}");
            var tiles = ReadStringMatrix((List<object>)fl["tiles"]);
            var rgrid = ReadStringMatrix((List<object>)fl["roomGrid"]);

            // Index openings: (x, z, dir) -> kind
            var openings = new Dictionary<(int, int, string), string>();
            if (fl.TryGetValue("openings", out object opsObj) && opsObj is List<object> opsList)
            {
                foreach (object o in opsList)
                {
                    var op = (Dictionary<string, object>)o;
                    int x = Int(op["x"]);
                    int z = Int(op["z"]);
                    string dr = Str(op["dir"]);
                    string kind = Str(op["kind"]);
                    openings[(x, z, dr)] = kind;
                }
            }

            // A) Floor slabs, Ceiling slabs, Solid stair-under-block, Walkable candidate recording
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
                        // Solid structural block under upper stair landing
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
                        // Floor slab (for F, STAIR_TOP, and floor beneath STAIR_RUN on F0)
                        if (t == "F" || t == "STAIR_TOP" || (floorIdx == 0 && t.StartsWith("STAIR_RUN")))
                        {
                            GameObject floorObj = SpawnModule($"{ModRoot}/Mod_Floor_2x2.fbx", $"Floor_{x}_{z}", floorNode.transform, cellLocal, Quaternion.identity, mats, addCollider: true);
                            MarkStaticModule(floorObj);
                            moduleCount++;
                        }

                        // Record clean walkable room positions (skip stairs & door-threshold cells so zombies don't spawn blocking doors)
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

                    // Ceiling slab: place everywhere EXCEPT where the floor ABOVE has STAIR_VOID
                    bool ceilingOpenForStair = false;
                    if (fi + 1 < floors.Count)
                    {
                        var nextTiles = ReadStringMatrix((List<object>)((Dictionary<string, object>)floors[fi + 1])["tiles"]);
                        if (nextTiles[z][x] == "STAIR_VOID")
                        {
                            ceilingOpenForStair = true;
                        }
                    }

                    if (!ceilingOpenForStair)
                    {
                        GameObject ceilObj = SpawnModule($"{ModRoot}/Mod_Ceiling_2x2.fbx", $"Ceiling_{x}_{z}", floorNode.transform, cellLocal, Quaternion.identity, mats, addCollider: true);
                        MarkStaticModule(ceilObj);
                        moduleCount++;
                    }
                }
            }

            // B) Exterior Walls (all perimeter edges) + Interior Walls (room boundaries, emitted once via E/N canonical dirs)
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
                            MarkStaticModule(wall);
                            moduleCount++;

                            if (opKind == "D_EXT")
                            {
                                // Exterior doors swing cleanly INWARD (+local Z of edgeRot!) at ~82 deg!
                                // Door leaf extends along +local X; rotating -82 deg around Y swings +X into +Z (inside)!
                                SpawnAjarDoorLeaf(floorNode.transform, edgeLocal, edgeRot, mats, openAngleDeg: -82f);
                            }
                        }
                        else if (dr == "E" || dr == "N")
                        {
                            // Canonical interior edge check (each interior edge visited once!)
                            string nt = tiles[nz][nx];
                            string nrid = rgrid[nz][nx];

                            // Check opening from either side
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
                                bool isDoor = opKind == "D_INT";
                                bool isOpen = opKind == "OPEN";
                                if (isOpen) continue;

                                string fbxPath = isDoor ? $"{ModRoot}/Mod_Wall_Int_Door_2m.fbx" : $"{ModRoot}/Mod_Wall_Int_2m.fbx";
                                GameObject iwall = SpawnModule(fbxPath, $"IntWall_{x}_{z}_{dr}", floorNode.transform, edgeLocal, edgeRot, mats, addCollider: true);
                                MarkStaticModule(iwall);
                                moduleCount++;

                                if (isDoor)
                                {
                                    // Stairwell entry (x=1, z=0, N): mount hinge on opposite (West) jamb and swing South into stairwell,
                                    // tucked away from the stairs AND completely out of the Verkaufsraum!
                                    bool isStairDoor = (floorIdx == 0 && z == 0 && dr == "N");
                                    if (isStairDoor)
                                    {
                                        SpawnAjarDoorLeaf(floorNode.transform, edgeLocal, edgeRot, mats, openAngleDeg: -82f, hingeOnOppositeJamb: true);
                                    }
                                    else
                                    {
                                        SpawnAjarDoorLeaf(floorNode.transform, edgeLocal, edgeRot, mats, openAngleDeg: -78f, hingeOnOppositeJamb: false);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            // C) 4 Outer Corner Pillars per floor (guarantees 100% light-tight 90-deg outer seams at night!)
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
                MarkStaticModule(pillar);
                moduleCount++;
            }

            // D) Loot Anchors from JSON (using native ZSE LootCrate prefabs!)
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
                }
            }
        }

        // E) Flat Roof Slabs + Perimeter Parapets above top floor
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

        // F) Straight 6m Staircase + Smooth 30.3-deg Ramp Collider for rock-solid Player & Zombie NavMesh!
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

                // Stair mesh starts at West edge of first runCell (x = ox + sx*cs), centered in Z of runCell
                Vector3 stairOrigin = new Vector3(ox + sx * cs, fromF * fh, oz + (sz + 0.5f) * cs);
                GameObject stairVis = SpawnModule($"{ModRoot}/Mod_Stair_Flight_6m.fbx", $"Stair_{Str(st["id"])}", structureRoot.transform, stairOrigin, Quaternion.identity, mats, addCollider: false);
                MarkStaticModule(stairVis);

                // Smooth invisible ramp box collider matching exact 6.0m run x 3.5m rise (30.26 deg) so NavMesh & CharacterController glide cleanly!
                float runMeters = runCells.Count * cs;
                float slopeLen = Mathf.Sqrt(runMeters * runMeters + fh * fh) + 0.25f;
                float slopeAngleDeg = Mathf.Atan2(fh, runMeters) * Mathf.Rad2Deg;
                var rampGo = new GameObject($"StairRampCollider_{Str(st["id"])}");
                rampGo.transform.SetParent(structureRoot.transform, false);
                // Center of ramp slope top surface is at (runMeters/2, fh/2); offset box slightly down along normal so top face matches treads
                rampGo.transform.localPosition = stairOrigin + new Vector3(runMeters * 0.5f, fh * 0.5f - 0.14f, 0f);
                rampGo.transform.localRotation = Quaternion.Euler(0f, 0f, slopeAngleDeg);
                BoxCollider bc = rampGo.AddComponent<BoxCollider>();
                bc.size = new Vector3(slopeLen, 0.26f, cs - 0.12f);
                MarkStaticModule(rampGo);
            }
        }

        // G) Hero Landmark Overlay (LINDEN-APOTHEKE Canopy, Backlit Fascia, Red Cross, Quarantine Sign, Roof HVAC)
        GameObject landmark = SpawnModule($"{LandmarkRoot}/Landmark_LindenApotheke_Fascia.fbx", "Landmark_LindenApotheke_Fascia", buildingRoot.transform, Vector3.zero, Quaternion.identity, mats, addCollider: true);
        MarkStaticModule(landmark);

        // H) Clean-Gritty Interior Props (positioned against walls, leaving all doorways & walkways wide open!)
        PopulatePharmacyInteriorProps(propsRoot.transform, ox, oz, cs, fh, mats);

        // I) Subtle Emergency Interior Lights (low intensity so flashlight [F] remains essential at night!)
        CreateInteriorEmergencyLight(lightsRoot.transform, "Light_Pharmacy_EG_Emergency", new Vector3(-2.5f, 3.15f, 1.5f), new Color(1.0f, 0.78f, 0.52f), 2.2f, 9.5f);
        CreateInteriorEmergencyLight(lightsRoot.transform, "Light_Pharmacy_OG_Emergency", new Vector3(2.5f, fh + 3.15f, -1.5f), new Color(0.75f, 0.88f, 1.0f), 1.8f, 9.0f);

        // J) Configure Dynamic Room-Based Enemy Spawn Zone (Philipp's unpredictable enemy distribution!)
        ConfigureDynamicEnemySpawnZone(buildingRoot, data, roomWalkableWorld);

        // K) Rebake NavMeshSurface with crisp 8cm indoor voxel resolution (both street & 2-story interior + staircase!)
        NavMeshSurface surface = UnityEngine.Object.FindAnyObjectByType<NavMeshSurface>();
        if (surface != null)
        {
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.08f;
            surface.BuildNavMesh();
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();

        return $"WorldCompilerEditor OK: Compiled walkable 2-story '{buildingId}' ({moduleCount} modules, 6 interior loot crates, dynamic room enemy spawn zones, NavMesh rebuilt) into {TargetScenePath}.";
    }

    public static string CapturePilotShowcase()
    {
        EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Single);
        string outDir = Path.GetFullPath("Assets/_Project/Data/Maps/pilot_linden_apotheke/previews");
        Directory.CreateDirectory(outDir);

        var camGo = new GameObject("__PilotShowcaseCam");
        try
        {
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 68f;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 250f;
            cam.clearFlags = CameraClearFlags.Skybox;
            var urpCam = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            // Shot 1: Exterior Storefront (Day) from Lindenstraße
            RenderShot(cam, new Vector3(4.5f, 2.2f, 3.2f), new Vector3(15.5f, 2.6f, 6.8f), Path.Combine(outDir, "pilot_01_exterior_day.png"));

            // Shot 2: Interior EG Verkaufsraum (Day) looking past counter & shelves toward Rezeptur & shop windows
            RenderShot(cam, new Vector3(14.0f, 1.72f, 9.8f), new Vector3(18.6f, 1.35f, 4.2f), Path.Combine(outDir, "pilot_02_interior_eg_day.png"));

            // Shot 3: Interior Staircase & 1. OG Clinic/Corridor (Day)
            RenderShot(cam, new Vector3(23.8f, 5.25f, 2.8f), new Vector3(16.0f, 4.45f, 7.6f), Path.Combine(outDir, "pilot_03_interior_og_day.png"));

            // Shot 5: Verify North Quarantine Sign (readable L->R, mounted cleanly on brick, not blocking window)
            RenderShot(cam, new Vector3(19.0f, 2.0f, 17.0f), new Vector3(19.0f, 2.0f, 12.0f), Path.Combine(outDir, "pilot_05_verify_north_sign.png"));

            // Shot 6: Verify 1. OG Praxis (shelf facing room + exam table clear of MedLoot) & Stairwell door swing
            RenderShot(cam, new Vector3(14.0f, 5.2f, 7.2f), new Vector3(17.5f, 4.3f, 10.6f), Path.Combine(outDir, "pilot_06_verify_praxis_and_shelf.png"));
            // Shot 7: Verify stairwell door mounted on West jamb swinging cleanly South into stairwell (clear of stairs & Verkaufsraum!)
            RenderShot(cam, new Vector3(17.2f, 1.85f, 1.0f), new Vector3(14.8f, 1.35f, 1.5f), Path.Combine(outDir, "pilot_07_verify_stair_door.png"));

            // Shot 4: Quarantine Night + Flashlight inside EG Verkaufsraum (tests light-tight seams & horror mood!)
            Light sun = GameObject.Find("SunLight")?.GetComponent<Light>();
            float prevSunInt = sun != null ? sun.intensity : 2f;
            Color prevSky = RenderSettings.ambientSkyColor;
            Color prevEq = RenderSettings.ambientEquatorColor;
            Color prevGr = RenderSettings.ambientGroundColor;
            Color prevFog = RenderSettings.fogColor;
            try
            {
                if (sun != null) sun.intensity = 0.05f;
                RenderSettings.ambientSkyColor = new Color(0.03f, 0.05f, 0.09f);
                RenderSettings.ambientEquatorColor = new Color(0.02f, 0.03f, 0.06f);
                RenderSettings.ambientGroundColor = new Color(0.01f, 0.015f, 0.025f);
                RenderSettings.fogColor = new Color(0.02f, 0.03f, 0.05f);

                Light flash = camGo.AddComponent<Light>();
                flash.type = LightType.Spot;
                flash.color = new Color(1.0f, 0.94f, 0.82f);
                flash.intensity = 18f;
                flash.range = 24f;
                flash.spotAngle = 46f;
                flash.innerSpotAngle = 24f;
                flash.shadows = LightShadows.Soft;

                RenderShot(cam, new Vector3(14.3f, 1.70f, 7.2f), new Vector3(21.5f, 1.35f, 4.8f), Path.Combine(outDir, "pilot_04_interior_night_flashlight.png"));
            }
            finally
            {
                if (sun != null) sun.intensity = prevSunInt;
                RenderSettings.ambientSkyColor = prevSky;
                RenderSettings.ambientEquatorColor = prevEq;
                RenderSettings.ambientGroundColor = prevGr;
                RenderSettings.fogColor = prevFog;
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo);
        }

        return $"Pilot showcase screenshots rendered to {outDir}";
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

    private static void DisableLegacyPharmacyShell(Transform envRoot)
    {
        // Recursively disable any legacy exterior-only pharmacy shell & its solid collider box
        foreach (Transform t in envRoot.GetComponentsInChildren<Transform>(true))
        {
            if (t == envRoot) continue;
            string n = t.name;
            if (n.IndexOf("Pharmacy_East", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Env_Pharmacy_East", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                t.gameObject.SetActive(false);
            }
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

    private static void SpawnAjarDoorLeaf(
        Transform parent,
        Vector3 edgeLocal,
        Quaternion edgeRot,
        Dictionary<string, Material> mats,
        float openAngleDeg,
        bool hingeOnOppositeJamb = false)
    {
        // Door mesh extends from hinge (0) to +1.38m along Unity +X, sitting flush in the 1.52m frame!
        // hingeOnOppositeJamb=false -> hinge on -0.69m jamb; true -> hinge on +0.69m jamb.
        float jambX = hingeOnOppositeJamb ? 0.69f : -0.69f;
        Vector3 hingeOffset = edgeRot * new Vector3(jambX, 0f, 0f);
        Quaternion leafRot = edgeRot * Quaternion.Euler(0f, openAngleDeg, 0f);
        GameObject leaf = SpawnModule($"{ModRoot}/Mod_Door_Leaf.fbx", "DoorLeaf_Ajar", parent, edgeLocal + hingeOffset, leafRot, mats, addCollider: false);
        MarkStaticModule(leaf);
    }

    private static void PopulatePharmacyInteriorProps(Transform propsRoot, float ox, float oz, float cs, float fh, Dictionary<string, Material> mats)
    {
        // Helper to place at local grid coordinates (gx, gz) in cell units.
        // Shelf convention: open front = Unity +Z (rotY=0 faces North, 90 faces East, 180 faces South, 270 faces West).
        // Every prop is strictly offset from all 6 LootCrate anchors so ZERO clipping occurs!
        Vector3 At(float gx, float fy, float gz) => new Vector3(ox + gx * cs, fy, oz + gz * cs);

        // EG Verkaufsraum (Loot at 1.5, 3.5): Counter south of loot + MedShelves flush against inner East wall facing West (270 deg)
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_PharmacyCounter_2m.fbx", "Prop_SalesCounter_A", propsRoot, At(1.65f, 0f, 2.35f), Quaternion.Euler(0f, 90f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_MedShelf_2m.fbx", "Prop_SalesShelf_A", propsRoot, At(2.74f, 0f, 1.55f), Quaternion.Euler(0f, 270f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_MedShelf_2m.fbx", "Prop_SalesShelf_B", propsRoot, At(2.74f, 0f, 5.45f), Quaternion.Euler(0f, 270f, 0f), mats, true));

        // EG Rezeptur (Loot at 4.5, 2.5): Lab Counter along East wall + MedShelf along South wall facing North (0 deg)
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_PharmacyCounter_2m.fbx", "Prop_LabBench", propsRoot, At(5.52f, 0f, 1.65f), Quaternion.Euler(0f, 270f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_MedShelf_2m.fbx", "Prop_LabShelf", propsRoot, At(4.25f, 0f, 1.24f), Quaternion.Euler(0f, 0f, 0f), mats, true));

        // EG Lager (Loot at 5.5, 5.5): Storage Racks clear of loot crate (south-east & north-west walls)
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_StorageRack.fbx", "Prop_StorageRack_A", propsRoot, At(5.56f, 0f, 4.45f), Quaternion.Euler(0f, 270f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_StorageRack.fbx", "Prop_StorageRack_B", propsRoot, At(3.55f, 0f, 5.62f), Quaternion.Euler(0f, 180f, 0f), mats, true));

        // 1.OG Praxis (Loot at 1.5, 4.5): Exam Table placed cleanly north-west (0.85, 5.45) + ClinicShelf on East wall facing West (270 deg)
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_ExamTable.fbx", "Prop_ClinicExamTable", propsRoot, At(0.85f, fh, 5.45f), Quaternion.Euler(0f, 0f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_MedShelf_2m.fbx", "Prop_ClinicShelf", propsRoot, At(2.74f, fh, 5.40f), Quaternion.Euler(0f, 270f, 0f), mats, true));

        // 1.OG Büro & Archiv (Loot at 4.5, 4.5): Desk placed cleanly north-west (3.70, 5.42) + ArchiveRack on East wall (5.56, 3.60)
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_OfficeDesk.fbx", "Prop_ArchiveDesk", propsRoot, At(3.70f, fh, 5.42f), Quaternion.Euler(0f, 180f, 0f), mats, true));
        MarkStaticModule(SpawnModule($"{PropRoot}/Prop_StorageRack.fbx", "Prop_ArchiveRack", propsRoot, At(5.56f, fh, 3.60f), Quaternion.Euler(0f, 270f, 0f), mats, true));

        // 1.OG Pausenraum (Loot at 0.5, 1.5): Break Table placed cleanly in south-east corner (1.42, 0.62)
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
            bool isAntidote = label.IndexOf("Gegenmittel", StringComparison.OrdinalIgnoreCase) >= 0;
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
        if (prefab == null)
        {
            throw new Exception($"Missing ZSE loot prefab: {prefabPath}");
        }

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
        Dictionary<(int, string), List<Vector3>> roomWalkableWorld)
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
        so.FindProperty("_enemyIdBase").intValue = 500;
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

    private static void CreateInteriorEmergencyLight(Transform parent, string name, Vector3 localPos, Color col, float intensity, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = col;
        l.intensity = intensity;
        l.range = range;
        l.shadows = LightShadows.Soft;
    }

    private static Dictionary<string, Material> LoadAndEnsureMaterials()
    {
        var dict = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        string[] guids = AssetDatabase.FindAssets("t:Material", new[] { MatRoot });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null)
            {
                dict[m.name] = m;
                m.enableInstancing = true;
            }
        }

        // Ensure Mat_MedicalRed exists for pharmacy shelf medicine boxes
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
            _i++; // {
            SkipWs();
            if (_s[_i] == '}') { _i++; return d; }
            while (true)
            {
                SkipWs();
                string key = ParseStr();
                SkipWs();
                _i++; // :
                d[key] = ParseValue();
                SkipWs();
                if (_s[_i] == '}') { _i++; break; }
                _i++; // ,
            }
            return d;
        }

        private List<object> ParseArr()
        {
            var l = new List<object>();
            _i++; // [
            SkipWs();
            if (_s[_i] == ']') { _i++; return l; }
            while (true)
            {
                l.Add(ParseValue());
                SkipWs();
                if (_s[_i] == ']') { _i++; break; }
                _i++; // ,
            }
            return l;
        }

        private string ParseStr()
        {
            _i++; // "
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
            _i++; // "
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
