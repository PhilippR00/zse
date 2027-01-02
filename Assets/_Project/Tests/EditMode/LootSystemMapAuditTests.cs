#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Loot-System-Overhaul EditMode audit across all 6 playable maps (Map01..Map06)
    /// and all 25 Prop_Loot_*.prefab Resources assets.
    /// Completely wrapped in #if UNITY_EDITOR so Tests.Headless compiles cleanly without UnityEngine.
    /// Uses reflection for ZSE.Game.Runtime types (ZSE.Tests.EditMode does not reference ZSE.Game.Runtime directly).
    /// </summary>
    public static class LootSystemMapAuditTests
    {
        private const string SharedAtlasMaterialName = "Mat_Prop_Loot_Atlas";
        private const int ExpectedContainerPrefabCount = 25;
        private const int MinCandidateSlotsPerMap = 60;
        private const int MinOutdoorCuratedSlotsPerMap = 4;
        private const int SimulationSeedCount = 20;

        public readonly struct LootMapSpec
        {
            public readonly string ScenePath;
            public readonly string SectorId;
            public readonly bool IsFootSector;

            public LootMapSpec(string scenePath, string sectorId, bool isFootSector)
            {
                ScenePath = scenePath;
                SectorId = sectorId;
                IsFootSector = isFootSector;
            }
        }

        [TestFixture]
        public sealed class LootContainerPrefabsAudit
        {
            [Test]
            public void All25LootContainerPrefabs_ExistWithMeshColliderAndSharedAtlas()
            {
                Type resolverType = Type.GetType("ZSE.Game.Runtime.LootContainerVisualResolver, ZSE.Game.Runtime");
                Assert.That(resolverType, Is.Not.Null, "Missing ZSE.Game.Runtime.LootContainerVisualResolver.");

                PropertyInfo allSpecsProp = resolverType.GetProperty("AllSpecs", BindingFlags.Public | BindingFlags.Static);
                Assert.That(allSpecsProp, Is.Not.Null, "Missing LootContainerVisualResolver.AllSpecs.");

                var specs = (IEnumerable)allSpecsProp.GetValue(null);
                int count = 0;
                var issues = new List<string>();

                foreach (object spec in specs)
                {
                    Type specType = spec.GetType();
                    string prefabPath = (string)specType.GetProperty("PrefabAssetPath").GetValue(spec);
                    string resourcesPath = (string)specType.GetProperty("ResourcesPrefabPath").GetValue(spec);
                    object kindVal = specType.GetProperty("Kind").GetValue(spec);

                    if (!File.Exists(prefabPath))
                    {
                        issues.Add($"{kindVal}: Missing prefab file '{prefabPath}'.");
                        count++;
                        continue;
                    }

                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    if (prefab == null)
                    {
                        issues.Add($"{kindVal}: Failed to load GameObject prefab at '{prefabPath}'.");
                        count++;
                        continue;
                    }

                    MeshFilter mf = prefab.GetComponentInChildren<MeshFilter>(includeInactive: true);
                    if (mf == null || mf.sharedMesh == null)
                    {
                        issues.Add($"{kindVal} ({prefabPath}): Missing MeshFilter or sharedMesh.");
                    }
                    else if (string.Equals(mf.sharedMesh.name, "Cube", StringComparison.Ordinal))
                    {
                        issues.Add($"{kindVal} ({prefabPath}): Uses PrimitiveType.Cube mesh fallback.");
                    }

                    Collider[] cols = prefab.GetComponentsInChildren<Collider>(includeInactive: true);
                    bool hasSolidCollider = false;
                    for (int ci = 0; ci < cols.Length; ci++)
                    {
                        if (cols[ci] != null && !cols[ci].isTrigger)
                        {
                            hasSolidCollider = true;
                            break;
                        }
                    }

                    if (!hasSolidCollider)
                    {
                        issues.Add($"{kindVal} ({prefabPath}): Missing non-trigger Collider.");
                    }

                    MeshRenderer mr = prefab.GetComponentInChildren<MeshRenderer>(includeInactive: true);
                    if (mr == null)
                    {
                        issues.Add($"{kindVal} ({prefabPath}): Missing MeshRenderer.");
                    }
                    else
                    {
                        Material[] mats = mr.sharedMaterials;
                        bool usesSharedAtlas = false;
                        for (int mi = 0; mi < mats.Length; mi++)
                        {
                            if (mats[mi] != null && mats[mi].name.StartsWith(SharedAtlasMaterialName, StringComparison.Ordinal))
                            {
                                usesSharedAtlas = true;
                                break;
                            }
                        }

                        if (!usesSharedAtlas)
                        {
                            issues.Add($"{kindVal} ({prefabPath}): Does not use '{SharedAtlasMaterialName}'.");
                        }
                    }

                    if (FindComponentByTypeName(prefab, "LootContainerInteractable") == null)
                    {
                        issues.Add($"{kindVal} ({prefabPath}): Missing LootContainerInteractable component.");
                    }

                    if (string.IsNullOrWhiteSpace(resourcesPath) || !resourcesPath.StartsWith("Props/Loot/Prop_Loot_", StringComparison.Ordinal))
                    {
                        issues.Add($"{kindVal}: Invalid ResourcesPrefabPath '{resourcesPath}'.");
                    }

                    count++;
                }

                Assert.That(count, Is.EqualTo(ExpectedContainerPrefabCount), "Expected exactly 25 loot container visual specs.");
                Assert.That(issues, Is.Empty, "Loot container prefab audit failures:\n" + string.Join("\n", issues));
            }
        }

        [TestFixture]
        public sealed class Map01_Lindenstrasse : LootSystemMapAuditSuiteBase
        {
            protected override LootMapSpec Spec => new LootMapSpec(
                "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
                "sector_01_lindenstrasse",
                isFootSector: true);
        }

        [TestFixture]
        public sealed class Map02_Altstadt : LootSystemMapAuditSuiteBase
        {
            protected override LootMapSpec Spec => new LootMapSpec(
                "Assets/_Project/Scenes/Map02_Altstadt.unity",
                "sector_02_altstadt",
                isFootSector: true);
        }

        [TestFixture]
        public sealed class Map03_Klaerwerk : LootSystemMapAuditSuiteBase
        {
            protected override LootMapSpec Spec => new LootMapSpec(
                "Assets/_Project/Scenes/Map03_Klaerwerk.unity",
                "sector_03_klaerwerk",
                isFootSector: true);
        }

        [TestFixture]
        public sealed class Map04_Klinik : LootSystemMapAuditSuiteBase
        {
            protected override LootMapSpec Spec => new LootMapSpec(
                "Assets/_Project/Scenes/Map04_Klinik.unity",
                "sector_04_klinik",
                isFootSector: false);
        }

        [TestFixture]
        public sealed class Map05_Bahnhof : LootSystemMapAuditSuiteBase
        {
            protected override LootMapSpec Spec => new LootMapSpec(
                "Assets/_Project/Scenes/Map05_Bahnhof.unity",
                "sector_05_bahnhof",
                isFootSector: false);
        }

        [TestFixture]
        public sealed class Map06_Chemiepark : LootSystemMapAuditSuiteBase
        {
            protected override LootMapSpec Spec => new LootMapSpec(
                "Assets/_Project/Scenes/Map06_Chemiepark.unity",
                "sector_06_chemiepark",
                isFootSector: false);
        }

        public abstract class LootSystemMapAuditSuiteBase
        {
            private Scene _scene;
            private Component _runtimeComp;
            private List<LootCandidateSlotSpec> _candidateSpecs;
            private LootSystemConfig _lootConfig;
            private int _outdoorCuratedCount;
            private bool _spawnOutdoorCrates;
            private int _prefabArrayLength;
            private List<string> _prefabWiringIssues;
            private bool _configJsonWired;

            protected abstract LootMapSpec Spec { get; }

            [OneTimeSetUp]
            public void OneTimeSetUp()
            {
                _scene = EditorSceneManager.OpenScene(Spec.ScenePath, OpenSceneMode.Single);
                Assert.That(_scene.IsValid() && _scene.isLoaded, Is.True, $"Failed to open scene '{Spec.ScenePath}'.");

                GameObject runtimeGo = GameObject.Find("LargeMapWorldRuntime");
                Assert.That(runtimeGo, Is.Not.Null, $"{Spec.ScenePath}: Missing LargeMapWorldRuntime GameObject.");

                _runtimeComp = FindComponentByTypeName(runtimeGo, "LargeMapWorldRuntime");
                Assert.That(_runtimeComp, Is.Not.Null, $"{Spec.ScenePath}: Missing LargeMapWorldRuntime component.");

                _candidateSpecs = new List<LootCandidateSlotSpec>();
                _prefabWiringIssues = new List<string>();
                _outdoorCuratedCount = 0;

                using (var so = new SerializedObject(_runtimeComp))
                {
                    SerializedProperty spawnOutdoorProp = so.FindProperty("_spawnOutdoorCrates");
                    Assert.That(spawnOutdoorProp, Is.Not.Null, $"{Spec.ScenePath}: Missing _spawnOutdoorCrates field.");
                    _spawnOutdoorCrates = spawnOutdoorProp.boolValue;

                    SerializedProperty prefabsProp = so.FindProperty("_lootContainerPrefabs");
                    Assert.That(prefabsProp, Is.Not.Null, $"{Spec.ScenePath}: Missing _lootContainerPrefabs field.");
                    _prefabArrayLength = prefabsProp.arraySize;

                    Type resolverType = Type.GetType("ZSE.Game.Runtime.LootContainerVisualResolver, ZSE.Game.Runtime");
                    MethodInfo getSpecByIndex = resolverType?.GetMethod("GetSpecByIndex", BindingFlags.Public | BindingFlags.Static);

                    for (int i = 0; i < prefabsProp.arraySize; i++)
                    {
                        UnityEngine.Object refObj = prefabsProp.GetArrayElementAtIndex(i).objectReferenceValue;
                        if (refObj == null)
                        {
                            _prefabWiringIssues.Add($"Index {i}: null prefab reference.");
                            continue;
                        }

                        if (getSpecByIndex != null)
                        {
                            object visualSpec = getSpecByIndex.Invoke(null, new object[] { i });
                            string expectedPath = (string)visualSpec.GetType().GetProperty("PrefabAssetPath").GetValue(visualSpec);
                            string actualPath = AssetDatabase.GetAssetPath(refObj);
                            if (!string.Equals(expectedPath, actualPath, StringComparison.OrdinalIgnoreCase))
                            {
                                _prefabWiringIssues.Add($"Index {i}: expected '{expectedPath}', wired '{actualPath}'.");
                            }
                        }
                    }

                    SerializedProperty configJsonProp = so.FindProperty("_lootSystemConfigJson");
                    TextAsset configAsset = configJsonProp != null ? configJsonProp.objectReferenceValue as TextAsset : null;
                    _configJsonWired = configAsset != null && !string.IsNullOrWhiteSpace(configAsset.text);
                    if (_configJsonWired)
                    {
                        bool parsed = LootSystemConfig.TryFromJson(configAsset.text, out LootSystemConfig parsedCfg, out string err);
                        Assert.That(parsed, Is.True, $"{Spec.ScenePath}: Wired _lootSystemConfigJson failed to parse: {err}");
                        _lootConfig = parsedCfg;
                    }
                    else
                    {
                        _lootConfig = LootSystemConfig.Default();
                    }

                    SerializedProperty slotsProp = so.FindProperty("_lootCandidateSlots");
                    Assert.That(slotsProp, Is.Not.Null, $"{Spec.ScenePath}: Missing _lootCandidateSlots field.");
                    for (int i = 0; i < slotsProp.arraySize; i++)
                    {
                        SerializedProperty elem = slotsProp.GetArrayElementAtIndex(i);
                        int slotId = elem.FindPropertyRelative("SlotId").intValue;
                        string buildingId = elem.FindPropertyRelative("BuildingId").stringValue ?? string.Empty;
                        int buildingClassInt = elem.FindPropertyRelative("BuildingClass").intValue;
                        int roomTypeInt = elem.FindPropertyRelative("RoomType").intValue;
                        Vector3 pos = elem.FindPropertyRelative("WorldPosition").vector3Value;
                        float yaw = elem.FindPropertyRelative("YawDegrees").floatValue;
                        float width = elem.FindPropertyRelative("MaxFootprintWidth").floatValue;
                        float depth = elem.FindPropertyRelative("MaxFootprintDepth").floatValue;
                        uint mask = elem.FindPropertyRelative("AllowedVisualKindsMask").uintValue;
                        bool isOutdoor = elem.FindPropertyRelative("IsOutdoorCurated").boolValue;
                        bool allowPrivateSafe = elem.FindPropertyRelative("AllowPrivateSafe").boolValue;
                        string label = elem.FindPropertyRelative("DisplayContextLabel").stringValue ?? string.Empty;

                        if (isOutdoor)
                        {
                            _outdoorCuratedCount++;
                        }

                        if (slotId > 0)
                        {
                            _candidateSpecs.Add(new LootCandidateSlotSpec(
                                slotId,
                                buildingId,
                                (LootBuildingClass)buildingClassInt,
                                (LootRoomType)roomTypeInt,
                                new SimVector3(pos.x, pos.y, pos.z),
                                yaw,
                                width,
                                depth,
                                mask,
                                isOutdoor,
                                label,
                                allowPrivateSafe));
                        }
                    }
                }
            }

            [Test]
            public void LargeMapWorldRuntime_HasOutdoorCratesDisabled_CandidatePool_PrefabsAndConfigWired()
            {
                Assert.That(_spawnOutdoorCrates, Is.False, $"{Spec.ScenePath}: Random outdoor crates must remain disabled (Issue #61).");
                Assert.That(_prefabArrayLength, Is.EqualTo(ExpectedContainerPrefabCount),
                    $"{Spec.ScenePath}: _lootContainerPrefabs must contain exactly 25 prefabs.");
                Assert.That(_prefabWiringIssues, Is.Empty,
                    $"{Spec.ScenePath}: _lootContainerPrefabs wiring errors:\n" + string.Join("\n", _prefabWiringIssues));
                Assert.That(_configJsonWired, Is.True,
                    $"{Spec.ScenePath}: _lootSystemConfigJson must be wired to Assets/_Project/Data/loot_system.json.");
                Assert.That(_candidateSpecs.Count, Is.GreaterThanOrEqualTo(MinCandidateSlotsPerMap),
                    $"{Spec.ScenePath}: Expected >= {MinCandidateSlotsPerMap} CandidateLootSlots, found {_candidateSpecs.Count}.");
                Assert.That(_outdoorCuratedCount, Is.GreaterThanOrEqualTo(MinOutdoorCuratedSlotsPerMap),
                    $"{Spec.ScenePath}: Expected >= {MinOutdoorCuratedSlotsPerMap} curated outdoor slots, found {_outdoorCuratedCount}.");
            }

            [Test]
            public void Scene_ContainsZeroLegacyBakedStaticLootCrates()
            {
                var legacyCrates = new List<string>();
                GameObject[] roots = _scene.GetRootGameObjects();
                for (int ri = 0; ri < roots.Length; ri++)
                {
                    MonoBehaviour[] monos = roots[ri].GetComponentsInChildren<MonoBehaviour>(includeInactive: true);
                    for (int mi = 0; mi < monos.Length; mi++)
                    {
                        MonoBehaviour mb = monos[mi];
                        if (mb == null || !string.Equals(mb.GetType().Name, "LootContainerInteractable", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        if (mb.gameObject.name.StartsWith("Loot_", StringComparison.Ordinal) ||
                            (mb.transform.parent != null && mb.transform.parent.name.Equals("InteriorLoot", StringComparison.OrdinalIgnoreCase)))
                        {
                            legacyCrates.Add(GetHierarchyPath(mb.transform));
                        }
                    }
                }

                Assert.That(legacyCrates, Is.Empty,
                    $"{Spec.ScenePath}: Found {legacyCrates.Count} legacy baked static Loot_* crates:\n" +
                    string.Join("\n", legacyCrates));
            }

            [Test]
            public void CandidateLootSlots_HaveUniqueIds_PositiveFootprints_ValidEnums_AndNoForbiddenResidentialMasks()
            {
                var issues = new List<string>();
                var seenSlotIds = new HashSet<int>();
                Array allKinds = Enum.GetValues(typeof(LootContainerVisualKind));

                using (var so = new SerializedObject(_runtimeComp))
                {
                    SerializedProperty slotsProp = so.FindProperty("_lootCandidateSlots");
                    for (int i = 0; i < slotsProp.arraySize; i++)
                    {
                        SerializedProperty elem = slotsProp.GetArrayElementAtIndex(i);
                        int slotId = elem.FindPropertyRelative("SlotId").intValue;
                        string buildingId = elem.FindPropertyRelative("BuildingId").stringValue ?? string.Empty;
                        int buildingClassInt = elem.FindPropertyRelative("BuildingClass").intValue;
                        int roomTypeInt = elem.FindPropertyRelative("RoomType").intValue;
                        float width = elem.FindPropertyRelative("MaxFootprintWidth").floatValue;
                        float depth = elem.FindPropertyRelative("MaxFootprintDepth").floatValue;
                        uint mask = elem.FindPropertyRelative("AllowedVisualKindsMask").uintValue;

                        if (slotId <= 0)
                        {
                            issues.Add($"Index {i} ({buildingId}): SlotId must be > 0 (got {slotId}).");
                        }
                        else if (!seenSlotIds.Add(slotId))
                        {
                            issues.Add($"Index {i} ({buildingId}): Duplicate SlotId {slotId}.");
                        }

                        if (width <= 0f || depth <= 0f)
                        {
                            issues.Add($"Slot {slotId} ({buildingId}): Footprint must be positive (got {width:F2}x{depth:F2}).");
                        }

                        if (!Enum.IsDefined(typeof(LootBuildingClass), buildingClassInt))
                        {
                            issues.Add($"Slot {slotId} ({buildingId}): Invalid BuildingClass enum value {buildingClassInt}.");
                            continue;
                        }

                        if (!Enum.IsDefined(typeof(LootRoomType), roomTypeInt))
                        {
                            issues.Add($"Slot {slotId} ({buildingId}): Invalid RoomType enum value {roomTypeInt}.");
                        }

                        var buildingClass = (LootBuildingClass)buildingClassInt;
                        if (buildingClass == LootBuildingClass.Residential && mask != 0u)
                        {
                            for (int ki = 0; ki < allKinds.Length; ki++)
                            {
                                var kind = (LootContainerVisualKind)allKinds.GetValue(ki);
                                bool allowedByMask = (mask & LootCandidateSlotSpec.BitFor(kind)) != 0u;
                                if (allowedByMask && LootSystemConfig.IsVisualKindForbiddenInBuildingClass(kind, LootBuildingClass.Residential))
                                {
                                    issues.Add($"Slot {slotId} ({buildingId}): Residential slot mask allows forbidden {kind}.");
                                }
                            }
                        }
                    }
                }

                Assert.That(issues, Is.Empty,
                    $"{Spec.ScenePath}: CandidateLootSlots validation errors:\n" + string.Join("\n", issues));
            }

            [Test]
            public void TwentySeedSimulation_ShowsTrueVariation_AndZeroIllogicalOrTierViolations()
            {
                Assert.That(_candidateSpecs.Count, Is.GreaterThanOrEqualTo(MinCandidateSlotsPerMap));

                var distinctSlotSets = new HashSet<string>(StringComparer.Ordinal);
                var distinctContainerSignatures = new HashSet<string>(StringComparer.Ordinal);
                var violations = new List<string>();

                var footLockedItems = new HashSet<string>(StringComparer.Ordinal)
                {
                    "gun_sniper_308",
                    "gun_dmr_sks",
                    "mod_scope_6x",
                    "ammo_308"
                };

                var rifleAmmoIds = new HashSet<string>(StringComparer.Ordinal)
                {
                    "ammo_556",
                    "ammo_762",
                    "ammo_308",
                    "ammo_12g"
                };

                for (int si = 0; si < SimulationSeedCount; si++)
                {
                    int seed = 1000 + (si * 37);
                    bool isNight = (si % 2) == 1;
                    List<PlannedContainerSpawn> planned = RaidLootContainerPlanner.PlanContainers(
                        seed,
                        Spec.SectorId,
                        isNight,
                        _candidateSpecs,
                        _lootConfig);

                    var slotIds = new List<int>(planned.Count);
                    var containerSigs = new List<string>(planned.Count);

                    for (int pi = 0; pi < planned.Count; pi++)
                    {
                        PlannedContainerSpawn p = planned[pi];
                        slotIds.Add(p.SlotId);
                        containerSigs.Add($"{p.SlotId}:{p.VisualKind}");

                        if (LootSystemConfig.IsVisualKindForbiddenInBuildingClass(p.VisualKind, p.BuildingClass))
                        {
                            violations.Add($"Seed {seed} slot {p.SlotId}: Forbidden container {p.VisualKind} in {p.BuildingClass} ({p.BuildingId}).");
                        }

                        if (p.Items == null)
                        {
                            continue;
                        }

                        for (int ii = 0; ii < p.Items.Count; ii++)
                        {
                            string itemId = p.Items[ii].ItemId ?? string.Empty;
                            if (string.Equals(itemId, "key_raider_outpost", StringComparison.Ordinal))
                            {
                                violations.Add($"Seed {seed} slot {p.SlotId}: Forbidden key_raider_outpost spawned in regular container.");
                            }

                            if (Spec.IsFootSector && footLockedItems.Contains(itemId))
                            {
                                violations.Add($"Seed {seed} slot {p.SlotId}: High-tier foot-sector locked item '{itemId}' spawned in {Spec.SectorId}.");
                            }

                            if (p.BuildingClass == LootBuildingClass.Residential)
                            {
                                bool isPrivateSafe = p.VisualKind == LootContainerVisualKind.Safe;
                                if (string.Equals(itemId, "med_antidote", StringComparison.Ordinal))
                                {
                                    violations.Add($"Seed {seed} slot {p.SlotId}: med_antidote spawned in Residential ({p.BuildingId}).");
                                }
                                else if (itemId.StartsWith("mod_", StringComparison.Ordinal))
                                {
                                    violations.Add($"Seed {seed} slot {p.SlotId}: Weapon mod '{itemId}' spawned in Residential ({p.BuildingId}).");
                                }
                                else if (rifleAmmoIds.Contains(itemId))
                                {
                                    violations.Add($"Seed {seed} slot {p.SlotId}: High-caliber ammo '{itemId}' spawned in Residential ({p.BuildingId}).");
                                }
                                else if (string.Equals(itemId, "ammo_9mm", StringComparison.Ordinal) && !isPrivateSafe)
                                {
                                    violations.Add($"Seed {seed} slot {p.SlotId}: ammo_9mm spawned in non-safe Residential {p.VisualKind} ({p.BuildingId}).");
                                }
                                else if (itemId.StartsWith("gun_", StringComparison.Ordinal))
                                {
                                    if (!isPrivateSafe || !string.Equals(itemId, "gun_pistol_9mm", StringComparison.Ordinal))
                                    {
                                        violations.Add($"Seed {seed} slot {p.SlotId}: Firearm '{itemId}' spawned in Residential {p.VisualKind} ({p.BuildingId}).");
                                    }
                                }
                            }
                            else if (p.BuildingClass == LootBuildingClass.MedicalPoi)
                            {
                                if (itemId.StartsWith("gun_", StringComparison.Ordinal) || itemId.StartsWith("mod_", StringComparison.Ordinal))
                                {
                                    violations.Add($"Seed {seed} slot {p.SlotId}: Weapon/mod '{itemId}' spawned in MedicalPoi ({p.BuildingId}).");
                                }
                            }
                            else if (p.BuildingClass == LootBuildingClass.RetailCivilPoi)
                            {
                                if (itemId.StartsWith("gun_", StringComparison.Ordinal))
                                {
                                    violations.Add($"Seed {seed} slot {p.SlotId}: Firearm '{itemId}' spawned in RetailCivilPoi ({p.BuildingId}).");
                                }
                            }
                        }
                    }

                    slotIds.Sort();
                    containerSigs.Sort(StringComparer.Ordinal);
                    distinctSlotSets.Add(string.Join(",", slotIds));
                    distinctContainerSignatures.Add(string.Join("|", containerSigs));
                }

                Assert.That(distinctSlotSets.Count, Is.GreaterThanOrEqualTo(10),
                    $"{Spec.ScenePath}: Expected >= 10 distinct active slot sets across {SimulationSeedCount} seeds, got {distinctSlotSets.Count}.");
                Assert.That(distinctContainerSignatures.Count, Is.GreaterThanOrEqualTo(10),
                    $"{Spec.ScenePath}: Expected >= 10 distinct container layout signatures across {SimulationSeedCount} seeds.");
                Assert.That(violations, Is.Empty,
                    $"{Spec.ScenePath}: Found {violations.Count} loot rule violation(s):\n" + string.Join("\n", violations));
            }
        }

        private static Component FindComponentByTypeName(GameObject go, string typeName)
        {
            if (go == null)
            {
                return null;
            }

            Component[] comps = go.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] != null && string.Equals(comps[i].GetType().Name, typeName, StringComparison.Ordinal))
                {
                    return comps[i];
                }
            }

            return null;
        }

        private static string GetHierarchyPath(Transform tf)
        {
            if (tf == null)
            {
                return string.Empty;
            }

            var parts = new List<string>();
            Transform curr = tf;
            while (curr != null)
            {
                parts.Add(curr.name);
                curr = curr.parent;
            }

            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
#endif
