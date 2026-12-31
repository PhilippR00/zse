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
using UnityEngine.SceneManagement;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Comprehensive EditMode ballistic-collider &amp; shooting-alpha-wall audit gate across all 6 raid maps
    /// (Map01..Map06), Hub_Bunker, and runtime prefabs (Resources/Props, Resources/Items/World, Resources/Enemies).
    /// Read-only: never modifies or saves any scene or prefab.
    /// Dynamically excludes the "MovementOnly" layer when present so the suite runs cleanly both as a
    /// baseline (before layer creation) and after the ballistic/movement collider fix.
    /// Wrapped completely in #if UNITY_EDITOR so Tests.Headless compiles without UnityEngine.
    /// </summary>
    public static class MapBallisticColliderAndAlphaWallAuditTests
    {
        public readonly struct BallisticMapSpec
        {
            public readonly string MapName;
            public readonly string ScenePath;
            public readonly string SectorId;
            public readonly bool ExpectSkybridge;
            public readonly bool ExpectBoxcars;
            public readonly bool ExpectPipeBridges;

            public BallisticMapSpec(
                string mapName,
                string scenePath,
                string sectorId,
                bool expectSkybridge = false,
                bool expectBoxcars = false,
                bool expectPipeBridges = false)
            {
                MapName = mapName;
                ScenePath = scenePath;
                SectorId = sectorId;
                ExpectSkybridge = expectSkybridge;
                ExpectBoxcars = expectBoxcars;
                ExpectPipeBridges = expectPipeBridges;
            }
        }

        [TestFixture]
        public sealed class Map01_Lindenstrasse : MapBallisticAuditSuiteBase
        {
            protected override BallisticMapSpec Spec => new BallisticMapSpec(
                mapName: "Map01_Lindenstrasse",
                scenePath: "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
                sectorId: "sector_01_lindenstrasse");
        }

        [TestFixture]
        public sealed class Map02_Altstadt : MapBallisticAuditSuiteBase
        {
            protected override BallisticMapSpec Spec => new BallisticMapSpec(
                mapName: "Map02_Altstadt",
                scenePath: "Assets/_Project/Scenes/Map02_Altstadt.unity",
                sectorId: "sector_02_altstadt");
        }

        [TestFixture]
        public sealed class Map03_Klaerwerk : MapBallisticAuditSuiteBase
        {
            protected override BallisticMapSpec Spec => new BallisticMapSpec(
                mapName: "Map03_Klaerwerk",
                scenePath: "Assets/_Project/Scenes/Map03_Klaerwerk.unity",
                sectorId: "sector_03_klaerwerk");
        }

        [TestFixture]
        public sealed class Map04_Klinik : MapBallisticAuditSuiteBase
        {
            protected override BallisticMapSpec Spec => new BallisticMapSpec(
                mapName: "Map04_Klinik",
                scenePath: "Assets/_Project/Scenes/Map04_Klinik.unity",
                sectorId: "sector_04_klinik",
                expectSkybridge: true);
        }

        [TestFixture]
        public sealed class Map05_Bahnhof : MapBallisticAuditSuiteBase
        {
            protected override BallisticMapSpec Spec => new BallisticMapSpec(
                mapName: "Map05_Bahnhof",
                scenePath: "Assets/_Project/Scenes/Map05_Bahnhof.unity",
                sectorId: "sector_05_bahnhof",
                expectBoxcars: true);
        }

        [TestFixture]
        public sealed class Map06_Chemiepark : MapBallisticAuditSuiteBase
        {
            protected override BallisticMapSpec Spec => new BallisticMapSpec(
                mapName: "Map06_Chemiepark",
                scenePath: "Assets/_Project/Scenes/Map06_Chemiepark.unity",
                sectorId: "sector_06_chemiepark",
                expectPipeBridges: true);
        }

        [TestFixture]
        public sealed class Hub_Bunker
        {
            private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
            private const string MapName = "Hub_Bunker";
            private Scene _scene;
            private MeshBvhCache _meshCache;

            [OneTimeSetUp]
            public void OpenHubOnce()
            {
                _scene = AuditHelpers.EnsureSceneOpen(HubScenePath);
                _meshCache = new MeshBvhCache();
            }

            [Test]
            public void Check1_ZeroShootingAlphaWalls_MultiRaySilhouetteAudit()
            {
                var violations = new List<string>();
                AuditHelpers.RunCheck1ShootingAlphaWalls(_scene, MapName, _meshCache, violations);
                AuditHelpers.AssertNoViolations(MapName, "Check1_ShootingAlphaWall", violations);
            }

            [Test]
            public void Check2_Tight1To1Bounds_AndZeroXRaySolidCoverage()
            {
                var violations = new List<string>();
                AuditHelpers.RunCheck2TightBoundsAndXRay(_scene, MapName, _meshCache, violations, isHubBunker: true);
                AuditHelpers.AssertNoViolations(MapName, "Check2_TightBoundsAndXRay", violations);
            }

            [Test]
            public void Check5_WhitelistedGameplayColliders_ZeroBallisticAirTraps()
            {
                var violations = new List<string>();
                AuditHelpers.RunCheck5WhitelistedGameplayColliders(_scene, MapName, _meshCache, violations);
                AuditHelpers.AssertNoViolations(MapName, "Check5_GameplayAirTraps", violations);
            }
        }

        [TestFixture]
        public sealed class RuntimePrefabs
        {
            private const string FixtureName = "RuntimePrefabs";
            private MeshBvhCache _meshCache;

            [OneTimeSetUp]
            public void SetupCache()
            {
                _meshCache = new MeshBvhCache();
            }

            [Test]
            public void Check7_RuntimePrefabsAndEnemyHitboxes_ZeroOversizedAlphaBoxes()
            {
                var violations = new List<string>();
                AuditHelpers.RunCheck7RuntimePrefabs(_meshCache, FixtureName, violations);
                AuditHelpers.AssertNoViolations(FixtureName, "Check7_RuntimePrefabs", violations);
            }
        }

        public abstract class MapBallisticAuditSuiteBase
        {
            protected abstract BallisticMapSpec Spec { get; }

            private Scene _scene;
            private MeshBvhCache _meshCache;

            [OneTimeSetUp]
            public void OpenFixtureSceneOnce()
            {
                _scene = AuditHelpers.EnsureSceneOpen(Spec.ScenePath);
                _meshCache = new MeshBvhCache();
            }

            [Test]
            public void Check1_ZeroShootingAlphaWalls_MultiRaySilhouetteAudit()
            {
                var violations = new List<string>();
                AuditHelpers.RunCheck1ShootingAlphaWalls(_scene, Spec.MapName, _meshCache, violations);
                AuditHelpers.AssertNoViolations(Spec.MapName, "Check1_ShootingAlphaWall", violations);
            }

            [Test]
            public void Check2_Tight1To1Bounds_AndZeroXRaySolidCoverage()
            {
                var violations = new List<string>();
                AuditHelpers.RunCheck2TightBoundsAndXRay(_scene, Spec.MapName, _meshCache, violations, isHubBunker: false);
                AuditHelpers.AssertNoViolations(Spec.MapName, "Check2_TightBoundsAndXRay", violations);
            }

            [Test]
            public void Check3_BallisticTransparency_FencesHedgesTreesAndRailings()
            {
                var violations = new List<string>();
                AuditHelpers.RunCheck3BallisticTransparency(_scene, Spec.MapName, _meshCache, violations);
                AuditHelpers.AssertNoViolations(Spec.MapName, "Check3_BallisticTransparency", violations);
            }

            [Test]
            public void Check4_WindowsDoorsAndPortals_OpenBallisticPassAndSolidJambs()
            {
                var violations = new List<string>();
                AuditHelpers.RunCheck4WindowsDoorsAndPortals(
                    _scene,
                    Spec.MapName,
                    Spec.SectorId,
                    Spec.ExpectBoxcars,
                    violations);
                AuditHelpers.AssertNoViolations(Spec.MapName, "Check4_WindowsDoorsAndPortals", violations);
            }

            [Test]
            public void Check5_WhitelistedGameplayColliders_ZeroBallisticAirTraps()
            {
                var violations = new List<string>();
                AuditHelpers.RunCheck5WhitelistedGameplayColliders(_scene, Spec.MapName, _meshCache, violations);
                AuditHelpers.AssertNoViolations(Spec.MapName, "Check5_GameplayAirTraps", violations);
            }
        }

        private readonly struct RayTriData
        {
            public readonly Vector3 V0;
            public readonly Vector3 V1;
            public readonly Vector3 V2;
            public readonly Vector3 E1;
            public readonly Vector3 E2;
            public readonly Vector3 Min;
            public readonly Vector3 Max;

            public RayTriData(Vector3 v0, Vector3 v1, Vector3 v2)
            {
                V0 = v0;
                V1 = v1;
                V2 = v2;
                E1 = v1 - v0;
                E2 = v2 - v0;
                Min = new Vector3(
                    Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x)),
                    Mathf.Min(v0.y, Mathf.Min(v1.y, v2.y)),
                    Mathf.Min(v0.z, Mathf.Min(v1.z, v2.z)));
                Max = new Vector3(
                    Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x)),
                    Mathf.Max(v0.y, Mathf.Max(v1.y, v2.y)),
                    Mathf.Max(v0.z, Mathf.Max(v1.z, v2.z)));
            }
        }

        private struct BvhNode
        {
            public Vector3 Min;
            public Vector3 Max;
            public int LeftOrFirst;
            public int RightChild;
            public int Count; // > 0 => leaf node starting at LeftOrFirst; == 0 => internal (LeftOrFirst, RightChild)
        }

        private sealed class MeshTriBvh
        {
            private const int MaxLeafTris = 8;

            public readonly RayTriData[] Tris;
            public readonly Vector3[] UniqueVertices;
            public readonly Vector3 LocalMin;
            public readonly Vector3 LocalMax;
            private readonly BvhNode[] _nodes;
            private readonly int[] _indices;

            public MeshTriBvh(RayTriData[] tris, Vector3[] uniqueVerts)
            {
                Tris = tris;
                UniqueVertices = uniqueVerts;
                if (tris.Length == 0)
                {
                    LocalMin = Vector3.zero;
                    LocalMax = Vector3.zero;
                    _nodes = Array.Empty<BvhNode>();
                    _indices = Array.Empty<int>();
                    return;
                }

                Vector3 gMin = tris[0].Min;
                Vector3 gMax = tris[0].Max;
                _indices = new int[tris.Length];
                for (int i = 0; i < tris.Length; i++)
                {
                    _indices[i] = i;
                    gMin = Vector3.Min(gMin, tris[i].Min);
                    gMax = Vector3.Max(gMax, tris[i].Max);
                }

                LocalMin = gMin;
                LocalMax = gMax;

                var nodes = new List<BvhNode>(Math.Max(16, tris.Length / 2));
                var centroids = new Vector3[tris.Length];
                for (int i = 0; i < tris.Length; i++)
                {
                    centroids[i] = (tris[i].Min + tris[i].Max) * 0.5f;
                }

                BuildNode(nodes, centroids, 0, tris.Length, 0);
                _nodes = nodes.ToArray();
            }

            private int BuildNode(List<BvhNode> nodes, Vector3[] centroids, int start, int count, int depth)
            {
                int nodeIndex = nodes.Count;
                nodes.Add(default);

                Vector3 bMin = Tris[_indices[start]].Min;
                Vector3 bMax = Tris[_indices[start]].Max;
                Vector3 cMin = centroids[_indices[start]];
                Vector3 cMax = cMin;
                for (int i = start + 1; i < start + count; i++)
                {
                    int ti = _indices[i];
                    bMin = Vector3.Min(bMin, Tris[ti].Min);
                    bMax = Vector3.Max(bMax, Tris[ti].Max);
                    Vector3 c = centroids[ti];
                    cMin = Vector3.Min(cMin, c);
                    cMax = Vector3.Max(cMax, c);
                }

                Vector3 cSize = cMax - cMin;
                float maxAxisSpan = Mathf.Max(cSize.x, Mathf.Max(cSize.y, cSize.z));
                if (count <= MaxLeafTris || depth >= 28 || maxAxisSpan < 1e-5f)
                {
                    nodes[nodeIndex] = new BvhNode
                    {
                        Min = bMin,
                        Max = bMax,
                        LeftOrFirst = start,
                        Count = count,
                    };
                    return nodeIndex;
                }

                int axis = cSize.x >= cSize.y && cSize.x >= cSize.z ? 0 : (cSize.y >= cSize.z ? 1 : 2);
                float split = axis == 0
                    ? 0.5f * (cMin.x + cMax.x)
                    : (axis == 1 ? 0.5f * (cMin.y + cMax.y) : 0.5f * (cMin.z + cMax.z));

                int left = start;
                int right = start + count - 1;
                while (left <= right)
                {
                    Vector3 c = centroids[_indices[left]];
                    float v = axis == 0 ? c.x : (axis == 1 ? c.y : c.z);
                    if (v < split)
                    {
                        left++;
                    }
                    else
                    {
                        int tmp = _indices[left];
                        _indices[left] = _indices[right];
                        _indices[right] = tmp;
                        right--;
                    }
                }

                int leftCount = left - start;
                if (leftCount == 0 || leftCount == count)
                {
                    leftCount = count / 2;
                }

                int leftNode = BuildNode(nodes, centroids, start, leftCount, depth + 1);
                int rightNode = BuildNode(nodes, centroids, start + leftCount, count - leftCount, depth + 1);

                nodes[nodeIndex] = new BvhNode
                {
                    Min = bMin,
                    Max = bMax,
                    LeftOrFirst = leftNode,
                    RightChild = rightNode,
                    Count = 0,
                };
                return nodeIndex;
            }

            public bool TryFindClosestWorldRayHit(
                Matrix4x4 worldToLocal,
                Vector3 worldOrigin,
                Vector3 worldDir,
                float maxWorldDist,
                out float hitWorldDist)
            {
                hitWorldDist = float.MaxValue;
                if (_nodes.Length == 0) return false;

                Vector3 localOrigin = worldToLocal.MultiplyPoint3x4(worldOrigin);
                Vector3 localDir = worldToLocal.MultiplyVector(worldDir);
                float dirLen = localDir.magnitude;
                if (dirLen < 1e-6f) return false;
                Vector3 localDirNorm = localDir / dirLen;

                float bestLocal = maxWorldDist * dirLen;
                bool any = false;
                Vector3 invDir = new Vector3(
                    Mathf.Abs(localDirNorm.x) > 1e-8f ? 1f / localDirNorm.x : float.PositiveInfinity,
                    Mathf.Abs(localDirNorm.y) > 1e-8f ? 1f / localDirNorm.y : float.PositiveInfinity,
                    Mathf.Abs(localDirNorm.z) > 1e-8f ? 1f / localDirNorm.z : float.PositiveInfinity);

                Span<int> stack = stackalloc int[64];
                int sp = 0;
                stack[sp++] = 0;
                while (sp > 0)
                {
                    int ni = stack[--sp];
                    BvhNode node = _nodes[ni];
                    if (!RayAabb(localOrigin, localDirNorm, invDir, node.Min, node.Max, 0f, bestLocal))
                        continue;

                    if (node.Count > 0)
                    {
                        int end = node.LeftOrFirst + node.Count;
                        for (int i = node.LeftOrFirst; i < end; i++)
                        {
                            if (RayTriangleDoubleSided(localOrigin, localDirNorm, Tris[_indices[i]], out float t) && t <= bestLocal)
                            {
                                bestLocal = t;
                                any = true;
                            }
                        }
                    }
                    else if (sp + 2 < stack.Length)
                    {
                        stack[sp++] = node.LeftOrFirst;
                        stack[sp++] = node.RightChild;
                    }
                }

                if (!any) return false;
                hitWorldDist = bestLocal / dirLen;
                return true;
            }

            public bool HasRayHitNearWorldDist(
                Matrix4x4 worldToLocal,
                Matrix4x4 localToWorld,
                Vector3 worldOrigin,
                Vector3 worldDir,
                float targetWorldDist,
                float worldTol)
            {
                if (_nodes.Length == 0) return false;

                Vector3 localOrigin = worldToLocal.MultiplyPoint3x4(worldOrigin);
                Vector3 localDir = worldToLocal.MultiplyVector(worldDir);
                float dirLen = localDir.magnitude;
                if (dirLen < 1e-6f) return false;
                Vector3 localDirNorm = localDir / dirLen;

                // worldDist = localDist / dirLen (along the unscaled ray direction)
                float minT = Mathf.Max(0f, (targetWorldDist - worldTol) * dirLen);
                float maxT = Mathf.Max(minT, (targetWorldDist + worldTol) * dirLen);
                Vector3 invDir = new Vector3(
                    Mathf.Abs(localDirNorm.x) > 1e-8f ? 1f / localDirNorm.x : float.PositiveInfinity,
                    Mathf.Abs(localDirNorm.y) > 1e-8f ? 1f / localDirNorm.y : float.PositiveInfinity,
                    Mathf.Abs(localDirNorm.z) > 1e-8f ? 1f / localDirNorm.z : float.PositiveInfinity);

                Span<int> stack = stackalloc int[64];
                int sp = 0;
                stack[sp++] = 0;
                while (sp > 0)
                {
                    int ni = stack[--sp];
                    BvhNode node = _nodes[ni];
                    if (!RayAabb(localOrigin, localDirNorm, invDir, node.Min, node.Max, minT, maxT))
                        continue;

                    if (node.Count > 0)
                    {
                        int end = node.LeftOrFirst + node.Count;
                        for (int i = node.LeftOrFirst; i < end; i++)
                        {
                            if (RayTriangleDoubleSided(localOrigin, localDirNorm, Tris[_indices[i]], out float t))
                            {
                                if (t >= minT && t <= maxT)
                                {
                                    Vector3 localHit = localOrigin + localDirNorm * t;
                                    Vector3 worldHit = localToWorld.MultiplyPoint3x4(localHit);
                                    float wDist = Vector3.Dot(worldHit - worldOrigin, worldDir);
                                    if (Mathf.Abs(wDist - targetWorldDist) <= worldTol)
                                        return true;
                                }
                            }
                        }
                    }
                    else if (sp + 2 < stack.Length)
                    {
                        stack[sp++] = node.LeftOrFirst;
                        stack[sp++] = node.RightChild;
                    }
                }

                return false;
            }

            public float ComputeMinWorldDistToPoint(
                Matrix4x4 worldToLocal,
                Matrix4x4 localToWorld,
                float minAxisScale,
                Vector3 worldPoint,
                float currentBestWorldDist)
            {
                if (_nodes.Length == 0 || minAxisScale <= 1e-6f) return currentBestWorldDist;

                Vector3 localPt = worldToLocal.MultiplyPoint3x4(worldPoint);
                float bestSq = currentBestWorldDist * currentBestWorldDist;
                float minScaleSq = minAxisScale * minAxisScale;

                Span<int> stack = stackalloc int[64];
                int sp = 0;
                stack[sp++] = 0;
                while (sp > 0)
                {
                    int ni = stack[--sp];
                    BvhNode node = _nodes[ni];
                    float aabbLocalDistSq = PointAabbDistSq(localPt, node.Min, node.Max);
                    if (aabbLocalDistSq * minScaleSq >= bestSq)
                        continue;

                    if (node.Count > 0)
                    {
                        int end = node.LeftOrFirst + node.Count;
                        for (int i = node.LeftOrFirst; i < end; i++)
                        {
                            RayTriData tri = Tris[_indices[i]];
                            if (PointAabbDistSq(localPt, tri.Min, tri.Max) * minScaleSq >= bestSq)
                                continue;

                            Vector3 closestLocal = ClosestPointOnTriangle(localPt, tri.V0, tri.V1, tri.V2);
                            Vector3 closestWorld = localToWorld.MultiplyPoint3x4(closestLocal);
                            float dSq = (closestWorld - worldPoint).sqrMagnitude;
                            if (dSq < bestSq)
                            {
                                bestSq = dSq;
                            }
                        }
                    }
                    else if (sp + 2 < stack.Length)
                    {
                        int left = node.LeftOrFirst;
                        int right = node.RightChild;
                        float dl = PointAabbDistSq(localPt, _nodes[left].Min, _nodes[left].Max);
                        float dr = PointAabbDistSq(localPt, _nodes[right].Min, _nodes[right].Max);
                        if (dl < dr)
                        {
                            stack[sp++] = right;
                            stack[sp++] = left;
                        }
                        else
                        {
                            stack[sp++] = left;
                            stack[sp++] = right;
                        }
                    }
                }

                return Mathf.Sqrt(bestSq);
            }

            private static bool RayAabb(
                Vector3 origin,
                Vector3 dir,
                Vector3 invDir,
                Vector3 bMin,
                Vector3 bMax,
                float minT,
                float maxT)
            {
                float tMin = minT;
                float tMax = maxT;

                if (Mathf.Abs(dir.x) <= 1e-8f)
                {
                    if (origin.x < bMin.x || origin.x > bMax.x) return false;
                }
                else
                {
                    float t1 = (bMin.x - origin.x) * invDir.x;
                    float t2 = (bMax.x - origin.x) * invDir.x;
                    if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                    if (t1 > tMin) tMin = t1;
                    if (t2 < tMax) tMax = t2;
                    if (tMin > tMax) return false;
                }

                if (Mathf.Abs(dir.y) <= 1e-8f)
                {
                    if (origin.y < bMin.y || origin.y > bMax.y) return false;
                }
                else
                {
                    float t1 = (bMin.y - origin.y) * invDir.y;
                    float t2 = (bMax.y - origin.y) * invDir.y;
                    if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                    if (t1 > tMin) tMin = t1;
                    if (t2 < tMax) tMax = t2;
                    if (tMin > tMax) return false;
                }

                if (Mathf.Abs(dir.z) <= 1e-8f)
                {
                    if (origin.z < bMin.z || origin.z > bMax.z) return false;
                }
                else
                {
                    float t1 = (bMin.z - origin.z) * invDir.z;
                    float t2 = (bMax.z - origin.z) * invDir.z;
                    if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                    if (t1 > tMin) tMin = t1;
                    if (t2 < tMax) tMax = t2;
                    if (tMin > tMax) return false;
                }

                return tMax >= minT && tMin <= maxT;
            }

            private static bool RayTriangleDoubleSided(Vector3 origin, Vector3 dir, RayTriData tri, out float t)
            {
                t = 0f;
                Vector3 h = Vector3.Cross(dir, tri.E2);
                float a = Vector3.Dot(tri.E1, h);
                if (Mathf.Abs(a) < 1e-7f) return false;

                float f = 1f / a;
                Vector3 s = origin - tri.V0;
                float u = f * Vector3.Dot(s, h);
                if (u < -1e-4f || u > 1.0001f) return false;

                Vector3 q = Vector3.Cross(s, tri.E1);
                float v = f * Vector3.Dot(dir, q);
                if (v < -1e-4f || u + v > 1.0001f) return false;

                t = f * Vector3.Dot(tri.E2, q);
                return t >= 0f;
            }

            private static float PointAabbDistSq(Vector3 p, Vector3 bMin, Vector3 bMax)
            {
                float dx = p.x < bMin.x ? bMin.x - p.x : (p.x > bMax.x ? p.x - bMax.x : 0f);
                float dy = p.y < bMin.y ? bMin.y - p.y : (p.y > bMax.y ? p.y - bMax.y : 0f);
                float dz = p.z < bMin.z ? bMin.z - p.z : (p.z > bMax.z ? p.z - bMax.z : 0f);
                return dx * dx + dy * dy + dz * dz;
            }

            private static Vector3 ClosestPointOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 ab = b - a;
                Vector3 ac = c - a;
                Vector3 ap = p - a;
                float d1 = Vector3.Dot(ab, ap);
                float d2 = Vector3.Dot(ac, ap);
                if (d1 <= 0f && d2 <= 0f) return a;

                Vector3 bp = p - b;
                float d3 = Vector3.Dot(ab, bp);
                float d4 = Vector3.Dot(ac, bp);
                if (d3 >= 0f && d4 <= d3) return b;

                float vc = d1 * d4 - d3 * d2;
                if (vc <= 0f && d1 >= 0f && d3 <= 0f)
                {
                    float v = d1 / (d1 - d3);
                    return a + ab * v;
                }

                Vector3 cp = p - c;
                float d5 = Vector3.Dot(ab, cp);
                float d6 = Vector3.Dot(ac, cp);
                if (d6 >= 0f && d5 <= d6) return c;

                float vb = d5 * d2 - d1 * d6;
                if (vb <= 0f && d2 >= 0f && d6 <= 0f)
                {
                    float w = d2 / (d2 - d6);
                    return a + ac * w;
                }

                float va = d3 * d6 - d5 * d4;
                if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f)
                {
                    float w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                    return b + (c - b) * w;
                }

                float denom = 1f / (va + vb + vc);
                float v2 = vb * denom;
                float w2 = vc * denom;
                return a + ab * v2 + ac * w2;
            }
        }

        private sealed class MeshBvhCache
        {
            private sealed class MaskEntry
            {
                public ulong Mask;
                public int[] ExtraSubmeshes;
                public MeshTriBvh Bvh;
            }

            private readonly Dictionary<Mesh, List<MaskEntry>> _cache = new Dictionary<Mesh, List<MaskEntry>>(256);

            public MeshTriBvh GetOrBuild(Mesh mesh, List<int> solidSubmeshes)
            {
                if (mesh == null || solidSubmeshes == null || solidSubmeshes.Count == 0)
                    return null;

                ulong mask = 0UL;
                bool useExtra = false;
                for (int i = 0; i < solidSubmeshes.Count; i++)
                {
                    int sm = solidSubmeshes[i];
                    if (sm >= 0 && sm < 64) mask |= 1UL << sm;
                    else useExtra = true;
                }

                if (!_cache.TryGetValue(mesh, out List<MaskEntry> entries))
                {
                    entries = new List<MaskEntry>(2);
                    _cache[mesh] = entries;
                }

                if (!useExtra)
                {
                    for (int i = 0; i < entries.Count; i++)
                    {
                        if (entries[i].ExtraSubmeshes == null && entries[i].Mask == mask)
                            return entries[i].Bvh;
                    }
                }
                else
                {
                    int[] key = solidSubmeshes.ToArray();
                    Array.Sort(key);
                    for (int i = 0; i < entries.Count; i++)
                    {
                        int[] ex = entries[i].ExtraSubmeshes;
                        if (ex != null && ex.Length == key.Length)
                        {
                            bool same = true;
                            for (int k = 0; k < key.Length; k++)
                            {
                                if (ex[k] != key[k]) { same = false; break; }
                            }
                            if (same) return entries[i].Bvh;
                        }
                    }
                }

                Vector3[] verts = mesh.vertices;
                if (verts == null || verts.Length == 0)
                    return null;

                var tris = new List<RayTriData>(Math.Max(16, (int)(mesh.vertexCount * 0.5f)));
                var usedVertMask = new bool[verts.Length];
                for (int si = 0; si < solidSubmeshes.Count; si++)
                {
                    int sm = solidSubmeshes[si];
                    if (sm < 0 || sm >= mesh.subMeshCount) continue;
                    int[] indices = mesh.GetTriangles(sm);
                    for (int ti = 0; ti + 2 < indices.Length; ti += 3)
                    {
                        int i0 = indices[ti];
                        int i1 = indices[ti + 1];
                        int i2 = indices[ti + 2];
                        if ((uint)i0 >= (uint)verts.Length || (uint)i1 >= (uint)verts.Length || (uint)i2 >= (uint)verts.Length)
                            continue;
                        Vector3 v0 = verts[i0];
                        Vector3 v1 = verts[i1];
                        Vector3 v2 = verts[i2];
                        if (Vector3.Cross(v1 - v0, v2 - v0).sqrMagnitude < 1e-10f)
                            continue;
                        tris.Add(new RayTriData(v0, v1, v2));
                        usedVertMask[i0] = true;
                        usedVertMask[i1] = true;
                        usedVertMask[i2] = true;
                    }
                }

                var uniqueVerts = new List<Vector3>(verts.Length);
                for (int i = 0; i < verts.Length; i++)
                {
                    if (usedVertMask[i]) uniqueVerts.Add(verts[i]);
                }

                var bvh = new MeshTriBvh(tris.ToArray(), uniqueVerts.ToArray());
                int[] extraCopy = null;
                if (useExtra)
                {
                    extraCopy = solidSubmeshes.ToArray();
                    Array.Sort(extraCopy);
                }

                entries.Add(new MaskEntry
                {
                    Mask = mask,
                    ExtraSubmeshes = extraCopy,
                    Bvh = bvh,
                });
                return bvh;
            }
        }

        private sealed class SolidMeshBinding
        {
            public MeshRenderer Renderer;
            public Transform Transform;
            public Matrix4x4 LocalToWorld;
            public Matrix4x4 WorldToLocal;
            public float MinAxisScale;
            public Bounds WorldBounds;
            public MeshTriBvh Bvh;
        }

        private static class AuditHelpers
        {
            private const int MaxReportedViolations = 80;
            private const float Check1AirRatioThreshold = 0.12f;
            private const int Check1MinAirHits = 2;
            private const float Check1NormalTolMeters = 0.10f;
            private const float Check1ShotHeightTolMeters = 0.12f;
            private const float Check2BoundsMarginMeters = 0.06f;
            private const float Check2XRayTolMeters = 0.12f;
            private const float TreeTrunkRadiusMarginMeters = 0.06f;
            private const float TreeTrunkCenterTolMeters = 0.08f;
            private const float PlayerRadius = 0.38f;

            private static readonly float[] HorizontalShotHeights = { 0.50f, 1.10f, 1.55f };
            private static readonly float[] DoorRayHeights = { 0.60f, 1.20f, 1.65f };

            private static readonly string[] IgnoredColliderTokens =
            {
                "HeadHitbox",
                "BodyHitbox",
                "Hitbox_",
                "InteriorVolume",
                "ExfilZone",
                "NavMesh",
            };

            private static readonly string[] GameplayWhitelistTokens =
            {
                "StairRampCollider_",
                "SolidUnderStair_",
                "BridgeDeck_",
                "BridgeRamp_",
                "BridgeRail_",
                "HelipadDeck_",
                "HelipadRamp_",
                "BoxcarFloor",
                "BoxcarRoof",
                "BoxcarEnd_",
                "BoxcarSide_",
                "BoxcarRamp_",
                "PipeLeg_",
                "PipeBridgeLeg",
                "PipeBridgeDeck",
                "GantryPillar_",
                "Waterway_",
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
                "Buildings",
                "Structure",
                "InteriorProps",
                "ExteriorProps",
                "Props",
                "Trees",
                "Fences",
                "Vehicles",
            };

            private static readonly string[] NonSolidDecoTokens =
            {
                "GroundCover_3D",
                "ApocIvy_",
                "ApocWeed_",
                "V6_Glass",
                "V6_Detail",
                "Decal",
                "Poster",
                "Banner",
                "Cable",
                "Wire",
                "Grass",
                "Fern",
                "Leaf",
                "Leaves",
                "Bush",
                "Weed",
            };

            private static readonly string[] TransparentOrCutoutMatTokens =
            {
                "glass",
                "v6_glass",
                "window_glass",
                "water",
                "chainlink",
                "meshfence",
                "fence_metal",
                "foliage",
                "leaf",
                "leaves",
                "ivy",
                "bush",
                "weed",
                "grass",
                "fern",
                "hedge",
                "decal",
                "netting",
                "wire",
                "transparent",
                "cutout",
            };

            private static readonly string[] ShotHeightStrictTokens =
            {
                "Prop_Veh_",
                "DrivewayCar_",
                "CurbParkedCar_",
                "RoadCar_",
                "LotVehicle_",
                "VignetteVeh_",
                "Police",
                "Ambulance",
                "Pickup",
                "Sedan",
                "Suv",
                "Van",
                "Truck",
                "Hatchback",
                "Bus",
                "Table",
                "Desk",
                "Chair",
                "Bed",
                "Sofa",
                "Couch",
                "Bench",
                "Counter",
                "Cabinet",
                "Shelf",
                "Rack",
                "Locker",
                "Crate",
                "Pallet",
                "Barrel",
                "Drum",
                "Dumpster",
                "Barrier",
                "Sandbag",
                "Loot_",
                "Prop_Loot_",
                "OutpostChest",
                "Prop_",
            };

            private static readonly string[] XRaySolidCandidateTokens =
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
                "ExtWall_",
                "IntWall_",
                "Mod_Wall",
                "Floor_",
                "Mod_Floor",
                "Ceiling_",
                "Roof_",
                "Roof",
                "DoorLeaf_",
                "PoiDoor_",
                "Door_Leaf_L",
                "Door_Leaf_R",
                "Bridge",
                "BridgeVisual_",
                "BridgeDeck_",
                "PipeBridge",
                "PipeBridgeSeg_",
                "B54GantrySign_",
                "Silo_",
                "Boxcar",
                "RailCar_",
                "Stair_",
                "Mod_Stair",
                "Prop_Veh_",
                "DrivewayCar_",
                "CurbParkedCar_",
                "RoadCar_",
                "LotVehicle_",
                "VignetteVeh_",
                "Prop_Fence_MetalWall_4m_V4",
                "Prop_Wall_GardenLow_4m",
                "Prop_GardenGate_BrickWall_Open_4m",
                "JerseyBarrier",
                "Sandbag",
                "Barricade",
                "Crate",
                "Container",
                "Cabinet",
                "Shelf",
                "Locker",
                "Wardrobe",
                "Dresser",
                "Nightstand",
                "Bookcase",
                "Table",
                "Desk",
                "Counter",
                "Bed",
                "Sofa",
                "Couch",
                "Chair",
                "Bench",
                "Dumpster",
                "Pallet",
                "Barrel",
                "Drum",
                "Loot_",
                "Prop_Loot_",
                "OutpostChest",
                "Box_",
            };

            private static readonly string[] XRayExcludeTokens =
            {
                "GroundCover_3D",
                "ApocIvy_",
                "ApocWeed_",
                "V6_Glass",
                "V6_Detail",
                "Mod_EavesGutter_",
                "Mod_CornerDownspout_",
                "Mod_WindowShutters_",
                "Shutters_",
                "Prop_WindowCurtain_",
                "Prop_WallFramesMirror_",
                "Prop_Clutter_",
                "Prop_Rug_",
                "Prop_TreeStumpCluster_",
                "Mod_BeltCornice_",
                "Mod_CornerPillar_",
                "IntCornerPatch_",
                "Mod_RoofParapet_",
                "Mod_EntranceCanopy_",
                "Prop_Mailbox_V3",
                "Prop_Bollard_DE",
                "Prop_TrafficConesCluster_V5",
                "Prop_TrashBagPile_V5",
                "Prop_KiddiePoolToys_V5",
                "Prop_EvacLuggage_V4",
                "Prop_CampfireRing_V5",
                "Prop_GardenPlanterCluster_V5",
                "Prop_BikeRack_V3",
                "Prop_ShoppingCart_V4",
                "Portal_Beacon",
                "Tunnel_CableTray",
                "S05_RailTrack",
                "S05_CheckpointGate_Arch_Mat_AmberEmissive",
                "Fountain_BeaconBand",
                "Fountain_BeaconCageBase",
                "Heli_WindTopBeacon",
                "Mat_SignQuarantine",
                "Portal_Sign",
                "Portal_LampBox",
                "CourtyardLamp_",
                "SoilBed",
                "BrS_Cutwater_",
                "vig_bruecke_barrikade_Warn",
                "Heli_CardinalTick",
                "HeroExfilVisual",
                "Decal",
                "Poster",
                "Banner",
                "Cable",
                "Railing",
                "BridgeRail",
                "Downspout",
                "Gutter",
                "Trim",
                "Curb",
                "Roads_",
                "Sidewalks_",
                "Alleys_",
                "Plazas_",
                "PavedZone_",
                "Driveways_",
                "Walkways_",
                "Terraces_",
                "BallastBed",
                "Waterway_",
                "Tree_",
                "Hedge",
                "Chainlink",
                "MetalMesh",
                "Fence_Wood",
                "GasCylinderCage",
                "Grass",
                "Fern",
                "Bush",
                "Weed",
            };

            private static readonly string[] TransparentFenceTokens =
            {
                "Prop_ChainlinkFence_4m_V4",
                "Prop_Fence_MetalMesh_4m",
                "Prop_Fence_WoodPicket_4m",
                "Prop_GasCylinderCage_V5",
                "Chainlink",
                "MetalMesh",
                "RoadEndFence",
                "IndFence",
                "GasCylinderCage",
            };

            private static readonly string[] TransparentOpenGateTokens =
            {
                "Prop_GardenGate_Hedge_Open_4m",
                "Prop_GardenGate_MetalMesh_Open_4m",
            };

            private static readonly string[] TransparentHedgeTokens =
            {
                "Prop_Hedge_Trimmed_4m",
                "Prop_Hedge",
                "ParkingLotHedge",
            };

            private static readonly string[] GateTokens =
            {
                "Prop_GardenGate",
                "ParcelGate_",
                "BackGardenGate_",
                "AllotmentFenceGate_",
                "BlockGardenFenceGate_",
            };

            private static readonly string[] TransparentOrTentPoiDoorStyles =
            {
                "auto_slide_glass",
                "glass_alu_double",
                "tent_vestibule",
            };

            private static readonly string[] BarkTokens = { "bark", "trunk", "stem", "wood" };
            private static readonly string[] CanopyExcludeTokens = { "leaf", "leaves", "foliage", "needle", "canopy", "crown", "twig" };

            public static int GetBallisticMask()
            {
                int movementOnly = LayerMask.NameToLayer("MovementOnly");
                return movementOnly >= 0
                    ? (Physics.DefaultRaycastLayers & ~(1 << movementOnly))
                    : Physics.DefaultRaycastLayers;
            }

            private static bool IsActiveWithinRoot(GameObject go, Transform prefabRoot)
            {
                if (go == null) return false;
                if (prefabRoot == null) return go.activeInHierarchy;
                for (Transform cur = go.transform; cur != null; cur = cur.parent)
                {
                    if (!cur.gameObject.activeSelf) return false;
                    if (cur == prefabRoot) return true;
                }

                return false;
            }

            private static bool IsOnBallisticLayer(Collider col, Transform prefabRoot = null)
            {
                if (col == null || !col.enabled || col.isTrigger || !IsActiveWithinRoot(col.gameObject, prefabRoot)) return false;
                int mask = GetBallisticMask();
                return (mask & (1 << col.gameObject.layer)) != 0;
            }

            private static bool IsOnMovementOnlyLayer(GameObject go)
            {
                int movementOnly = LayerMask.NameToLayer("MovementOnly");
                return movementOnly >= 0 && go != null && go.layer == movementOnly;
            }

            private static bool MeshesMatchGeometrically(Mesh a, Mesh b)
            {
                if (a == null || b == null) return false;
                if (a == b) return true;
                if (a.vertexCount != b.vertexCount) return false;
                Bounds ba = a.bounds;
                Bounds bb = b.bounds;
                return Mathf.Abs(ba.center.x - bb.center.x) <= 0.002f &&
                       Mathf.Abs(ba.center.y - bb.center.y) <= 0.002f &&
                       Mathf.Abs(ba.center.z - bb.center.z) <= 0.002f &&
                       Mathf.Abs(ba.extents.x - bb.extents.x) <= 0.002f &&
                       Mathf.Abs(ba.extents.y - bb.extents.y) <= 0.002f &&
                       Mathf.Abs(ba.extents.z - bb.extents.z) <= 0.002f;
            }

            private static bool HasMatchingConcaveOwnMeshCollider(MeshCollider mc)
            {
                if (mc == null || mc.convex || mc.sharedMesh == null) return false;
                MeshFilter mf = mc.GetComponent<MeshFilter>();
                if (mf == null || !MeshesMatchGeometrically(mc.sharedMesh, mf.sharedMesh)) return false;
                MeshRenderer mr = mc.GetComponent<MeshRenderer>();
                return mr != null && mr.enabled;
            }

            private static bool HasOwnMatchingDefaultConcaveMeshCollider(
                MeshRenderer mr,
                Mesh sharedMesh,
                List<MeshCollider> mcScratch)
            {
                if (mr == null || sharedMesh == null) return false;

                mcScratch.Clear();
                mr.GetComponents(mcScratch);
                for (int i = 0; i < mcScratch.Count; i++)
                {
                    MeshCollider mc = mcScratch[i];
                    if (mc != null && mc.enabled && !mc.isTrigger && !mc.convex &&
                        mc.gameObject.layer == 0 && MeshesMatchGeometrically(mc.sharedMesh, sharedMesh))
                    {
                        return true;
                    }
                }

                Transform parent = mr.transform.parent;
                if (parent != null &&
                    mr.transform.localPosition.sqrMagnitude < 1e-8f &&
                    Quaternion.Angle(mr.transform.localRotation, Quaternion.identity) < 0.01f &&
                    (mr.transform.localScale - Vector3.one).sqrMagnitude < 1e-8f)
                {
                    mcScratch.Clear();
                    parent.GetComponents(mcScratch);
                    for (int i = 0; i < mcScratch.Count; i++)
                    {
                        MeshCollider mc = mcScratch[i];
                        if (mc != null && mc.enabled && !mc.isTrigger && !mc.convex &&
                            mc.gameObject.layer == 0 && MeshesMatchGeometrically(mc.sharedMesh, sharedMesh))
                        {
                            return true;
                        }
                    }
                }

                return false;
            }

            private static bool HasAncestorNamePrefix(Transform tf, string prefix)
            {
                for (Transform cur = tf; cur != null; cur = cur.parent)
                {
                    if (cur.name.StartsWith(prefix, StringComparison.Ordinal))
                        return true;
                }

                return false;
            }

            private static Matrix4x4 ComputeRelativeMatrix(Transform tf, Transform root)
            {
                if (tf == null || tf == root) return Matrix4x4.identity;
                Matrix4x4 m = Matrix4x4.identity;
                for (Transform cur = tf; cur != null && cur != root; cur = cur.parent)
                {
                    m = Matrix4x4.TRS(cur.localPosition, cur.localRotation, cur.localScale) * m;
                }

                return m;
            }

            private static bool HasAncestorNameContains(Transform tf, string token)
            {
                for (Transform cur = tf; cur != null; cur = cur.parent)
                {
                    if (cur.name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }

                return false;
            }

            private static bool IsExcludedPoiDoorPart(Transform tf)
            {
                Transform poiDoorRoot = null;
                for (Transform cur = tf; cur != null; cur = cur.parent)
                {
                    if (cur.name.StartsWith("PoiDoor_", StringComparison.Ordinal))
                    {
                        poiDoorRoot = cur;
                        break;
                    }
                }

                if (poiDoorRoot == null) return false;
                if (ContainsAnyIgnoreCase(poiDoorRoot.name, TransparentOrTentPoiDoorStyles))
                    return true;

                string pref = GetPrefabAssetName(poiDoorRoot.gameObject);
                if (ContainsAnyIgnoreCase(pref, new[] { "AutoSlideGlass", "GlassAluDouble", "TentVestibule" }))
                    return true;

                for (Transform cur = tf; cur != null && cur != poiDoorRoot; cur = cur.parent)
                {
                    if (cur.name.IndexOf("Door_Frame", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }

                return false;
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
                }

                Physics.SyncTransforms();
                return active;
            }

            public static string FormatViolation(
                string mapName,
                string checkId,
                string path,
                Vector3 pos,
                string colliderDesc,
                string detail)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "[{0}] [{1}] {2} | Pos=({3:F2},{4:F2},{5:F2}) | {6} | {7}",
                    mapName,
                    checkId,
                    path,
                    pos.x,
                    pos.y,
                    pos.z,
                    colliderDesc,
                    detail);
            }

            public static void AssertNoViolations(string mapName, string checkId, List<string> violations)
            {
                if (violations.Count == 0) return;

                var sb = new StringBuilder();
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "[{0}] [{1}] Found {2} violation(s):\n",
                    mapName,
                    checkId,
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
                for (Transform cur = t; cur != null; cur = cur.parent)
                {
                    parts.Push(cur.name);
                }

                return string.Join("/", parts);
            }

            private static string GetPrefabAssetName(GameObject go)
            {
                if (go == null) return string.Empty;
                UnityEngine.Object src = PrefabUtility.GetCorrespondingObjectFromSource(go);
                return src != null ? src.name : string.Empty;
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
                    || n.StartsWith("Compiled_", StringComparison.Ordinal)
                    || n.StartsWith("Floor_", StringComparison.Ordinal)
                    || n.StartsWith("Bridge_", StringComparison.Ordinal)
                    || n.StartsWith("PipeBridge_", StringComparison.Ordinal)
                    || n.StartsWith("Helipad_", StringComparison.Ordinal)
                    || n.StartsWith("RailTrack_", StringComparison.Ordinal)
                    || n.StartsWith("Building_", StringComparison.Ordinal)
                    || n.StartsWith("Poi_", StringComparison.OrdinalIgnoreCase);
            }

            private static bool IsIgnoredCollider(Collider col)
            {
                if (col == null || col is TerrainCollider || col is CharacterController) return true;
                string name = col.gameObject.name;
                if (ContainsAnyIgnoreCase(name, IgnoredColliderTokens)) return true;
                if (col.transform.parent != null &&
                    (col.transform.parent.name.IndexOf("InteriorVolume", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     col.transform.parent.name.IndexOf("ExfilZone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     col.transform.parent.name.IndexOf("NavMesh", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return true;
                }

                return false;
            }

            private static bool IsWhitelistedGameplayCollider(Collider col)
            {
                if (col == null) return false;
                string n = col.gameObject.name;
                if (ContainsAnyIgnoreCase(n, GameplayWhitelistTokens)) return true;
                if (col.transform.parent != null && ContainsAnyIgnoreCase(col.transform.parent.name, GameplayWhitelistTokens))
                    return true;
                return false;
            }

            private static bool IsAnimatedEnemyRoot(Transform t)
            {
                if (t == null) return false;
                string n = t.name;
                string pn = t.parent != null ? t.parent.name : string.Empty;
                string pref = GetPrefabAssetName(t.gameObject);
                if (n.StartsWith("StreetPatrol_", StringComparison.Ordinal) ||
                    n.StartsWith("Zombie_", StringComparison.Ordinal) ||
                    n.StartsWith("Raider_", StringComparison.Ordinal) ||
                    pn.StartsWith("StreetPatrol_", StringComparison.Ordinal) ||
                    pn.StartsWith("Zombie_", StringComparison.Ordinal) ||
                    pn.StartsWith("Raider_", StringComparison.Ordinal) ||
                    pref.StartsWith("Zombie_", StringComparison.Ordinal) ||
                    pref.StartsWith("Raider_", StringComparison.Ordinal))
                {
                    return true;
                }

                return t.GetComponentInChildren<SkinnedMeshRenderer>(true) != null &&
                       t.GetComponentInChildren<MeshRenderer>(true) == null;
            }

            private static bool IsTreeObject(Transform t)
            {
                for (Transform cur = t; cur != null; cur = cur.parent)
                {
                    string n = cur.name;
                    if (n.StartsWith("Tree_", StringComparison.Ordinal) ||
                        n.IndexOf("Prop_Tree_", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                    string pref = GetPrefabAssetName(cur.gameObject);
                    if (pref.IndexOf("Prop_Tree_", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }

                return false;
            }

            private static bool IsLowLodSibling(Transform t)
            {
                string n = t.name;
                if (!(n.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase) ||
                      n.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase) ||
                      n.EndsWith("_LOD3", StringComparison.OrdinalIgnoreCase)))
                {
                    return false;
                }

                Transform parent = t.parent;
                if (parent == null) return false;
                string baseName = n.Substring(0, n.Length - 5);
                return parent.Find(baseName + "_LOD0") != null || parent.Find(baseName) != null;
            }

            private static bool IsMaterialAlphaZero(Material mat)
            {
                if (mat == null || mat.shader == null) return true;
                string sn = mat.shader.name ?? string.Empty;
                bool isTransparent = mat.renderQueue >= 3000
                    || (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") >= 0.5f)
                    || sn.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!isTransparent) return false;
                if (mat.HasProperty("_BaseColor")) return mat.GetColor("_BaseColor").a <= 0.01f;
                if (mat.HasProperty("_Color")) return mat.GetColor("_Color").a <= 0.01f;
                return false;
            }

            private static bool IsSolidBallisticMaterial(Material mat)
            {
                if (mat == null || mat.shader == null) return false;
                if (IsMaterialAlphaZero(mat)) return false;

                string sn = mat.shader.name ?? string.Empty;
                string mn = mat.name ?? string.Empty;

                if (mat.renderQueue >= 2950) return false;
                if (mat.HasProperty("_Surface") && mat.GetFloat("_Surface") >= 0.5f) return false;
                if (mat.HasProperty("_AlphaClip") && mat.GetFloat("_AlphaClip") >= 0.5f) return false;
                if (sn.IndexOf("ZSE/FoliageWind", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sn.IndexOf("ZSE/FoliageCutout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sn.IndexOf("Cutout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sn.IndexOf("Transparent", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sn.IndexOf("Foliage", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }

                if (ContainsAnyIgnoreCase(mn, TransparentOrCutoutMatTokens))
                    return false;

                return true;
            }

            private static void GetSolidSubmeshes(MeshRenderer mr, Mesh mesh, List<int> outSubmeshes)
            {
                outSubmeshes.Clear();
                if (mr == null || mesh == null) return;
                if (ContainsAnyIgnoreCase(mr.gameObject.name, NonSolidDecoTokens)) return;

                Material[] mats = mr.sharedMaterials;
                int smCount = mesh.subMeshCount;
                for (int sm = 0; sm < smCount; sm++)
                {
                    Material mat = (mats != null && sm < mats.Length) ? mats[sm] : null;
                    if (IsSolidBallisticMaterial(mat))
                    {
                        outSubmeshes.Add(sm);
                    }
                }
            }

            private static void CollectBackingSolidBindings(
                Collider col,
                MeshBvhCache meshCache,
                List<SolidMeshBinding> outBindings,
                bool allowParentFallback,
                Transform prefabRoot = null,
                bool useNativeTransformMatrices = false)
            {
                outBindings.Clear();
                var rends = new List<MeshRenderer>(16);
                col.GetComponentsInChildren(prefabRoot != null, rends);
                AddSolidBindingsFromRenderers(rends, meshCache, outBindings, prefabRoot, useNativeTransformMatrices);

                if (outBindings.Count > 0 || !allowParentFallback) return;

                Transform parent = col.transform.parent;
                if (parent != null && !IsLargeContainer(parent))
                {
                    parent.GetComponentsInChildren(prefabRoot != null, rends);
                    AddSolidBindingsFromRenderers(rends, meshCache, outBindings, prefabRoot, useNativeTransformMatrices);
                    if (outBindings.Count > 0) return;
                }

                if (prefabRoot == null)
                {
                    GameObject prefRoot = PrefabUtility.GetNearestPrefabInstanceRoot(col.gameObject);
                    if (prefRoot != null && prefRoot != col.gameObject && !IsLargeContainer(prefRoot.transform))
                    {
                        prefRoot.GetComponentsInChildren(false, rends);
                        AddSolidBindingsFromRenderers(rends, meshCache, outBindings, prefabRoot: null, useNativeTransformMatrices: false);
                    }
                }
            }

            private static void AddSolidBindingsFromRenderers(
                List<MeshRenderer> rends,
                MeshBvhCache meshCache,
                List<SolidMeshBinding> outBindings,
                Transform prefabRoot,
                bool useNativeTransformMatrices)
            {
                var submeshes = new List<int>(8);
                for (int i = 0; i < rends.Count; i++)
                {
                    MeshRenderer mr = rends[i];
                    if (mr == null || !mr.enabled || !IsActiveWithinRoot(mr.gameObject, prefabRoot)) continue;
                    if (IsLowLodSibling(mr.transform)) continue;

                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;

                    GetSolidSubmeshes(mr, mf.sharedMesh, submeshes);
                    if (submeshes.Count == 0) continue;

                    MeshTriBvh bvh = meshCache.GetOrBuild(mf.sharedMesh, submeshes);
                    if (bvh == null || bvh.Tris.Length == 0) continue;

                    Matrix4x4 l2w = (prefabRoot != null && !useNativeTransformMatrices)
                        ? ComputeRelativeMatrix(mr.transform, prefabRoot)
                        : mr.transform.localToWorldMatrix;
                    Matrix4x4 w2l = (prefabRoot != null && !useNativeTransformMatrices)
                        ? l2w.inverse
                        : mr.transform.worldToLocalMatrix;
                    Vector3 sx = l2w.GetColumn(0);
                    Vector3 sy = l2w.GetColumn(1);
                    Vector3 sz = l2w.GetColumn(2);
                    float minScale = Mathf.Min(sx.magnitude, Mathf.Min(sy.magnitude, sz.magnitude));

                    Bounds wb = TransformLocalAabb(bvh.LocalMin, bvh.LocalMax, l2w);
                    outBindings.Add(new SolidMeshBinding
                    {
                        Renderer = mr,
                        Transform = mr.transform,
                        LocalToWorld = l2w,
                        WorldToLocal = w2l,
                        MinAxisScale = minScale,
                        WorldBounds = wb,
                        Bvh = bvh,
                    });
                }
            }

            private static Bounds TransformLocalAabb(Vector3 localMin, Vector3 localMax, Matrix4x4 l2w)
            {
                Vector3 c0 = l2w.MultiplyPoint3x4(new Vector3(localMin.x, localMin.y, localMin.z));
                var b = new Bounds(c0, Vector3.zero);
                b.Encapsulate(l2w.MultiplyPoint3x4(new Vector3(localMax.x, localMin.y, localMin.z)));
                b.Encapsulate(l2w.MultiplyPoint3x4(new Vector3(localMin.x, localMax.y, localMin.z)));
                b.Encapsulate(l2w.MultiplyPoint3x4(new Vector3(localMax.x, localMax.y, localMin.z)));
                b.Encapsulate(l2w.MultiplyPoint3x4(new Vector3(localMin.x, localMin.y, localMax.z)));
                b.Encapsulate(l2w.MultiplyPoint3x4(new Vector3(localMax.x, localMin.y, localMax.z)));
                b.Encapsulate(l2w.MultiplyPoint3x4(new Vector3(localMin.x, localMax.y, localMax.z)));
                b.Encapsulate(l2w.MultiplyPoint3x4(new Vector3(localMax.x, localMax.y, localMax.z)));
                return b;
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

            private static bool RaycastSingleColliderAnalytic(
                Collider col,
                Matrix4x4 colL2W,
                Matrix4x4 colW2L,
                Vector3 rayOrigin,
                Vector3 rayDir,
                float maxDist,
                out float hitDist,
                out Vector3 hitPoint)
            {
                hitDist = 0f;
                hitPoint = Vector3.zero;

                Vector3 lo = colW2L.MultiplyPoint3x4(rayOrigin);
                Vector3 ld = colW2L.MultiplyVector(rayDir);
                float ldLen = ld.magnitude;
                if (ldLen < 1e-6f) return false;
                Vector3 ldN = ld / ldLen;
                float localMax = maxDist * ldLen;

                bool hit = false;
                float localT = 0f;

                if (col is BoxCollider bc)
                {
                    Vector3 bMin = bc.center - bc.size * 0.5f;
                    Vector3 bMax = bc.center + bc.size * 0.5f;
                    hit = RaySlabIntersect(lo, ldN, bMin, bMax, localMax, out localT);
                }
                else if (col is SphereCollider sc)
                {
                    hit = RaySphereIntersect(lo - sc.center, ldN, sc.radius, localMax, out localT);
                }
                else if (col is CapsuleCollider cc)
                {
                    hit = RayCapsuleIntersect(lo - cc.center, ldN, cc.direction, cc.radius, cc.height, localMax, out localT);
                }

                if (!hit) return false;
                Vector3 lh = lo + ldN * localT;
                hitPoint = colL2W.MultiplyPoint3x4(lh);
                hitDist = Vector3.Dot(hitPoint - rayOrigin, rayDir);
                return hitDist >= 0f && hitDist <= maxDist;
            }

            private static bool RaySlabIntersect(Vector3 o, Vector3 d, Vector3 bMin, Vector3 bMax, float maxT, out float hitT)
            {
                hitT = 0f;
                float tMin = 0f;
                float tMax = maxT;

                for (int axis = 0; axis < 3; axis++)
                {
                    float oa = axis == 0 ? o.x : (axis == 1 ? o.y : o.z);
                    float da = axis == 0 ? d.x : (axis == 1 ? d.y : d.z);
                    float mn = axis == 0 ? bMin.x : (axis == 1 ? bMin.y : bMin.z);
                    float mx = axis == 0 ? bMax.x : (axis == 1 ? bMax.y : bMax.z);

                    if (Mathf.Abs(da) < 1e-8f)
                    {
                        if (oa < mn || oa > mx) return false;
                    }
                    else
                    {
                        float inv = 1f / da;
                        float t1 = (mn - oa) * inv;
                        float t2 = (mx - oa) * inv;
                        if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                        if (t1 > tMin) tMin = t1;
                        if (t2 < tMax) tMax = t2;
                        if (tMin > tMax) return false;
                    }
                }

                hitT = tMin;
                return hitT >= 0f && hitT <= maxT;
            }

            private static bool RaySphereIntersect(Vector3 o, Vector3 d, float r, float maxT, out float hitT)
            {
                hitT = 0f;
                float b = Vector3.Dot(o, d);
                float c = Vector3.Dot(o, o) - r * r;
                if (c <= 0f) { hitT = 0f; return true; }
                if (b > 0f) return false;
                float disc = b * b - c;
                if (disc < 0f) return false;
                float t = -b - Mathf.Sqrt(disc);
                if (t < 0f || t > maxT) return false;
                hitT = t;
                return true;
            }

            private static bool RayCapsuleIntersect(Vector3 o, Vector3 d, int direction, float radius, float height, float maxT, out float hitT)
            {
                hitT = float.MaxValue;
                float halfCyl = Mathf.Max(0f, height * 0.5f - radius);
                Vector3 axis = direction == 0 ? Vector3.right : (direction == 2 ? Vector3.forward : Vector3.up);
                Vector3 pA = -axis * halfCyl;
                Vector3 pB = axis * halfCyl;

                // Cap spheres
                if (RaySphereIntersect(o - pA, d, radius, maxT, out float ta) && ta < hitT) hitT = ta;
                if (RaySphereIntersect(o - pB, d, radius, maxT, out float tb) && tb < hitT) hitT = tb;

                // Infinite cylinder along axis clipped to [-halfCyl, halfCyl]
                Vector3 dPerp = d - axis * Vector3.Dot(d, axis);
                Vector3 oPerp = o - axis * Vector3.Dot(o, axis);
                float a = Vector3.Dot(dPerp, dPerp);
                if (a > 1e-8f)
                {
                    float b = Vector3.Dot(oPerp, dPerp);
                    float c = Vector3.Dot(oPerp, oPerp) - radius * radius;
                    float disc = b * b - a * c;
                    if (disc >= 0f)
                    {
                        float t = (-b - Mathf.Sqrt(disc)) / a;
                        if (t >= 0f && t <= maxT && t < hitT)
                        {
                            float proj = Vector3.Dot(o + d * t, axis);
                            if (proj >= -halfCyl && proj <= halfCyl)
                                hitT = t;
                        }
                    }
                }

                return hitT <= maxT;
            }

            private static void GetLocalColliderBox(Collider col, out Vector3 center, out Vector3 size)
            {
                if (col is BoxCollider bc)
                {
                    center = bc.center;
                    size = bc.size;
                }
                else if (col is SphereCollider sc)
                {
                    center = sc.center;
                    size = Vector3.one * (sc.radius * 2f);
                }
                else if (col is CapsuleCollider cc)
                {
                    center = cc.center;
                    float d = cc.radius * 2f;
                    float h = Mathf.Max(d, cc.height);
                    size = cc.direction == 0
                        ? new Vector3(h, d, d)
                        : (cc.direction == 2 ? new Vector3(d, d, h) : new Vector3(d, h, d));
                }
                else if (col is MeshCollider mc && mc.sharedMesh != null)
                {
                    Bounds mb = mc.sharedMesh.bounds;
                    center = mb.center;
                    size = mb.size;
                }
                else
                {
                    center = Vector3.zero;
                    size = Vector3.zero;
                }
            }

            private static bool IsHitBackedBySolidMesh(
                List<SolidMeshBinding> bindings,
                Vector3 rayOrigin,
                Vector3 rayDir,
                float hitDist,
                Vector3 hitPoint,
                float tol,
                out float nearestDist)
            {
                nearestDist = float.MaxValue;
                float minSegT = Mathf.Max(0f, hitDist - tol);
                float maxSegT = hitDist + tol;

                // Pass 1: exact ray-triangle hit within tolerance along ray
                for (int i = 0; i < bindings.Count; i++)
                {
                    SolidMeshBinding b = bindings[i];
                    Vector3 segStart = rayOrigin + rayDir * minSegT;
                    Vector3 segEnd = rayOrigin + rayDir * maxSegT;
                    Vector3 sMin = Vector3.Min(segStart, segEnd);
                    Vector3 sMax = Vector3.Max(segStart, segEnd);
                    Bounds wb = b.WorldBounds;
                    if (wb.max.x < sMin.x - tol || wb.min.x > sMax.x + tol ||
                        wb.max.y < sMin.y - tol || wb.min.y > sMax.y + tol ||
                        wb.max.z < sMin.z - tol || wb.min.z > sMax.z + tol)
                    {
                        continue;
                    }

                    if (b.Bvh.HasRayHitNearWorldDist(b.WorldToLocal, b.LocalToWorld, rayOrigin, rayDir, hitDist, tol))
                    {
                        nearestDist = 0f;
                        return true;
                    }
                }

                // Pass 2: closest point to any visible solid triangle within tolerance
                float best = float.MaxValue;
                for (int i = 0; i < bindings.Count; i++)
                {
                    SolidMeshBinding b = bindings[i];
                    Bounds wb = b.WorldBounds;
                    float dx = hitPoint.x < wb.min.x ? wb.min.x - hitPoint.x : (hitPoint.x > wb.max.x ? hitPoint.x - wb.max.x : 0f);
                    float dy = hitPoint.y < wb.min.y ? wb.min.y - hitPoint.y : (hitPoint.y > wb.max.y ? hitPoint.y - wb.max.y : 0f);
                    float dz = hitPoint.z < wb.min.z ? wb.min.z - hitPoint.z : (hitPoint.z > wb.max.z ? hitPoint.z - wb.max.z : 0f);
                    float aabbDist = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (aabbDist >= best) continue;

                    best = b.Bvh.ComputeMinWorldDistToPoint(b.WorldToLocal, b.LocalToWorld, b.MinAxisScale, hitPoint, best);
                    if (best <= tol)
                    {
                        nearestDist = best;
                        return true;
                    }
                }

                nearestDist = best;
                return false;
            }

            private static void EvaluateColliderSilhouetteRays(
                Collider col,
                Matrix4x4 colL2W,
                Matrix4x4 colW2L,
                Bounds worldBounds,
                List<SolidMeshBinding> bindings,
                bool strictShotHeight,
                bool usePhysicsRaycast,
                out int totalHits,
                out int airHits,
                out float maxAirDist,
                out int shotHeightAirHits,
                out float maxShotHeightAirDist,
                out Vector3 worstAirPos,
                bool prefabAnalyticGrid = false)
            {
                totalHits = 0;
                airHits = 0;
                maxAirDist = 0f;
                shotHeightAirHits = 0;
                maxShotHeightAirDist = 0f;
                worstAirPos = worldBounds.center;

                GetLocalColliderBox(col, out Vector3 lc, out Vector3 ls);
                if (ls.x < 1e-4f || ls.y < 1e-4f || ls.z < 1e-4f) return;

                Vector3 he = ls * 0.5f;
                float pad = prefabAnalyticGrid ? 0.25f : 0.55f;

                // 6-axis face grids (4x4 [-0.75..0.75] matching DiagnosticRunner for uninstantiated prefabs; 5x5 in scenes)
                for (int axis = 0; axis < 3; axis++)
                {
                    int uAxis = (axis + 1) % 3;
                    int vAxis = (axis + 2) % 3;
                    float uSpan = uAxis == 0 ? ls.x : (uAxis == 1 ? ls.y : ls.z);
                    float vSpan = vAxis == 0 ? ls.x : (vAxis == 1 ? ls.y : ls.z);
                    float nSpan = axis == 0 ? ls.x : (axis == 1 ? ls.y : ls.z);
                    int steps = prefabAnalyticGrid ? 4 : (Mathf.Max(uSpan, vSpan) >= 0.25f ? 5 : 3);

                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        for (int iu = 0; iu < steps; iu++)
                        {
                            float fu = steps == 1 ? 0.5f : (prefabAnalyticGrid ? (0.125f + 0.75f * iu / (steps - 1)) : (0.10f + 0.80f * iu / (steps - 1)));
                            float uOff = (fu - 0.5f) * uSpan;
                            for (int iv = 0; iv < steps; iv++)
                            {
                                float fv = steps == 1 ? 0.5f : (prefabAnalyticGrid ? (0.125f + 0.75f * iv / (steps - 1)) : (0.10f + 0.80f * iv / (steps - 1)));
                                float vOff = (fv - 0.5f) * vSpan;

                                Vector3 localOrigin = lc;
                                Vector3 localDir = Vector3.zero;
                                SetAxis(ref localOrigin, axis, GetAxis(lc, axis) + sign * (nSpan * 0.5f + pad));
                                SetAxis(ref localOrigin, uAxis, GetAxis(lc, uAxis) + uOff);
                                SetAxis(ref localOrigin, vAxis, GetAxis(lc, vAxis) + vOff);
                                SetAxis(ref localDir, axis, -sign);

                                Vector3 wOrigin = colL2W.MultiplyPoint3x4(localOrigin);
                                Vector3 wDir = colL2W.MultiplyVector(localDir);
                                float wDirLen = wDir.magnitude;
                                if (wDirLen < 1e-6f) continue;
                                wDir /= wDirLen;
                                float maxDist = (nSpan + pad * 2f) * wDirLen + 0.2f;

                                TestSingleSilhouetteRay(
                                    col,
                                    colL2W,
                                    colW2L,
                                    bindings,
                                    wOrigin,
                                    wDir,
                                    maxDist,
                                    Check1NormalTolMeters,
                                    usePhysicsRaycast,
                                    isShotHeight: false,
                                    ref totalHits,
                                    ref airHits,
                                    ref maxAirDist,
                                    ref shotHeightAirHits,
                                    ref maxShotHeightAirDist,
                                    ref worstAirPos);
                            }
                        }
                    }
                }

                // Horizontal shot-height rays (0.50m, 1.10m, 1.55m above object bottom)
                if (strictShotHeight)
                {
                    Vector3 worldCenter = worldBounds.center;
                    Vector3 horizX = colL2W.MultiplyVector(Vector3.right);
                    horizX.y = 0f;
                    if (horizX.sqrMagnitude < 1e-4f) horizX = Vector3.right;
                    horizX.Normalize();

                    Vector3 horizZ = Vector3.Cross(Vector3.up, horizX).normalized;
                    float projX = Mathf.Abs(Vector3.Dot(horizX, colL2W.MultiplyVector(Vector3.right * he.x)))
                        + Mathf.Abs(Vector3.Dot(horizX, colL2W.MultiplyVector(Vector3.up * he.y)))
                        + Mathf.Abs(Vector3.Dot(horizX, colL2W.MultiplyVector(Vector3.forward * he.z)));
                    float projZ = Mathf.Abs(Vector3.Dot(horizZ, colL2W.MultiplyVector(Vector3.right * he.x)))
                        + Mathf.Abs(Vector3.Dot(horizZ, colL2W.MultiplyVector(Vector3.up * he.y)))
                        + Mathf.Abs(Vector3.Dot(horizZ, colL2W.MultiplyVector(Vector3.forward * he.z)));

                    for (int hi = 0; hi < HorizontalShotHeights.Length; hi++)
                    {
                        float y = worldBounds.min.y + HorizontalShotHeights[hi];
                        if (y < worldBounds.min.y + 0.08f || y > worldBounds.max.y - 0.04f)
                            continue;

                        for (int s = 0; s < 5; s++)
                        {
                            float frac = -0.76f + 1.52f * s / 4f;

                            // Rays along ±horizX
                            Vector3 oXPos = new Vector3(worldCenter.x, y, worldCenter.z) + horizZ * (frac * projZ) + horizX * (projX + pad);
                            Vector3 oXNeg = new Vector3(worldCenter.x, y, worldCenter.z) + horizZ * (frac * projZ) - horizX * (projX + pad);
                            TestSingleSilhouetteRay(col, colL2W, colW2L, bindings, oXPos, -horizX, (projX + pad) * 2f + 0.2f, Check1ShotHeightTolMeters, usePhysicsRaycast, true, ref totalHits, ref airHits, ref maxAirDist, ref shotHeightAirHits, ref maxShotHeightAirDist, ref worstAirPos);
                            TestSingleSilhouetteRay(col, colL2W, colW2L, bindings, oXNeg, horizX, (projX + pad) * 2f + 0.2f, Check1ShotHeightTolMeters, usePhysicsRaycast, true, ref totalHits, ref airHits, ref maxAirDist, ref shotHeightAirHits, ref maxShotHeightAirDist, ref worstAirPos);

                            // Rays along ±horizZ
                            Vector3 oZPos = new Vector3(worldCenter.x, y, worldCenter.z) + horizX * (frac * projX) + horizZ * (projZ + pad);
                            Vector3 oZNeg = new Vector3(worldCenter.x, y, worldCenter.z) + horizX * (frac * projX) - horizZ * (projZ + pad);
                            TestSingleSilhouetteRay(col, colL2W, colW2L, bindings, oZPos, -horizZ, (projZ + pad) * 2f + 0.2f, Check1ShotHeightTolMeters, usePhysicsRaycast, true, ref totalHits, ref airHits, ref maxAirDist, ref shotHeightAirHits, ref maxShotHeightAirDist, ref worstAirPos);
                            TestSingleSilhouetteRay(col, colL2W, colW2L, bindings, oZNeg, horizZ, (projZ + pad) * 2f + 0.2f, Check1ShotHeightTolMeters, usePhysicsRaycast, true, ref totalHits, ref airHits, ref maxAirDist, ref shotHeightAirHits, ref maxShotHeightAirDist, ref worstAirPos);
                        }
                    }
                }
            }

            private static void TestSingleSilhouetteRay(
                Collider col,
                Matrix4x4 colL2W,
                Matrix4x4 colW2L,
                List<SolidMeshBinding> bindings,
                Vector3 rayOrigin,
                Vector3 rayDir,
                float maxDist,
                float tol,
                bool usePhysicsRaycast,
                bool isShotHeight,
                ref int totalHits,
                ref int airHits,
                ref float maxAirDist,
                ref int shotHeightAirHits,
                ref float maxShotHeightAirDist,
                ref Vector3 worstAirPos)
            {
                bool hit;
                float hitDist;
                Vector3 hitPoint;
                if (usePhysicsRaycast)
                {
                    hit = col.Raycast(new Ray(rayOrigin, rayDir), out RaycastHit rh, maxDist);
                    hitDist = rh.distance;
                    hitPoint = rh.point;
                }
                else
                {
                    hit = RaycastSingleColliderAnalytic(col, colL2W, colW2L, rayOrigin, rayDir, maxDist, out hitDist, out hitPoint);
                }

                if (!hit) return;

                totalHits++;
                if (!IsHitBackedBySolidMesh(bindings, rayOrigin, rayDir, hitDist, hitPoint, tol, out float nearestDist))
                {
                    airHits++;
                    if (nearestDist > maxAirDist)
                    {
                        maxAirDist = nearestDist;
                        worstAirPos = hitPoint;
                    }

                    if (isShotHeight)
                    {
                        shotHeightAirHits++;
                        if (nearestDist > maxShotHeightAirDist)
                            maxShotHeightAirDist = nearestDist;
                    }
                }
            }

            private static float GetAxis(Vector3 v, int axis) => axis == 0 ? v.x : (axis == 1 ? v.y : v.z);

            private static void SetAxis(ref Vector3 v, int axis, float value)
            {
                if (axis == 0) v.x = value;
                else if (axis == 1) v.y = value;
                else v.z = value;
            }

            private static string GetAssetLabel(GameObject go)
            {
                string pref = GetPrefabAssetName(go);
                return string.IsNullOrEmpty(pref) ? go.name : pref;
            }

            public static void RunCheck1ShootingAlphaWalls(
                Scene scene,
                string mapName,
                MeshBvhCache meshCache,
                List<string> violations)
            {
                var colliders = new List<Collider>(4096);
                GetAllSceneObjects(scene, colliders);
                var bindings = new List<SolidMeshBinding>(16);

                for (int i = 0; i < colliders.Count; i++)
                {
                    Collider col = colliders[i];
                    if (!IsOnBallisticLayer(col)) continue;
                    bool isPrimitive = col is BoxCollider || col is CapsuleCollider || col is SphereCollider;
                    bool isNonMatchingMesh = col is MeshCollider mc && !HasMatchingConcaveOwnMeshCollider(mc);
                    if (!isPrimitive && !isNonMatchingMesh) continue;
                    if (IsIgnoredCollider(col)) continue;
                    if (IsWhitelistedGameplayCollider(col)) continue;
                    // Trees have their own exact bark-trunk cylinder audit in Check3
                    if (col is CapsuleCollider && IsTreeObject(col.transform)) continue;
                    // Animated enemy root capsules use SkinnedMeshRenderer + CharacterBoneHitboxRig (audited by Check7)
                    if (col is CapsuleCollider && IsAnimatedEnemyRoot(col.transform)) continue;

                    CollectBackingSolidBindings(col, meshCache, bindings, allowParentFallback: true);
                    string assetLabel = GetAssetLabel(col.gameObject);

                    if (bindings.Count == 0)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check1_ShootingAlphaWall",
                            GetPath(col.transform),
                            col.bounds.center,
                            col.GetType().Name,
                            $"airHits=100% (no visible solid backing mesh; likely alpha-cutout/transparent/invisible blocker) | asset={assetLabel}"));
                        continue;
                    }

                    string parentName = col.transform.parent != null ? col.transform.parent.name : string.Empty;
                    bool isStrictShotHeight = ContainsAnyIgnoreCase($"{col.gameObject.name} {parentName} {assetLabel}", ShotHeightStrictTokens);

                    EvaluateColliderSilhouetteRays(
                        col,
                        col.transform.localToWorldMatrix,
                        col.transform.worldToLocalMatrix,
                        col.bounds,
                        bindings,
                        isStrictShotHeight,
                        usePhysicsRaycast: true,
                        out int totalHits,
                        out int airHits,
                        out float maxAirDist,
                        out int shotHeightAirHits,
                        out float maxShotHeightAirDist,
                        out Vector3 worstAirPos);

                    if (totalHits == 0) continue;
                    float ratio = airHits / (float)totalHits;
                    bool failRatio = airHits >= Check1MinAirHits && ratio > Check1AirRatioThreshold;
                    bool failShotHeight = isStrictShotHeight && shotHeightAirHits > 0;
                    if (failRatio || failShotHeight)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check1_ShootingAlphaWall",
                            GetPath(col.transform),
                            worstAirPos,
                            col.GetType().Name,
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "airHits/totalHits={0}/{1} ({2:F1}%) | maxAirDist={3:F2}m | shotHeightAir={4} (max={5:F2}m) | asset={6}",
                                airHits,
                                totalHits,
                                ratio * 100f,
                                maxAirDist,
                                shotHeightAirHits,
                                maxShotHeightAirDist,
                                assetLabel)));
                    }
                }
            }

            public static void RunCheck2TightBoundsAndXRay(
                Scene scene,
                string mapName,
                MeshBvhCache meshCache,
                List<string> violations,
                bool isHubBunker = false)
            {
                var colliders = new List<Collider>(4096);
                GetAllSceneObjects(scene, colliders);
                var bindings = new List<SolidMeshBinding>(16);

                // (a) Tight 1:1 bounds check (<= 0.06m) — skip MovementOnly & exact concave own-mesh MeshColliders
                for (int i = 0; i < colliders.Count; i++)
                {
                    Collider col = colliders[i];
                    if (!IsOnBallisticLayer(col)) continue;
                    bool isPrimitive = col is BoxCollider || col is CapsuleCollider || col is SphereCollider;
                    bool isNonMatchingMesh = col is MeshCollider mc && !HasMatchingConcaveOwnMeshCollider(mc);
                    if (!isPrimitive && !isNonMatchingMesh) continue;
                    if (IsIgnoredCollider(col)) continue;
                    if (IsWhitelistedGameplayCollider(col)) continue;
                    if (IsTreeObject(col.transform)) continue;

                    CollectBackingSolidBindings(col, meshCache, bindings, allowParentFallback: true);
                    if (bindings.Count == 0) continue;

                    if (TryCheckColliderExcess(col, col.transform.localToWorldMatrix, col.transform.worldToLocalMatrix, col.bounds, bindings, Check2BoundsMarginMeters, out float maxOver, out string detail))
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check2a_OversizedMargin",
                            GetPath(col.transform),
                            col.bounds.center,
                            col.GetType().Name,
                            $"{detail} | maxOver={maxOver:F3}m (>{Check2BoundsMarginMeters:F2}m) | asset={GetAssetLabel(col.gameObject)}"));
                    }
                }

                // (b) 0-X-Ray solid coverage check
                var renderers = new List<MeshRenderer>(8192);
                GetAllSceneObjects(scene, renderers);
                int ballisticMask = GetBallisticMask();
                var solidSubmeshes = new List<int>(8);
                var sampleCenters = new List<Vector3>(8);
                var sampleNormals = new List<Vector3>(8);
                var mcScratch = new List<MeshCollider>(4);

                int totalDoorLeaves = 0;
                int coveredDoorLeaves = 0;
                int totalPoiDoorLeaves = 0;
                int coveredPoiDoorLeaves = 0;
                var checkedStairRoots = new HashSet<Transform>();

                for (int i = 0; i < renderers.Count; i++)
                {
                    MeshRenderer mr = renderers[i];
                    if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                    if (IsLowLodSibling(mr.transform)) continue;
                    if (mr.bounds.size.magnitude < 0.25f) continue;

                    // Hub_Bunker menu diorama intentionally has no first-person colliders (Check1/Check2a/Check5 stay active)
                    if (isHubBunker && HasAncestorNameContains(mr.transform, "BunkerDiorama")) continue;
                    if (HasAncestorNameContains(mr.transform, "InteriorClutter")) continue;
                    if (HasAncestorNameContains(mr.transform, "HeroExfilVisual")) continue;
                    if (IsExcludedPoiDoorPart(mr.transform)) continue;

                    string name = mr.gameObject.name;
                    string parentName = mr.transform.parent != null ? mr.transform.parent.name : string.Empty;
                    string combined = $"{name} {parentName} {GetPrefabAssetName(mr.gameObject)}";
                    if (ContainsAnyIgnoreCase(combined, XRayExcludeTokens)) continue;
                    if (!ContainsAnyIgnoreCase(combined, XRaySolidCandidateTokens)) continue;

                    float maxDim = Mathf.Max(mr.bounds.size.x, Mathf.Max(mr.bounds.size.y, mr.bounds.size.z));
                    if (maxDim < 0.25f) continue;

                    // Stepped Stair_* meshes keep addCollider=false for smooth climbing; verify downward ballistic ray hits sibling Layer-0 StairRampCollider_*
                    Transform stairRoot = FindAncestorStartingWith(mr.transform, "Stair_");
                    if (stairRoot != null && !stairRoot.name.StartsWith("StairRampCollider_", StringComparison.Ordinal) && stairRoot.parent != null)
                    {
                        string stairSuffix = stairRoot.name.Substring("Stair_".Length);
                        Transform rampTf = stairRoot.parent.Find("StairRampCollider_" + stairSuffix);
                        if (rampTf != null && rampTf.TryGetComponent(out Collider rampCol) && IsOnBallisticLayer(rampCol))
                        {
                            if (checkedStairRoots.Add(stairRoot))
                            {
                                Bounds stairBounds = ComputeHierarchyMeshBounds(stairRoot);
                                Vector3 probeTop = new Vector3(stairBounds.center.x, stairBounds.max.y + 0.50f, stairBounds.center.z);
                                float probeDist = stairBounds.size.y + 1.50f;
                                bool hitRamp = false;
                                RaycastHit[] hits = Physics.RaycastAll(probeTop, Vector3.down, probeDist, ballisticMask, QueryTriggerInteraction.Ignore);
                                for (int hi = 0; hi < hits.Length; hi++)
                                {
                                    if (hits[hi].collider == rampCol)
                                    {
                                        hitRamp = true;
                                        break;
                                    }
                                }

                                if (!hitRamp)
                                {
                                    violations.Add(FormatViolation(
                                        mapName,
                                        "Check2b_StairRampXRayHole",
                                        GetPath(stairRoot),
                                        stairBounds.center,
                                        "StairRampCollider",
                                        $"Downward ballistic ray through center of '{stairRoot.name}' missed sibling Layer-0 '{rampTf.name}'."));
                                }
                            }
                            continue;
                        }
                    }

                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;

                    bool isResidentialDoorLeaf = HasAncestorNamePrefix(mr.transform, "DoorLeaf_");
                    bool isOpaquePoiDoorLeaf = !isResidentialDoorLeaf
                        && HasAncestorNamePrefix(mr.transform, "PoiDoor_")
                        && (HasAncestorNamePrefix(mr.transform, "Door_Leaf_L") || HasAncestorNamePrefix(mr.transform, "Door_Leaf_R"));
                    if (isResidentialDoorLeaf)
                        totalDoorLeaves++;
                    else if (isOpaquePoiDoorLeaf)
                        totalPoiDoorLeaves++;

                    // Fast path: active non-trigger concave MeshCollider on layer Default with same/equivalent sharedMesh guarantees 100% 0-X-Ray
                    if (HasOwnMatchingDefaultConcaveMeshCollider(mr, mf.sharedMesh, mcScratch))
                    {
                        if (isResidentialDoorLeaf) coveredDoorLeaves++;
                        else if (isOpaquePoiDoorLeaf) coveredPoiDoorLeaves++;
                        continue;
                    }

                    GetSolidSubmeshes(mr, mf.sharedMesh, solidSubmeshes);
                    if (solidSubmeshes.Count == 0)
                    {
                        if (isResidentialDoorLeaf) totalDoorLeaves--;
                        else if (isOpaquePoiDoorLeaf) totalPoiDoorLeaves--;
                        continue;
                    }

                    MeshTriBvh bvh = meshCache.GetOrBuild(mf.sharedMesh, solidSubmeshes);
                    if (bvh == null || bvh.Tris.Length == 0)
                    {
                        if (isResidentialDoorLeaf) totalDoorLeaves--;
                        else if (isOpaquePoiDoorLeaf) totalPoiDoorLeaves--;
                        continue;
                    }

                    PickRepresentativeTriangles(bvh, mr.transform.localToWorldMatrix, sampleCenters, sampleNormals);
                    bool isMetalWallSpiked = combined.IndexOf("Prop_Fence_MetalWall_4m_V4", StringComparison.OrdinalIgnoreCase) >= 0;
                    int testedSamples = 0;
                    int uncovered = 0;
                    Vector3 firstMissPos = mr.bounds.center;
                    for (int si = 0; si < sampleCenters.Count; si++)
                    {
                        Vector3 c = sampleCenters[si];
                        if (isMetalWallSpiked && (c.y - mr.bounds.min.y) > 2.60f)
                            continue;
                        Vector3 n = sampleNormals[si];
                        testedSamples++;
                        if (!HasBallisticCoverageNearPoint(c, n, ballisticMask, Check2XRayTolMeters))
                        {
                            if (uncovered == 0) firstMissPos = c;
                            uncovered++;
                        }
                    }

                    if (isResidentialDoorLeaf)
                    {
                        if (testedSamples > 0 && uncovered == 0)
                            coveredDoorLeaves++;
                        continue;
                    }

                    if (isOpaquePoiDoorLeaf)
                    {
                        if (testedSamples > 0 && uncovered == 0)
                            coveredPoiDoorLeaves++;
                        continue;
                    }

                    if (testedSamples > 0 && uncovered > 0)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check2b_XRayHole",
                            GetPath(mr.transform),
                            firstMissPos,
                            $"MeshRenderer({mf.sharedMesh.name})",
                            $"uncoveredSamples={uncovered}/{testedSamples} have no ballistic collider within {Check2XRayTolMeters:F2}m | asset={GetAssetLabel(mr.gameObject)}"));
                    }
                }

                // Aggregate 0-X-Ray gate for residential DoorLeaf_* (allows ~3% tight corner hallways to stay walkable for CatA6)
                if (totalDoorLeaves > 0 && coveredDoorLeaves * 10 < totalDoorLeaves * 9)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "Check2b_DoorLeafCoverageTooLow",
                        "DoorLeaf_*",
                        Vector3.zero,
                        "DoorLeafAggregate",
                        $"Only {coveredDoorLeaves}/{totalDoorLeaves} ({coveredDoorLeaves * 100f / totalDoorLeaves:F1}%) residential DoorLeaf_* meshes have ballistic coverage (required >= 90%)."));
                }

                // Aggregate 0-X-Ray gate for opaque PoiDoor_* leaves (allows ~8-12 wide-portal/Skybridge leaves cleared for CapsuleCast walkthrough)
                if (totalPoiDoorLeaves > 0 && coveredPoiDoorLeaves * 100 < totalPoiDoorLeaves * 85)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "Check2b_PoiDoorLeafCoverageTooLow",
                        "PoiDoor_*/Door_Leaf_*",
                        Vector3.zero,
                        "PoiDoorLeafAggregate",
                        $"Only {coveredPoiDoorLeaves}/{totalPoiDoorLeaves} ({coveredPoiDoorLeaves * 100f / totalPoiDoorLeaves:F1}%) opaque PoiDoor_* leaf meshes have ballistic coverage (required >= 85%)."));
                }
            }

            private static bool TryCheckColliderExcess(
                Collider col,
                Matrix4x4 colL2W,
                Matrix4x4 colW2L,
                Bounds colBoundsForNonBox,
                List<SolidMeshBinding> bindings,
                float tolMeters,
                out float maxOver,
                out string detail)
            {
                maxOver = 0f;
                detail = string.Empty;

                float overMinX;
                float overMaxX;
                float overMinY;
                float overMaxY;
                float overMinZ;
                float overMaxZ;

                if (col is BoxCollider bc)
                {
                    // Transform solid mesh vertices directly into collider local space to prevent rotation-AABB inflation
                    Vector3 visMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
                    Vector3 visMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
                    bool anyVert = false;
                    for (int bi = 0; bi < bindings.Count; bi++)
                    {
                        SolidMeshBinding b = bindings[bi];
                        Matrix4x4 meshToCol = colW2L * b.LocalToWorld;
                        Vector3[] verts = b.Bvh.UniqueVertices;
                        for (int vi = 0; vi < verts.Length; vi++)
                        {
                            Vector3 lv = meshToCol.MultiplyPoint3x4(verts[vi]);
                            visMin = Vector3.Min(visMin, lv);
                            visMax = Vector3.Max(visMax, lv);
                            anyVert = true;
                        }
                    }

                    if (!anyVert) return false;
                    Vector3 colMin = bc.center - bc.size * 0.5f;
                    Vector3 colMax = bc.center + bc.size * 0.5f;
                    float sx = colL2W.GetColumn(0).magnitude;
                    float sy = colL2W.GetColumn(1).magnitude;
                    float sz = colL2W.GetColumn(2).magnitude;

                    overMinX = (visMin.x - colMin.x) * sx;
                    overMaxX = (colMax.x - visMax.x) * sx;
                    overMinY = (visMin.y - colMin.y) * sy;
                    overMaxY = (colMax.y - visMax.y) * sy;
                    overMinZ = (visMin.z - colMin.z) * sz;
                    overMaxZ = (colMax.z - visMax.z) * sz;
                }
                else
                {
                    Bounds visWorld = bindings[0].WorldBounds;
                    for (int bi = 1; bi < bindings.Count; bi++)
                    {
                        visWorld.Encapsulate(bindings[bi].WorldBounds);
                    }

                    Bounds cb = colBoundsForNonBox;
                    overMinX = visWorld.min.x - cb.min.x;
                    overMaxX = cb.max.x - visWorld.max.x;
                    overMinY = visWorld.min.y - cb.min.y;
                    overMaxY = cb.max.y - visWorld.max.y;
                    overMinZ = visWorld.min.z - cb.min.z;
                    overMaxZ = cb.max.z - visWorld.max.z;
                }

                maxOver = Mathf.Max(
                    Mathf.Max(overMinX, overMaxX),
                    Mathf.Max(Mathf.Max(overMinY, overMaxY), Mathf.Max(overMinZ, overMaxZ)));
                if (maxOver <= tolMeters) return false;

                detail = string.Format(
                    CultureInfo.InvariantCulture,
                    "dx-={0:F3}, dx+={1:F3}, dy-={2:F3}, dy+={3:F3}, dz-={4:F3}, dz+={5:F3}",
                    overMinX,
                    overMaxX,
                    overMinY,
                    overMaxY,
                    overMinZ,
                    overMaxZ);
                return true;
            }

            private static void PickRepresentativeTriangles(
                MeshTriBvh bvh,
                Matrix4x4 l2w,
                List<Vector3> outCenters,
                List<Vector3> outNormals)
            {
                outCenters.Clear();
                outNormals.Clear();

                RayTriData[] tris = bvh.Tris;
                int chosenCount = 0;
                const int maxSamples = 5;
                int[] bestIdx = new int[maxSamples];
                float[] bestArea = new float[maxSamples];
                for (int i = 0; i < maxSamples; i++) bestIdx[i] = -1;

                Vector3 mid = (bvh.LocalMin + bvh.LocalMax) * 0.5f;
                for (int i = 0; i < tris.Length; i++)
                {
                    RayTriData t = tris[i];
                    Vector3 v0 = l2w.MultiplyPoint3x4(t.V0);
                    Vector3 v1 = l2w.MultiplyPoint3x4(t.V1);
                    Vector3 v2 = l2w.MultiplyPoint3x4(t.V2);
                    Vector3 cross = Vector3.Cross(v1 - v0, v2 - v0);
                    float area = cross.magnitude * 0.5f;
                    if (area < 0.015f) continue;

                    Vector3 cLocal = (t.V0 + t.V1 + t.V2) / 3f;
                    // Bucket 0: largest overall; 1..4: quadrants in XZ (or XY if flat vertical)
                    int bucket;
                    Vector3 span = bvh.LocalMax - bvh.LocalMin;
                    if (chosenCount == 0 && area > bestArea[0])
                    {
                        bucket = 0;
                    }
                    else if (span.x >= span.z)
                    {
                        bucket = 1 + (cLocal.x >= mid.x ? 1 : 0) + (cLocal.y >= mid.y ? 2 : 0);
                    }
                    else
                    {
                        bucket = 1 + (cLocal.z >= mid.z ? 1 : 0) + (cLocal.y >= mid.y ? 2 : 0);
                    }

                    if (area > bestArea[bucket])
                    {
                        bestArea[bucket] = area;
                        bestIdx[bucket] = i;
                        if (bucket == 0) chosenCount = 1;
                    }
                }

                for (int b = 0; b < maxSamples; b++)
                {
                    if (bestIdx[b] < 0) continue;
                    RayTriData t = tris[bestIdx[b]];
                    Vector3 v0 = l2w.MultiplyPoint3x4(t.V0);
                    Vector3 v1 = l2w.MultiplyPoint3x4(t.V1);
                    Vector3 v2 = l2w.MultiplyPoint3x4(t.V2);
                    Vector3 n = Vector3.Cross(v1 - v0, v2 - v0);
                    if (n.sqrMagnitude < 1e-8f) continue;
                    n.Normalize();
                    outCenters.Add((v0 + v1 + v2) / 3f);
                    outNormals.Add(n);
                }
            }

            private static bool HasBallisticCoverageNearPoint(Vector3 point, Vector3 normal, int ballisticMask, float tol)
            {
                const float probeOffset = 0.30f;
                const float rayDist = 0.55f;

                RaycastHit[] hitsA = Physics.RaycastAll(point + normal * probeOffset, -normal, rayDist, ballisticMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hitsA.Length; i++)
                {
                    Collider c = hitsA[i].collider;
                    if (c == null || c.isTrigger || c is TerrainCollider || c is CharacterController) continue;
                    if (Mathf.Abs(hitsA[i].distance - probeOffset) <= tol)
                        return true;
                }

                RaycastHit[] hitsB = Physics.RaycastAll(point - normal * probeOffset, normal, rayDist, ballisticMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hitsB.Length; i++)
                {
                    Collider c = hitsB[i].collider;
                    if (c == null || c.isTrigger || c is TerrainCollider || c is CharacterController) continue;
                    if (Mathf.Abs(hitsB[i].distance - probeOffset) <= tol)
                        return true;
                }

                return false;
            }

            public static void RunCheck3BallisticTransparency(
                Scene scene,
                string mapName,
                MeshBvhCache meshCache,
                List<string> violations)
            {
                int movementOnlyLayer = LayerMask.NameToLayer("MovementOnly");
                Assert.That(movementOnlyLayer, Is.EqualTo(8),
                    $"[{mapName}] [Check3] Layer 'MovementOnly' must be configured at index 8.");

                var allTransforms = new List<Transform>(8192);
                GetAllSceneObjects(scene, allTransforms);

                int ballisticMask = GetBallisticMask();
                int moveMask = Physics.DefaultRaycastLayers;

                var auditedBarriers = new HashSet<Transform>();
                var auditedTrees = new HashSet<Transform>();
                var auditedRails = new HashSet<Transform>();

                for (int i = 0; i < allTransforms.Count; i++)
                {
                    Transform tf = allTransforms[i];
                    if (tf == null || !tf.gameObject.activeInHierarchy) continue;

                    string name = tf.name;
                    string pref = GetPrefabAssetName(tf.gameObject);
                    string combined = $"{name} {pref}";

                    // 1. Solid opaque steel wall (Prop_Fence_MetalWall_4m_V4): 0 X-Ray at y=1.20m, free above edge at y=2.82m
                    if (combined.IndexOf("Prop_Fence_MetalWall_4m_V4", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        !HasAncestorInSet(tf, auditedBarriers))
                    {
                        Collider[] cols = tf.GetComponentsInChildren<Collider>(false);
                        if (HasAnyActiveNonTriggerCollider(cols))
                        {
                            auditedBarriers.Add(tf);
                            AuditSolidWallBallistics(mapName, tf, cols, ballisticMask, bodyHeight: 1.20f, overTopHeight: 2.82f, movementOnlyLayer, violations);
                        }
                        continue;
                    }

                    // 2. Solid low garden wall (Prop_Wall_GardenLow_4m): 0 X-Ray at y=0.50m, free above top at y=1.10m (between 1.20m end pillars)
                    if (combined.IndexOf("Prop_Wall_GardenLow_4m", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        !HasAncestorInSet(tf, auditedBarriers))
                    {
                        Collider[] cols = tf.GetComponentsInChildren<Collider>(false);
                        if (HasAnyActiveNonTriggerCollider(cols))
                        {
                            auditedBarriers.Add(tf);
                            AuditSolidWallBallistics(mapName, tf, cols, ballisticMask, bodyHeight: 0.50f, overTopHeight: 1.10f, movementOnlyLayer, violations);
                        }
                        continue;
                    }

                    // 3. Solid brick open gate (Prop_GardenGate_BrickWall_Open_4m): solid side wings (0 X-Ray), NOT MovementOnly
                    if (combined.IndexOf("Prop_GardenGate_BrickWall_Open_4m", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        !HasAncestorInSet(tf, auditedBarriers))
                    {
                        Collider[] cols = tf.GetComponentsInChildren<Collider>(false);
                        if (HasAnyActiveNonTriggerCollider(cols))
                        {
                            auditedBarriers.Add(tf);
                            AuditSolidOpenGateWallBallistics(mapName, tf, cols, ballisticMask, bodyHeight: 0.50f, movementOnlyLayer, violations);
                        }
                        continue;
                    }

                    // 4. Transparent open gates (hedge & metal mesh): MovementOnly, bullets pass, side wings block movement
                    if (ContainsAnyIgnoreCase(combined, TransparentOpenGateTokens) &&
                        !HasAncestorInSet(tf, auditedBarriers))
                    {
                        Collider[] cols = tf.GetComponentsInChildren<Collider>(false);
                        if (HasAnyActiveNonTriggerCollider(cols))
                        {
                            auditedBarriers.Add(tf);
                            bool isHedgeGate = combined.IndexOf("Hedge", StringComparison.OrdinalIgnoreCase) >= 0;
                            AuditTransparentBarrier(
                                mapName,
                                tf,
                                cols,
                                ballisticMask,
                                moveMask,
                                movementOnlyLayer,
                                isOpenGate: true,
                                label: isHedgeGate ? "HedgeGateCollider" : "MeshGateCollider",
                                heights: isHedgeGate ? new[] { 0.55f, 1.05f } : new[] { 0.80f, 1.40f },
                                violations);
                        }
                        continue;
                    }

                    // 5. Transparent chainlink / metal mesh / wood picket fences & gas cylinder cages
                    bool isTransparentFence = ContainsAnyIgnoreCase(combined, TransparentFenceTokens)
                        && !ContainsAnyIgnoreCase(combined, GateTokens)
                        && !ContainsAnyIgnoreCase(combined, new[] { "BrickWall", "MetalWall", "GardenLow" });
                    if (isTransparentFence && !HasAncestorInSet(tf, auditedBarriers))
                    {
                        Collider[] cols = tf.GetComponentsInChildren<Collider>(false);
                        if (HasAnyActiveNonTriggerCollider(cols))
                        {
                            auditedBarriers.Add(tf);
                            AuditTransparentBarrier(
                                mapName,
                                tf,
                                cols,
                                ballisticMask,
                                moveMask,
                                movementOnlyLayer,
                                isOpenGate: false,
                                label: "FenceCollider",
                                heights: new[] { 0.80f, 1.40f },
                                violations);
                        }
                        continue;
                    }

                    // 6. Transparent hedges (Prop_Hedge_Trimmed_4m, ParkingLotHedge, hedge PoiBorder)
                    bool isHedge = (ContainsAnyIgnoreCase(combined, TransparentHedgeTokens)
                        || (name.StartsWith("PoiBorder", StringComparison.OrdinalIgnoreCase) && combined.IndexOf("Hedge", StringComparison.OrdinalIgnoreCase) >= 0))
                        && !ContainsAnyIgnoreCase(combined, GateTokens);
                    if (isHedge && !HasAncestorInSet(tf, auditedBarriers))
                    {
                        Collider[] cols = tf.GetComponentsInChildren<Collider>(false);
                        if (HasAnyActiveNonTriggerCollider(cols))
                        {
                            auditedBarriers.Add(tf);
                            AuditTransparentBarrier(
                                mapName,
                                tf,
                                cols,
                                ballisticMask,
                                moveMask,
                                movementOnlyLayer,
                                isOpenGate: false,
                                label: "HedgeCollider",
                                heights: new[] { 0.55f, 1.05f },
                                violations);
                        }
                        continue;
                    }

                    // 7. Trees (trunk radius & center + zero canopy solid colliders)
                    bool isTreeRoot = (name.StartsWith("Tree_", StringComparison.Ordinal) || pref.IndexOf("Prop_Tree_", StringComparison.OrdinalIgnoreCase) >= 0)
                        && !HasAncestorInSet(tf, auditedTrees);
                    if (isTreeRoot)
                    {
                        auditedTrees.Add(tf);
                        AuditTreeTrunkCollider(mapName, tf, meshCache, violations);
                        continue;
                    }

                    // 8. Railings & bridge rails
                    bool isRail = name.StartsWith("BridgeRail_", StringComparison.Ordinal)
                        || name.IndexOf("Mod_Railing_2m", StringComparison.OrdinalIgnoreCase) >= 0
                        || pref.IndexOf("Mod_Railing_2m", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isRail && !HasAncestorInSet(tf, auditedRails))
                    {
                        Collider[] cols = tf.GetComponentsInChildren<Collider>(false);
                        if (HasAnyActiveNonTriggerCollider(cols))
                        {
                            auditedRails.Add(tf);
                            AuditRailingBallistics(mapName, tf, cols, ballisticMask, violations);
                        }
                    }
                }
            }

            private static bool HasAncestorInSet(Transform tf, HashSet<Transform> set)
            {
                for (Transform cur = tf; cur != null; cur = cur.parent)
                {
                    if (set.Contains(cur)) return true;
                }

                return false;
            }

            private static bool HasAnyActiveNonTriggerCollider(Collider[] cols)
            {
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null && cols[i].enabled && !cols[i].isTrigger && cols[i].gameObject.activeInHierarchy)
                        return true;
                }

                return false;
            }

            private static void GetHorizontalPanelAxes(Transform root, Bounds worldBounds, out Vector3 panelAlong, out Vector3 panelNormal, out float halfLen, out float halfDepth)
            {
                Vector3 localX = root.right; localX.y = 0f;
                Vector3 localZ = root.forward; localZ.y = 0f;
                if (localX.sqrMagnitude < 1e-4f) localX = Vector3.right; else localX.Normalize();
                if (localZ.sqrMagnitude < 1e-4f) localZ = Vector3.forward; else localZ.Normalize();

                // Estimate extent along local X vs local Z using renderer or collider bounds projected via root inverse
                Vector3 e = worldBounds.extents;
                float projX = Mathf.Abs(localX.x) * e.x + Mathf.Abs(localX.z) * e.z;
                float projZ = Mathf.Abs(localZ.x) * e.x + Mathf.Abs(localZ.z) * e.z;
                if (projX >= projZ)
                {
                    panelAlong = localX;
                    panelNormal = localZ;
                    halfLen = projX;
                    halfDepth = projZ;
                }
                else
                {
                    panelAlong = localZ;
                    panelNormal = localX;
                    halfLen = projZ;
                    halfDepth = projX;
                }
            }

            private static Bounds ComputeCombinedColliderBounds(Collider[] cols)
            {
                bool any = false;
                Bounds b = default;
                for (int i = 0; i < cols.Length; i++)
                {
                    Collider c = cols[i];
                    if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                    if (!any) { b = c.bounds; any = true; }
                    else b.Encapsulate(c.bounds);
                }

                return b;
            }

            private static void GetFenceWallPanelAxes(Transform root, Collider[] cols, out Vector3 panelAlong, out Vector3 panelCross, out float halfLen, out float halfDepth)
            {
                // Use root.right / root.forward directly so 45°-rotated walls never shoot lengthwise along their thin edge
                panelAlong = root.right;
                panelAlong.y = 0f;
                if (panelAlong.sqrMagnitude < 1e-4f) panelAlong = Vector3.right; else panelAlong.Normalize();

                panelCross = root.forward;
                panelCross.y = 0f;
                if (panelCross.sqrMagnitude < 1e-4f) panelCross = Vector3.forward; else panelCross.Normalize();

                Matrix4x4 rW2L = root.worldToLocalMatrix;
                bool any = false;
                Vector3 lMin = Vector3.zero;
                Vector3 lMax = Vector3.zero;
                for (int i = 0; i < cols.Length; i++)
                {
                    Collider c = cols[i];
                    if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                    GetLocalColliderBox(c, out Vector3 lc, out Vector3 ls);
                    if (ls.sqrMagnitude < 1e-8f) continue;
                    Matrix4x4 m = rW2L * c.transform.localToWorldMatrix;
                    Bounds b = TransformLocalAabb(lc - ls * 0.5f, lc + ls * 0.5f, m);
                    if (!any) { lMin = b.min; lMax = b.max; any = true; }
                    else { lMin = Vector3.Min(lMin, b.min); lMax = Vector3.Max(lMax, b.max); }
                }

                if (any)
                {
                    Vector3 ext = (lMax - lMin) * 0.5f;
                    halfLen = Mathf.Max(0.25f, ext.x * Mathf.Abs(root.lossyScale.x));
                    halfDepth = Mathf.Max(0.10f, ext.z * Mathf.Abs(root.lossyScale.z));
                }
                else
                {
                    halfLen = 2.0f;
                    halfDepth = 0.25f;
                }
            }

            private static void AuditTransparentBarrier(
                string mapName,
                Transform root,
                Collider[] cols,
                int ballisticMask,
                int moveMask,
                int movementOnlyLayer,
                bool isOpenGate,
                string label,
                float[] heights,
                List<string> violations)
            {
                for (int ci = 0; ci < cols.Length; ci++)
                {
                    Collider c = cols[ci];
                    if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                    if (c.gameObject.layer != movementOnlyLayer)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check3_TransparentNotOnMovementOnly",
                            GetPath(c.transform),
                            c.bounds.center,
                            label,
                            $"Collider sits on layer '{LayerMask.LayerToName(c.gameObject.layer)}' ({c.gameObject.layer}) instead of 'MovementOnly' ({movementOnlyLayer})."));
                    }
                }

                Bounds cb = ComputeCombinedColliderBounds(cols);
                GetFenceWallPanelAxes(root, cols, out Vector3 along, out Vector3 normal, out float halfLen, out float halfDepth);

                float usableHalf = Mathf.Max(0.15f, halfLen - 0.35f);
                // 4m open garden gates have total span ±2.0m, open doorway ±0.75m, solid/mesh side wings around ±1.50m
                float[] offsets = isOpenGate
                    ? new[] { -1.50f, 0f, 1.50f }
                    : (usableHalf >= 0.55f ? new[] { -Mathf.Min(0.8f, usableHalf), 0f, Mathf.Min(0.8f, usableHalf) } : new[] { 0f });

                int totalRays = 0;
                int blockedBySelf = 0;
                Vector3 sampleHitPos = cb.center;
                float rayLen = Mathf.Max(1.2f, halfDepth * 2f + 1.2f);
                float startDist = Mathf.Max(0.6f, halfDepth + 0.6f);
                Vector3 anchorXZ = new Vector3(root.position.x, cb.center.y, root.position.z);

                for (int oi = 0; oi < offsets.Length; oi++)
                {
                    for (int hi = 0; hi < heights.Length; hi++)
                    {
                        float y = cb.min.y + heights[hi];
                        if (y > cb.max.y - 0.10f) continue;

                        Vector3 origin = new Vector3(anchorXZ.x, y, anchorXZ.z) + along * offsets[oi] - normal * startDist;
                        totalRays++;
                        RaycastHit[] hits = Physics.RaycastAll(origin, normal, rayLen, ballisticMask, QueryTriggerInteraction.Ignore);
                        for (int k = 0; k < hits.Length; k++)
                        {
                            if (hits[k].collider != null && hits[k].collider.transform.IsChildOf(root))
                            {
                                blockedBySelf++;
                                sampleHitPos = hits[k].point;
                                break;
                            }
                        }
                    }
                }

                if (totalRays > 0 && blockedBySelf > 0)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "Check3_TransparentBlocksBullets",
                        GetPath(root),
                        sampleHitPos,
                        label,
                        $"Ballistically transparent barrier blocks {blockedBySelf}/{totalRays} rays on ballisticMask (must sit on MovementOnly)."));
                }

                // Movement block verification via OverlapCapsule on default movement mask
                float p1Y = cb.min.y + 0.38f;
                float p2Y = Mathf.Max(p1Y + 0.05f, Mathf.Min(cb.max.y - 0.1f, cb.min.y + 1.25f));
                float[] probeOffsets = isOpenGate
                    ? new[] { -1.50f, 1.50f }
                    : new[] { 0f };
                bool movementBlocked = false;
                for (int pi = 0; pi < probeOffsets.Length; pi++)
                {
                    Vector3 center = (isOpenGate ? anchorXZ : cb.center) + along * probeOffsets[pi];
                    Collider[] overlaps = Physics.OverlapCapsule(
                        new Vector3(center.x, p1Y, center.z),
                        new Vector3(center.x, p2Y, center.z),
                        PlayerRadius,
                        moveMask,
                        QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < overlaps.Length; i++)
                    {
                        if (overlaps[i] != null && overlaps[i].transform.IsChildOf(root))
                        {
                            movementBlocked = true;
                            break;
                        }
                    }
                    if (movementBlocked) break;
                }

                if (!movementBlocked)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "Check3_TransparentNoMovementBlock",
                        GetPath(root),
                        cb.center,
                        label,
                        "Barrier does not block player capsule movement on Physics.DefaultRaycastLayers."));
                }
            }

            private static void AuditSolidWallBallistics(
                string mapName,
                Transform root,
                Collider[] cols,
                int ballisticMask,
                float bodyHeight,
                float overTopHeight,
                int movementOnlyLayer,
                List<string> violations)
            {
                for (int ci = 0; ci < cols.Length; ci++)
                {
                    Collider c = cols[ci];
                    if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                    if (c.gameObject.layer == movementOnlyLayer)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check3_SolidWallOnMovementOnly",
                            GetPath(c.transform),
                            c.bounds.center,
                            c.GetType().Name,
                            $"Solid opaque wall '{root.name}' must NOT be on MovementOnly layer (bullets must be stopped)."));
                    }
                }

                GetFenceWallPanelAxes(root, cols, out _, out Vector3 normal, out float halfLen, out float halfDepth);
                float usableHalf = Mathf.Max(0.15f, halfLen - 0.35f);
                float[] offsets = usableHalf >= 0.55f
                    ? new[] { -Mathf.Min(0.8f, usableHalf), 0f, Mathf.Min(0.8f, usableHalf) }
                    : new[] { 0f };
                float startDist = Mathf.Max(0.6f, halfDepth + 0.6f);
                float rayLen = Mathf.Max(1.2f, halfDepth * 2f + 1.2f);
                float scaleXAbs = Mathf.Max(0.01f, Mathf.Abs(root.lossyScale.x));

                for (int oi = 0; oi < offsets.Length; oi++)
                {
                    // Evaluate directly in root local space so tilted hillside walls track slope accurately at each lateral offset
                    float localX = offsets[oi] / scaleXAbs;
                    Vector3 bodyCenter = root.TransformPoint(new Vector3(localX, bodyHeight, 0f));
                    Vector3 overCenter = root.TransformPoint(new Vector3(localX, overTopHeight, 0f));
                    Vector3 bodyOrigin = bodyCenter - normal * startDist;
                    Vector3 overOrigin = overCenter - normal * startDist;

                    // Body ray MUST be stopped by wall (0 X-Ray)
                    bool hitBody = false;
                    RaycastHit[] bodyHits = Physics.RaycastAll(bodyOrigin, normal, rayLen, ballisticMask, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < bodyHits.Length; k++)
                    {
                        Collider hc = bodyHits[k].collider;
                        if (hc != null && (hc.transform == root || hc.transform.IsChildOf(root)))
                        {
                            hitBody = true;
                            break;
                        }
                    }

                    if (!hitBody)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check3_SolidWallXRay",
                            GetPath(root),
                            bodyCenter,
                            "SolidWall",
                            $"Ballistic ray at local=({localX:F2},{bodyHeight:F2},0) (worldY={bodyCenter.y:F2}m) passed through solid wall '{root.name}' without hitting it."));
                    }

                    // Over-top ray MUST fly freely over wall edge (only flag self-blockers)
                    RaycastHit[] overHits = Physics.RaycastAll(overOrigin, normal, rayLen, ballisticMask, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < overHits.Length; k++)
                    {
                        Collider hc = overHits[k].collider;
                        if (hc != null && (hc.transform == root || hc.transform.IsChildOf(root)))
                        {
                            violations.Add(FormatViolation(
                                mapName,
                                "Check3_SolidWallBlocksOverTop",
                                GetPath(root),
                                overHits[k].point,
                                hc.GetType().Name,
                                $"Ballistic ray at local=({localX:F2},{overTopHeight:F2},0) (worldY={overCenter.y:F2}m) above solid wall edge was unexpectedly blocked."));
                            break;
                        }
                    }
                }
            }

            private static void AuditSolidOpenGateWallBallistics(
                string mapName,
                Transform root,
                Collider[] cols,
                int ballisticMask,
                float bodyHeight,
                int movementOnlyLayer,
                List<string> violations)
            {
                for (int ci = 0; ci < cols.Length; ci++)
                {
                    Collider c = cols[ci];
                    if (c == null || !c.enabled || c.isTrigger || !c.gameObject.activeInHierarchy) continue;
                    if (c.gameObject.layer == movementOnlyLayer)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check3_SolidWallOnMovementOnly",
                            GetPath(c.transform),
                            c.bounds.center,
                            c.GetType().Name,
                            $"Solid brick gate wall '{root.name}' must NOT be on MovementOnly layer."));
                    }
                }

                GetFenceWallPanelAxes(root, cols, out Vector3 along, out Vector3 normal, out _, out float halfDepth);
                // 4m open brick gate: open doorway ±0.75m, solid masonry wings centered around ±1.50m along root.right
                float[] offsets = { -1.50f, 1.50f };
                float startDist = Mathf.Max(0.6f, halfDepth + 0.6f);
                float rayLen = Mathf.Max(1.2f, halfDepth * 2f + 1.2f);
                float bodyWorldY = root.TransformPoint(new Vector3(0f, bodyHeight, 0f)).y;
                Vector3 anchor = root.position;

                for (int oi = 0; oi < offsets.Length; oi++)
                {
                    Vector3 origin = new Vector3(anchor.x, bodyWorldY, anchor.z) + along * offsets[oi] - normal * startDist;
                    bool hitWing = false;
                    RaycastHit[] hits = Physics.RaycastAll(origin, normal, rayLen, ballisticMask, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < hits.Length; k++)
                    {
                        if (hits[k].collider != null && hits[k].collider.transform.IsChildOf(root))
                        {
                            hitWing = true;
                            break;
                        }
                    }

                    if (!hitWing)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check3_SolidWallXRay",
                            GetPath(root),
                            origin + normal * startDist,
                            "BrickGateWall",
                            $"Ballistic ray into brick side wing (offset={offsets[oi]:F2}m, localY={bodyHeight:F2}m, worldY={bodyWorldY:F2}m) missed '{root.name}'."));
                    }
                }
            }

            private static void AuditTreeTrunkCollider(
                string mapName,
                Transform treeRoot,
                MeshBvhCache meshCache,
                List<string> violations)
            {
                _ = meshCache;
                MeshRenderer[] rends = treeRoot.GetComponentsInChildren<MeshRenderer>(false);
                float baseY = treeRoot.position.y;
                float minY = baseY + 0.25f;
                float maxY = baseY + 2.60f;

                var trunkVertsXZ = new List<Vector2>(256);
                for (int ri = 0; ri < rends.Length; ri++)
                {
                    MeshRenderer mr = rends[ri];
                    if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                    if (IsLowLodSibling(mr.transform)) continue;
                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;

                    Mesh mesh = mf.sharedMesh;
                    Material[] mats = mr.sharedMaterials;
                    Vector3[] verts = mesh.vertices;
                    if (verts == null || verts.Length == 0) continue;
                    Matrix4x4 l2w = mr.transform.localToWorldMatrix;

                    for (int sm = 0; sm < mesh.subMeshCount; sm++)
                    {
                        Material m = (mats != null && sm < mats.Length) ? mats[sm] : null;
                        if (m == null) continue;
                        string mn = m.name ?? string.Empty;
                        string sn = m.shader != null ? (m.shader.name ?? string.Empty) : string.Empty;
                        if (sn.IndexOf("Foliage", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (ContainsAnyIgnoreCase(mn, CanopyExcludeTokens)) continue;
                        bool isBark = ContainsAnyIgnoreCase(mn, BarkTokens) || mesh.subMeshCount == 1;
                        if (!isBark) continue;

                        int[] tris = mesh.GetTriangles(sm);
                        var seen = new HashSet<int>();
                        for (int ti = 0; ti < tris.Length; ti++)
                        {
                            int vi = tris[ti];
                            if (!seen.Add(vi) || (uint)vi >= (uint)verts.Length) continue;
                            Vector3 wp = l2w.MultiplyPoint3x4(verts[vi]);
                            if (wp.y >= minY && wp.y <= maxY)
                            {
                                trunkVertsXZ.Add(new Vector2(wp.x, wp.z));
                            }
                        }
                    }
                }

                bool hasTrunkSample = trunkVertsXZ.Count >= 6;
                Vector2 trunkCenter = Vector2.zero;
                float trunkRadius = 0f;
                if (hasTrunkSample)
                {
                    Vector2 sum = Vector2.zero;
                    for (int i = 0; i < trunkVertsXZ.Count; i++) sum += trunkVertsXZ[i];
                    trunkCenter = sum / trunkVertsXZ.Count;

                    var dists = new List<float>(trunkVertsXZ.Count);
                    for (int i = 0; i < trunkVertsXZ.Count; i++)
                    {
                        dists.Add(Vector2.Distance(trunkVertsXZ[i], trunkCenter));
                    }
                    dists.Sort();
                    int p85 = Mathf.Clamp(Mathf.FloorToInt(dists.Count * 0.85f), 0, dists.Count - 1);
                    trunkRadius = dists[p85];
                }

                Collider[] cols = treeRoot.GetComponentsInChildren<Collider>(false);
                for (int ci = 0; ci < cols.Length; ci++)
                {
                    Collider col = cols[ci];
                    if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;

                    if (col is CapsuleCollider cap)
                    {
                        if (!hasTrunkSample) continue;
                        float maxScaleXZ = Mathf.Max(Mathf.Abs(cap.transform.lossyScale.x), Mathf.Abs(cap.transform.lossyScale.z));
                        float worldRadius = cap.radius * maxScaleXZ;
                        Vector3 capCenter = cap.transform.TransformPoint(cap.center);
                        float centerOff = Vector2.Distance(new Vector2(capCenter.x, capCenter.z), trunkCenter);
                        float radiusDiff = worldRadius - trunkRadius;

                        if (Mathf.Abs(radiusDiff) > TreeTrunkRadiusMarginMeters || centerOff > TreeTrunkCenterTolMeters)
                        {
                            violations.Add(FormatViolation(
                                mapName,
                                "Check3_TreeTrunkColliderMismatch",
                                GetPath(col.transform),
                                capCenter,
                                "CapsuleCollider",
                                string.Format(
                                    CultureInfo.InvariantCulture,
                                    "capRadius={0:F3}m vs barkRadius={1:F3}m (diff={2:+0.000;-0.000;0.000}m, tol=±{3:F2}m) | centerOffsetXZ={4:F3}m (tol={5:F2}m).",
                                    worldRadius,
                                    trunkRadius,
                                    radiusDiff,
                                    TreeTrunkRadiusMarginMeters,
                                    centerOff,
                                    TreeTrunkCenterTolMeters)));
                        }
                    }
                    else
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check3_TreeCanopySolidCollider",
                            GetPath(col.transform),
                            col.bounds.center,
                            col.GetType().Name,
                            "Tree has non-Capsule solid collider (canopy/foliage must have 0 solid colliders)."));
                    }
                }
            }

            private static void AuditRailingBallistics(
                string mapName,
                Transform root,
                Collider[] cols,
                int ballisticMask,
                List<string> violations)
            {
                Bounds cb = ComputeCombinedColliderBounds(cols);
                GetHorizontalPanelAxes(root, cb, out Vector3 along, out Vector3 normal, out float halfLen, out float halfDepth);
                float startDist = Mathf.Max(0.6f, halfDepth + 0.6f);
                float rayLen = Mathf.Max(1.2f, halfDepth * 2f + 1.2f);
                _ = along;
                _ = halfLen;

                // Shot over top of railing (y = top + 0.15m) must be free
                Vector3 overOrigin = new Vector3(cb.center.x, cb.max.y + 0.15f, cb.center.z) - normal * startDist;
                RaycastHit[] overHits = Physics.RaycastAll(overOrigin, normal, rayLen, ballisticMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < overHits.Length; i++)
                {
                    if (overHits[i].collider != null && overHits[i].collider.transform.IsChildOf(root))
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check3_RailingBlocksOverTop",
                            GetPath(root),
                            overHits[i].point,
                            overHits[i].collider.GetType().Name,
                            "Ballistic ray 0.15m above railing top was unexpectedly blocked."));
                        break;
                    }
                }

                // BridgeRail_* without solid visible mesh must never block ballisticMask
                if (root.name.StartsWith("BridgeRail_", StringComparison.Ordinal))
                {
                    MeshRenderer mr = root.GetComponentInChildren<MeshRenderer>(false);
                    bool hasSolidVis = mr != null && mr.enabled && mr.gameObject.activeInHierarchy;
                    if (!hasSolidVis)
                    {
                        float midY = cb.min.y + cb.size.y * 0.55f;
                        Vector3 midOrigin = new Vector3(cb.center.x, midY, cb.center.z) - normal * startDist;
                        RaycastHit[] midHits = Physics.RaycastAll(midOrigin, normal, rayLen, ballisticMask, QueryTriggerInteraction.Ignore);
                        for (int i = 0; i < midHits.Length; i++)
                        {
                            if (midHits[i].collider != null && midHits[i].collider.transform.IsChildOf(root))
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "Check3_InvisibleBridgeRailBlocksBullets",
                                    GetPath(root),
                                    midHits[i].point,
                                    midHits[i].collider.GetType().Name,
                                    "Invisible BridgeRail_* blocks ballistic ray (must be on MovementOnly layer)."));
                                break;
                            }
                        }
                    }
                }
            }

            public static void RunCheck4WindowsDoorsAndPortals(
                Scene scene,
                string mapName,
                string sectorId,
                bool expectBoxcars,
                List<string> violations)
            {
                int ballisticMask = GetBallisticMask();
                string buildingsDir = Path.Combine("Assets", "_Project", "Data", "Maps", sectorId, "buildings");
                string archetypesDir = Path.Combine(buildingsDir, "archetypes");

                var monos = new List<MonoBehaviour>(1024);
                GetAllSceneObjects(scene, monos);
                var visitedRoots = new HashSet<Transform>();
                int checkedDoors = 0;
                int checkedWindows = 0;

                for (int i = 0; i < monos.Count; i++)
                {
                    MonoBehaviour mb = monos[i];
                    if (mb == null || !mb.gameObject.activeInHierarchy) continue;
                    if (!string.Equals(mb.GetType().Name, "BuildingEnemySpawnZone", StringComparison.Ordinal))
                        continue;

                    var so = new SerializedObject(mb);
                    string buildingId = so.FindProperty("_buildingId")?.stringValue ?? string.Empty;
                    if (string.IsNullOrEmpty(buildingId)) continue;

                    string jsonPath = ResolveBuildingJsonPath(buildingsDir, archetypesDir, buildingId);
                    if (string.IsNullOrEmpty(jsonPath)) continue;

                    visitedRoots.Add(mb.transform);
                    AuditBuildingOpeningsAndWalls(
                        mapName,
                        mb.transform,
                        jsonPath,
                        ballisticMask,
                        violations,
                        ref checkedDoors,
                        ref checkedWindows);
                }

                // Scene gates, boxcars, and exfil portals
                var allTransforms = new List<Transform>(8192);
                GetAllSceneObjects(scene, allTransforms);
                int boxcarChecked = 0;

                for (int i = 0; i < allTransforms.Count; i++)
                {
                    Transform tf = allTransforms[i];
                    if (tf == null || !tf.gameObject.activeInHierarchy) continue;
                    string n = tf.name;

                    if (ContainsAnyIgnoreCase(n, GateTokens))
                    {
                        Vector3 baseCenter = tf.position;
                        Renderer r = tf.GetComponentInChildren<Renderer>(false);
                        if (r != null) baseCenter = new Vector3(r.bounds.center.x, r.bounds.min.y, r.bounds.center.z);
                        Vector3 fwd = tf.forward;
                        fwd.y = 0f;
                        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; else fwd.Normalize();

                        for (int hi = 0; hi < DoorRayHeights.Length; hi++)
                        {
                            Vector3 from = baseCenter + Vector3.up * DoorRayHeights[hi] - fwd * 0.90f;
                            if (TryHitBallisticBlocker(from, fwd, 1.80f, ballisticMask, out RaycastHit hit))
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "Check4_GateBlockedOnBallistic",
                                    GetPath(tf),
                                    hit.point,
                                    hit.collider.GetType().Name,
                                    $"Gate ray h={DoorRayHeights[hi]:F2}m blocked by '{GetPath(hit.collider.transform)}' at d={hit.distance:F2}m."));
                                break;
                            }
                        }
                    }
                    else if (n.StartsWith("RailCar_", StringComparison.Ordinal) && n.EndsWith("_boxcar", StringComparison.OrdinalIgnoreCase))
                    {
                        boxcarChecked++;
                        Transform floorTf = tf.Find("BoxcarFloor");
                        float floorTopY = floorTf != null && floorTf.TryGetComponent(out BoxCollider fbc)
                            ? floorTf.TransformPoint(new Vector3(0f, fbc.size.y * 0.5f, 0f)).y
                            : tf.position.y + 0.85f;
                        float[] boxcarHeights = { 0.80f, 1.30f, 1.65f };
                        for (int hi = 0; hi < boxcarHeights.Length; hi++)
                        {
                            Vector3 pW = tf.TransformPoint(new Vector3(-1.30f, 0f, 0f));
                            Vector3 pE = tf.TransformPoint(new Vector3(1.30f, 0f, 0f));
                            pW.y = floorTopY + boxcarHeights[hi];
                            pE.y = floorTopY + boxcarHeights[hi];
                            Vector3 dir = (pE - pW).normalized;
                            float dist = Vector3.Distance(pW, pE);
                            if (TryHitBallisticBlocker(pW, dir, dist, ballisticMask, out RaycastHit hit))
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "Check4_BoxcarDoorBlockedOnBallistic",
                                    GetPath(tf),
                                    hit.point,
                                    hit.collider.GetType().Name,
                                    $"Boxcar doorway ray h={boxcarHeights[hi]:F2}m blocked by '{GetPath(hit.collider.transform)}'."));
                                break;
                            }
                        }
                    }
                    // Issue #168: ExfilTunnelPortal_* intentionally uses closed steel roll-gates at map edges — skip.
                }

                Assert.That(visitedRoots.Count, Is.GreaterThan(0), $"[{mapName}] [Check4] Expected >= 1 compiled building with JSON.");
                Assert.That(checkedDoors, Is.GreaterThan(0), $"[{mapName}] [Check4] Expected >= 1 building door checked.");
                if (expectBoxcars)
                    Assert.That(boxcarChecked, Is.GreaterThan(0), $"[{mapName}] [Check4] Expected >= 1 boxcar checked.");
            }

            private static void AuditBuildingOpeningsAndWalls(
                string mapName,
                Transform root,
                string jsonPath,
                int ballisticMask,
                List<string> violations,
                ref int checkedDoors,
                ref int checkedWindows)
            {
                BuildingLayoutDef layout = ParseBuildingLayout(File.ReadAllText(jsonPath, Encoding.UTF8));
                if (layout == null || layout.GridWidth <= 0 || layout.GridDepth <= 0) return;

                float cs = layout.CellSize;
                float fh = layout.FloorHeight;
                float ox = -layout.GridWidth * cs * 0.5f;
                float oz = -layout.GridDepth * cs * 0.5f;
                float[] windowLateralOffsets = { 0f, -0.32f, 0.32f };
                float[] portalTwoCellOffsets = { 0f, -0.40f, 0.40f };

                // Cache glass renderers (e.g., V6_Glass, glass submeshes) once per building for accurate floor-to-ceiling sill skipping
                var glassBoundsList = CollectBuildingGlassBounds(root);

                for (int fi = 0; fi < layout.Floors.Count; fi++)
                {
                    FloorLayoutDef floor = layout.Floors[fi];
                    float fy = floor.FloorIndex * fh;
                    var openingEdgeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    // Group 2-cell doors sharing a portalGroup + direction so rays shoot through the portal center, not the parked leaf
                    var portalGroupMembers = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
                    for (int oi = 0; oi < floor.Openings.Count; oi++)
                    {
                        OpeningDef op = floor.Openings[oi];
                        if (!TryGetDirectionVector(op.Dir, out int dx, out int dz)) continue;
                        string dirUp = op.Dir.Trim().ToUpperInvariant();
                        openingEdgeKeys.Add($"{op.X}|{op.Z}|{dirUp}");
                        openingEdgeKeys.Add($"{op.X + dx}|{op.Z + dz}|{GetOppositeDir(dirUp)}");

                        string kind = op.Kind.Trim().ToUpperInvariant();
                        bool isDoorOrPortal = kind == "D_EXT" || kind == "D_INT" || kind == "OPEN";
                        if (isDoorOrPortal && !string.IsNullOrEmpty(op.PortalGroup))
                        {
                            string gk = $"{dirUp}|{op.PortalGroup.Trim()}";
                            if (!portalGroupMembers.TryGetValue(gk, out List<int> members))
                            {
                                members = new List<int>(2);
                                portalGroupMembers[gk] = members;
                            }
                            members.Add(oi);
                        }
                    }

                    var consumedOpeningIndices = new HashSet<int>();
                    int sillChecks = 0;
                    for (int oi = 0; oi < floor.Openings.Count; oi++)
                    {
                        if (consumedOpeningIndices.Contains(oi)) continue;
                        OpeningDef op = floor.Openings[oi];
                        if (!TryGetDirectionVector(op.Dir, out int dx, out int dz)) continue;
                        string dirUp = op.Dir.Trim().ToUpperInvariant();

                        string kind = op.Kind.Trim().ToUpperInvariant();
                        bool isDoorOrPortal = kind == "D_EXT" || kind == "D_INT" || kind == "OPEN";
                        bool isWindow = kind == "WIN" || kind == "W" || kind == "W_LARGE" || kind == "WINDOW"
                            || kind == "WIN_BROKEN" || kind == "WIN_SHOP";
                        if (!isDoorOrPortal && !isWindow) continue;

                        Vector3 edgeLocal = new Vector3(
                            ox + (op.X + 0.5f + dx * 0.5f) * cs,
                            fy,
                            oz + (op.Z + 0.5f + dz * 0.5f) * cs);
                        Vector3 outwardLocal = new Vector3(dx, 0f, dz);
                        Vector3 outwardWorld = root.TransformDirection(outwardLocal).normalized;
                        Vector3 tangentWorld = Vector3.Cross(Vector3.up, outwardWorld).normalized;

                        if (isDoorOrPortal)
                        {
                            bool isTwoCellGroup = false;
                            string groupLabel = $"{op.X},{op.Z},{op.Dir},{kind}";
                            if (!string.IsNullOrEmpty(op.PortalGroup))
                            {
                                string gk = $"{dirUp}|{op.PortalGroup.Trim()}";
                                if (portalGroupMembers.TryGetValue(gk, out List<int> members) && members.Count >= 2)
                                {
                                    Vector3 sumEdge = Vector3.zero;
                                    for (int mi = 0; mi < members.Count; mi++)
                                    {
                                        OpeningDef mOp = floor.Openings[members[mi]];
                                        sumEdge += new Vector3(
                                            ox + (mOp.X + 0.5f + dx * 0.5f) * cs,
                                            fy,
                                            oz + (mOp.Z + 0.5f + dz * 0.5f) * cs);
                                        consumedOpeningIndices.Add(members[mi]);
                                    }
                                    edgeLocal = sumEdge / members.Count;
                                    isTwoCellGroup = true;
                                    groupLabel = $"portalGroup:{op.PortalGroup}({op.Dir},{kind})";
                                }
                            }

                            checkedDoors++;
                            float[] lateralOffsets = isTwoCellGroup ? portalTwoCellOffsets : new[] { 0f };
                            bool doorBlocked = false;
                            for (int hi = 0; hi < DoorRayHeights.Length && !doorBlocked; hi++)
                            {
                                for (int li = 0; li < lateralOffsets.Length; li++)
                                {
                                    Vector3 midWorld = root.TransformPoint(edgeLocal + Vector3.up * DoorRayHeights[hi]) + tangentWorld * lateralOffsets[li];
                                    Vector3 from = midWorld + outwardWorld * 0.75f;
                                    if (TryHitBallisticBlocker(from, -outwardWorld, 1.50f, ballisticMask, out RaycastHit hit))
                                    {
                                        violations.Add(FormatViolation(
                                            mapName,
                                            "Check4_DoorBlockedOnBallistic",
                                            $"{root.name}/F{floor.FloorIndex}/({groupLabel})",
                                            hit.point,
                                            hit.collider.GetType().Name,
                                            $"Door ray h={DoorRayHeights[hi]:F2}m u={lateralOffsets[li]:+0.00;-0.00;0.00}m blocked by '{GetPath(hit.collider.transform)}' at d={hit.distance:F2}m/1.50m."));
                                        doorBlocked = true;
                                        break;
                                    }
                                }
                            }
                        }
                        else if (isWindow)
                        {
                            checkedWindows++;
                            float maxWinY = fh - 0.25f;
                            bool anyClear = false;
                            int scannedRays = 0;
                            RaycastHit firstBlockHit = default;
                            float firstBlockHeight = 0f;
                            bool hasBlockHit = false;

                            for (float winH = 0.80f; winH <= maxWinY + 1e-4f && !anyClear; winH += 0.20f)
                            {
                                for (int li = 0; li < windowLateralOffsets.Length; li++)
                                {
                                    scannedRays++;
                                    Vector3 midWorld = root.TransformPoint(edgeLocal + Vector3.up * winH) + tangentWorld * windowLateralOffsets[li];
                                    Vector3 from = midWorld + outwardWorld * 0.45f;
                                    if (!TryHitBallisticBlocker(from, -outwardWorld, 0.90f, ballisticMask, out RaycastHit hit))
                                    {
                                        anyClear = true;
                                        break;
                                    }

                                    // Issue #236: Intact POI-V6 window panes (V6_Glass_Col, non-_NoCol) intentionally block bullets,
                                    // movement & NavMesh baking. Accept only non-broken windows blocked solely by this building's glass pane!
                                    if (kind != "WIN_BROKEN" && IsIntactPoiV6GlassCollider(hit.collider, root))
                                    {
                                        anyClear = true;
                                        break;
                                    }

                                    if (!hasBlockHit)
                                    {
                                        firstBlockHit = hit;
                                        firstBlockHeight = winH;
                                        hasBlockHit = true;
                                    }
                                }
                            }

                            if (scannedRays > 0 && !anyClear && hasBlockHit)
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "Check4_WindowBlockedOnBallistic",
                                    $"{root.name}/F{floor.FloorIndex}/({op.X},{op.Z},{op.Dir},{kind})",
                                    firstBlockHit.point,
                                    firstBlockHit.collider.GetType().Name,
                                    $"All {scannedRays} window scan rays (h=0.80..{maxWinY:F2}m step 0.20m, u=0/±0.32m, ±0.45m wall span) blocked; first at h={firstBlockHeight:F2}m by '{GetPath(firstBlockHit.collider.transform)}' at d={firstBlockHit.distance:F2}m/0.90m."));
                            }

                            // Negative check: solid sill at h=0.35m ONLY on regular WIN where no glass extends below 0.55m
                            if (kind == "WIN" && sillChecks < 4)
                            {
                                Vector3 edgeWorldBase = root.TransformPoint(edgeLocal);
                                if (!HasGlassBelowSillHeight(glassBoundsList, edgeWorldBase, edgeWorldBase.y + 0.55f))
                                {
                                    sillChecks++;
                                    Vector3 sillWorld = root.TransformPoint(edgeLocal + Vector3.up * 0.35f);
                                    Vector3 sillFrom = sillWorld + outwardWorld * 0.45f;
                                    if (!TryHitBuildingWall(sillFrom, -outwardWorld, 0.90f, ballisticMask, root))
                                    {
                                        violations.Add(FormatViolation(
                                            mapName,
                                            "Check4_WindowSillXRayLeak",
                                            $"{root.name}/F{floor.FloorIndex}/({op.X},{op.Z},{op.Dir},{kind})",
                                            sillWorld,
                                            "WindowSill",
                                            "Ballistic ray at h=0.35m passed through regular window sill without hitting building collider (X-Ray leak)."));
                                    }
                                }
                            }
                        }
                    }

                    // Negative check on up to 6 solid F0 exterior walls without openings (neighbor rule matches WorldCompilerEditor)
                    if (floor.FloorIndex == 0 && floor.Tiles != null && floor.Tiles.Count > 0)
                    {
                        int gw = layout.GridWidth;
                        int gd = layout.GridDepth;
                        int solidChecks = 0;
                        string[] dirs = { "N", "E", "S", "W" };
                        for (int z = 0; z < floor.Tiles.Count && z < gd && solidChecks < 6; z++)
                        {
                            List<string> row = floor.Tiles[z];
                            if (row == null) continue;
                            for (int x = 0; x < row.Count && x < gw && solidChecks < 6; x++)
                            {
                                if (string.IsNullOrEmpty(row[x]) || string.Equals(row[x], "0", StringComparison.OrdinalIgnoreCase)) continue;
                                for (int di = 0; di < dirs.Length && solidChecks < 6; di++)
                                {
                                    string dir = dirs[di];
                                    if (!TryGetDirectionVector(dir, out int dx, out int dz)) continue;
                                    int nx = x + dx;
                                    int nz = z + dz;
                                    bool outOfBoundsOrEmpty = nx < 0 || nx >= gw || nz < 0 || nz >= gd
                                        || nz >= floor.Tiles.Count || floor.Tiles[nz] == null || nx >= floor.Tiles[nz].Count
                                        || string.IsNullOrEmpty(floor.Tiles[nz][nx])
                                        || string.Equals(floor.Tiles[nz][nx], "0", StringComparison.OrdinalIgnoreCase);
                                    if (!outOfBoundsOrEmpty) continue;

                                    string edgeKey = $"{x}|{z}|{dir}";
                                    if (openingEdgeKeys.Contains(edgeKey)) continue;

                                    Vector3 edgeLocal = new Vector3(
                                        ox + (x + 0.5f + dx * 0.5f) * cs,
                                        fy + 1.20f,
                                        oz + (z + 0.5f + dz * 0.5f) * cs);
                                    Vector3 outwardWorld = root.TransformDirection(new Vector3(dx, 0f, dz)).normalized;
                                    Vector3 from = root.TransformPoint(edgeLocal) + outwardWorld * 0.75f;
                                    solidChecks++;
                                    if (!TryHitBuildingWall(from, -outwardWorld, 1.50f, ballisticMask, root))
                                    {
                                        violations.Add(FormatViolation(
                                            mapName,
                                            "Check4_WallXRayLeak",
                                            $"{root.name}/F0/({x},{z},{dir},SOLID)",
                                            root.TransformPoint(edgeLocal),
                                            "ExteriorWall",
                                            "Ballistic ray at h=1.20m passed straight through solid exterior wall (0-X-Ray violation)."));
                                    }
                                }
                            }
                        }
                    }
                }
            }

            private static List<Bounds> CollectBuildingGlassBounds(Transform buildingRoot)
            {
                var list = new List<Bounds>(8);
                MeshRenderer[] rends = buildingRoot.GetComponentsInChildren<MeshRenderer>(false);
                for (int i = 0; i < rends.Length; i++)
                {
                    MeshRenderer mr = rends[i];
                    if (mr == null || !mr.enabled) continue;
                    string rn = mr.gameObject.name;
                    bool nameIsGlass = rn.IndexOf("V6_Glass", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!nameIsGlass)
                    {
                        Material[] mats = mr.sharedMaterials;
                        if (mats != null && mats.Length > 0)
                        {
                            bool hasGlass = false;
                            bool hasSolid = false;
                            for (int mi = 0; mi < mats.Length; mi++)
                            {
                                Material m = mats[mi];
                                if (m == null) continue;
                                string mn = m.name ?? string.Empty;
                                if (mn.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0) hasGlass = true;
                                else hasSolid = true;
                            }

                            if (hasGlass && !hasSolid)
                            {
                                list.Add(mr.bounds);
                                continue;
                            }

                            // For modular residential walls with baked glass submeshes, extract world bounds of glass vertices per submesh
                            if (hasGlass && hasSolid && mr.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                            {
                                Mesh mesh = mf.sharedMesh;
                                Vector3[] verts = mesh.vertices;
                                Matrix4x4 l2w = mr.transform.localToWorldMatrix;
                                for (int sm = 0; sm < mesh.subMeshCount && sm < mats.Length; sm++)
                                {
                                    Material m = mats[sm];
                                    if (m == null || (m.name ?? string.Empty).IndexOf("Glass", StringComparison.OrdinalIgnoreCase) < 0)
                                        continue;
                                    int[] tris = mesh.GetTriangles(sm);
                                    if (tris.Length == 0) continue;
                                    Bounds gb = new Bounds(l2w.MultiplyPoint3x4(verts[tris[0]]), Vector3.zero);
                                    for (int ti = 1; ti < tris.Length; ti++)
                                        gb.Encapsulate(l2w.MultiplyPoint3x4(verts[tris[ti]]));
                                    list.Add(gb);
                                }
                            }
                        }
                        continue;
                    }

                    list.Add(mr.bounds);
                }

                return list;
            }

            private static bool HasGlassBelowSillHeight(List<Bounds> glassBounds, Vector3 edgeWorldBase, float maxSillY)
            {
                for (int i = 0; i < glassBounds.Count; i++)
                {
                    Bounds b = glassBounds[i];
                    if (b.min.y >= maxSillY || b.max.y <= edgeWorldBase.y + 0.05f) continue;
                    float dx = edgeWorldBase.x < b.min.x ? b.min.x - edgeWorldBase.x : (edgeWorldBase.x > b.max.x ? edgeWorldBase.x - b.max.x : 0f);
                    float dz = edgeWorldBase.z < b.min.z ? b.min.z - edgeWorldBase.z : (edgeWorldBase.z > b.max.z ? edgeWorldBase.z - b.max.z : 0f);
                    if (dx * dx + dz * dz <= 0.65f * 0.65f)
                        return true;
                }

                return false;
            }

            private static bool IsIntactPoiV6GlassCollider(Collider col, Transform buildingRoot)
            {
                if (col == null || buildingRoot == null || !col.transform.IsChildOf(buildingRoot)) return false;
                string n = col.gameObject.name;
                string pn = col.transform.parent != null ? col.transform.parent.name : string.Empty;
                bool isNoCol = n.IndexOf("_NoCol", StringComparison.OrdinalIgnoreCase) >= 0 ||
                               pn.IndexOf("_NoCol", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isNoCol) return false;
                return n.StartsWith("V6_Glass", StringComparison.OrdinalIgnoreCase) ||
                       pn.StartsWith("V6_Glass", StringComparison.OrdinalIgnoreCase) ||
                       n.IndexOf("V6_Glass_Col", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            private static bool TryHitBallisticBlocker(Vector3 origin, Vector3 dir, float dist, int ballisticMask, out RaycastHit blockingHit)
            {
                blockingHit = default;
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
                        blockingHit = hits[i];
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

            public static void RunCheck5WhitelistedGameplayColliders(
                Scene scene,
                string mapName,
                MeshBvhCache meshCache,
                List<string> violations)
            {
                Assert.That(LayerMask.NameToLayer("MovementOnly"), Is.EqualTo(8),
                    $"[{mapName}] [Check5] Layer 'MovementOnly' must be configured at index 8.");

                var colliders = new List<Collider>(4096);
                GetAllSceneObjects(scene, colliders);
                var bindings = new List<SolidMeshBinding>(16);

                for (int i = 0; i < colliders.Count; i++)
                {
                    Collider col = colliders[i];
                    if (col == null || !col.enabled || col.isTrigger || !col.gameObject.activeInHierarchy) continue;
                    if (!IsWhitelistedGameplayCollider(col)) continue;

                    string name = col.gameObject.name;
                    bool isWaterway = name.StartsWith("Waterway_", StringComparison.Ordinal);

                    if (isWaterway)
                    {
                        if (!IsOnMovementOnlyLayer(col.gameObject) && IsOnBallisticLayer(col))
                        {
                            violations.Add(FormatViolation(
                                mapName,
                                "Check5_WaterwayBlocksBullets",
                                GetPath(col.transform),
                                col.bounds.center,
                                col.GetType().Name,
                                "Waterway_* collider is on a ballistic layer and deflects bullets like solid concrete (move to MovementOnly)."));
                        }

                        MeshRenderer waterMr = col.GetComponent<MeshRenderer>();
                        if (waterMr != null && waterMr.enabled)
                        {
                            float floatDelta = col.bounds.max.y - waterMr.bounds.max.y;
                            if (floatDelta > 0.05f)
                            {
                                violations.Add(FormatViolation(
                                    mapName,
                                    "Check5_WaterwayFloatingCollider",
                                    GetPath(col.transform),
                                    col.bounds.center,
                                    col.GetType().Name,
                                    $"Waterway collider max.y ({col.bounds.max.y:F2}m) floats {floatDelta:F2}m above visible water surface ({waterMr.bounds.max.y:F2}m)."));
                            }
                        }

                        continue;
                    }

                    if (!IsOnBallisticLayer(col)) continue;

                    // StairRampCollider_<id> intentionally sits on Layer 0 (Default) while sibling stepped Stair_<id> stays addCollider=false
                    if (name.StartsWith("StairRampCollider_", StringComparison.Ordinal))
                    {
                        AuditBallisticStairRampCollider(mapName, col, violations);
                        continue;
                    }

                    // On ballistic mask: must have congruent visible solid mesh within <= 0.06m
                    CollectBackingSolidBindings(col, meshCache, bindings, allowParentFallback: false);
                    if (bindings.Count == 0)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check5_BallisticAirTrap",
                            GetPath(col.transform),
                            col.bounds.center,
                            col.GetType().Name,
                            $"Whitelisted gameplay collider '{name}' has no own solid visible mesh and sits on ballistic layer '{LayerMask.LayerToName(col.gameObject.layer)}' (must move to MovementOnly)."));
                    }
                    else if (TryCheckColliderExcess(col, col.transform.localToWorldMatrix, col.transform.worldToLocalMatrix, col.bounds, bindings, Check2BoundsMarginMeters, out float maxOver, out string detail))
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check5_BallisticAirTrap",
                            GetPath(col.transform),
                            col.bounds.center,
                            col.GetType().Name,
                            $"Whitelisted gameplay collider '{name}' overhangs its visible solid mesh by {maxOver:F3}m (>{Check2BoundsMarginMeters:F2}m): {detail}."));
                    }
                }
            }

            private static Transform FindAncestorStartingWith(Transform tf, string prefix)
            {
                for (Transform cur = tf; cur != null; cur = cur.parent)
                {
                    if (cur.name.StartsWith(prefix, StringComparison.Ordinal))
                        return cur;
                }

                return null;
            }

            private static Bounds ComputeHierarchyMeshBounds(Transform root)
            {
                MeshRenderer[] rends = root.GetComponentsInChildren<MeshRenderer>(false);
                bool any = false;
                Bounds b = default;
                for (int i = 0; i < rends.Length; i++)
                {
                    MeshRenderer r = rends[i];
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || IsLowLodSibling(r.transform)) continue;
                    if (!any) { b = r.bounds; any = true; }
                    else b.Encapsulate(r.bounds);
                }

                return b;
            }

            private static void AuditBallisticStairRampCollider(string mapName, Collider col, List<string> violations)
            {
                string name = col.gameObject.name;
                string suffix = name.Substring("StairRampCollider_".Length);
                Transform stairTf = col.transform.parent != null ? col.transform.parent.Find("Stair_" + suffix) : null;
                if (stairTf == null)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "Check5_BallisticAirTrap",
                        GetPath(col.transform),
                        col.bounds.center,
                        col.GetType().Name,
                        $"Layer-0 '{name}' is missing sibling solid stair mesh 'Stair_{suffix}'."));
                    return;
                }

                MeshRenderer[] stairRends = stairTf.GetComponentsInChildren<MeshRenderer>(false);
                bool anyVis = false;
                Bounds stairWorldBounds = default;
                Matrix4x4 stairW2L = stairTf.worldToLocalMatrix;
                Bounds stairLocalBounds = default;
                for (int i = 0; i < stairRends.Length; i++)
                {
                    MeshRenderer mr = stairRends[i];
                    if (mr == null || !mr.enabled || !mr.gameObject.activeInHierarchy || IsLowLodSibling(mr.transform)) continue;
                    MeshFilter mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    Bounds mlb = mf.sharedMesh.bounds;
                    Bounds inStair = TransformLocalAabb(mlb.min, mlb.max, stairW2L * mr.transform.localToWorldMatrix);
                    if (!anyVis)
                    {
                        stairWorldBounds = mr.bounds;
                        stairLocalBounds = inStair;
                        anyVis = true;
                    }
                    else
                    {
                        stairWorldBounds.Encapsulate(mr.bounds);
                        stairLocalBounds.Encapsulate(inStair.min);
                        stairLocalBounds.Encapsulate(inStair.max);
                    }
                }

                if (!anyVis)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "Check5_BallisticAirTrap",
                        GetPath(col.transform),
                        col.bounds.center,
                        col.GetType().Name,
                        $"Sibling 'Stair_{suffix}' has no active visible MeshRenderer."));
                    return;
                }

                float topOver = col.bounds.max.y - stairWorldBounds.max.y;
                if (topOver > Check2BoundsMarginMeters)
                {
                    violations.Add(FormatViolation(
                        mapName,
                        "Check5_BallisticAirTrap",
                        GetPath(col.transform),
                        col.bounds.center,
                        col.GetType().Name,
                        $"StairRampCollider top ({col.bounds.max.y:F2}m) floats {topOver:F3}m (>0.06m) above 'Stair_{suffix}' ({stairWorldBounds.max.y:F2}m)."));
                }

                if (col is BoxCollider bc)
                {
                    Bounds rampInStair = TransformLocalAabb(
                        bc.center - bc.size * 0.5f,
                        bc.center + bc.size * 0.5f,
                        stairW2L * bc.transform.localToWorldMatrix);
                    Vector3 sc = stairTf.lossyScale;
                    float sx = Mathf.Abs(sc.x);
                    float sz = Mathf.Abs(sc.z);
                    float overLong = Mathf.Max(stairLocalBounds.min.x - rampInStair.min.x, rampInStair.max.x - stairLocalBounds.max.x) * sx;
                    float overLat = Mathf.Max(stairLocalBounds.min.z - rampInStair.min.z, rampInStair.max.z - stairLocalBounds.max.z) * sz;
                    if (overLong > 0.15f || overLat > Check2BoundsMarginMeters)
                    {
                        violations.Add(FormatViolation(
                            mapName,
                            "Check5_BallisticAirTrap",
                            GetPath(col.transform),
                            col.bounds.center,
                            "BoxCollider",
                            $"StairRampCollider footprint exceeds 'Stair_{suffix}': longitudinal={overLong:F3}m (tol=0.15m), lateral={overLat:F3}m (tol=0.06m)."));
                    }
                }
            }

            public static void RunCheck7RuntimePrefabs(
                MeshBvhCache meshCache,
                string fixtureName,
                List<string> violations)
            {
                string[] propDirs =
                {
                    "Assets/_Project/Resources/Props",
                    "Assets/_Project/Resources/Items/World",
                };
                const string enemiesDir = "Assets/_Project/Resources/Enemies";

                int propCount = 0;
                int enemyCount = 0;
                var bindings = new List<SolidMeshBinding>(16);

                for (int di = 0; di < propDirs.Length; di++)
                {
                    string dir = propDirs[di];
                    if (!Directory.Exists(dir)) continue;
                    string[] files = Directory.GetFiles(dir, "*.prefab", SearchOption.TopDirectoryOnly);
                    for (int fi = 0; fi < files.Length; fi++)
                    {
                        string assetPath = files[fi].Replace('\\', '/');
                        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                        if (prefab == null) continue;
                        propCount++;

                        Transform prefabRoot = prefab.transform;
                        Collider[] cols = prefab.GetComponentsInChildren<Collider>(true);
                        for (int ci = 0; ci < cols.Length; ci++)
                        {
                            Collider col = cols[ci];
                            if (!IsOnBallisticLayer(col, prefabRoot)) continue;
                            bool isPrimitive = col is BoxCollider || col is CapsuleCollider || col is SphereCollider;
                            bool isNonMatchingMesh = col is MeshCollider mc && !HasMatchingConcaveOwnMeshCollider(mc);
                            if (!isPrimitive && !isNonMatchingMesh) continue;
                            if (IsIgnoredCollider(col)) continue;

                            CollectBackingSolidBindings(col, meshCache, bindings, allowParentFallback: true, prefabRoot: prefabRoot, useNativeTransformMatrices: true);
                            if (bindings.Count == 0)
                            {
                                violations.Add(FormatViolation(
                                    fixtureName,
                                    "Check7_PrefabNoBackingMesh",
                                    $"{prefab.name}/{GetPath(col.transform)}",
                                    Vector3.zero,
                                    col.GetType().Name,
                                    $"Active non-trigger ballistic collider in '{assetPath}' has no visible solid mesh."));
                                continue;
                            }

                            Matrix4x4 colL2W = col.transform.localToWorldMatrix;
                            Matrix4x4 colW2L = col.transform.worldToLocalMatrix;
                            GetLocalColliderBox(col, out Vector3 lc, out Vector3 ls);
                            Bounds colPrefabBounds = TransformLocalAabb(lc - ls * 0.5f, lc + ls * 0.5f, colL2W);

                            if (!isPrimitive)
                            {
                                if (TryCheckColliderExcess(col, colL2W, colW2L, colPrefabBounds, bindings, Check2BoundsMarginMeters, out float mcOver, out string mcDetail))
                                {
                                    violations.Add(FormatViolation(
                                        fixtureName,
                                        "Check7_PrefabOversizedMargin",
                                        $"{prefab.name}/{GetPath(col.transform)}",
                                        colPrefabBounds.center,
                                        col.GetType().Name,
                                        $"{mcDetail} | maxOver={mcOver:F3}m (>{Check2BoundsMarginMeters:F2}m) | prefab={assetPath}"));
                                }
                                continue;
                            }

                            // 1:1 parity with DiagnosticRunner.AuditRuntimePrefabs (native transform matrices + gap = bestMeshDist - colDist <= 0.10m + 4x4 grid)
                            EvaluatePrefabSilhouetteParity(
                                col,
                                colL2W,
                                colW2L,
                                colPrefabBounds,
                                bindings,
                                out int totalHits,
                                out int airHits,
                                out float maxAirDist,
                                out Vector3 worstAirPos,
                                out string diagDetail);

                            if (totalHits > 0)
                            {
                                float ratio = airHits / (float)totalHits;
                                if (airHits >= Check1MinAirHits && ratio > Check1AirRatioThreshold)
                                {
                                    violations.Add(FormatViolation(
                                        fixtureName,
                                        "Check7_PrefabAlphaWall",
                                        $"{prefab.name}/{GetPath(col.transform)}",
                                        worstAirPos,
                                        col.GetType().Name,
                                        string.Format(
                                            CultureInfo.InvariantCulture,
                                            "airHits/totalHits={0}/{1} ({2:F1}%) | maxAirDist={3:F2}m | prefab={4} | {5}",
                                            airHits,
                                            totalHits,
                                            ratio * 100f,
                                            maxAirDist,
                                            assetPath,
                                            diagDetail)));
                                }
                            }

                            if (TryCheckColliderExcess(col, colL2W, colW2L, colPrefabBounds, bindings, Check2BoundsMarginMeters, out float maxOver, out string detail))
                            {
                                violations.Add(FormatViolation(
                                    fixtureName,
                                    "Check7_PrefabOversizedMargin",
                                    $"{prefab.name}/{GetPath(col.transform)}",
                                    colPrefabBounds.center,
                                    col.GetType().Name,
                                    $"{detail} | maxOver={maxOver:F3}m (>{Check2BoundsMarginMeters:F2}m) | prefab={assetPath}"));
                            }
                        }
                    }
                }

                if (Directory.Exists(enemiesDir))
                {
                    string[] files = Directory.GetFiles(enemiesDir, "*.prefab", SearchOption.TopDirectoryOnly);
                    for (int fi = 0; fi < files.Length; fi++)
                    {
                        string assetPath = files[fi].Replace('\\', '/');
                        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                        if (prefab == null) continue;
                        enemyCount++;

                        Transform enemyRoot = prefab.transform;
                        Bounds visBounds = default;
                        bool hasVis = TryComputePrefabVisualBounds(prefab, out visBounds);
                        Collider[] cols = prefab.GetComponentsInChildren<Collider>(true);
                        for (int ci = 0; ci < cols.Length; ci++)
                        {
                            Collider col = cols[ci];
                            if (col == null || !col.enabled || col.isTrigger || !IsActiveWithinRoot(col.gameObject, enemyRoot)) continue;

                            string cname = col.gameObject.name;
                            bool isHead = cname.IndexOf("HeadHitbox", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool isHitbox = isHead
                                || cname.IndexOf("BodyHitbox", StringComparison.OrdinalIgnoreCase) >= 0
                                || cname.IndexOf("Hitbox_", StringComparison.OrdinalIgnoreCase) >= 0;

                            if (col is BoxCollider bc && !isHitbox)
                            {
                                Matrix4x4 colL2W = ComputeRelativeMatrix(bc.transform, enemyRoot);
                                Bounds cb = TransformLocalAabb(bc.center - bc.size * 0.5f, bc.center + bc.size * 0.5f, colL2W);
                                if (hasVis)
                                {
                                    float overX = Mathf.Max(visBounds.min.x - cb.min.x, cb.max.x - visBounds.max.x);
                                    float overZ = Mathf.Max(visBounds.min.z - cb.min.z, cb.max.z - visBounds.max.z);
                                    float overY = Mathf.Max(visBounds.min.y - cb.min.y, cb.max.y - visBounds.max.y);
                                    float maxOver = Mathf.Max(overX, Mathf.Max(overY, overZ));
                                    if (maxOver > 0.15f)
                                    {
                                        violations.Add(FormatViolation(
                                            fixtureName,
                                            "Check7_EnemyOversizedBox",
                                            $"{prefab.name}/{GetPath(col.transform)}",
                                            cb.center,
                                            "BoxCollider",
                                            $"Enemy BoxCollider extends {maxOver:F2}m (>0.15m) beyond rendered bounds."));
                                    }
                                }
                            }
                            else if (col is CapsuleCollider cap)
                            {
                                Matrix4x4 colL2W = ComputeRelativeMatrix(cap.transform, enemyRoot);
                                float maxScaleXZ = Mathf.Max(colL2W.GetColumn(0).magnitude, colL2W.GetColumn(2).magnitude);
                                float worldRadius = cap.radius * maxScaleXZ;
                                float limit = isHead ? 0.50f : (isHitbox ? 0.60f : 0.55f);
                                if (worldRadius > limit)
                                {
                                    violations.Add(FormatViolation(
                                        fixtureName,
                                        "Check7_EnemyOversizedCapsule",
                                        $"{prefab.name}/{GetPath(col.transform)}",
                                        colL2W.MultiplyPoint3x4(cap.center),
                                        "CapsuleCollider",
                                        $"Enemy CapsuleCollider radius={worldRadius:F2}m > {limit:F2}m."));
                                }
                            }
                            else if (col is SphereCollider sph && isHead)
                            {
                                Matrix4x4 colL2W = ComputeRelativeMatrix(sph.transform, enemyRoot);
                                float maxScale = Mathf.Max(
                                    colL2W.GetColumn(0).magnitude,
                                    Mathf.Max(colL2W.GetColumn(1).magnitude, colL2W.GetColumn(2).magnitude));
                                float worldRadius = sph.radius * maxScale;
                                if (worldRadius > 0.50f)
                                {
                                    violations.Add(FormatViolation(
                                        fixtureName,
                                        "Check7_EnemyOversizedHeadHitbox",
                                        $"{prefab.name}/{GetPath(col.transform)}",
                                        colL2W.MultiplyPoint3x4(sph.center),
                                        "SphereCollider",
                                        $"Enemy HeadHitbox SphereCollider radius={worldRadius:F2}m > 0.50m."));
                                }
                            }
                        }
                    }
                }

                Assert.That(propCount, Is.GreaterThan(0), "[RuntimePrefabs] Expected >= 1 prop/item prefab.");
                Assert.That(enemyCount, Is.GreaterThan(0), "[RuntimePrefabs] Expected >= 1 enemy prefab.");
            }

            private static void EvaluatePrefabSilhouetteParity(
                Collider col,
                Matrix4x4 colL2W,
                Matrix4x4 colW2L,
                Bounds colBounds,
                List<SolidMeshBinding> bindings,
                out int totalHits,
                out int airHits,
                out float maxAirDist,
                out Vector3 worstAirPos,
                out string diagDetail)
            {
                totalHits = 0;
                airHits = 0;
                maxAirDist = 0f;
                worstAirPos = colBounds.center;
                diagDetail = string.Empty;

                GetLocalColliderBox(col, out Vector3 lCenter, out Vector3 lSize);
                if (lSize.x < 1e-4f || lSize.y < 1e-4f || lSize.z < 1e-4f) return;

                Vector3 e = lSize * 0.5f;
                const float pad = 0.25f;
                float[] g = { -0.75f, -0.25f, 0.25f, 0.75f };
                Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                float maxScale = Mathf.Max(
                    colL2W.GetColumn(0).magnitude,
                    Mathf.Max(colL2W.GetColumn(1).magnitude, colL2W.GetColumn(2).magnitude));

                bool capturedFirstAir = false;
                for (int ni = 0; ni < normals.Length; ni++)
                {
                    Vector3 n = normals[ni];
                    Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
                    Vector3 v = Vector3.Cross(n, u);
                    float nExt = Mathf.Abs(Vector3.Dot(e, n));
                    float uExt = Mathf.Abs(Vector3.Dot(e, u));
                    float vExt = Mathf.Abs(Vector3.Dot(e, v));
                    float maxDist = (nExt + pad) * 2.2f * maxScale;

                    for (int ui = 0; ui < g.Length; ui++)
                    {
                        for (int vi = 0; vi < g.Length; vi++)
                        {
                            Vector3 localOrigin = lCenter + n * (nExt + pad) + u * (uExt * g[ui]) + v * (vExt * g[vi]);
                            Vector3 worldOrigin = colL2W.MultiplyPoint3x4(localOrigin);
                            Vector3 worldDir = colL2W.MultiplyVector(-n).normalized;

                            if (!RaycastSingleColliderAnalytic(col, colL2W, colW2L, worldOrigin, worldDir, maxDist, out float colDist, out Vector3 hitPt))
                                continue;
                            totalHits++;

                            bool hitMesh = false;
                            float bestMeshDist = float.MaxValue;
                            for (int bi = 0; bi < bindings.Count; bi++)
                            {
                                if (bindings[bi].Bvh.TryFindClosestWorldRayHit(bindings[bi].WorldToLocal, worldOrigin, worldDir, maxDist, out float md) &&
                                    md < bestMeshDist)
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
                                gap = Mathf.Min(colBounds.size.magnitude, 2.0f);
                            }
                            else
                            {
                                gap = bestMeshDist - colDist;
                                isAir = gap > Check1NormalTolMeters;
                            }

                            if (isAir)
                            {
                                airHits++;
                                if (gap > maxAirDist)
                                {
                                    maxAirDist = gap;
                                    worstAirPos = hitPt;
                                }

                                if (!capturedFirstAir)
                                {
                                    capturedFirstAir = true;
                                    Bounds mb0 = bindings[0].WorldBounds;
                                    diagDetail = string.Format(
                                        CultureInfo.InvariantCulture,
                                        "colPos={0}, meshPos={1}, colBounds={2}, meshBounds={3}, hitMesh={4}, colDist={5:F3}, meshDist={6:F3}",
                                        (Vector3)colL2W.GetColumn(3),
                                        (Vector3)bindings[0].LocalToWorld.GetColumn(3),
                                        colBounds.center,
                                        mb0.center,
                                        hitMesh,
                                        colDist,
                                        hitMesh ? bestMeshDist : -1f);
                                }
                            }
                        }
                    }
                }
            }

            private static bool TryComputePrefabVisualBounds(GameObject prefab, out Bounds bounds)
            {
                bounds = default;
                bool any = false;
                Transform prefabRoot = prefab.transform;
                Renderer[] rends = prefab.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    Renderer r = rends[i];
                    if (r == null || !r.enabled || !IsActiveWithinRoot(r.gameObject, prefabRoot)) continue;
                    if (IsLowLodSibling(r.transform)) continue;
                    Bounds lb = default;
                    if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                    {
                        lb = smr.sharedMesh.bounds;
                    }
                    else if (r is MeshRenderer mr)
                    {
                        MeshFilter mf = mr.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null) continue;
                        lb = mf.sharedMesh.bounds;
                    }
                    else
                    {
                        continue;
                    }

                    Matrix4x4 l2r = ComputeRelativeMatrix(r.transform, prefabRoot);
                    Bounds tb = TransformLocalAabb(lb.min, lb.max, l2r);
                    if (!any) { bounds = tb; any = true; }
                    else bounds.Encapsulate(tb);
                }

                return any;
            }

            private static string ResolveBuildingJsonPath(string buildingsDir, string archetypesDir, string buildingId)
            {
                string direct = Path.Combine(buildingsDir, $"{buildingId}.json");
                if (File.Exists(direct)) return direct;
                string arch = Path.Combine(archetypesDir, $"{buildingId}.json");
                if (File.Exists(arch)) return arch;
                return null;
            }

            private static bool TryGetDirectionVector(string dir, out int dx, out int dz)
            {
                dx = 0;
                dz = 0;
                if (string.IsNullOrEmpty(dir)) return false;
                switch (dir.Trim().ToUpperInvariant())
                {
                    case "N": dz = 1; return true;
                    case "S": dz = -1; return true;
                    case "E": dx = 1; return true;
                    case "W": dx = -1; return true;
                    default: return false;
                }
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

            private static BuildingLayoutDef ParseBuildingLayout(string json)
            {
                if (!(MiniJson.Parse(json) is Dictionary<string, object> root))
                    return null;

                var def = new BuildingLayoutDef
                {
                    CellSize = GetFloat(root, "gridCellSizeMeters", 2.0f),
                    FloorHeight = GetFloat(root, "floorHeightMeters", 3.5f),
                    GridWidth = GetInt(root, "gridWidth", 0),
                    GridDepth = GetInt(root, "gridDepth", 0),
                };

                if (root.TryGetValue("floors", out object floorsObj) && floorsObj is List<object> floorsList)
                {
                    for (int fi = 0; fi < floorsList.Count; fi++)
                    {
                        if (!(floorsList[fi] is Dictionary<string, object> floorDict)) continue;
                        var fl = new FloorLayoutDef
                        {
                            FloorIndex = GetInt(floorDict, "floorIndex", fi),
                        };

                        if (floorDict.TryGetValue("tiles", out object tilesObj) && tilesObj is List<object> rows)
                        {
                            for (int rz = 0; rz < rows.Count; rz++)
                            {
                                var rowList = new List<string>();
                                if (rows[rz] is List<object> cols)
                                {
                                    for (int cx = 0; cx < cols.Count; cx++)
                                    {
                                        rowList.Add(cols[cx] != null ? Convert.ToString(cols[cx], CultureInfo.InvariantCulture) : string.Empty);
                                    }
                                }
                                fl.Tiles.Add(rowList);
                            }
                        }

                        if (floorDict.TryGetValue("openings", out object opsObj) && opsObj is List<object> opsList)
                        {
                            for (int oi = 0; oi < opsList.Count; oi++)
                            {
                                if (!(opsList[oi] is Dictionary<string, object> opDict)) continue;
                                fl.Openings.Add(new OpeningDef
                                {
                                    X = GetInt(opDict, "x", 0),
                                    Z = GetInt(opDict, "z", 0),
                                    Dir = GetString(opDict, "dir"),
                                    Kind = GetString(opDict, "kind"),
                                    PortalGroup = GetString(opDict, "portalGroup"),
                                });
                            }
                        }

                        def.Floors.Add(fl);
                    }
                }

                return def;
            }

            private static string GetString(Dictionary<string, object> dict, string key) =>
                dict.TryGetValue(key, out object v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : string.Empty;

            private static int GetInt(Dictionary<string, object> dict, string key, int fallback) =>
                dict.TryGetValue(key, out object v) && v != null
                    ? (v is double d ? (int)Math.Round(d) : Convert.ToInt32(v, CultureInfo.InvariantCulture))
                    : fallback;

            private static float GetFloat(Dictionary<string, object> dict, string key, float fallback) =>
                dict.TryGetValue(key, out object v) && v != null
                    ? Convert.ToSingle(v, CultureInfo.InvariantCulture)
                    : fallback;
        }

        private sealed class BuildingLayoutDef
        {
            public float CellSize;
            public float FloorHeight;
            public int GridWidth;
            public int GridDepth;
            public readonly List<FloorLayoutDef> Floors = new List<FloorLayoutDef>();
        }

        private sealed class FloorLayoutDef
        {
            public int FloorIndex;
            public readonly List<List<string>> Tiles = new List<List<string>>();
            public readonly List<OpeningDef> Openings = new List<OpeningDef>();
        }

        private sealed class OpeningDef
        {
            public int X;
            public int Z;
            public string Dir;
            public string Kind;
            public string PortalGroup;
        }

        private static class MiniJson
        {
            public static object Parse(string text)
            {
                if (string.IsNullOrEmpty(text)) return null;
                int idx = 0;
                return ParseValue(text, ref idx);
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
                if (c == 't' && i + 4 <= s.Length && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
                if (c == 'f' && i + 5 <= s.Length && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
                if (c == 'n' && i + 4 <= s.Length && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
                return ParseNumber(s, ref i);
            }

            private static Dictionary<string, object> ParseObject(string s, ref int i)
            {
                var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                i++;
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == '}') { i++; break; }
                    string key = ParseString(s, ref i);
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ':') i++;
                    dict[key] = ParseValue(s, ref i);
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') i++;
                }

                return dict;
            }

            private static List<object> ParseArray(string s, ref int i)
            {
                var list = new List<object>();
                i++;
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length) break;
                    if (s[i] == ']') { i++; break; }
                    list.Add(ParseValue(s, ref i));
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') i++;
                }

                return list;
            }

            private static string ParseString(string s, ref int i)
            {
                i++;
                var sb = new StringBuilder();
                while (i < s.Length)
                {
                    char c = s[i++];
                    if (c == '"') break;
                    if (c == '\\' && i < s.Length)
                    {
                        char esc = s[i++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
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
                return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) ? val : 0.0;
            }
        }
    }
}
#endif
