using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZSE.Game.Editor
{
    /// <summary>
    /// Configures TextureImporter settings for all 8 procedural Combat VFX atlases under
    /// Assets/_Project/Art/Textures/VFX/ and builds/updates the 7 URP materials under
    /// Assets/_Project/Resources/VFX/ (Particles/Unlit + Shader Graphs/Decal).
    /// Entry point for Unity CLI: ZSE.Game.Editor.CombatVfxAssetBuilder.BuildAllCombatVfxAssets
    /// </summary>
    public static class CombatVfxAssetBuilder
    {
        private const string TextureRoot = "Assets/_Project/Art/Textures/VFX";
        private const string MaterialRoot = "Assets/_Project/Resources/VFX";

        private const string ParticlesUnlitShaderName = "Universal Render Pipeline/Particles/Unlit";
        private const string DecalGraphShaderName = "Shader Graphs/Decal";
        private const string DecalFallbackShaderName = "Universal Render Pipeline/Decal";

        // URP BaseShaderGUI BlendMode enum values
        private const float SurfaceTypeTransparent = 1f;
        private const float BlendModeAlpha = 0f;
        private const float BlendModeAdditive = 2f;
        private const float ColorModeMultiply = 0f;

        private const string TexMuzzleFlash = TextureRoot + "/T_VFX_MuzzleFlash_Atlas.png";
        private const string TexSmokeDust = TextureRoot + "/T_VFX_SmokeDust_Atlas.png";
        private const string TexBloodSpray = TextureRoot + "/T_VFX_BloodSpray_Atlas.png";
        private const string TexSparksDebris = TextureRoot + "/T_VFX_SparksDebris_Atlas.png";
        private const string TexDecalBloodAlbedo = TextureRoot + "/T_VFX_Decal_Blood_Atlas_Albedo.png";
        private const string TexDecalBloodNormal = TextureRoot + "/T_VFX_Decal_Blood_Atlas_Normal.png";
        private const string TexDecalBulletAlbedo = TextureRoot + "/T_VFX_Decal_BulletHole_Atlas_Albedo.png";
        private const string TexDecalBulletNormal = TextureRoot + "/T_VFX_Decal_BulletHole_Atlas_Normal.png";

        [MenuItem("ZSE/Build Combat VFX Assets")]
        public static void BuildAllCombatVfxAssets()
        {
            EnsureFolder("Assets/_Project/Resources");
            EnsureFolder(MaterialRoot);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 1. Configure importers for all 8 Combat VFX textures (RTX 3070 8 GB VRAM Guardrail)
            ConfigureParticleOrDecalTexture(TexMuzzleFlash, maxSize: 512, isNormalMap: false);
            ConfigureParticleOrDecalTexture(TexSmokeDust, maxSize: 512, isNormalMap: false);
            ConfigureParticleOrDecalTexture(TexBloodSpray, maxSize: 512, isNormalMap: false);
            ConfigureParticleOrDecalTexture(TexSparksDebris, maxSize: 512, isNormalMap: false);
            ConfigureParticleOrDecalTexture(TexDecalBloodAlbedo, maxSize: 1024, isNormalMap: false);
            ConfigureParticleOrDecalTexture(TexDecalBloodNormal, maxSize: 1024, isNormalMap: true);
            ConfigureParticleOrDecalTexture(TexDecalBulletAlbedo, maxSize: 1024, isNormalMap: false);
            ConfigureParticleOrDecalTexture(TexDecalBulletNormal, maxSize: 1024, isNormalMap: true);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 2. Load shaders
            Shader particleShader = Shader.Find(ParticlesUnlitShaderName);
            if (particleShader == null)
            {
                throw new InvalidOperationException($"Missing required shader: '{ParticlesUnlitShaderName}'.");
            }

            Shader decalShader = Shader.Find(DecalGraphShaderName);
            if (decalShader == null)
            {
                decalShader = Shader.Find(DecalFallbackShaderName);
            }
            if (decalShader == null)
            {
                throw new InvalidOperationException($"Missing required decal shader ('{DecalGraphShaderName}' or '{DecalFallbackShaderName}').");
            }

            // 3. Build/update 5 URP particle materials
            BuildOrUpdateParticleMaterial(
                MaterialRoot + "/Mat_VFX_MuzzleFlash_Additive.mat",
                particleShader,
                LoadRequiredTexture(TexMuzzleFlash),
                additive: true);

            BuildOrUpdateParticleMaterial(
                MaterialRoot + "/Mat_VFX_SmokeDust_Alpha.mat",
                particleShader,
                LoadRequiredTexture(TexSmokeDust),
                additive: false);

            BuildOrUpdateParticleMaterial(
                MaterialRoot + "/Mat_VFX_BloodSpray_Alpha.mat",
                particleShader,
                LoadRequiredTexture(TexBloodSpray),
                additive: false);

            Texture2D sparksDebrisTex = LoadRequiredTexture(TexSparksDebris);
            BuildOrUpdateParticleMaterial(
                MaterialRoot + "/Mat_VFX_Sparks_Additive.mat",
                particleShader,
                sparksDebrisTex,
                additive: true);

            BuildOrUpdateParticleMaterial(
                MaterialRoot + "/Mat_VFX_Debris_Alpha.mat",
                particleShader,
                sparksDebrisTex,
                additive: false);

            // 4. Build/update 2 URP Decal materials (instanced, Normal_Blend calibrated per surface type)
            BuildOrUpdateDecalMaterial(
                MaterialRoot + "/Mat_VFX_Decal_Blood.mat",
                decalShader,
                LoadRequiredTexture(TexDecalBloodAlbedo),
                LoadRequiredTexture(TexDecalBloodNormal),
                normalBlend: 0.45f);

            BuildOrUpdateDecalMaterial(
                MaterialRoot + "/Mat_VFX_Decal_BulletHole.mat",
                decalShader,
                LoadRequiredTexture(TexDecalBulletAlbedo),
                LoadRequiredTexture(TexDecalBulletNormal),
                normalBlend: 0.72f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[ZSE CombatVfxAssetBuilder] Configured 8 VFX textures and built 7 URP materials under " + MaterialRoot + ".");
        }

        private static void ConfigureParticleOrDecalTexture(string assetPath, int maxSize, bool isNormalMap)
        {
            if (!File.Exists(assetPath))
            {
                throw new FileNotFoundException($"Missing Combat VFX texture at '{assetPath}'. Run Tools/ArtPipeline/build_combat_vfx_atlases.py first.", assetPath);
            }

            AssetImporter importer = AssetImporter.GetAtPath(assetPath);
            if (!(importer is TextureImporter ti))
            {
                throw new InvalidOperationException($"Expected TextureImporter for '{assetPath}'.");
            }

            bool dirty = false;

            if (ti.wrapMode != TextureWrapMode.Clamp)
            {
                ti.wrapMode = TextureWrapMode.Clamp;
                dirty = true;
            }
            if (ti.filterMode != FilterMode.Bilinear)
            {
                ti.filterMode = FilterMode.Bilinear;
                dirty = true;
            }
            if (!ti.mipmapEnabled)
            {
                ti.mipmapEnabled = true;
                dirty = true;
            }
            if (ti.maxTextureSize != maxSize)
            {
                ti.maxTextureSize = maxSize;
                dirty = true;
            }
            if (ti.textureCompression != TextureImporterCompression.Compressed)
            {
                ti.textureCompression = TextureImporterCompression.Compressed;
                dirty = true;
            }

            if (isNormalMap)
            {
                if (ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    dirty = true;
                }
                if (ti.sRGBTexture)
                {
                    ti.sRGBTexture = false;
                    dirty = true;
                }
            }
            else
            {
                if (ti.textureType != TextureImporterType.Default)
                {
                    ti.textureType = TextureImporterType.Default;
                    dirty = true;
                }
                if (!ti.sRGBTexture)
                {
                    ti.sRGBTexture = true;
                    dirty = true;
                }
                if (ti.alphaSource != TextureImporterAlphaSource.FromInput)
                {
                    ti.alphaSource = TextureImporterAlphaSource.FromInput;
                    dirty = true;
                }
                if (!ti.alphaIsTransparency)
                {
                    ti.alphaIsTransparency = true;
                    dirty = true;
                }
            }

            if (dirty)
            {
                ti.SaveAndReimport();
            }
        }

        private static void BuildOrUpdateParticleMaterial(string assetPath, Shader shader, Texture2D baseMap, bool additive)
        {
            Material mat = LoadOrCreateMaterial(assetPath, shader);

            SetTextureIfPresent(mat, "_BaseMap", baseMap);
            SetColorIfPresent(mat, "_BaseColor", Color.white);
            SetFloatIfPresent(mat, "_Surface", SurfaceTypeTransparent);
            SetFloatIfPresent(mat, "_Blend", additive ? BlendModeAdditive : BlendModeAlpha);
            SetFloatIfPresent(mat, "_ColorMode", ColorModeMultiply);
            SetFloatIfPresent(mat, "_AlphaClip", 0f);
            SetFloatIfPresent(mat, "_AlphaToMask", 0f);
            SetFloatIfPresent(mat, "_ZWrite", 0f);
            SetFloatIfPresent(mat, "_SrcBlend", (float)BlendMode.SrcAlpha);
            SetFloatIfPresent(mat, "_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            SetFloatIfPresent(mat, "_SrcBlendAlpha", (float)BlendMode.One);
            SetFloatIfPresent(mat, "_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            SetFloatIfPresent(mat, "_BlendOp", (float)BlendOp.Add);
            SetFloatIfPresent(mat, "_Cull", (float)CullMode.Back);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.DisableKeyword("_ALPHAMODULATE_ON");
            mat.DisableKeyword("_COLOROVERLAY_ON");
            mat.DisableKeyword("_COLORCOLOR_ON");
            mat.DisableKeyword("_COLORADDSUBDIFF_ON");

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.enableInstancing = false;

            EditorUtility.SetDirty(mat);
        }

        private static void BuildOrUpdateDecalMaterial(string assetPath, Shader shader, Texture2D baseMap, Texture2D normalMap, float normalBlend)
        {
            Material mat = LoadOrCreateMaterial(assetPath, shader);

            // Shader Graphs/Decal property contract (verified against Mat_Decal_StreetAndDecay.mat)
            SetTextureIfPresent(mat, "Base_Map", baseMap);
            SetTextureIfPresent(mat, "Normal_Map", normalMap);
            SetFloatIfPresent(mat, "Normal_Blend", normalBlend);

            // Fallback property names in case Universal Render Pipeline/Decal is resolved
            SetTextureIfPresent(mat, "_BaseMap", baseMap);
            SetTextureIfPresent(mat, "_NormalMap", normalMap);
            SetFloatIfPresent(mat, "_NormalBlend", normalBlend);

            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
        }

        private static Material LoadOrCreateMaterial(string assetPath, Shader shader)
        {
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing != null)
            {
                if (existing.shader != shader)
                {
                    existing.shader = shader;
                }
                return existing;
            }

            var created = new Material(shader)
            {
                name = Path.GetFileNameWithoutExtension(assetPath)
            };
            AssetDatabase.CreateAsset(created, assetPath);
            return created;
        }

        private static Texture2D LoadRequiredTexture(string assetPath)
        {
            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (tex == null)
            {
                throw new InvalidOperationException($"Failed to load Texture2D asset at '{assetPath}'.");
            }
            return tex;
        }

        private static void SetTextureIfPresent(Material mat, string propertyName, Texture texture)
        {
            if (mat.HasProperty(propertyName))
            {
                mat.SetTexture(propertyName, texture);
            }
        }

        private static void SetColorIfPresent(Material mat, string propertyName, Color color)
        {
            if (mat.HasProperty(propertyName))
            {
                mat.SetColor(propertyName, color);
            }
        }

        private static void SetFloatIfPresent(Material mat, string propertyName, float value)
        {
            if (mat.HasProperty(propertyName))
            {
                mat.SetFloat(propertyName, value);
            }
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
            {
                return;
            }

            string normalized = assetFolderPath.Replace("\\", "/");
            int slash = normalized.LastIndexOf('/');
            if (slash <= 0)
            {
                throw new ArgumentException($"Invalid asset folder path: '{assetFolderPath}'.");
            }

            string parent = normalized.Substring(0, slash);
            string leaf = normalized.Substring(slash + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
