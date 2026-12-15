using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Category of a solid world object tracked in <see cref="WorldPlacementRegistry"/>.
    /// Governs pairwise minimum clearances and ground-cover exclusion buffers.
    /// </summary>
    public enum PlacementCategory
    {
        PoiBuilding = 0,
        FillerBuilding = 1,
        Vehicle = 2,
        Container = 3,
        Carport = 4,
        Shed = 5,
        StructureProp = 6,
        Fence = 7,
        Tree = 8,
        Bush = 9,
        StreetProp = 10,
    }

    /// <summary>
    /// Pure 2D oriented bounding box on the XZ ground plane (Unity left-handed Y-up convention).
    /// Supports exact Separating Axis Theorem (SAT) intersection and exact Euclidean distance.
    /// </summary>
    public readonly struct WorldObb2D
    {
        public float CenterX { get; }
        public float CenterZ { get; }
        public float HalfX { get; }
        public float HalfZ { get; }

        /// <summary>Unit local +X axis in XZ.</summary>
        public float AxisXx { get; }
        public float AxisXz { get; }

        /// <summary>Unit local +Z axis in XZ (orthogonal to AxisX).</summary>
        public float AxisZx { get; }
        public float AxisZz { get; }

        public float BoundingRadius { get; }

        public WorldObb2D(
            float centerX,
            float centerZ,
            float halfX,
            float halfZ,
            float axisXx,
            float axisXz)
        {
            CenterX = centerX;
            CenterZ = centerZ;
            HalfX = halfX < 0.01f ? 0.01f : halfX;
            HalfZ = halfZ < 0.01f ? 0.01f : halfZ;

            float len = (float)Math.Sqrt(axisXx * axisXx + axisXz * axisXz);
            if (len < 1e-6f)
            {
                AxisXx = 1f;
                AxisXz = 0f;
            }
            else
            {
                AxisXx = axisXx / len;
                AxisXz = axisXz / len;
            }

            // Unity left-handed XZ: if +X = (cos, -sin), then +Z = (sin, cos) = (-AxisXz, AxisXx).
            AxisZx = -AxisXz;
            AxisZz = AxisXx;
            BoundingRadius = (float)Math.Sqrt(HalfX * HalfX + HalfZ * HalfZ);
        }

        public static WorldObb2D FromCenterExtentsYaw(
            float centerX,
            float centerZ,
            float halfX,
            float halfZ,
            float yawDegrees)
        {
            double rad = yawDegrees * (Math.PI / 180.0);
            float cos = (float)Math.Cos(rad);
            float sin = (float)Math.Sin(rad);
            // Unity Quaternion.Euler(0, yaw, 0) * Vector3.right = (cos, 0, -sin)
            return new WorldObb2D(centerX, centerZ, halfX, halfZ, cos, -sin);
        }

        public static WorldObb2D FromAxisAligned(float centerX, float centerZ, float halfX, float halfZ)
        {
            return new WorldObb2D(centerX, centerZ, halfX, halfZ, 1f, 0f);
        }

        public WorldObb2D Expanded(float margin)
        {
            return new WorldObb2D(CenterX, CenterZ, HalfX + margin, HalfZ + margin, AxisXx, AxisXz);
        }

        public bool ContainsPoint(float px, float pz, float margin = 0f)
        {
            float dx = px - CenterX;
            float dz = pz - CenterZ;
            float lx = dx * AxisXx + dz * AxisXz;
            float lz = dx * AxisZx + dz * AxisZz;
            return Math.Abs(lx) <= HalfX + margin && Math.Abs(lz) <= HalfZ + margin;
        }

        public float DistanceToPoint(float px, float pz)
        {
            float dx = px - CenterX;
            float dz = pz - CenterZ;
            float lx = dx * AxisXx + dz * AxisXz;
            float lz = dx * AxisZx + dz * AxisZz;

            float ex = Math.Abs(lx) - HalfX;
            float ez = Math.Abs(lz) - HalfZ;
            float cx = ex > 0f ? ex : 0f;
            float cz = ez > 0f ? ez : 0f;
            return (float)Math.Sqrt(cx * cx + cz * cz);
        }

        public void GetCorner(int index, out float x, out float z)
        {
            float sx = (index & 1) == 0 ? -HalfX : HalfX;
            float sz = (index & 2) == 0 ? -HalfZ : HalfZ;
            x = CenterX + sx * AxisXx + sz * AxisZx;
            z = CenterZ + sx * AxisXz + sz * AxisZz;
        }

        public void GetAabb(out float minX, out float maxX, out float minZ, out float maxZ)
        {
            float extX = Math.Abs(AxisXx) * HalfX + Math.Abs(AxisZx) * HalfZ;
            float extZ = Math.Abs(AxisXz) * HalfX + Math.Abs(AxisZz) * HalfZ;
            minX = CenterX - extX;
            maxX = CenterX + extX;
            minZ = CenterZ - extZ;
            maxZ = CenterZ + extZ;
        }

        public static bool Intersects(in WorldObb2D a, in WorldObb2D b)
        {
            float dx = b.CenterX - a.CenterX;
            float dz = b.CenterZ - a.CenterZ;
            float maxDist = a.BoundingRadius + b.BoundingRadius;
            if (dx * dx + dz * dz > maxDist * maxDist)
            {
                return false;
            }

            if (IsSeparatedOnAxis(in a, in b, a.AxisXx, a.AxisXz)) return false;
            if (IsSeparatedOnAxis(in a, in b, a.AxisZx, a.AxisZz)) return false;
            if (IsSeparatedOnAxis(in a, in b, b.AxisXx, b.AxisXz)) return false;
            if (IsSeparatedOnAxis(in a, in b, b.AxisZx, b.AxisZz)) return false;
            return true;
        }

        /// <summary>
        /// Exact minimum Euclidean distance in meters between two 2D OBBs (0 if intersecting/touching).
        /// </summary>
        public static float Distance(in WorldObb2D a, in WorldObb2D b)
        {
            if (Intersects(in a, in b))
            {
                return 0f;
            }

            float minDist = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                a.GetCorner(i, out float ax, out float az);
                float da = b.DistanceToPoint(ax, az);
                if (da < minDist) minDist = da;

                b.GetCorner(i, out float bx, out float bz);
                float db = a.DistanceToPoint(bx, bz);
                if (db < minDist) minDist = db;
            }

            return minDist;
        }

        private static bool IsSeparatedOnAxis(in WorldObb2D a, in WorldObb2D b, float nx, float nz)
        {
            float centerProj = Math.Abs((b.CenterX - a.CenterX) * nx + (b.CenterZ - a.CenterZ) * nz);
            float radA = a.HalfX * Math.Abs(a.AxisXx * nx + a.AxisXz * nz)
                       + a.HalfZ * Math.Abs(a.AxisZx * nx + a.AxisZz * nz);
            float radB = b.HalfX * Math.Abs(b.AxisXx * nx + b.AxisXz * nz)
                       + b.HalfZ * Math.Abs(b.AxisZx * nx + b.AxisZz * nz);
            return centerProj >= radA + radB - 1e-5f;
        }
    }

    public readonly struct PlacementEntry
    {
        public string Tag { get; }
        public PlacementCategory Category { get; }
        public WorldObb2D Bounds { get; }
        public int GroupId { get; }

        public PlacementEntry(string tag, PlacementCategory category, WorldObb2D bounds, int groupId = 0)
        {
            Tag = tag ?? string.Empty;
            Category = category;
            Bounds = bounds;
            GroupId = groupId;
        }
    }

    /// <summary>
    /// Central 2D-OBB spatial occupancy registry shared by WorldCompilerEditor and the automated
    /// Map-Realism Audit tests. Enforces zero interpenetration, strict category clearances
    /// (e.g. Building-Vehicle >= 1.2m, Vehicle-Container >= 1.0m), and grass-free object footprints.
    /// </summary>
    public sealed class WorldPlacementRegistry
    {
        private const float CellSize = 20f;
        private readonly List<PlacementEntry> _entries = new List<PlacementEntry>(2048);
        private readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>(1024);
        private readonly HashSet<int> _queryVisited = new HashSet<int>();

        public int Count => _entries.Count;
        public IReadOnlyList<PlacementEntry> Entries => _entries;

        public static bool IsBuilding(PlacementCategory cat)
        {
            return cat == PlacementCategory.PoiBuilding || cat == PlacementCategory.FillerBuilding;
        }

        /// <summary>
        /// Mandatory minimum Euclidean distance (meters) between two solid world objects.
        /// Returns a negative value when overlap is explicitly permitted (e.g. a car parked inside its own carport).
        /// </summary>
        public static float GetRequiredClearance(
            PlacementCategory a,
            PlacementCategory b,
            int groupA = 0,
            int groupB = 0)
        {
            // Explicit paired-group allowances:
            if (groupA != 0 && groupA == groupB)
            {
                if ((a == PlacementCategory.Carport && b == PlacementCategory.Vehicle) ||
                    (a == PlacementCategory.Vehicle && b == PlacementCategory.Carport))
                {
                    return -1f;
                }

                // Adjacent fence segments belonging to the same parcel fence chain may meet at corners/ends
                if (a == PlacementCategory.Fence && b == PlacementCategory.Fence)
                {
                    return -1f;
                }
            }

            // Symmetric ordering (normalize so a <= b)
            if ((int)a > (int)b)
            {
                PlacementCategory tmp = a;
                a = b;
                b = tmp;
            }

            bool aBld = IsBuilding(a);
            bool bBld = IsBuilding(b);

            // Building <-> *
            if (aBld && bBld) return 1.50f;
            if (aBld)
            {
                switch (b)
                {
                    case PlacementCategory.Vehicle: return 1.25f;       // Hard BUG-001 rule (>= 1.2m)
                    case PlacementCategory.Container: return 1.05f;
                    case PlacementCategory.Carport: return 1.00f;
                    case PlacementCategory.Shed: return 1.00f;
                    case PlacementCategory.Tree: return 3.40f;          // Zero roof-canopy clipping
                    case PlacementCategory.StructureProp: return 0.70f;
                    case PlacementCategory.Fence: return 0.55f;
                    case PlacementCategory.Bush: return 0.55f;
                    case PlacementCategory.StreetProp: return 0.55f;
                }
            }

            // Vehicle <-> *
            if (a == PlacementCategory.Vehicle)
            {
                switch (b)
                {
                    case PlacementCategory.Vehicle: return 1.05f;       // Hard BUG-001/002 rule (>= 1.0m)
                    case PlacementCategory.Container: return 1.05f;     // Hard BUG-002 rule (>= 1.0m)
                    case PlacementCategory.Carport: return 0.90f;       // Different parcel's carport
                    case PlacementCategory.Shed: return 0.90f;
                    case PlacementCategory.Tree: return 1.15f;
                    case PlacementCategory.StructureProp: return 0.75f;
                    case PlacementCategory.Fence: return 0.70f;
                    case PlacementCategory.Bush: return 0.65f;
                    case PlacementCategory.StreetProp: return 0.65f;
                }
            }

            // Container <-> *
            if (a == PlacementCategory.Container)
            {
                switch (b)
                {
                    case PlacementCategory.Container: return 0.85f;
                    case PlacementCategory.Carport: return 0.85f;
                    case PlacementCategory.Shed: return 0.85f;
                    case PlacementCategory.Tree: return 1.25f;
                    case PlacementCategory.StructureProp: return 0.75f;
                    case PlacementCategory.Fence: return 0.70f;
                    case PlacementCategory.Bush: return 0.60f;
                    case PlacementCategory.StreetProp: return 0.65f;
                }
            }

            // Carport / Shed <-> *
            if (a == PlacementCategory.Carport || a == PlacementCategory.Shed)
            {
                if (b == PlacementCategory.Tree) return 1.40f;
                return 0.55f;
            }

            // StructureProp <-> *
            if (a == PlacementCategory.StructureProp)
            {
                if (b == PlacementCategory.Tree) return 0.90f;
                return 0.45f;
            }

            // Fence <-> *
            if (a == PlacementCategory.Fence)
            {
                if (b == PlacementCategory.Fence) return 0.15f;
                if (b == PlacementCategory.Tree) return 0.85f;
                return 0.45f;
            }

            // Tree <-> *
            if (a == PlacementCategory.Tree)
            {
                if (b == PlacementCategory.Tree) return 0.80f;
                if (b == PlacementCategory.Bush) return 0.50f;
                return 0.55f;
            }

            // Bush <-> *
            if (a == PlacementCategory.Bush)
            {
                if (b == PlacementCategory.Bush) return 0.15f;
                return 0.35f;
            }

            // StreetProp <-> StreetProp
            return 0.45f;
        }

        /// <summary>
        /// Exclusion buffer (meters) around solid world objects where 3D grass/fern clumps must NEVER spawn.
        /// </summary>
        public static float GetGroundCoverBuffer(PlacementCategory category)
        {
            switch (category)
            {
                case PlacementCategory.PoiBuilding: return 0.90f;
                case PlacementCategory.FillerBuilding: return 0.90f;
                case PlacementCategory.Container: return 0.75f;
                case PlacementCategory.Vehicle: return 0.65f;
                case PlacementCategory.Carport: return 0.65f;
                case PlacementCategory.Shed: return 0.65f;
                case PlacementCategory.StructureProp: return 0.60f;
                case PlacementCategory.Fence: return 0.55f;
                case PlacementCategory.Tree: return 0.50f;
                case PlacementCategory.StreetProp: return 0.40f;
                case PlacementCategory.Bush: return 0.25f;
                default: return 0.50f;
            }
        }

        public void Register(string tag, in WorldObb2D bounds, PlacementCategory category, int groupId = 0)
        {
            int idx = _entries.Count;
            _entries.Add(new PlacementEntry(tag, category, bounds, groupId));

            // Expand indexed cell range by maximum possible clearance buffer (4.0m) for fast queries
            bounds.GetAabb(out float minX, out float maxX, out float minZ, out float maxZ);
            int cx0 = CellCoord(minX - 4.0f);
            int cx1 = CellCoord(maxX + 4.0f);
            int cz0 = CellCoord(minZ - 4.0f);
            int cz1 = CellCoord(maxZ + 4.0f);

            for (int cz = cz0; cz <= cz1; cz++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    long key = PackCell(cx, cz);
                    if (!_cells.TryGetValue(key, out List<int> list))
                    {
                        list = new List<int>(8);
                        _cells[key] = list;
                    }
                    list.Add(idx);
                }
            }
        }

        public bool CanPlace(in WorldObb2D bounds, PlacementCategory category, int groupId = 0)
        {
            return CanPlace(in bounds, category, groupId, out _, out _, out _);
        }

        public bool CanPlace(
            in WorldObb2D bounds,
            PlacementCategory category,
            int groupId,
            out PlacementEntry blocker,
            out float actualDistance,
            out float requiredClearance)
        {
            blocker = default;
            actualDistance = float.MaxValue;
            requiredClearance = 0f;

            bounds.GetAabb(out float minX, out float maxX, out float minZ, out float maxZ);
            int cx0 = CellCoord(minX - 4.0f);
            int cx1 = CellCoord(maxX + 4.0f);
            int cz0 = CellCoord(minZ - 4.0f);
            int cz1 = CellCoord(maxZ + 4.0f);

            _queryVisited.Clear();
            for (int cz = cz0; cz <= cz1; cz++)
            {
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    if (!_cells.TryGetValue(PackCell(cx, cz), out List<int> bucket)) continue;
                    for (int i = 0; i < bucket.Count; i++)
                    {
                        int idx = bucket[i];
                        if (!_queryVisited.Add(idx)) continue;

                        PlacementEntry existing = _entries[idx];
                        float req = GetRequiredClearance(category, existing.Category, groupId, existing.GroupId);
                        if (req < 0f) continue;

                        float dx = existing.Bounds.CenterX - bounds.CenterX;
                        float dz = existing.Bounds.CenterZ - bounds.CenterZ;
                        float broadR = bounds.BoundingRadius + existing.Bounds.BoundingRadius + req;
                        if (dx * dx + dz * dz >= broadR * broadR) continue;

                        WorldObb2D existingBounds = existing.Bounds;
                        float dist = WorldObb2D.Distance(in bounds, in existingBounds);
                        if (dist < req - 1e-4f)
                        {
                            blocker = existing;
                            actualDistance = dist;
                            requiredClearance = req;
                            return false;
                        }
                    }
                }
            }

            return true;
        }

        public bool TryRegister(string tag, in WorldObb2D bounds, PlacementCategory category, int groupId = 0)
        {
            if (!CanPlace(in bounds, category, groupId))
            {
                return false;
            }
            Register(tag, in bounds, category, groupId);
            return true;
        }

        public bool IsPointBlockedForGroundCover(float x, float z)
        {
            int cx = CellCoord(x);
            int cz = CellCoord(z);
            if (!_cells.TryGetValue(PackCell(cx, cz), out List<int> bucket))
            {
                return false;
            }

            for (int i = 0; i < bucket.Count; i++)
            {
                PlacementEntry e = _entries[bucket[i]];
                float buf = GetGroundCoverBuffer(e.Category);
                if (e.Bounds.ContainsPoint(x, z, buf))
                {
                    return true;
                }
            }

            return false;
        }

        private static int CellCoord(float v) => (int)Math.Floor(v / CellSize);

        private static long PackCell(int cx, int cz) => ((long)cx << 32) | (uint)cz;
    }
}
