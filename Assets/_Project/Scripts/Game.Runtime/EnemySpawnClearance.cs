using System;
using UnityEngine;
using UnityEngine.AI;

namespace ZSE.Game.Runtime
{
    public enum EnemyClearanceMode : byte
    {
        /// <summary>Spawn placement: full standing capsule must be free of solid obstacles.</summary>
        SpawnStrict = 0,

        /// <summary>Runtime watchdog: only a thin core probe (deeply embedded) counts, so brushing walls never teleports.</summary>
        EmbeddedOnly = 1
    }

    [Flags]
    public enum EnemyObstructionKind : byte
    {
        None = 0,
        SolidOverlap = 1,
        VehicleOverlap = 2,
        EnclosedShell = 4,
        ElevatedRoofOrBasin = 8,
        ExcludedStructure = 16
    }

    /// <summary>
    /// Issue #109: Shared 0-GC placement clearance rules for Raider and Zombie spawns plus runtime relocation.
    /// A candidate is obstructed when it
    ///  (1) overlaps a solid non-ground collider (vehicle BoxCollider, closed prop) via OverlapCapsuleNonAlloc,
    ///  (2) is enclosed by one single obstacle collider (top + at least 3 of 4 side RaycastNonAlloc probes cast from
    ///      OUTSIDE toward the candidate) - this catches hollow MeshColliders whose faces only point outward and
    ///      convex colliders that ignore raycasts starting inside them,
    ///  (3) stands on a disconnected vehicle / closed-prop roof NavMesh island.
    /// All buffers are caller-owned; zero static mutable state (Unity 6.7 UAL0010/UAL0013).
    /// </summary>
    public static class EnemySpawnClearance
    {
        public const float ZombieProbeRadiusMeters = 0.30f;
        public const float RaiderProbeRadiusMeters = 0.36f;
        public const float DefaultProbeHeightMeters = 1.70f;
        public const float StepClearanceMeters = 0.30f;
        public const float EmbeddedProbeRadiusMeters = 0.12f;
        public const float EmbeddedProbeBottomMeters = 0.95f;
        public const float EnclosureSideProbeDistanceMeters = 5.0f;
        public const float EnclosureTopProbeHeightMeters = 7.0f;
        public const float ElevatedObstacleRoofMeters = 0.90f;

        private const int RingSampleCount = 12;
        private const float RingStepMeters = 1.25f;
        private const float NavSnapRadiusMeters = 3.2f;
        private const float MaxNavSnapVerticalDeltaMeters = 0.90f;

        public static bool IsPositionObstructed(
            Vector3 footPos,
            EnemyClearanceMode mode,
            float probeRadius,
            float probeHeight,
            Transform ignoreRoot,
            Collider[] overlapBuffer,
            RaycastHit[] rayBuffer)
        {
            return IsPositionObstructedDetailed(
                footPos,
                mode,
                probeRadius,
                probeHeight,
                ignoreRoot,
                overlapBuffer,
                rayBuffer) != EnemyObstructionKind.None;
        }

        public static EnemyObstructionKind IsPositionObstructedDetailed(
            Vector3 footPos,
            EnemyClearanceMode mode,
            float probeRadius,
            float probeHeight,
            Transform ignoreRoot,
            Collider[] overlapBuffer,
            RaycastHit[] rayBuffer)
        {
            if (overlapBuffer == null || rayBuffer == null || !IsFinite(footPos))
            {
                return EnemyObstructionKind.None;
            }

            EnemyObstructionKind kind = EnemyObstructionKind.None;
            float height = Mathf.Clamp(probeHeight, 0.9f, 2.6f);
            if (mode == EnemyClearanceMode.SpawnStrict)
            {
                float r = Mathf.Clamp(probeRadius, 0.08f, 0.6f);
                Vector3 bottom = footPos + Vector3.up * (StepClearanceMeters + r);
                Vector3 top = footPos + Vector3.up * Mathf.Max(StepClearanceMeters + r + 0.02f, height - r);
                kind |= ClassifyBlockingCapsule(bottom, top, r, footPos.y, ignoreRoot, overlapBuffer);
            }
            else
            {
                // Core probe starts above NavMesh step height (0.75m) so walking over sandbags/curbs never counts.
                Vector3 bottom = footPos + Vector3.up * EmbeddedProbeBottomMeters;
                Vector3 top = footPos + Vector3.up * Mathf.Max(EmbeddedProbeBottomMeters + 0.05f, height - 0.25f);
                kind |= ClassifyBlockingCapsule(bottom, top, EmbeddedProbeRadiusMeters, footPos.y, ignoreRoot, overlapBuffer);
            }

            if (IsEnclosedByObstacle(footPos, height, ignoreRoot, rayBuffer))
            {
                kind |= EnemyObstructionKind.EnclosedShell;
            }

            if (IsStandingOnExcludedStructure(footPos, ignoreRoot, rayBuffer))
            {
                kind |= EnemyObstructionKind.ExcludedStructure;
            }
            else if (IsStandingOnVehicleOrObstacleRoof(footPos, ignoreRoot, rayBuffer))
            {
                kind |= EnemyObstructionKind.ElevatedRoofOrBasin;
            }

            return kind;
        }

        public static bool OverlapsBlockingObstacle(
            Vector3 footPos,
            float probeRadius,
            float probeHeight,
            Transform ignoreRoot,
            Collider[] overlapBuffer)
        {
            float r = Mathf.Clamp(probeRadius, 0.08f, 0.6f);
            float height = Mathf.Clamp(probeHeight, 0.9f, 2.6f);
            Vector3 bottom = footPos + Vector3.up * (StepClearanceMeters + r);
            Vector3 top = footPos + Vector3.up * Mathf.Max(StepClearanceMeters + r + 0.02f, height - r);
            return OverlapsBlockingCapsule(bottom, top, r, footPos.y, ignoreRoot, overlapBuffer);
        }

        /// <summary>
        /// True when the same obstacle collider blocks the probe from above AND from at least 3 of 4 horizontal
        /// directions (rays cast from outside toward the candidate). Separate building ceiling/wall colliders never
        /// count as enclosure, a single vehicle shell/box or closed container does.
        /// </summary>
        public static bool IsEnclosedByObstacle(Vector3 footPos, float probeHeight, Transform ignoreRoot, RaycastHit[] rayBuffer)
        {
            if (rayBuffer == null)
            {
                return false;
            }

            Vector3 chest = footPos + Vector3.up * Mathf.Clamp(probeHeight * 0.62f, 0.6f, 1.4f);
            Collider top = FindFirstSolidCollider(chest + Vector3.up * EnclosureTopProbeHeightMeters, chest, ignoreRoot, rayBuffer);
            if (top == null)
            {
                return false;
            }

            int sameSides = 0;
            for (int i = 0; i < 4; i++)
            {
                Vector3 dir = i == 0 ? Vector3.forward : (i == 1 ? Vector3.back : (i == 2 ? Vector3.right : Vector3.left));
                Collider side = FindFirstSolidCollider(chest + dir * EnclosureSideProbeDistanceMeters, chest, ignoreRoot, rayBuffer);
                if (side != null && ReferenceEquals(side, top))
                {
                    sameSides++;
                    if (sameSides >= 3)
                    {
                        return true;
                    }
                }
                else if ((i + 1) - sameSides >= 2)
                {
                    return false;
                }
            }

            return false;
        }

        public static bool IsStandingOnExcludedStructure(Vector3 footPos, Transform ignoreRoot, RaycastHit[] rayBuffer)
        {
            Collider support = FindSupportColliderBelow(footPos, ignoreRoot, rayBuffer, out _);
            return IsExcludedSpawnStructureCollider(support);
        }

        public static bool IsStandingOnVehicleOrObstacleRoof(Vector3 footPos, Transform ignoreRoot, RaycastHit[] rayBuffer)
        {
            Collider support = FindSupportColliderBelow(footPos, ignoreRoot, rayBuffer, out Vector3 hitPoint);
            if (support == null || support is TerrainCollider)
            {
                return false;
            }

            if (IsExcludedSpawnStructureCollider(support))
            {
                return true;
            }

            if (IsVehicleLikeCollider(support))
            {
                return true;
            }

            if (IsGroundLikeCollider(support) || !(support is BoxCollider))
            {
                return false;
            }

            Terrain terrain = Terrain.activeTerrain;
            if (terrain == null || terrain.terrainData == null)
            {
                return false;
            }

            Vector3 tPos = terrain.transform.position;
            Vector3 tSize = terrain.terrainData.size;
            if (hitPoint.x < tPos.x || hitPoint.x > tPos.x + tSize.x || hitPoint.z < tPos.z || hitPoint.z > tPos.z + tSize.z)
            {
                return false;
            }

            float terrainY = terrain.SampleHeight(hitPoint) + tPos.y;
            return hitPoint.y - terrainY > ElevatedObstacleRoofMeters;
        }

        private static Collider FindSupportColliderBelow(Vector3 footPos, Transform ignoreRoot, RaycastHit[] rayBuffer, out Vector3 hitPoint)
        {
            hitPoint = footPos;
            if (rayBuffer == null || !IsFinite(footPos))
            {
                return null;
            }

            Vector3 origin = footPos + Vector3.up * 0.45f;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, rayBuffer, 1.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            int bestIdx = -1;
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = rayBuffer[i].collider;
                if (!IsSolidNonCharacter(c, ignoreRoot))
                {
                    continue;
                }

                if (rayBuffer[i].distance < bestDist)
                {
                    bestDist = rayBuffer[i].distance;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                return null;
            }

            hitPoint = rayBuffer[bestIdx].point;
            return rayBuffer[bestIdx].collider;
        }

        public static bool IsNavMeshReachableFromAnchor(Vector3 candidate, Vector3 anchor, NavMeshPath reusablePath)
        {
            if (reusablePath == null || !IsFinite(candidate) || !IsFinite(anchor))
            {
                return false;
            }

            return NavMesh.CalculatePath(anchor, candidate, NavMesh.AllAreas, reusablePath) &&
                   reusablePath.status == NavMeshPathStatus.PathComplete;
        }

        /// <summary>
        /// Finds a free standing position near <paramref name="desired"/>: the candidate itself first, then expanding
        /// rings (1.25m steps, 12 samples) up to <paramref name="maxSearchRadius"/>. With <paramref name="requireNavMesh"/>
        /// every candidate is snapped onto the NavMesh before validation (vehicle-roof and excluded-basin islands are rejected).
        /// </summary>
        public static bool TryFindClearPosition(
            Vector3 desired,
            float maxSearchRadius,
            bool requireNavMesh,
            float probeRadius,
            float probeHeight,
            Transform ignoreRoot,
            Collider[] overlapBuffer,
            RaycastHit[] rayBuffer,
            out Vector3 clearPos)
        {
            return TryFindClearPosition(
                desired,
                maxSearchRadius,
                requireNavMesh,
                probeRadius,
                probeHeight,
                ignoreRoot,
                overlapBuffer,
                rayBuffer,
                out clearPos,
                requirePathFromOrigin: false,
                pathOrigin: desired,
                reusablePath: null,
                maxVerticalDeltaMeters: MaxNavSnapVerticalDeltaMeters);
        }

        public static bool TryFindClearPosition(
            Vector3 desired,
            float maxSearchRadius,
            bool requireNavMesh,
            float probeRadius,
            float probeHeight,
            Transform ignoreRoot,
            Collider[] overlapBuffer,
            RaycastHit[] rayBuffer,
            out Vector3 clearPos,
            bool requirePathFromOrigin,
            Vector3 pathOrigin,
            NavMeshPath reusablePath,
            float maxVerticalDeltaMeters)
        {
            clearPos = desired;
            if (!IsFinite(desired))
            {
                return false;
            }

            float vDelta = Mathf.Clamp(maxVerticalDeltaMeters, 0.35f, 3.0f);
            if (TryAcceptCandidate(desired, requireNavMesh, probeRadius, probeHeight, ignoreRoot, overlapBuffer, rayBuffer, requirePathFromOrigin, pathOrigin, reusablePath, vDelta, out clearPos))
            {
                return true;
            }

            float maxR = Mathf.Clamp(maxSearchRadius, RingStepMeters, 40f);
            int ring = 0;
            for (float r = RingStepMeters; r <= maxR + 0.001f; r += RingStepMeters, ring++)
            {
                float phase = ring * 0.37f;
                for (int s = 0; s < RingSampleCount; s++)
                {
                    float ang = phase + (s * (Mathf.PI * 2f / RingSampleCount));
                    var candidate = new Vector3(desired.x + (Mathf.Cos(ang) * r), desired.y, desired.z + (Mathf.Sin(ang) * r));
                    if (TryAcceptCandidate(candidate, requireNavMesh, probeRadius, probeHeight, ignoreRoot, overlapBuffer, rayBuffer, requirePathFromOrigin, pathOrigin, reusablePath, vDelta, out clearPos))
                    {
                        return true;
                    }
                }
            }

            clearPos = desired;
            return false;
        }

        /// <summary>
        /// Symmetric shot-path check: casts from the impact point back toward the muzzle. A solid environment collider
        /// hit on the way back means the muzzle sits inside/behind a closed obstacle (raycasts starting inside convex
        /// colliders and backfaces of hollow MeshColliders are invisible to the forward ray), so the bullet must hit
        /// that obstacle instead. Returns the blocker closest to the muzzle.
        /// </summary>
        public static bool TryFindReverseShotBlocker(
            Vector3 muzzle,
            Vector3 impactPoint,
            Transform shooterRoot,
            Collider impactCollider,
            RaycastHit[] rayBuffer,
            out RaycastHit blocker)
        {
            blocker = default;
            if (rayBuffer == null)
            {
                return false;
            }

            Vector3 delta = muzzle - impactPoint;
            float dist = delta.magnitude;
            if (dist <= 0.12f || !IsFinite(delta))
            {
                return false;
            }

            Vector3 dir = delta / dist;
            Vector3 start = impactPoint + (dir * 0.02f);
            int hitCount = Physics.RaycastNonAlloc(start, dir, rayBuffer, dist - 0.08f, ZsePhysicsLayers.BallisticRaycastMask, QueryTriggerInteraction.Ignore);
            float bestDist = -1f;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = rayBuffer[i];
                Collider c = h.collider;
                if (c == null || c.isTrigger || ReferenceEquals(c, impactCollider))
                {
                    continue;
                }

                if (shooterRoot != null && (h.transform == shooterRoot || h.transform.IsChildOf(shooterRoot)))
                {
                    continue;
                }

                if (IsCharacterCollider(c))
                {
                    continue;
                }

                if (h.distance > bestDist)
                {
                    bestDist = h.distance;
                    blocker = h;
                }
            }

            return bestDist >= 0f;
        }

        public static bool IsBlockingObstacleCollider(Collider c, Transform ignoreRoot, float footY)
        {
            if (!IsSolidNonCharacter(c, ignoreRoot))
            {
                return false;
            }

            if (IsExcludedSpawnStructureCollider(c) || IsVehicleLikeCollider(c))
            {
                return true;
            }

            if (IsGroundLikeCollider(c))
            {
                return false;
            }

            return c.bounds.max.y > footY + StepClearanceMeters + 0.02f;
        }

        /// <summary>
        /// Issue #164: Unreachable elevated industrial basins (e.g. Map03 ClarifierBasin_* circular/rectangular tanks
        /// and their cantilevered walkway/coping rings) must never accept enemy spawns.
        /// </summary>
        public static bool IsExcludedSpawnStructureCollider(Collider c)
        {
            if (c == null)
            {
                return false;
            }

            Transform t = c.transform;
            for (int depth = 0; depth < 4 && t != null; depth++)
            {
                if (IsExcludedSpawnStructureName(t.name))
                {
                    return true;
                }

                t = t.parent;
            }

            return false;
        }

        public static bool IsExcludedSpawnStructureName(string n)
        {
            if (string.IsNullOrEmpty(n))
            {
                return false;
            }

            return n.IndexOf("ClarifierBasin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.StartsWith("Clarifier_", StringComparison.OrdinalIgnoreCase) ||
                   n.IndexOf("AerationBasin", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsHierarchyContainerName(string n)
        {
            return string.Equals(n, "StreetsAndVehicles", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(n, "Vehicles", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(n, "SetDressing", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(n, "Environment", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(n, "World", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsVehicleLikeCollider(Collider c)
        {
            if (c == null)
            {
                return false;
            }

            Transform t = c.transform;
            for (int depth = 0; depth < 3 && t != null; depth++)
            {
                // Issue #207: Stop at hierarchy folders (e.g. StreetsAndVehicles) so PavedZone/Roads/Alleys
                // children never inherit IsVehicleLike == true from the container name.
                if (IsHierarchyContainerName(t.name))
                {
                    break;
                }

                if (IsVehicleLikeName(t.name))
                {
                    return true;
                }

                t = t.parent;
            }

            return false;
        }

        public static bool IsVehicleLikeName(string n)
        {
            if (string.IsNullOrEmpty(n) || IsHierarchyContainerName(n))
            {
                return false;
            }

            return n.StartsWith("DrivewayCar_", StringComparison.Ordinal) ||
                   n.StartsWith("CurbParkedCar", StringComparison.Ordinal) ||
                   n.StartsWith("LotVehicle_", StringComparison.Ordinal) ||
                   n.StartsWith("VignetteVeh_", StringComparison.Ordinal) ||
                   n.IndexOf("Prop_Veh", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Vehicle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("Ambulance", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   n.IndexOf("_RTW", StringComparison.Ordinal) >= 0 ||
                   n.IndexOf("Wreck", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsGroundLikeCollider(Collider c)
        {
            if (c == null)
            {
                return false;
            }

            if (c is TerrainCollider)
            {
                return true;
            }

            // Issue #207: Vehicles (and their child colliders) are never walkable ground surfaces.
            if (IsVehicleLikeCollider(c))
            {
                return false;
            }

            if (IsGroundLikeName(c.gameObject.name))
            {
                return true;
            }

            Transform parent = c.transform.parent;
            return parent != null && !IsHierarchyContainerName(parent.name) && IsGroundLikeName(parent.name);
        }

        /// <summary>
        /// Issue #129: Returns the highest walkable ground-like surface (Terrain, PavedZone, Floor_, Asphalt, Sidewalk, etc.)
        /// directly at (footPos.x, footPos.z) within [footPos.y - maxBelowMeters, footPos.y + maxAboveMeters].
        /// Strictly 0-GC using caller-owned <paramref name="rayBuffer"/> and ignores characters, vehicles, props, and ceilings.
        /// </summary>
        public static bool TryFindSupportSurfaceHeight(
            Vector3 footPos,
            Transform ignoreRoot,
            RaycastHit[] rayBuffer,
            out float supportSurfaceY,
            float maxAboveMeters = 1.15f,
            float maxBelowMeters = 0.50f,
            bool allowStairs = true)
        {
            supportSurfaceY = footPos.y;
            if (rayBuffer == null || !IsFinite(footPos))
            {
                return false;
            }

            float above = Mathf.Clamp(maxAboveMeters, 0.2f, 2.0f);
            float below = Mathf.Clamp(maxBelowMeters, 0.1f, 3.0f);
            Vector3 origin = new Vector3(footPos.x, footPos.y + above + 0.25f, footPos.z);
            float rayLen = above + below + 0.35f;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, rayBuffer, rayLen, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            float bestY = float.MinValue;
            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = rayBuffer[i];
                Collider c = h.collider;
                if (c == null || !c.enabled || c.isTrigger)
                {
                    continue;
                }

                if (ignoreRoot != null && (c.transform == ignoreRoot || c.transform.IsChildOf(ignoreRoot)))
                {
                    continue;
                }

                if (IsCharacterCollider(c) || IsVehicleLikeCollider(c))
                {
                    continue;
                }

                if (!(c is TerrainCollider) && !IsGroundLikeCollider(c))
                {
                    continue;
                }

                if (!allowStairs && IsStairOrRampCollider(c))
                {
                    continue;
                }

                if (h.normal.y < 0.72f)
                {
                    continue;
                }

                float hy = h.point.y;
                if (hy > footPos.y + above || hy < footPos.y - below)
                {
                    continue;
                }

                if (hy > bestY)
                {
                    bestY = hy;
                    found = true;
                }
            }

            if (found)
            {
                supportSurfaceY = bestY;
            }

            return found;
        }

        /// <summary>
        /// Issue #129: True when a walkable ground-like slab (e.g. PavedZone concrete) lies above <paramref name="footPos"/>
        /// by at least <paramref name="minSinkMeters"/> (and at most <paramref name="maxSinkMeters"/>), meaning the enemy
        /// is sunk into the slab and must be raised to <paramref name="correctedSurfaceY"/>.
        /// </summary>
        public static bool TryFindSunkenSurfaceCorrection(
            Vector3 footPos,
            Transform ignoreRoot,
            RaycastHit[] rayBuffer,
            out float correctedSurfaceY,
            float minSinkMeters = 0.16f,
            float maxSinkMeters = 1.15f)
        {
            correctedSurfaceY = footPos.y;
            if (TryFindSupportSurfaceHeight(footPos, ignoreRoot, rayBuffer, out float supportY, maxAboveMeters: maxSinkMeters, maxBelowMeters: 0.25f, allowStairs: false) &&
                supportY - footPos.y >= minSinkMeters)
            {
                correctedSurfaceY = supportY;
                return true;
            }

            return false;
        }

        private static bool IsStairOrRampCollider(Collider c)
        {
            Transform cur = c != null ? c.transform : null;
            for (int depth = 0; cur != null && depth < 4; depth++, cur = cur.parent)
            {
                string n = cur.name;
                if (string.IsNullOrEmpty(n) || IsHierarchyContainerName(n))
                {
                    break;
                }

                if (Contains(n, "Stair") || Contains(n, "Ramp") || Contains(n, "Steps") || Contains(n, "Landing"))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsGroundLikeName(string n)
        {
            if (string.IsNullOrEmpty(n) || IsHierarchyContainerName(n) || IsVehicleLikeName(n))
            {
                return false;
            }

            if (Contains(n, "Roadblock") || Contains(n, "RoadSign"))
            {
                return false;
            }

            return Contains(n, "Floor") ||
                   Contains(n, "Ground") ||
                   Contains(n, "Terrain") ||
                   Contains(n, "Roads_Asphalt") ||
                   n.StartsWith("Roads_", StringComparison.OrdinalIgnoreCase) ||
                   Contains(n, "Asphalt") ||
                   Contains(n, "PavedZone") ||
                   Contains(n, "Sidewalk") ||
                   n.StartsWith("Alleys_", StringComparison.OrdinalIgnoreCase) ||
                   n.StartsWith("Terraces_", StringComparison.OrdinalIgnoreCase) ||
                   Contains(n, "Pavers") ||
                   Contains(n, "Cobble") ||
                   Contains(n, "ParkingLot") ||
                   Contains(n, "Plaza") ||
                   Contains(n, "Stair") ||
                   Contains(n, "Ramp") ||
                   Contains(n, "Steps") ||
                   Contains(n, "Landing") ||
                   Contains(n, "Plinth") ||
                   Contains(n, "Porch") ||
                   Contains(n, "Walkway") ||
                   Contains(n, "Driveway") ||
                   Contains(n, "BridgeDeck") ||
                   Contains(n, "Railyard_BallastBed") ||
                   Contains(n, "HelipadDeck") ||
                   Contains(n, "Curb");
        }

        private static bool OverlapsBlockingCapsule(
            Vector3 bottom,
            Vector3 top,
            float radius,
            float footY,
            Transform ignoreRoot,
            Collider[] overlapBuffer)
        {
            return ClassifyBlockingCapsule(bottom, top, radius, footY, ignoreRoot, overlapBuffer) != EnemyObstructionKind.None;
        }

        private static EnemyObstructionKind ClassifyBlockingCapsule(
            Vector3 bottom,
            Vector3 top,
            float radius,
            float footY,
            Transform ignoreRoot,
            Collider[] overlapBuffer)
        {
            EnemyObstructionKind kind = EnemyObstructionKind.None;
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, overlapBuffer, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = overlapBuffer[i];
                if (!IsBlockingObstacleCollider(c, ignoreRoot, footY))
                {
                    continue;
                }

                if (IsExcludedSpawnStructureCollider(c))
                {
                    kind |= EnemyObstructionKind.ExcludedStructure;
                }
                else if (IsVehicleLikeCollider(c))
                {
                    kind |= EnemyObstructionKind.VehicleOverlap;
                }
                else
                {
                    kind |= EnemyObstructionKind.SolidOverlap;
                }
            }

            return kind;
        }

        private static Collider FindFirstSolidCollider(Vector3 from, Vector3 to, Transform ignoreRoot, RaycastHit[] rayBuffer)
        {
            Vector3 delta = to - from;
            float len = delta.magnitude;
            if (len <= 0.05f)
            {
                return null;
            }

            int hitCount = Physics.RaycastNonAlloc(from, delta / len, rayBuffer, len - 0.02f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            Collider best = null;
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = rayBuffer[i].collider;
                if (!IsSolidNonCharacter(c, ignoreRoot))
                {
                    continue;
                }

                if (rayBuffer[i].distance < bestDist)
                {
                    bestDist = rayBuffer[i].distance;
                    best = c;
                }
            }

            return best;
        }

        private static bool TryAcceptCandidate(
            Vector3 candidate,
            bool requireNavMesh,
            float probeRadius,
            float probeHeight,
            Transform ignoreRoot,
            Collider[] overlapBuffer,
            RaycastHit[] rayBuffer,
            bool requirePathFromOrigin,
            Vector3 pathOrigin,
            NavMeshPath reusablePath,
            float maxVerticalDeltaMeters,
            out Vector3 accepted)
        {
            accepted = candidate;
            if (requireNavMesh)
            {
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, NavSnapRadiusMeters, NavMesh.AllAreas))
                {
                    return false;
                }

                if (Mathf.Abs(hit.position.y - candidate.y) > maxVerticalDeltaMeters)
                {
                    return false;
                }

                accepted = hit.position;
                if (requirePathFromOrigin && reusablePath != null &&
                    !IsNavMeshReachableFromAnchor(accepted, pathOrigin, reusablePath))
                {
                    return false;
                }
            }

            return !IsPositionObstructed(accepted, EnemyClearanceMode.SpawnStrict, probeRadius, probeHeight, ignoreRoot, overlapBuffer, rayBuffer);
        }

        private static bool IsSolidNonCharacter(Collider c, Transform ignoreRoot)
        {
            if (c == null || !c.enabled || c.isTrigger || c is TerrainCollider)
            {
                return false;
            }

            if (ignoreRoot != null && (c.transform == ignoreRoot || c.transform.IsChildOf(ignoreRoot)))
            {
                return false;
            }

            return !IsCharacterCollider(c);
        }

        private static bool IsCharacterCollider(Collider c)
        {
            return c is CharacterController ||
                   c.GetComponentInParent<ZombieEnemyController>() != null ||
                   c.GetComponentInParent<RaiderEnemyController>() != null ||
                   c.GetComponentInParent<ThirdPersonCapsuleController>() != null ||
                   c.GetComponentInParent<CoopRemotePlayerAvatar>() != null;
        }

        private static bool Contains(string source, string token)
        {
            return source.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsFinite(Vector3 v)
        {
            return !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
                     float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
        }

        /// <summary>
        /// Issue #207: Shared check matching both per-tile Floor_* colliders and Pipeline v4 CombinedShell_Floor_*
        /// colliders while explicitly skipping group nodes such as Floor_0_F0 (no tile suffix).
        /// </summary>
        public static bool IsFloorTileOrCombinedShellName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            if (name.StartsWith("CombinedShell_Floor_", StringComparison.Ordinal) ||
                name.StartsWith("V6_Floor", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return name.StartsWith("Floor_", StringComparison.Ordinal);
        }

        /// <summary>
        /// Issue #207 / MS2-04: Shared check matching exterior/interior wall colliders in modular, CombinedShell, and POI-V6 layouts.
        /// </summary>
        public static bool IsWallOrCombinedWallName(string name, out bool isExteriorWall)
        {
            isExteriorWall = false;
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            if (name.StartsWith("ExtWall_", StringComparison.Ordinal) ||
                name.StartsWith("CombinedShell_ExtWall_", StringComparison.Ordinal) ||
                name.StartsWith("V6_ExtWall", StringComparison.OrdinalIgnoreCase))
            {
                isExteriorWall = true;
                return true;
            }

            return name.StartsWith("IntWall_", StringComparison.Ordinal) ||
                   name.StartsWith("CombinedShell_IntWall_", StringComparison.Ordinal) ||
                   name.StartsWith("V6_IntWall", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Issue #207: Instantiates an enemy prefab under a caller-owned inactive staging root so Unity never
        /// fires NavMeshAgent.OnEnable() ("Failed to create agent because there is no valid NavMesh") before
        /// the caller finishes configuration and NavMesh validation. Zero static mutable state.
        /// </summary>
        public static GameObject InstantiateWithDisabledNavAgent(
            GameObject prefab,
            Vector3 position,
            Quaternion rotation,
            Transform parent,
            ref Transform inactiveStagingRoot,
            Transform stagingOwner)
        {
            if (prefab == null)
            {
                return null;
            }

            if (inactiveStagingRoot == null)
            {
                var stagingGo = new GameObject("_InactiveEnemySpawnStaging");
                stagingGo.SetActive(false);
                if (stagingOwner != null)
                {
                    stagingGo.transform.SetParent(stagingOwner, false);
                }

                inactiveStagingRoot = stagingGo.transform;
            }

            GameObject inst = UnityEngine.Object.Instantiate(prefab, position, rotation, inactiveStagingRoot);
            inst.SetActive(false);
            NavMeshAgent agent = inst.GetComponent<NavMeshAgent>();
            if (agent != null)
            {
                agent.enabled = false;
            }

            inst.transform.SetParent(parent, worldPositionStays: true);
            inst.transform.SetPositionAndRotation(position, rotation);
            return inst;
        }

        /// <summary>
        /// Issue #207 / #211: Validates NavMesh with a NavMeshQueryFilter matching the agent's exact
        /// agentTypeID and areaMask BEFORE enabling the NavMeshAgent, and disables it again if !isOnNavMesh.
        /// </summary>
        public static bool TryBindNavAgentToNavMesh(
            NavMeshAgent agent,
            Vector3 targetPosition,
            float maxSampleDistance,
            float maxVerticalDeltaMeters,
            Transform ignoreRoot,
            RaycastHit[] rayBuffer,
            bool checkExcludedStructure,
            out Vector3 boundPosition)
        {
            boundPosition = targetPosition;
            if (agent == null || !IsFinite(targetPosition) || maxSampleDistance <= 0f)
            {
                return false;
            }

            agent.enabled = false;
            agent.baseOffset = 0f;
            var filter = new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask != 0 ? agent.areaMask : NavMesh.AllAreas
            };

            if (!NavMesh.SamplePosition(targetPosition, out NavMeshHit hit, maxSampleDistance, filter))
            {
                return false;
            }

            if (maxVerticalDeltaMeters > 0f && Mathf.Abs(hit.position.y - targetPosition.y) > maxVerticalDeltaMeters)
            {
                return false;
            }

            if (checkExcludedStructure && IsStandingOnExcludedStructure(hit.position, ignoreRoot, rayBuffer))
            {
                return false;
            }

            agent.transform.position = hit.position;
            agent.enabled = true;
            if (!agent.isOnNavMesh)
            {
                agent.enabled = false;
                return false;
            }

            boundPosition = hit.position;
            return true;
        }

        /// <summary>
        /// Issue #207: Computes a collider's tight bounds in <paramref name="root"/> local space by transforming
        /// the collider's local box/capsule corners rather than copying its inflated world-space AABB.
        /// </summary>
        public static void ComputeLocalColliderBounds(
            Transform root,
            Collider col,
            out Vector3 localCenter,
            out Vector3 localSize)
        {
            if (root == null || col == null)
            {
                localCenter = Vector3.zero;
                localSize = new Vector3(0.6f, 0.8f, 0.6f);
                return;
            }

            Vector3 rawCenter;
            Vector3 rawExtents;
            if (col is BoxCollider box)
            {
                rawCenter = box.center;
                rawExtents = box.size * 0.5f;
            }
            else if (col is CapsuleCollider cap)
            {
                rawCenter = cap.center;
                float r = cap.radius;
                float h = Mathf.Max(cap.height * 0.5f, r);
                rawExtents = cap.direction == 0 ? new Vector3(h, r, r)
                    : (cap.direction == 2 ? new Vector3(r, r, h) : new Vector3(r, h, r));
            }
            else if (col is SphereCollider sphere)
            {
                rawCenter = sphere.center;
                rawExtents = Vector3.one * sphere.radius;
            }
            else if (col is MeshCollider meshCol && meshCol.sharedMesh != null)
            {
                // Use sharedMesh local bounds directly so rotated child MeshColliders never inflate via world AABB
                // and stay accurate even before Physics.SyncTransforms().
                Bounds mb = meshCol.sharedMesh.bounds;
                rawCenter = mb.center;
                rawExtents = mb.extents;
            }
            else
            {
                Bounds lb = InverseTransformBounds(col.transform, col.bounds);
                rawCenter = lb.center;
                rawExtents = lb.extents;
            }

            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            Transform ct = col.transform;
            for (int c = 0; c < 8; c++)
            {
                var corner = new Vector3(
                    rawCenter.x + ((c & 1) == 0 ? -rawExtents.x : rawExtents.x),
                    rawCenter.y + ((c & 2) == 0 ? -rawExtents.y : rawExtents.y),
                    rawCenter.z + ((c & 4) == 0 ? -rawExtents.z : rawExtents.z));
                Vector3 inRoot = root.InverseTransformPoint(ct.TransformPoint(corner));
                min = Vector3.Min(min, inRoot);
                max = Vector3.Max(max, inRoot);
            }

            localCenter = (min + max) * 0.5f;
            localSize = new Vector3(
                Mathf.Max(0.3f, max.x - min.x),
                Mathf.Max(0.4f, max.y - min.y),
                Mathf.Max(0.3f, max.z - min.z));
        }

        private static Bounds InverseTransformBounds(Transform tf, Bounds worldBounds)
        {
            Vector3 c = worldBounds.center;
            Vector3 e = worldBounds.extents;
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (int i = 0; i < 8; i++)
            {
                var wc = new Vector3(
                    c.x + ((i & 1) == 0 ? -e.x : e.x),
                    c.y + ((i & 2) == 0 ? -e.y : e.y),
                    c.z + ((i & 4) == 0 ? -e.z : e.z));
                Vector3 lc = tf.InverseTransformPoint(wc);
                min = Vector3.Min(min, lc);
                max = Vector3.Max(max, lc);
            }

            return new Bounds((min + max) * 0.5f, max - min);
        }

        /// <summary>
        /// Issue #207: Computes a building's true rectangular half-extents along its own local Right (X) and Forward (Z)
        /// axes so fortifications and Raider guard rings stay strictly outside rectangular/rotated buildings.
        /// </summary>
        public static bool ComputeOrientedHalfExtentsXZ(Transform buildingRoot, out float halfX, out float halfZ, out float areaSqM)
        {
            halfX = 4.5f;
            halfZ = 4.5f;
            areaSqM = 100f;
            if (buildingRoot == null)
            {
                return false;
            }

            Transform structRoot = buildingRoot.Find("Structure");
            if (structRoot == null)
            {
                structRoot = buildingRoot;
            }

            float minX = float.MaxValue;
            float maxX = float.MinValue;
            float minZ = float.MaxValue;
            float maxZ = float.MinValue;
            bool hasAny = false;

            Renderer[] renderers = structRoot.GetComponentsInChildren<Renderer>(includeInactive: false);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || !r.enabled || r is ParticleSystemRenderer)
                {
                    continue;
                }

                Bounds lb = InverseTransformBounds(buildingRoot, r.bounds);
                minX = Mathf.Min(minX, lb.min.x);
                maxX = Mathf.Max(maxX, lb.max.x);
                minZ = Mathf.Min(minZ, lb.min.z);
                maxZ = Mathf.Max(maxZ, lb.max.z);
                hasAny = true;
            }

            if (!hasAny)
            {
                return false;
            }

            Vector3 lossy = buildingRoot.lossyScale;
            halfX = Mathf.Clamp((maxX - minX) * 0.5f * Mathf.Abs(lossy.x), 2.5f, 18.0f);
            halfZ = Mathf.Clamp((maxZ - minZ) * 0.5f * Mathf.Abs(lossy.z), 2.5f, 18.0f);
            areaSqM = Mathf.Clamp((halfX * 2f) * (halfZ * 2f), 36f, 400f);
            return true;
        }
    }
}
