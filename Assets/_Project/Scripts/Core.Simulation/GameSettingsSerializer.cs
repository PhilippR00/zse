using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Deterministic, zero-dependency JSON serializer for <see cref="GameSettingsState"/>.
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
            var sb = new StringBuilder(256);
            sb.Append("{\n");
            SimpleJsonCodec.WriteIntProperty(sb, "schemaVersion", normalized.SchemaVersion, 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "displayMode", FormatDisplayMode(normalized.DisplayMode), 1, trailingComma: true);
            SimpleJsonCodec.WriteIntProperty(sb, "windowWidth", normalized.WindowWidth, 1, trailingComma: true);
            SimpleJsonCodec.WriteIntProperty(sb, "windowHeight", normalized.WindowHeight, 1, trailingComma: true);

            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("\"audio\": {\n");
            WriteFloatProperty(sb, "masterVolume", normalized.Audio.MasterVolume, 2, trailingComma: true);
            WriteFloatProperty(sb, "effectsVolume", normalized.Audio.EffectsVolume, 2, trailingComma: true);
            WriteFloatProperty(sb, "ambientVolume", normalized.Audio.AmbientVolume, 2, trailingComma: true);
            WriteFloatProperty(sb, "musicVolume", normalized.Audio.MusicVolume, 2, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "muted", normalized.Audio.Muted, 2, trailingComma: false);
            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("},\n");

            SimpleJsonCodec.WriteIndent(sb, 1);
            sb.Append("\"controls\": {\n");
            WriteFloatProperty(sb, "mouseSensitivity", normalized.Controls.MouseSensitivity, 2, trailingComma: false);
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
                parsed.DisplayMode = modeInt == (int)GameDisplayMode.Windowed
                    ? GameDisplayMode.Windowed
                    : GameDisplayMode.Fullscreen;
            }

            if (SimpleJsonCodec.TryGetInt(root, "windowWidth", out int width))
            {
                parsed.WindowWidth = width;
            }

            if (SimpleJsonCodec.TryGetInt(root, "windowHeight", out int height))
            {
                parsed.WindowHeight = height;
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

                if (SimpleJsonCodec.TryGetBool(audioObj, "muted", out bool muted))
                {
                    parsed.Audio.Muted = muted;
                }
            }

            if (SimpleJsonCodec.TryGetObject(root, "controls", out Dictionary<string, object> controlsObj) && controlsObj != null)
            {
                if (SimpleJsonCodec.TryGetFloat(controlsObj, "mouseSensitivity", out float mouseSensitivity))
                {
                    parsed.Controls.MouseSensitivity = mouseSensitivity;
                }
            }

            parsed.Normalize();
            settings = parsed;
            return true;
        }

        private static string FormatDisplayMode(GameDisplayMode mode)
        {
            return mode == GameDisplayMode.Windowed ? "Windowed" : "Fullscreen";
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

            return GameDisplayMode.Fullscreen;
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
