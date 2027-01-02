#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Issue #188 Audit: Verifies that every Prop_Loot_*.fbx exported by build_loot_containers.py
    /// exists, is grounded at Y=0 within tolerance, stays within VRAM/polycount budgets, and that
    /// LootContainerVisualResolver deterministically maps 100% of real map LOOT_* anchor labels.
    /// Does not reference ZSE.Game.Runtime directly (asmdef-safe reflection lookup).
    /// </summary>
    [TestFixture]
    public sealed class LootContainerVisualMappingTests
    {
        private const string ModelsFolder = "Assets/_Project/Art/Models/Props";
        private const string AtlasPrefix = "Assets/_Project/Art/Textures/Props/T_Prop_Loot_Atlas";
        private static readonly Regex AnchorPattern = new Regex(
            "\"kind\"\\s*:\\s*\"(LOOT_[A-Z]+)\"\\s*,\\s*\"label\"\\s*:\\s*\"([^\"]+)\"",
            RegexOptions.Compiled);

        private static Type GetResolverType()
        {
            Type t = Type.GetType("ZSE.Game.Runtime.LootContainerVisualResolver, ZSE.Game.Runtime");
            Assert.NotNull(t, "ZSE.Game.Runtime.LootContainerVisualResolver must exist in ZSE.Game.Runtime.");
            return t;
        }

        private static string InvokeResolveAssetPath(Type resolver, string label, string crateKind)
        {
            MethodInfo m = resolver.GetMethod("ResolveAssetPath", BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(m, "Missing public static ResolveAssetPath(string, string).");
            return (string)m.Invoke(null, new object[] { label, crateKind });
        }

        [Test]
        public void SharedPbrAtlasTextures_ExistAndAre2K()
        {
            string[] suffixes = { "_Albedo.png", "_Normal.png", "_MaskMap.png" };
            foreach (string s in suffixes)
            {
                string path = AtlasPrefix + s;
                Assert.IsTrue(File.Exists(path), $"Missing loot atlas texture: {path}");
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (tex != null)
                {
                    Assert.AreEqual(2048, tex.width, $"{path} width must be 2048");
                    Assert.AreEqual(2048, tex.height, $"{path} height must be 2048");
                }
            }
        }

        [Test]
        public void VisualKindEnum_IsOwnedByCoreSimulationWith25Values()
        {
            Assert.IsNull(
                Type.GetType("ZSE.Game.Runtime.LootContainerVisualKind, ZSE.Game.Runtime"),
                "Duplicate LootContainerVisualKind enum must be removed from ZSE.Game.Runtime.");

            Type coreEnum = Type.GetType("ZSE.Core.Simulation.LootContainerVisualKind, ZSE.Core.Simulation");
            Assert.NotNull(coreEnum, "ZSE.Core.Simulation.LootContainerVisualKind must exist.");
            Assert.IsTrue(coreEnum.IsEnum, "LootContainerVisualKind must be an enum.");

            Array values = Enum.GetValues(coreEnum);
            Assert.AreEqual(25, values.Length, "Expected exactly 25 LootContainerVisualKind enum values (0..24).");

            Assert.AreEqual(21, Convert.ToInt32(Enum.Parse(coreEnum, "Fridge")));
            Assert.AreEqual(22, Convert.ToInt32(Enum.Parse(coreEnum, "Dresser")));
            Assert.AreEqual(23, Convert.ToInt32(Enum.Parse(coreEnum, "WoodShelf")));
            Assert.AreEqual(24, Convert.ToInt32(Enum.Parse(coreEnum, "DuffelBag")));
        }

        [Test]
        public void AllDeclaredSpecs_HaveValidGroundedFbxAssetsWithinPolyBudget()
        {
            Type resolver = GetResolverType();
            Type coreEnum = Type.GetType("ZSE.Core.Simulation.LootContainerVisualKind, ZSE.Core.Simulation");
            Type configType = Type.GetType("ZSE.Core.Simulation.LootSystemConfig, ZSE.Core.Simulation");
            Assert.NotNull(coreEnum, "Missing ZSE.Core.Simulation.LootContainerVisualKind.");
            Assert.NotNull(configType, "Missing ZSE.Core.Simulation.LootSystemConfig.");

            PropertyInfo allSpecsProp = resolver.GetProperty("AllSpecs", BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(allSpecsProp, "Missing public static AllSpecs.");

            MethodInfo getSizeClassMethod = configType.GetMethod("GetSizeClass", BindingFlags.Public | BindingFlags.Static);
            MethodInfo getFootprintMethod = configType.GetMethod("GetFootprintMeters", BindingFlags.Public | BindingFlags.Static);
            MethodInfo getSpecByIndexMethod = resolver.GetMethod("GetSpecByIndex", BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(getSizeClassMethod, "Missing LootSystemConfig.GetSizeClass.");
            Assert.NotNull(getFootprintMethod, "Missing LootSystemConfig.GetFootprintMeters.");
            Assert.NotNull(getSpecByIndexMethod, "Missing LootContainerVisualResolver.GetSpecByIndex.");

            var specs = (IEnumerable)allSpecsProp.GetValue(null);
            int count = 0;
            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (object spec in specs)
            {
                Type specType = spec.GetType();
                object kindValue = specType.GetProperty("Kind").GetValue(spec);
                Assert.AreEqual(coreEnum, kindValue.GetType(), "Spec.Kind must use ZSE.Core.Simulation.LootContainerVisualKind.");
                Assert.AreEqual(count, Convert.ToInt32(kindValue), "AllSpecs order must match enum indices 0..24.");

                string assetPath = (string)specType.GetProperty("AssetPath").GetValue(spec);
                string resourcesPrefabPath = (string)specType.GetProperty("ResourcesPrefabPath").GetValue(spec);
                string prefabAssetPath = (string)specType.GetProperty("PrefabAssetPath").GetValue(spec);
                object sizeClass = specType.GetProperty("SizeClass").GetValue(spec);
                float footprintW = (float)specType.GetProperty("FootprintWidthMeters").GetValue(spec);
                float footprintD = (float)specType.GetProperty("FootprintDepthMeters").GetValue(spec);

                Assert.IsTrue(seenPaths.Add(assetPath), $"Duplicate asset path in AllSpecs: {assetPath}");
                Assert.IsTrue(assetPath.StartsWith(ModelsFolder + "/Prop_Loot_", StringComparison.Ordinal), $"Unexpected path: {assetPath}");
                Assert.IsTrue(File.Exists(assetPath), $"Missing FBX on disk: {assetPath}");

                string baseName = Path.GetFileNameWithoutExtension(assetPath);
                Assert.AreEqual("Props/Loot/" + baseName, resourcesPrefabPath, $"Unexpected ResourcesPrefabPath for {baseName}");
                Assert.AreEqual("Assets/_Project/Resources/Props/Loot/" + baseName + ".prefab", prefabAssetPath, $"Unexpected PrefabAssetPath for {baseName}");

                object expectedSizeClass = getSizeClassMethod.Invoke(null, new[] { kindValue });
                Assert.AreEqual(expectedSizeClass, sizeClass, $"SizeClass mismatch for {kindValue}");

                object footprintTuple = getFootprintMethod.Invoke(null, new[] { kindValue });
                float expectedW = (float)footprintTuple.GetType().GetField("Item1").GetValue(footprintTuple);
                float expectedD = (float)footprintTuple.GetType().GetField("Item2").GetValue(footprintTuple);
                Assert.Greater(footprintW, 0.2f, $"FootprintWidthMeters too small for {kindValue}");
                Assert.Greater(footprintD, 0.2f, $"FootprintDepthMeters too small for {kindValue}");
                Assert.AreEqual(expectedW, footprintW, 0.001f, $"FootprintWidthMeters mismatch for {kindValue}");
                Assert.AreEqual(expectedD, footprintD, 0.001f, $"FootprintDepthMeters mismatch for {kindValue}");

                object byIndexSpec = getSpecByIndexMethod.Invoke(null, new object[] { count });
                Assert.AreEqual(assetPath, (string)byIndexSpec.GetType().GetProperty("AssetPath").GetValue(byIndexSpec));

                GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
                if (fbx != null)
                {
                    MeshFilter[] mfs = fbx.GetComponentsInChildren<MeshFilter>(true);
                    Assert.GreaterOrEqual(mfs.Length, 1, $"{assetPath} must contain at least one MeshFilter.");

                    int totalTris = 0;
                    float minY = float.MaxValue;
                    float maxY = float.MinValue;
                    foreach (MeshFilter mf in mfs)
                    {
                        Mesh mesh = mf.sharedMesh;
                        Assert.NotNull(mesh, $"{assetPath} has null sharedMesh.");
                        Assert.Greater(mesh.uv.Length, 0, $"{assetPath} must have UVs.");
                        totalTris += mesh.triangles.Length / 3;
                        Bounds b = mesh.bounds;
                        minY = Mathf.Min(minY, b.min.y);
                        maxY = Mathf.Max(maxY, b.max.y);
                    }

                    Assert.That(totalTris, Is.InRange(200, 4000), $"{assetPath} tris out of RTX-3070 prop budget: {totalTris}");
                    Assert.LessOrEqual(Mathf.Abs(minY), 0.03f, $"{assetPath} pivot must sit on ground Y=0 (got minY={minY:F4})");
                    Assert.Greater(maxY, 0.2f, $"{assetPath} height too small (got maxY={maxY:F3})");
                }

                count++;
            }

            Assert.AreEqual(25, count, "Expected exactly 25 realistic Prop_Loot_* container specs.");

            object lowFallback = getSpecByIndexMethod.Invoke(null, new object[] { -1 });
            object highFallback = getSpecByIndexMethod.Invoke(null, new object[] { 99 });
            Assert.AreEqual(ModelsFolder + "/Prop_Loot_CardboardBoxes.fbx", (string)lowFallback.GetType().GetProperty("AssetPath").GetValue(lowFallback));
            Assert.AreEqual(ModelsFolder + "/Prop_Loot_CardboardBoxes.fbx", (string)highFallback.GetType().GetProperty("AssetPath").GetValue(highFallback));
        }

        [Test]
        public void KeyGermanLootLabels_MapToRealisticMatchingContainers()
        {
            Type resolver = GetResolverType();
            var cases = new (string label, string kind, string expectedFile)[]
            {
                ("Archiv-Aktenschrank", "LOOT_SUPPLY", "Prop_Loot_FilingCabinet.fbx"),
                ("Praxis-Medizinschrank", "LOOT_MED", "Prop_Loot_MedCabinet.fbx"),
                ("Betriebs-Verbandkasten", "LOOT_MED", "Prop_Loot_MedCase.fbx"),
                ("Antidot-Kühlschrank Labor", "LOOT_MED", "Prop_Loot_MedCooler.fbx"),
                ("Serum-Kühltresor", "LOOT_MED", "Prop_Loot_MedCooler.fbx"),
                ("Kühlschrank", "LOOT_MED", "Prop_Loot_MedCooler.fbx"),
                ("Haushalts-Kühlschrank", "LOOT_SUPPLY", "Prop_Loot_Fridge.fbx"),
                ("Küchen-Kühlschrank", "LOOT_SUPPLY", "Prop_Loot_Fridge.fbx"),
                ("Kühlschrank", "LOOT_SUPPLY", "Prop_Loot_Fridge.fbx"),
                ("Behandlungs-Wagen", "LOOT_MED", "Prop_Loot_MedCart.fbx"),
                ("Antidot-Tresor", "LOOT_MED", "Prop_Loot_Safe.fbx"),
                ("Asservaten-Tresor", "LOOT_TECH", "Prop_Loot_Safe.fbx"),
                ("Munitions-Kiste", "LOOT_SUPPLY", "Prop_Loot_AmmoCrate.fbx"),
                ("Waffen-Racks", "LOOT_SUPPLY", "Prop_Loot_WeaponLocker.fbx"),
                ("Wach-Spind", "LOOT_SUPPLY", "Prop_Loot_Locker.fbx"),
                ("Kleiderschrank", "LOOT_SUPPLY", "Prop_Loot_Wardrobe.fbx"),
                ("Wohnzimmer-Kommode", "LOOT_SUPPLY", "Prop_Loot_Dresser.fbx"),
                ("Sideboard", "LOOT_SUPPLY", "Prop_Loot_Dresser.fbx"),
                ("Werkzeugkoffer", "LOOT_SUPPLY", "Prop_Loot_Toolbox.fbx"),
                ("Werkbank", "LOOT_SUPPLY", "Prop_Loot_Workbench.fbx"),
                ("Ersatzteil-Regal", "LOOT_SUPPLY", "Prop_Loot_PartsShelf.fbx"),
                ("Holzregal", "LOOT_SUPPLY", "Prop_Loot_WoodShelf.fbx"),
                ("Bücherregal", "LOOT_SUPPLY", "Prop_Loot_WoodShelf.fbx"),
                ("Wohnregal", "LOOT_SUPPLY", "Prop_Loot_WoodShelf.fbx"),
                ("Reisetasche", "LOOT_SUPPLY", "Prop_Loot_DuffelBag.fbx"),
                ("Sporttasche", "LOOT_SUPPLY", "Prop_Loot_DuffelBag.fbx"),
                ("Duffel-Bag", "LOOT_SUPPLY", "Prop_Loot_DuffelBag.fbx"),
                ("Seesack", "LOOT_SUPPLY", "Prop_Loot_DuffelBag.fbx"),
                ("Sperrposten-Reisetasche", "LOOT_SUPPLY", "Prop_Loot_DuffelBag.fbx"),
                ("Küchen-Vorräte", "LOOT_SUPPLY", "Prop_Loot_KitchenPantry.fbx"),
                ("Büro-Kiste", "LOOT_SUPPLY", "Prop_Loot_CardboardBoxes.fbx"),
                ("Paletten-Lager", "LOOT_SUPPLY", "Prop_Loot_PalletStack.fbx"),
                ("Reagenzien-Fass", "LOOT_MED", "Prop_Loot_ChemHazardDrum.fbx"),
                ("Server-Rack", "LOOT_TECH", "Prop_Loot_ServerRack.fbx"),
                ("Amts-PC", "LOOT_TECH", "Prop_Loot_ComputerDesk.fbx"),
                ("Leitstand-Konsole", "LOOT_TECH", "Prop_Loot_ControlConsole.fbx"),
                ("Einsatz-Funkgerät", "LOOT_TECH", "Prop_Loot_RadioStation.fbx"),
                ("Unbekanntes Objekt", "LOOT_MED", "Prop_Loot_MedCase.fbx"),
                ("Unbekanntes Objekt", "LOOT_TECH", "Prop_Loot_Toolbox.fbx"),
                ("", "LOOT_SUPPLY", "Prop_Loot_CardboardBoxes.fbx"),
                (null, null, "Prop_Loot_CardboardBoxes.fbx")
            };

            foreach (var c in cases)
            {
                string actual = InvokeResolveAssetPath(resolver, c.label, c.kind);
                Assert.AreEqual(
                    ModelsFolder + "/" + c.expectedFile,
                    actual,
                    $"Label '{c.label}' ({c.kind}) mapped to unexpected FBX.");
            }
        }

        [Test]
        public void AllMapJsonLootAnchorLabels_ResolveToExistingFbxFiles()
        {
            Type resolver = GetResolverType();
            string mapsDir = "Assets/_Project/Data/Maps";
            Assert.IsTrue(Directory.Exists(mapsDir), $"Missing maps folder: {mapsDir}");

            string[] jsonFiles = Directory.GetFiles(mapsDir, "*.json", SearchOption.AllDirectories);
            int checkedAnchors = 0;

            foreach (string jf in jsonFiles)
            {
                string text = File.ReadAllText(jf);
                foreach (Match match in AnchorPattern.Matches(text))
                {
                    string kind = match.Groups[1].Value;
                    string label = match.Groups[2].Value;
                    string path = InvokeResolveAssetPath(resolver, label, kind);
                    Assert.IsTrue(
                        File.Exists(path),
                        $"Anchor '{label}' ({kind}) in {jf} resolved to missing FBX: {path}");
                    checkedAnchors++;
                }
            }

            Assert.GreaterOrEqual(checkedAnchors, 200, "Expected at least 200 LOOT_* anchors across Assets/_Project/Data/Maps.");
        }
    }
}
#endif
