using System;
using System.Globalization;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Display presentation mode for ZSE.
    /// Fullscreen maps to Unity FullScreenMode.FullScreenWindow (borderless native fullscreen);
    /// Windowed opens a resizable 16:9 desktop window.
    /// </summary>
    public enum GameDisplayMode
    {
        Fullscreen = 0,
        Windowed = 1
    }

    /// <summary>
    /// Persistent audio settings data model for Master, Effects/Sounds, Ambient and Music volume sliders (0..1).
    /// </summary>
    public sealed class AudioSettingsState
    {
        public float MasterVolume { get; set; } = 1.0f;
        public float EffectsVolume { get; set; } = 1.0f;
        public float AmbientVolume { get; set; } = 1.0f;
        public float MusicVolume { get; set; } = 1.0f;
        public bool Muted { get; set; }

        public float EffectiveMasterGain => Muted ? 0f : ClampUnit(MasterVolume, 1.0f);
        public float EffectiveEffectsGain => Muted ? 0f : ClampUnit(EffectsVolume, 1.0f);
        public float EffectiveMusicGain => Muted ? 0f : ClampUnit(MusicVolume, 1.0f);

        public static AudioSettingsState CreateDefault()
        {
            return new AudioSettingsState
            {
                MasterVolume = 1.0f,
                EffectsVolume = 1.0f,
                AmbientVolume = 1.0f,
                MusicVolume = 1.0f,
                Muted = false
            };
        }

        public void Normalize()
        {
            MasterVolume = ClampUnit(MasterVolume, 1.0f);
            EffectsVolume = ClampUnit(EffectsVolume, 1.0f);
            AmbientVolume = ClampUnit(AmbientVolume, 1.0f);
            MusicVolume = ClampUnit(MusicVolume, 1.0f);
        }

        public AudioSettingsState Clone()
        {
            return new AudioSettingsState
            {
                MasterVolume = MasterVolume,
                EffectsVolume = EffectsVolume,
                AmbientVolume = AmbientVolume,
                MusicVolume = MusicVolume,
                Muted = Muted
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
                   && Muted == other.Muted;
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
    /// Persistent player controls settings (BUG-055: Mouse sensitivity multiplier, default 1.00, range 0.10..5.00).
    /// Pure deterministic C# with zero UnityEngine dependencies.
    /// </summary>
    public sealed class ControlsSettingsState
    {
        public const float DefaultMouseSensitivity = 1.0f;
        public const float MinMouseSensitivity = 0.10f;
        public const float MaxMouseSensitivity = 5.00f;

        public float MouseSensitivity { get; set; } = DefaultMouseSensitivity;

        public static ControlsSettingsState CreateDefault()
        {
            return new ControlsSettingsState
            {
                MouseSensitivity = DefaultMouseSensitivity
            };
        }

        public void Normalize()
        {
            MouseSensitivity = ClampMouseSensitivity(MouseSensitivity);
        }

        public ControlsSettingsState Clone()
        {
            return new ControlsSettingsState
            {
                MouseSensitivity = ClampMouseSensitivity(MouseSensitivity)
            };
        }

        public bool SettingsEqual(ControlsSettingsState other)
        {
            if (other == null)
            {
                return false;
            }

            return Math.Abs(MouseSensitivity - other.MouseSensitivity) < 0.0005f;
        }

        public static float ClampMouseSensitivity(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return DefaultMouseSensitivity;
            }

            if (value < MinMouseSensitivity) return MinMouseSensitivity;
            if (value > MaxMouseSensitivity) return MaxMouseSensitivity;
            return (float)Math.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        public static bool TryParseMouseSensitivity(string raw, out float normalizedValue)
        {
            normalizedValue = DefaultMouseSensitivity;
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

            normalizedValue = ClampMouseSensitivity(parsed);
            return true;
        }

        public static string FormatMouseSensitivity(float value)
        {
            return ClampMouseSensitivity(value).ToString("0.00", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Profile-independent persistent game settings model (Graphics display mode, Audio sliders, Controls).
    /// Pure deterministic C# with zero UnityEngine dependencies.
    /// </summary>
    public sealed class GameSettingsState
    {
        public const int CurrentSchemaVersion = 1;
        public const int DefaultWindowWidth = 1280;
        public const int DefaultWindowHeight = 720;
        public const int MinWindowWidth = 960;
        public const int MinWindowHeight = 540;
        public const int MaxWindowWidth = 7680;
        public const int MaxWindowHeight = 4320;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public GameDisplayMode DisplayMode { get; set; } = GameDisplayMode.Fullscreen;
        public int WindowWidth { get; set; } = DefaultWindowWidth;
        public int WindowHeight { get; set; } = DefaultWindowHeight;
        public AudioSettingsState Audio { get; set; } = AudioSettingsState.CreateDefault();
        public ControlsSettingsState Controls { get; set; } = ControlsSettingsState.CreateDefault();

        public static GameSettingsState CreateDefault()
        {
            return new GameSettingsState
            {
                SchemaVersion = CurrentSchemaVersion,
                DisplayMode = GameDisplayMode.Fullscreen,
                WindowWidth = DefaultWindowWidth,
                WindowHeight = DefaultWindowHeight,
                Audio = AudioSettingsState.CreateDefault(),
                Controls = ControlsSettingsState.CreateDefault()
            };
        }

        public void Normalize()
        {
            if (SchemaVersion < 1)
            {
                SchemaVersion = CurrentSchemaVersion;
            }

            if (DisplayMode != GameDisplayMode.Fullscreen && DisplayMode != GameDisplayMode.Windowed)
            {
                DisplayMode = GameDisplayMode.Fullscreen;
            }

            WindowWidth = ClampDimension(WindowWidth, DefaultWindowWidth, MinWindowWidth, MaxWindowWidth);
            WindowHeight = ClampDimension(WindowHeight, DefaultWindowHeight, MinWindowHeight, MaxWindowHeight);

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
        }

        public GameSettingsState Clone()
        {
            var copy = new GameSettingsState
            {
                SchemaVersion = SchemaVersion,
                DisplayMode = DisplayMode,
                WindowWidth = WindowWidth,
                WindowHeight = WindowHeight,
                Audio = Audio != null ? Audio.Clone() : AudioSettingsState.CreateDefault(),
                Controls = Controls != null ? Controls.Clone() : ControlsSettingsState.CreateDefault()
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
                   && (Audio == null
                       ? other.Audio == null
                       : Audio.SettingsEqual(other.Audio))
                   && (Controls == null
                       ? other.Controls == null
                       : Controls.SettingsEqual(other.Controls));
        }

        /// <summary>
        /// Computes a safe desktop-fitting window size while respecting 16:9 aspect ratio when shrinking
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
