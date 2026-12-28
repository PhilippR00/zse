using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// PlayMode regression suite for Issue #183:
    /// Verifies that every firearm supporting magazine mods owns unique ExtendedMagazine / QuickMag
    /// visual assets, Mag_Standard hides cleanly when a magazine mod is mounted, and every compatible
    /// mod socket seats within realistic sharedMesh.bounds tolerances (NEVER reads sharedMesh.vertices,
    /// keeping isReadable: 0 VRAM guardrails intact).
    /// </summary>
    [TestFixture]
    public sealed class WeaponModAttachmentAuditTests
    {
        [Test]
        public void EveryFirearmWithMagazineMods_HasUniqueWeaponSpecificMagAssets()
        {
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            WeaponVisualCatalog visualCatalog = WeaponVisualCatalog.Shared;
            Assert.That(visualCatalog, Is.Not.Null);

            var seenExtPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenQuickPrefabs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int checkedFirearms = 0;

            for (int i = 0; i < weaponCatalog.Weapons.Count; i++)
            {
                WeaponDefinition w = weaponCatalog.Weapons[i];
                if (w.Slot != ActiveWeaponSlot.Firearm) continue;
                checkedFirearms++;

                if (w.SupportsAttachment(WeaponAttachmentFlags.ExtendedMagazine))
                {
                    Assert.That(
                        visualCatalog.HasWeaponSpecificAttachment(w.WeaponId, WeaponAttachmentFlags.ExtendedMagazine),
                        Is.True,
                        $"{w.WeaponId} must define a unique weapon-specific ExtendedMagazine override.");

                    string prefabName = visualCatalog.GetAttachmentPrefabName(w.WeaponId, WeaponAttachmentFlags.ExtendedMagazine);
                    string resPath = visualCatalog.GetAttachmentResourcePath(w.WeaponId, WeaponAttachmentFlags.ExtendedMagazine);
                    Assert.That(prefabName, Is.Not.EqualTo("WP_Mod_ExtMag"),
                        $"{w.WeaponId} must not reuse the generic WP_Mod_ExtMag fallback.");
                    Assert.That(seenExtPrefabs.Add(prefabName), Is.True,
                        $"Duplicate ExtendedMagazine prefab '{prefabName}' reused across multiple firearms.");
                    Assert.That(resPath, Does.StartWith("Weapons/Mods/"));
                }

                if (w.SupportsAttachment(WeaponAttachmentFlags.QuickMag))
                {
                    Assert.That(
                        visualCatalog.HasWeaponSpecificAttachment(w.WeaponId, WeaponAttachmentFlags.QuickMag),
                        Is.True,
                        $"{w.WeaponId} must define a unique weapon-specific QuickMag override.");

                    string prefabName = visualCatalog.GetAttachmentPrefabName(w.WeaponId, WeaponAttachmentFlags.QuickMag);
                    string resPath = visualCatalog.GetAttachmentResourcePath(w.WeaponId, WeaponAttachmentFlags.QuickMag);
                    Assert.That(prefabName, Is.Not.EqualTo("WP_Mod_QuickMag"),
                        $"{w.WeaponId} must not reuse the generic WP_Mod_QuickMag fallback.");
                    Assert.That(seenQuickPrefabs.Add(prefabName), Is.True,
                        $"Duplicate QuickMag prefab '{prefabName}' reused across multiple firearms.");
                    Assert.That(resPath, Does.StartWith("Weapons/Mods/"));
                }
            }

            Assert.That(checkedFirearms, Is.GreaterThanOrEqualTo(6), "Expected all 6 firearms to be audited.");
            Assert.That(seenExtPrefabs.Count, Is.EqualTo(6), "All 6 firearms support ExtendedMagazine.");
            Assert.That(seenQuickPrefabs.Count, Is.EqualTo(5), "5 firearms support QuickMag (shotgun uses tube ext only).");
        }

        [Test]
        public void StandardMagazineHiding_MatchesWeaponArchitecture()
        {
            WeaponVisualCatalog visualCatalog = WeaponVisualCatalog.Shared;

            string[] separableMagWeapons =
            {
                "gun_smg_9mm",
                "gun_shotgun_12g",
                "gun_carbine_556",
                "gun_dmr_sks",
                "gun_sniper_308"
            };

            for (int i = 0; i < separableMagWeapons.Length; i++)
            {
                string wid = separableMagWeapons[i];
                Assert.That(visualCatalog.ShouldHideStandardMagazine(wid, WeaponAttachmentFlags.None), Is.False,
                    $"{wid} must show Mag_Standard when no mag mod is mounted.");
                Assert.That(visualCatalog.ShouldHideStandardMagazine(wid, WeaponAttachmentFlags.ExtendedMagazine), Is.True,
                    $"{wid} must hide Mag_Standard when ExtendedMagazine is mounted.");
                if (!string.Equals(wid, "gun_shotgun_12g", StringComparison.Ordinal))
                {
                    Assert.That(visualCatalog.ShouldHideStandardMagazine(wid, WeaponAttachmentFlags.QuickMag), Is.True,
                        $"{wid} must hide Mag_Standard when QuickMag is mounted.");
                }
            }

            // Pistol uses integrated grip frame geometry; ext/quick mags attach cleanly below the grip bottom rim.
            Assert.That(visualCatalog.ShouldHideStandardMagazine("gun_pistol_9mm", WeaponAttachmentFlags.ExtendedMagazine), Is.False);
            Assert.That(visualCatalog.ShouldHideStandardMagazine("gun_pistol_9mm", WeaponAttachmentFlags.QuickMag), Is.False);
        }

        [Test]
        public void AllFirearms_MountCompatibleModsWithinBoundsAndSwapStandardMagazine()
        {
            WeaponCatalogConfig weaponCatalog = WeaponCatalogConfig.Default();
            WeaponVisualCatalog visualCatalog = WeaponVisualCatalog.Shared;
            WeaponAttachmentFlags[] singleFlags = WeaponCatalogConfig.GetSingleFlags();

            for (int i = 0; i < weaponCatalog.Weapons.Count; i++)
            {
                WeaponDefinition w = weaponCatalog.Weapons[i];
                if (w.Slot != ActiveWeaponSlot.Firearm) continue;

                string weaponPath = visualCatalog.GetWorldResourcePath(w.WeaponId);
                GameObject weaponPrefab = Resources.Load<GameObject>(weaponPath);
                Assert.That(weaponPrefab, Is.Not.Null, $"Missing world prefab at Resources/{weaponPath}");

                GameObject weaponInst = UnityEngine.Object.Instantiate(weaponPrefab);
                try
                {
                    weaponInst.transform.position = Vector3.zero;
                    weaponInst.transform.rotation = Quaternion.identity;
                    weaponInst.transform.localScale = Vector3.one;

                    Bounds weaponBounds = ComputeCombinedMeshBounds(weaponInst);
                    Assert.That(weaponBounds.size.magnitude, Is.GreaterThan(0.10f),
                        $"{w.WeaponId} bounds unexpectedly small: {weaponBounds.size}");

                    // Separable-mag firearms must expose Mag_Standard child
                    bool expectsMagStd = !string.Equals(w.WeaponId, "gun_pistol_9mm", StringComparison.Ordinal);
                    Transform magStd = FindDescendantIgnoreCase(weaponInst.transform, "Mag_Standard");
                    if (expectsMagStd)
                    {
                        Assert.That(magStd, Is.Not.Null, $"{w.WeaponId} prefab must contain separable Mag_Standard child.");
                        visualCatalog.SyncStandardMagazineVisibility(weaponInst.transform, w.WeaponId, WeaponAttachmentFlags.ExtendedMagazine);
                        Assert.That(magStd.gameObject.activeSelf, Is.False,
                            $"{w.WeaponId} Mag_Standard must hide when ExtendedMagazine is mounted.");
                        visualCatalog.SyncStandardMagazineVisibility(weaponInst.transform, w.WeaponId, WeaponAttachmentFlags.None);
                        Assert.That(magStd.gameObject.activeSelf, Is.True,
                            $"{w.WeaponId} Mag_Standard must reappear when magazine mod is removed.");
                    }

                    // Verify every supported mod loads, finds its anchor, and sits within realistic bounds
                    for (int f = 0; f < singleFlags.Length; f++)
                    {
                        WeaponAttachmentFlags flag = singleFlags[f];
                        if (!w.SupportsAttachment(flag)) continue;

                        string anchorName = visualCatalog.GetMountAnchorName(flag);
                        Assert.That(anchorName, Is.Not.Empty, $"Missing mount anchor name for {flag}");

                        Transform anchor = FindDescendantIgnoreCase(weaponInst.transform, anchorName);
                        Assert.That(anchor, Is.Not.Null, $"{w.WeaponId} missing required mount anchor '{anchorName}' for {flag}");

                        // Anchor must be inside or touching weapon bounds (generous 2cm tolerance for muzzle/rail tips)
                        float anchorDist = DistancePointToBounds(anchor.position, weaponBounds);
                        Assert.That(anchorDist, Is.LessThanOrEqualTo(0.025f),
                            $"{w.WeaponId} anchor '{anchorName}' ({anchor.position}) is too far from weapon bounds ({weaponBounds}).");

                        string resPath = visualCatalog.GetAttachmentResourcePath(w.WeaponId, flag);
                        GameObject modPrefab = Resources.Load<GameObject>(resPath);
                        Assert.That(modPrefab, Is.Not.Null, $"Missing mod prefab for {w.WeaponId}/{flag} at Resources/{resPath}");

                        GameObject modInst = visualCatalog.MountAttachmentOnWeapon(weaponInst.transform, w.WeaponId, flag);
                        Assert.That(modInst, Is.Not.Null, $"Failed to mount {flag} onto {w.WeaponId}");
                        try
                        {
                            Bounds modBounds = ComputeCombinedMeshBounds(modInst);
                            Assert.That(modBounds.size.magnitude, Is.GreaterThan(0.015f),
                                $"{w.WeaponId}/{flag} mod bounds unexpectedly tiny: {modBounds.size}");

                            float modGap = DistanceBoundsToBounds(modBounds, weaponBounds);
                            Assert.That(modGap, Is.LessThanOrEqualTo(0.015f),
                                $"{w.WeaponId}/{flag} floats {modGap * 1000f:F1}mm from weapon bounds!");

                            // Optics must define Anchor_Reticle inside/near optic bounds
                            if (flag == WeaponAttachmentFlags.Optic ||
                                flag == WeaponAttachmentFlags.Scope3x ||
                                flag == WeaponAttachmentFlags.Scope6x)
                            {
                                Transform reticle = FindDescendantIgnoreCase(modInst.transform, "Anchor_Reticle");
                                Assert.That(reticle, Is.Not.Null, $"{w.WeaponId}/{flag} missing Anchor_Reticle.");
                                Assert.That(DistancePointToBounds(reticle.position, modBounds), Is.LessThanOrEqualTo(0.025f),
                                    $"{w.WeaponId}/{flag} Anchor_Reticle outside optic bounds.");
                            }

                            // Muzzle attachments must carry forward Anchor_Muzzle beyond weapon muzzle anchor
                            if (flag == WeaponAttachmentFlags.Suppressor ||
                                flag == WeaponAttachmentFlags.MuzzleBrake)
                            {
                                Transform modMuzzle = FindDescendantIgnoreCase(modInst.transform, "Anchor_Muzzle");
                                Assert.That(modMuzzle, Is.Not.Null, $"{w.WeaponId}/{flag} missing forward Anchor_Muzzle.");
                                float forwardDelta = Vector3.Dot(modMuzzle.position - anchor.position, weaponInst.transform.forward);
                                Assert.That(forwardDelta, Is.GreaterThan(0.05f),
                                    $"{w.WeaponId}/{flag} Anchor_Muzzle must extend forward (+Z) past weapon muzzle (got {forwardDelta:F3}m).");
                            }
                        }
                        finally
                        {
                            UnityEngine.Object.DestroyImmediate(modInst);
                        }
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(weaponInst);
                }
            }
        }

        [Test]
        public void AllWeaponAndModSourceFbxs_AndBakedTextures_Exist()
        {
            WeaponVisualCatalog visualCatalog = WeaponVisualCatalog.Shared;
            string modelRoot = Path.Combine(Application.dataPath, "_Project", "Art", "Models", "CharactersAndWeapons");
            string texRoot = Path.Combine(Application.dataPath, "_Project", "Art", "Textures", "Weapons");

            for (int i = 0; i < visualCatalog.Attachments.Count; i++)
            {
                AttachmentVisualEntry att = visualCatalog.Attachments[i];
                IReadOnlyList<WeaponSpecificAttachmentOverride> overrides = att.WeaponOverrides;
                for (int j = 0; j < overrides.Count; j++)
                {
                    string fbxName = overrides[j].SourceFbxName;
                    Assert.That(File.Exists(Path.Combine(modelRoot, fbxName + ".fbx")), Is.True,
                        $"Missing weapon-specific mag FBX: {fbxName}.fbx");
                    Assert.That(File.Exists(Path.Combine(texRoot, $"T_{fbxName}_Albedo.png")), Is.True,
                        $"Missing baked Albedo texture for {fbxName}");
                    Assert.That(File.Exists(Path.Combine(texRoot, $"T_{fbxName}_Normal.png")), Is.True,
                        $"Missing baked Normal texture for {fbxName}");
                    Assert.That(File.Exists(Path.Combine(texRoot, $"T_{fbxName}_MaskMap.png")), Is.True,
                        $"Missing baked MaskMap texture for {fbxName}");
                }
            }
        }

        private static Bounds ComputeCombinedMeshBounds(GameObject root)
        {
            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            bool hasBounds = false;
            Bounds combined = new Bounds();

            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                string nm = mf.gameObject.name;
                if (nm.IndexOf("Glass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                // STRICT VRAM GUARDRAIL: ONLY read sharedMesh.bounds, NEVER sharedMesh.vertices!
                Bounds lb = mf.sharedMesh.bounds;
                Vector3 c = lb.center;
                Vector3 e = lb.extents;
                Matrix4x4 m = mf.transform.localToWorldMatrix;

                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 wp = m.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                            if (!hasBounds)
                            {
                                combined = new Bounds(wp, Vector3.zero);
                                hasBounds = true;
                            }
                            else
                            {
                                combined.Encapsulate(wp);
                            }
                        }
                    }
                }
            }

            return combined;
        }

        private static float DistancePointToBounds(Vector3 point, Bounds b)
        {
            Vector3 closest = b.ClosestPoint(point);
            return Vector3.Distance(point, closest);
        }

        private static float DistanceBoundsToBounds(Bounds a, Bounds b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x));
            float dy = Mathf.Max(0f, Mathf.Max(a.min.y - b.max.y, b.min.y - a.max.y));
            float dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z));
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        private static Transform FindDescendantIgnoreCase(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrWhiteSpace(targetName)) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }

            return null;
        }
    }
}
