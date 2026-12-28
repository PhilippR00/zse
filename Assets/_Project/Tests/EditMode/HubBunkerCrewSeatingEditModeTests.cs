#if UNITY_EDITOR
using System;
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
    /// EditMode regression tests for Issue #202:
    /// verifies that all 5 V3 seated crew characters resolve even while inactive under sibling
    /// BunkerDiorama/CrewCharacters, replace the legacy Mod_Crew_Spec_* placeholder props on hire,
    /// and sit cleanly inside the Hub_Bunker crew quarters camera frustum.
    /// </summary>
    [TestFixture]
    public sealed class HubBunkerCrewSeatingEditModeTests
    {
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";

        private static (string roleId, string charName, string legacySpecName)[] GetCrewSpecs() => new[]
        {
            ("crew_medic",    "CrewChar_Medic",    "Mod_Crew_Spec_Medic"),
            ("crew_weapons",  "CrewChar_Weapons",  "Mod_Crew_Spec_Weapons"),
            ("crew_armor",    "CrewChar_Armor",    "Mod_Crew_Spec_Armor"),
            ("crew_cook",     "CrewChar_Cook",     "Mod_Crew_Spec_Cook"),
            ("crew_mechanic", "CrewChar_Mechanic", "Mod_Crew_Spec_Mechanic"),
        };

        private static Scene OpenCleanHubScene()
        {
            return EditorSceneManager.OpenScene(HubScenePath, OpenSceneMode.Single);
        }

        [Test]
        public void HubBunker_AllFiveCrewCharactersExist_AreSeatedAndCameraVisible()
        {
            Scene scene = OpenCleanHubScene();
            Assert.That(scene.IsValid(), Is.True, "Could not open Hub_Bunker.unity.");

            Transform crewRoot = FindRootChild(scene, "BunkerDiorama", "CrewCharacters");
            Assert.That(crewRoot, Is.Not.Null, "Missing BunkerDiorama/CrewCharacters in Hub_Bunker.unity.");

            Component sceneCtrl = FindComponentByTypeName(scene, "HubBunkerSceneController");
            Assert.That(sceneCtrl, Is.Not.Null, "Missing HubBunkerSceneController in Hub_Bunker.unity.");

            var ctrlSo = new SerializedObject(sceneCtrl);
            SerializedProperty crewPose = ctrlSo.FindProperty("_crewQuartersPose");
            Vector3 camPos = crewPose.FindPropertyRelative("Position").vector3Value;
            Vector3 lookTarget = crewPose.FindPropertyRelative("LookTarget").vector3Value;
            float fov = crewPose.FindPropertyRelative("FieldOfView").floatValue;

            var camGo = new GameObject("TempCrewFrustumCheckCam");
            try
            {
                camGo.transform.position = camPos;
                camGo.transform.LookAt(lookTarget, Vector3.up);
                Camera cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = fov;
                cam.aspect = 16f / 9f;

                foreach (var (_, charName, _) in GetCrewSpecs())
                {
                    Transform tf = crewRoot.Find(charName);
                    Assert.That(tf, Is.Not.Null, $"Missing '{charName}' under BunkerDiorama/CrewCharacters.");
                    Assert.That(tf.gameObject.activeSelf, Is.False, $"'{charName}' should start inactive until hired.");
                    Assert.That(tf.position.y, Is.InRange(0.42f, 0.52f), $"'{charName}' seat height out of expected range.");

                    Animator anim = tf.GetComponentInChildren<Animator>(includeInactive: true);
                    Assert.That(anim, Is.Not.Null, $"'{charName}' missing Animator.");
                    Assert.That(anim.isHuman, Is.True, $"'{charName}' Animator avatar must be Humanoid.");

                    SkinnedMeshRenderer[] smrs = tf.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
                    Assert.That(smrs.Length, Is.GreaterThan(0), $"'{charName}' has no SkinnedMeshRenderer.");

                    Vector3 vpHead = cam.WorldToViewportPoint(tf.position + Vector3.up * 0.86f);
                    Assert.That(vpHead.z, Is.GreaterThan(1.0f), $"'{charName}' head is behind the crew camera.");
                    Assert.That(vpHead.x, Is.InRange(0.20f, 0.80f), $"'{charName}' head X ({vpHead.x:F2}) outside crew camera framing.");
                    Assert.That(vpHead.y, Is.InRange(0.48f, 0.88f), $"'{charName}' head Y ({vpHead.y:F2}) occluded by top header or bottom crew panel.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void LiveStageController_ResolvesInactiveSiblingCrewCharacters_AndReplacesLegacySpecItems()
        {
            OpenCleanHubScene();
            try
            {
                Type stageType = Type.GetType("ZSE.Game.Runtime.HubBunkerLiveStageController, ZSE.Game.Runtime", false);
                Assert.That(stageType, Is.Not.Null, "Could not resolve ZSE.Game.Runtime.HubBunkerLiveStageController via reflection.");

                Scene scene = SceneManager.GetActiveScene();
                Component stage = FindComponentByTypeName(scene, "HubBunkerLiveStageController");
                Assert.That(stage, Is.Not.Null, "Missing HubBunkerLiveStageController in Hub_Bunker.unity.");

                MethodInfo resolveMethod = stageType.GetMethod("ResolveHierarchyIfNeeded", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo applyMethod = stageType.GetMethod("ApplyFullState", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo isCharVisible = stageType.GetMethod("IsCrewCharacterVisible", BindingFlags.Public | BindingFlags.Instance);
                MethodInfo isSpecVisible = stageType.GetMethod("IsCrewSpecBayVisible", BindingFlags.Public | BindingFlags.Instance);
                PropertyInfo regCountProp = stageType.GetProperty("RegisteredCrewCharacterCount", BindingFlags.Public | BindingFlags.Instance);
                PropertyInfo activeCountProp = stageType.GetProperty("ActiveCrewCharacterCount", BindingFlags.Public | BindingFlags.Instance);

                Assert.That(resolveMethod, Is.Not.Null);
                Assert.That(applyMethod, Is.Not.Null);
                Assert.That(isCharVisible, Is.Not.Null);
                Assert.That(isSpecVisible, Is.Not.Null);
                Assert.That(regCountProp, Is.Not.Null);
                Assert.That(activeCountProp, Is.Not.Null);

                resolveMethod.Invoke(stage, null);
                Assert.That((int)regCountProp.GetValue(stage), Is.EqualTo(5),
                    "HubBunkerLiveStageController must resolve all 5 inactive CrewChar_* siblings under BunkerDiorama/CrewCharacters (Issue #202).");

                ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
                var profile = new PlayerProfileState(itemsCfg);
                LoadoutSelection loadout = itemsCfg.CreateDefaultLoadoutSelection();
                SectorCatalogConfig sectors = SectorCatalogConfig.Default();

                // Baseline: 0 hired -> all crew chars & legacy spec bays hidden
                applyMethod.Invoke(stage, new object[] { profile, loadout, sectors, ProfileSaveRecord.DefaultSectorId, RaidTimeOfDayPreset.LateAutumnDay, "trader_medic", null, true });
                Assert.That((int)activeCountProp.GetValue(stage), Is.EqualTo(0));
                foreach (var (roleId, _, _) in GetCrewSpecs())
                {
                    Assert.That((bool)isCharVisible.Invoke(stage, new object[] { roleId }), Is.False, $"{roleId} char should start hidden.");
                    Assert.That((bool)isSpecVisible.Invoke(stage, new object[] { roleId }), Is.False, $"{roleId} legacy item should stay hidden.");
                }

                // Exact repro from Issue #202: hire Sven Richter (crew_armor)
                Assert.That(profile.AddCrewRole("crew_armor"), Is.True);
                applyMethod.Invoke(stage, new object[] { profile, loadout, sectors, ProfileSaveRecord.DefaultSectorId, RaidTimeOfDayPreset.LateAutumnDay, "trader_medic", null, true });
                Assert.That((int)activeCountProp.GetValue(stage), Is.EqualTo(1));
                Assert.That((bool)isCharVisible.Invoke(stage, new object[] { "crew_armor" }), Is.True, "CrewChar_Armor must become active when Sven Richter is hired.");
                Assert.That((bool)isSpecVisible.Invoke(stage, new object[] { "crew_armor" }), Is.False, "Legacy Mod_Crew_Spec_Armor must stay hidden when CrewChar_Armor exists.");

                // Fill all 4 remaining slots with 3 more specialists -> verify exact match
                Assert.That(profile.AddCrewRole("crew_medic"), Is.True);
                Assert.That(profile.AddCrewRole("crew_weapons"), Is.True);
                Assert.That(profile.AddCrewRole("crew_cook"), Is.True);
                applyMethod.Invoke(stage, new object[] { profile, loadout, sectors, ProfileSaveRecord.DefaultSectorId, RaidTimeOfDayPreset.LateAutumnDay, "trader_medic", null, true });
                Assert.That((int)activeCountProp.GetValue(stage), Is.EqualTo(4));
                Assert.That((bool)isCharVisible.Invoke(stage, new object[] { "crew_medic" }), Is.True);
                Assert.That((bool)isCharVisible.Invoke(stage, new object[] { "crew_weapons" }), Is.True);
                Assert.That((bool)isCharVisible.Invoke(stage, new object[] { "crew_armor" }), Is.True);
                Assert.That((bool)isCharVisible.Invoke(stage, new object[] { "crew_cook" }), Is.True);
                Assert.That((bool)isCharVisible.Invoke(stage, new object[] { "crew_mechanic" }), Is.False);
                foreach (var (roleId, _, _) in GetCrewSpecs())
                {
                    Assert.That((bool)isSpecVisible.Invoke(stage, new object[] { roleId }), Is.False, $"Legacy spec item for '{roleId}' must remain hidden.");
                }
            }
            finally
            {
                OpenCleanHubScene();
            }
        }

        private static Transform FindRootChild(Scene scene, string rootName, string childName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (!string.Equals(roots[i].name, rootName, StringComparison.Ordinal)) continue;
                return string.IsNullOrEmpty(childName) ? roots[i].transform : roots[i].transform.Find(childName);
            }
            return null;
        }

        private static Component FindComponentByTypeName(Scene scene, string typeName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                Component[] comps = roots[i].GetComponentsInChildren<Component>(includeInactive: true);
                for (int c = 0; c < comps.Length; c++)
                {
                    if (comps[c] != null && string.Equals(comps[c].GetType().Name, typeName, StringComparison.Ordinal))
                    {
                        return comps[c];
                    }
                }
            }
            return null;
        }
    }
}
#endif
