using System;
using System.Text;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Zero-GC value-struct payload describing a resolved 3D combat impact (firearm or melee)
    /// against an enemy target or world environment geometry.
    /// </summary>
    public struct CombatImpactEvent
    {
        public Vector3 HitPoint;
        public Vector3 HitNormal;
        public Vector3 AttackDirection;
        public CombatSurfaceType SurfaceType;
        public CombatHitZone HitZone;
        public string WeaponId;
        public WeaponAttachmentFlags Attachments;
        public int PelletCount;
        public bool IsMelee;
        public bool IsBlade;
        public bool IsKill;
        public bool IsLocalPlayerAttacker;
        public bool IsEnvironmentHit;
    }

    /// <summary>
    /// Zero-GC value-struct payload describing a firearm muzzle discharge event
    /// shared across first-person weapons, co-op remote avatars, and raiders.
    /// </summary>
    public struct CombatMuzzleFireEvent
    {
        public Vector3 MuzzlePosition;
        public Vector3 MuzzleForward;
        public Vector3 MuzzleRight;
        public Vector3 MuzzleUp;
        public string WeaponId;
        public WeaponAttachmentFlags Attachments;
        public int PelletCount;
        public bool IsFirstPerson;
        public float BarrelHeat01;
    }

    /// <summary>
    /// Stateless Unity-side surface classifier that inspects collider/renderer metadata
    /// without instantiating materials and delegates deterministic rules to Core.Simulation.
    /// </summary>
    public static class CombatSurfaceClassifier
    {
        public static CombatSurfaceType Classify(Collider hitCollider, Vector3 hitPoint)
        {
            _ = hitPoint;
            if (hitCollider == null)
            {
                return CombatSurfaceType.ConcreteAsphalt;
            }

            bool isTerrain = hitCollider is TerrainCollider;
            string objectName = hitCollider.gameObject != null ? hitCollider.gameObject.name : string.Empty;
            string tagName = hitCollider.CompareTag("Untagged") ? string.Empty : hitCollider.tag;

            if (isTerrain)
            {
                return CombatImpactRules.ClassifySurfaceFromNames(string.Empty, objectName, tagName, isTerrain: true);
            }

            Renderer renderer = hitCollider.GetComponent<Renderer>();
            if (renderer == null)
            {
                renderer = hitCollider.GetComponentInChildren<Renderer>();
            }

            if (renderer == null && hitCollider.transform.parent != null)
            {
                renderer = hitCollider.transform.parent.GetComponent<Renderer>();
            }

            string materialName = BuildMaterialNameHint(renderer);
            CombatSurfaceType direct = CombatImpactRules.ClassifySurfaceFromNames(materialName, objectName, tagName, isTerrain: false);
            if (direct != CombatSurfaceType.ConcreteAsphalt)
            {
                return direct;
            }

            if (EnemySpawnClearance.IsVehicleLikeName(objectName))
            {
                return CombatSurfaceType.Metal;
            }

            if (HasExplicitConcreteHint(materialName) || HasExplicitConcreteHint(objectName))
            {
                return CombatSurfaceType.ConcreteAsphalt;
            }

            // Child MeshColliders (e.g. Prop_Veh_SUV_V3/Body, CurbParkedCar_12/SUV_Mesh, Prop_JerseyBarrier/Model)
            // may carry generic submesh names or trim materials; inspect up to 2 non-container parents.
            Transform parent = hitCollider.transform.parent;
            for (int depth = 0; depth < 2 && parent != null; depth++, parent = parent.parent)
            {
                string parentName = parent.name;
                if (IsContainerNodeName(parentName))
                {
                    break;
                }

                if (EnemySpawnClearance.IsVehicleLikeName(parentName))
                {
                    return CombatSurfaceType.Metal;
                }

                CombatSurfaceType fromParent = CombatImpactRules.ClassifySurfaceFromNames(string.Empty, parentName, string.Empty, isTerrain: false);
                if (fromParent != CombatSurfaceType.ConcreteAsphalt)
                {
                    return fromParent;
                }

                if (HasExplicitConcreteHint(parentName))
                {
                    return CombatSurfaceType.ConcreteAsphalt;
                }
            }

            return CombatSurfaceType.ConcreteAsphalt;
        }

        private static string BuildMaterialNameHint(Renderer renderer)
        {
            if (renderer == null)
            {
                return string.Empty;
            }

            MeshFilter mf = renderer.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.subMeshCount <= 1)
            {
                Material single = renderer.sharedMaterial;
                return single != null ? single.name : string.Empty;
            }

            Material[] sharedMats = renderer.sharedMaterials;
            if (sharedMats == null || sharedMats.Length == 0)
            {
                return string.Empty;
            }

            if (sharedMats.Length == 1)
            {
                Material only = sharedMats[0];
                return only != null ? only.name : string.Empty;
            }

            string first = null;
            StringBuilder sb = null;
            for (int i = 0; i < sharedMats.Length; i++)
            {
                Material m = sharedMats[i];
                if (m == null)
                {
                    continue;
                }

                string mName = m.name;
                if (string.IsNullOrEmpty(mName))
                {
                    continue;
                }

                if (first == null)
                {
                    first = mName;
                }
                else
                {
                    if (sb == null)
                    {
                        sb = new StringBuilder(first.Length + mName.Length + 16);
                        sb.Append(first);
                    }

                    sb.Append(' ');
                    sb.Append(mName);
                }
            }

            return sb != null ? sb.ToString() : (first ?? string.Empty);
        }

        private static bool IsContainerNodeName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return true;
            }

            return string.Equals(name, "StreetsAndVehicles", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Vehicles", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "SetDressing", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Environment", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "World", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Buildings", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Props", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "StaticProps", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Loot", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "InteriorClutter", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Foliage", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Trees", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasExplicitConcreteHint(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            return ContainsIgnoreCase(name, "concrete") ||
                   ContainsIgnoreCase(name, "asphalt") ||
                   ContainsIgnoreCase(name, "plaster") ||
                   ContainsIgnoreCase(name, "brick") ||
                   ContainsIgnoreCase(name, "clinker") ||
                   ContainsIgnoreCase(name, "stone") ||
                   ContainsIgnoreCase(name, "sidewalk") ||
                   ContainsIgnoreCase(name, "jersey") ||
                   ContainsIgnoreCase(name, "sandbag") ||
                   ContainsIgnoreCase(name, "building") ||
                   ContainsIgnoreCase(name, "floor") ||
                   HasWordToken(name, "road") ||
                   HasWordToken(name, "wall") ||
                   HasWordToken(name, "roof") ||
                   HasWordToken(name, "tile") ||
                   HasWordToken(name, "curb");
        }

        private static bool ContainsIgnoreCase(string text, string token)
        {
            return text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasWordToken(string text, string token)
        {
            int searchStart = 0;
            while (searchStart <= text.Length - token.Length)
            {
                int idx = text.IndexOf(token, searchStart, StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                {
                    return false;
                }

                bool startOk = idx <= 0 || !char.IsLetter(text[idx - 1]) || (char.IsLower(text[idx - 1]) && char.IsUpper(text[idx]));
                int end = idx + token.Length;
                bool endOk = end >= text.Length || !char.IsLetter(text[end]) || (char.IsLower(text[end - 1]) && char.IsUpper(text[end]));
                if (startOk && endOk)
                {
                    return true;
                }

                searchStart = idx + 1;
            }

            return false;
        }
    }

    /// <summary>
    /// Stateless Unity-side hit-zone resolver shared by Host and Co-op Client combat paths.
    /// Zero inflated aim-assist scales, zero horizontal cylinder bleed, and strict dedicated HeadHitbox preference.
    /// </summary>
    public static class CombatHitZoneResolver
    {
        public static bool TryGetDedicatedHeadCollider(IDamageableTarget target, out Collider headCollider)
        {
            if (target is ZombieEnemyController zombie && zombie.HasDedicatedHeadCollider)
            {
                headCollider = zombie.HeadCollider;
                return true;
            }

            if (target is RaiderEnemyController raider && raider.HasDedicatedHeadCollider)
            {
                headCollider = raider.HeadCollider;
                return true;
            }

            headCollider = null;
            return false;
        }

        /// <summary>
        /// If a ray enters an enemy's upper body capsule before hitting that exact same enemy's tight
        /// dedicated HeadHitbox sphere (with no solid world obstacle in between), prefer the head hit.
        /// </summary>
        public static bool TryPreferDedicatedHeadHit(
            RaycastHit[] hitBuffer,
            int hitCount,
            float bestWorldObstacleDist,
            ref RaycastHit closestHit,
            ref float bestDist)
        {
            if (hitBuffer == null || hitCount <= 0 || closestHit.collider == null)
            {
                return false;
            }

            IDamageableTarget closestTarget = closestHit.collider.GetComponentInParent<IDamageableTarget>();
            if (closestTarget == null ||
                !closestTarget.IsAlive ||
                !TryGetDedicatedHeadCollider(closestTarget, out Collider dedicatedHeadCol) ||
                ReferenceEquals(closestHit.collider, dedicatedHeadCol))
            {
                return false;
            }

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = hitBuffer[i];
                if (ReferenceEquals(candidate.collider, dedicatedHeadCol) &&
                    candidate.distance < bestWorldObstacleDist)
                {
                    bestDist = candidate.distance;
                    closestHit = candidate;
                    return true;
                }
            }

            return false;
        }

        public static CombatHitZone ClassifyTargetHit(
            IDamageableTarget target,
            Collider hitCollider,
            Vector3 hitPoint,
            Vector3 attackOrigin,
            Vector3 attackDirection,
            bool isMelee = false)
        {
            _ = isMelee;
            if (target == null)
            {
                return CombatHitZone.Body;
            }

            if (TryGetDedicatedHeadCollider(target, out Collider dedicatedHead))
            {
                if (hitCollider != null)
                {
                    return ReferenceEquals(hitCollider, dedicatedHead)
                        ? CombatHitZone.Head
                        : CombatHitZone.Body;
                }

                return CombatImpactRules.ClassifyHitZone3D(
                    new SimVector3(hitPoint.x, hitPoint.y, hitPoint.z),
                    new SimVector3(target.HeadWorldPosition.x, target.HeadWorldPosition.y, target.HeadWorldPosition.z),
                    target.HeadHitRadiusMeters);
            }

            return CombatImpactRules.ClassifyHitZoneWithRayFallback(
                new SimVector3(hitPoint.x, hitPoint.y, hitPoint.z),
                target.WorldPosition.y,
                new SimVector3(target.HeadWorldPosition.x, target.HeadWorldPosition.y, target.HeadWorldPosition.z),
                target.HeadHitRadiusMeters,
                new SimVector3(attackOrigin.x, attackOrigin.y, attackOrigin.z),
                new SimVector3(attackDirection.x, attackDirection.y, attackDirection.z));
        }

        public static CombatHitZone ClassifyTargetHit(
            IDamageableTarget target,
            Vector3 hitPoint,
            Vector3 attackOrigin,
            Vector3 attackDirection,
            bool isMelee)
        {
            return ClassifyTargetHit(target, hitCollider: null, hitPoint, attackOrigin, attackDirection, isMelee);
        }
    }
}
