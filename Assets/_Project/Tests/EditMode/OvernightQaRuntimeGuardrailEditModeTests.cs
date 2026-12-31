#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using ZSE.Game.Runtime;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class OvernightQaRuntimeGuardrailEditModeTests
    {
        [Test]
        public void R1_09_R2_04_R6_05_GameRuntime_HasZeroPrivateStaticReadonlyReferenceFields()
        {
            Assembly runtimeAsm = typeof(RaidGameCoordinator).Assembly;
            var violations = new List<string>();
            Type[] types = runtimeAsm.GetTypes();
            for (int i = 0; i < types.Length; i++)
            {
                Type t = types[i];
                if (t.IsNestedPrivate || t.Name.StartsWith("<", StringComparison.Ordinal))
                {
                    continue;
                }

                FieldInfo[] fields = t.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int f = 0; f < fields.Length; f++)
                {
                    FieldInfo fi = fields[f];
                    if (!fi.IsInitOnly || !fi.IsPrivate)
                    {
                        continue;
                    }

                    Type ft = fi.FieldType;
                    if (ft.IsValueType || ft == typeof(string) || ft.Name.StartsWith("<", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    // Unity 6.7 LTS UAL0010/UAL0013 flags private static readonly mutable/reference fields on MonoBehaviours
                    if (typeof(MonoBehaviour).IsAssignableFrom(t))
                    {
                        violations.Add($"{t.Name}.{fi.Name} ({ft.Name})");
                    }
                }
            }

            Assert.That(violations, Is.Empty,
                "MonoBehaviours in ZSE.Game.Runtime must not declare private static readonly reference-type fields (UAL0010/UAL0013): " +
                string.Join(", ", violations));
        }

        [Test]
        public void R2_06_OutdoorGroundWhitelist_AcceptsAllCompiledMapGroundColliderNames()
        {
            string[] expectedGroundNames =
            {
                "PavedZone_Center_3D",
                "Roads_Asphalt_3D",
                "Roads_Cobble_3D",
                "Alleys_Cobble_3D",
                "Alleys_3D",
                "Railyard_BallastBed_3D",
                "BridgeDeck_01",
                "BridgeRamp_01",
                "HelipadDeck_Klinik",
                "HelipadRamp_Klinik",
                "Sidewalks_3D",
                "Plazas_Cobble_3D",
                "Driveways_Pavers_3D",
                "Walkways_Pavers_3D"
            };

            for (int i = 0; i < expectedGroundNames.Length; i++)
            {
                string name = expectedGroundNames[i];
                Assert.That(EnemySpawnClearance.IsGroundLikeName(name), Is.True,
                    $"EnemySpawnClearance.IsGroundLikeName must accept '{name}'.");

                var go = new GameObject(name);
                try
                {
                    BoxCollider col = go.AddComponent<BoxCollider>();
                    Assert.That(LargeMapWorldRuntime.IsValidOutdoorGroundCollider(col), Is.True,
                        $"LargeMapWorldRuntime.IsValidOutdoorGroundCollider must accept '{name}'.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void R2_08_RaiderOutpostRuntime_DetectsPoiV6DoorsInKeepOutZones()
        {
            var building = new GameObject("TestPoiV6Building");
            try
            {
                building.transform.position = Vector3.zero;
                var poiDoor = new GameObject("PoiDoor_F0_Front_Single");
                poiDoor.transform.SetParent(building.transform, false);
                poiDoor.transform.localPosition = new Vector3(0f, 1.1f, 0f);
                BoxCollider col = poiDoor.AddComponent<BoxCollider>();
                col.size = new Vector3(1.1f, 2.2f, 0.2f);

                bool clearRightInDoorway = RaiderOutpostRuntime.IsInteriorChestSpotClearOfDoorways(
                    new Vector3(0f, 0f, 0.2f),
                    Quaternion.identity,
                    building.transform);
                bool clearFarFromDoorway = RaiderOutpostRuntime.IsInteriorChestSpotClearOfDoorways(
                    new Vector3(5f, 0f, 5f),
                    Quaternion.identity,
                    building.transform);

                Assert.That(clearRightInDoorway, Is.False, "Chest spot right inside PoiDoor_* doorway must be rejected.");
                Assert.That(clearFarFromDoorway, Is.True, "Chest spot far from PoiDoor_* doorway should be allowed.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(building);
            }
        }
    }
}
#endif
