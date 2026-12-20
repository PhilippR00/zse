using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Immutable result describing how a <see cref="GameSettingsState"/> display and graphics configuration
    /// was resolved and applied to Screen, QualitySettings, Application.targetFrameRate, and URP Forward+.
    /// </summary>
    public readonly struct DisplayApplyOutcome
    {
        public FullScreenMode FullScreenMode { get; }
        public int Width { get; }
        public int Height { get; }
        public bool AppliedToScreen { get; }
        public bool VSyncEnabled { get; }
        public int TargetFrameRate { get; }
        public float FieldOfView { get; }
        public GraphicsQualityPreset GraphicsPreset { get; }
        public float RenderScale { get; }
        public float ShadowDistance { get; }
        public int ShadowCascades { get; }
        public int MsaaSampleCount { get; }
        public int TextureMipmapLimit { get; }
        public UnityEngine.AnisotropicFiltering AnisotropicFiltering { get; }
        public float LodBias { get; }
        public bool AppliedGraphicsToPipeline { get; }

        public DisplayApplyOutcome(FullScreenMode fullScreenMode, int width, int height, bool appliedToScreen)
            : this(
                fullScreenMode,
                width,
                height,
                appliedToScreen,
                vSyncEnabled: true,
                targetFrameRate: -1,
                fieldOfView: GameSettingsState.DefaultFieldOfView,
                graphicsPreset: GraphicsQualityPreset.High,
                renderScale: GraphicsSettingsState.DefaultRenderScale,
                shadowDistance: GraphicsSettingsState.GetShadowDistance(ShadowQualityLevel.High),
                shadowCascades: GraphicsSettingsState.GetShadowCascadeCount(ShadowQualityLevel.High),
                msaaSampleCount: GraphicsSettingsState.GetUrpMsaaSampleCount(AntiAliasingLevel.Msaa2x),
                textureMipmapLimit: (int)TextureQualityLevel.Full,
                anisotropicFiltering: UnityEngine.AnisotropicFiltering.Enable,
                lodBias: GraphicsSettingsState.GetLodBias(LodQualityLevel.High),
                appliedGraphicsToPipeline: false)
        {
        }

        public DisplayApplyOutcome(
            FullScreenMode fullScreenMode,
            int width,
            int height,
            bool appliedToScreen,
            bool vSyncEnabled,
            int targetFrameRate,
            float fieldOfView,
            GraphicsQualityPreset graphicsPreset,
            float renderScale,
            float shadowDistance,
            int shadowCascades,
            int msaaSampleCount,
            int textureMipmapLimit,
            UnityEngine.AnisotropicFiltering anisotropicFiltering,
            float lodBias,
            bool appliedGraphicsToPipeline)
        {
            FullScreenMode = fullScreenMode;
            Width = width;
            Height = height;
            AppliedToScreen = appliedToScreen;
            VSyncEnabled = vSyncEnabled;
            TargetFrameRate = targetFrameRate;
            FieldOfView = fieldOfView;
            GraphicsPreset = graphicsPreset;
            RenderScale = renderScale;
            ShadowDistance = shadowDistance;
            ShadowCascades = shadowCascades;
            MsaaSampleCount = msaaSampleCount;
            TextureMipmapLimit = textureMipmapLimit;
            AnisotropicFiltering = anisotropicFiltering;
            LodBias = lodBias;
            AppliedGraphicsToPipeline = appliedGraphicsToPipeline;
        }
    }

    /// <summary>
    /// Stateless Unity display &amp; URP graphics applier translating <see cref="GameSettingsState"/> into
    /// FullScreenWindow / ExclusiveFullScreen / Windowed (up to 4K+ without capping), VSync, FPS limit,
    /// and URP Forward+ quality controls (8-GB-VRAM guardrail).
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public static class DisplaySettingsApplier
    {
        public static FullScreenMode MapDisplayMode(GameDisplayMode mode)
        {
            switch (mode)
            {
                case GameDisplayMode.Windowed:
                    return FullScreenMode.Windowed;
                case GameDisplayMode.ExclusiveFullscreen:
                    return FullScreenMode.ExclusiveFullScreen;
                default:
                    return FullScreenMode.FullScreenWindow;
            }
        }

        public static UnityEngine.AnisotropicFiltering MapAnisotropicFiltering(AnisotropicFilteringMode mode)
        {
            switch (mode)
            {
                case AnisotropicFilteringMode.Disable:
                    return UnityEngine.AnisotropicFiltering.Disable;
                case AnisotropicFilteringMode.ForceEnable:
                    return UnityEngine.AnisotropicFiltering.ForceEnable;
                default:
                    return UnityEngine.AnisotropicFiltering.Enable;
            }
        }

        public static List<DisplayResolutionOption> GetAvailableResolutions(int currentWidth = 0, int currentHeight = 0)
        {
            var nativeList = new List<(int width, int height)>(16);

            Resolution[] screenResolutions = Screen.resolutions;
            if (screenResolutions != null)
            {
                for (int i = 0; i < screenResolutions.Length; i++)
                {
                    Resolution r = screenResolutions[i];
                    if (r.width >= GameSettingsState.MinWindowWidth && r.height >= GameSettingsState.MinWindowHeight)
                    {
                        nativeList.Add((r.width, r.height));
                    }
                }
            }

            if (Display.main != null && Display.main.systemWidth >= GameSettingsState.MinWindowWidth && Display.main.systemHeight >= GameSettingsState.MinWindowHeight)
            {
                nativeList.Add((Display.main.systemWidth, Display.main.systemHeight));
            }

            Resolution current = Screen.currentResolution;
            if (current.width >= GameSettingsState.MinWindowWidth && current.height >= GameSettingsState.MinWindowHeight)
            {
                nativeList.Add((current.width, current.height));
            }

            return GameSettingsState.BuildAvailableResolutions(nativeList, currentWidth, currentHeight);
        }

        public static void GetDesktopDimensions(out int width, out int height)
        {
            if (Display.main != null && Display.main.systemWidth >= 640 && Display.main.systemHeight >= 360)
            {
                width = Display.main.systemWidth;
                height = Display.main.systemHeight;
                return;
            }

            Resolution current = Screen.currentResolution;
            if (current.width >= 640 && current.height >= 360)
            {
                width = current.width;
                height = current.height;
                return;
            }

            width = 1920;
            height = 1080;
        }

        public static DisplayApplyOutcome ComputeApplyRequest(
            GameSettingsState settings,
            int desktopWidth,
            int desktopHeight)
        {
            GameSettingsState effective = settings != null ? settings.Clone() : GameSettingsState.CreateDefault();
            effective.Normalize();
            GraphicsSettingsState gfx = effective.Graphics ?? GraphicsSettingsState.CreateDefault();

            GameSettingsState.ResolveTargetResolution(effective, desktopWidth, desktopHeight, out int finalW, out int finalH);
            FullScreenMode mode = MapDisplayMode(effective.DisplayMode);
            int targetFps = effective.VSyncEnabled ? -1 : (effective.FpsLimit > 0 ? effective.FpsLimit : -1);

            return new DisplayApplyOutcome(
                mode,
                finalW,
                finalH,
                appliedToScreen: false,
                vSyncEnabled: effective.VSyncEnabled,
                targetFrameRate: targetFps,
                fieldOfView: effective.FieldOfView,
                graphicsPreset: gfx.QualityPreset,
                renderScale: gfx.RenderScale,
                shadowDistance: GraphicsSettingsState.GetShadowDistance(gfx.ShadowQuality),
                shadowCascades: GraphicsSettingsState.GetShadowCascadeCount(gfx.ShadowQuality),
                msaaSampleCount: GraphicsSettingsState.GetUrpMsaaSampleCount(gfx.AntiAliasing),
                textureMipmapLimit: (int)gfx.TextureQuality,
                anisotropicFiltering: MapAnisotropicFiltering(gfx.AnisotropicFiltering),
                lodBias: GraphicsSettingsState.GetLodBias(gfx.LodQuality),
                appliedGraphicsToPipeline: false);
        }

        public static DisplayApplyOutcome Apply(GameSettingsState settings, bool allowScreenApiCall = true)
        {
            GetDesktopDimensions(out int desktopW, out int desktopH);
            DisplayApplyOutcome plan = ComputeApplyRequest(settings, desktopW, desktopH);

            bool shouldInvokeScreen = allowScreenApiCall && !Application.isBatchMode && !Application.isEditor;
            if (shouldInvokeScreen)
            {
                Screen.SetResolution(plan.Width, plan.Height, plan.FullScreenMode);
            }

            bool appliedGraphics = ApplyGraphicsAndFrameRate(plan);

            return new DisplayApplyOutcome(
                plan.FullScreenMode,
                plan.Width,
                plan.Height,
                appliedToScreen: shouldInvokeScreen,
                vSyncEnabled: plan.VSyncEnabled,
                targetFrameRate: plan.TargetFrameRate,
                fieldOfView: plan.FieldOfView,
                graphicsPreset: plan.GraphicsPreset,
                renderScale: plan.RenderScale,
                shadowDistance: plan.ShadowDistance,
                shadowCascades: plan.ShadowCascades,
                msaaSampleCount: plan.MsaaSampleCount,
                textureMipmapLimit: plan.TextureMipmapLimit,
                anisotropicFiltering: plan.AnisotropicFiltering,
                lodBias: plan.LodBias,
                appliedGraphicsToPipeline: appliedGraphics);
        }

        private static bool ApplyGraphicsAndFrameRate(DisplayApplyOutcome plan)
        {
            int targetVSync = plan.VSyncEnabled ? 1 : 0;
            if (QualitySettings.vSyncCount != targetVSync)
            {
                QualitySettings.vSyncCount = targetVSync;
            }

            if (Application.targetFrameRate != plan.TargetFrameRate)
            {
                Application.targetFrameRate = plan.TargetFrameRate;
            }

            if (QualitySettings.globalTextureMipmapLimit != plan.TextureMipmapLimit)
            {
                QualitySettings.globalTextureMipmapLimit = plan.TextureMipmapLimit;
            }

            if (QualitySettings.anisotropicFiltering != plan.AnisotropicFiltering)
            {
                QualitySettings.anisotropicFiltering = plan.AnisotropicFiltering;
            }

            if (Mathf.Abs(QualitySettings.lodBias - plan.LodBias) > 0.005f)
            {
                QualitySettings.lodBias = plan.LodBias;
            }

            UniversalRenderPipelineAsset urp = QualitySettings.renderPipeline as UniversalRenderPipelineAsset
                                               ?? GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null)
            {
                return false;
            }

            if (Mathf.Abs(urp.renderScale - plan.RenderScale) > 0.005f)
            {
                urp.renderScale = plan.RenderScale;
            }

            if (Mathf.Abs(urp.shadowDistance - plan.ShadowDistance) > 0.5f)
            {
                urp.shadowDistance = plan.ShadowDistance;
            }

            if (urp.shadowCascadeCount != plan.ShadowCascades)
            {
                urp.shadowCascadeCount = plan.ShadowCascades;
            }

            if (urp.msaaSampleCount != plan.MsaaSampleCount)
            {
                urp.msaaSampleCount = plan.MsaaSampleCount;
            }

            return true;
        }
    }
}
