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
    /// EditMode Audit Suite for Character Pipeline v3 (Paket 1: Viktor Pilot, ZSE/CharacterPBR,
    /// Hub_Bunker LODGroup, FP_Viktor_Arms, Co-op Callsign Palette &amp; Legacy Raider Texture Cleanup).
    /// </summary>
    [TestFixture]
    public sealed class CharacterV3PipelineAuditTests
    {
        private const string CharacterPbrShaderName = "ZSE/CharacterPBR";
        private const string ViktorFbxPath = "Assets/_Project/Art/Models/CharactersAndWeapons/Char_Survivor_Hub.fbx";
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private const string FpArmsPrefabPath = "Assets/_Project/Resources/Weapons/FP/FP_Viktor_Arms.prefab";
        private const string CharacterTexturesDir = "Assets/_Project/Art/Textures/Characters";
        private const string CharacterMaterialsDir = "Assets/_Project/Art/Materials/Characters";
        private const string CharacterModelsDir = "Assets/_Project/Art/Models/CharactersAndWeapons";

        private struct RaiderV3AuditSpec
        {
            public string ShortName;
            public string FbxPath;
            public bool ExpectHairMat;
            public bool ExpectBlink;
            public bool ExpectWeaponTipAnchor;
        }

        private static RaiderV3AuditSpec[] GetRaiderV3Specs()
        {
            return new[]
            {
                new RaiderV3AuditSpec
                {
                    ShortName = "RaiderScout",
                    FbxPath = CharacterModelsDir + "/Char_Raider_Scout.fbx",
                    ExpectHairMat = true,
                    ExpectBlink = true,
                    ExpectWeaponTipAnchor = false
                },
                new RaiderV3AuditSpec
                {
                    ShortName = "RaiderBreacher",
                    FbxPath = CharacterModelsDir + "/Char_Raider_Breacher.fbx",
                    ExpectHairMat = false,
                    ExpectBlink = false,
                    ExpectWeaponTipAnchor = true
                },
                new RaiderV3AuditSpec
                {
                    ShortName = "RaiderMarksman",
                    FbxPath = CharacterModelsDir + "/Char_Raider_Marksman.fbx",
                    ExpectHairMat = true,
                    ExpectBlink = true,
                    ExpectWeaponTipAnchor = false
                },
                new RaiderV3AuditSpec
                {
                    ShortName = "RaiderLeader",
                    FbxPath = CharacterModelsDir + "/Char_Raider_Leader.fbx",
                    ExpectHairMat = false,
                    ExpectBlink = true,
                    ExpectWeaponTipAnchor = false
                }
            };
        }

        private static readonly string[] RequiredShaderProperties =
        {
            "_BaseMap",
            "_BumpMap",
            "_MaskMap",
            "_DetailBumpMap",
            "_ZoneMaskMap",
            "_SecondaryTint",
            "_PatchColor",
            "_DirtAmount",
            "_BloodAmount",
            "_SssStrength",
            "_SssColor",
            "_SheenStrength",
            "_SheenColor",
            "_Cutoff",
            "_HairSpecStrength"
        };

        private static readonly string[] RequiredShaderModeKeywords =
        {
            "_CHAR_MODE_SKIN",
            "_CHAR_MODE_CLOTH",
            "_CHAR_MODE_HAIR"
        };

        private static readonly string[] RequiredViktorBlendShapes =
        {
            "Blink",
            "BrowAngry",
            "Compressed_UnderVest",
            "Compressed_Hair"
        };

        private static readonly string[] RequiredViktorMaterialNames =
        {
            "Mat_Char_V3_Viktor_Head",
            "Mat_Char_V3_Viktor_Outfit",
            "Mat_Char_V3_Viktor_Hair"
        };

        [Test]
        public void CharacterPbrShader_ExistsAndExposesAllRequiredPropertiesAndModes()
        {
            Shader shader = Shader.Find(CharacterPbrShaderName);
            Assert.That(shader, Is.Not.Null, $"Missing required shader '{CharacterPbrShaderName}'.");
            Assert.That(shader.name, Does.Not.Contain("Error").IgnoreCase, $"Shader '{CharacterPbrShaderName}' resolved to error shader.");
            Assert.That(shader.isSupported, Is.True, $"Shader '{CharacterPbrShaderName}' is not supported on current GPU/URP.");
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, $"Shader '{CharacterPbrShaderName}' has compile errors.");

            Material probe = new Material(shader);
            try
            {
                for (int i = 0; i < RequiredShaderProperties.Length; i++)
                {
                    string prop = RequiredShaderProperties[i];
                    Assert.That(probe.HasProperty(prop), Is.True,
                        $"Shader '{CharacterPbrShaderName}' is missing required property '{prop}'.");
                }

                for (int i = 0; i < RequiredShaderModeKeywords.Length; i++)
                {
                    string kwName = RequiredShaderModeKeywords[i];
                    LocalKeyword kw = shader.keywordSpace.FindKeyword(kwName);
                    Assert.That(kw.isValid, Is.True,
                        $"Shader '{CharacterPbrShaderName}' is missing local mode keyword '{kwName}'.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(probe);
            }
        }

        [Test]
        public void ViktorV3Fbx_HasValidHumanoidAvatar_ThreeLodLevels_BlendShapes_AndCharacterPbrMaterials()
        {
            Assert.That(File.Exists(ViktorFbxPath), Is.True, $"Missing '{ViktorFbxPath}'.");

            ModelImporter importer = AssetImporter.GetAtPath(ViktorFbxPath) as ModelImporter;
            Assert.That(importer, Is.Not.Null, $"Could not load ModelImporter for '{ViktorFbxPath}'.");
            Assert.That(importer.animationType, Is.EqualTo(ModelImporterAnimationType.Human),
                $"'{ViktorFbxPath}' must be imported as Humanoid.");

            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(ViktorFbxPath);
            Avatar humanAvatar = null;
            bool hasLod0 = false;
            bool hasLod1 = false;
            bool hasLod2 = false;
            var foundBlendShapes = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < subAssets.Length; i++)
            {
                UnityEngine.Object asset = subAssets[i];
                if (asset is Avatar av && av.isValid && av.isHuman)
                {
                    humanAvatar = av;
                }
                else if (asset is Mesh mesh)
                {
                    if (mesh.name.EndsWith("_LOD0", StringComparison.OrdinalIgnoreCase)) hasLod0 = true;
                    if (mesh.name.EndsWith("_LOD1", StringComparison.OrdinalIgnoreCase)) hasLod1 = true;
                    if (mesh.name.EndsWith("_LOD2", StringComparison.OrdinalIgnoreCase)) hasLod2 = true;

                    for (int b = 0; b < mesh.blendShapeCount; b++)
                    {
                        foundBlendShapes.Add(mesh.GetBlendShapeName(b));
                    }
                }
            }

            Assert.That(humanAvatar, Is.Not.Null, $"'{ViktorFbxPath}' must contain a valid Humanoid Avatar.");
            Assert.That(hasLod0, Is.True, $"'{ViktorFbxPath}' is missing '*_LOD0' mesh(es).");
            Assert.That(hasLod1, Is.True, $"'{ViktorFbxPath}' is missing '*_LOD1' mesh(es).");
            Assert.That(hasLod2, Is.True, $"'{ViktorFbxPath}' is missing '*_LOD2' mesh(es).");

            for (int i = 0; i < RequiredViktorBlendShapes.Length; i++)
            {
                string shapeName = RequiredViktorBlendShapes[i];
                Assert.That(foundBlendShapes.Contains(shapeName), Is.True,
                    $"'{ViktorFbxPath}' is missing required BlendShape '{shapeName}'.");
            }

            GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ViktorFbxPath);
            Assert.That(fbxPrefab, Is.Not.Null, $"Could not load GameObject root for '{ViktorFbxPath}'.");

            Renderer[] renderers = fbxPrefab.GetComponentsInChildren<Renderer>(includeInactive: true);
            Assert.That(renderers.Length, Is.GreaterThan(0), $"'{ViktorFbxPath}' has no renderers.");

            var foundCharPbrMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                Assert.That(mats, Is.Not.Null);
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    Assert.That(mat, Is.Not.Null, $"'{ViktorFbxPath}' renderer '{renderers[i].name}' has null material slot {m}.");
                    AssertNoPlasterNormal(mat, ViktorFbxPath);

                    if (mat.shader != null && string.Equals(mat.shader.name, CharacterPbrShaderName, StringComparison.Ordinal))
                    {
                        foundCharPbrMats.Add(mat.name);
                    }
                }
            }

            for (int i = 0; i < RequiredViktorMaterialNames.Length; i++)
            {
                string matName = RequiredViktorMaterialNames[i];
                Assert.That(foundCharPbrMats.Contains(matName), Is.True,
                    $"'{ViktorFbxPath}' must assign '{CharacterPbrShaderName}' material '{matName}'.");
            }
        }

        [Test]
        public void HubBunkerViktor_HasLodGroup_OffscreenSkinning_AndCharacterMask()
        {
            Scene scene = OpenHubScene();
            Assert.That(scene.IsValid(), Is.True, $"Could not open '{HubScenePath}'.");

            GameObject hero = FindObjectInScene(scene, "HubSurvivorHero");
            Assert.That(hero, Is.Not.Null, "Missing 'HubSurvivorHero' in Hub_Bunker.unity.");

            LODGroup lodGroup = hero.GetComponent<LODGroup>() ?? hero.GetComponentInChildren<LODGroup>(includeInactive: true);
            Assert.That(lodGroup, Is.Not.Null, "'HubSurvivorHero' must have a LODGroup component.");
            Assert.That(lodGroup.lodCount, Is.EqualTo(3), "'HubSurvivorHero' LODGroup must have exactly 3 LOD levels.");

            uint expectedCharacterMask = ResolveCharacterRenderingLayerMask();

            SkinnedMeshRenderer[] smrs = hero.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
            Assert.That(smrs.Length, Is.GreaterThan(0), "'HubSurvivorHero' must contain SkinnedMeshRenderer(s).");
            for (int i = 0; i < smrs.Length; i++)
            {
                Assert.That(smrs[i].updateWhenOffscreen, Is.True,
                    $"'HubSurvivorHero' SkinnedMeshRenderer '{smrs[i].name}' must have updateWhenOffscreen == true.");
            }

            Renderer[] renderers = hero.GetComponentsInChildren<Renderer>(includeInactive: true);
            Assert.That(renderers.Length, Is.GreaterThan(0), "'HubSurvivorHero' must contain Renderer(s).");
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                Assert.That(r.renderingLayerMask, Is.EqualTo(expectedCharacterMask),
                    $"'HubSurvivorHero' renderer '{r.name}' must use ZseRenderingLayers.CharacterMask ({expectedCharacterMask}).");

                Material[] mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] != null)
                    {
                        AssertNoPlasterNormal(mats[m], $"HubSurvivorHero/{r.name}");
                    }
                }
            }
        }

        [Test]
        public void FpViktorArmsPrefab_UsesCharacterPbr_ZeroPlaster_AndShadowOff()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FpArmsPrefabPath);
            Assert.That(prefab, Is.Not.Null, $"Missing prefab '{FpArmsPrefabPath}'.");

            SkinnedMeshRenderer[] smrs = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: true);
            Assert.That(smrs.Length, Is.GreaterThan(0), $"'{FpArmsPrefabPath}' must contain SkinnedMeshRenderer(s).");
            for (int i = 0; i < smrs.Length; i++)
            {
                Assert.That(smrs[i].updateWhenOffscreen, Is.True,
                    $"'{FpArmsPrefabPath}' SkinnedMeshRenderer '{smrs[i].name}' must have updateWhenOffscreen == true.");
            }

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(includeInactive: true);
            bool foundOutfitCharPbr = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off),
                    $"'{FpArmsPrefabPath}' renderer '{r.name}' must have ShadowCastingMode.Off.");

                Material[] mats = r.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    Assert.That(mat, Is.Not.Null, $"'{FpArmsPrefabPath}' renderer '{r.name}' has null material slot {m}.");
                    AssertNoPlasterNormal(mat, FpArmsPrefabPath);

                    if (string.Equals(mat.name, "Mat_Char_V3_Viktor_Outfit", StringComparison.OrdinalIgnoreCase) &&
                        mat.shader != null &&
                        string.Equals(mat.shader.name, CharacterPbrShaderName, StringComparison.Ordinal))
                    {
                        foundOutfitCharPbr = true;
                    }
                }
            }

            Assert.That(foundOutfitCharPbr, Is.True,
                $"'{FpArmsPrefabPath}' must use 'Mat_Char_V3_Viktor_Outfit' with shader '{CharacterPbrShaderName}'.");
        }

        [Test]
        public void LegacyOrphanedRaiderFirearmAndMeleeTextures_AreCompletelyRemoved()
        {
            Assert.That(Directory.Exists(CharacterTexturesDir), Is.True, $"Missing directory '{CharacterTexturesDir}'.");
            string[] files = Directory.GetFiles(CharacterTexturesDir, "*", SearchOption.TopDirectoryOnly);
            var leftovers = new List<string>();
            for (int i = 0; i < files.Length; i++)
            {
                string fileName = Path.GetFileName(files[i]);
                if (fileName.StartsWith("T_Char_Raider_Firearm_", StringComparison.OrdinalIgnoreCase) ||
                    fileName.StartsWith("T_Char_Raider_Melee_", StringComparison.OrdinalIgnoreCase))
                {
                    leftovers.Add(fileName);
                }
            }

            Assert.That(leftovers, Is.Empty,
                "Legacy orphaned Raider Firearm/Melee texture files must be removed:\n- " + string.Join("\n- ", leftovers));
        }

        [Test]
        public void AllFourRaiderV3FbxModels_ValidHumanoid_ThreeLods_BlendShapes_Anchors_CharPbr_ZeroPlaster()
        {
            var failures = new List<string>();

            RaiderV3AuditSpec[] raiderV3Specs = GetRaiderV3Specs();
            for (int rIdx = 0; rIdx < raiderV3Specs.Length; rIdx++)
            {
                RaiderV3AuditSpec spec = raiderV3Specs[rIdx];
                string label = spec.ShortName;
                if (!File.Exists(spec.FbxPath))
                {
                    failures.Add($"{label}: missing FBX '{spec.FbxPath}'.");
                    continue;
                }

                ModelImporter importer = AssetImporter.GetAtPath(spec.FbxPath) as ModelImporter;
                if (importer == null)
                {
                    failures.Add($"{label}: could not load ModelImporter for '{spec.FbxPath}'.");
                    continue;
                }

                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    failures.Add($"{label}: ModelImporter.animationType must be Human (got {importer.animationType}).");
                }

                UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(spec.FbxPath);
                Avatar humanAvatar = null;
                bool hasLod0 = false;
                bool hasLod1 = false;
                bool hasLod2 = false;
                var blendShapes = new HashSet<string>(StringComparer.Ordinal);

                for (int i = 0; i < subAssets.Length; i++)
                {
                    UnityEngine.Object asset = subAssets[i];
                    if (asset is Avatar av && av.isValid && av.isHuman)
                    {
                        humanAvatar = av;
                    }
                    else if (asset is Mesh mesh)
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

                if (humanAvatar == null) failures.Add($"{label}: missing valid Humanoid Avatar.");
                if (!hasLod0) failures.Add($"{label}: missing '*_LOD0' mesh(es).");
                if (!hasLod1) failures.Add($"{label}: missing '*_LOD1' mesh(es).");
                if (!hasLod2) failures.Add($"{label}: missing '*_LOD2' mesh(es).");
                if (!blendShapes.Contains("BrowAngry")) failures.Add($"{label}: missing BlendShape 'BrowAngry'.");
                if (spec.ExpectBlink && !blendShapes.Contains("Blink")) failures.Add($"{label}: missing BlendShape 'Blink'.");

                GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(spec.FbxPath);
                if (fbxPrefab == null)
                {
                    failures.Add($"{label}: could not load root GameObject for '{spec.FbxPath}'.");
                    continue;
                }

                if (FindDescendantIgnoreCase(fbxPrefab.transform, "Anchor_Hand_R") == null)
                {
                    failures.Add($"{label}: missing required anchor 'Anchor_Hand_R'.");
                }

                if (FindDescendantIgnoreCase(fbxPrefab.transform, "MuzzleAnchor") == null)
                {
                    failures.Add($"{label}: missing required anchor 'MuzzleAnchor'.");
                }

                if (FindDescendantIgnoreCase(fbxPrefab.transform, "Anchor_Flashlight") == null)
                {
                    failures.Add($"{label}: missing required anchor 'Anchor_Flashlight'.");
                }

                if (spec.ExpectWeaponTipAnchor && FindDescendantIgnoreCase(fbxPrefab.transform, "WeaponTipAnchor") == null)
                {
                    failures.Add($"{label}: Breacher missing required anchor 'WeaponTipAnchor'.");
                }

                Renderer[] renderers = fbxPrefab.GetComponentsInChildren<Renderer>(includeInactive: true);
                if (renderers.Length == 0)
                {
                    failures.Add($"{label}: zero renderers found on FBX.");
                    continue;
                }

                var foundCharPbrMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < renderers.Length; i++)
                {
                    Material[] mats = renderers[i].sharedMaterials;
                    if (mats == null) continue;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Material mat = mats[m];
                        if (mat == null)
                        {
                            failures.Add($"{label}: null material slot {m} on renderer '{renderers[i].name}'.");
                            continue;
                        }

                        if (mat.shader == null || mat.shader.name.IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            failures.Add($"{label}: invalid shader on material '{mat.name}'.");
                        }
                        else if (mat.HasProperty("_BumpMap"))
                        {
                            Texture bump = mat.GetTexture("_BumpMap");
                            if (bump != null && bump.name.IndexOf("Plaster", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                failures.Add($"{label}: forbidden plaster normal '{bump.name}' on material '{mat.name}'.");
                            }
                        }

                        if (mat.shader != null && string.Equals(mat.shader.name, CharacterPbrShaderName, StringComparison.Ordinal))
                        {
                            foundCharPbrMats.Add(mat.name);
                        }
                    }
                }

                string expectedHead = $"Mat_Char_V3_{spec.ShortName}_Head";
                string expectedOutfit = $"Mat_Char_V3_{spec.ShortName}_Outfit";
                if (!foundCharPbrMats.Contains(expectedHead))
                {
                    failures.Add($"{label}: missing '{CharacterPbrShaderName}' material '{expectedHead}'.");
                }

                if (!foundCharPbrMats.Contains(expectedOutfit))
                {
                    failures.Add($"{label}: missing '{CharacterPbrShaderName}' material '{expectedOutfit}'.");
                }

                if (spec.ExpectHairMat)
                {
                    string expectedHair = $"Mat_Char_V3_{spec.ShortName}_Hair";
                    if (!foundCharPbrMats.Contains(expectedHair))
                    {
                        failures.Add($"{label}: missing '{CharacterPbrShaderName}' material '{expectedHair}'.");
                    }
                }
            }

            Assert.That(failures, Is.Empty, "Raider v3 FBX audit failures:\n- " + string.Join("\n- ", failures));
        }

        [Test]
        public void RaiderV3Textures_FollowVramImportBudgetRules()
        {
            Assert.That(Directory.Exists(CharacterTexturesDir), Is.True, $"Missing directory '{CharacterTexturesDir}'.");
            string[] files = Directory.GetFiles(CharacterTexturesDir, "T_Char_V3_Raider*.png", SearchOption.TopDirectoryOnly);
            Assert.That(files.Length, Is.GreaterThan(0), "Expected T_Char_V3_Raider*.png textures to exist.");

            var failures = new List<string>();
            for (int i = 0; i < files.Length; i++)
            {
                string assetPath = files[i].Replace('\\', '/');
                string fileName = Path.GetFileNameWithoutExtension(assetPath);
                TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                {
                    failures.Add($"{fileName}: could not load TextureImporter.");
                    continue;
                }

                bool isHair = fileName.EndsWith("_Hair_Albedo", StringComparison.OrdinalIgnoreCase);
                bool isMaskMap = fileName.EndsWith("_MaskMap", StringComparison.OrdinalIgnoreCase);
                bool isZoneMask = fileName.EndsWith("_ZoneMask", StringComparison.OrdinalIgnoreCase);
                bool isNormal = fileName.EndsWith("_Normal", StringComparison.OrdinalIgnoreCase);
                bool isAlbedo = !isHair && fileName.EndsWith("_Albedo", StringComparison.OrdinalIgnoreCase);

                int maxAllowed = (isMaskMap || isZoneMask || isHair) ? 512 : 1024;
                if (importer.maxTextureSize > maxAllowed)
                {
                    failures.Add($"{fileName}: maxTextureSize={importer.maxTextureSize} exceeds VRAM budget ({maxAllowed}).");
                }

                bool compressionValid = isMaskMap
                    ? importer.textureCompression == TextureImporterCompression.CompressedHQ
                    : (importer.textureCompression == TextureImporterCompression.Compressed ||
                       importer.textureCompression == TextureImporterCompression.CompressedHQ);
                if (!compressionValid)
                {
                    failures.Add($"{fileName}: invalid textureCompression={importer.textureCompression}.");
                }

                if (isMaskMap)
                {
                    if (importer.sRGBTexture) failures.Add($"{fileName}: MaskMap must be linear (sRGBTexture == false).");
                    if (importer.alphaIsTransparency) failures.Add($"{fileName}: MaskMap must have alphaIsTransparency == false.");
                }
                else if (isZoneMask)
                {
                    if (importer.sRGBTexture) failures.Add($"{fileName}: ZoneMask must be linear (sRGBTexture == false).");
                }
                else if (isNormal)
                {
                    if (importer.textureType != TextureImporterType.NormalMap) failures.Add($"{fileName}: Normal must use TextureImporterType.NormalMap.");
                    if (importer.sRGBTexture) failures.Add($"{fileName}: Normal must be linear (sRGBTexture == false).");
                }
                else if (isHair)
                {
                    if (!importer.sRGBTexture) failures.Add($"{fileName}: Hair_Albedo must be sRGB (sRGBTexture == true).");
                    if (!importer.alphaIsTransparency) failures.Add($"{fileName}: Hair_Albedo must have alphaIsTransparency == true.");
                }
                else if (isAlbedo)
                {
                    if (!importer.sRGBTexture) failures.Add($"{fileName}: Albedo must be sRGB (sRGBTexture == true).");
                }
            }

            Assert.That(failures, Is.Empty, "Raider v3 texture import audit failures:\n- " + string.Join("\n- ", failures));
        }

        [Test]
        public void LegacyV2RaiderMaterialsAndTextures_AreRemoved_SharedTexturesPreserved()
        {
            var failures = new List<string>();

            if (Directory.Exists(CharacterMaterialsDir))
            {
                string[] legacyMats = Directory.GetFiles(CharacterMaterialsDir, "Mat_Char_Raider_*.mat", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < legacyMats.Length; i++)
                {
                    failures.Add($"Legacy material still exists: {Path.GetFileName(legacyMats[i])}");
                }
            }

            if (Directory.Exists(CharacterTexturesDir))
            {
                string[] legacyTexs = Directory.GetFiles(CharacterTexturesDir, "T_Char_Raider_*.png", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < legacyTexs.Length; i++)
                {
                    failures.Add($"Legacy texture still exists: {Path.GetFileName(legacyTexs[i])}");
                }
            }

            string[] preservedSharedTextures =
            {
                "T_Char_Eye_Viktor_Albedo.png",
                "T_Char_Eye_Zombie_Albedo.png",
                "T_Char_WaxedCanvas_Olive_Normal.png"
            };
            for (int i = 0; i < preservedSharedTextures.Length; i++)
            {
                string sharedPath = Path.Combine(CharacterTexturesDir, preservedSharedTextures[i]);
                if (!File.Exists(sharedPath))
                {
                    failures.Add($"Preserved shared texture missing: {preservedSharedTextures[i]}");
                }
            }

            if (Directory.Exists(CharacterModelsDir))
            {
                string[] charMetas = Directory.GetFiles(CharacterModelsDir, "Char_*.fbx.meta", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < charMetas.Length; i++)
                {
                    string metaText = File.ReadAllText(charMetas[i]);
                    if (metaText.IndexOf("Mat_Char_Raider_", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        failures.Add($"Stale 'Mat_Char_Raider_' reference found in {Path.GetFileName(charMetas[i])}");
                    }
                }
            }

            Assert.That(failures, Is.Empty, "Legacy v2 Raider cleanup audit failures:\n- " + string.Join("\n- ", failures));
        }

        [Test]
        public void CoopPlayerCallsignPalette_FourSlots_AreDistinctAndDeterministic()
        {
            Type paletteType = Type.GetType("ZSE.Game.Runtime.CoopPlayerCallsignPalette, ZSE.Game.Runtime");
            Assert.That(paletteType, Is.Not.Null, "Could not locate ZSE.Game.Runtime.CoopPlayerCallsignPalette.");

            FieldInfo slotCountField = paletteType.GetField("SlotCount", BindingFlags.Public | BindingFlags.Static);
            Assert.That(slotCountField, Is.Not.Null, "Missing CoopPlayerCallsignPalette.SlotCount.");
            int slotCount = (int)slotCountField.GetValue(null);
            Assert.That(slotCount, Is.EqualTo(4), "CoopPlayerCallsignPalette must expose exactly 4 slots.");

            MethodInfo resolveSlot = paletteType.GetMethod("ResolveSlotIndex", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(ulong) }, null);
            MethodInfo getPreset = paletteType.GetMethod("GetPresetForSlot", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(int) }, null);
            Assert.That(resolveSlot, Is.Not.Null, "Missing CoopPlayerCallsignPalette.ResolveSlotIndex(ulong).");
            Assert.That(getPreset, Is.Not.Null, "Missing CoopPlayerCallsignPalette.GetPresetForSlot(int).");

            for (ulong id = 0; id < 12; id++)
            {
                int slotA = (int)resolveSlot.Invoke(null, new object[] { id });
                int slotB = (int)resolveSlot.Invoke(null, new object[] { id });
                Assert.That(slotA, Is.EqualTo(slotB), $"ResolveSlotIndex must be deterministic for clientId={id}.");
                Assert.That(slotA, Is.InRange(0, 3), $"ResolveSlotIndex out of range for clientId={id}.");
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var jackets = new Color[4];
            var patches = new Color[4];

            for (int slot = 0; slot < 4; slot++)
            {
                object presetA = getPreset.Invoke(null, new object[] { slot });
                object presetB = getPreset.Invoke(null, new object[] { slot });
                Assert.That(presetA, Is.Not.Null);
                Type presetType = presetA.GetType();

                int idxA = (int)presetType.GetField("SlotIndex").GetValue(presetA);
                string nameA = (string)presetType.GetField("Name").GetValue(presetA);
                Color jacketA = (Color)presetType.GetField("PrimaryJacketColor").GetValue(presetA);
                Color patchA = (Color)presetType.GetField("PatchAccentColor").GetValue(presetA);

                string nameB = (string)presetType.GetField("Name").GetValue(presetB);
                Color jacketB = (Color)presetType.GetField("PrimaryJacketColor").GetValue(presetB);
                Color patchB = (Color)presetType.GetField("PatchAccentColor").GetValue(presetB);

                Assert.That(idxA, Is.EqualTo(slot));
                Assert.That(nameA, Is.EqualTo(nameB));
                Assert.That(jacketA, Is.EqualTo(jacketB));
                Assert.That(patchA, Is.EqualTo(patchB));
                Assert.That(string.IsNullOrWhiteSpace(nameA), Is.False);
                Assert.That(names.Add(nameA), Is.True, $"Duplicate callsign slot name '{nameA}'.");

                jackets[slot] = jacketA;
                patches[slot] = patchA;
            }

            for (int a = 0; a < 4; a++)
            {
                for (int b = a + 1; b < 4; b++)
                {
                    float jacketDist = ColorDistanceRgb(jackets[a], jackets[b]);
                    float patchDist = ColorDistanceRgb(patches[a], patches[b]);
                    Assert.That(jacketDist, Is.GreaterThan(0.12f),
                        $"Slots {a} and {b} jacket colors are too similar (distance {jacketDist:F3}).");
                    Assert.That(patchDist, Is.GreaterThan(0.25f),
                        $"Slots {a} and {b} patch colors are too similar (distance {patchDist:F3}).");
                }
            }
        }

        [Test]
        public void CharacterPbrShader_ShadowAndDepthUseFullHairKeyword_AndClothSheenLoopsAdditionalLights()
        {
            const string shaderPath = "Assets/_Project/Shaders/ZSE_CharacterPBR.shader";
            Assert.That(File.Exists(shaderPath), Is.True, $"Missing '{shaderPath}'.");
            string src = File.ReadAllText(shaderPath);

            int forwardIdx = src.IndexOf("Name \"ForwardLit\"", StringComparison.Ordinal);
            int shadowIdx = src.IndexOf("Name \"ShadowCaster\"", StringComparison.Ordinal);
            int depthIdx = src.IndexOf("Name \"DepthOnly\"", StringComparison.Ordinal);
            int depthNormalsIdx = src.IndexOf("Name \"DepthNormals\"", StringComparison.Ordinal);
            Assert.That(forwardIdx, Is.GreaterThan(0));
            Assert.That(shadowIdx, Is.GreaterThan(forwardIdx));
            Assert.That(depthIdx, Is.GreaterThan(shadowIdx));
            Assert.That(depthNormalsIdx, Is.GreaterThan(depthIdx));

            string forwardPass = src.Substring(forwardIdx, shadowIdx - forwardIdx);
            string shadowPass = src.Substring(shadowIdx, depthIdx - shadowIdx);
            string depthPass = src.Substring(depthIdx, depthNormalsIdx - depthIdx);

            Assert.That(shadowPass, Does.Contain("#pragma shader_feature_local _CHAR_MODE_HAIR"),
                "ShadowCaster must declare full vertex+fragment '_CHAR_MODE_HAIR' keyword.");
            Assert.That(shadowPass, Does.Not.Contain("shader_feature_local_fragment _CHAR_MODE_HAIR"),
                "ShadowCaster must not restrict '_CHAR_MODE_HAIR' to fragment-only.");

            Assert.That(depthPass, Does.Contain("#pragma shader_feature_local _CHAR_MODE_HAIR"),
                "DepthOnly must declare full vertex+fragment '_CHAR_MODE_HAIR' keyword.");
            Assert.That(depthPass, Does.Not.Contain("shader_feature_local_fragment _CHAR_MODE_HAIR"),
                "DepthOnly must not restrict '_CHAR_MODE_HAIR' to fragment-only.");

            int sheenIdx = forwardPass.IndexOf("if (_SheenStrength > 0.004h)", StringComparison.Ordinal);
            Assert.That(sheenIdx, Is.GreaterThan(0), "ForwardLit must contain Cloth sheen block.");
            string clothSheenBlock = forwardPass.Substring(sheenIdx);
            Assert.That(clothSheenBlock, Does.Contain("_ADDITIONAL_LIGHTS"),
                "Cloth sheen block must evaluate additional lights for night flashlights.");
            Assert.That(clothSheenBlock, Does.Contain("USE_CLUSTER_LIGHT_LOOP"),
                "Cloth sheen block must support URP Forward+ cluster light loop.");
            Assert.That(clothSheenBlock, Does.Contain("LIGHT_LOOP_BEGIN"),
                "Cloth sheen block must run LIGHT_LOOP_BEGIN for additional lights.");
        }

        [Test]
        public void LegacyV2CharacterTexturesAndMaterials_AreCleanedUp_ActiveSharedKept()
        {
            var leftovers = new List<string>();
            if (Directory.Exists(CharacterTexturesDir))
            {
                string[] forbiddenPrefixes =
                {
                    "T_Char_Survivor_Skin_",
                    "T_Char_Viktor_",
                    "T_Char_RipstopCargo_",
                    "T_Char_KnitWool_",
                    "T_Char_WornLeather_"
                };
                string[] forbiddenExact =
                {
                    "T_Char_WaxedCanvas_Olive_Albedo.png",
                    "T_Char_WaxedCanvas_Olive_AO.png",
                    "T_Char_WaxedCanvas_Olive_MetallicSmoothness.png"
                };

                string[] files = Directory.GetFiles(CharacterTexturesDir, "*.png", SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    for (int p = 0; p < forbiddenPrefixes.Length; p++)
                    {
                        if (name.StartsWith(forbiddenPrefixes[p], StringComparison.OrdinalIgnoreCase))
                        {
                            leftovers.Add(name);
                        }
                    }

                    for (int e = 0; e < forbiddenExact.Length; e++)
                    {
                        if (string.Equals(name, forbiddenExact[e], StringComparison.OrdinalIgnoreCase))
                        {
                            leftovers.Add(name);
                        }
                    }
                }
            }

            string[] forbiddenMaterials =
            {
                CharacterMaterialsDir + "/Mat_Char_Survivor_Skin.mat",
                CharacterMaterialsDir + "/Mat_Char_Survivor_Jacket.mat",
                CharacterMaterialsDir + "/Mat_Char_Survivor_Pants.mat",
                CharacterMaterialsDir + "/Mat_Char_BrassAmber.mat",
                CharacterMaterialsDir + "/Mat_Char_QuarantineAmber.mat",
                "Assets/_Project/Art/Materials/Mat_RaiderCoatFirearm.mat",
                "Assets/_Project/Art/Materials/Mat_RaiderCoatMelee.mat",
                "Assets/_Project/Art/Materials/Mat_RaiderGear.mat",
                "Assets/_Project/Art/Materials/Mat_RaiderVisor.mat"
            };
            for (int i = 0; i < forbiddenMaterials.Length; i++)
            {
                if (File.Exists(forbiddenMaterials[i]))
                {
                    leftovers.Add(forbiddenMaterials[i]);
                }
            }

            Assert.That(leftovers, Is.Empty,
                "Unreferenced legacy v2 character assets must be removed:\n- " + string.Join("\n- ", leftovers));

            string[] keptAssets =
            {
                CharacterTexturesDir + "/T_Char_Eye_Viktor_Albedo.png",
                CharacterTexturesDir + "/T_Char_Eye_Zombie_Albedo.png",
                CharacterTexturesDir + "/T_Char_WaxedCanvas_Olive_Normal.png",
                CharacterMaterialsDir + "/Mat_Char_LampEmissive.mat",
                CharacterMaterialsDir + "/Mat_Char_Gunmetal.mat",
                CharacterMaterialsDir + "/Mat_Char_CrowbarRed.mat",
                CharacterMaterialsDir + "/Mat_Char_Survivor_Rubber.mat"
            };
            for (int i = 0; i < keptAssets.Length; i++)
            {
                Assert.That(File.Exists(keptAssets[i]), Is.True, $"Required active shared asset missing: '{keptAssets[i]}'.");
            }
        }

        [Test]
        public void CharacterTexturePool_TotalEstimatedVram_IsStrictlyBelow65Mb()
        {
            Assert.That(Directory.Exists(CharacterTexturesDir), Is.True, $"Missing directory '{CharacterTexturesDir}'.");
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { CharacterTexturesDir });
            Assert.That(guids.Length, Is.GreaterThan(0), "Expected active character textures.");

            double totalBytes = 0.0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (tex == null || importer == null)
                {
                    continue;
                }

                int maxDim = Mathf.Min(Mathf.Max(tex.width, tex.height), importer.maxTextureSize);
                if (maxDim <= 0)
                {
                    continue;
                }

                int w = maxDim;
                int h = maxDim;
                if (tex.width > tex.height && tex.width > 0)
                {
                    h = Mathf.Max(4, Mathf.RoundToInt(maxDim * (tex.height / (float)tex.width)));
                }
                else if (tex.height > tex.width && tex.height > 0)
                {
                    w = Mathf.Max(4, Mathf.RoundToInt(maxDim * (tex.width / (float)tex.height)));
                }

                bool isNormal = importer.textureType == TextureImporterType.NormalMap ||
                                path.EndsWith("_Normal.png", StringComparison.OrdinalIgnoreCase);
                bool hasAlphaChannel = importer.alphaSource != TextureImporterAlphaSource.None &&
                                       (importer.DoesSourceTextureHaveAlpha() || importer.alphaIsTransparency);
                bool isMaskOrHq = path.EndsWith("_MaskMap.png", StringComparison.OrdinalIgnoreCase) ||
                                  path.EndsWith("_MetallicSmoothness.png", StringComparison.OrdinalIgnoreCase) ||
                                  importer.textureCompression == TextureImporterCompression.CompressedHQ;
                double bitsPerPixel = (isNormal || hasAlphaChannel || isMaskOrHq) ? 8.0 : 4.0;
                double mipFactor = importer.mipmapEnabled ? (4.0 / 3.0) : 1.0;
                totalBytes += (w * (double)h * bitsPerPixel / 8.0) * mipFactor;
            }

            double totalMb = totalBytes / (1024.0 * 1024.0);
            Assert.That(totalMb, Is.LessThan(65.0),
                $"Character texture pool estimated VRAM {totalMb:F2} MB exceeds 65.0 MB budget (run CharacterOverhaulBuilder.ConfigureCharacterTextureImporters first if metas are stale).");
        }

        private static float ColorDistanceRgb(Color a, Color b)
        {
            float dr = a.r - b.r;
            float dg = a.g - b.g;
            float db = a.b - b.b;
            return Mathf.Sqrt((dr * dr) + (dg * dg) + (db * db));
        }

        private static uint ResolveCharacterRenderingLayerMask()
        {
            Type layersType = Type.GetType("ZSE.Game.Runtime.ZseRenderingLayers, ZSE.Game.Runtime");
            Assert.That(layersType, Is.Not.Null, "Could not locate ZSE.Game.Runtime.ZseRenderingLayers.");
            FieldInfo maskField = layersType.GetField("CharacterMask", BindingFlags.Public | BindingFlags.Static);
            Assert.That(maskField, Is.Not.Null, "Missing ZseRenderingLayers.CharacterMask.");
            return (uint)maskField.GetValue(null);
        }

        private static Scene OpenHubScene()
        {
            Scene active = SceneManager.GetActiveScene();
            bool alreadyOpen = active.IsValid()
                && active.isLoaded
                && !active.isDirty
                && SceneManager.sceneCount == 1
                && string.Equals(active.path, HubScenePath, StringComparison.OrdinalIgnoreCase);
            return alreadyOpen ? active : EditorSceneManager.OpenScene(HubScenePath, OpenSceneMode.Single);
        }

        private static GameObject FindObjectInScene(Scene scene, string objectName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                Transform[] all = roots[i].GetComponentsInChildren<Transform>(includeInactive: true);
                for (int t = 0; t < all.Length; t++)
                {
                    if (string.Equals(all[t].name, objectName, StringComparison.Ordinal))
                    {
                        return all[t].gameObject;
                    }
                }
            }

            return null;
        }

        private static Transform FindDescendantIgnoreCase(Transform root, string targetName)
        {
            if (root == null) return null;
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
