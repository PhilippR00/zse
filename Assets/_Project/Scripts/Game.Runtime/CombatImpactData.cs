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

            string materialName = string.Empty;
            Renderer renderer = hitCollider.GetComponent<Renderer>();
            if (renderer != null && renderer.sharedMaterial != null)
            {
                materialName = renderer.sharedMaterial.name;
            }

            return CombatImpactRules.ClassifySurfaceFromNames(materialName, objectName, tagName, isTerrain: false);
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
