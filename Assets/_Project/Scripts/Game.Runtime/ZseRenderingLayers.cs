using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Centralized URP Rendering Layer bitmasks (Unity 6.7 LTS Forward+ Light &amp; Decal Layers):
    /// - Bit 0 (EnvironmentMask): Terrain, buildings, roads, static props — receives World Lights, Flashlight, and Decals.
    /// - Bit 1 (CharacterMask): Zombies, Raiders, Co-op Avatars (alive &amp; corpses) — receives World Lights &amp; Flashlight, EXCLUDES Decals (#5).
    /// - Bit 2 (FirstPersonViewmodelMask): FP Weapons, Mods, Muzzle Flash, FP Arms — receives World Lights, EXCLUDES Decals AND Flashlight (#2, #3).
    /// - Bit 3 (VehicleMask): Parked &amp; static vehicles — receives World Lights &amp; Flashlight, EXCLUDES Decals (#81).
    /// </summary>
    public static class ZseRenderingLayers
    {
        public const uint EnvironmentMask = 1u << 0;
        public const uint CharacterMask = 1u << 1;
        public const uint FirstPersonViewmodelMask = 1u << 2;
        public const uint VehicleMask = 1u << 3;

        public const uint DecalMask = EnvironmentMask;
        public const uint FlashlightLightMask = EnvironmentMask | CharacterMask | VehicleMask;
        public const uint WorldLightMask = EnvironmentMask | CharacterMask | FirstPersonViewmodelMask | VehicleMask;

        public static void ApplyRendererLayerMask(Transform root, uint mask)
        {
            if (root == null)
            {
                return;
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: true);
            ApplyRendererLayerMask(renderers, mask);
        }

        public static void ApplyRendererLayerMask(Renderer[] renderers, uint mask)
        {
            if (renderers == null)
            {
                return;
            }

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r != null && r.renderingLayerMask != mask)
                {
                    r.renderingLayerMask = mask;
                }
            }
        }

        public static void ConfigureLightRenderingLayers(Light light, uint mask)
        {
            if (light == null)
            {
                return;
            }

            UniversalAdditionalLightData urpData = light.GetUniversalAdditionalLightData();
            if (urpData == null)
            {
                return;
            }

            RenderingLayerMask target = mask;
            if (urpData.renderingLayers != target)
            {
                urpData.renderingLayers = target;
            }

            if (urpData.customShadowLayers && urpData.shadowRenderingLayers != target)
            {
                urpData.shadowRenderingLayers = target;
            }
        }

        /// <summary>
        /// Configures the player's tactical SpotLight so it illuminates Environment + Characters + Vehicles (excluding FP viewmodels)
        /// and casts crisp, full-resolution soft shadows without shadow-atlas downgrades (#2, #3, #4, #81).
        /// </summary>
        public static void ConfigureFlashlight(Light flashlight)
        {
            if (flashlight == null)
            {
                return;
            }

            ConfigureLightRenderingLayers(flashlight, FlashlightLightMask);
            UniversalAdditionalLightData urpData = flashlight.GetUniversalAdditionalLightData();
            if (urpData != null)
            {
                urpData.softShadowQuality = SoftShadowQuality.High;
                if (Application.isPlaying)
                {
                    urpData.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh;
                }
            }

            flashlight.shadows = LightShadows.Soft;
            flashlight.shadowBias = 0.025f;
            flashlight.shadowNormalBias = 0.18f;
            flashlight.shadowNearPlane = 0.15f;
            flashlight.shadowStrength = 0.88f;
        }

        /// <summary>
        /// Ensures all non-flashlight lights in the active raid scene affect Environment, Characters, Vehicles, and FP Viewmodels
        /// so weapons, characters, and parked vehicles stay naturally lit by Moonlight, Sunlight, Streetlamps, and Interior Lights.
        /// </summary>
        public static void ConfigureAllWorldLightsInActiveScene(Light excludedFlashlight)
        {
            Light[] allLights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            for (int i = 0; i < allLights.Length; i++)
            {
                Light l = allLights[i];
                if (l == null || l == excludedFlashlight)
                {
                    continue;
                }

                if (string.Equals(l.name, "PlayerFlashlight", System.StringComparison.Ordinal))
                {
                    ConfigureFlashlight(l);
                    continue;
                }

                ConfigureLightRenderingLayers(l, WorldLightMask);
            }
        }
    }
}
