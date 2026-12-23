#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// EditMode asset &amp; catalog audit for Raider V2 + Outpost props + all 42 world items:
    /// - 42/42 items in items_and_loadouts.json resolve via ItemVisualCatalog to non-primitive URP Resources prefabs
    /// - Raider_Scout, Raider_Breacher, Raider_Marksman, Raider_Leader (and Raider_Hostile) exist in both
    ///   Prefabs/Enemies/ and Resources/Enemies/ with valid Humanoid avatars, applyRootMotion=false,
    ///   updateWhenOffscreen=true, Anchor_Hand_R, Anchor_Flashlight, 0x Plaster normal, 0 Unity primitives
    /// - All 5 Prop_Raider_* outpost props exist with 0 Unity primitives, URP materials, and 3-part chest hierarchy
    ///   (ChestBase, ChestLid, ChestPadlock, zero LockStatusBeacon).
    /// </summary>
    [TestFixture]
    public sealed class RaiderV2AssetAndCatalogAuditTests
    {
        private const string ItemsJsonPath = "Assets/_Project/Data/items_and_loadouts.json";
        private const string PrefabEnemiesRoot = "Assets/_Project/Prefabs/Enemies";
        private const string ResourcesEnemiesRoot = "Assets/_Project/Resources/Enemies";
        private const string ResourcesPropsRoot = "Assets/_Project/Resources/Props";

        private static readonly string[] PrimitiveMeshNames =
        {
            "Cube", "Sphere", "Capsule", "Cylinder", "Quad", "Plane"
        };

        private static readonly string[] ForbiddenObjectNames =
        {
            "LeaderHelmetShell", "LeaderPauldron_L", "LeaderPauldron_R", "LockStatusBeacon", "DropPouchBody"
        };

        private static readonly string[] RaiderRolePrefabNames =
        {
            "Raider_Scout", "Raider_Breacher", "Raider_Marksman", "Raider_Leader"
        };

        private static readonly string[] OutpostPropPrefabNames =
        {
            "Prop_Raider_LootBag",
            "Prop_Raider_OutpostChest",
            "Prop_Raider_BurnBarrel",
            "Prop_Raider_Banner",
            "Prop_Raider_TripwireCan"
        };

        [Test]
        public void AllCatalogItems_ResolveToNonPrimitiveWorldPrefabs_WithUrpMaterials()
        {
            Assert.That(File.Exists(ItemsJsonPath), Is.True, $"Missing {ItemsJsonPath}");
            ItemsAndLoadoutsConfigData raw = JsonUtility.FromJson<ItemsAndLoadoutsConfigData>(File.ReadAllText(ItemsJsonPath));
            Assert.That(raw, Is.Not.Null, $"Failed to parse {ItemsJsonPath}");
            ItemsAndLoadoutsConfig config = ItemsAndLoadoutsConfig.FromData(raw);
            Assert.That(config.ItemsById.Count, Is.EqualTo(42),
                "Expected 42 catalog items in items_and_loadouts.json.");

            Type catalogType = Type.GetType("ZSE.Game.Runtime.ItemVisualCatalog, ZSE.Game.Runtime");
            Assert.That(catalogType, Is.Not.Null, "Could not locate ZSE.Game.Runtime.ItemVisualCatalog.");

            MethodInfo clearCache = catalogType.GetMethod("ClearCache", BindingFlags.Public | BindingFlags.Static);
            clearCache?.Invoke(null, null);

            PropertyInfo sharedProp = catalogType.GetProperty("Shared", BindingFlags.Public | BindingFlags.Static);
            Assert.That(sharedProp, Is.Not.Null, "Missing ItemVisualCatalog.Shared property.");
            object catalog = sharedProp.GetValue(null);
            Assert.That(catalog, Is.Not.Null, "ItemVisualCatalog.Shared returned null.");

            MethodInfo tryGetPath = catalogType.GetMethod(
                "TryGetWorldResourcePath",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new[]
                {
                    typeof(string),
                    typeof(string).MakeByRefType(),
                    typeof(Vector3).MakeByRefType(),
                    typeof(float).MakeByRefType(),
                    typeof(float).MakeByRefType(),
                    typeof(bool).MakeByRefType()
                },
                null);
            Assert.That(tryGetPath, Is.Not.Null, "Missing ItemVisualCatalog.TryGetWorldResourcePath.");

            var failures = new List<string>();
            foreach (ItemDefinition item in config.ItemsById.Values)
            {
                object[] args = { item.Id, string.Empty, Vector3.zero, 1.0f, 0.0f, false };
                bool resolved = (bool)tryGetPath.Invoke(catalog, args);
                string resPath = args[1] as string;
                if (!resolved || string.IsNullOrWhiteSpace(resPath))
                {
                    failures.Add($"{item.Id}: unresolved world resource path");
                    continue;
                }

                GameObject prefab = Resources.Load<GameObject>(resPath);
                if (prefab == null)
                {
                    failures.Add($"{item.Id}: Resources.Load<GameObject>(\"{resPath}\") returned null");
                    continue;
                }

                MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(includeInactive: true);
                if (filters.Length == 0)
                {
                    failures.Add($"{item.Id} ({resPath}): prefab has zero MeshFilter components");
                    continue;
                }

                for (int i = 0; i < filters.Length; i++)
                {
                    MeshFilter mf = filters[i];
                    if (mf == null || mf.sharedMesh == null)
                    {
                        failures.Add($"{item.Id} ({resPath}): null mesh on '{mf?.name}'");
                        continue;
                    }

                    string meshName = StripInstanceSuffix(mf.sharedMesh.name);
                    if (IsUnityPrimitiveMeshName(meshName))
                    {
                        failures.Add($"{item.Id} ({resPath}): forbidden Unity primitive mesh '{meshName}' on '{mf.name}'");
                    }
                }

                ValidateUrpMaterials($"{item.Id} ({resPath})", prefab, failures, checkZeroPlasterNormal: false);
            }

            Assert.That(failures, Is.Empty, "World item catalog audit failures:\n- " + string.Join("\n- ", failures));
        }

        [Test]
        public void FourRaiderRolePrefabs_AndHostileBackCompat_MeetV2Standards()
        {
            var failures = new List<string>();

            foreach (string prefabName in RaiderRolePrefabNames)
            {
                string srcPath = $"{PrefabEnemiesRoot}/{prefabName}.prefab";
                string resPath = $"{ResourcesEnemiesRoot}/{prefabName}.prefab";

                GameObject srcPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(srcPath);
                GameObject resPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(resPath);
                Assert.That(srcPrefab, Is.Not.Null, $"Missing prefab '{srcPath}'.");
                Assert.That(resPrefab, Is.Not.Null, $"Missing Resources mirror prefab '{resPath}'.");

                AuditRaiderPrefab(srcPath, srcPrefab, expectNativeLeaderHeight: prefabName == "Raider_Leader", failures);
                AuditRaiderPrefab(resPath, resPrefab, expectNativeLeaderHeight: prefabName == "Raider_Leader", failures);
            }

            // Backwards-compatible Raider_Hostile prefab check (Scout + Breacher sub-models)
            string hostileSrc = $"{PrefabEnemiesRoot}/Raider_Hostile.prefab";
            string hostileRes = $"{ResourcesEnemiesRoot}/Raider_Hostile.prefab";
            GameObject hostilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(hostileSrc);
            GameObject hostileResPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(hostileRes);
            Assert.That(hostilePrefab, Is.Not.Null, $"Missing prefab '{hostileSrc}'.");
            Assert.That(hostileResPrefab, Is.Not.Null, $"Missing Resources mirror prefab '{hostileRes}'.");

            foreach (var (label, prefab) in new[] { (hostileSrc, hostilePrefab), (hostileRes, hostileResPrefab) })
            {
                Transform scout = prefab.transform.Find("Visual/Char_Raider_Scout");
                Transform breacher = prefab.transform.Find("Visual/Char_Raider_Breacher");
                if (scout == null) failures.Add($"{label}: missing 'Visual/Char_Raider_Scout'.");
                if (breacher == null) failures.Add($"{label}: missing 'Visual/Char_Raider_Breacher'.");
                if (scout != null) AuditRaiderVisualHierarchy($"{label}/Scout", scout, failures);
                if (breacher != null) AuditRaiderVisualHierarchy($"{label}/Breacher", breacher, failures);
                ValidateNoPrimitivesOrForbiddenNames(label, prefab, failures);
                ValidateUrpMaterials(label, prefab, failures, checkZeroPlasterNormal: true);
            }

            Assert.That(failures, Is.Empty, "Raider V2 prefab audit failures:\n- " + string.Join("\n- ", failures));
        }

        [Test]
        public void FiveOutpostPropPrefabs_MeetHierarchyAndNoPrimitiveStandards()
        {
            var failures = new List<string>();

            foreach (string propName in OutpostPropPrefabNames)
            {
                string resPath = $"{ResourcesPropsRoot}/{propName}.prefab";
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(resPath);
                if (prefab == null)
                {
                    failures.Add($"{resPath}: missing prop prefab.");
                    continue;
                }

                MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(includeInactive: true);
                if (filters.Length == 0)
                {
                    failures.Add($"{resPath}: expected >= 1 MeshFilter.");
                }

                ValidateNoPrimitivesOrForbiddenNames(resPath, prefab, failures);
                ValidateUrpMaterials(resPath, prefab, failures, checkZeroPlasterNormal: true);

                if (propName == "Prop_Raider_OutpostChest")
                {
                    if (FindDescendantIgnoreCase(prefab.transform, "ChestBase") == null)
                    {
                        failures.Add($"{resPath}: missing 'ChestBase' child.");
                    }

                    if (FindDescendantIgnoreCase(prefab.transform, "ChestLid") == null)
                    {
                        failures.Add($"{resPath}: missing 'ChestLid' child.");
                    }

                    if (FindDescendantIgnoreCase(prefab.transform, "ChestPadlock") == null)
                    {
                        failures.Add($"{resPath}: missing 'ChestPadlock' child.");
                    }
                }
            }

            Assert.That(failures, Is.Empty, "Outpost prop prefab audit failures:\n- " + string.Join("\n- ", failures));
        }

        private static void AuditRaiderPrefab(string label, GameObject prefab, bool expectNativeLeaderHeight, List<string> failures)
        {
            AuditRaiderVisualHierarchy(label, prefab.transform, failures);
            ValidateNoPrimitivesOrForbiddenNames(label, prefab, failures);
            ValidateUrpMaterials(label, prefab, failures, checkZeroPlasterNormal: true);

            if (expectNativeLeaderHeight)
            {
                Transform visual = prefab.transform.Find("Visual");
                if (visual != null && Mathf.Abs(visual.localScale.y - 1.0f) > 0.02f)
                {
                    failures.Add($"{label}: Raider_Leader must use native 1.88m scale (Visual.localScale.y == 1.0, got {visual.localScale.y:F3}).");
                }

                float height = ComputeRendererBoundsHeight(prefab);
                if (height < 1.80f)
                {
                    failures.Add($"{label}: Raider_Leader native bounds height {height:F3}m < 1.80m.");
                }
            }
        }

        private static void AuditRaiderVisualHierarchy(string label, Transform root, List<string> failures)
        {
            Animator anim = root.GetComponentInChildren<Animator>(includeInactive: true);
            if (anim == null)
            {
                failures.Add($"{label}: missing Animator.");
            }
            else
            {
                if (anim.avatar == null || !anim.avatar.isValid || !anim.avatar.isHuman)
                {
                    failures.Add($"{label}: Animator Avatar is missing, invalid, or non-Humanoid.");
                }

                if (anim.applyRootMotion)
                {
                    failures.Add($"{label}: Animator.applyRootMotion must be false.");
                }
            }

            SkinnedMeshRenderer[] smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
            if (smrs.Length == 0)
            {
                failures.Add($"{label}: expected >= 1 SkinnedMeshRenderer.");
            }

            for (int i = 0; i < smrs.Length; i++)
            {
                if (smrs[i] != null && !smrs[i].updateWhenOffscreen)
                {
                    failures.Add($"{label}: SkinnedMeshRenderer '{smrs[i].name}' must have updateWhenOffscreen == true.");
                }
            }

            if (FindDescendantIgnoreCase(root, "Anchor_Hand_R") == null)
            {
                failures.Add($"{label}: missing required 'Anchor_Hand_R'.");
            }

            if (FindDescendantIgnoreCase(root, "Anchor_Flashlight") == null)
            {
                failures.Add($"{label}: missing required 'Anchor_Flashlight'.");
            }
        }

        private static void ValidateNoPrimitivesOrForbiddenNames(string label, GameObject root, List<string> failures)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                string n = all[i].name;
                for (int f = 0; f < ForbiddenObjectNames.Length; f++)
                {
                    if (string.Equals(n, ForbiddenObjectNames[f], StringComparison.OrdinalIgnoreCase))
                    {
                        failures.Add($"{label}: forbidden legacy primitive object '{n}'.");
                    }
                }
            }

            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(includeInactive: true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                string meshName = StripInstanceSuffix(mf.sharedMesh.name);
                if (IsUnityPrimitiveMeshName(meshName))
                {
                    failures.Add($"{label}: forbidden Unity primitive mesh '{meshName}' on '{mf.name}'.");
                }
            }
        }

        private static void ValidateUrpMaterials(string label, GameObject root, List<string> failures, bool checkZeroPlasterNormal)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                Material[] mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    failures.Add($"{label}: renderer '{r.name}' has no materials.");
                    continue;
                }

                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null)
                    {
                        failures.Add($"{label}: null material slot {m} on '{r.name}'.");
                        continue;
                    }

                    string shaderName = mat.shader != null ? mat.shader.name : string.Empty;
                    if (string.IsNullOrEmpty(shaderName) ||
                        string.Equals(shaderName, "Hidden/InternalErrorShader", StringComparison.Ordinal) ||
                        string.Equals(shaderName, "Standard", StringComparison.Ordinal))
                    {
                        failures.Add($"{label}: invalid/non-URP shader '{shaderName}' on material '{mat.name}' ('{r.name}').");
                    }

                    if (checkZeroPlasterNormal && mat.HasProperty("_BumpMap"))
                    {
                        Texture bump = mat.GetTexture("_BumpMap");
                        if (bump != null && bump.name.IndexOf("Plaster", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            failures.Add($"{label}: Plaster normal map '{bump.name}' found on material '{mat.name}'.");
                        }
                    }
                }
            }
        }

        private static float ComputeRendererBoundsHeight(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: true);
            bool any = false;
            Bounds combined = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null) continue;
                if (!any)
                {
                    combined = r.bounds;
                    any = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }

            return any ? combined.size.y : 0f;
        }

        private static Transform FindDescendantIgnoreCase(Transform root, string targetName)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }

            return null;
        }

        private static string StripInstanceSuffix(string meshName)
        {
            if (string.IsNullOrEmpty(meshName)) return string.Empty;
            const string suffix = " (Instance)";
            return meshName.EndsWith(suffix, StringComparison.Ordinal)
                ? meshName.Substring(0, meshName.Length - suffix.Length).Trim()
                : meshName.Trim();
        }

        private static bool IsUnityPrimitiveMeshName(string meshName)
        {
            return PrimitiveMeshNames.Contains(meshName, StringComparer.OrdinalIgnoreCase);
        }
    }
}
#endif
