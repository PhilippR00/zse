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
    /// Stateless Unity-side hit-zone resolver for firearms and aimed melee strikes.
    /// </summary>
    public static class CombatHitZoneResolver
    {
        private const float FirearmHeadSphereScale = 1.15f;
        private const float MeleeHeadRaySphereScale = 1.35f;

        public static CombatHitZone ClassifyTargetHit(
            IDamageableTarget target,
            Vector3 hitPoint,
            Vector3 attackOrigin,
            Vector3 attackDirection,
            bool isMelee)
        {
            if (target == null)
            {
                return CombatHitZone.Body;
            }

            Vector3 headCenter = target.HeadWorldPosition;
            float headRadius = Mathf.Max(0.05f, target.HeadHitRadiusMeters);
            float rootY = target.WorldPosition.y;

            float sphereRadius = headRadius * FirearmHeadSphereScale;
            if ((hitPoint - headCenter).sqrMagnitude <= sphereRadius * sphereRadius)
            {
                return CombatHitZone.Head;
            }

            if (CombatImpactRules.ClassifyHitZoneByHeight(hitPoint.y, rootY, headCenter.y, headRadius) == CombatHitZone.Head)
            {
                return CombatHitZone.Head;
            }

            if (isMelee)
            {
                if (hitPoint.y >= headCenter.y - headRadius)
                {
                    return CombatHitZone.Head;
                }

                if (attackDirection.sqrMagnitude > 0.0001f)
                {
                    Vector3 dir = attackDirection.normalized;
                    float t = Vector3.Dot(headCenter - attackOrigin, dir);
                    float maxProjectionDist = Mathf.Max(3.6f, Vector3.Distance(attackOrigin, target.WorldPosition) + 1.0f);
                    if (t >= 0f && t <= maxProjectionDist)
                    {
                        Vector3 closestOnRay = attackOrigin + dir * t;
                        float meleeRadius = headRadius * MeleeHeadRaySphereScale;
                        if ((closestOnRay - headCenter).sqrMagnitude <= meleeRadius * meleeRadius)
                        {
                            return CombatHitZone.Head;
                        }
                    }
                }
            }

            return CombatHitZone.Body;
        }
    }
}
