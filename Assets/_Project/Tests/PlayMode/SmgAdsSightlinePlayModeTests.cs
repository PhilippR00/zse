using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Regression tests for GitHub Issue #88 (gun_smg_9mm / WP_Smg9mm ADS sight picture):
    /// 1. WeaponVisualCatalog.Shared and WeaponVisualCatalog.Default() stay in sync with
    ///    calibrated eye-relief (adsPivotZ / adsOpticPivotZ).
    /// 2. WP_Smg9mm_Hero contains centered Anchor_IronSight and Anchor_Optic anchors above the receiver.
    /// 3. Exact non-convex MeshCollider raycasts prove the rear diopter aperture and front hood bore
    ///    are unobstructed along +Z, the front post sits centered just beneath the aiming line,
    ///    and RedDot / 3x / 6x reticle sightlines clear both iron sights cleanly.
    /// 4. Rearmost stock vertex keeps healthy margin in front of the FP camera near-clip plane (0.08m).
    /// </summary>
    [TestFixture]
    public sealed class SmgAdsSightlinePlayModeTests
    {
        private const float MaxFirstPersonNearClipPlane = 0.08f;

        [Test]
        public void Smg9mm_CatalogAndDefault_HaveSyncedCalibratedAdsPivotZ()
        {
            WeaponVisualCatalog.ClearCache();
            WeaponVisualCatalog shared = WeaponVisualCatalog.Shared;
            WeaponVisualCatalog defaults = WeaponVisualCatalog.Default();

            Assert.That(shared.TryGetWeapon("gun_smg_9mm", out WeaponVisualEntry sharedSmg), Is.True,
                "WeaponVisualCatalog.Shared must contain gun_smg_9mm.");
            Assert.That(defaults.TryGetWeapon("gun_smg_9mm", out WeaponVisualEntry defaultSmg), Is.True,
                "WeaponVisualCatalog.Default() must contain gun_smg_9mm.");

            Assert.That(sharedSmg.AdsPivotZ, Is.EqualTo(defaultSmg.AdsPivotZ).Within(0.0001f),
                "Shared and Default gun_smg_9mm AdsPivotZ must stay synchronized.");
            Assert.That(sharedSmg.AdsOpticPivotZ, Is.EqualTo(defaultSmg.AdsOpticPivotZ).Within(0.0001f),
                "Shared and Default gun_smg_9mm AdsOpticPivotZ must stay synchronized.");
            Assert.That(sharedSmg.AdsPivotZ, Is.EqualTo(0.36f).Within(0.0001f),
                "Issue #88: gun_smg_9mm iron ADS pivot Z must provide clean shouldered eye relief.");
            Assert.That(sharedSmg.AdsOpticPivotZ, Is.EqualTo(0.40f).Within(0.0001f),
                "Issue #88: gun_smg_9mm optic ADS pivot Z must provide clean optic framing.");
        }

        [UnityTest]
        public IEnumerator Smg9mm_HeroIronAndOpticSightlines_AreUnobstructedAndClearNearClip()
        {
            WeaponVisualCatalog.ClearCache();
            Assert.That(WeaponVisualCatalog.Shared.TryGetWeapon("gun_smg_9mm", out WeaponVisualEntry smgEntry), Is.True);

            GameObject heroPrefab = Resources.Load<GameObject>(smgEntry.FirstPersonResourcePath);
            Assert.That(heroPrefab, Is.Not.Null,
                $"Could not load prefab at Resources/{smgEntry.FirstPersonResourcePath}.");

            GameObject heroGo = null;
            GameObject modGo = null;
            try
            {
                heroGo = Object.Instantiate(heroPrefab, Vector3.zero, Quaternion.identity);
                yield return null;

                Transform gripR = FindDescendantByName(heroGo.transform, "Anchor_Grip_R");
                Transform ironSight = FindDescendantByName(heroGo.transform, "Anchor_IronSight");
                Transform opticAnchor = FindDescendantByName(heroGo.transform, "Anchor_Optic");

                Assert.That(gripR, Is.Not.Null, "WP_Smg9mm_Hero must expose Anchor_Grip_R.");
                Assert.That(ironSight, Is.Not.Null, "WP_Smg9mm_Hero must expose Anchor_IronSight.");
                Assert.That(opticAnchor, Is.Not.Null, "WP_Smg9mm_Hero must expose Anchor_Optic.");

                Vector3 gripInHero = heroGo.transform.InverseTransformPoint(gripR.position);
                Vector3 ironRelGrip = heroGo.transform.InverseTransformPoint(ironSight.position) - gripInHero;
                Assert.That(Mathf.Abs(ironRelGrip.x), Is.LessThan(0.002f),
                    $"Anchor_IronSight must be centered laterally (x={ironRelGrip.x:F4}).");
                Assert.That(ironRelGrip.y, Is.GreaterThan(0.134f),
                    $"Anchor_IronSight must sit above the top Picatinny rail (y={ironRelGrip.y:F4}).");

                MeshFilter smgMeshFilter = heroGo.GetComponentInChildren<MeshFilter>(includeInactive: false);
                Assert.That(smgMeshFilter, Is.Not.Null, "WP_Smg9mm_Hero must contain a MeshFilter.");
                Assert.That(smgMeshFilter.sharedMesh, Is.Not.Null, "WP_Smg9mm_Hero MeshFilter must reference a mesh.");

                MeshCollider smgCollider = smgMeshFilter.gameObject.AddComponent<MeshCollider>();
                smgCollider.sharedMesh = smgMeshFilter.sharedMesh;
                smgCollider.convex = false;
                Physics.SyncTransforms();

                Vector3 fwd = heroGo.transform.forward;
                float rayStartBack = 0.50f;
                float rayLength = 2.0f;

                // 1. Hollow rear diopter + open front hood aperture must NOT block the iron sightline.
                AssertRayClear(smgCollider, ironSight.position, fwd, rayStartBack, rayLength, "IronSight center");
                AssertRayClear(smgCollider, ironSight.position + (heroGo.transform.up * 0.0040f), fwd, rayStartBack, rayLength, "IronSight +4mm up");
                AssertRayClear(smgCollider, ironSight.position + (heroGo.transform.right * 0.0045f), fwd, rayStartBack, rayLength, "IronSight +4.5mm right");
                AssertRayClear(smgCollider, ironSight.position - (heroGo.transform.right * 0.0045f), fwd, rayStartBack, rayLength, "IronSight -4.5mm left");

                // 2. Front sight post must sit centered immediately below Anchor_IronSight at the front hood.
                AssertRayHits(smgCollider, ironSight.position - (heroGo.transform.up * 0.0015f), fwd, rayStartBack, rayLength,
                    out RaycastHit postHit, "FrontPost aiming blade");
                float postZFromGrip = heroGo.transform.InverseTransformPoint(postHit.point).z - gripInHero.z;
                Assert.That(postZFromGrip, Is.InRange(0.285f, 0.305f),
                    $"Expected front post hit near z=+0.296m from Anchor_Grip_R, got z={postZFromGrip:F4}m.");

                // 3. Solid hollow ring frames must still exist cleanly above the open aperture.
                AssertRayHits(smgCollider, ironSight.position + (heroGo.transform.up * 0.0085f), fwd, rayStartBack, rayLength,
                    out RaycastHit rearRingHit, "Rear diopter ring top rim");
                float rearRingZFromGrip = heroGo.transform.InverseTransformPoint(rearRingHit.point).z - gripInHero.z;
                Assert.That(rearRingZFromGrip, Is.InRange(-0.066f, -0.050f),
                    "Rear diopter ring top rim must sit at rear sight Z.");
                AssertRayHits(smgCollider, ironSight.position + (heroGo.transform.up * 0.0072f), fwd, rayStartBack, rayLength,
                    out RaycastHit frontHoodHit, "Front hood ring top rim");
                float frontHoodZFromGrip = heroGo.transform.InverseTransformPoint(frontHoodHit.point).z - gripInHero.z;
                Assert.That(frontHoodZFromGrip, Is.InRange(0.285f, 0.306f),
                    "Front hood ring top rim must sit at front sight Z.");

                // 4. Optic reticle sightlines (RedDot, Scope3x, Scope6x) must be 100% free of SMG geometry.
                string[] opticPrefabs = { "Weapons/Mods/WP_Mod_RedDot", "Weapons/Mods/WP_Mod_Scope3x", "Weapons/Mods/WP_Mod_Scope6x" };
                for (int i = 0; i < opticPrefabs.Length; i++)
                {
                    GameObject modPrefab = Resources.Load<GameObject>(opticPrefabs[i]);
                    Assert.That(modPrefab, Is.Not.Null, $"Could not load optic prefab at Resources/{opticPrefabs[i]}.");

                    modGo = Object.Instantiate(modPrefab, opticAnchor.position, opticAnchor.rotation, opticAnchor);
                    Transform reticle = FindDescendantByName(modGo.transform, "Anchor_Reticle");
                    Assert.That(reticle, Is.Not.Null, $"{opticPrefabs[i]} must expose Anchor_Reticle.");

                    AssertRayClear(smgCollider, reticle.position, fwd, rayStartBack, rayLength, $"{opticPrefabs[i]} Anchor_Reticle");

                    Object.DestroyImmediate(modGo);
                    modGo = null;
                }

                // 5. Rearmost mesh bound corner must stay well past the FP camera near-clip plane in both ADS modes
                //    (uses sharedMesh.bounds so WP_Smg9mm.fbx keeps Read/Write disabled for VRAM efficiency).
                Bounds meshBounds = smgMeshFilter.sharedMesh.bounds;
                Vector3 bMin = meshBounds.min;
                Vector3 bMax = meshBounds.max;
                float minHeroLocalZ = float.PositiveInfinity;
                for (int ix = 0; ix < 2; ix++)
                {
                    for (int iy = 0; iy < 2; iy++)
                    {
                        for (int iz = 0; iz < 2; iz++)
                        {
                            Vector3 corner = new Vector3(
                                ix == 0 ? bMin.x : bMax.x,
                                iy == 0 ? bMin.y : bMax.y,
                                iz == 0 ? bMin.z : bMax.z);
                            Vector3 worldPt = smgMeshFilter.transform.TransformPoint(corner);
                            float localZ = heroGo.transform.InverseTransformPoint(worldPt).z;
                            if (localZ < minHeroLocalZ)
                            {
                                minHeroLocalZ = localZ;
                            }
                        }
                    }
                }

                float ironRearCamZ = smgEntry.AdsPivotZ + minHeroLocalZ;
                float opticRearCamZ = smgEntry.AdsOpticPivotZ + minHeroLocalZ;
                Assert.That(ironRearCamZ, Is.GreaterThan(MaxFirstPersonNearClipPlane + 0.005f),
                    $"Issue #88: Iron ADS rearmost bound camZ={ironRearCamZ:F4}m must clear near clip ({MaxFirstPersonNearClipPlane:F2}m).");
                Assert.That(opticRearCamZ, Is.GreaterThan(MaxFirstPersonNearClipPlane + 0.03f),
                    $"Issue #88: Optic ADS rearmost bound camZ={opticRearCamZ:F4}m must clear near clip ({MaxFirstPersonNearClipPlane:F2}m).");
            }
            finally
            {
                if (modGo != null)
                {
                    Object.DestroyImmediate(modGo);
                }

                if (heroGo != null)
                {
                    Object.DestroyImmediate(heroGo);
                }
            }
        }

        private static void AssertRayClear(MeshCollider collider, Vector3 targetPoint, Vector3 forward, float backOffset, float length, string label)
        {
            var ray = new Ray(targetPoint - (forward * backOffset), forward);
            bool hit = collider.Raycast(ray, out RaycastHit hitInfo, length);
            Assert.That(hit, Is.False,
                $"{label} sightline was blocked by WP_Smg9mm geometry at world={hitInfo.point}.");
        }

        private static void AssertRayHits(MeshCollider collider, Vector3 targetPoint, Vector3 forward, float backOffset, float length, out RaycastHit hitInfo, string label)
        {
            var ray = new Ray(targetPoint - (forward * backOffset), forward);
            bool hit = collider.Raycast(ray, out hitInfo, length);
            Assert.That(hit, Is.True,
                $"Expected {label} ray along +{forward} to hit WP_Smg9mm geometry.");
        }

        private static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName))
            {
                return null;
            }

            if (root.name == targetName)
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDescendantByName(root.GetChild(i), targetName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
