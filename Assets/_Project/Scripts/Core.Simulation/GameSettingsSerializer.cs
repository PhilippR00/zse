using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Deterministic, zero-dependency JSON serializer for <see cref="GameSettingsState"/>.
    /// 100% backward-compatible with legacy v1 settings.json files (missing sections/keys receive clean defaults).
    /// Compatible with .NET Standard 2.1 (Unity 6.7 LTS) and .NET 10 (Tests.Headless).
    /// </summary>
    public static class GameSettingsSerializer
    {
        public static string Serialize(GameSettingsState settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            GameSettingsState normalized = settings.Clone();
            var sb = new StringBuilder(640);
            sb.Append("{\n");
            SimpleJsonCodec.WriteIntProperty(sb, "schemaVersion", normalized.SchemaVersion, 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "displayMode", FormatDisplayMode(normalized.DisplayMode), 1, trailingComma: true);
            SimpleJsonCodec.WriteIntProperty(sb, "windowWidth", normalized.WindowWidth, 1, trailingComma: true);
            SimpleJsonCodec.WriteIntProperty(sb, "windowHeight", normalized.WindowHeight, 1, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "useNativeResolutionInFullscreen", normalized.UseNativeResolutionInFullscreen, 1, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "vSyncEnabled", normalized.VSyncEnabled, 1, trailingComma: true);
            SimpleJsonCodec.WriteIntProperty(sb, "fpsLimit", normalized.FpsLimit, 1, trailingComma: true);
            WriteFloatProperty(sb, "fieldOfView", normalized.FieldOfView, 1, trailingComma: true);

            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("\"graphics\": {\n");
            SimpleJsonCodec.WriteStringProperty(sb, "qualityPreset", normalized.Graphics.QualityPreset.ToString(), 2, trailingComma: true);
            WriteFloatProperty(sb, "renderScale", normalized.Graphics.RenderScale, 2, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "shadowQuality", normalized.Graphics.ShadowQuality.ToString(), 2, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "antiAliasing", FormatAntiAliasing(normalized.Graphics.AntiAliasing), 2, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "textureQuality", normalized.Graphics.TextureQuality.ToString(), 2, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "anisotropicFiltering", normalized.Graphics.AnisotropicFiltering.ToString(), 2, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "lodQuality", normalized.Graphics.LodQuality.ToString(), 2, trailingComma: false);
            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("},\n");

            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("\"audio\": {\n");
            WriteFloatProperty(sb, "masterVolume", normalized.Audio.MasterVolume, 2, trailingComma: true);
            WriteFloatProperty(sb, "effectsVolume", normalized.Audio.EffectsVolume, 2, trailingComma: true);
            WriteFloatProperty(sb, "ambientVolume", normalized.Audio.AmbientVolume, 2, trailingComma: true);
            WriteFloatProperty(sb, "musicVolume", normalized.Audio.MusicVolume, 2, trailingComma: true);
            WriteFloatProperty(sb, "uiVolume", normalized.Audio.UiVolume, 2, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "muted", normalized.Audio.Muted, 2, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "muteInBackground", normalized.Audio.MuteInBackground, 2, trailingComma: false);
            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("},\n");

            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("\"controls\": {\n");
            WriteFloatProperty(sb, "mouseSensitivity", normalized.Controls.MouseSensitivity, 2, trailingComma: true);
            WriteFloatProperty(sb, "adsSensitivityMultiplier", normalized.Controls.AdsSensitivityMultiplier, 2, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "invertYAxis", normalized.Controls.InvertYAxis, 2, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "sprintMode", normalized.Controls.SprintMode.ToString(), 2, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "crouchMode", normalized.Controls.CrouchMode.ToString(), 2, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "adsMode", normalized.Controls.AdsMode.ToString(), 2, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "leanMode", normalized.Controls.LeanMode.ToString(), 2, trailingComma: false);
            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("},\n");

            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("\"gameplay\": {\n");
            SimpleJsonCodec.WriteBoolProperty(sb, "showFpsCounter", normalized.Gameplay.ShowFpsCounter, 2, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "showCrosshair", normalized.Gameplay.ShowCrosshair, 2, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "showControlsHint", normalized.Gameplay.ShowControlsHint, 2, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "showCompassStrip", normalized.Gameplay.ShowCompassStrip, 2, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "showContractTracker", normalized.Gameplay.ShowContractTracker, 2, trailingComma: true);
            WriteFloatProperty(sb, "cameraBobIntensity", normalized.Gameplay.CameraBobIntensity, 2, trailingComma: true);
            WriteFloatProperty(sb, "hudScale", normalized.Gameplay.HudScale, 2, trailingComma: false);
            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("}\n");

            sb.Append("}\n");
            return sb.ToString();
        }

        public static GameSettingsState Deserialize(string json)
        {
            if (!TryDeserialize(json, out GameSettingsState settings, out string error))
            {
                throw new FormatException(error);
            }

            return settings;
        }

        public static GameSettingsState DeserializeOrDefault(string json)
        {
            return TryDeserialize(json, out GameSettingsState settings, out _)
                ? settings
                : GameSettingsState.CreateDefault();
        }

        public static bool TryDeserialize(string json, out GameSettingsState settings, out string error)
        {
            settings = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Settings JSON is null or empty.";
                return false;
            }

            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out string parseError))
            {
                error = "Invalid settings JSON: " + parseError;
                return false;
            }

            GameSettingsState parsed = GameSettingsState.CreateDefault();

            if (SimpleJsonCodec.TryGetInt(root, "schemaVersion", out int schemaVersion))
            {
                parsed.SchemaVersion = schemaVersion;
            }

            if (SimpleJsonCodec.TryGetString(root, "displayMode", out string modeStr))
            {
                parsed.DisplayMode = ParseDisplayMode(modeStr);
            }
            else if (SimpleJsonCodec.TryGetInt(root, "displayMode", out int modeInt))
            {
                if (modeInt == (int)GameDisplayMode.Windowed) parsed.DisplayMode = GameDisplayMode.Windowed;
                else if (modeInt == (int)GameDisplayMode.ExclusiveFullscreen) parsed.DisplayMode = GameDisplayMode.ExclusiveFullscreen;
                else parsed.DisplayMode = GameDisplayMode.Fullscreen;
            }

            if (SimpleJsonCodec.TryGetInt(root, "windowWidth", out int width))
            {
                parsed.WindowWidth = width;
            }

            if (SimpleJsonCodec.TryGetInt(root, "windowHeight", out int height))
            {
                parsed.WindowHeight = height;
            }

            if (SimpleJsonCodec.TryGetBool(root, "useNativeResolutionInFullscreen", out bool useNative))
            {
                parsed.UseNativeResolutionInFullscreen = useNative;
            }

            if (SimpleJsonCodec.TryGetBool(root, "vSyncEnabled", out bool vSync))
            {
                parsed.VSyncEnabled = vSync;
            }

            if (SimpleJsonCodec.TryGetInt(root, "fpsLimit", out int fpsLimit))
            {
                parsed.FpsLimit = fpsLimit;
            }

            if (SimpleJsonCodec.TryGetFloat(root, "fieldOfView", out float fov))
            {
                parsed.FieldOfView = fov;
            }

            if (SimpleJsonCodec.TryGetObject(root, "graphics", out Dictionary<string, object> graphicsObj) && graphicsObj != null)
            {
                if (SimpleJsonCodec.TryGetFloat(graphicsObj, "renderScale", out float renderScale))
                {
                    parsed.Graphics.RenderScale = renderScale;
                }

                if (TryGetEnum(graphicsObj, "shadowQuality", out ShadowQualityLevel shadowQuality))
                {
                    parsed.Graphics.ShadowQuality = shadowQuality;
                }

                if (SimpleJsonCodec.TryGetString(graphicsObj, "antiAliasing", out string aaStr))
                {
                    parsed.Graphics.AntiAliasing = ParseAntiAliasing(aaStr);
                }
                else if (SimpleJsonCodec.TryGetInt(graphicsObj, "antiAliasing", out int aaInt))
                {
                    parsed.Graphics.AntiAliasing = aaInt >= 4
                        ? AntiAliasingLevel.Msaa4x
                        : (aaInt >= 2 ? AntiAliasingLevel.Msaa2x : AntiAliasingLevel.Off);
                }

                if (TryGetEnum(graphicsObj, "textureQuality", out TextureQualityLevel texQuality))
                {
                    parsed.Graphics.TextureQuality = texQuality;
                }

                if (TryGetEnum(graphicsObj, "anisotropicFiltering", out AnisotropicFilteringMode anisoMode))
                {
                    parsed.Graphics.AnisotropicFiltering = anisoMode;
                }

                if (TryGetEnum(graphicsObj, "lodQuality", out LodQualityLevel lodQuality))
                {
                    parsed.Graphics.LodQuality = lodQuality;
                }

                if (TryGetEnum(graphicsObj, "qualityPreset", out GraphicsQualityPreset preset))
                {
                    parsed.Graphics.QualityPreset = preset;
                }
                else
                {
                    parsed.Graphics.RefreshPresetFromFields();
                }
            }

            if (SimpleJsonCodec.TryGetObject(root, "audio", out Dictionary<string, object> audioObj) && audioObj != null)
            {
                if (SimpleJsonCodec.TryGetFloat(audioObj, "masterVolume", out float master))
                {
                    parsed.Audio.MasterVolume = master;
                }

                if (SimpleJsonCodec.TryGetFloat(audioObj, "effectsVolume", out float effects))
                {
                    parsed.Audio.EffectsVolume = effects;
                }

                if (SimpleJsonCodec.TryGetFloat(audioObj, "ambientVolume", out float ambient))
                {
                    parsed.Audio.AmbientVolume = ambient;
                }

                if (SimpleJsonCodec.TryGetFloat(audioObj, "musicVolume", out float music))
                {
                    parsed.Audio.MusicVolume = music;
                }

                if (SimpleJsonCodec.TryGetFloat(audioObj, "uiVolume", out float uiVol))
                {
                    parsed.Audio.UiVolume = uiVol;
                }

                if (SimpleJsonCodec.TryGetBool(audioObj, "muted", out bool muted))
                {
                    parsed.Audio.Muted = muted;
                }

                if (SimpleJsonCodec.TryGetBool(audioObj, "muteInBackground", out bool muteInBg))
                {
                    parsed.Audio.MuteInBackground = muteInBg;
                }
            }

            if (SimpleJsonCodec.TryGetObject(root, "controls", out Dictionary<string, object> controlsObj) && controlsObj != null)
            {
                if (SimpleJsonCodec.TryGetFloat(controlsObj, "mouseSensitivity", out float mouseSensitivity))
                {
                    parsed.Controls.MouseSensitivity = mouseSensitivity;
                }

                if (SimpleJsonCodec.TryGetFloat(controlsObj, "adsSensitivityMultiplier", out float adsSens))
                {
                    parsed.Controls.AdsSensitivityMultiplier = adsSens;
                }

                if (SimpleJsonCodec.TryGetBool(controlsObj, "invertYAxis", out bool invertY))
                {
                    parsed.Controls.InvertYAxis = invertY;
                }

                if (TryGetEnum(controlsObj, "sprintMode", out InputHoldToggleMode sprintMode))
                {
                    parsed.Controls.SprintMode = sprintMode;
                }

                if (TryGetEnum(controlsObj, "crouchMode", out InputHoldToggleMode crouchMode))
                {
                    parsed.Controls.CrouchMode = crouchMode;
                }

                if (TryGetEnum(controlsObj, "adsMode", out InputHoldToggleMode adsMode))
                {
                    parsed.Controls.AdsMode = adsMode;
                }

                if (TryGetEnum(controlsObj, "leanMode", out InputHoldToggleMode leanMode))
                {
                    parsed.Controls.LeanMode = leanMode;
                }
            }

            if (SimpleJsonCodec.TryGetObject(root, "gameplay", out Dictionary<string, object> gameplayObj) && gameplayObj != null)
            {
                if (SimpleJsonCodec.TryGetBool(gameplayObj, "showFpsCounter", out bool showFps))
                {
                    parsed.Gameplay.ShowFpsCounter = showFps;
                }

                if (SimpleJsonCodec.TryGetBool(gameplayObj, "showCrosshair", out bool showCrosshair))
                {
                    parsed.Gameplay.ShowCrosshair = showCrosshair;
                }

                if (SimpleJsonCodec.TryGetBool(gameplayObj, "showControlsHint", out bool showControlsHint))
                {
                    parsed.Gameplay.ShowControlsHint = showControlsHint;
                }

                if (SimpleJsonCodec.TryGetBool(gameplayObj, "showCompassStrip", out bool showCompassStrip))
                {
                    parsed.Gameplay.ShowCompassStrip = showCompassStrip;
                }

                if (SimpleJsonCodec.TryGetBool(gameplayObj, "showContractTracker", out bool showContractTracker))
                {
                    parsed.Gameplay.ShowContractTracker = showContractTracker;
                }

                if (SimpleJsonCodec.TryGetFloat(gameplayObj, "cameraBobIntensity", out float bob))
                {
                    parsed.Gameplay.CameraBobIntensity = bob;
                }

                if (SimpleJsonCodec.TryGetFloat(gameplayObj, "hudScale", out float hudScale))
                {
                    parsed.Gameplay.HudScale = hudScale;
                }
            }

            parsed.Normalize();
            settings = parsed;
            return true;
        }

        private static string FormatDisplayMode(GameDisplayMode mode)
        {
            switch (mode)
            {
                case GameDisplayMode.Windowed: return "Windowed";
                case GameDisplayMode.ExclusiveFullscreen: return "ExclusiveFullscreen";
                default: return "Fullscreen";
            }
        }

        private static GameDisplayMode ParseDisplayMode(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return GameDisplayMode.Fullscreen;
            }

            string trimmed = raw.Trim();
            if (trimmed.Equals("Windowed", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Window", StringComparison.OrdinalIgnoreCase))
            {
                return GameDisplayMode.Windowed;
            }

            if (trimmed.Equals("ExclusiveFullscreen", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("ExclusiveFullScreen", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Exclusive", StringComparison.OrdinalIgnoreCase))
            {
                return GameDisplayMode.ExclusiveFullscreen;
            }

            return GameDisplayMode.Fullscreen;
        }

        private static string FormatAntiAliasing(AntiAliasingLevel level)
        {
            switch (level)
            {
                case AntiAliasingLevel.Msaa2x: return "2x";
                case AntiAliasingLevel.Msaa4x: return "4x";
                default: return "Off";
            }
        }

        private static AntiAliasingLevel ParseAntiAliasing(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return AntiAliasingLevel.Msaa2x;
            }

            string trimmed = raw.Trim();
            if (trimmed.Equals("Off", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("None", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("0", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("1", StringComparison.OrdinalIgnoreCase))
            {
                return AntiAliasingLevel.Off;
            }

            if (trimmed.Equals("4x", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("Msaa4x", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("4", StringComparison.OrdinalIgnoreCase))
            {
                return AntiAliasingLevel.Msaa4x;
            }

            return AntiAliasingLevel.Msaa2x;
        }

        private static bool TryGetEnum<TEnum>(Dictionary<string, object> obj, string key, out TEnum value)
            where TEnum : struct, Enum
        {
            value = default;
            if (SimpleJsonCodec.TryGetString(obj, key, out string raw) &&
                !string.IsNullOrWhiteSpace(raw) &&
                Enum.TryParse(raw.Trim(), ignoreCase: true, out TEnum parsedStr) &&
                Enum.IsDefined(typeof(TEnum), parsedStr))
            {
                value = parsedStr;
                return true;
            }

            if (SimpleJsonCodec.TryGetInt(obj, key, out int rawInt))
            {
                object boxed = Enum.ToObject(typeof(TEnum), rawInt);
                if (Enum.IsDefined(typeof(TEnum), boxed))
                {
                    value = (TEnum)boxed;
                    return true;
                }
            }

            return false;
        }

        private static void WriteFloatProperty(StringBuilder sb, string key, float value, int indentLevel, bool trailingComma)
        {
            SimpleJsonCodec.WriteIndent(sb, indentLevel);
            sb.Append('"');
            SimpleJsonCodec.AppendEscaped(sb, key);
            sb.Append("\": ");
            sb.Append(value.ToString("0.###", CultureInfo.InvariantCulture));
            if (trailingComma)
            {
                sb.Append(',');
            }

            sb.Append('\n');
        }
    }
}
