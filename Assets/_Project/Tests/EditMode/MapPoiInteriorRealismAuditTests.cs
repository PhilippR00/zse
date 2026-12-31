#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Permanent 6-map EditMode realism audit suite covering Issues #229, #230, #231, #232,
    /// #234, #236, #239-bonus (POI room-type prop semantics), #240, and #242.
    /// Completely wrapped in #if UNITY_EDITOR with zero Game.Runtime references,
    /// zero static readonly object fields, and zero GetInstanceID() calls.
    /// </summary>
    public static class MapPoiInteriorRealismAuditTests
    {
        public readonly struct SectorAuditSpec
        {
            public readonly string MapName;
            public readonly string ScenePath;

            public SectorAuditSpec(string mapName, string scenePath)
            {
                MapName = mapName;
                ScenePath = scenePath;
            }
        }

        [TestFixture]
        public sealed class Map01_Lindenstrasse : PoiInteriorRealismAuditBase
        {
            protected override SectorAuditSpec Spec => new SectorAuditSpec(
                "Map01_Lindenstrasse",
                "Assets/_Project/Scenes/Map01_Lindenstrasse.unity");
        }

        [TestFixture]
        public sealed class Map02_Altstadt : PoiInteriorRealismAuditBase
        {
            protected override SectorAuditSpec Spec => new SectorAuditSpec(
                "Map02_Altstadt",
                "Assets/_Project/Scenes/Map02_Altstadt.unity");
        }

        [TestFixture]
        public sealed class Map03_Klaerwerk : PoiInteriorRealismAuditBase
        {
            protected override SectorAuditSpec Spec => new SectorAuditSpec(
                "Map03_Klaerwerk",
                "Assets/_Project/Scenes/Map03_Klaerwerk.unity");
        }

        [TestFixture]
        public sealed class Map04_Klinik : PoiInteriorRealismAuditBase
        {
            protected override SectorAuditSpec Spec => new SectorAuditSpec(
                "Map04_Klinik",
                "Assets/_Project/Scenes/Map04_Klinik.unity");
        }

        [TestFixture]
        public sealed class Map05_Bahnhof : PoiInteriorRealismAuditBase
        {
            protected override SectorAuditSpec Spec => new SectorAuditSpec(
                "Map05_Bahnhof",
                "Assets/_Project/Scenes/Map05_Bahnhof.unity");
        }

        [TestFixture]
        public sealed class Map06_Chemiepark : PoiInteriorRealismAuditBase
        {
            protected override SectorAuditSpec Spec => new SectorAuditSpec(
                "Map06_Chemiepark",
                "Assets/_Project/Scenes/Map06_Chemiepark.unity");
        }

        public abstract class PoiInteriorRealismAuditBase
        {
            protected abstract SectorAuditSpec Spec { get; }

            private Scene _scene;

            [OneTimeSetUp]
            public void OpenSceneOnce()
            {
                _scene = EnsureSceneOpen(Spec.ScenePath);
            }

            [Test]
            public void GlassRecycleBanks_MaxTwoPerSector_AndMinSpacing150m_Issue234()
            {
                var banks = new List<Transform>();
                var all = CollectAllSceneTransforms(_scene);
                for (int i = 0; i < all.Count; i++)
                {
                    Transform tf = all[i];
                    if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                    string pref = GetPrefabAssetName(tf.gameObject);
                    if (pref.IndexOf("Prop_GlassRecycleBank_V5", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (!HasMatchingAncestorPrefab(tf.parent, "Prop_GlassRecycleBank_V5"))
                            banks.Add(tf);
                    }
                    else if (tf.name.IndexOf("GlassBank", StringComparison.OrdinalIgnoreCase) >= 0 &&
                             string.IsNullOrEmpty(pref))
                    {
                        banks.Add(tf);
                    }
                }

                Assert.That(banks.Count, Is.LessThanOrEqualTo(2),
                    $"[{Spec.MapName}] #234: Expected <= 2 Prop_GlassRecycleBank_V5 instances per sector, found {banks.Count}.");

                var violations = new List<string>();
                for (int i = 0; i < banks.Count; i++)
                {
                    for (int j = i + 1; j < banks.Count; j++)
                    {
                        Vector2 a = new Vector2(banks[i].position.x, banks[i].position.z);
                        Vector2 b = new Vector2(banks[j].position.x, banks[j].position.z);
                        float dist = Vector2.Distance(a, b);
                        if (dist < 150f)
                        {
                            violations.Add($"{banks[i].name} <-> {banks[j].name}: distance {dist:F1}m < 150.0m.");
                        }
                    }
                }

                Assert.That(violations, Is.Empty,
                    $"[{Spec.MapName}] #234: GlassRecycleBank spacing violations:\n" + string.Join("\n", violations));
            }

            [Test]
            public void InteriorFurnitureAndLoot_DoNotOverlapRadiators_Issues231And232()
            {
                var violations = new List<string>();
                var buildings = CollectBuildingRoots(_scene);
                Assert.That(buildings.Count, Is.GreaterThan(0), $"[{Spec.MapName}] No building roots found.");

                for (int bi = 0; bi < buildings.Count; bi++)
                {
                    Transform bld = buildings[bi];
                    var radiators = new List<(Transform tf, Bounds bounds)>();
                    var floorObjects = new List<(Transform tf, Bounds bounds, string kind)>();

                    foreach (Transform tf in bld.GetComponentsInChildren<Transform>(true))
                    {
                        if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                        string n = tf.name;

                        if (n.StartsWith("Clutter_Radiator_", StringComparison.Ordinal))
                        {
                            if (TryComputeRendererBounds(tf, out Bounds rb))
                            {
                                rb.Expand(-0.025f);
                                if (rb.size.x > 0.02f && rb.size.y > 0.02f && rb.size.z > 0.02f)
                                    radiators.Add((tf, rb));
                            }
                            continue;
                        }

                        bool isLoot = n.StartsWith("Loot_", StringComparison.Ordinal) ||
                                      n.StartsWith("Crate_", StringComparison.Ordinal) ||
                                      (tf.parent != null &&
                                       (tf.parent.name.Equals("InteriorLoot", StringComparison.OrdinalIgnoreCase) ||
                                        tf.parent.name.Equals("Loot", StringComparison.OrdinalIgnoreCase)));
                        bool isSolidProp = (n.StartsWith("Prop_", StringComparison.Ordinal) ||
                                            n.StartsWith("HeroProp_", StringComparison.Ordinal)) &&
                                           tf.parent != null &&
                                           (tf.parent.name.Equals("InteriorProps", StringComparison.OrdinalIgnoreCase) ||
                                            tf.parent.name.Equals("Props", StringComparison.OrdinalIgnoreCase));

                        if (!isLoot && !isSolidProp) continue;
                        if (TryComputeRendererBounds(tf, out Bounds ob))
                        {
                            ob.Expand(-0.025f);
                            if (ob.size.x > 0.02f && ob.size.y > 0.02f && ob.size.z > 0.02f)
                                floorObjects.Add((tf, ob, isLoot ? "Loot" : "Prop"));
                        }
                    }

                    for (int ri = 0; ri < radiators.Count; ri++)
                    {
                        var rad = radiators[ri];
                        for (int oi = 0; oi < floorObjects.Count; oi++)
                        {
                            var fo = floorObjects[oi];
                            if (rad.bounds.Intersects(fo.bounds))
                            {
                                violations.Add($"{bld.name}: {fo.kind} '{fo.tf.name}' overlaps radiator '{rad.tf.name}' at {rad.bounds.center}.");
                            }
                        }
                    }
                }

                Assert.That(violations, Is.Empty,
                    $"[{Spec.MapName}] #231/#232: Found {violations.Count} radiator overlap(s):\n" + string.Join("\n", violations));
            }

            [Test]
            public void TallFloorPropsAndLoot_DoNotBlockWallPosterBoards_Issue242()
            {
                var violations = new List<string>();
                var buildings = CollectBuildingRoots(_scene);

                for (int bi = 0; bi < buildings.Count; bi++)
                {
                    Transform bld = buildings[bi];
                    var posters = new List<(Transform tf, Bounds bounds)>();
                    var floorObjects = new List<(Transform tf, Bounds bounds, string kind)>();

                    foreach (Transform tf in bld.GetComponentsInChildren<Transform>(true))
                    {
                        if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                        string n = tf.name;

                        if (n.StartsWith("Poster_", StringComparison.Ordinal) ||
                            n.StartsWith("Prop_WallPosterBoard", StringComparison.OrdinalIgnoreCase))
                        {
                            if (TryComputeRendererBounds(tf, out Bounds pb))
                                posters.Add((tf, pb));
                            continue;
                        }

                        bool isLoot = n.StartsWith("Loot_", StringComparison.Ordinal) ||
                                      n.StartsWith("Crate_", StringComparison.Ordinal) ||
                                      (tf.parent != null &&
                                       (tf.parent.name.Equals("InteriorLoot", StringComparison.OrdinalIgnoreCase) ||
                                        tf.parent.name.Equals("Loot", StringComparison.OrdinalIgnoreCase)));
                        bool isSolidProp = (n.StartsWith("Prop_", StringComparison.Ordinal) ||
                                            n.StartsWith("HeroProp_", StringComparison.Ordinal)) &&
                                           tf.parent != null &&
                                           (tf.parent.name.Equals("InteriorProps", StringComparison.OrdinalIgnoreCase) ||
                                            tf.parent.name.Equals("Props", StringComparison.OrdinalIgnoreCase));

                        if (!isLoot && !isSolidProp) continue;
                        if (TryComputeRendererBounds(tf, out Bounds ob))
                            floorObjects.Add((tf, ob, isLoot ? "Loot" : "Prop"));
                    }

                    for (int pi = 0; pi < posters.Count; pi++)
                    {
                        var poster = posters[pi];
                        Vector3 outward = poster.tf.forward;
                        outward.y = 0f;
                        if (outward.sqrMagnitude < 1e-4f) outward = Vector3.forward;
                        outward.Normalize();
                        Vector3 right = Vector3.Cross(Vector3.up, outward).normalized;

                        float minBlockY = poster.bounds.min.y - 0.15f;
                        float halfW = Mathf.Max(0.45f, Mathf.Abs(Vector3.Dot(poster.bounds.extents, right))) + 0.08f;

                        for (int oi = 0; oi < floorObjects.Count; oi++)
                        {
                            var fo = floorObjects[oi];
                            // Require real vertical overlap on the same floor (prevents F1 props at y=13.7m from flagging F0 posters at y=10.8m).
                            if (fo.bounds.min.y >= poster.bounds.max.y || fo.bounds.max.y <= minBlockY) continue;

                            Vector3 rel = fo.bounds.center - poster.bounds.center;
                            float fwdDist = Vector3.Dot(new Vector3(rel.x, 0f, rel.z), outward);
                            float latDist = Mathf.Abs(Vector3.Dot(new Vector3(rel.x, 0f, rel.z), right));
                            float objHalfFwd = Mathf.Abs(Vector3.Dot(fo.bounds.extents, outward));
                            float objHalfLat = Mathf.Abs(Vector3.Dot(fo.bounds.extents, right));

                            float nearestFront = fwdDist - objHalfFwd;
                            float farthestFront = fwdDist + objHalfFwd;
                            if (farthestFront >= -0.05f && nearestFront <= 0.72f && latDist <= halfW + objHalfLat)
                            {
                                violations.Add($"{bld.name}: {fo.kind} '{fo.tf.name}' (topY={fo.bounds.max.y:F2}m) blocks wall board '{poster.tf.name}' (minY={poster.bounds.min.y:F2}m, dist={nearestFront:F2}m).");
                            }
                        }
                    }
                }

                Assert.That(violations, Is.Empty,
                    $"[{Spec.MapName}] #242: Found {violations.Count} blocked wall poster board(s):\n" + string.Join("\n", violations));
            }

            [Test]
            public void PoiV6GlassCol_HasActiveMeshColliderOnDefaultLayer_Issue236()
            {
                var violations = new List<string>();
                int intactGlassCount = 0;
                int noColGlassCount = 0;
                var all = CollectAllSceneTransforms(_scene);

                for (int i = 0; i < all.Count; i++)
                {
                    Transform tf = all[i];
                    if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                    if (!tf.name.StartsWith("V6_Glass", StringComparison.OrdinalIgnoreCase)) continue;

                    bool isNoCol = tf.name.EndsWith("_NoCol", StringComparison.OrdinalIgnoreCase) ||
                                   tf.name.IndexOf("_NoCol", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isNoCol)
                    {
                        noColGlassCount++;
                        Collider badCol = tf.GetComponent<Collider>();
                        if (badCol != null && badCol.enabled)
                        {
                            violations.Add($"{GetPath(tf)}: _NoCol glass node must not have an enabled {badCol.GetType().Name}.");
                        }
                        continue;
                    }

                    MeshFilter mf = tf.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    intactGlassCount++;
                    MeshCollider mc = tf.GetComponent<MeshCollider>();
                    if (mc == null || !mc.enabled || mc.isTrigger || mc.gameObject.layer != 0)
                    {
                        violations.Add($"{GetPath(tf)}: Intact V6_Glass_Col node requires active non-trigger MeshCollider on Layer 0.");
                    }
                }

                Assert.That(violations, Is.Empty,
                    $"[{Spec.MapName}] #236: Found {violations.Count} V6_Glass collider violation(s) (intact={intactGlassCount}, noCol={noColGlassCount}):\n" + string.Join("\n", violations));
            }

            [Test]
            public void NonMedicalPois_ContainNoMedicalFurnitureProps_Issue239Bonus()
            {
                string[] medicalPropTokens =
                {
                    "Prop_OperatingTable",
                    "Prop_ExamTable",
                    "Prop_S04_MedCartIvCluster",
                    "Prop_HospitalBed",
                    "Prop_S04_OxygenRack",
                };
                string[] medicalPoiHints =
                {
                    "apotheke",
                    "arztpraxis",
                    "sanitaet",
                    "triage",
                    "klinik",
                    "lazarett",
                    "pathologie",
                    "rettungswache",
                    "serum_labor",
                    "werksfeuerwehr",
                };

                var violations = new List<string>();
                var buildings = CollectBuildingRoots(_scene);
                for (int bi = 0; bi < buildings.Count; bi++)
                {
                    Transform bld = buildings[bi];
                    string bName = bld.name.ToLowerInvariant();
                    bool isMedicalPoi = false;
                    for (int mi = 0; mi < medicalPoiHints.Length; mi++)
                    {
                        if (bName.Contains(medicalPoiHints[mi])) { isMedicalPoi = true; break; }
                    }
                    if (isMedicalPoi) continue;

                    foreach (Transform tf in bld.GetComponentsInChildren<Transform>(true))
                    {
                        if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                        string pref = GetPrefabAssetName(tf.gameObject);
                        if (string.IsNullOrEmpty(pref)) continue;

                        string objNameLow = tf.name.ToLowerInvariant();
                        // Explicitly medical rooms (e.g., clinic_exam / triage_airlock inside Walkable_kl_* on Map04_Klinik) legitimately host medical props.
                        if (objNameLow.Contains("clinic_exam") || objNameLow.Contains("triage_airlock")) continue;

                        for (int ti = 0; ti < medicalPropTokens.Length; ti++)
                        {
                            if (pref.IndexOf(medicalPropTokens[ti], StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                // Breathing-air / decon cylinder racks are valid inside cleanroom_airlock & decon rooms on Map06_Chemiepark.
                                if (medicalPropTokens[ti].Equals("Prop_S04_OxygenRack", StringComparison.OrdinalIgnoreCase) &&
                                    (objNameLow.Contains("cleanroom_airlock") || objNameLow.Contains("decon") || objNameLow.Contains("dekon")))
                                {
                                    continue;
                                }
                                violations.Add($"{bld.name}: Non-medical POI contains medical prop '{tf.name}' ({pref}).");
                                break;
                            }
                        }
                    }
                }

                Assert.That(violations, Is.Empty,
                    $"[{Spec.MapName}] #239-Bonus: Wrong-theme medical props in non-medical POIs:\n" + string.Join("\n", violations));
            }

            [Test]
            public void ApocWallDecals_HaveThinDepth_AndNoFloorBleed_Issue240()
            {
                var violations = new List<string>();
                Terrain terrain = Terrain.activeTerrain;
                var all = CollectAllSceneTransforms(_scene);

                for (int i = 0; i < all.Count; i++)
                {
                    Transform tf = all[i];
                    if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                    bool isWallDecal = tf.name.StartsWith("Decal_ApocMoss", StringComparison.Ordinal) ||
                                       tf.name.StartsWith("Decal_ApocPoster", StringComparison.Ordinal);
                    if (!isWallDecal) continue;

                    Component dp = FindComponentByTypeName(tf.gameObject, "DecalProjector");
                    if (dp == null) continue;

                    using (var so = new SerializedObject(dp))
                    {
                        SerializedProperty sizeProp = so.FindProperty("m_Size");
                        if (sizeProp == null) continue;
                        Vector3 size = sizeProp.vector3Value;
                        if (size.z > 0.25f)
                        {
                            violations.Add($"{tf.name}: Projection depth m_Size.z={size.z:F3}m exceeds 0.25m limit.");
                        }

                        if (terrain != null)
                        {
                            float groundY = terrain.SampleHeight(new Vector3(tf.position.x, 0f, tf.position.z));
                            float bottomY = tf.position.y - size.y * 0.5f;
                            if (bottomY < groundY + 0.08f)
                            {
                                violations.Add($"{tf.name}: Bottom Y ({bottomY:F2}m) is too close to / below ground ({groundY:F2}m) -> floor bleed risk.");
                            }
                        }
                    }
                }

                Assert.That(violations, Is.Empty,
                    $"[{Spec.MapName}] #240: Apoc wall decal projection violations:\n" + string.Join("\n", violations));
            }

            [Test]
            public void GardenBikesAndWheelbarrows_GroundedWithoutDeepSinking_Issues229And230()
            {
                Terrain terrain = Terrain.activeTerrain;
                Assert.That(terrain, Is.Not.Null, $"[{Spec.MapName}] Missing active Terrain.");

                var violations = new List<string>();
                var all = CollectAllSceneTransforms(_scene);
                for (int i = 0; i < all.Count; i++)
                {
                    Transform tf = all[i];
                    if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                    string pref = GetPrefabAssetName(tf.gameObject);
                    bool isTarget =
                        pref.IndexOf("Prop_BicycleAbandoned_V5", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        pref.IndexOf("Prop_WheelbarrowMower_V5", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isTarget) continue;
                    if (HasMatchingAncestorPrefab(tf.parent, "Prop_BicycleAbandoned_V5") ||
                        HasMatchingAncestorPrefab(tf.parent, "Prop_WheelbarrowMower_V5"))
                    {
                        continue;
                    }

                    if (!TryComputeRendererBounds(tf, out Bounds b)) continue;
                    float terrainAtCenter = terrain.SampleHeight(new Vector3(b.center.x, 0f, b.center.z));
                    float tiltDeg = Vector3.Angle(Vector3.up, tf.up);
                    if (tiltDeg > 23.0f)
                    {
                        violations.Add($"{tf.name} ({pref}): Excessive tilt {tiltDeg:F1} deg > 23 deg at {tf.position}.");
                    }

                    float minDelta = b.min.y - terrainAtCenter;
                    if (minDelta < -0.22f || minDelta > 0.22f)
                    {
                        violations.Add($"{tf.name} ({pref}): Ground delta {minDelta:+0.00;-0.00}m outside [-0.22, +0.22]m at {tf.position} (boundsMinY={b.min.y:F2}, terrainY={terrainAtCenter:F2}).");
                    }
                }

                Assert.That(violations, Is.Empty,
                    $"[{Spec.MapName}] #229/#230: Grounding violations on bikes/wheelbarrows:\n" + string.Join("\n", violations));
            }
        }

        private static Scene EnsureSceneOpen(string scenePath)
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
            }

            Physics.SyncTransforms();
            return active;
        }

        private static List<Transform> CollectAllSceneTransforms(Scene scene)
        {
            var list = new List<Transform>(4096);
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
                for (int ci = 0; ci < children.Length; ci++)
                    list.Add(children[ci]);
            }
            return list;
        }

        private static List<Transform> CollectBuildingRoots(Scene scene)
        {
            var results = new List<Transform>();
            var roots = scene.GetRootGameObjects();
            for (int ri = 0; ri < roots.Length; ri++)
            {
                if (!string.Equals(roots[ri].name, "Environment", StringComparison.OrdinalIgnoreCase)) continue;
                Transform env = roots[ri].transform;
                string[] containerNames = { "POIs", "WalkableNeighborhood", "Buildings" };
                for (int ci = 0; ci < containerNames.Length; ci++)
                {
                    Transform c = env.Find(containerNames[ci]);
                    if (c == null) continue;
                    for (int i = 0; i < c.childCount; i++)
                    {
                        Transform child = c.GetChild(i);
                        if (child != null && child.gameObject.activeInHierarchy)
                            results.Add(child);
                    }
                }
            }
            return results;
        }

        private static bool TryComputeRendererBounds(Transform root, out Bounds bounds)
        {
            bounds = default;
            bool has = false;
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r == null || !r.enabled) continue;
                if (!has)
                {
                    bounds = r.bounds;
                    has = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }
            return has;
        }

        private static string GetPrefabAssetName(GameObject go)
        {
            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
            if (string.IsNullOrEmpty(path)) return string.Empty;
            return Path.GetFileNameWithoutExtension(path);
        }

        private static bool HasMatchingAncestorPrefab(Transform tf, string token)
        {
            for (Transform cur = tf; cur != null; cur = cur.parent)
            {
                string pref = GetPrefabAssetName(cur.gameObject);
                if (!string.IsNullOrEmpty(pref) && pref.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        private static Component FindComponentByTypeName(GameObject go, string typeName)
        {
            Component[] comps = go.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                Component c = comps[i];
                if (c != null && string.Equals(c.GetType().Name, typeName, StringComparison.Ordinal))
                    return c;
            }
            return null;
        }

        private static string GetPath(Transform tf)
        {
            var stack = new Stack<string>();
            for (Transform cur = tf; cur != null; cur = cur.parent)
                stack.Push(cur.name);
            return string.Join("/", stack.ToArray());
        }
    }
}
#endif
