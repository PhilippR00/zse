using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZSE.Launcher.Core
{
    public sealed class InstalledGameState
    {
        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        [JsonPropertyName("installedAtUtc")]
        public string InstalledAtUtc { get; set; } = string.Empty;

        [JsonPropertyName("executableRelativePath")]
        public string ExecutableRelativePath { get; set; } = LauncherConfig.DefaultGameExeRelativePath;

        [JsonPropertyName("packageSha256")]
        public string PackageSha256 { get; set; } = string.Empty;
    }

    /// <summary>
    /// Atomic store for %LOCALAPPDATA%\ZSE\installed_version.json.
    /// </summary>
    public sealed class InstalledStateStore
    {
        public const string StateFileName = "installed_version.json";
        private readonly string _stateFilePath;

        public string StateFilePath => _stateFilePath;

        public InstalledStateStore(string installRoot)
        {
            _stateFilePath = Path.Combine(installRoot, StateFileName);
        }

        public InstalledGameState? Load()
        {
            if (!File.Exists(_stateFilePath))
            {
                return null;
            }

            try
            {
                string json = File.ReadAllText(_stateFilePath, Encoding.UTF8);
                return JsonSerializer.Deserialize<InstalledGameState>(json, JsonOptions);
            }
            catch
            {
                return null;
            }
        }

        public void Save(InstalledGameState state)
        {
            string? dir = Path.GetDirectoryName(_stateFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(state, JsonOptions) + "\n";
            string tempPath = _stateFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));
            File.Move(tempPath, _stateFilePath, overwrite: true);
        }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };
    }
}
