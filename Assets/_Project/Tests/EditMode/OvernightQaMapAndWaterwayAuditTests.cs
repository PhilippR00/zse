#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Permanent EditMode regression audits for Step 3 WorldGen / WorldCompiler fixes:
    /// - R2-01 / Issue #215: Map03_Klaerwerk waterway has chunked Not-Walkable NavMeshModifierVolumes,
    ///   zero walkable NavMesh below waterY across the entire river channel, AND walkable NavMesh on both river bridges.
    /// - MS2-04(Ed): All 6 compiled sectors have HouseFloor loose-loot anchors inside POI-V6 buildings.
    /// </summary>
    [TestFixture]
    public sealed class OvernightQaMapAndWaterwayAuditTests
    {
        private const string Map03ScenePath = "Assets/_Project/Scenes/Map03_Klaerwerk.unity";

        private static readonly string[] AllSectorScenes =
        {
            "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
            "Assets/_Project/Scenes/Map02_Altstadt.unity",
            "Assets/_Project/Scenes/Map03_Klaerwerk.unity",
            "Assets/_Project/Scenes/Map04_Klinik.unity",
            "Assets/_Project/Scenes/Map05_Bahnhof.unity",
            "Assets/_Project/Scenes/Map06_Chemiepark.unity",
        };

        [Test]
        public void R2_01_Issue215_Map03Klaerwerk_WaterwayHasNotWalkableVolumes_ZeroRiverbedNavMesh_AndWalkableBridges()
        {
            Scene scene = EditorSceneManager.OpenScene(Map03ScenePath, OpenSceneMode.Single);
            Assert.That(scene.IsValid(), Is.True);

            GameObject waterGo = GameObject.Find("Waterway_ww_quarantaene_fluss_3D");
            Assert.That(waterGo, Is.Not.Null, "Map03_Klaerwerk must contain Waterway_ww_quarantaene_fluss_3D.");

            MeshRenderer waterMr = waterGo.GetComponent<MeshRenderer>();
            Assert.That(waterMr, Is.Not.Null);
            float waterY = waterMr.bounds.center.y;

            Type nmvType = Type.GetType("Unity.AI.Navigation.NavMeshModifierVolume, Unity.AI.Navigation");
            Assert.That(nmvType, Is.Not.Null, "Could not locate Unity.AI.Navigation.NavMeshModifierVolume.");
            PropertyInfo areaProp = nmvType.GetProperty("area", BindingFlags.Public | BindingFlags.Instance);
            PropertyInfo sizeProp = nmvType.GetProperty("size", BindingFlags.Public | BindingFlags.Instance);
            Assert.That(areaProp, Is.Not.Null);
            Assert.That(sizeProp, Is.Not.Null);

            Component[] navVols = waterGo.GetComponentsInChildren(nmvType, includeInactive: false);
            int notWalkableArea = NavMesh.GetAreaFromName("Not Walkable");
            Assert.That(navVols.Length, Is.GreaterThanOrEqualTo(10),
                "R2-01 / #215: Waterway must have chunked NavMeshModifierVolumes covering the full river channel.");

            for (int i = 0; i < navVols.Length; i++)
            {
                int areaVal = (int)areaProp.GetValue(navVols[i]);
                Vector3 sizeVal = (Vector3)sizeProp.GetValue(navVols[i]);
                Assert.That(areaVal, Is.EqualTo(notWalkableArea),
                    $"Waterway NavMeshModifierVolume '{navVols[i].name}' must use area 'Not Walkable'.");
                Assert.That(sizeVal.y, Is.GreaterThanOrEqualTo(4.0f),
                    $"Waterway NavMeshModifierVolume '{navVols[i].name}' must span deeply from riverbed through water surface.");
            }

            // Probe along the entire river channel using each NavMeshModifierVolume center:
            // there must be ZERO walkable NavMesh points below waterY - 0.15m inside the river!
            int walkableMask = 1 << NavMesh.GetAreaFromName("Walkable");
            var violations = new List<string>();
            for (int i = 0; i < navVols.Length; i++)
            {
                Vector3 center = navVols[i].transform.position;
                Vector3 right = navVols[i].transform.right;
                float[] lateralOffsets = { -10f, -5f, 0f, 5f, 10f };
                for (int li = 0; li < lateralOffsets.Length; li++)
                {
                    Vector3 probe = new Vector3(center.x, waterY - 2.0f, center.z) + right * lateralOffsets[li];
                    if (NavMesh.SamplePosition(probe, out NavMeshHit hit, 2.2f, walkableMask))
                    {
                        float horizontalDist = Vector2.Distance(new Vector2(probe.x, probe.z), new Vector2(hit.position.x, hit.position.z));
                        if (hit.position.y < waterY - 0.15f && horizontalDist < 2.5f)
                        {
                            violations.Add($"Riverbed NavMesh @ ({hit.position.x:F1}, {hit.position.y:F2}, {hit.position.z:F1}) < waterY={waterY:F2}");
                        }
                    }
                }
            }

            Assert.That(violations, Is.Empty,
                "R2-01 / #215: Found walkable NavMesh on submerged Map03 riverbed:\n- " + string.Join("\n- ", violations));

            // Both river bridges must remain 100% walkable across their decks!
            string[] riverBridges = { "Bridge_br_schleusenbruecke", "Bridge_br_nord_rohrsteg" };
            for (int bi = 0; bi < riverBridges.Length; bi++)
            {
                GameObject bridgeGo = GameObject.Find(riverBridges[bi]);
                Assert.That(bridgeGo, Is.Not.Null, $"Missing river bridge '{riverBridges[bi]}' on Map03_Klaerwerk.");
                Vector3 bp = bridgeGo.transform.position;
                bool hasDeckNav = NavMesh.SamplePosition(new Vector3(bp.x, bp.y + 0.25f, bp.z), out NavMeshHit bHit, 2.5f, walkableMask);
                Assert.That(hasDeckNav, Is.True,
                    $"Bridge '{riverBridges[bi]}' center ({bp:F2}) lost walkable NavMesh (volume top clipped bridge deck!).");
                Assert.That(bHit.position.y, Is.GreaterThanOrEqualTo(bp.y - 0.6f),
                    $"Bridge '{riverBridges[bi]}' NavMesh hit ({bHit.position.y:F2}) is below bridge deck ({bp.y:F2}).");
            }
        }

        [Test]
        public void MS2_04_AllSixSectors_HaveHouseFloorLooseLootAnchorsOnPoiV6Buildings()
        {
            var failures = new List<string>();
            for (int si = 0; si < AllSectorScenes.Length; si++)
            {
                string scenePath = AllSectorScenes[si];
                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                Assert.That(scene.IsValid(), Is.True, $"Failed to open {scenePath}");

                MonoBehaviour worldRuntime = null;
                foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
                {
                    if (mb != null && mb.GetType().Name == "LargeMapWorldRuntime")
                    {
                        worldRuntime = mb;
                        break;
                    }
                }

                if (worldRuntime == null)
                {
                    failures.Add($"{scene.name}: missing LargeMapWorldRuntime");
                    continue;
                }

                var so = new UnityEditor.SerializedObject(worldRuntime);
                var anchorsProp = so.FindProperty("_looseItemAnchors");
                if (anchorsProp == null || !anchorsProp.isArray)
                {
                    failures.Add($"{scene.name}: missing _looseItemAnchors serialized array");
                    continue;
                }

                // Map buildingId -> (rootY, isMultiStoryPoiV6) so we verify both F0 AND upper-floor coverage on multi-story POI-V6 buildings!
                var multiStoryRootYByBId = new Dictionary<string, float>(StringComparer.Ordinal);
                foreach (Transform tr in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
                {
                    if (tr == null || !tr.name.StartsWith("Compiled_", StringComparison.Ordinal)) continue;
                    Transform structRoot = tr.Find("Structure");
                    if (structRoot == null) continue;
                    foreach (Transform st in structRoot.GetComponentsInChildren<Transform>(false))
                    {
                        if (st.name.StartsWith("V6_Floor", StringComparison.Ordinal) &&
                            st.name.IndexOf("Skybridge", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            Collider col = st.GetComponent<Collider>();
                            if (col != null && col.bounds.size.y > 2.5f)
                            {
                                string bId = tr.name.Substring("Compiled_".Length);
                                multiStoryRootYByBId[bId] = tr.position.y;
                                break;
                            }
                        }
                    }
                }

                int houseFloorCount = 0;
                int multiStoryGroundFloorCount = 0;
                int multiStoryUpperFloorCount = 0;
                for (int i = 0; i < anchorsProp.arraySize; i++)
                {
                    var elem = anchorsProp.GetArrayElementAtIndex(i);
                    var zk = elem.FindPropertyRelative("ZoneKind");
                    if (zk != null && zk.intValue == 0)
                    {
                        houseFloorCount++;
                        var bIdProp = elem.FindPropertyRelative("BuildingId");
                        var posProp = elem.FindPropertyRelative("Position");
                        if (bIdProp != null && posProp != null &&
                            multiStoryRootYByBId.TryGetValue(bIdProp.stringValue ?? string.Empty, out float rootY))
                        {
                            float relY = posProp.vector3Value.y - rootY;
                            if (Mathf.Abs(relY) <= 0.65f)
                            {
                                multiStoryGroundFloorCount++;
                            }
                            else if (relY >= 2.0f)
                            {
                                multiStoryUpperFloorCount++;
                            }
                        }
                    }
                }

                if (houseFloorCount < 10)
                {
                    failures.Add($"{scene.name}: only {houseFloorCount} HouseFloor loose loot anchors (expected >= 10 across POI-V6 buildings)");
                }

                if (multiStoryRootYByBId.Count > 0)
                {
                    if (multiStoryGroundFloorCount < 1)
                    {
                        failures.Add($"{scene.name}: 0 HouseFloor loose loot anchors on ground floor (F0) of {multiStoryRootYByBId.Count} multi-story POI-V6 buildings (RaycastAll 1-hit-per-collider regression!).");
                    }
                    if (multiStoryUpperFloorCount < 1)
                    {
                        failures.Add($"{scene.name}: 0 HouseFloor loose loot anchors on upper floors (>=F1) of {multiStoryRootYByBId.Count} multi-story POI-V6 buildings.");
                    }
                }
            }

            Assert.That(failures, Is.Empty, "MS2-04(Ed) POI-V6 HouseFloor loose loot audit failures:\n- " + string.Join("\n- ", failures));
        }
    }
}
#endif
