#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Comprehensive EditMode QA &amp; Invisible-Wall Audit Gate across all 6 playable raid maps
    /// (Map01..Map06) plus Hub_Bunker.
    /// Each fixture opens its scene once in [OneTimeSetUp] (read-only, never modifies/saves scenes)
    /// and reports structured diagnostics:
    ///   [MapName] [Category] Path | Pos=(x,y,z) | Component | Detail
    /// Wrapped completely in #if UNITY_EDITOR so Tests.Headless compiles cleanly without UnityEngine.
    /// </summary>
    public static class MapFullQaAndInvisibleWallAuditTests
    {
        public readonly struct MapQaSpec
        {
            public readonly string MapName;
            public readonly string ScenePath;
            public readonly string WorldMasterPath;
            public readonly string SectorId;
            public readonly bool ExpectSkybridge;
            public readonly bool ExpectBoxcars;
            public readonly bool ExpectPipeBridges;

            public MapQaSpec(
                string mapName,
                string scenePath,
                string worldMasterPath,
                string sectorId,
                bool expectSkybridge = false,
                bool expectBoxcars = false,
                bool expectPipeBridges = false)
            {
                MapName = mapName;
                ScenePath = scenePath;
                WorldMasterPath = worldMasterPath;
                SectorId = sectorId;
                ExpectSkybridge = expectSkybridge;
                ExpectBoxcars = expectBoxcars;
                ExpectPipeBridges = expectPipeBridges;
            }
        }

        [TestFixture]
        public sealed class Map01_Lindenstrasse : MapFullQaAuditSuiteBase
        {
            protected override MapQaSpec Spec => new MapQaSpec(
                mapName: "Map01_Lindenstrasse",
                scenePath: "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_01_lindenstrasse/world_master.json",
                sectorId: "sector_01_lindenstrasse");
        }

        [TestFixture]
        public sealed class Map02_Altstadt : MapFullQaAuditSuiteBase
        {
            protected override MapQaSpec Spec => new MapQaSpec(
                mapName: "Map02_Altstadt",
                scenePath: "Assets/_Project/Scenes/Map02_Altstadt.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_02_altstadt/world_master.json",
                sectorId: "sector_02_altstadt");
        }

        [TestFixture]
        public sealed class Map03_Klaerwerk : MapFullQaAuditSuiteBase
        {
            protected override MapQaSpec Spec => new MapQaSpec(
                mapName: "Map03_Klaerwerk",
                scenePath: "Assets/_Project/Scenes/Map03_Klaerwerk.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_03_klaerwerk/world_master.json",
                sectorId: "sector_03_klaerwerk");
        }

        [TestFixture]
        public sealed class Map04_Klinik : MapFullQaAuditSuiteBase
        {
            protected override MapQaSpec Spec => new MapQaSpec(
                mapName: "Map04_Klinik",
                scenePath: "Assets/_Project/Scenes/Map04_Klinik.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_04_klinik/world_master.json",
                sectorId: "sector_04_klinik",
                expectSkybridge: true);
        }

        [TestFixture]
        public sealed class Map05_Bahnhof : MapFullQaAuditSuiteBase
        {
            protected override MapQaSpec Spec => new MapQaSpec(
                mapName: "Map05_Bahnhof",
                scenePath: "Assets/_Project/Scenes/Map05_Bahnhof.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_05_bahnhof/world_master.json",
                sectorId: "sector_05_bahnhof",
                expectBoxcars: true);
        }

        [TestFixture]
        public sealed class Map06_Chemiepark : MapFullQaAuditSuiteBase
        {
            protected override MapQaSpec Spec => new MapQaSpec(
                mapName: "Map06_Chemiepark",
                scenePath: "Assets/_Project/Scenes/Map06_Chemiepark.unity",
                worldMasterPath: "Assets/_Project/Data/Maps/sector_06_chemiepark/world_master.json",
                sectorId: "sector_06_chemiepark",
                expectPipeBridges: true);
        }

        [TestFixture]
        public sealed class Hub_Bunker
        {
            private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
            private const string MapName = "Hub_Bunker";
            private Scene _scene;

            [OneTimeSetUp]
            public void OpenHubOnce()
            {
                _scene = QaHelpers.EnsureSceneOpen(HubScenePath);
            }

            [Test]
            public void HubBunker_SceneIntegrity_MissingScriptsBrokenPrefabsAndSingletons()
            {
                var violations = new List<string>();
                QaHelpers.CheckMissingScriptsBrokenPrefabsAndSingletons(_scene, MapName, violations);
                QaHelpers.AssertNoViolations(MapName, "CatC_HubIntegrity", violations);
            }

            [Test]
            public void HubBunker_MaterialsShadersReflectionProbesAndLods()
            {
                var violations = new List<string>();
                QaHelpers.CheckShadersMaterialsPrimitivesProbesAndLods(_scene, MapName, isRaidMap: false, violations);
                QaHelpers.AssertNoViolations(MapName, "CatB_HubVisuals", violations);
            }

            [Test]
            public void HubBunker_ZeroGhostColliders()
            {
                var violations = new List<string>();
                QaHelpers.CheckGhostColliders(_scene, MapName, null, violations);
                QaHelpers.AssertNoViolations(MapName, "CatA1_HubGhostColliders", violations);
            }
        }

        public abstract class MapFullQaAuditSuiteBase
        {
            protected abstract MapQaSpec Spec { get; }

            private Scene _scene;
            private QaHelpers.WorldMasterSummary _world;

            [OneTimeSetUp]
            public void OpenFixtureSceneOnce()
            {
                _scene = QaHelpers.EnsureSceneOpen(Spec.ScenePath);
                _world = QaHelpers.LoadWorldMaster(Spec.WorldMasterPath);
            }

            [Test]
            public void CatA1_ZeroGhostColliders_AndWhitelistedGameplayCollidersNeverBlockWalkablePaths()
            {
                var violations = new List<string>();
                QaHelpers.CheckGhostColliders(_scene, Spec.MapName, _world, violations);
                QaHelpers.AssertNoViolations(Spec.MapName, "CatA1", violations);
            }

            [Test]
            public void CatA2_ZeroConvexMeshCollidersOrCoarseAabbBlockersOverOpenings()
            {
                var violations = new List<string>();
                QaHelpers.CheckConvexAndCoarseBoxBlockers(_scene, Spec.MapName, violations);
                QaHelpers.AssertNoViolations(Spec.MapName, "CatA2", violations);
            }

            [Test]
            public void CatA3_ZeroAlphaCutoutOrDecoSolidColliders()
            {
                var violations = new List<string>();
                QaHelpers.CheckAlphaCutoutAndDecoSolidColliders(_scene, Spec.MapName, violations);
                QaHelpers.AssertNoViolations(Spec.MapName, "CatA3", violations);
            }

            [Test]
            public void CatA4_ColliderMatchesVisualBounds_ZeroOversizedInvisibleMargins()
            {
                var violations = new List<string>();
                QaHelpers.CheckColliderMatchesVisualBounds(_scene, Spec.MapName, violations);
                QaHelpers.AssertNoViolations(Spec.MapName, "CatA4", violations);
            }

            [Test]
            public void CatA5_ZeroInvertedNormalsOneWayWallsUnwantedAlphaOrBadFrustumBounds()
            {
                var violations = new List<string>();
                QaHelpers.CheckNormalsAlphaScaleAndFrustumBounds(_scene, Spec.MapName, violations);
                QaHelpers.AssertNoViolations(Spec.MapName, "CatA5", violations);
            }

            [Test]
            public void CatA6_PlayerCapsuleWalkthrough_DoorsStairsGatesBridgesAndSpawns()
            {
                var violations = new List<string>();
                QaHelpers.CheckPlayerCapsuleWalkthrough(
                    _scene,
                    Spec.MapName,
                    Spec.ExpectSkybridge,
                    Spec.ExpectBoxcars,
                    Spec.ExpectPipeBridges,
                    violations);
                QaHelpers.AssertNoViolations(Spec.MapName, "CatA6", violations);
            }

            [Test]
            public void CatB_VisualIntegrity_ZFightingFloatingClippingMaterialsLightingAndLod()
            {
                var violations = new List<string>();
                QaHelpers.CheckShadersMaterialsPrimitivesProbesAndLods(_scene, Spec.MapName, isRaidMap: true, violations);
                QaHelpers.CheckRaidVisualDetails(_scene, Spec.MapName, _world, violations);
                QaHelpers.AssertNoViolations(Spec.MapName, "CatB", violations);
            }

            [Test]
            public void CatC_SceneIntegrity_NavMeshContractsSpawnsExfilsAndLoot()
            {
                var violations = new List<string>();
                QaHelpers.CheckMissingScriptsBrokenPrefabsAndSingletons(_scene, Spec.MapName, violations);
                QaHelpers.CheckNavMeshContractsExfilsAndLoot(_scene, Spec.MapName, Spec.SectorId, violations);
                QaHelpers.AssertNoViolations(Spec.MapName, "CatC", violations);
            }
        }

        private static class QaHelpers
        {
            private const float PlayerRadius = 0.38f;
            private const float PlayerHeight = 1.80f;
            private const float PlayerStepOffset = 0.30f;
            private const float MarginToleranceMeters = 0.06f;
            private const float BoundsToleranceMeters = 0.05f;
            private const int MaxReportedViolations = 80;
            private const uint VehicleLayerMask = 1u << 3;
            private const uint DecalLayerMask = 1u << 0;

            private static readonly string[] GhostWhitelistTokens =
            {
                "StairRamp",
                "BridgeDeck",
                "BridgeRamp",
                "BridgeRail",
                "HelipadDeck",
                "HelipadRamp",
                "BoxcarFloor",
                "BoxcarRoof",
                "BoxcarEnd",
                "BoxcarSide",
                "BoxcarRamp",
                "PipeBridgeLeg",
                "PipeLeg_",
                "PipeBridgeDeck",
                "Waterway_",
                "Terrain",
                "CharacterController",
                "HeadHitbox",
                "BodyHitbox",
                "NavMesh",
            };

            private static readonly string[] ConvexCheckTokens =
            {
                "Mod_Wall_Door",
                "ExtWall_",
                "IntWall_",
                "V6_Floor",
                "V6_ExtWall",
                "V6_IntWall",
                "V6_Ceiling",
                "V6_Roof",
                "V6_Plinth",
                "V6_HeroSolid",
                "POI_V6_Shell",
                "Mod_Wall_Window",
                "Prop_GardenGate",
                "ParcelGate_",
                "BackGardenGate_",
                "AllotmentFenceGate_",
                "BlockGardenFenceGate_",
                "GardenGate",
                "Arch",
                "Bridge",
                "Skybridge",
                "PipeBridge",
                "Boxcar",
                "DeliveryVan_Open",
                "BusStop",
                "Checkpoint",
                "Watchtower",
                "Clarifier",
                "Stair",
                "Fence",
                "Gate",
                "Canopy",
                "Carport",
                "Tent",
                "Shelter",
                "Gantry",
                "Overpass",
                "Pier",
            };

            private static readonly string[] HollowStructureTokens =
            {
                "ClarifierBasin",
                "Nordtor_StoneArch",
                "Landmark_Nordtor",
                "Checkpoint_Arch",
                "Checkpoint_QuarantineArch",
                "WatchtowerGate",
                "Skybridge",
                "DeliveryVan_Open",
                "SignGantry",
                "B54GantrySign",
                "Canopy",
                "Carport",
                "Tent",
                "Shelter",
                "Arch",
                "Gantry",
                "Overpass",
                "Pier",
                "Prop_GardenGate",
                "ParcelGate_",
                "BackGardenGate_",
                "AllotmentFenceGate_",
                "BlockGardenFenceGate_",
                "BusStop",
            };

            private static readonly string[] AlphaCutoutDecoTokens =
            {
                "GroundCover_3D",
                "ApocIvy_",
                "ApocWeed_",
                "V6_Glass",
                "V6_Detail",
                "Bush",
                "Fern",
                "Grass",
                "Leaf",
                "Decal",
                "Poster",
                "Banner",
                "Cable",
            };

            private static readonly string[] ForbiddenRootBoxColliderTokens =
            {
                "ExfilTunnelPortal_",
                "RoadEndPortal_",
                "ClarifierBasin_",
                "Silo_",
                "Prop_FloodlightTower_V4",
                "Prop_Veh_DeliveryVan_Open_V4",
                "Prop_Veh_Hatchback_V3_Ajar",
                "Landmark_S05_MilitaryWatchtower",
                "Landmark_S03_PipeRack_8m",
                "Landmark_Marktbrunnen",
                "Landmark_MarketStall",
            };

            private static readonly string[] StructuralRendererTokens =
            {
                "CombinedShell",
                "POI_V6_Shell",
                "V6_Floor",
                "V6_ExtWall",
                "V6_IntWall",
                "V6_Ceiling",
                "V6_Roof",
                "V6_Plinth",
                "V6_HeroSolid",
                "Mod_Wall",
                "ExtWall_",
                "IntWall_",
                "Mod_Floor",
                "Floor_",
                "Ceiling_",
                "Roof",
                "Bridge",
                "Silo",
                "RailCar",
                "Landmark",
                "Road",
                "Sidewalk",
                "PavedZone",
                "Terrace",
                "Walkway",
                "Driveway",
                "BallastBed",
            };

            private static readonly string[] WalkableGroundSurfacePrefixes =
            {
                "Roads_",
                "Sidewalks_",
                "Alleys_",
                "Plazas_",
                "PavedZone_",
                "Driveways_",
                "Walkways_",
                "Terraces_",
                "Railyard_BallastBed_3D",
                "Waterway_",
            };

            private static readonly string[] WalkableSurfaceColliderPrefixes =
            {
                "Terraces_Pavers_3D",
                "Walkways_",
                "Sidewalks_",
                "Plazas_",
                "Alleys_",
                "PavedZone_",
                "Roads_",
                "Driveways_",
                "Railyard_BallastBed_3D",
            };

            private static readonly string[] LegitAlphaMatTokens =
            {
                "glass",
                "v6_glass",
                "window",
                "water",
                "chainlink",
                "meshfence",
                "fence_metal",
                "grate",
                "grille",
                "foliage",
                "leaf",
                "leaves",
                "ivy",
                "bush",
                "weed",
                "hedge",
                "decal",
                "netting",
                "wire",
                "sign",
                "poster",
                "banner",
                "tarp",
                "transparent",
                "cutout",
                "railing",
                "rail_bar",
                "truss",
                "scaffold",
                "ladder",
            };

            private static readonly string[] PrimitiveMeshNames = { "Cube", "Sphere", "Cylinder", "Capsule" };

            private static readonly string[] PrimitiveWhitelistTokens =
            {
                "Trigger",
                "Marker",
                "Beacon",
                "Smoke",
                "Vfx",
                "Particle",
                "Debug",
                "Helper",
                "Volume",
                "Anchor",
                "Spawn",
                "Hitbox",
                "Glow",
                "Light",
                "Bulb",
                "Lamp",
                "Flare",
                "Laser",
            };

            private static readonly string[] LargeContainerNames =
            {
                "Environment",
                "SetDressing",
                "WalkableNeighborhood",
                "POIs",
                "SectorFeatures",
                "ApocalypseDressing",
                "StorytellingVignettes",
                "PavedZones",
                "GroundCover_3D",
                "ExfilZones",
                "ExtractionZones",
                "LightingAndProbes",
                "BunkerDiorama",
                "BunkerV3Props",
                "Env_HubBunker",
                "Terrain",
                "Roads",
                "RoadNetwork",
            };

            public sealed class RoadDef
            {
                public string Kind;
                public float Width;
                public readonly List<Vector2> Points = new List<Vector2>();
            }

            public sealed class PoiFootprintDef
            {
                public string Id;
                public Vector2 Center;
                public Vector2 Size;
                public float YawDeg;
                public string Tier;
                public int FloorsPlanned = 1;
            }

            public sealed class WorldMasterSummary
            {
                public readonly List<RoadDef> Roads = new List<RoadDef>();
                public readonly List<PoiFootprintDef> Pois = new List<PoiFootprintDef>();
            }

            public static Scene EnsureSceneOpen(string scenePath)
            {
                Scene active = SceneManager.GetActiveScene();
                bool alreadyOpen = active.IsValid()
                    && active.isLoaded
                    && !active.isDirty
                    && SceneManager.sceneCount == 1
                    && string.Equals(active.path, scenePath, StringComparison.OrdinalIgnoreCase);
                if (!alreadyOpen)
                {
                    active = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                    Physics.SyncTransforms();
                }

                return active;
            }

            public static string FormatViolation(
                string mapName,
                string category,
                string path,
                Vector3 pos,
                string component,
                string detail)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "[{0}] [{1}] {2} | Pos=({3:F2},{4:F2},{5:F2}) | {6} | {7}",
                    mapName,
                    category,
                    path,
                    pos.x,
                    pos.y,
                    pos.z,
                    component,
                    detail);
            }

            public static void AssertNoViolations(string mapName, string category, List<string> violations)
            {
                if (violations.Count == 0) return;

                var sb = new StringBuilder();
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "[{0}] [{1}] Found {2} violation(s):\n",
                    mapName,
                    category,
                    violations.Count);

                int limit = Math.Min(violations.Count, MaxReportedViolations);
                for (int i = 0; i < limit; i++)
                {
                    sb.AppendLine(violations[i]);
                }

                if (violations.Count > limit)
                {
                    sb.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "... (+{0} more suppressed)",
                        violations.Count - limit);
                }

                Assert.That(violations.Count, Is.EqualTo(0), sb.ToString());
            }

            private static string GetPath(Transform t)
            {
                if (t == null) return "<null>";
                var parts = new Stack<string>();
                Transform cur = t;
                while (cur != null)
                {
                    parts.Push(cur.name);
                    cur = cur.parent;
                }

                return string.Join("/", parts);
            }

            private static bool ContainsAnyIgnoreCase(string text, string[] tokens)
            {
                if (string.IsNullOrEmpty(text)) return false;
                for (int i = 0; i < tokens.Length; i++)
                {
                    if (text.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }

                return false;
            }

            private static bool IsLargeContainer(Transform t)
            {
                if (t == null) return true;
                string n = t.name;
                for (int i = 0; i < LargeContainerNames.Length; i++)
                {
                    if (string.Equals(n, LargeContainerNames[i], StringComparison.OrdinalIgnoreCase))
                        return true;
                }

                return n.StartsWith("Walkable_", StringComparison.Ordinal)
                    || n.StartsWith("Floor_", StringComparison.Ordinal)
                    || n.StartsWith("Bridge_", StringComparison.Ordinal)
                    || n.StartsWith("PipeBridge_", StringComparison.Ordinal)
                    || n.StartsWith("Helipad_", StringComparison.Ordinal)
                    || n.StartsWith("RailCar_", StringComparison.Ordinal)
                    || n.StartsWith("RailTrack_", StringComparison.Ordinal)
                    || n.StartsWith("Building_", StringComparison.Ordinal)
                    || n.StartsWith("Poi_", StringComparison.OrdinalIgnoreCase)
                    || n.StartsWith("Vig_", StringComparison.Ordinal);
            }

            private static string GetPrefabAssetName(GameObject go)
            {
                if (go == null) return string.Empty;
                UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(go);
                return src != null ? src.name : string.Empty;
            }

            private static readonly string[] IntentionalMovementOnlyFoliageTokens =
            {
                "Prop_Hedge_Trimmed_4m",
                "Prop_GardenGate_Hedge_Open_4m",
                "Prop_Hedge",
                "ParkingLotHedge",
                "Prop_ChainlinkFence_4m_V4",
                "Prop_Fence_MetalMesh_4m",
                "Prop_Fence_WoodPicket_4m",
                "Prop_GasCylinderCage_V5",
                "Prop_GardenGate_MetalMesh_Open_4m",
            };

            private static bool MatchesAlphaCutoutDecoToken(string text)
            {
                if (string.IsNullOrEmpty(text)) return false;
                for (int i = 0; i < AlphaCutoutDecoTokens.Length; i++)
                {
                    string tok = AlphaCutoutDecoTokens[i];
                    if (string.Equals(tok, "Leaf", StringComparison.OrdinalIgnoreCase))
                    {
                        // Solid door leaves ("DoorLeaf_*", "Door_Leaf_L"/"Door_Leaf_R") are NOT botanical leaves.
                        int idx = 0;
                        while ((idx = text.IndexOf("Leaf", idx, StringComparison.OrdinalIgnoreCase)) >= 0)
                        {
                            bool isDoorLeaf = idx >= 4 && string.Compare(text, idx - 4, "Door", 0, 4, StringComparison.OrdinalIgnoreCase) == 0;
                            bool isDoorUnderscoreLeaf = idx >= 5 && string.Compare(text, idx - 5, "Door_", 0, 5, StringComparison.OrdinalIgnoreCase) == 0;
                            if (!isDoorLeaf && !isDoorUnderscoreLeaf)
                                return true;
                            idx += 4;
                        }
                        continue;
                    }

                    if (text.IndexOf(tok, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }

                return false;
            }

            private static bool HasAncestorAlphaCutoutDecoToken(Transform t)
            {
                Transform cur = t;
                while (cur != null)
                {
                    if (MatchesAlphaCutoutDecoToken(cur.name)) return true;
                    string pref = GetPrefabAssetName(cur.gameObject);
                    if (MatchesAlphaCutoutDecoToken(pref)) return true;
                    cur = cur.parent;
                }

                return false;
            }

            private static bool IsMatchingConcaveOwnMeshCollider(Collider col)
            {
                if (!(col is MeshCollider mc) || mc.convex || mc.sharedMesh == null) return false;
                MeshFilter mf = mc.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh != mc.sharedMesh) return false;
                MeshRenderer mr = mc.GetComponent<MeshRenderer>();
                return mr != null && mr.enabled;
            }

            private static bool HasAncestorToken(Transform t, string[] tokens)
            {
                Transform cur = t;
                while (cur != null)
                {
                    if (ContainsAnyIgnoreCase(cur.name, tokens)) return true;
                    string pref = GetPrefabAssetName(cur.gameObject);
                    if (ContainsAnyIgnoreCase(pref, tokens)) return true;
                    cur = cur.parent;
                }

                return false;
            }

            private static bool IsWhitelistedGhostCollider(Collider col)
            {
                if (col is TerrainCollider || col is CharacterController) return true;
                string n = col.gameObject.name;
                if (ContainsAnyIgnoreCase(n, GhostWhitelistTokens)) return true;
                if (col.transform.parent != null && ContainsAnyIgnoreCase(col.transform.parent.name, GhostWhitelistTokens))
                    return true;
                if (IsBackedGantryPillar(col)) return true;
                return false;
            }

            private static bool IsBackedGantryPillar(Collider col)
            {
                if (col == null || !col.gameObject.name.StartsWith("GantryPillar_", StringComparison.Ordinal))
                    return false;
                Transform parent = col.transform.parent;
                if (parent == null || !parent.name.StartsWith("B54GantrySign_", StringComparison.Ordinal))
                    return false;
                Renderer[] parentRends = parent.GetComponentsInChildren<Renderer>(includeInactive: false);
                Bounds colBounds = col.bounds;
                for (int i = 0; i < parentRends.Length; i++)
                {
                    if (IsVisibleRenderer(parentRends[i]) && parentRends[i].bounds.Intersects(colBounds))
                        return true;
                }

                return false;
            }

            private static bool IsTrueGroundSurfaceMeshName(string name)
            {
                if (string.IsNullOrEmpty(name)) return false;
                for (int i = 0; i < WalkableGroundSurfacePrefixes.Length; i++)
                {
                    string prefix = WalkableGroundSurfacePrefixes[i];
                    if (name.StartsWith(prefix, StringComparison.Ordinal) &&
                        name.EndsWith("_3D", StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                return false;
            }

            private static bool IsWalkableSurfaceColliderName(string name)
            {
                if (string.IsNullOrEmpty(name)) return false;
                for (int i = 0; i < WalkableSurfaceColliderPrefixes.Length; i++)
                {
                    if (name.StartsWith(WalkableSurfaceColliderPrefixes[i], StringComparison.Ordinal))
                        return true;
                }

                return false;
            }

            private static bool MatchesForbiddenRootBoxCollider(Collider col)
            {
                string name = col.gameObject.name;
                string pref = GetPrefabAssetName(col.gameObject);
                string combined = $"{name} {pref}";
                if (ContainsAnyIgnoreCase(combined, ForbiddenRootBoxColliderTokens))
                    return true;
                if (name.StartsWith("RailCar_", StringComparison.Ordinal) &&
                    (name.EndsWith("_tanker", StringComparison.OrdinalIgnoreCase) ||
                     name.EndsWith("_flatbed", StringComparison.OrdinalIgnoreCase)))
                    return true;
                return false;
            }

            private static bool IsMaterialVisiblyAlphaZero(Material mat)
            {
                if (mat == null || mat.shader == null) return true;
                string shaderName = mat.shader.name ?? string.Empty;
                bool isTransparent = mat.renderQueue >= 3000
                    || (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") >= 0.5f)
                    || shaderName.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isTransparent) return false;

                if (mat.HasProperty("_BaseColor"))
                    return mat.GetColor("_BaseColor").a <= 0.01f;
                if (mat.HasProperty("_Color"))
                    return mat.GetColor("_Color").a <= 0.01f;
                return false;
            }

            private static bool IsVisibleRenderer(Renderer r)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
                if (r is MeshRenderer mr)
                {
                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) return false;
                }
                else if (r is SkinnedMeshRenderer smr)
                {
                    if (smr.sharedMesh == null) return false;
                }
                else
                {
                    return false;
                }

                Material[] mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0) return false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m != null && !IsMaterialVisiblyAlphaZero(m))
                        return true;
                }

                return false;
            }

            private static bool HasVisibleBackingRenderer(Collider col)
            {
                Renderer[] selfAndChildren = col.GetComponentsInChildren<Renderer>(includeInactive: false);
                for (int i = 0; i < selfAndChildren.Length; i++)
                {
                    if (IsVisibleRenderer(selfAndChildren[i])) return true;
                }

                Transform parent = col.transform.parent;
                if (parent != null && !IsLargeContainer(parent))
                {
                    Renderer pr = parent.GetComponent<Renderer>();
                    if (IsVisibleRenderer(pr)) return true;

                    GameObject prefabRoot = PrefabUtility.GetNearestPrefabInstanceRoot(col.gameObject);
                    if (prefabRoot != null && prefabRoot != col.gameObject && !IsLargeContainer(prefabRoot.transform))
                    {
                        Renderer[] prefRends = prefabRoot.GetComponentsInChildren<Renderer>(includeInactive: false);
                        for (int i = 0; i < prefRends.Length; i++)
                        {
                            if (IsVisibleRenderer(prefRends[i])) return true;
                        }
                    }
                }

                return false;
            }

            private static bool TryComputeRendererBounds(Transform root, out Bounds bounds, bool includeParentIfNone = false)
            {
                bounds = default;
                bool any = false;
                Renderer[] rends = root.GetComponentsInChildren<Renderer>(includeInactive: false);
                for (int i = 0; i < rends.Length; i++)
                {
                    if (!IsVisibleRenderer(rends[i])) continue;
                    if (!any) { bounds = rends[i].bounds; any = true; }
                    else bounds.Encapsulate(rends[i].bounds);
                }

                if (!any && includeParentIfNone && root.parent != null && !IsLargeContainer(root.parent))
                {
                    Renderer pr = root.parent.GetComponent<Renderer>();
                    if (IsVisibleRenderer(pr))
                    {
                        bounds = pr.bounds;
                        any = true;
                    }
                }

                return any;
            }

            private static void GetAllSceneObjects<T>(Scene scene, List<T> results) where T : Component
            {
                results.Clear();
                GameObject[] roots = scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    T[] comps = roots[i].GetComponentsInChildren<T>(includeInactive: true);
                    results.AddRange(comps);
                }
            }

            private static void GetAllSceneGameObjects(Scene scene, List<GameObject> results)
            {
                results.Clear();
                GameObject[] roots = scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    Transform[] tfs = roots[i].GetComponentsInChildren<Transform>(includeInactive: true);
                    for (int j = 0; j < tfs.Length; j++)
                        results.Add(tfs[j].gameObject);
                }
            }

            public static void CheckGhostColliders(
                Scene scene,
                string mapName,
                WorldMasterSummary world,
                List<string> violations)
            {
                var colliders = new List<Collider>(4096);
                GetAllSceneObjects(scene, colliders);

                var bridgeDecks = new List<BoxCollider>();
                var bridgeRails = new List<BoxCollider>();
                var pipeLegs = new List<Collider>();
                var waterways = new List<Collider>();
                var doorCenters = new List<Vector3>();

                for (int i = 0; i < colliders.Count; i++)
                {
                    Collider col = colliders[i];
                    if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;

                    string n = col.gameObject.name;
                    if (n.StartsWith("BridgeDeck_", StringComparison.Ordinal) && col is BoxCollider db)
                        bridgeDecks.Add(db);
                    else if (n.StartsWith("BridgeRail_", StringComparison.Ordinal) && col is BoxCollider rb)
                        bridgeRails.Add(rb);
                    else if (n.StartsWith("PipeLeg_", StringComparison.Ordinal) || n.IndexOf("PipeBridgeLeg", StringComparison.OrdinalIgnoreCase) >= 0)
                        pipeLegs.Add(col);
                    else if (n.StartsWith("Waterway_", StringComparison.Ordinal))
                        waterways.Add(col);

                    if (IsWhitelistedGhostCollider(col)) continue;
                    if (!(col is BoxCollider) && !(col is MeshCollider) && !(col is CapsuleCollider) && !(col is SphereCollider))
                        continue;

                    if (!HasVisibleBackingRenderer(col))
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatA1_GhostCollider",
                            GetPath(col.transform),
                            col.bounds.center,
                            col.GetType().Name,
                            $"Active non-trigger collider without visible MeshRenderer/SkinnedMeshRenderer (size={col.bounds.size.x:F2}x{col.bounds.size.y:F2}x{col.bounds.size.z:F2}m)."));
                    }
                }

                // Collect doorway positions to ensure whitelisted invisible colliders never intrude into doors
                var allTransforms = new List<Transform>(8192);
                GetAllSceneObjects(scene, allTransforms);
                for (int i = 0; i < allTransforms.Count; i++)
                {
                    Transform tf = allTransforms[i];
                    if (tf != null && tf.gameObject.activeInHierarchy &&
                        (tf.name.StartsWith("DoorLeaf_", StringComparison.Ordinal) || tf.name.StartsWith("PoiDoor_", StringComparison.Ordinal)))
                    {
                        doorCenters.Add(tf.position + Vector3.up * 1.0f);
                        if (tf.name.StartsWith("PoiDoor_", StringComparison.Ordinal) && tf.name.Contains("_2Cell_"))
                        {
                            doorCenters.Add(tf.position - tf.right * 1.0f + Vector3.up * 1.0f);
                            doorCenters.Add(tf.position + tf.right * 1.0f + Vector3.up * 1.0f);
                        }
                    }
                }

                // Verify BridgeRail colliders never block inner bridge deck roadway
                for (int i = 0; i < bridgeRails.Count; i++)
                {
                    BoxCollider rail = bridgeRails[i];
                    Transform brParent = rail.transform.parent;
                    if (brParent == null) continue;
                    BoxCollider matchingDeck = null;
                    for (int d = 0; d < bridgeDecks.Count; d++)
                    {
                        if (bridgeDecks[d].transform.parent == brParent) { matchingDeck = bridgeDecks[d]; break; }
                    }
                    if (matchingDeck == null) continue;

                    float halfDeckWidth = matchingDeck.size.x * 0.5f;
                    Vector3 railLocalInBridge = brParent.InverseTransformPoint(rail.bounds.center);
                    float railInnerEdge = Mathf.Abs(railLocalInBridge.x) - (rail.size.x * 0.5f);
                    if (railInnerEdge < halfDeckWidth - 0.65f)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatA1_WhitelistBlocksBridge",
                            GetPath(rail.transform),
                            rail.bounds.center,
                            "BoxCollider",
                            $"BridgeRail inner edge (|x|={railInnerEdge:F2}m) encroaches into walkable BridgeDeck (halfWidth={halfDeckWidth:F2}m)."));
                    }
                }

                // Verify PipeLeg / Waterway never intrude into road centers, doors, or POI interiors
                for (int i = 0; i < pipeLegs.Count; i++)
                {
                    Collider leg = pipeLegs[i];
                    Vector3 c = leg.bounds.center;
                    Vector2 p2 = new Vector2(c.x, c.z);

                    if (world != null)
                    {
                        for (int r = 0; r < world.Roads.Count; r++)
                        {
                            RoadDef rd = world.Roads[r];
                            if (rd.Kind != "main_road" && rd.Kind != "side_street" && rd.Kind != "highway") continue;
                            float minClear = Math.Max(0.8f, rd.Width * 0.5f - 0.25f);
                            for (int pi = 0; pi < rd.Points.Count - 1; pi++)
                            {
                                float dist = DistToSegment2D(p2, rd.Points[pi], rd.Points[pi + 1]);
                                if (dist < minClear)
                                {
                                    violations.Add(FormatViolation(
                                        mapName,
                                        "CatA1_PipeLegOnRoad",
                                        GetPath(leg.transform),
                                        c,
                                        leg.GetType().Name,
                                        $"PipeBridge leg intrudes onto {rd.Kind} carriageway (dist={dist:F2}m < {minClear:F2}m)."));
                                    break;
                                }
                            }
                        }

                        for (int pi = 0; pi < world.Pois.Count; pi++)
                        {
                            PoiFootprintDef poi = world.Pois[pi];
                            if (IsPointInsideObb(p2, poi.Center, poi.Size * 0.5f - Vector2.one * 0.35f, poi.YawDeg))
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "CatA1_PipeLegInPoi",
                                    GetPath(leg.transform),
                                    c,
                                    leg.GetType().Name,
                                    $"PipeBridge leg intrudes into POI interior '{poi.Id}'."));
                            }
                        }
                    }

                    for (int di = 0; di < doorCenters.Count; di++)
                    {
                        if (Vector3.Distance(c, doorCenters[di]) < 1.35f)
                        {
                            violations.Add(FormatViolation(
                                mapName,
                                "CatA1_PipeLegAtDoor",
                                GetPath(leg.transform),
                                c,
                                leg.GetType().Name,
                                $"PipeBridge leg blocks doorway at ({doorCenters[di].x:F2},{doorCenters[di].y:F2},{doorCenters[di].z:F2})."));
                            break;
                        }
                    }
                }

                // Verify Waterway does not slice through POI interiors or road centerlines without a BridgeDeck above
                if (world != null)
                {
                    for (int wi = 0; wi < waterways.Count; wi++)
                    {
                        Collider wc = waterways[wi];
                        for (int pi = 0; pi < world.Pois.Count; pi++)
                        {
                            PoiFootprintDef poi = world.Pois[pi];
                            Vector3 probe = new Vector3(poi.Center.x, wc.bounds.center.y + 5f, poi.Center.y);
                            if (wc.Raycast(new Ray(probe, Vector3.down), out _, 12f))
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "CatA1_WaterwayInPoi",
                                    GetPath(wc.transform),
                                    probe,
                                    wc.GetType().Name,
                                    $"Waterway collider intersects POI '{poi.Id}' center."));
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
                                    bool coveredByBridge = false;
                                    for (int bd = 0; bd < bridgeDecks.Count; bd++)
                                    {
                                        Bounds bb = bridgeDecks[bd].bounds;
                                        if (pt.x >= bb.min.x - 1.5f && pt.x <= bb.max.x + 1.5f &&
                                            pt.y >= bb.min.z - 1.5f && pt.y <= bb.max.z + 1.5f &&
                                            bb.max.y >= wHit.point.y - 0.1f)
                                        {
                                            coveredByBridge = true;
                                            break;
                                        }
                                    }

                                    if (!coveredByBridge)
                                    {
                                        violations.Add(FormatViolation(
                                            mapName,
                                            "CatA1_WaterwayBlocksRoad",
                                            GetPath(wc.transform),
                                            wHit.point,
                                            wc.GetType().Name,
                                            $"Waterway cuts across {rd.Kind} centerline with no BridgeDeck covering it."));
                                    }
                                }
                            }
                        }
                    }
                }
            }

            public static void CheckConvexAndCoarseBoxBlockers(
                Scene scene,
                string mapName,
                List<string> violations)
            {
                var colliders = new List<Collider>(4096);
                GetAllSceneObjects(scene, colliders);

                for (int i = 0; i < colliders.Count; i++)
                {
                    Collider col = colliders[i];
                    if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;

                    string name = col.gameObject.name;
                    string parentName = col.transform.parent != null ? col.transform.parent.name : string.Empty;
                    string prefabName = GetPrefabAssetName(col.gameObject);
                    string combined = $"{name} {parentName} {prefabName}";

                    if (col is MeshCollider mc && mc.convex)
                    {
                        if (ContainsAnyIgnoreCase(combined, ConvexCheckTokens))
                        {
                            violations.Add(FormatViolation(
                                mapName,
                                "CatA2_ConvexMeshCollider",
                                GetPath(col.transform),
                                col.bounds.center,
                                "MeshCollider(convex=true)",
                                $"Convex MeshCollider seals opening/walkable structure ('{prefabName}')."));
                        }
                    }

                    if (col is BoxCollider bc)
                    {
                        // Explicit permanent anti-regression blacklist for coarse root-AABB BoxColliders
                        if (MatchesForbiddenRootBoxCollider(bc))
                        {
                            Vector3 wsRoot = Vector3.Scale(bc.size, AbsVec(bc.transform.lossyScale));
                            if (wsRoot.x > 0.6f && wsRoot.y > 0.6f && wsRoot.z > 0.6f)
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "CatA2_ForbiddenRootBoxCollider",
                                    GetPath(bc.transform),
                                    bc.bounds.center,
                                    "BoxCollider",
                                    $"Forbidden coarse root-AABB BoxCollider ({wsRoot.x:F2}x{wsRoot.y:F2}x{wsRoot.z:F2}m) on '{(string.IsNullOrEmpty(prefabName) ? name : prefabName)}'."));
                                continue;
                            }
                        }

                        bool isHollowCandidate = ContainsAnyIgnoreCase(combined, HollowStructureTokens);
                        // Avoid flagging narrow documented boxcar structural wall/floor slabs
                        bool isDocBoxcarPart = name.StartsWith("BoxcarFloor", StringComparison.Ordinal)
                            || name.StartsWith("BoxcarRoof", StringComparison.Ordinal)
                            || name.StartsWith("BoxcarEnd_", StringComparison.Ordinal)
                            || name.StartsWith("BoxcarSide_", StringComparison.Ordinal)
                            || name.StartsWith("BoxcarRamp_", StringComparison.Ordinal);

                        if (!isHollowCandidate || isDocBoxcarPart) continue;

                        Vector3 worldSize = Vector3.Scale(bc.size, AbsVec(bc.transform.lossyScale));
                        if (worldSize.x > 1.5f && worldSize.y > 1.5f && worldSize.z > 1.5f)
                        {
                            // Compare box volume vs sum of visible child mesh renderer AABB volumes (if multi-part)
                            Renderer[] childRends = col.GetComponentsInChildren<Renderer>(includeInactive: false);
                            float boxVol = worldSize.x * worldSize.y * worldSize.z;
                            float sumSubVol = 0f;
                            int subMeshCount = 0;
                            for (int ri = 0; ri < childRends.Length; ri++)
                            {
                                if (!IsVisibleRenderer(childRends[ri])) continue;
                                Vector3 rs = childRends[ri].bounds.size;
                                sumSubVol += rs.x * rs.y * rs.z;
                                subMeshCount++;
                            }

                            bool hasVolumeOverhead = subMeshCount >= 2 && boxVol > sumSubVol * 1.45f;
                            bool isSingleCoarseRootBox = bc.gameObject.GetComponent<MeshFilter>() == null && subMeshCount >= 1;
                            bool isHollowLandmarkBox = ContainsAnyIgnoreCase(name, new[] { "ClarifierBasin", "Nordtor_StoneArch", "Landmark_Nordtor", "Checkpoint_Arch", "Checkpoint_QuarantineArch", "WatchtowerGate", "Skybridge", "DeliveryVan_Open", "SignGantry", "B54GantrySign", "Canopy", "Carport", "Tent", "Shelter", "BusStop" });

                            if (hasVolumeOverhead || isSingleCoarseRootBox || isHollowLandmarkBox)
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "CatA2_CoarseBoxBlocker",
                                    GetPath(col.transform),
                                    bc.bounds.center,
                                    "BoxCollider",
                                    $"Coarse BoxCollider ({worldSize.x:F2}x{worldSize.y:F2}x{worldSize.z:F2}m, boxVol={boxVol:F1}m3, subRends={subMeshCount}, subVol={sumSubVol:F1}m3) blocks hollow/walkthrough structure."));
                            }
                        }
                    }
                }
            }

            public static void CheckAlphaCutoutAndDecoSolidColliders(
                Scene scene,
                string mapName,
                List<string> violations)
            {
                var colliders = new List<Collider>(4096);
                GetAllSceneObjects(scene, colliders);
                int movementOnlyLayer = LayerMask.NameToLayer("MovementOnly");

                for (int i = 0; i < colliders.Count; i++)
                {
                    Collider col = colliders[i];
                    if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
                    if (col is TerrainCollider || col is CharacterController) continue;

                    string name = col.gameObject.name;
                    string pref = GetPrefabAssetName(col.gameObject);
                    string combined = $"{name} {pref}";

                    // Intentional MovementOnly hedges/fences/gates block movement & NavMesh while letting bullets pass
                    if (movementOnlyLayer >= 0 && col.gameObject.layer == movementOnlyLayer &&
                        (ContainsAnyIgnoreCase(combined, IntentionalMovementOnlyFoliageTokens) ||
                         HasAncestorToken(col.transform, IntentionalMovementOnlyFoliageTokens)))
                    {
                        continue;
                    }

                    bool isTree = combined.IndexOf("Tree_", StringComparison.OrdinalIgnoreCase) >= 0
                        || (col.transform.parent != null && col.transform.parent.name.StartsWith("Tree_", StringComparison.Ordinal));

                    if (isTree && col is CapsuleCollider cap)
                    {
                        float maxScaleXZ = Math.Max(Math.Abs(cap.transform.lossyScale.x), Math.Abs(cap.transform.lossyScale.z));
                        float worldRadius = cap.radius * maxScaleXZ;
                        if (worldRadius <= 0.65f) continue;

                        violations.Add(FormatViolation(
                            mapName,
                            "CatA3_OversizedTreeTrunkCollider",
                            GetPath(col.transform),
                            col.bounds.center,
                            "CapsuleCollider",
                            $"Tree trunk CapsuleCollider radius={worldRadius:F2}m > 0.65m."));
                        continue;
                    }

                    bool hasFoliageShader = false;
                    string hitShader = string.Empty;
                    Renderer[] rends = col.GetComponentsInChildren<Renderer>(includeInactive: false);
                    for (int ri = 0; ri < rends.Length; ri++)
                    {
                        if (rends[ri] == null) continue;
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

                    bool isChainDeco = combined.IndexOf("Chain", StringComparison.OrdinalIgnoreCase) >= 0
                        && combined.IndexOf("Chainlink", StringComparison.OrdinalIgnoreCase) < 0;
                    bool isIntactPoiV6Glass =
                        name.StartsWith("V6_Glass", StringComparison.OrdinalIgnoreCase) &&
                        name.IndexOf("_NoCol", StringComparison.OrdinalIgnoreCase) < 0;
                    bool isSolidV5FalsePositive =
                        isIntactPoiV6Glass ||
                        combined.IndexOf("Composter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        combined.IndexOf("CableSpool", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool matchesDecoName = !isSolidV5FalsePositive && (isChainDeco
                        || HasAncestorAlphaCutoutDecoToken(col.transform));

                    if (hasFoliageShader || matchesDecoName)
                    {
                        // Exclude solid walls/buildings that happen to have foliage shader ONLY on a child ivy mesh
                        if (!matchesDecoName && hasFoliageShader && col.transform.GetComponent<MeshRenderer>() == null &&
                            col.gameObject.name.StartsWith("Walkable_", StringComparison.Ordinal))
                            continue;

                        violations.Add(FormatViolation(
                            mapName,
                            "CatA3_AlphaOrDecoSolidCollider",
                            GetPath(col.transform),
                            col.bounds.center,
                            col.GetType().Name,
                            hasFoliageShader
                                ? $"Solid collider on foliage shader '{hitShader}'."
                                : $"Solid collider on deco/foliage/cutout object ('{name}')."));
                    }
                }
            }

            public static void CheckColliderMatchesVisualBounds(
                Scene scene,
                string mapName,
                List<string> violations)
            {
                var colliders = new List<Collider>(4096);
                GetAllSceneObjects(scene, colliders);
                int movementOnlyLayer = LayerMask.NameToLayer("MovementOnly");

                for (int i = 0; i < colliders.Count; i++)
                {
                    Collider col = colliders[i];
                    if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
                    if (col is TerrainCollider || col is CharacterController) continue;
                    if (movementOnlyLayer >= 0 && col.gameObject.layer == movementOnlyLayer) continue;
                    if (IsWhitelistedGhostCollider(col)) continue;
                    if (IsMatchingConcaveOwnMeshCollider(col)) continue;

                    string name = col.gameObject.name;
                    string parentName = col.transform.parent != null ? col.transform.parent.name : string.Empty;
                    string prefName = GetPrefabAssetName(col.gameObject);
                    if (name.IndexOf("Prop_Fence_MetalWall_4m_V4", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        parentName.IndexOf("Prop_Fence_MetalWall_4m_V4", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        prefName.IndexOf("Prop_Fence_MetalWall_4m_V4", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;

                    if (name.IndexOf("HeadHitbox", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("BodyHitbox", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("InteriorVolume", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("ExfilZone", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;

                    // Animated enemy root movement capsules diverge ~7-10cm from idle SkinnedMeshRenderer poses
                    if (name.StartsWith("StreetPatrol_", StringComparison.Ordinal) ||
                        name.StartsWith("Zombie_", StringComparison.Ordinal) ||
                        name.StartsWith("Raider_", StringComparison.Ordinal) ||
                        parentName.StartsWith("StreetPatrol_", StringComparison.Ordinal) ||
                        parentName.StartsWith("Zombie_", StringComparison.Ordinal) ||
                        parentName.StartsWith("Raider_", StringComparison.Ordinal) ||
                        prefName.StartsWith("Zombie_", StringComparison.Ordinal) ||
                        prefName.StartsWith("Raider_", StringComparison.Ordinal))
                        continue;

                    if (!TryComputeRendererBounds(col.transform, out Bounds visWorld, includeParentIfNone: true))
                        continue;

                    float overMinX;
                    float overMaxX;
                    float overMinZ;
                    float overMaxZ;
                    float overMaxY;

                    // Compare BoxCollider in local space so 45-degree rotated cars/fences never trigger world-AABB false positives
                    if (col is BoxCollider bc)
                    {
                        Bounds visLocal = TransformWorldBoundsToLocal(visWorld, bc.transform);
                        Bounds colLocal = new Bounds(bc.center, bc.size);
                        Vector3 scaleAbs = AbsVec(bc.transform.lossyScale);
                        overMinX = (visLocal.min.x - colLocal.min.x) * scaleAbs.x;
                        overMaxX = (colLocal.max.x - visLocal.max.x) * scaleAbs.x;
                        overMinZ = (visLocal.min.z - colLocal.min.z) * scaleAbs.z;
                        overMaxZ = (colLocal.max.z - visLocal.max.z) * scaleAbs.z;
                        overMaxY = (colLocal.max.y - visLocal.max.y) * scaleAbs.y;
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
                        violations.Add(FormatViolation(
                            mapName,
                            "CatA4_OversizedColliderMargin",
                            GetPath(col.transform),
                            col.bounds.center,
                            col.GetType().Name,
                            $"Collider extends {maxOver:F2}m (>{MarginToleranceMeters:F2}m) beyond visual bounds (dx-={overMinX:F2}, dx+={overMaxX:F2}, dz-={overMinZ:F2}, dz+={overMaxZ:F2}, dy+={overMaxY:F2})."));
                    }
                }
            }

            public static void CheckNormalsAlphaScaleAndFrustumBounds(
                Scene scene,
                string mapName,
                List<string> violations)
            {
                var renderers = new List<MeshRenderer>(8192);
                GetAllSceneObjects(scene, renderers);

                var meshBoundsChecked = new Dictionary<Mesh, string>();
                var horizontalNormalChecked = new HashSet<MeshRenderer>();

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

                    // 1. Check mesh.bounds vs real vertex AABB (> 0.05m) once per unique mesh
                    if (!meshBoundsChecked.TryGetValue(mesh, out string cachedBoundsErr))
                    {
                        cachedBoundsErr = ComputeMeshBoundsDiscrepancy(mesh);
                        meshBoundsChecked[mesh] = cachedBoundsErr;
                    }

                    if (!string.IsNullOrEmpty(cachedBoundsErr) && (isStructural || isWaterway))
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatA5_BadFrustumBounds",
                            path,
                            mr.bounds.center,
                            $"MeshFilter({mesh.name})",
                            cachedBoundsErr));
                    }

                    if (!isStructural && !isWaterway) continue;

                    // 2. Unwanted transparent/alpha-clip materials on solid architecture
                    Material[] mats = mr.sharedMaterials;
                    bool hasBackfaceCulling = false;
                    if (!isWaterway && mats != null)
                    {
                        for (int mi = 0; mi < mats.Length; mi++)
                        {
                            Material mat = mats[mi];
                            if (mat == null || mat.shader == null) continue;

                            if (!mat.HasProperty("_Cull") || Mathf.RoundToInt(mat.GetFloat("_Cull")) == 2)
                                hasBackfaceCulling = true;

                            string mn = mat.name ?? string.Empty;
                            string sn = mat.shader.name ?? string.Empty;
                            if (ContainsAnyIgnoreCase(mn, LegitAlphaMatTokens) || ContainsAnyIgnoreCase(name, LegitAlphaMatTokens))
                                continue;

                            bool isAlpha = mat.renderQueue >= 2450
                                || (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") >= 0.5f)
                                || (mat.HasProperty("_AlphaClip") && mat.GetFloat("_AlphaClip") >= 0.5f)
                                || sn.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0
                                || sn.IndexOf("Cutout", StringComparison.OrdinalIgnoreCase) >= 0
                                || sn.IndexOf("Foliage", StringComparison.OrdinalIgnoreCase) >= 0;

                            if (isAlpha)
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "CatA5_UnwantedAlphaMaterial",
                                    path,
                                    mr.bounds.center,
                                    $"MeshRenderer({mn})",
                                    $"Solid structural mesh uses transparent/alpha-clip material (shader='{sn}', queue={mat.renderQueue})."));
                            }
                        }
                    }

                    // 3. Negative determinant on single-sided walls/modules
                    Vector3 ls = mr.transform.lossyScale;
                    float det = ls.x * ls.y * ls.z;
                    if (!isWaterway && det < 0f && hasBackfaceCulling)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatA5_NegativeScaleFlip",
                            path,
                            mr.bounds.center,
                            "Transform",
                            $"Negative scale determinant (lossyScale={ls.x:F2},{ls.y:F2},{ls.z:F2}) flips backface culling inside-out."));
                    }

                    // 4. Downward-facing normals ONLY on true single-sided horizontal ground surface meshes (*_3D)
                    bool isGroundSurface = IsTrueGroundSurfaceMeshName(name);
                    if (isGroundSurface && horizontalNormalChecked.Add(mr))
                    {
                        CheckDownwardTopNormals(mapName, path, mr.transform, mesh, mr.bounds, isGroundSurfaceSheet: true, violations);
                    }
                    else if (!isWaterway && horizontalNormalChecked.Add(mr))
                    {
                        // For closed 3D structural meshes, only flag if the topmost flat face has exclusively inverted normals
                        CheckDownwardTopNormals(mapName, path, mr.transform, mesh, mr.bounds, isGroundSurfaceSheet: false, violations);
                    }
                }
            }

            private static string ComputeMeshBoundsDiscrepancy(Mesh mesh)
            {
                Vector3[] verts = mesh.vertices;
                if (verts == null || verts.Length == 0) return string.Empty;

                Vector3 min = verts[0];
                Vector3 max = verts[0];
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
                Vector3 dCenter = AbsVec(actual.center - stored.center);
                Vector3 dExt = AbsVec(actual.extents - stored.extents);
                float maxDiff = Math.Max(
                    Math.Max(dCenter.x, Math.Max(dCenter.y, dCenter.z)),
                    Math.Max(dExt.x, Math.Max(dExt.y, dExt.z)));
                if (maxDiff > BoundsToleranceMeters)
                {
                    return $"mesh.bounds drift={maxDiff:F3}m (>0.05m): stored={stored.center}/{stored.extents}, actual={actual.center}/{actual.extents}.";
                }

                return string.Empty;
            }

            private static void CheckDownwardTopNormals(
                string mapName,
                string path,
                Transform tf,
                Mesh mesh,
                Bounds worldBounds,
                bool isGroundSurfaceSheet,
                List<string> violations)
            {
                Vector3[] verts = mesh.vertices;
                if (verts == null || verts.Length < 3) return;
                bool isFlatSheet = isGroundSurfaceSheet && worldBounds.size.y < 0.08f;
                float topBandY = worldBounds.max.y - (isGroundSurfaceSheet ? 0.08f : 0.02f);
                int badTris = 0;
                int upTris = 0;
                int topTris = 0;
                Matrix4x4 l2w = tf.localToWorldMatrix;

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

                        float triAvgY = (v0.y + v1.y + v2.y) / 3f;
                        if (!isFlatSheet && triAvgY < topBandY) continue;

                        topTris++;
                        if (wn.y < -0.7f) badTris++;
                        else upTris++;
                    }
                }

                bool failed = isGroundSurfaceSheet
                    ? (topTris > 0 && badTris > 0 && (isFlatSheet ? badTris * 2 >= topTris : badTris * 4 >= topTris))
                    : (topTris > 0 && badTris > 0 && upTris == 0);
                if (failed)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "CatA5_InvertedGroundNormals",
                        path,
                        worldBounds.center,
                        $"Mesh({mesh.name})",
                        isGroundSurfaceSheet
                            ? $"Ground surface has {badTris}/{topTris} top/sheet triangles with downward-facing winding (cross.y < -0.7)."
                            : $"Closed structural mesh topmost surface has {badTris}/{topTris} exclusively downward-facing triangles (0 upward)."));
                }
            }

            public static void CheckPlayerCapsuleWalkthrough(
                Scene scene,
                string mapName,
                bool expectSkybridge,
                bool expectBoxcars,
                bool expectPipeBridges,
                List<string> violations)
            {
                Physics.SyncTransforms();

                var allTransforms = new List<Transform>(8192);
                GetAllSceneObjects(scene, allTransforms);

                int doorCount = 0;
                int gateCount = 0;
                int bridgeCount = 0;
                int skybridgeCount = 0;
                int boxcarCount = 0;
                int pipeBridgeCount = 0;
                var siloZones = new List<(Vector2 center, float radius)>();
                for (int si = 0; si < allTransforms.Count; si++)
                {
                    Transform st = allTransforms[si];
                    if (st == null || !st.gameObject.activeInHierarchy || !st.name.StartsWith("Silo_", StringComparison.Ordinal))
                        continue;
                    if (TryComputeRendererBounds(st, out Bounds sb))
                    {
                        float sr = Math.Max(sb.extents.x, sb.extents.z);
                        siloZones.Add((new Vector2(sb.center.x, sb.center.z), sr));
                    }
                }

                for (int i = 0; i < allTransforms.Count; i++)
                {
                    Transform tf = allTransforms[i];
                    if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                    string n = tf.name;

                    // 1. Doorways (DoorLeaf_F* & PoiDoor_F*)
                    if (n.StartsWith("DoorLeaf_", StringComparison.Ordinal))
                    {
                        doorCount++;
                        CheckDoorWalkthrough(mapName, tf, violations);
                    }
                    else if (n.StartsWith("PoiDoor_", StringComparison.Ordinal))
                    {
                        doorCount++;
                        CheckPoiDoorWalkthrough(mapName, tf, violations);
                    }
                    // 2. Garden / Parcel Gates: follow actual ground/terrace elevation at start & end + stepOffset
                    else if (n.StartsWith("ParcelGate_", StringComparison.Ordinal)
                        || n.StartsWith("BackGardenGate_", StringComparison.Ordinal)
                        || n.StartsWith("AllotmentFenceGate_", StringComparison.Ordinal)
                        || n.StartsWith("BlockGardenFenceGate_", StringComparison.Ordinal)
                        || n.StartsWith("Prop_GardenGate", StringComparison.OrdinalIgnoreCase))
                    {
                        gateCount++;
                        Vector3 fwd = tf.forward;
                        Vector3 baseCenter = tf.position;
                        if (TryComputeRendererBounds(tf, out Bounds gb))
                            baseCenter = new Vector3(gb.center.x, gb.min.y, gb.center.z);
                        Vector3 startPt = baseCenter - fwd * 1.15f;
                        Vector3 endPt = baseCenter + fwd * 1.15f;
                        startPt.y = SampleWalkableHeight(startPt, baseCenter.y);
                        endPt.y = SampleWalkableHeight(endPt, baseCenter.y);
                        CheckCapsuleSegment(
                            mapName,
                            "CatA6_GateBlocked",
                            GetPath(tf),
                            startPt,
                            endPt,
                            ignoreRoot: null,
                            violations,
                            allowWalkableSurfaceSlope: true);
                    }
                    // 3. Bridges: wide bridges (>= 6m) pass if at least 1 continuous lane (>= 2.0m wide) is clear
                    else if (n.StartsWith("BridgeDeck_", StringComparison.Ordinal))
                    {
                        bridgeCount++;
                        BoxCollider deck = tf.GetComponent<BoxCollider>();
                        if (deck != null)
                        {
                            float deckTopLocalY = deck.center.y + deck.size.y * 0.5f;
                            float halfLen = Math.Max(0.5f, deck.size.z * 0.5f - 0.5f);
                            if (deck.size.x >= 6.0f)
                            {
                                float maxLaneCenter = Math.Max(0.4f, deck.size.x * 0.5f - 1.35f);
                                float[] laneCenters = { -maxLaneCenter, 0f, maxLaneCenter };
                                bool anyLaneClear = false;
                                string firstFail = null;
                                for (int li = 0; li < laneCenters.Length; li++)
                                {
                                    float lc = laneCenters[li];
                                    bool laneClear = true;
                                    // Verify 2.0m continuous lane width (center ± 0.62m with r=0.38m -> 2.00m total width)
                                    float[] subOffsets = { lc - 0.62f, lc, lc + 0.62f };
                                    for (int si = 0; si < subOffsets.Length; si++)
                                    {
                                        Vector3 s = tf.TransformPoint(new Vector3(deck.center.x + subOffsets[si], deckTopLocalY, -halfLen));
                                        Vector3 e = tf.TransformPoint(new Vector3(deck.center.x + subOffsets[si], deckTopLocalY, halfLen));
                                        if (TryFindCapsuleSegmentHit(s, e, null, false, PlayerHeight, out RaycastHit bHit, out float bDist))
                                        {
                                            laneClear = false;
                                            if (firstFail == null)
                                            {
                                                firstFail = FormatViolation(
                                                    mapName,
                                                    "CatA6_BridgeBlocked",
                                                    GetPath(tf),
                                                    bHit.point,
                                                    bHit.collider.GetType().Name,
                                                    $"All lanes on wide bridge ({deck.size.x:F1}m) blocked; lane {li} hit '{GetPath(bHit.collider.transform)}' at d={bHit.distance:F2}m/{bDist:F2}m.");
                                            }
                                            break;
                                        }
                                    }

                                    if (laneClear)
                                    {
                                        anyLaneClear = true;
                                        break;
                                    }
                                }

                                if (!anyLaneClear && firstFail != null)
                                    violations.Add(firstFail);
                            }
                            else
                            {
                                Vector3 start = tf.TransformPoint(new Vector3(deck.center.x, deckTopLocalY, -halfLen));
                                Vector3 end = tf.TransformPoint(new Vector3(deck.center.x, deckTopLocalY, halfLen));
                                CheckCapsuleSegment(mapName, "CatA6_BridgeBlocked", GetPath(tf), start, end, null, violations);
                            }
                        }
                    }
                    // 4. Skybridge (Map04) — exclude grounded support piers from under-clearance probe
                    else if (n.IndexOf("Skybridge", StringComparison.OrdinalIgnoreCase) >= 0 &&
                             n.IndexOf("Pier", StringComparison.OrdinalIgnoreCase) < 0 &&
                             tf.GetComponentInChildren<Renderer>() != null)
                    {
                        skybridgeCount++;
                        if (TryComputeRendererBounds(tf, out Bounds sb))
                        {
                            Vector3 groundMid = new Vector3(sb.center.x, sb.min.y - 3.6f, sb.center.z);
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
                                groundMid = bestHit.point;
                                float clearH = sb.min.y - bestHit.point.y;
                                if (clearH < 2.2f)
                                {
                                    violations.Add(FormatViolation(
                                        mapName,
                                        "CatA6_SkybridgeLowClearance",
                                        GetPath(tf),
                                        groundMid,
                                        "Skybridge",
                                        $"Skybridge underside clearance {clearH:F2}m < 2.20m above ground."));
                                }
                            }
                        }
                    }
                    // 5. Boxcars (Map05)
                    else if (n.StartsWith("RailCar_", StringComparison.Ordinal) && n.EndsWith("_boxcar", StringComparison.OrdinalIgnoreCase))
                    {
                        boxcarCount++;
                        Transform floorTf = tf.Find("BoxcarFloor");
                        float floorTopY = floorTf != null && floorTf.TryGetComponent(out BoxCollider fbc)
                            ? floorTf.TransformPoint(new Vector3(0f, fbc.size.y * 0.5f, 0f)).y
                            : tf.position.y + 0.85f;
                        Vector3 pW = tf.TransformPoint(new Vector3(-1.15f, 0f, 0f));
                        Vector3 pE = tf.TransformPoint(new Vector3(1.15f, 0f, 0f));
                        pW.y = floorTopY;
                        pE.y = floorTopY;
                        CheckCapsuleSegment(mapName, "CatA6_BoxcarDoorwayBlocked", GetPath(tf), pW, pE, null, violations);
                    }
                    // 6. PipeBridges (Map06): Physics.CapsuleCast (r=0.38m, h=2.20m) straight underneath midpoint between portal legs
                    else if (n.StartsWith("PipeBridge_", StringComparison.Ordinal))
                    {
                        pipeBridgeCount++;
                        foreach (Transform seg in tf)
                        {
                            if (!seg.name.StartsWith("PipeBridgeSeg_", StringComparison.Ordinal)) continue;
                            Vector3 midPos = seg.position;
                            Vector2 midXZ = new Vector2(midPos.x, midPos.z);
                            bool anchoredInSilo = false;
                            for (int si = 0; si < siloZones.Count; si++)
                            {
                                if (Vector2.Distance(midXZ, siloZones[si].center) < siloZones[si].radius + 0.6f)
                                {
                                    anchoredInSilo = true;
                                    break;
                                }
                            }
                            if (anchoredInSilo) continue;

                            if (!Physics.Raycast(midPos + Vector3.up * 2.5f, Vector3.down, out RaycastHit gHit, 8.0f, ~0, QueryTriggerInteraction.Ignore))
                                continue;
                            float groundY = gHit.point.y;
                            Vector3 rightAxis = seg.right;
                            Vector3 s = new Vector3(midPos.x, groundY, midPos.z) - rightAxis * 1.4f;
                            Vector3 e = new Vector3(midPos.x, groundY, midPos.z) + rightAxis * 1.4f;
                            if (TryFindCapsuleSegmentHit(s, e, null, true, 2.20f, out RaycastHit hit, out float dist))
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "CatA6_PipeBridgeLowClearance",
                                    GetPath(seg),
                                    hit.point,
                                    hit.collider.GetType().Name,
                                    $"Under-span CapsuleCast (r=0.38m, h=2.20m) hit '{GetPath(hit.collider.transform)}' at d={hit.distance:F2}m/{dist:F2}m."));
                            }
                        }
                    }
                }

                // 7. PlayerSpawns & ExfilZones
                List<Vector3> spawns = ExtractPlayerSpawns(scene);
                for (int i = 0; i < spawns.Count; i++)
                {
                    Vector3 sp = spawns[i];
                    if (!Physics.Raycast(sp + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 3.0f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatA6_SpawnNotGrounded",
                            $"PlayerSpawn_{i}",
                            sp,
                            "LargeMapWorldRuntime",
                            "No solid ground collider within 3.0m below PlayerSpawn."));
                    }
                    else
                    {
                        CheckCapsuleOverlap(mapName, "CatA6_SpawnBlocked", $"PlayerSpawn_{i}", hit.point, violations);
                    }
                }

                var monoList = new List<MonoBehaviour>(256);
                GetAllSceneObjects(scene, monoList);
                for (int i = 0; i < monoList.Count; i++)
                {
                    MonoBehaviour mb = monoList[i];
                    if (mb == null || !mb.gameObject.activeInHierarchy) continue;
                    string tn = mb.GetType().Name;
                    if (!string.Equals(tn, "ExtractionZoneBehaviour", StringComparison.Ordinal) &&
                        !mb.gameObject.name.StartsWith("ExfilZone_", StringComparison.Ordinal))
                        continue;

                    Vector3 ep = mb.transform.position;
                    if (!Physics.Raycast(ep + Vector3.up * 1.5f, Vector3.down, out RaycastHit eHit, 3.5f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatA6_ExfilNotGrounded",
                            GetPath(mb.transform),
                            ep,
                            tn,
                            "No solid ground collider within 3.5m below ExfilZone center."));
                    }
                    else
                    {
                        CheckCapsuleOverlap(mapName, "CatA6_ExfilBlocked", GetPath(mb.transform), eHit.point, violations);
                    }
                }

                Assert.That(doorCount, Is.GreaterThan(0), $"[{mapName}] [CatA6] Expected at least 1 DoorLeaf_* or PoiDoor_* in scene.");
                if (expectSkybridge) Assert.That(skybridgeCount, Is.GreaterThan(0), $"[{mapName}] [CatA6] Expected Skybridge in scene.");
                if (expectBoxcars) Assert.That(boxcarCount, Is.GreaterThan(0), $"[{mapName}] [CatA6] Expected walkable boxcar in scene.");
                if (expectPipeBridges) Assert.That(pipeBridgeCount, Is.GreaterThan(0), $"[{mapName}] [CatA6] Expected PipeBridge in scene.");
            }

            private static void CheckDoorWalkthrough(string mapName, Transform leaf, List<string> violations)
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
                    {
                        break;
                    }
                    bldRoot = bldRoot.parent;
                }
                if (bldRoot == null) return;

                Quaternion edgeRot = Quaternion.Euler(0f, edgeRotY, 0f);
                Vector3 worldTan = bldRoot.TransformDirection(edgeRot * Vector3.right).normalized;
                Vector3 worldNorm = bldRoot.TransformDirection(edgeRot * Vector3.forward).normalized;
                Vector3 rayOrigin = leaf.position + Vector3.up * 1.15f;

                float distR = RaycastWallJamb(rayOrigin, worldTan, 1.90f, bldRoot);
                float distL = RaycastWallJamb(rayOrigin, -worldTan, 1.90f, bldRoot);
                if (distR > 1.85f || distL > 1.85f) return;

                bool hingeRight = distR < distL;
                Vector3 center = leaf.position + worldTan * (hingeRight ? -0.73f : 0.73f);
                CheckCapsuleSegment(
                    mapName,
                    "CatA6_DoorBlocked",
                    GetPath(leaf),
                    center - worldNorm * 1.05f,
                    center + worldNorm * 1.05f,
                    ignoreRoot: null,
                    violations);
            }

            private static void CheckPoiDoorWalkthrough(string mapName, Transform doorRoot, List<string> violations)
            {
                Vector3 worldNorm = doorRoot.forward.normalized;
                CheckCapsuleSegment(
                    mapName,
                    "CatA6_DoorBlocked",
                    GetPath(doorRoot),
                    doorRoot.position - worldNorm * 1.05f,
                    doorRoot.position + worldNorm * 1.05f,
                    ignoreRoot: null,
                    violations);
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
                        || hn.StartsWith("V6_ExtWall", StringComparison.Ordinal)
                        || hn.StartsWith("V6_IntWall", StringComparison.Ordinal)
                        || hn.StartsWith("ExtWall_", StringComparison.Ordinal)
                        || hn.StartsWith("IntWall_", StringComparison.Ordinal);
                    if (!isWall && c.transform.parent != null)
                    {
                        string pn = c.transform.parent.name;
                        isWall = pn.StartsWith("ExtWall_", StringComparison.Ordinal)
                            || pn.StartsWith("IntWall_", StringComparison.Ordinal);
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
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestY = hits[i].point.y;
                        }
                    }
                }

                return bestY;
            }

            private static bool TryFindCapsuleSegmentHit(
                Vector3 baseStart,
                Vector3 baseEnd,
                Transform ignoreRoot,
                bool allowWalkableSurfaceSlope,
                float capsuleHeight,
                out RaycastHit blockingHit,
                out float totalDist)
            {
                blockingHit = default;
                Vector3 delta = baseEnd - baseStart;
                totalDist = delta.magnitude;
                if (totalDist < 0.05f) return false;
                Vector3 dir = delta / totalDist;

                Vector3 p1 = baseStart + Vector3.up * (PlayerStepOffset + PlayerRadius);
                Vector3 p2 = baseStart + Vector3.up * Math.Max(PlayerStepOffset + PlayerRadius + 0.05f, capsuleHeight - PlayerRadius);
                float maxAllowedSurfaceY = Math.Max(baseStart.y, baseEnd.y) + PlayerStepOffset;

                RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, PlayerRadius, dir, totalDist, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider c = hits[i].collider;
                    if (c == null || c.isTrigger || c is TerrainCollider || c is CharacterController) continue;
                    if (ignoreRoot != null && c.transform.IsChildOf(ignoreRoot)) continue;
                    string cn = c.gameObject.name;
                    if (cn.StartsWith("BoxcarFloor", StringComparison.Ordinal) ||
                        cn.StartsWith("BridgeDeck_", StringComparison.Ordinal) ||
                        cn.StartsWith("BridgeRamp_", StringComparison.Ordinal) ||
                        cn.StartsWith("HelipadDeck", StringComparison.Ordinal) ||
                        cn.StartsWith("HelipadRamp", StringComparison.Ordinal))
                        continue;

                    if (allowWalkableSurfaceSlope &&
                        IsWalkableSurfaceColliderName(cn) &&
                        hits[i].normal.y > 0.65f &&
                        hits[i].point.y <= maxAllowedSurfaceY)
                        continue;

                    blockingHit = hits[i];
                    return true;
                }

                return false;
            }

            private static void CheckCapsuleSegment(
                string mapName,
                string category,
                string path,
                Vector3 baseStart,
                Vector3 baseEnd,
                Transform ignoreRoot,
                List<string> violations,
                bool allowWalkableSurfaceSlope = false)
            {
                if (TryFindCapsuleSegmentHit(baseStart, baseEnd, ignoreRoot, allowWalkableSurfaceSlope, PlayerHeight, out RaycastHit hit, out float dist))
                {
                    violations.Add(FormatViolation(
                        mapName,
                        category,
                        path,
                        hit.point,
                        hit.collider.GetType().Name,
                        $"Player capsule (r={PlayerRadius:F2}, h={PlayerHeight:F2}) hit '{GetPath(hit.collider.transform)}' at d={hit.distance:F2}m/{dist:F2}m."));
                }
            }

            private static void CheckCapsuleOverlap(
                string mapName,
                string category,
                string path,
                Vector3 groundPos,
                List<string> violations)
            {
                Vector3 p1 = groundPos + Vector3.up * (PlayerStepOffset + PlayerRadius);
                Vector3 p2 = groundPos + Vector3.up * (PlayerHeight - PlayerRadius);
                Collider[] cols = Physics.OverlapCapsule(p1, p2, PlayerRadius, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < cols.Length; i++)
                {
                    Collider c = cols[i];
                    if (c == null || c.isTrigger || c is TerrainCollider || c is CharacterController) continue;
                    violations.Add(FormatViolation(
                        mapName,
                        category,
                        path,
                        groundPos,
                        c.GetType().Name,
                        $"Player capsule overlaps '{GetPath(c.transform)}' at spawn/exfil point."));
                    return;
                }
            }

            public static void CheckShadersMaterialsPrimitivesProbesAndLods(
                Scene scene,
                string mapName,
                bool isRaidMap,
                List<string> violations)
            {
                var renderers = new List<Renderer>(8192);
                GetAllSceneObjects(scene, renderers);

                for (int i = 0; i < renderers.Count; i++)
                {
                    Renderer r = renderers[i];
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer) continue;
                    if (string.Equals(r.GetType().Name, "PanelRenderer", StringComparison.Ordinal)) continue;

                    string path = GetPath(r.transform);
                    string name = r.gameObject.name;

                    if (r is MeshRenderer mr)
                    {
                        MeshFilter mf = mr.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            string mn = mf.sharedMesh.name ?? string.Empty;
                            bool isUnityDefault = string.Equals(AssetDatabase.GetAssetPath(mf.sharedMesh), "Library/unity default resources", StringComparison.OrdinalIgnoreCase);
                            bool isExactPrimitive = false;
                            for (int pi = 0; pi < PrimitiveMeshNames.Length; pi++)
                            {
                                if (string.Equals(mn, PrimitiveMeshNames[pi], StringComparison.OrdinalIgnoreCase))
                                {
                                    isExactPrimitive = true;
                                    break;
                                }
                            }
                            if (isUnityDefault && isExactPrimitive && !HasAncestorToken(mr.transform, PrimitiveWhitelistTokens))
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "CatB_UnityPrimitive",
                                    path,
                                    mr.bounds.center,
                                    $"MeshFilter({mn})",
                                    "Visible default Unity primitive mesh in production scene."));
                            }
                        }
                    }

                    Material[] mats = r.sharedMaterials;
                    if (mats == null || mats.Length == 0)
                    {
                        violations.Add(FormatViolation(mapName, "CatB_NullMaterial", path, r.bounds.center, r.GetType().Name, "Renderer has empty sharedMaterials."));
                        continue;
                    }

                    bool isInterior = HasAncestorToken(r.transform, new[] { "IntWall_", "V6_IntWall", "DoorLeaf_", "PoiDoor_", "InteriorProps", "InteriorLoot" })
                        || name.StartsWith("Floor_", StringComparison.Ordinal)
                        || name.StartsWith("V6_Floor", StringComparison.Ordinal)
                        || name.StartsWith("Ceiling_", StringComparison.Ordinal)
                        || name.StartsWith("V6_Ceiling", StringComparison.Ordinal);
                    bool isPoliceVehicle = HasAncestorToken(r.transform, new[] { "Police", "Polizei", "RTW" });
                    bool isLargePaved = name.StartsWith("PavedZone_", StringComparison.Ordinal)
                        && (r.bounds.size.x * r.bounds.size.z > 40f || Math.Max(r.bounds.size.x, r.bounds.size.z) > 8f);
                    bool isVehicle = IsUnderVehicleRoot(r.transform);

                    for (int mi = 0; mi < mats.Length; mi++)
                    {
                        Material m = mats[mi];
                        if (m == null)
                        {
                            violations.Add(FormatViolation(mapName, "CatB_NullMaterial", path, r.bounds.center, r.GetType().Name, $"Material slot {mi} is null."));
                            continue;
                        }

                        if (m.shader == null || string.Equals(m.shader.name, "Hidden/InternalErrorShader", StringComparison.Ordinal))
                        {
                            violations.Add(FormatViolation(mapName, "CatB_ErrorShader", path, r.bounds.center, m.name, "Material uses Hidden/InternalErrorShader or null shader."));
                        }

                        // Detect broken serialized texture references (non-zero fileID pointing to missing asset)
                        CheckBrokenTextureRefs(mapName, path, r.bounds.center, m, violations);

                        if (!isRaidMap) continue;

                        if (string.Equals(m.name, "Mat_CarBodyPoliceBlue", StringComparison.OrdinalIgnoreCase) && !isPoliceVehicle)
                        {
                            violations.Add(FormatViolation(mapName, "CatB_WrongPoliceMat", path, r.bounds.center, m.name, "Mat_CarBodyPoliceBlue used outside police/emergency vehicle."));
                        }

                        if (string.Equals(m.name, "Mat_WoodWeathered", StringComparison.OrdinalIgnoreCase) && isInterior &&
                            name.IndexOf("Boarded", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            violations.Add(FormatViolation(mapName, "CatB_WoodWeatheredInterior", path, r.bounds.center, m.name, "Exterior fence material Mat_WoodWeathered used inside interior."));
                        }

                        if (string.Equals(m.name, "Mat_V4_Sidewalk_Weathered", StringComparison.OrdinalIgnoreCase) && isLargePaved)
                        {
                            violations.Add(FormatViolation(mapName, "CatB_SidewalkMatOnPavedZone", path, r.bounds.center, m.name, "Mat_V4_Sidewalk_Weathered used on large PavedZone_*_3D."));
                        }
                    }

                    if (isRaidMap && isVehicle)
                    {
                        uint mask = r.renderingLayerMask;
                        if ((mask & VehicleLayerMask) == 0u || (mask & DecalLayerMask) != 0u)
                        {
                            violations.Add(FormatViolation(
                                mapName,
                                "CatB_VehicleLayerMask",
                                path,
                                r.bounds.center,
                                "Renderer",
                                $"Vehicle renderingLayerMask=0x{mask:X} (expected VehicleMask bit 3 set and Decal bit 0 cleared)."));
                        }
                    }
                }

                // ReflectionProbes
                var probes = new List<ReflectionProbe>(64);
                GetAllSceneObjects(scene, probes);
                for (int i = 0; i < probes.Count; i++)
                {
                    ReflectionProbe rp = probes[i];
                    if (rp == null || !rp.enabled || !rp.gameObject.activeInHierarchy) continue;
                    bool unbaked = (rp.mode == UnityEngine.Rendering.ReflectionProbeMode.Baked && rp.bakedTexture == null)
                        || (rp.mode == UnityEngine.Rendering.ReflectionProbeMode.Custom && rp.customBakedTexture == null);
                    if (unbaked)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatB_UnbakedReflectionProbe",
                            GetPath(rp.transform),
                            rp.transform.position,
                            $"ReflectionProbe({rp.mode})",
                            "ReflectionProbe has null baked/customBaked cubemap texture (black reflections)."));
                    }
                }

                // Main Camera farClipPlane
                if (isRaidMap)
                {
                    var cams = new List<Camera>(8);
                    GetAllSceneObjects(scene, cams);
                    for (int i = 0; i < cams.Count; i++)
                    {
                        Camera c = cams[i];
                        if (c != null && c.gameObject.activeInHierarchy && (c.CompareTag("MainCamera") || string.Equals(c.name, "Main Camera", StringComparison.Ordinal)))
                        {
                            if (c.farClipPlane < 650f)
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "CatB_CameraFarClip",
                                    GetPath(c.transform),
                                    c.transform.position,
                                    "Camera",
                                    $"Main Camera farClipPlane={c.farClipPlane:F1}m < 650m."));
                            }
                        }
                    }
                }

                // LODGroups
                var lodGroups = new List<LODGroup>(1024);
                GetAllSceneObjects(scene, lodGroups);
                for (int i = 0; i < lodGroups.Count; i++)
                {
                    LODGroup lg = lodGroups[i];
                    if (lg == null || !lg.enabled || !lg.gameObject.activeInHierarchy) continue;
                    LOD[] lods = lg.GetLODs();
                    if (lods == null || lods.Length == 0)
                    {
                        violations.Add(FormatViolation(mapName, "CatB_BrokenLodGroup", GetPath(lg.transform), lg.transform.position, "LODGroup", "LODGroup has 0 LOD levels."));
                        continue;
                    }

                    bool hasLod0Rend = false;
                    if (lods[0].renderers != null)
                    {
                        for (int ri = 0; ri < lods[0].renderers.Length; ri++)
                        {
                            if (lods[0].renderers[ri] != null) { hasLod0Rend = true; break; }
                        }
                    }
                    if (!hasLod0Rend)
                    {
                        violations.Add(FormatViolation(mapName, "CatB_BrokenLodGroup", GetPath(lg.transform), lg.transform.position, "LODGroup", "LOD0 has no assigned renderers."));
                    }

                    for (int li = 1; li < lods.Length; li++)
                    {
                        if (lods[li].screenRelativeTransitionHeight >= lods[li - 1].screenRelativeTransitionHeight)
                        {
                            violations.Add(FormatViolation(
                                mapName,
                                "CatB_BrokenLodGroup",
                                GetPath(lg.transform),
                                lg.transform.position,
                                "LODGroup",
                                $"LOD{li} transitionHeight={lods[li].screenRelativeTransitionHeight:F3} >= LOD{li - 1}={lods[li - 1].screenRelativeTransitionHeight:F3}."));
                        }
                    }
                }
            }

            private static void CheckBrokenTextureRefs(
                string mapName,
                string path,
                Vector3 pos,
                Material mat,
                List<string> violations)
            {
                var so = new SerializedObject(mat);
                SerializedProperty texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
                if (texEnvs == null || !texEnvs.isArray) return;
                for (int i = 0; i < texEnvs.arraySize; i++)
                {
                    SerializedProperty entry = texEnvs.GetArrayElementAtIndex(i);
                    SerializedProperty texProp = entry.FindPropertyRelative("second.m_Texture");
                    if (texProp == null) continue;
                    if (texProp.objectReferenceValue == null)
                    {
                        SerializedProperty fileIdProp = texProp.FindPropertyRelative("m_FileID");
                        if (fileIdProp != null && fileIdProp.longValue != 0)
                        {
                            string slotName = entry.FindPropertyRelative("first")?.stringValue ?? $"slot_{i}";
                            violations.Add(FormatViolation(
                                mapName,
                                "CatB_BrokenTextureRef",
                                path,
                                pos,
                                mat.name,
                                $"Missing texture asset reference in property '{slotName}'."));
                        }
                    }
                }
            }

            private static bool IsUnderVehicleRoot(Transform t)
            {
                Transform cur = t;
                while (cur != null)
                {
                    string n = cur.name;
                    if (n.StartsWith("DrivewayCar_", StringComparison.Ordinal) ||
                        n.StartsWith("CurbParkedCar_", StringComparison.Ordinal) ||
                        n.StartsWith("LotVehicle_", StringComparison.Ordinal) ||
                        n.StartsWith("VignetteVeh_", StringComparison.Ordinal) ||
                        n.IndexOf("Prop_Veh_", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                    cur = cur.parent;
                }

                return false;
            }

            public static void CheckRaidVisualDetails(Scene scene, string mapName, WorldMasterSummary world, List<string> violations)
            {
                var allTransforms = new List<Transform>(8192);
                GetAllSceneObjects(scene, allTransforms);

                var moduleOccupancy = new Dictionary<string, string>(4096, StringComparer.Ordinal);
                var wallBounds = new List<Bounds>(4096);
                var cornerPositions = new List<Vector2>(1024);
                var ivies = new List<Transform>(512);
                var downspouts = new List<Transform>(256);

                for (int i = 0; i < allTransforms.Count; i++)
                {
                    Transform t = allTransforms[i];
                    if (t == null || !t.gameObject.activeInHierarchy) continue;
                    string n = t.name;

                    if (n.StartsWith("ExtWall_", StringComparison.Ordinal) || n.StartsWith("V6_ExtWall", StringComparison.Ordinal))
                    {
                        Renderer r = t.GetComponentInChildren<Renderer>(false);
                        if (r != null) wallBounds.Add(r.bounds);
                    }
                    else if (n.StartsWith("Corner_", StringComparison.Ordinal))
                    {
                        cornerPositions.Add(new Vector2(t.position.x, t.position.z));
                        Renderer r = t.GetComponentInChildren<Renderer>(false);
                        if (r != null) wallBounds.Add(r.bounds);
                    }
                    else if (n.StartsWith("ApocIvy_", StringComparison.Ordinal))
                    {
                        ivies.Add(t);
                    }
                    else if (n.StartsWith("Downspout_", StringComparison.Ordinal))
                    {
                        downspouts.Add(t);
                    }

                    // Coplanar Z-fighting duplicate detector for modular wall/floor/roof/ceiling pieces
                    if (n.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                        n.StartsWith("IntWall_", StringComparison.Ordinal) ||
                        n.StartsWith("Floor_", StringComparison.Ordinal) ||
                        n.StartsWith("Ceiling_", StringComparison.Ordinal) ||
                        n.StartsWith("Roof_", StringComparison.Ordinal))
                    {
                        // Skip Floor_0 / Floor_1 structural container nodes without MeshRenderer
                        if (t.GetComponent<MeshRenderer>() == null) continue;
                        string prefix = n.Substring(0, n.IndexOf('_'));
                        Vector3 p = t.position;
                        int qx = Mathf.RoundToInt(p.x * 100f);
                        int qy = Mathf.RoundToInt(p.y * 100f);
                        int qz = Mathf.RoundToInt(p.z * 100f);
                        int qYaw = (Mathf.RoundToInt(t.eulerAngles.y / 5f) * 5) % 360;
                        string key = $"{prefix}|{qx}|{qy}|{qz}|{qYaw}";
                        if (moduleOccupancy.TryGetValue(key, out string existingPath))
                        {
                            violations.Add(FormatViolation(
                                mapName,
                                "CatB_DuplicateModuleZFighting",
                                GetPath(t),
                                p,
                                prefix,
                                $"Coplanar duplicate matches '{existingPath}' (same pos & yaw)."));
                        }
                        else
                        {
                            moduleOccupancy[key] = GetPath(t);
                        }
                    }
                }

                // Floating ApocIvy & Downspout checks (Issue #128 generalized to ALL 6 maps)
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
                    {
                        violations.Add(FormatViolation(mapName, "CatB_FloatingIvy", GetPath(ivy), p, "ApocIvy", $"Ivy is {best:F2}m (>0.45m) from nearest exterior wall/corner."));
                    }
                }

                for (int i = 0; i < downspouts.Count; i++)
                {
                    Transform ds = downspouts[i];
                    Vector2 dp = new Vector2(ds.position.x, ds.position.z);
                    float bestSq = float.MaxValue;
                    for (int ci = 0; ci < cornerPositions.Count; ci++)
                    {
                        float dSq = (dp - cornerPositions[ci]).sqrMagnitude;
                        if (dSq < bestSq) bestSq = dSq;
                    }
                    float best = Mathf.Sqrt(bestSq);
                    if (best > 0.35f)
                    {
                        violations.Add(FormatViolation(mapName, "CatB_FloatingDownspout", GetPath(ds), ds.position, "Downspout", $"Downspout is {best:F2}m (>0.35m) from nearest Corner pillar."));
                    }
                }

                // Closed buildings roof/ceiling cap check
                GameObject env = GameObject.Find("Environment");
                if (env != null)
                {
                    Transform wn = env.transform.Find("WalkableNeighborhood");
                    if (wn != null)
                    {
                        foreach (Transform bld in wn)
                        {
                            if (!bld.name.StartsWith("Walkable_", StringComparison.Ordinal)) continue;
                            bool hasRoofOrCeil = false;
                            foreach (Transform ch in bld.GetComponentsInChildren<Transform>(false))
                            {
                                string cn = ch.name;
                                if (cn.StartsWith("Roof", StringComparison.Ordinal) ||
                                    cn.StartsWith("CombinedShell_Roof", StringComparison.Ordinal) ||
                                    cn.StartsWith("CombinedShell_Ceiling", StringComparison.Ordinal) ||
                                    cn.StartsWith("V6_Roof", StringComparison.Ordinal) ||
                                    cn.StartsWith("V6_Ceiling", StringComparison.Ordinal) ||
                                    cn.StartsWith("Ceiling_", StringComparison.Ordinal))
                                {
                                    if (ch.GetComponentInChildren<MeshRenderer>(false) != null)
                                    {
                                        hasRoofOrCeil = true;
                                        break;
                                    }
                                }
                            }
                            if (!hasRoofOrCeil)
                            {
                                violations.Add(FormatViolation(mapName, "CatB_MissingRoofCap", GetPath(bld), bld.position, "Building", "Closed walkable building has no active Roof/Ceiling MeshRenderer."));
                            }
                        }
                    }
                }

                // 3G-POI vertical coverage check for InteriorVolume_* and ReflProbe_Interior_*
                if (world != null)
                {
                    Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
                    var zonesByPoi = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
                    var monos = new List<MonoBehaviour>(256);
                    GetAllSceneObjects(scene, monos);
                    for (int i = 0; i < monos.Count; i++)
                    {
                        MonoBehaviour mb = monos[i];
                        if (mb == null || !string.Equals(mb.GetType().Name, "BuildingEnemySpawnZone", StringComparison.Ordinal)) continue;
                        var so = new SerializedObject(mb);
                        string bid = so.FindProperty("_buildingId")?.stringValue ?? string.Empty;
                        string norm = ContractService.NormalizePoiId(bid);
                        if (!string.IsNullOrEmpty(norm) && !zonesByPoi.ContainsKey(norm))
                            zonesByPoi[norm] = mb.transform;
                    }

                    for (int i = 0; i < world.Pois.Count; i++)
                    {
                        PoiFootprintDef poi = world.Pois[i];
                        if (poi.FloorsPlanned < 3) continue;

                        string normPoi = ContractService.NormalizePoiId(poi.Id);
                        float buildingFloorY = terrain != null
                            ? terrain.SampleHeight(new Vector3(poi.Center.x, 0f, poi.Center.y))
                            : 0f;
                        if (zonesByPoi.TryGetValue(normPoi, out Transform bldTf))
                            buildingFloorY = bldTf.position.y;
                        float requiredMaxY = buildingFloorY + 10.2f;

                        string volName = $"InteriorVolume_{poi.Id}";
                        string probeName = $"ReflProbe_Interior_{poi.Id}";
                        Transform volTf = null;
                        Transform probeTf = null;
                        for (int t = 0; t < allTransforms.Count; t++)
                        {
                            Transform cand = allTransforms[t];
                            if (cand == null || !cand.gameObject.activeInHierarchy) continue;
                            if (string.Equals(cand.name, volName, StringComparison.Ordinal)) volTf = cand;
                            else if (string.Equals(cand.name, probeName, StringComparison.Ordinal)) probeTf = cand;
                        }

                        if (volTf == null || !volTf.TryGetComponent(out Collider volCol))
                        {
                            violations.Add(FormatViolation(
                                mapName, "CatB_3GVolumeMissing", volName,
                                new Vector3(poi.Center.x, buildingFloorY, poi.Center.y),
                                "Volume", $"3G-POI '{poi.Id}' ({poi.FloorsPlanned}F) missing '{volName}' with Collider."));
                        }
                        else if (volCol.bounds.max.y < requiredMaxY)
                        {
                            violations.Add(FormatViolation(
                                mapName, "CatB_3GVolumeTooLow", GetPath(volTf),
                                volCol.bounds.center, "Volume",
                                $"3G-POI '{poi.Id}' InteriorVolume max.y={volCol.bounds.max.y:F2}m < {requiredMaxY:F2}m (floorY={buildingFloorY:F2}m + 10.2m)."));
                        }

                        if (probeTf == null || !probeTf.TryGetComponent(out ReflectionProbe rp))
                        {
                            violations.Add(FormatViolation(
                                mapName, "CatB_3GProbeMissing", probeName,
                                new Vector3(poi.Center.x, buildingFloorY, poi.Center.y),
                                "ReflectionProbe", $"3G-POI '{poi.Id}' ({poi.FloorsPlanned}F) missing '{probeName}'."));
                        }
                        else
                        {
                            float rpMaxY = rp.transform.TransformPoint(rp.center + new Vector3(0f, rp.size.y * 0.5f, 0f)).y;
                            if (rpMaxY < requiredMaxY)
                            {
                                violations.Add(FormatViolation(
                                    mapName, "CatB_3GProbeTooLow", GetPath(probeTf),
                                    rp.transform.position, "ReflectionProbe",
                                    $"3G-POI '{poi.Id}' ReflProbe_Interior max.y={rpMaxY:F2}m < {requiredMaxY:F2}m (floorY={buildingFloorY:F2}m + 10.2m)."));
                            }
                        }
                    }
                }
            }

            public static void CheckMissingScriptsBrokenPrefabsAndSingletons(
                Scene scene,
                string mapName,
                List<string> violations)
            {
                var gos = new List<GameObject>(8192);
                GetAllSceneGameObjects(scene, gos);

                var activeAudioListeners = new List<AudioListener>();
                var activeEventSystems = new List<Behaviour>();

                for (int i = 0; i < gos.Count; i++)
                {
                    GameObject go = gos[i];
                    if (go == null) continue;

                    int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
                    if (missing > 0)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatC_MissingScript",
                            GetPath(go.transform),
                            go.transform.position,
                            "GameObject",
                            $"Has {missing} missing script component(s)."));
                    }

                    if (PrefabUtility.GetPrefabInstanceStatus(go) == PrefabInstanceStatus.MissingAsset &&
                        PrefabUtility.GetOutermostPrefabInstanceRoot(go) == go)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatC_BrokenPrefab",
                            GetPath(go.transform),
                            go.transform.position,
                            "PrefabInstance",
                            "PrefabInstanceStatus.MissingAsset."));
                    }

                    if (go.activeInHierarchy)
                    {
                        AudioListener al = go.GetComponent<AudioListener>();
                        if (al != null && al.enabled) activeAudioListeners.Add(al);
                        Component[] comps = go.GetComponents<Component>();
                        for (int ci = 0; ci < comps.Length; ci++)
                        {
                            if (comps[ci] is Behaviour b && b.enabled && string.Equals(b.GetType().Name, "EventSystem", StringComparison.Ordinal))
                            {
                                activeEventSystems.Add(b);
                            }
                        }
                    }
                }

                if (activeAudioListeners.Count > 1)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "CatC_DuplicateAudioListener",
                        GetPath(activeAudioListeners[1].transform),
                        activeAudioListeners[1].transform.position,
                        "AudioListener",
                        $"Found {activeAudioListeners.Count} active AudioListeners in scene."));
                }

                if (activeEventSystems.Count > 1)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "CatC_DuplicateEventSystem",
                        GetPath(activeEventSystems[1].transform),
                        activeEventSystems[1].transform.position,
                        "EventSystem",
                        $"Found {activeEventSystems.Count} active EventSystems in scene."));
                }
            }

            public static void CheckNavMeshContractsExfilsAndLoot(
                Scene scene,
                string mapName,
                string sectorId,
                List<string> violations)
            {
                // 1. NavMeshSurface at root sibling index 0
                GameObject[] roots = scene.GetRootGameObjects();
                Transform navRoot = null;
                for (int i = 0; i < roots.Length; i++)
                {
                    Component[] comps = roots[i].GetComponents<Component>();
                    for (int c = 0; c < comps.Length; c++)
                    {
                        if (comps[c] != null && string.Equals(comps[c].GetType().Name, "NavMeshSurface", StringComparison.Ordinal))
                        {
                            navRoot = roots[i].transform;
                            break;
                        }
                    }
                    if (navRoot != null) break;
                }

                if (navRoot == null)
                {
                    violations.Add(FormatViolation(mapName, "CatC_NavMeshSurfaceOrder", "<scene>", Vector3.zero, "NavMeshSurface", "Missing root NavMeshSurface GameObject."));
                }
                else if (navRoot.GetSiblingIndex() != 0)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "CatC_NavMeshSurfaceOrder",
                        navRoot.name,
                        navRoot.position,
                        "NavMeshSurface",
                        $"Root NavMeshSurface is at sibling index {navRoot.GetSiblingIndex()} (expected 0)."));
                }

                List<Vector3> spawns = ExtractPlayerSpawns(scene);
                var sampledSpawns = new List<Vector3>(spawns.Count);
                for (int si = 0; si < spawns.Count; si++)
                {
                    if (NavMesh.SamplePosition(spawns[si], out NavMeshHit spNavHit, 4.0f, NavMesh.AllAreas))
                        sampledSpawns.Add(spNavHit.position);
                }

                // 2. VisitPoi objectives from contracts.json
                var zoneByPoiId = new Dictionary<string, List<MonoBehaviour>>(StringComparer.OrdinalIgnoreCase);
                var monos = new List<MonoBehaviour>(1024);
                GetAllSceneObjects(scene, monos);
                for (int i = 0; i < monos.Count; i++)
                {
                    MonoBehaviour mb = monos[i];
                    if (mb == null) continue;
                    string tn = mb.GetType().Name;
                    if (!string.Equals(tn, "BuildingEnemySpawnZone", StringComparison.Ordinal)) continue;
                    var so = new SerializedObject(mb);
                    string bldId = so.FindProperty("_buildingId")?.stringValue ?? string.Empty;
                    string norm = ContractService.NormalizePoiId(bldId);
                    if (string.IsNullOrEmpty(norm)) continue;
                    if (!zoneByPoiId.TryGetValue(norm, out List<MonoBehaviour> list))
                    {
                        list = new List<MonoBehaviour>();
                        zoneByPoiId[norm] = list;
                    }
                    list.Add(mb);
                }

                List<string> expectedPois = LoadContractVisitPoisForSector(sectorId);
                for (int i = 0; i < expectedPois.Count; i++)
                {
                    string targetPoi = ContractService.NormalizePoiId(expectedPois[i]);
                    if (!zoneByPoiId.TryGetValue(targetPoi, out List<MonoBehaviour> matches) || matches.Count == 0)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatC_MissingContractPoi",
                            targetPoi,
                            Vector3.zero,
                            "contracts.json",
                            $"VisitPoi objective '{targetPoi}' for {sectorId} not found in BuildingEnemySpawnZone components."));
                    }
                    else if (matches.Count > 1)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatC_DuplicateContractPoi",
                            targetPoi,
                            matches[0].transform.position,
                            "BuildingEnemySpawnZone",
                            $"VisitPoi '{targetPoi}' matched {matches.Count} duplicate zones."));
                    }
                    else
                    {
                        Vector3 pos = matches[0].transform.position;
                        if (!NavMesh.SamplePosition(pos, out NavMeshHit poiNavHit, 12.0f, NavMesh.AllAreas))
                        {
                            violations.Add(FormatViolation(
                                mapName,
                                "CatC_ContractPoiOffNavMesh",
                                GetPath(matches[0].transform),
                                pos,
                                "NavMesh",
                                $"VisitPoi '{targetPoi}' has no NavMesh within 12m."));
                        }
                        else if (sampledSpawns.Count > 0)
                        {
                            Vector3 nearestSpawn = sampledSpawns[0];
                            float bestDistSq = (nearestSpawn - poiNavHit.position).sqrMagnitude;
                            for (int si = 1; si < sampledSpawns.Count; si++)
                            {
                                float dSq = (sampledSpawns[si] - poiNavHit.position).sqrMagnitude;
                                if (dSq < bestDistSq)
                                {
                                    bestDistSq = dSq;
                                    nearestSpawn = sampledSpawns[si];
                                }
                            }

                            float straightDist = Mathf.Sqrt(bestDistSq);
                            var path = new NavMeshPath();
                            bool directComplete = NavMesh.CalculatePath(nearestSpawn, poiNavHit.position, NavMesh.AllAreas, path)
                                && path.status == NavMeshPathStatus.PathComplete;

                            bool twoLegComplete = false;
                            if (!directComplete && straightDist > 180f)
                            {
                                twoLegComplete = IsReachableViaExteriorDoor(nearestSpawn, poiNavHit.position, matches[0].transform);
                            }

                            if (!directComplete && !twoLegComplete)
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "CatC_ContractPoiUnreachable",
                                    GetPath(matches[0].transform),
                                    pos,
                                    "NavMesh",
                                    $"VisitPoi '{targetPoi}' is not PathComplete from nearest PlayerSpawn ({straightDist:F1}m away, status={path.status})."));
                            }
                        }
                    }
                }

                // 3. ExfilZones, LootContainerInteractable, RaiderOutpostChestInteractable
                for (int i = 0; i < monos.Count; i++)
                {
                    MonoBehaviour mb = monos[i];
                    if (mb == null || !mb.gameObject.activeInHierarchy) continue;
                    string tn = mb.GetType().Name;
                    bool isExfil = string.Equals(tn, "ExtractionZoneBehaviour", StringComparison.Ordinal)
                        || mb.gameObject.name.StartsWith("ExfilZone_", StringComparison.Ordinal);
                    bool isLoot = string.Equals(tn, "LootContainerInteractable", StringComparison.Ordinal)
                        || string.Equals(tn, "RaiderOutpostChestInteractable", StringComparison.Ordinal);
                    if (!isExfil && !isLoot) continue;

                    Vector3 p = mb.transform.position;
                    if (!Physics.Raycast(p + Vector3.up * 0.6f, Vector3.down, out RaycastHit gHit, 2.0f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatC_InteractableFloating",
                            GetPath(mb.transform),
                            p,
                            tn,
                            "No solid floor/ground within 1.4m below interactable/exfil."));
                    }
                    else if (p.y - gHit.point.y > 0.35f)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "CatC_InteractableFloating",
                            GetPath(mb.transform),
                            p,
                            tn,
                            $"Floating {p.y - gHit.point.y:F2}m (>0.35m) above floor/ground."));
                    }

                    if (isLoot)
                    {
                        bool anyClearSide = false;
                        for (int k = 0; k < 8; k++)
                        {
                            float ang = k * Mathf.PI * 0.25f;
                            Vector3 probe = p + new Vector3(Mathf.Cos(ang) * 1.10f, 0f, Mathf.Sin(ang) * 1.10f);
                            if (Physics.Raycast(probe + Vector3.up * 1.2f, Vector3.down, out RaycastHit sideFloor, 2.5f, ~0, QueryTriggerInteraction.Ignore))
                            {
                                Vector3 cp1 = sideFloor.point + Vector3.up * (PlayerStepOffset + PlayerRadius);
                                Vector3 cp2 = sideFloor.point + Vector3.up * (PlayerHeight - PlayerRadius);
                                if (!Physics.CheckCapsule(cp1, cp2, 0.30f, ~0, QueryTriggerInteraction.Ignore))
                                {
                                    anyClearSide = true;
                                    break;
                                }
                            }
                        }

                        if (!anyClearSide)
                        {
                            violations.Add(FormatViolation(
                                mapName,
                                "CatC_LootEnclosed",
                                GetPath(mb.transform),
                                p,
                                tn,
                                "Loot container has no unobstructed player-accessible side within 1.10m."));
                        }
                    }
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
                    if (ch == null ||
                        (!ch.name.StartsWith("DoorLeaf_F0_", StringComparison.Ordinal) &&
                         !ch.name.StartsWith("PoiDoor_F0_", StringComparison.Ordinal)) ||
                        !ch.name.EndsWith("_ExtIn", StringComparison.Ordinal))
                        continue;

                    if (!NavMesh.SamplePosition(ch.position, out NavMeshHit doorHit, 3.0f, NavMesh.AllAreas))
                        continue;

                    bool leg1Ok = NavMesh.CalculatePath(nearestSpawn, doorHit.position, NavMesh.AllAreas, leg1)
                        && leg1.status == NavMeshPathStatus.PathComplete;
                    if (!leg1Ok) continue;

                    bool leg2Ok = NavMesh.CalculatePath(doorHit.position, poiNavPos, NavMesh.AllAreas, leg2)
                        && leg2.status == NavMeshPathStatus.PathComplete;
                    if (leg2Ok) return true;
                }

                return false;
            }

            private static List<Vector3> ExtractPlayerSpawns(Scene scene)
            {
                var list = new List<Vector3>();
                var monos = new List<MonoBehaviour>(256);
                GetAllSceneObjects(scene, monos);
                for (int i = 0; i < monos.Count; i++)
                {
                    MonoBehaviour mb = monos[i];
                    if (mb == null || !string.Equals(mb.GetType().Name, "LargeMapWorldRuntime", StringComparison.Ordinal))
                        continue;
                    var so = new SerializedObject(mb);
                    SerializedProperty prop = so.FindProperty("_playerSpawns");
                    if (prop == null || !prop.isArray) continue;
                    for (int s = 0; s < prop.arraySize; s++)
                    {
                        SerializedProperty pos = prop.GetArrayElementAtIndex(s).FindPropertyRelative("Position");
                        if (pos != null) list.Add(pos.vector3Value);
                    }
                    break;
                }

                return list;
            }

            private static List<string> LoadContractVisitPoisForSector(string sectorId)
            {
                var result = new List<string>();
                const string path = "Assets/_Project/Data/contracts.json";
                if (!File.Exists(path)) return result;

                string json = File.ReadAllText(path);
                ContractCatalogConfigData catalog = JsonUtility.FromJson<ContractCatalogConfigData>(json);
                if (catalog == null) return result;

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                void ScanObjectives(List<ContractObjectiveData> objs)
                {
                    if (objs == null) return;
                    for (int i = 0; i < objs.Count; i++)
                    {
                        ContractObjectiveData o = objs[i];
                        if (o == null) continue;
                        if (!string.Equals(o.type, "VisitPoi", StringComparison.OrdinalIgnoreCase)) continue;
                        if (!string.Equals(o.sectorId, sectorId, StringComparison.OrdinalIgnoreCase)) continue;
                        if (!string.IsNullOrEmpty(o.targetId) && seen.Add(o.targetId))
                            result.Add(o.targetId);
                    }
                }

                if (catalog.storyContracts != null)
                {
                    for (int i = 0; i < catalog.storyContracts.Count; i++)
                        ScanObjectives(catalog.storyContracts[i]?.objectives);
                }

                if (catalog.repeatableTemplates != null)
                {
                    for (int i = 0; i < catalog.repeatableTemplates.Count; i++)
                        ScanObjectives(catalog.repeatableTemplates[i]?.objectives);
                }

                return result;
            }

            private static Bounds TransformWorldBoundsToLocal(Bounds wb, Transform tf)
            {
                Vector3 c = wb.center;
                Vector3 e = wb.extents;
                Vector3[] corners =
                {
                    new Vector3(c.x - e.x, c.y - e.y, c.z - e.z),
                    new Vector3(c.x + e.x, c.y - e.y, c.z - e.z),
                    new Vector3(c.x - e.x, c.y + e.y, c.z - e.z),
                    new Vector3(c.x + e.x, c.y + e.y, c.z - e.z),
                    new Vector3(c.x - e.x, c.y - e.y, c.z + e.z),
                    new Vector3(c.x + e.x, c.y - e.y, c.z + e.z),
                    new Vector3(c.x - e.x, c.y + e.y, c.z + e.z),
                    new Vector3(c.x + e.x, c.y + e.y, c.z + e.z),
                };

                Bounds local = new Bounds(tf.InverseTransformPoint(corners[0]), Vector3.zero);
                for (int i = 1; i < corners.Length; i++)
                {
                    local.Encapsulate(tf.InverseTransformPoint(corners[i]));
                }

                return local;
            }

            private static Vector3 AbsVec(Vector3 v) => new Vector3(Math.Abs(v.x), Math.Abs(v.y), Math.Abs(v.z));

            private static float DistToSegment2D(Vector2 p, Vector2 a, Vector2 b)
            {
                Vector2 ab = b - a;
                float lenSq = ab.sqrMagnitude;
                if (lenSq < 1e-6f) return Vector2.Distance(p, a);
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                return Vector2.Distance(p, a + ab * t);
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

            public static WorldMasterSummary LoadWorldMaster(string path)
            {
                var summary = new WorldMasterSummary();
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return summary;

                string text = File.ReadAllText(path);
                if (!(MiniJson.Parse(text) is Dictionary<string, object> root)) return summary;

                if (root.TryGetValue("roads", out object roadsObj) && roadsObj is List<object> roadsList)
                {
                    for (int i = 0; i < roadsList.Count; i++)
                    {
                        if (!(roadsList[i] is Dictionary<string, object> rd)) continue;
                        float roadWidth = 6f;
                        if (rd.TryGetValue("widthMeters", out object wm)) roadWidth = ToFloat(wm);
                        else if (rd.TryGetValue("width", out object w)) roadWidth = ToFloat(w);
                        var def = new RoadDef
                        {
                            Kind = rd.TryGetValue("kind", out object k) ? Convert.ToString(k, CultureInfo.InvariantCulture) : string.Empty,
                            Width = roadWidth,
                        };
                        if (rd.TryGetValue("points", out object ptsObj) && ptsObj is List<object> ptsList)
                        {
                            for (int p = 0; p < ptsList.Count; p++)
                            {
                                if (ptsList[p] is List<object> arr && arr.Count >= 2)
                                    def.Points.Add(new Vector2(ToFloat(arr[0]), ToFloat(arr[1])));
                            }
                        }
                        summary.Roads.Add(def);
                    }
                }

                if (root.TryGetValue("pois", out object poisObj) && poisObj is List<object> poisList)
                {
                    for (int i = 0; i < poisList.Count; i++)
                    {
                        if (!(poisList[i] is Dictionary<string, object> pd)) continue;
                        var def = new PoiFootprintDef
                        {
                            Id = pd.TryGetValue("id", out object id) ? Convert.ToString(id, CultureInfo.InvariantCulture) : string.Empty,
                            Tier = pd.TryGetValue("tier", out object t) ? Convert.ToString(t, CultureInfo.InvariantCulture) : string.Empty,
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
        }

        /// <summary>Minimal JSON parser for world_master.json (zero external package dependencies).</summary>
        private static class MiniJson
        {
            public static object Parse(string json)
            {
                if (string.IsNullOrEmpty(json)) return null;
                int index = 0;
                return ParseValue(json, ref index);
            }

            private static void SkipWs(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            }

            private static object ParseValue(string s, ref int i)
            {
                SkipWs(s, ref i);
                if (i >= s.Length) return null;
                char c = s[i];
                if (c == '{') return ParseObject(s, ref i);
                if (c == '[') return ParseArray(s, ref i);
                if (c == '"') return ParseString(s, ref i);
                if (c == 't' && i + 4 <= s.Length) { i += 4; return true; }
                if (c == 'f' && i + 5 <= s.Length) { i += 5; return false; }
                if (c == 'n' && i + 4 <= s.Length) { i += 4; return null; }
                return ParseNumber(s, ref i);
            }

            private static Dictionary<string, object> ParseObject(string s, ref int i)
            {
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                i++; // '{'
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == '}') { i++; break; }
                    if (s[i] == ',') { i++; continue; }
                    string key = ParseString(s, ref i);
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    dict[key] = ParseValue(s, ref i);
                }

                return dict;
            }

            private static List<object> ParseArray(string s, ref int i)
            {
                var list = new List<object>();
                i++; // '['
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == ']') { i++; break; }
                    if (s[i] == ',') { i++; continue; }
                    list.Add(ParseValue(s, ref i));
                }

                return list;
            }

            private static string ParseString(string s, ref int i)
            {
                var sb = new StringBuilder();
                i++; // '"'
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') break;
                    if (c == '\\' && i < s.Length)
                    {
                        char esc = s[i++];
                        switch (esc)
                        {
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'u':
                                if (i + 4 <= s.Length &&
                                    int.TryParse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int cp))
                                {
                                    sb.Append((char)cp);
                                    i += 4;
                                }
                                break;
                            default: sb.Append(esc); break;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }
                }

                return sb.ToString();
            }

            private static double ParseNumber(string s, ref int i)
            {
                int start = i;
                while (i < s.Length && "0123456789+-.eE".IndexOf(s[i]) >= 0) i++;
                string token = s.Substring(start, i - start);
                double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double val);
                return val;
            }
        }
    }
}
#endif
