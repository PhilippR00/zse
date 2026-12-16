using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Immutable result describing how a <see cref="GameSettingsState"/> display configuration
    /// was resolved and whether Screen.SetResolution was invoked on the live OS window.
    /// </summary>
    public readonly struct DisplayApplyOutcome
    {
        public FullScreenMode FullScreenMode { get; }
        public int Width { get; }
        public int Height { get; }
        public bool AppliedToScreen { get; }

        public DisplayApplyOutcome(FullScreenMode fullScreenMode, int width, int height, bool appliedToScreen)
        {
            FullScreenMode = fullScreenMode;
            Width = width;
            Height = height;
            AppliedToScreen = appliedToScreen;
        }
    }

    /// <summary>
    /// Stateless Unity display-mode applier translating <see cref="GameSettingsState"/> into
    /// native FullScreenWindow or desktop-clamped 16:9 Windowed mode.
    /// </summary>
    public static class DisplaySettingsApplier
    {
        public static DisplayApplyOutcome ComputeApplyRequest(
            GameSettingsState settings,
            int desktopWidth,
            int desktopHeight)
        {
            GameSettingsState effective = settings != null ? settings.Clone() : GameSettingsState.CreateDefault();
            if (effective.DisplayMode == GameDisplayMode.Windowed)
            {
                GameSettingsState.ComputeClampedWindowSize(
                    effective.WindowWidth,
                    effective.WindowHeight,
                    desktopWidth,
                    desktopHeight,
                    out int winW,
                    out int winH);
                return new DisplayApplyOutcome(FullScreenMode.Windowed, winW, winH, appliedToScreen: false);
            }

            GameSettingsState.ComputeFullscreenSize(
                desktopWidth,
                desktopHeight,
                out int fullW,
                out int fullH);
            return new DisplayApplyOutcome(FullScreenMode.FullScreenWindow, fullW, fullH, appliedToScreen: false);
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

            return new DisplayApplyOutcome(plan.FullScreenMode, plan.Width, plan.Height, appliedToScreen: shouldInvokeScreen);
        }

        private static void GetDesktopDimensions(out int width, out int height)
        {
            width = 0;
            height = 0;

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
    }
}
