#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ZSE.Tests.EditMode
{
    /// <summary>
    /// EditMode audit suite for Zombies v3 (Smart-Roster 9 variants + 2 back-compat aliases,
    /// ZSE/CharacterPBR shaders, legacy v2 cleanup, texture compression budgets, and Map01-Map06 pointers).
    /// Entire file guarded with #if UNITY_EDITOR for headless csproj compatibility.
    /// </summary>
    [TestFixture]
    public sealed class ZombieV3PipelineAuditTests
    {
        private const string CharacterPbrShaderName = "ZSE/CharacterPBR";
        private const string CharModelRoot = "Assets/_Project/Art/Models/CharactersAndWeapons";
        private const string CharTexRoot = "Assets/_Project/Art/Textures/Characters";
        private const string CharMatRoot = "Assets/_Project/Art/Materials/Characters";
        private const string PrefabEnemiesRoot = "Assets/_Project/Prefabs/Enemies";
        private const string ResourcesEnemiesRoot = "Assets/_Project/Resources/Enemies";

        private struct ZombieModelSpec
        {
            public string FileName;
            public string ShortName;
        }

        private static ZombieModelSpec[] GetZombieModels()
        {
            return new[]
            {
                new ZombieModelSpec { FileName = "Char_Zombie_Walker_MaleA.fbx", ShortName = "WalkerM_A" },
                new ZombieModelSpec { FileName = "Char_Zombie_Walker_FemaleA.fbx", ShortName = "WalkerF_A" },
                new ZombieModelSpec { FileName = "Char_Zombie_Walker_MaleB.fbx", ShortName = "WalkerM_B" },
                new ZombieModelSpec { FileName = "Char_Zombie_Runner_Male.fbx", ShortName = "RunnerM" },
                new ZombieModelSpec { FileName = "Char_Zombie_Runner_Female.fbx", ShortName = "RunnerF" },
                new ZombieModelSpec { FileName = "Char_Zombie_Howler.fbx", ShortName = "Howler" },
                new ZombieModelSpec { FileName = "Char_Zombie_Riot.fbx", ShortName = "Riot" },
                new ZombieModelSpec { FileName = "Char_Zombie_Crawler.fbx", ShortName = "Crawler" },
                new ZombieModelSpec { FileName = "Char_Zombie_Bruiser.fbx", ShortName = "Bruiser" }
            };
        }

        private static string[] GetAllElevenPrefabNames()
        {
            return new[]
            {
                "Zombie_Walker_MaleA",
                "Zombie_Walker_FemaleA",
                "Zombie_Walker_MaleB",
                "Zombie_Walker",
                "Zombie_Runner_Male",
                "Zombie_Runner_Female",
                "Zombie_Runner",
                "Zombie_Howler",
                "Zombie_Riot",
                "Zombie_Crawler",
                "Zombie_Bruiser"
            };
        }

        private static string[] GetAllSixRaidScenePaths()
        {
            return new[]
            {
                "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
                "Assets/_Project/Scenes/Map02_Altstadt.unity",
                "Assets/_Project/Scenes/Map03_Klaerwerk.unity",
                "Assets/_Project/Scenes/Map04_Klinik.unity",
                "Assets/_Project/Scenes/Map05_Bahnhof.unity",
                "Assets/_Project/Scenes/Map06_Chemiepark.unity"
            };
        }

        private static string[] GetRequiredVariantPointerFields()
        {
            return new[]
            {
                "_walkerPrefab",
                "_walkerMaleAPrefab",
                "_walkerFemaleAPrefab",
                "_walkerMaleBPrefab",
                "_runnerPrefab",
                "_runnerMalePrefab",
                "_runnerFemalePrefab",
                "_howlerPrefab",
                "_riotPrefab",
                "_crawlerPrefab",
                "_bruiserPrefab"
            };
        }

        [Test]
        public void AllNineZombieV3FbxModels_ValidHumanoid_ThreeLods_BlendShapes_CharPbr_ZeroPlaster()
        {
            ZombieModelSpec[] models = GetZombieModels();
            for (int i = 0; i < models.Length; i++)
            {
                string fbxPath = $"{CharModelRoot}/{models[i].FileName}";
                Assert.That(File.Exists(fbxPath), Is.True, $"Missing zombie v3 FBX '{fbxPath}'.");

                ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                Assert.That(importer, Is.Not.Null, $"Missing ModelImporter for '{fbxPath}'.");
                Assert.That(importer.animationType, Is.EqualTo(ModelImporterAnimationType.Human),
                    $"'{fbxPath}' must be Humanoid.");

                UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
                Avatar humanAvatar = null;
                bool hasLod0 = false;
                bool hasLod1 = false;
                bool hasLod2 = false;
                var blendShapes = new HashSet<string>(StringComparer.Ordinal);

                for (int s = 0; s < subAssets.Length; s++)
                {
                    if (subAssets[s] is Avatar av && av.isValid && av.isHuman)
                    {
                        humanAvatar = av;
                    }
                    else if (subAssets[s] is Mesh mesh)
                    {
                        if (mesh.name.EndsWith("_LOD0", StringComparison.OrdinalIgnoreCase)) hasLod0 = true;
                        if (mesh.name.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase)) hasLod1 = true;
                        if (mesh.name.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase)) hasLod2 = true;
                        for (int b = 0; b < mesh.blendShapeCount; b++)
                        {
                            blendShapes.Add(mesh.GetBlendShapeName(b));
                        }
                    }
                }

                Assert.That(humanAvatar, Is.Not.Null, $"'{fbxPath}' needs a valid Humanoid Avatar.");
                Assert.That(hasLod0 && hasLod1 && hasLod2, Is.True,
                    $"'{fbxPath}' must include *_LOD0, *_LOD1, and *_LOD2 meshes (LOD0={hasLod0}, LOD1={hasLod1}, LOD2={hasLod2}).");
                Assert.That(blendShapes.Contains("JawOpen"), Is.True, $"'{fbxPath}' missing 'JawOpen' BlendShape.");
                Assert.That(blendShapes.Contains("BrowAngry"), Is.True, $"'{fbxPath}' missing 'BrowAngry' BlendShape.");

                GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                Assert.That(root, Is.Not.Null, $"Could not load root GameObject for '{fbxPath}'.");

                var charPbrMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var allMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: true);
                Assert.That(renderers.Length, Is.GreaterThan(0), $"'{fbxPath}' has no renderers.");

                for (int r = 0; r < renderers.Length; r++)
                {
                    Material[] mats = renderers[r].sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Material mat = mats[m];
                        Assert.That(mat, Is.Not.Null, $"'{fbxPath}' renderer '{renderers[r].name}' has null material.");
                        AssertNoPlasterNormal(mat, fbxPath);
                        allMats.Add(mat.name);
                        if (mat.shader != null && string.Equals(mat.shader.name, CharacterPbrShaderName, StringComparison.Ordinal))
                        {
                            charPbrMats.Add(mat.name);
                        }
                    }
                }

                string expectedHead = $"Mat_Char_V3_{models[i].ShortName}_Head";
                string expectedOutfit = $"Mat_Char_V3_{models[i].ShortName}_Outfit";
                string expectedHair = $"Mat_Char_V3_{models[i].ShortName}_Hair";
                Assert.That(charPbrMats.Contains(expectedHead), Is.True, $"'{fbxPath}' missing ZSE/CharacterPBR '{expectedHead}'.");
                Assert.That(charPbrMats.Contains(expectedOutfit), Is.True, $"'{fbxPath}' missing ZSE/CharacterPBR '{expectedOutfit}'.");
                Assert.That(charPbrMats.Contains(expectedHair), Is.True, $"'{fbxPath}' missing ZSE/CharacterPBR '{expectedHair}'.");

                Material outfitMat = AssetDatabase.LoadAssetAtPath<Material>($"{CharMatRoot}/{expectedOutfit}.mat");
                Assert.That(outfitMat, Is.Not.Null, $"Missing material asset '{expectedOutfit}'.");
                Assert.That(outfitMat.GetFloat("_UseZoneMask"), Is.GreaterThan(0.5f),
                    $"'{expectedOutfit}' must enable _UseZoneMask for MPB tinting.");

                if (string.Equals(models[i].ShortName, "Riot", StringComparison.Ordinal))
                {
                    Assert.That(allMats.Contains("Mat_Char_V3_RiotVisor"), Is.True, "Riot FBX must assign Mat_Char_V3_RiotVisor.");
                    Material visor = AssetDatabase.LoadAssetAtPath<Material>($"{CharMatRoot}/Mat_Char_V3_RiotVisor.mat");
                    Assert.That(visor, Is.Not.Null);
                    Assert.That(visor.renderQueue, Is.GreaterThanOrEqualTo((int)RenderQueue.Transparent), "RiotVisor must be Transparent.");
                }
                else if (string.Equals(models[i].ShortName, "Howler", StringComparison.Ordinal))
                {
                    Assert.That(allMats.Contains("Mat_Char_V3_Zombie_Teeth"), Is.True, "Howler FBX must assign Mat_Char_V3_Zombie_Teeth.");
                    Assert.That(allMats.Contains("Mat_Char_V3_Zombie_Tongue"), Is.True, "Howler FBX must assign Mat_Char_V3_Zombie_Tongue.");
                }
            }
        }

        [Test]
        public void LegacyV2ZombieModelsTexturesAndMaterials_AreRemoved_EyeTexturePreserved()
        {
            Assert.That(File.Exists($"{CharModelRoot}/Char_Zombie_Walker.fbx"), Is.False, "Legacy Char_Zombie_Walker.fbx must be deleted.");
            Assert.That(File.Exists($"{CharModelRoot}/Char_Zombie_Runner.fbx"), Is.False, "Legacy Char_Zombie_Runner.fbx must be deleted.");
            Assert.That(File.Exists($"{CharTexRoot}/T_Char_Eye_Zombie_Albedo.png"), Is.True, "Shared T_Char_Eye_Zombie_Albedo.png must be kept.");

            var leftoverTextures = new List<string>();
            if (Directory.Exists(CharTexRoot))
            {
                string[] texFiles = Directory.GetFiles(CharTexRoot, "*.png", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < texFiles.Length; i++)
                {
                    string name = Path.GetFileName(texFiles[i]);
                    if (name.StartsWith("T_Char_Zombie_", StringComparison.OrdinalIgnoreCase))
                    {
                        leftoverTextures.Add(name);
                    }
                }
            }

            Assert.That(leftoverTextures, Is.Empty,
                "Legacy T_Char_Zombie_*.png files must be removed:\n- " + string.Join("\n- ", leftoverTextures));

            var leftoverMats = new List<string>();
            if (Directory.Exists(CharMatRoot))
            {
                string[] matFiles = Directory.GetFiles(CharMatRoot, "*.mat", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < matFiles.Length; i++)
                {
                    string name = Path.GetFileName(matFiles[i]);
                    if (name.StartsWith("Mat_Char_Zombie_", StringComparison.OrdinalIgnoreCase))
                    {
                        leftoverMats.Add(name);
                    }
                }
            }

            Assert.That(leftoverMats, Is.Empty,
                "Legacy Mat_Char_Zombie_*.mat files must be removed:\n- " + string.Join("\n- ", leftoverMats));
        }

        [Test]
        public void AllElevenZombiePrefabs_ExistInPrefabsAndResources_WithLodOffscreenMaskAndZeroLegacyGear()
        {
            uint expectedCharacterMask = ResolveCharacterRenderingLayerMask();
            string[] prefabNames = GetAllElevenPrefabNames();
            string[] roots = { PrefabEnemiesRoot, ResourcesEnemiesRoot };

            for (int r = 0; r < roots.Length; r++)
            {
                for (int p = 0; p < prefabNames.Length; p++)
                {
                    string path = $"{roots[r]}/{prefabNames[p]}.prefab";
                    GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    Assert.That(asset, Is.Not.Null, $"Missing prefab '{path}'.");

                    GameObject inst = PrefabUtility.LoadPrefabContents(path);
                    try
                    {
                        LODGroup lodGroup = inst.GetComponentInChildren<LODGroup>(includeInactive: true);
                        Assert.That(lodGroup, Is.Not.Null, $"'{path}' missing LODGroup.");
                        Assert.That(lodGroup.lodCount, Is.EqualTo(3), $"'{path}' must have 3 LOD levels.");

                        SkinnedMeshRenderer[] smrs = inst.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
                        Assert.That(smrs.Length, Is.GreaterThan(0), $"'{path}' missing SkinnedMeshRenderer(s).");
                        for (int s = 0; s < smrs.Length; s++)
                        {
                            Assert.That(smrs[s].updateWhenOffscreen, Is.True,
                                $"'{path}' SMR '{smrs[s].name}' must enable updateWhenOffscreen.");
                            Assert.That(smrs[s].renderingLayerMask, Is.EqualTo(expectedCharacterMask),
                                $"'{path}' SMR '{smrs[s].name}' must use CharacterMask ({expectedCharacterMask}).");
                        }

                        Transform[] allTransforms = inst.GetComponentsInChildren<Transform>(includeInactive: true);
                        for (int t = 0; t < allTransforms.Length; t++)
                        {
                            Assert.That(allTransforms[t].name.StartsWith("ZSE_Gear_", StringComparison.Ordinal), Is.False,
                                $"'{path}' contains forbidden legacy primitive gear '{allTransforms[t].name}'.");
                        }
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(inst);
                    }
                }
            }
        }

        [Test]
        public void ZombieV3Textures_FollowVramImportBudgetRules()
        {
            ZombieModelSpec[] models = GetZombieModels();
            for (int i = 0; i < models.Length; i++)
            {
                string s = models[i].ShortName;
                AssertTexImport($"{CharTexRoot}/T_Char_V3_{s}_Head_Albedo.png", TextureImporterType.Default, srgb: true, maxSize: 1024, alphaIsTransparency: false);
                AssertTexImport($"{CharTexRoot}/T_Char_V3_{s}_Head_Normal.png", TextureImporterType.NormalMap, srgb: false, maxSize: 1024, alphaIsTransparency: false);
                AssertTexImport($"{CharTexRoot}/T_Char_V3_{s}_Head_MaskMap.png", TextureImporterType.Default, srgb: false, maxSize: 512, alphaIsTransparency: false);

                AssertTexImport($"{CharTexRoot}/T_Char_V3_{s}_Outfit_Albedo.png", TextureImporterType.Default, srgb: true, maxSize: 1024, alphaIsTransparency: false);
                AssertTexImport($"{CharTexRoot}/T_Char_V3_{s}_Outfit_Normal.png", TextureImporterType.NormalMap, srgb: false, maxSize: 1024, alphaIsTransparency: false);
                AssertTexImport($"{CharTexRoot}/T_Char_V3_{s}_Outfit_MaskMap.png", TextureImporterType.Default, srgb: false, maxSize: 512, alphaIsTransparency: false);
                AssertTexImport($"{CharTexRoot}/T_Char_V3_{s}_Outfit_ZoneMask.png", TextureImporterType.Default, srgb: false, maxSize: 512, alphaIsTransparency: false);

                AssertTexImport($"{CharTexRoot}/T_Char_V3_{s}_Hair_Albedo.png", TextureImporterType.Default, srgb: true, maxSize: 512, alphaIsTransparency: true);
            }
        }

        [Test]
        public void AllSixRaidScenes_SerializeValidNonNullVariantPrefabPointersOnLargeMapWorldRuntime()
        {
            string[] scenes = GetAllSixRaidScenePaths();
            string[] fields = GetRequiredVariantPointerFields();

            for (int i = 0; i < scenes.Length; i++)
            {
                string scenePath = scenes[i];
                Assert.That(File.Exists(scenePath), Is.True, $"Missing scene '{scenePath}'.");

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                Assert.That(scene.IsValid() && scene.isLoaded, Is.True, $"Could not load '{scenePath}'.");

                MonoBehaviour largeMap = FindComponentInSceneByTypeName(scene, "LargeMapWorldRuntime");
                Assert.That(largeMap, Is.Not.Null, $"'{scenePath}' missing LargeMapWorldRuntime.");

                var so = new SerializedObject(largeMap);
                for (int f = 0; f < fields.Length; f++)
                {
                    SerializedProperty prop = so.FindProperty(fields[f]);
                    Assert.That(prop, Is.Not.Null, $"'{scenePath}': LargeMapWorldRuntime missing serialized field '{fields[f]}'.");
                    Assert.That(prop.objectReferenceValue, Is.Not.Null,
                        $"'{scenePath}': LargeMapWorldRuntime.{fields[f]} must be non-null.");
                }
            }
        }

        private static void AssertTexImport(
            string path,
            TextureImporterType expectedType,
            bool srgb,
            int maxSize,
            bool alphaIsTransparency)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            Assert.That(importer, Is.Not.Null, $"Missing texture '{path}'.");
            Assert.That(importer.textureType, Is.EqualTo(expectedType), $"{path} textureType");
            Assert.That(importer.sRGBTexture, Is.EqualTo(srgb), $"{path} sRGBTexture");
            Assert.That(importer.maxTextureSize, Is.LessThanOrEqualTo(maxSize), $"{path} maxTextureSize");
            Assert.That(importer.alphaIsTransparency, Is.EqualTo(alphaIsTransparency), $"{path} alphaIsTransparency");
        }

        private static MonoBehaviour FindComponentInSceneByTypeName(Scene scene, string typeName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                MonoBehaviour[] behaviours = roots[i].GetComponentsInChildren<MonoBehaviour>(includeInactive: true);
                for (int b = 0; b < behaviours.Length; b++)
                {
                    if (behaviours[b] != null && string.Equals(behaviours[b].GetType().Name, typeName, StringComparison.Ordinal))
                    {
                        return behaviours[b];
                    }
                }
            }

            return null;
        }

        private static uint ResolveCharacterRenderingLayerMask()
        {
            Type layersType = Type.GetType("ZSE.Game.Runtime.ZseRenderingLayers, ZSE.Game.Runtime");
            Assert.That(layersType, Is.Not.Null, "Could not locate ZSE.Game.Runtime.ZseRenderingLayers.");
            FieldInfo maskField = layersType.GetField("CharacterMask", BindingFlags.Public | BindingFlags.Static);
            Assert.That(maskField, Is.Not.Null, "Missing ZseRenderingLayers.CharacterMask.");
            return (uint)maskField.GetValue(null);
        }

        private static void AssertNoPlasterNormal(Material mat, string ownerLabel)
        {
            Assert.That(mat.shader, Is.Not.Null, $"{ownerLabel} material '{mat.name}' has null shader.");
            Assert.That(mat.shader.name, Does.Not.Contain("Error").IgnoreCase,
                $"{ownerLabel} material '{mat.name}' uses error shader '{mat.shader.name}'.");
            if (mat.HasProperty("_BumpMap"))
            {
                Texture bump = mat.GetTexture("_BumpMap");
                if (bump != null)
                {
                    Assert.That(bump.name, Does.Not.Contain("Plaster").IgnoreCase,
                        $"{ownerLabel} material '{mat.name}' uses forbidden plaster normal '{bump.name}'.");
                }
            }
        }
    }
}
#endif
