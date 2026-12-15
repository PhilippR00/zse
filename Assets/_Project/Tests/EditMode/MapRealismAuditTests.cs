#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Mandatory automated Map-Realism Audit gate for ALL playable ZSE raid maps.
    /// Verifies zero forbidden OBB collisions, zero floating structures/bushes/fences/vehicles,
    /// zero legacy Terrain Detail white-grass prototypes, and zero ground-cover clumps on
    /// roads/sidewalks/pavement or inside buildings/vehicles/containers.
    /// </summary>
    [TestFixture]
    public sealed class MapRealismAuditTests
    {
        private sealed class AuditedObject
        {
            public string Name;
            public GameObject Go;
            public PlacementCategory Category;
            public WorldObb2D Obb;
            public Bounds WorldBounds;
        }

        [TestCase("Assets/_Project/Scenes/Map01_Lindenstrasse.unity")]
        [TestCase("Assets/_Project/Scenes/Map02_Altstadt.unity")]
        public void PlayableMap_PassesZeroCollisionZeroFloatAndGrassOnlyRealismAudit(string scenePath)
        {
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, $"{scenePath}: Missing Terrain.");
            TerrainData td = terrain.terrainData;
            Assert.That(td, Is.Not.Null, $"{scenePath}: Missing TerrainData.");

            // 0. BUG-007 regression gate: zero broken VertexLit Terrain Detail prototypes
            Assert.That(
                td.detailPrototypes == null ? 0 : td.detailPrototypes.Length,
                Is.EqualTo(0),
                $"{scenePath}: Legacy Terrain DetailPrototypes must be empty (prevents white untextured grass tufts; use GroundCover_3D).");

            GameObject env = GameObject.Find("Environment");
            Assert.That(env, Is.Not.Null, $"{scenePath}: Missing Environment root.");

            var audited = CollectAuditedObjects(env);
            Assert.That(audited.Count, Is.GreaterThan(100), $"{scenePath}: Too few audited world objects ({audited.Count}).");

            // 1. Zero forbidden OBB overlaps / clearance violations
            var collisionViolations = new List<string>();
            for (int i = 0; i < audited.Count; i++)
            {
                AuditedObject a = audited[i];
                for (int j = i + 1; j < audited.Count; j++)
                {
                    AuditedObject b = audited[j];
                    float minAllowed = GetAuditMinimumClearance(a.Category, b.Category);
                    if (minAllowed < 0f) continue;

                    float dx = b.Obb.CenterX - a.Obb.CenterX;
                    float dz = b.Obb.CenterZ - a.Obb.CenterZ;
                    float broad = a.Obb.BoundingRadius + b.Obb.BoundingRadius + minAllowed + 0.5f;
                    if (dx * dx + dz * dz >= broad * broad) continue;

                    WorldObb2D obbA = a.Obb;
                    WorldObb2D obbB = b.Obb;
                    float dist = WorldObb2D.Distance(in obbA, in obbB);
                    if (dist < minAllowed)
                    {
                        collisionViolations.Add(
                            $"{a.Category}:{a.Name} <-> {b.Category}:{b.Name} dist={dist:F2}m < {minAllowed:F2}m " +
                            $"at ({a.Obb.CenterX:F1},{a.Obb.CenterZ:F1}) vs ({b.Obb.CenterX:F1},{b.Obb.CenterZ:F1})");
                    }
                }
            }

            Assert.That(
                collisionViolations.Count,
                Is.EqualTo(0),
                $"{scenePath}: Found {collisionViolations.Count} forbidden OBB collisions/clearance violations:\n{FormatSample(collisionViolations)}");

            // 2. Zero floating houses, bushes, fences, or vehicles
            var floatingViolations = new List<string>();
            foreach (AuditedObject obj in audited)
            {
                if (obj.Category == PlacementCategory.FillerBuilding)
                {
                    float minCornerTerrain = SampleMinCornerTerrain(terrain, in obj.Obb);
                    if (obj.WorldBounds.min.y > minCornerTerrain + 0.05f)
                    {
                        floatingViolations.Add(
                            $"Floating house {obj.Name}: minY={obj.WorldBounds.min.y:F2} > minCornerTerrain={minCornerTerrain:F2}");
                    }
                }
                else if (obj.Category == PlacementCategory.Bush)
                {
                    float minPerimTerrain = SampleMinCornerTerrain(terrain, in obj.Obb);
                    if (obj.WorldBounds.min.y > minPerimTerrain + 0.12f)
                    {
                        floatingViolations.Add(
                            $"Floating bush {obj.Name}: minY={obj.WorldBounds.min.y:F2} > minTerrain={minPerimTerrain:F2}");
                    }
                }
                else if (obj.Category == PlacementCategory.Fence)
                {
                    // Verify both endpoints of the 4m fence align with terrain slope (not inverted sawtooth stairs!)
                    Transform t = obj.Go.transform;
                    Vector3 endA = t.position - t.right * 1.80f;
                    Vector3 endB = t.position + t.right * 1.80f;
                    float terA = terrain.SampleHeight(new Vector3(endA.x, 0f, endA.z));
                    float terB = terrain.SampleHeight(new Vector3(endB.x, 0f, endB.z));
                    // Fence local origin y=0 sits near ground; slats start ~0.04m above local y=0 -> endA.y/endB.y must not float above terrain!
                    if (endA.y > terA + 0.12f || endB.y > terB + 0.12f)
                    {
                        floatingViolations.Add(
                            $"Floating fence {obj.Name}: endA.y={endA.y:F2} (ter={terA:F2}), endB.y={endB.y:F2} (ter={terB:F2})");
                    }
                }
                else if (obj.Category == PlacementCategory.Vehicle)
                {
                    float minCornerTerrain = SampleMinCornerTerrain(terrain, in obj.Obb);
                    float maxCornerTerrain = SampleMaxCornerTerrain(terrain, in obj.Obb);
                    if (obj.WorldBounds.min.y > minCornerTerrain + 0.35f)
                    {
                        floatingViolations.Add(
                            $"Floating vehicle {obj.Name}: minY={obj.WorldBounds.min.y:F2} > minCornerTerrain={minCornerTerrain:F2}");
                    }
                    if (obj.WorldBounds.min.y < maxCornerTerrain - 0.85f)
                    {
                        floatingViolations.Add(
                            $"Buried vehicle {obj.Name}: minY={obj.WorldBounds.min.y:F2} < maxCornerTerrain={maxCornerTerrain:F2}");
                    }
                }
            }

            Assert.That(
                floatingViolations.Count,
                Is.EqualTo(0),
                $"{scenePath}: Found {floatingViolations.Count} floating/ground-contact violations:\n{FormatSample(floatingViolations)}");

            // 3. Strict Grass-Only GroundCover_3D audit (0 clumps on asphalt/pavement or inside buildings/vehicles/containers)
            Transform gcRoot = env.transform.Find("SetDressing/GroundCover_3D");
            Assert.That(gcRoot, Is.Not.Null, $"{scenePath}: Missing SetDressing/GroundCover_3D.");

            int alphaRes = td.alphamapResolution;
            float worldSize = td.size.x;
            float[,,] alpha = td.GetAlphamaps(0, 0, alphaRes, alphaRes);

            // Index solid exclusion objects for fast ground-cover checking
            var solidBlockers = new List<AuditedObject>();
            foreach (AuditedObject obj in audited)
            {
                if (obj.Category == PlacementCategory.PoiBuilding ||
                    obj.Category == PlacementCategory.FillerBuilding ||
                    obj.Category == PlacementCategory.Vehicle ||
                    obj.Category == PlacementCategory.Container ||
                    obj.Category == PlacementCategory.Shed)
                {
                    solidBlockers.Add(obj);
                }
            }

            int totalBaseSamples = 0;
            var grassViolations = new List<string>();
            foreach (MeshFilter mf in gcRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                Assert.That(mr, Is.Not.Null);
                Assert.That(mr.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), $"{scenePath}: {mf.name} must not cast shadows.");

                Mesh mesh = mf.sharedMesh;
                Assert.That(mesh, Is.Not.Null);
                Vector3[] verts = mesh.vertices;
                // Sample every base vertex (vertices grounded on terrain) to audit every clump without double-counting blade tips
                // Each clump starts with base vertices whose local Y is within 0.12m of terrain
                int step = mf.name.Contains("Grass") ? 35 : 30;
                for (int vi = 0; vi < verts.Length; vi += step)
                {
                    Vector3 v = verts[vi];
                    totalBaseSamples++;

                    int ax = Mathf.Clamp(Mathf.RoundToInt((v.x / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                    int az = Mathf.Clamp(Mathf.RoundToInt((v.z / worldSize) * (alphaRes - 1)), 0, alphaRes - 1);
                    float asphalt = alpha[az, ax, 0];
                    float concrete = alpha[az, ax, 2];

                    if (asphalt > 0.10f || concrete > 0.16f)
                    {
                        grassViolations.Add($"{mf.name} clump on pavement at ({v.x:F1},{v.z:F1}): asphalt={asphalt:F2}, concrete={concrete:F2}");
                        continue;
                    }

                    for (int bi = 0; bi < solidBlockers.Count; bi++)
                    {
                        AuditedObject blk = solidBlockers[bi];
                        float dx = v.x - blk.Obb.CenterX;
                        float dz = v.z - blk.Obb.CenterZ;
                        float r = blk.Obb.BoundingRadius + 0.5f;
                        if (dx * dx + dz * dz > r * r) continue;
                        if (blk.Obb.ContainsPoint(v.x, v.z, margin: 0.20f))
                        {
                            grassViolations.Add($"{mf.name} clump inside {blk.Category}:{blk.Name} at ({v.x:F1},{v.z:F1})");
                            break;
                        }
                    }
                }
            }

            Assert.That(totalBaseSamples, Is.GreaterThan(1000), $"{scenePath}: Expected lush meadow ground cover (>1000 clumps), found {totalBaseSamples}.");
            Assert.That(
                grassViolations.Count,
                Is.EqualTo(0),
                $"{scenePath}: Found {grassViolations.Count} ground-cover violations:\n{FormatSample(grassViolations)}");
        }

        private static float GetAuditMinimumClearance(PlacementCategory a, PlacementCategory b)
        {
            if ((int)a > (int)b)
            {
                PlacementCategory tmp = a;
                a = b;
                b = tmp;
            }

            bool aBld = WorldPlacementRegistry.IsBuilding(a);
            if (aBld)
            {
                if (b == PlacementCategory.Vehicle) return 1.15f;     // BUG-001 (>= 1.2m compiler, 0.05m tilt tolerance)
                if (b == PlacementCategory.Container) return 0.90f;   // BUG-002
                if (b == PlacementCategory.Shed) return 0.70f;
            }

            if (a == PlacementCategory.Vehicle)
            {
                if (b == PlacementCategory.Vehicle) return 0.95f;     // >= 1.0m compiler
                if (b == PlacementCategory.Container) return 0.95f;   // BUG-002 (>= 1.0m compiler)
                if (b == PlacementCategory.Fence) return 0.40f;
                if (b == PlacementCategory.Shed) return 0.60f;
            }

            if (a == PlacementCategory.Container)
            {
                if (b == PlacementCategory.Container) return 0.60f;
                if (b == PlacementCategory.Fence) return 0.40f;
                if (b == PlacementCategory.Shed) return 0.60f;
            }

            return -1f;
        }

        private static List<AuditedObject> CollectAuditedObjects(GameObject env)
        {
            var list = new List<AuditedObject>(1024);

            // Walkable POIs under Environment/Compiled_* and Environment/Buildings/Compiled_*
            foreach (Transform child in env.transform)
            {
                if (child.name.StartsWith("Compiled_", StringComparison.Ordinal))
                {
                    AddIfValid(list, child.gameObject, PlacementCategory.PoiBuilding);
                }
            }
            Transform buildingsRoot = env.transform.Find("Buildings");
            if (buildingsRoot != null)
            {
                foreach (Transform child in buildingsRoot)
                {
                    if (child.name.StartsWith("Compiled_", StringComparison.Ordinal))
                    {
                        AddIfValid(list, child.gameObject, PlacementCategory.PoiBuilding);
                    }
                }
            }

            // SetDressing objects
            Transform dressing = env.transform.Find("SetDressing");
            if (dressing != null)
            {
                foreach (Transform group in dressing)
                {
                    if (group.name == "GroundCover_3D") continue;
                    foreach (Transform obj in group)
                    {
                        string n = obj.name;
                        if (n.StartsWith("ParcelHouse_", StringComparison.Ordinal) || n.StartsWith("CourtyardInfill_", StringComparison.Ordinal))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.FillerBuilding);
                        }
                        else if (n.StartsWith("DrivewayCar_", StringComparison.Ordinal) || n.StartsWith("CurbParkedCar_", StringComparison.Ordinal) || n.StartsWith("LotVehicle_", StringComparison.Ordinal))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.Vehicle);
                        }
                        else if (n.StartsWith("InfillContainer_", StringComparison.Ordinal))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.Container);
                        }
                        else if (n.StartsWith("GardenShed_", StringComparison.Ordinal) || n.StartsWith("AllotmentShed_", StringComparison.Ordinal) || n.StartsWith("BlockShed_", StringComparison.Ordinal))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.Shed);
                        }
                        else if (n.Contains("Fence_") || n.StartsWith("HedgeRow_", StringComparison.Ordinal) || n.StartsWith("PoiBorder_", StringComparison.Ordinal))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.Fence);
                        }
                        else if (n.Contains("Bush_"))
                        {
                            AddIfValid(list, obj.gameObject, PlacementCategory.Bush);
                        }
                    }
                }
            }

            return list;
        }

        private static void AddIfValid(List<AuditedObject> list, GameObject go, PlacementCategory category)
        {
            if (go == null || !go.activeInHierarchy) return;
            MeshRenderer[] renderers = go.GetComponentsInChildren<MeshRenderer>(false);
            if (renderers.Length == 0) return;

            Bounds wb = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                wb.Encapsulate(renderers[i].bounds);
            }

            WorldObb2D obb = ComputeRotatedObbFromRenderers(go.transform, renderers);
            list.Add(new AuditedObject
            {
                Name = go.name,
                Go = go,
                Category = category,
                Obb = obb,
                WorldBounds = wb,
            });
        }

        private static WorldObb2D ComputeRotatedObbFromRenderers(Transform root, MeshRenderer[] renderers)
        {
            Vector3 right3 = root.right;
            Vector2 axX = new Vector2(right3.x, right3.z);
            if (axX.sqrMagnitude < 1e-6f) axX = Vector2.right;
            axX.Normalize();
            Vector2 axZ = new Vector2(-axX.y, axX.x);

            float minU = float.MaxValue, maxU = float.MinValue;
            float minV = float.MaxValue, maxV = float.MinValue;
            bool any = false;

            for (int i = 0; i < renderers.Length; i++)
            {
                MeshFilter mf = renderers[i].GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 l2w = mf.transform.localToWorldMatrix;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 w = l2w.MultiplyPoint3x4(new Vector3(c.x + sx * e.x, c.y + sy * e.y, c.z + sz * e.z));
                            float u = w.x * axX.x + w.z * axX.y;
                            float v = w.x * axZ.x + w.z * axZ.y;
                            if (u < minU) minU = u;
                            if (u > maxU) maxU = u;
                            if (v < minV) minV = v;
                            if (v > maxV) maxV = v;
                            any = true;
                        }
                    }
                }
            }

            if (!any)
            {
                Vector3 p = root.position;
                return WorldObb2D.FromAxisAligned(p.x, p.z, 0.5f, 0.5f);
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

        private static float SampleMinCornerTerrain(Terrain terrain, in WorldObb2D obb)
        {
            float minY = terrain.SampleHeight(new Vector3(obb.CenterX, 0f, obb.CenterZ));
            for (int i = 0; i < 4; i++)
            {
                obb.GetCorner(i, out float x, out float z);
                float h = terrain.SampleHeight(new Vector3(x, 0f, z));
                if (h < minY) minY = h;
            }
            return minY;
        }

        private static float SampleMaxCornerTerrain(Terrain terrain, in WorldObb2D obb)
        {
            float maxY = terrain.SampleHeight(new Vector3(obb.CenterX, 0f, obb.CenterZ));
            for (int i = 0; i < 4; i++)
            {
                obb.GetCorner(i, out float x, out float z);
                float h = terrain.SampleHeight(new Vector3(x, 0f, z));
                if (h > maxY) maxY = h;
            }
            return maxY;
        }

        private static string FormatSample(List<string> items, int max = 15)
        {
            var sb = new StringBuilder();
            int n = Math.Min(items.Count, max);
            for (int i = 0; i < n; i++) sb.AppendLine("  - " + items[i]);
            if (items.Count > max) sb.AppendLine($"  ... and {items.Count - max} more.");
            return sb.ToString();
        }
    }
}
#endif
