using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZSE.Launcher.Core
{
    /// <summary>
    /// Launcher and GitHub Releases auto-updater configuration.
    /// Defaults to PhilippR00/zse; supports private repos via AuthToken or ZSE_GITHUB_TOKEN env var.
    /// </summary>
    public sealed class LauncherConfig
    {
        public const string DefaultConfigFileName = "launcher_config.json";
        public const string DefaultGitHubOwner = "PhilippR00";
        public const string DefaultGitHubRepo = "zse";
        public const string DefaultReleaseApiBaseUrl = "https://api.github.com";
        public const string DefaultManifestAssetName = "release_manifest.json";
        public const string DefaultGameExeRelativePath = "zse.exe";

        [JsonPropertyName("githubOwner")]
        public string GitHubOwner { get; set; } = DefaultGitHubOwner;

        [JsonPropertyName("githubRepo")]
        public string GitHubRepo { get; set; } = DefaultGitHubRepo;

        [JsonPropertyName("releaseApiBaseUrl")]
        public string ReleaseApiBaseUrl { get; set; } = DefaultReleaseApiBaseUrl;

        [JsonPropertyName("manifestAssetName")]
        public string ManifestAssetName { get; set; } = DefaultManifestAssetName;

        [JsonPropertyName("gameExeRelativePath")]
        public string GameExeRelativePath { get; set; } = DefaultGameExeRelativePath;

        [JsonPropertyName("authToken")]
        public string AuthToken { get; set; } = string.Empty;

        [JsonPropertyName("installDirectory")]
        public string InstallDirectory { get; set; } = string.Empty;

        [JsonPropertyName("autoLaunch")]
        public bool AutoLaunch { get; set; } = true;

        public string ResolveInstallDirectory()
        {
            if (!string.IsNullOrWhiteSpace(InstallDirectory))
            {
                return Path.GetFullPath(InstallDirectory.Trim());
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "ZSE");
        }

        public string ResolveAuthToken()
        {
            if (!string.IsNullOrWhiteSpace(AuthToken))
            {
                return AuthToken.Trim();
            }

            string? envToken = Environment.GetEnvironmentVariable("ZSE_GITHUB_TOKEN");
            return string.IsNullOrWhiteSpace(envToken) ? string.Empty : envToken.Trim();
        }

        public static LauncherConfig CreateDefault() => new LauncherConfig();

        public static LauncherConfig LoadOrDefault(string configFilePath)
        {
            if (string.IsNullOrWhiteSpace(configFilePath) || !File.Exists(configFilePath))
            {
                return CreateDefault();
            }

            try
            {
                string json = File.ReadAllText(configFilePath, Encoding.UTF8);
                LauncherConfig? parsed = JsonSerializer.Deserialize<LauncherConfig>(json, JsonOptions);
                if (parsed == null)
                {
                    return CreateDefault();
                }

                parsed.Normalize();
                return parsed;
            }
            catch
            {
                return CreateDefault();
            }
        }

        public void Save(string configFilePath)
        {
            Normalize();
            string? dir = Path.GetDirectoryName(configFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(this, JsonOptions);
            File.WriteAllText(configFilePath, json + "\n", new UTF8Encoding(false));
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(GitHubOwner)) GitHubOwner = DefaultGitHubOwner;
            if (string.IsNullOrWhiteSpace(GitHubRepo)) GitHubRepo = DefaultGitHubRepo;
            if (string.IsNullOrWhiteSpace(ReleaseApiBaseUrl)) ReleaseApiBaseUrl = DefaultReleaseApiBaseUrl;
            ReleaseApiBaseUrl = ReleaseApiBaseUrl.Trim().TrimEnd('/');
            if (string.IsNullOrWhiteSpace(ManifestAssetName)) ManifestAssetName = DefaultManifestAssetName;
            if (string.IsNullOrWhiteSpace(GameExeRelativePath)) GameExeRelativePath = DefaultGameExeRelativePath;
            AuthToken = AuthToken?.Trim() ?? string.Empty;
            InstallDirectory = InstallDirectory?.Trim() ?? string.Empty;
        }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };
    }
}
