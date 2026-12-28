#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// Regression tests for Issue #204: Prop_Raider_LootBag must never render pure white.
    /// Verifies the dedicated PBR textures, Mat_Prop_Raider_LootBag URP Lit material,
    /// Resources/Props/Prop_Raider_LootBag prefab renderers, and that callers clear
    /// LootContainerInteractable's white MaterialPropertyBlock override.
    /// </summary>
    [TestFixture]
    public sealed class RaiderLootBagMaterialTests
    {
        private const string PrefabResourcesPath = "Props/Prop_Raider_LootBag";
        private const string PrefabAssetPath = "Assets/_Project/Resources/Props/Prop_Raider_LootBag.prefab";
        private const string MaterialPath = "Assets/_Project/Art/Materials/Mat_Prop_Raider_LootBag.mat";
        private const string AlbedoPath = "Assets/_Project/Art/Textures/Props/T_Prop_Raider_LootBag_Albedo.png";
        private const string NormalPath = "Assets/_Project/Art/Textures/Props/T_Prop_Raider_LootBag_Normal.png";
        private const string MetallicSmoothnessPath = "Assets/_Project/Art/Textures/Props/T_Prop_Raider_LootBag_MetallicSmoothness.png";

        [Test]
        public void RaiderLootBagPbrTexturesAndMaterial_ExistAndAreValidUrpLit()
        {
            Assert.That(File.Exists(AlbedoPath), Is.True, $"Missing albedo texture: {AlbedoPath}");
            Assert.That(File.Exists(NormalPath), Is.True, $"Missing normal texture: {NormalPath}");
            Assert.That(File.Exists(MetallicSmoothnessPath), Is.True, $"Missing metallic/smoothness texture: {MetallicSmoothnessPath}");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            Assert.That(mat, Is.Not.Null, $"Missing material asset: {MaterialPath}");
            Assert.That(mat.shader, Is.Not.Null, "Mat_Prop_Raider_LootBag shader is null.");
            Assert.That(mat.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"),
                "Mat_Prop_Raider_LootBag must use Universal Render Pipeline/Lit.");

            Texture baseMap = mat.GetTexture("_BaseMap");
            Texture bumpMap = mat.GetTexture("_BumpMap");
            Texture msMap = mat.GetTexture("_MetallicGlossMap");
            Assert.That(baseMap, Is.Not.Null, "Mat_Prop_Raider_LootBag must bind _BaseMap so MPB _BaseColor=white never washes it out.");
            Assert.That(bumpMap, Is.Not.Null, "Mat_Prop_Raider_LootBag must bind _BumpMap.");
            Assert.That(msMap, Is.Not.Null, "Mat_Prop_Raider_LootBag must bind _MetallicGlossMap.");
            Assert.That(mat.IsKeywordEnabled("_NORMALMAP"), Is.True, "Expected _NORMALMAP keyword enabled.");
            Assert.That(mat.IsKeywordEnabled("_METALLICSPECGLOSSMAP"), Is.True, "Expected _METALLICSPECGLOSSMAP keyword enabled.");

            byte[] pngBytes = File.ReadAllBytes(AlbedoPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(ImageConversion.LoadImage(tex, pngBytes), Is.True, "Failed to decode Albedo PNG.");
                Color32[] pixels = tex.GetPixels32();
                Assert.That(pixels.Length, Is.GreaterThanOrEqualTo(512 * 512), "Albedo PNG should be at least 512x512.");

                double sumLuma = 0.0;
                int nearWhite = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color32 p = pixels[i];
                    float luma = (0.2126f * p.r + 0.7152f * p.g + 0.0722f * p.b) / 255f;
                    sumLuma += luma;
                    if (p.r > 235 && p.g > 235 && p.b > 235)
                    {
                        nearWhite++;
                    }
                }

                double meanLuma = sumLuma / pixels.Length;
                double nearWhiteRatio = (double)nearWhite / pixels.Length;
                Assert.That(meanLuma, Is.InRange(0.15, 0.62),
                    $"Albedo mean luminance {meanLuma:F3} out of tactical range (0.15..0.62).");
                Assert.That(nearWhiteRatio, Is.LessThan(0.02),
                    $"Albedo contains {nearWhiteRatio:P1} near-white pixels.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void PropRaiderLootBagPrefab_HasValidNonWhiteUrpMaterials()
        {
            GameObject prefab = Resources.Load<GameObject>(PrefabResourcesPath);
            Assert.That(prefab, Is.Not.Null, $"Resources.Load<GameObject>(\"{PrefabResourcesPath}\") returned null.");

            MeshRenderer[] renderers = prefab.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
            Assert.That(renderers.Length, Is.GreaterThanOrEqualTo(1),
                $"{PrefabAssetPath} must contain at least one MeshRenderer.");

            var failures = new List<string>();
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                if (mr == null) continue;
                Material[] mats = mr.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    failures.Add($"{mr.name}: zero material slots.");
                    continue;
                }

                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null)
                    {
                        failures.Add($"{mr.name}[{m}]: null material.");
                        continue;
                    }

                    string shaderName = mat.shader != null ? mat.shader.name : string.Empty;
                    if (!string.Equals(shaderName, "Universal Render Pipeline/Lit", StringComparison.Ordinal))
                    {
                        failures.Add($"{mr.name}[{m}]: expected URP/Lit shader, got '{shaderName}'.");
                    }

                    Texture baseMap = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
                    Color baseColor = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
                    bool isUntexturedWhite = baseMap == null && baseColor.r > 0.90f && baseColor.g > 0.90f && baseColor.b > 0.90f;
                    if (isUntexturedWhite)
                    {
                        failures.Add($"{mr.name}[{m}] ('{mat.name}'): untextured white material.");
                    }

                    if (baseMap == null)
                    {
                        failures.Add($"{mr.name}[{m}] ('{mat.name}'): missing _BaseMap (vulnerable to MPB _BaseColor=white override).");
                    }
                }
            }

            Assert.That(failures, Is.Empty, "Prop_Raider_LootBag material audit failed:\n- " + string.Join("\n- ", failures));
        }

        [Test]
        public void RaiderLootBagSpawners_DoNotPassRendererToWhiteMpbHighlighter()
        {
            string raiderScript = File.ReadAllText("Assets/_Project/Scripts/Game.Runtime/RaiderEnemyController.cs");
            string chestScript = File.ReadAllText("Assets/_Project/Scripts/Game.Runtime/RaiderOutpostChestInteractable.cs");

            StringAssert.DoesNotContain(
                "return renderers.Length > 0 ? renderers[0] : null;",
                raiderScript,
                "RaiderEnemyController.AttachRaiderLootBagVisual must not hand renderers[0] to LootContainerInteractable's white MPB highlighter.");
            StringAssert.DoesNotContain(
                "return renderers.Length > 0 ? renderers[0] : null;",
                chestScript,
                "RaiderOutpostChestInteractable.AttachLootBagVisual must not hand renderers[0] to LootContainerInteractable's white MPB highlighter.");
        }
    }
}
#endif
