using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Display presentation mode for ZSE.
    /// Fullscreen maps to Unity FullScreenMode.FullScreenWindow (borderless native fullscreen);
    /// Windowed opens a resizable desktop window; ExclusiveFullscreen uses FullScreenMode.ExclusiveFullScreen.
    /// </summary>
    public enum GameDisplayMode
    {
        Fullscreen = 0,
        Windowed = 1,
        ExclusiveFullscreen = 2
    }

    public enum GraphicsQualityPreset
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Ultra = 3,
        Custom = 4
    }

    public enum ShadowQualityLevel
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Ultra = 3
    }

    public enum AntiAliasingLevel
    {
        Off = 0,
        Msaa2x = 2,
        Msaa4x = 4
    }

    public enum TextureQualityLevel
    {
        Full = 0,
        Half = 1,
        Quarter = 2
    }

    public enum AnisotropicFilteringMode
    {
        Disable = 0,
        Enable = 1,
        ForceEnable = 2
    }

    public enum LodQualityLevel
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    public enum InputHoldToggleMode
    {
        Hold = 0,
        Toggle = 1
    }

    /// <summary>
    /// Immutable display resolution entry (supports 720p up to 4K UHD / UWQHD / 8K without artificial caps).
    /// </summary>
    public readonly struct DisplayResolutionOption : IEquatable<DisplayResolutionOption>
    {
        public int Width { get; }
        public int Height { get; }
        public string Label { get; }

        public DisplayResolutionOption(int width, int height, string label = null)
        {
            Width = width;
            Height = height;
            Label = string.IsNullOrWhiteSpace(label)
                ? GameSettingsState.FormatResolutionLabel(width, height)
                : label;
        }

        public bool Equals(DisplayResolutionOption other)
        {
            return Width == other.Width && Height == other.Height;
        }

        public override bool Equals(object obj)
        {
            return obj is DisplayResolutionOption other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (Width * 397) ^ Height;
            }
        }

        public override string ToString()
        {
            return Label;
        }
    }

    /// <summary>
    /// Persistent graphics quality settings mapped to URP Forward+ / QualitySettings (8-GB-VRAM guardrail).
    /// Default High matches PC_RPAsset.asset (renderScale 1.0, shadowDistance 110, 4 cascades, MSAA 2x).
    /// Pure deterministic C# with zero UnityEngine dependencies.
    /// </summary>
    public sealed class GraphicsSettingsState
    {
        public const float MinRenderScale = 0.50f;
        public const float MaxRenderScale = 1.00f;
        public const float DefaultRenderScale = 1.00f;

        public GraphicsQualityPreset QualityPreset { get; set; } = GraphicsQualityPreset.High;
        public float RenderScale { get; set; } = DefaultRenderScale;
        public ShadowQualityLevel ShadowQuality { get; set; } = ShadowQualityLevel.High;
        public AntiAliasingLevel AntiAliasing { get; set; } = AntiAliasingLevel.Msaa2x;
        public TextureQualityLevel TextureQuality { get; set; } = TextureQualityLevel.Full;
        public AnisotropicFilteringMode AnisotropicFiltering { get; set; } = AnisotropicFilteringMode.Enable;
        public LodQualityLevel LodQuality { get; set; } = LodQualityLevel.High;

        public static GraphicsSettingsState CreateDefault()
        {
            var state = new GraphicsSettingsState();
            state.ApplyPreset(GraphicsQualityPreset.High);
            return state;
        }

        public void ApplyPreset(GraphicsQualityPreset preset)
        {
            switch (preset)
            {
                case GraphicsQualityPreset.Low:
                    QualityPreset = GraphicsQualityPreset.Low;
                    RenderScale = 0.70f;
                    ShadowQuality = ShadowQualityLevel.Low;
                    AntiAliasing = AntiAliasingLevel.Off;
                    TextureQuality = TextureQualityLevel.Quarter;
                    AnisotropicFiltering = AnisotropicFilteringMode.Disable;
                    LodQuality = LodQualityLevel.Low;
                    break;
                case GraphicsQualityPreset.Medium:
                    QualityPreset = GraphicsQualityPreset.Medium;
                    RenderScale = 0.85f;
                    ShadowQuality = ShadowQualityLevel.Medium;
                    AntiAliasing = AntiAliasingLevel.Off;
                    TextureQuality = TextureQualityLevel.Half;
                    AnisotropicFiltering = AnisotropicFilteringMode.Enable;
                    LodQuality = LodQualityLevel.Medium;
                    break;
                case GraphicsQualityPreset.High:
                    QualityPreset = GraphicsQualityPreset.High;
                    RenderScale = 1.00f;
                    ShadowQuality = ShadowQualityLevel.High;
                    AntiAliasing = AntiAliasingLevel.Msaa2x;
                    TextureQuality = TextureQualityLevel.Full;
                    AnisotropicFiltering = AnisotropicFilteringMode.Enable;
                    LodQuality = LodQualityLevel.High;
                    break;
                case GraphicsQualityPreset.Ultra:
                    QualityPreset = GraphicsQualityPreset.Ultra;
                    RenderScale = 1.00f;
                    ShadowQuality = ShadowQualityLevel.Ultra;
                    AntiAliasing = AntiAliasingLevel.Msaa4x;
                    TextureQuality = TextureQualityLevel.Full;
                    AnisotropicFiltering = AnisotropicFilteringMode.ForceEnable;
                    LodQuality = LodQualityLevel.High;
                    break;
                default:
                    QualityPreset = GraphicsQualityPreset.Custom;
                    break;
            }
        }

        public GraphicsQualityPreset DetectMatchingPreset()
        {
            if (MatchesPresetValues(0.70f, ShadowQualityLevel.Low, AntiAliasingLevel.Off, TextureQualityLevel.Quarter, AnisotropicFilteringMode.Disable, LodQualityLevel.Low))
            {
                return GraphicsQualityPreset.Low;
            }

            if (MatchesPresetValues(0.85f, ShadowQualityLevel.Medium, AntiAliasingLevel.Off, TextureQualityLevel.Half, AnisotropicFilteringMode.Enable, LodQualityLevel.Medium))
            {
                return GraphicsQualityPreset.Medium;
            }

            if (MatchesPresetValues(1.00f, ShadowQualityLevel.High, AntiAliasingLevel.Msaa2x, TextureQualityLevel.Full, AnisotropicFilteringMode.Enable, LodQualityLevel.High))
            {
                return GraphicsQualityPreset.High;
            }

            if (MatchesPresetValues(1.00f, ShadowQualityLevel.Ultra, AntiAliasingLevel.Msaa4x, TextureQualityLevel.Full, AnisotropicFilteringMode.ForceEnable, LodQualityLevel.High))
            {
                return GraphicsQualityPreset.Ultra;
            }

            return GraphicsQualityPreset.Custom;
        }

        public void RefreshPresetFromFields()
        {
            NormalizeIndividualFields();
            QualityPreset = DetectMatchingPreset();
        }

        public void Normalize()
        {
            if (!Enum.IsDefined(typeof(GraphicsQualityPreset), QualityPreset))
            {
                QualityPreset = GraphicsQualityPreset.Custom;
            }

            NormalizeIndividualFields();
            if (QualityPreset != GraphicsQualityPreset.Custom && QualityPreset != DetectMatchingPreset())
            {
                QualityPreset = DetectMatchingPreset();
            }
        }

        private void NormalizeIndividualFields()
        {
            RenderScale = ClampRenderScale(RenderScale);

            if (!Enum.IsDefined(typeof(ShadowQualityLevel), ShadowQuality))
            {
                ShadowQuality = ShadowQualityLevel.High;
            }

            if (AntiAliasing != AntiAliasingLevel.Off &&
                AntiAliasing != AntiAliasingLevel.Msaa2x &&
                AntiAliasing != AntiAliasingLevel.Msaa4x)
            {
                AntiAliasing = AntiAliasingLevel.Msaa2x;
            }

            if (!Enum.IsDefined(typeof(TextureQualityLevel), TextureQuality))
            {
                TextureQuality = TextureQualityLevel.Full;
            }

            if (!Enum.IsDefined(typeof(AnisotropicFilteringMode), AnisotropicFiltering))
            {
                AnisotropicFiltering = AnisotropicFilteringMode.Enable;
            }

            if (!Enum.IsDefined(typeof(LodQualityLevel), LodQuality))
            {
                LodQuality = LodQualityLevel.High;
            }
        }

        public GraphicsSettingsState Clone()
        {
            var copy = new GraphicsSettingsState
            {
                QualityPreset = QualityPreset,
                RenderScale = RenderScale,
                ShadowQuality = ShadowQuality,
                AntiAliasing = AntiAliasing,
                TextureQuality = TextureQuality,
                AnisotropicFiltering = AnisotropicFiltering,
                LodQuality = LodQuality
            };
            copy.Normalize();
            return copy;
        }

        public bool SettingsEqual(GraphicsSettingsState other)
        {
            if (other == null)
            {
                return false;
            }

            return QualityPreset == other.QualityPreset
                   && Math.Abs(RenderScale - other.RenderScale) < 0.005f
                   && ShadowQuality == other.ShadowQuality
                   && AntiAliasing == other.AntiAliasing
                   && TextureQuality == other.TextureQuality
                   && AnisotropicFiltering == other.AnisotropicFiltering
                   && LodQuality == other.LodQuality;
        }

        public static float ClampRenderScale(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return DefaultRenderScale;
            }

            if (value < MinRenderScale) return MinRenderScale;
            if (value > MaxRenderScale) return MaxRenderScale;
            return (float)Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        public static float GetShadowDistance(ShadowQualityLevel level)
        {
            switch (level)
            {
                case ShadowQualityLevel.Low: return 40f;
                case ShadowQualityLevel.Medium: return 70f;
                case ShadowQualityLevel.Ultra: return 150f;
                default: return 110f;
            }
        }

        public static int GetShadowCascadeCount(ShadowQualityLevel level)
        {
            switch (level)
            {
                case ShadowQualityLevel.Low: return 1;
                case ShadowQualityLevel.Medium: return 2;
                default: return 4;
            }
        }

        public static int GetUrpMsaaSampleCount(AntiAliasingLevel level)
        {
            switch (level)
            {
                case AntiAliasingLevel.Msaa2x: return 2;
                case AntiAliasingLevel.Msaa4x: return 4;
                default: return 1;
            }
        }

        public static float GetLodBias(LodQualityLevel level)
        {
            switch (level)
            {
                case LodQualityLevel.Low: return 0.7f;
                case LodQualityLevel.Medium: return 1.0f;
                default: return 1.5f;
            }
        }

        private bool MatchesPresetValues(
            float renderScale,
            ShadowQualityLevel shadow,
            AntiAliasingLevel aa,
            TextureQualityLevel tex,
            AnisotropicFilteringMode aniso,
            LodQualityLevel lod)
        {
            return Math.Abs(RenderScale - renderScale) < 0.005f
                   && ShadowQuality == shadow
                   && AntiAliasing == aa
                   && TextureQuality == tex
                   && AnisotropicFiltering == aniso
                   && LodQuality == lod;
        }
    }

    /// <summary>
    /// Persistent audio settings data model for Master, Effects/SFX, Ambient, Music, and UI volume sliders (0..1),
    /// plus mute flags.
    /// </summary>
    public sealed class AudioSettingsState
    {
        public float MasterVolume { get; set; } = 1.0f;
        public float EffectsVolume { get; set; } = 1.0f;
        public float AmbientVolume { get; set; } = 1.0f;
        public float MusicVolume { get; set; } = 1.0f;
        public float UiVolume { get; set; } = 1.0f;
        public bool Muted { get; set; }
        public bool MuteInBackground { get; set; }

        public float EffectiveMasterGain => Muted ? 0f : ClampUnit(MasterVolume, 1.0f);
        public float EffectiveEffectsGain => Muted ? 0f : ClampUnit(EffectsVolume, 1.0f);
        public float EffectiveAmbientGain => Muted ? 0f : ClampUnit(AmbientVolume, 1.0f);
        public float EffectiveMusicGain => Muted ? 0f : ClampUnit(MusicVolume, 1.0f);
        public float EffectiveUiGain => Muted ? 0f : ClampUnit(UiVolume, 1.0f);

        public static AudioSettingsState CreateDefault()
        {
            return new AudioSettingsState
            {
                MasterVolume = 1.0f,
                EffectsVolume = 1.0f,
                AmbientVolume = 1.0f,
                MusicVolume = 1.0f,
                UiVolume = 1.0f,
                Muted = false,
                MuteInBackground = false
            };
        }

        public void Normalize()
        {
            MasterVolume = ClampUnit(MasterVolume, 1.0f);
            EffectsVolume = ClampUnit(EffectsVolume, 1.0f);
            AmbientVolume = ClampUnit(AmbientVolume, 1.0f);
            MusicVolume = ClampUnit(MusicVolume, 1.0f);
            UiVolume = ClampUnit(UiVolume, 1.0f);
        }

        public AudioSettingsState Clone()
        {
            return new AudioSettingsState
            {
                MasterVolume = MasterVolume,
                EffectsVolume = EffectsVolume,
                AmbientVolume = AmbientVolume,
                MusicVolume = MusicVolume,
                UiVolume = UiVolume,
                Muted = Muted,
                MuteInBackground = MuteInBackground
            };
        }

        public bool SettingsEqual(AudioSettingsState other)
        {
            if (other == null)
            {
                return false;
            }

            return Math.Abs(MasterVolume - other.MasterVolume) < 0.0005f
                   && Math.Abs(EffectsVolume - other.EffectsVolume) < 0.0005f
                   && Math.Abs(AmbientVolume - other.AmbientVolume) < 0.0005f
                   && Math.Abs(MusicVolume - other.MusicVolume) < 0.0005f
                   && Math.Abs(UiVolume - other.UiVolume) < 0.0005f
                   && Muted == other.Muted
                   && MuteInBackground == other.MuteInBackground;
        }

        private static float ClampUnit(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return (float)Math.Round(value, 3, MidpointRounding.AwayFromZero);
        }
    }

    /// <summary>
    /// Persistent player controls settings (BUG-055 + Issue #35):
    /// Mouse sensitivity (0.10..5.00), ADS sensitivity multiplier (0.20..1.50),
    /// Y-axis invert, and Hold/Toggle modes for Sprint, Crouch, ADS, and Lean.
    /// Pure deterministic C# with zero UnityEngine dependencies.
    /// </summary>
    public sealed class ControlsSettingsState
    {
        public const float DefaultMouseSensitivity = 1.0f;
        public const float MinMouseSensitivity = 0.10f;
        public const float MaxMouseSensitivity = 5.00f;

        public const float DefaultAdsSensitivityMultiplier = 1.00f;
        public const float MinAdsSensitivityMultiplier = 0.20f;
        public const float MaxAdsSensitivityMultiplier = 1.50f;

        public float MouseSensitivity { get; set; } = DefaultMouseSensitivity;
        public float AdsSensitivityMultiplier { get; set; } = DefaultAdsSensitivityMultiplier;
        public bool InvertYAxis { get; set; }
        public InputHoldToggleMode SprintMode { get; set; } = InputHoldToggleMode.Hold;
        public InputHoldToggleMode CrouchMode { get; set; } = InputHoldToggleMode.Hold;
        public InputHoldToggleMode AdsMode { get; set; } = InputHoldToggleMode.Hold;
        public InputHoldToggleMode LeanMode { get; set; } = InputHoldToggleMode.Hold;

        public static ControlsSettingsState CreateDefault()
        {
            return new ControlsSettingsState
            {
                MouseSensitivity = DefaultMouseSensitivity,
                AdsSensitivityMultiplier = DefaultAdsSensitivityMultiplier,
                InvertYAxis = false,
                SprintMode = InputHoldToggleMode.Hold,
                CrouchMode = InputHoldToggleMode.Hold,
                AdsMode = InputHoldToggleMode.Hold,
                LeanMode = InputHoldToggleMode.Hold
            };
        }

        public void Normalize()
        {
            MouseSensitivity = ClampMouseSensitivity(MouseSensitivity);
            AdsSensitivityMultiplier = ClampAdsSensitivity(AdsSensitivityMultiplier);
            if (SprintMode != InputHoldToggleMode.Hold && SprintMode != InputHoldToggleMode.Toggle)
            {
                SprintMode = InputHoldToggleMode.Hold;
            }

            if (CrouchMode != InputHoldToggleMode.Hold && CrouchMode != InputHoldToggleMode.Toggle)
            {
                CrouchMode = InputHoldToggleMode.Hold;
            }

            if (AdsMode != InputHoldToggleMode.Hold && AdsMode != InputHoldToggleMode.Toggle)
            {
                AdsMode = InputHoldToggleMode.Hold;
            }

            if (LeanMode != InputHoldToggleMode.Hold && LeanMode != InputHoldToggleMode.Toggle)
            {
                LeanMode = InputHoldToggleMode.Hold;
            }
        }

        public ControlsSettingsState Clone()
        {
            var copy = new ControlsSettingsState
            {
                MouseSensitivity = MouseSensitivity,
                AdsSensitivityMultiplier = AdsSensitivityMultiplier,
                InvertYAxis = InvertYAxis,
                SprintMode = SprintMode,
                CrouchMode = CrouchMode,
                AdsMode = AdsMode,
                LeanMode = LeanMode
            };
            copy.Normalize();
            return copy;
        }

        public bool SettingsEqual(ControlsSettingsState other)
        {
            if (other == null)
            {
                return false;
            }

            return Math.Abs(MouseSensitivity - other.MouseSensitivity) < 0.0005f
                   && Math.Abs(AdsSensitivityMultiplier - other.AdsSensitivityMultiplier) < 0.0005f
                   && InvertYAxis == other.InvertYAxis
                   && SprintMode == other.SprintMode
                   && CrouchMode == other.CrouchMode
                   && AdsMode == other.AdsMode
                   && LeanMode == other.LeanMode;
        }

        public static float ClampMouseSensitivity(float value)
        {
            return ClampRounded(value, DefaultMouseSensitivity, MinMouseSensitivity, MaxMouseSensitivity);
        }

        public static float ClampAdsSensitivity(float value)
        {
            return ClampRounded(value, DefaultAdsSensitivityMultiplier, MinAdsSensitivityMultiplier, MaxAdsSensitivityMultiplier);
        }

        public static bool TryParseMouseSensitivity(string raw, out float normalizedValue)
        {
            return TryParseClampedFloat(raw, DefaultMouseSensitivity, MinMouseSensitivity, MaxMouseSensitivity, out normalizedValue);
        }

        public static bool TryParseAdsSensitivity(string raw, out float normalizedValue)
        {
            return TryParseClampedFloat(raw, DefaultAdsSensitivityMultiplier, MinAdsSensitivityMultiplier, MaxAdsSensitivityMultiplier, out normalizedValue);
        }

        public static string FormatMouseSensitivity(float value)
        {
            return ClampMouseSensitivity(value).ToString("0.00", CultureInfo.InvariantCulture);
        }

        public static string FormatAdsSensitivity(float value)
        {
            return ClampAdsSensitivity(value).ToString("0.00", CultureInfo.InvariantCulture);
        }

        private static float ClampRounded(float value, float fallback, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return fallback;
            }

            if (value < min) return min;
            if (value > max) return max;
            return (float)Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        private static bool TryParseClampedFloat(string raw, float fallback, float min, float max, out float normalizedValue)
        {
            normalizedValue = fallback;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string cleaned = raw.Trim().Replace(',', '.');
            if (!float.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
            {
                return false;
            }

            if (float.IsNaN(parsed) || float.IsInfinity(parsed))
            {
                return false;
            }

            normalizedValue = ClampRounded(parsed, fallback, min, max);
            return true;
        }
    }

    /// <summary>
    /// Persistent gameplay &amp; HUD preferences (FPS counter, crosshair toggle, compact controls hint, compass strip, camera/headbob intensity, HUD scale).
    /// Pure deterministic C# with zero UnityEngine dependencies.
    /// </summary>
    public sealed class GameplaySettingsState
    {
        public const float DefaultCameraBobIntensity = 1.0f;
        public const float HudScaleCompact = 0.90f;
        public const float HudScaleStandard = 1.00f;
        public const float HudScaleLarge = 1.15f;

        public bool ShowFpsCounter { get; set; }
        public bool ShowCrosshair { get; set; } = true;
        public bool ShowControlsHint { get; set; } = false;
        public bool ShowCompassStrip { get; set; } = true;
        public bool ShowContractTracker { get; set; } = true;
        public float CameraBobIntensity { get; set; } = DefaultCameraBobIntensity;
        public float HudScale { get; set; } = HudScaleStandard;

        public static GameplaySettingsState CreateDefault()
        {
            return new GameplaySettingsState
            {
                ShowFpsCounter = false,
                ShowCrosshair = true,
                ShowControlsHint = false,
                ShowCompassStrip = true,
                ShowContractTracker = true,
                CameraBobIntensity = DefaultCameraBobIntensity,
                HudScale = HudScaleStandard
            };
        }

        public void Normalize()
        {
            CameraBobIntensity = ClampCameraBob(CameraBobIntensity);
            HudScale = SnapHudScale(HudScale);
        }

        public GameplaySettingsState Clone()
        {
            var copy = new GameplaySettingsState
            {
                ShowFpsCounter = ShowFpsCounter,
                ShowCrosshair = ShowCrosshair,
                ShowControlsHint = ShowControlsHint,
                ShowCompassStrip = ShowCompassStrip,
                ShowContractTracker = ShowContractTracker,
                CameraBobIntensity = CameraBobIntensity,
                HudScale = HudScale
            };
            copy.Normalize();
            return copy;
        }

        public bool SettingsEqual(GameplaySettingsState other)
        {
            if (other == null)
            {
                return false;
            }

            return ShowFpsCounter == other.ShowFpsCounter
                   && ShowCrosshair == other.ShowCrosshair
                   && ShowControlsHint == other.ShowControlsHint
                   && ShowCompassStrip == other.ShowCompassStrip
                   && ShowContractTracker == other.ShowContractTracker
                   && Math.Abs(CameraBobIntensity - other.CameraBobIntensity) < 0.005f
                   && Math.Abs(HudScale - other.HudScale) < 0.005f;
        }

        public static float ClampCameraBob(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return DefaultCameraBobIntensity;
            }

            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return (float)Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        public static float SnapHudScale(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return HudScaleStandard;
            }

            if (value <= 0.95f) return HudScaleCompact;
            if (value >= 1.075f) return HudScaleLarge;
            return HudScaleStandard;
        }
    }

    /// <summary>
    /// Profile-independent persistent game settings model (Display, Graphics, Audio, Controls, Gameplay &amp; HUD).
    /// Pure deterministic C# with zero UnityEngine dependencies.
    /// </summary>
    public sealed class GameSettingsState
    {
        public const int CurrentSchemaVersion = 2;
        public const int DefaultWindowWidth = 1280;
        public const int DefaultWindowHeight = 720;
        public const int MinWindowWidth = 960;
        public const int MinWindowHeight = 540;
        public const int MaxWindowWidth = 7680;
        public const int MaxWindowHeight = 4320;
        public const float DefaultFieldOfView = 68f;
        public const float MinFieldOfView = 60f;
        public const float MaxFieldOfView = 110f;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public GameDisplayMode DisplayMode { get; set; } = GameDisplayMode.Fullscreen;
        public int WindowWidth { get; set; } = DefaultWindowWidth;
        public int WindowHeight { get; set; } = DefaultWindowHeight;

        /// <summary>
        /// When true in Fullscreen/ExclusiveFullscreen mode (e.g. fresh defaults or legacy v1 saves),
        /// the native monitor resolution (e.g. 3840x2126) is used instead of the 1280x720 window fallback.
        /// Set to false once the player selects an explicit resolution.
        /// </summary>
        public bool UseNativeResolutionInFullscreen { get; set; } = true;
        public bool VSyncEnabled { get; set; } = true;
        public int FpsLimit { get; set; }
        public float FieldOfView { get; set; } = DefaultFieldOfView;

        public GraphicsSettingsState Graphics { get; set; } = GraphicsSettingsState.CreateDefault();
        public AudioSettingsState Audio { get; set; } = AudioSettingsState.CreateDefault();
        public ControlsSettingsState Controls { get; set; } = ControlsSettingsState.CreateDefault();
        public GameplaySettingsState Gameplay { get; set; } = GameplaySettingsState.CreateDefault();

        public static GameSettingsState CreateDefault()
        {
            return new GameSettingsState
            {
                SchemaVersion = CurrentSchemaVersion,
                DisplayMode = GameDisplayMode.Fullscreen,
                WindowWidth = DefaultWindowWidth,
                WindowHeight = DefaultWindowHeight,
                UseNativeResolutionInFullscreen = true,
                VSyncEnabled = true,
                FpsLimit = 0,
                FieldOfView = DefaultFieldOfView,
                Graphics = GraphicsSettingsState.CreateDefault(),
                Audio = AudioSettingsState.CreateDefault(),
                Controls = ControlsSettingsState.CreateDefault(),
                Gameplay = GameplaySettingsState.CreateDefault()
            };
        }

        public static int[] GetSupportedFpsLimits()
        {
            return new[] { 60, 120, 144, 0 };
        }

        public static int NormalizeFpsLimit(int fpsLimit)
        {
            if (fpsLimit <= 0)
            {
                return 0;
            }

            int[] supported = GetSupportedFpsLimits();
            int best = 0;
            int bestDiff = int.MaxValue;
            for (int i = 0; i < supported.Length; i++)
            {
                int candidate = supported[i];
                if (candidate <= 0)
                {
                    continue;
                }

                int diff = Math.Abs(candidate - fpsLimit);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    best = candidate;
                }
            }

            return best;
        }

        public static float ClampFieldOfView(float fovDegrees)
        {
            if (float.IsNaN(fovDegrees) || float.IsInfinity(fovDegrees))
            {
                return DefaultFieldOfView;
            }

            if (fovDegrees < MinFieldOfView) return MinFieldOfView;
            if (fovDegrees > MaxFieldOfView) return MaxFieldOfView;
            return (float)Math.Round(fovDegrees, 0, MidpointRounding.AwayFromZero);
        }

        public static string FormatResolutionLabel(int width, int height)
        {
            string tag = string.Empty;
            if (width == 3840 && height == 2160) tag = " (4K UHD)";
            else if (width == 3440 && height == 1440) tag = " (UWQHD)";
            else if (width == 2560 && height == 1440) tag = " (WQHD)";
            else if (width == 1920 && height == 1080) tag = " (Full HD)";
            else if (width == 1600 && height == 900) tag = " (HD+)";
            else if (width == 1280 && height == 720) tag = " (HD)";
            return string.Format(CultureInfo.InvariantCulture, "{0} × {1}{2}", width, height, tag);
        }

        /// <summary>
        /// Builds a deduplicated, descending-sorted list of selectable resolutions combining standard PC presets
        /// (up to 4K UHD 3840×2160), native OS monitor resolutions (e.g. 3840×2126), and the active saved resolution.
        /// Never artificially caps resolutions at 1080p.
        /// </summary>
        public static List<DisplayResolutionOption> BuildAvailableResolutions(
            IEnumerable<(int width, int height)> nativeResolutions,
            int currentWidth = 0,
            int currentHeight = 0)
        {
            var seen = new HashSet<long>();
            var list = new List<DisplayResolutionOption>(16);

            void TryAdd(int w, int h)
            {
                if (w < MinWindowWidth || h < MinWindowHeight || w > MaxWindowWidth || h > MaxWindowHeight)
                {
                    return;
                }

                long key = ((long)w << 32) | (uint)h;
                if (seen.Add(key))
                {
                    list.Add(new DisplayResolutionOption(w, h));
                }
            }

            // Standard PC presets up to 4K UHD
            TryAdd(3840, 2160);
            TryAdd(3440, 1440);
            TryAdd(2560, 1440);
            TryAdd(1920, 1080);
            TryAdd(1600, 900);
            TryAdd(1280, 720);

            if (nativeResolutions != null)
            {
                foreach ((int w, int h) in nativeResolutions)
                {
                    TryAdd(w, h);
                }
            }

            TryAdd(currentWidth, currentHeight);

            list.Sort((a, b) =>
            {
                long areaA = (long)a.Width * a.Height;
                long areaB = (long)b.Width * b.Height;
                int cmp = areaB.CompareTo(areaA);
                if (cmp != 0) return cmp;
                cmp = b.Width.CompareTo(a.Width);
                if (cmp != 0) return cmp;
                return b.Height.CompareTo(a.Height);
            });

            return list;
        }

        public void SetExplicitResolution(int width, int height)
        {
            WindowWidth = ClampDimension(width, DefaultWindowWidth, MinWindowWidth, MaxWindowWidth);
            WindowHeight = ClampDimension(height, DefaultWindowHeight, MinWindowHeight, MaxWindowHeight);
            UseNativeResolutionInFullscreen = false;
        }

        public void Normalize()
        {
            if (SchemaVersion < 1)
            {
                SchemaVersion = CurrentSchemaVersion;
            }

            if (DisplayMode != GameDisplayMode.Fullscreen &&
                DisplayMode != GameDisplayMode.Windowed &&
                DisplayMode != GameDisplayMode.ExclusiveFullscreen)
            {
                DisplayMode = GameDisplayMode.Fullscreen;
            }

            WindowWidth = ClampDimension(WindowWidth, DefaultWindowWidth, MinWindowWidth, MaxWindowWidth);
            WindowHeight = ClampDimension(WindowHeight, DefaultWindowHeight, MinWindowHeight, MaxWindowHeight);
            FpsLimit = NormalizeFpsLimit(FpsLimit);
            FieldOfView = ClampFieldOfView(FieldOfView);

            if (Graphics == null)
            {
                Graphics = GraphicsSettingsState.CreateDefault();
            }
            else
            {
                Graphics.Normalize();
            }

            if (Audio == null)
            {
                Audio = AudioSettingsState.CreateDefault();
            }
            else
            {
                Audio.Normalize();
            }

            if (Controls == null)
            {
                Controls = ControlsSettingsState.CreateDefault();
            }
            else
            {
                Controls.Normalize();
            }

            if (Gameplay == null)
            {
                Gameplay = GameplaySettingsState.CreateDefault();
            }
            else
            {
                Gameplay.Normalize();
            }
        }

        public GameSettingsState Clone()
        {
            var copy = new GameSettingsState
            {
                SchemaVersion = SchemaVersion,
                DisplayMode = DisplayMode,
                WindowWidth = WindowWidth,
                WindowHeight = WindowHeight,
                UseNativeResolutionInFullscreen = UseNativeResolutionInFullscreen,
                VSyncEnabled = VSyncEnabled,
                FpsLimit = FpsLimit,
                FieldOfView = FieldOfView,
                Graphics = Graphics != null ? Graphics.Clone() : GraphicsSettingsState.CreateDefault(),
                Audio = Audio != null ? Audio.Clone() : AudioSettingsState.CreateDefault(),
                Controls = Controls != null ? Controls.Clone() : ControlsSettingsState.CreateDefault(),
                Gameplay = Gameplay != null ? Gameplay.Clone() : GameplaySettingsState.CreateDefault()
            };
            copy.Normalize();
            return copy;
        }

        public bool SettingsEqual(GameSettingsState other)
        {
            if (other == null)
            {
                return false;
            }

            return DisplayMode == other.DisplayMode
                   && WindowWidth == other.WindowWidth
                   && WindowHeight == other.WindowHeight
                   && UseNativeResolutionInFullscreen == other.UseNativeResolutionInFullscreen
                   && VSyncEnabled == other.VSyncEnabled
                   && FpsLimit == other.FpsLimit
                   && Math.Abs(FieldOfView - other.FieldOfView) < 0.01f
                   && (Graphics == null ? other.Graphics == null : Graphics.SettingsEqual(other.Graphics))
                   && (Audio == null ? other.Audio == null : Audio.SettingsEqual(other.Audio))
                   && (Controls == null ? other.Controls == null : Controls.SettingsEqual(other.Controls))
                   && (Gameplay == null ? other.Gameplay == null : Gameplay.SettingsEqual(other.Gameplay));
        }

        /// <summary>
        /// Computes a safe desktop-fitting window size while respecting aspect ratio when shrinking
        /// for smaller displays. Leaves comfortable margin for Windows titlebar and taskbar (~92% desktop max).
        /// </summary>
        public static void ComputeClampedWindowSize(
            int requestedWidth,
            int requestedHeight,
            int desktopWidth,
            int desktopHeight,
            out int finalWidth,
            out int finalHeight)
        {
            int w = ClampDimension(requestedWidth, DefaultWindowWidth, MinWindowWidth, MaxWindowWidth);
            int h = ClampDimension(requestedHeight, DefaultWindowHeight, MinWindowHeight, MaxWindowHeight);

            if (desktopWidth >= 640 && desktopHeight >= 360)
            {
                int maxW = Math.Max(640, (int)Math.Floor(desktopWidth * 0.92));
                int maxH = Math.Max(360, (int)Math.Floor(desktopHeight * 0.90));

                if (w > maxW || h > maxH)
                {
                    double aspect = w > 0 && h > 0 ? (double)w / h : (16.0 / 9.0);
                    double scaleW = (double)maxW / w;
                    double scaleH = (double)maxH / h;
                    double scale = Math.Min(scaleW, scaleH);
                    w = Math.Max(640, (int)Math.Floor(w * scale));
                    h = Math.Max(360, (int)Math.Round(w / aspect));
                    if (h > maxH)
                    {
                        h = maxH;
                        w = Math.Max(640, (int)Math.Round(h * aspect));
                    }
                }
            }

            // Keep even pixel counts for crisp DPI/swapchain presentation
            w = (w / 2) * 2;
            h = (h / 2) * 2;

            finalWidth = Math.Max(640, w);
            finalHeight = Math.Max(360, h);
        }

        /// <summary>
        /// Resolves native fullscreen resolution with a safe 16:9 fallback when display info is unavailable.
        /// </summary>
        public static void ComputeFullscreenSize(
            int desktopWidth,
            int desktopHeight,
            out int finalWidth,
            out int finalHeight)
        {
            if (desktopWidth >= 640 && desktopHeight >= 360)
            {
                finalWidth = Math.Min(desktopWidth, MaxWindowWidth);
                finalHeight = Math.Min(desktopHeight, MaxWindowHeight);
                return;
            }

            finalWidth = 1920;
            finalHeight = 1080;
        }

        /// <summary>
        /// Resolves final target resolution for DisplaySettingsApplier across all display modes.
        /// Supports 4K (3840x2160) and native desktop sizes (e.g. 3840x2126) without capping at 1080p.
        /// </summary>
        public static void ResolveTargetResolution(
            GameSettingsState settings,
            int desktopWidth,
            int desktopHeight,
            out int finalWidth,
            out int finalHeight)
        {
            GameSettingsState effective = settings ?? CreateDefault();
            if (effective.DisplayMode == GameDisplayMode.Windowed)
            {
                ComputeClampedWindowSize(
                    effective.WindowWidth,
                    effective.WindowHeight,
                    desktopWidth,
                    desktopHeight,
                    out finalWidth,
                    out finalHeight);
                return;
            }

            if (effective.UseNativeResolutionInFullscreen)
            {
                ComputeFullscreenSize(desktopWidth, desktopHeight, out finalWidth, out finalHeight);
                return;
            }

            finalWidth = ClampDimension(effective.WindowWidth, DefaultWindowWidth, MinWindowWidth, MaxWindowWidth);
            finalHeight = ClampDimension(effective.WindowHeight, DefaultWindowHeight, MinWindowHeight, MaxWindowHeight);
        }

        private static int ClampDimension(int value, int fallback, int min, int max)
        {
            if (value <= 0)
            {
                return fallback;
            }

            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
