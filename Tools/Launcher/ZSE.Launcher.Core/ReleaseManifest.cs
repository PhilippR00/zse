using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZSE.Launcher.Core
{
    /// <summary>
    /// Serializable release_manifest.json contract published alongside every ZSE GitHub Release.
    /// </summary>
    public sealed class ReleaseManifest
    {
        public const int CurrentSchemaVersion = 1;

        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        [JsonPropertyName("version")]
        public string Version { get; set; } = "0.1.0";

        [JsonPropertyName("publishedAtUtc")]
        public string PublishedAtUtc { get; set; } = string.Empty;

        [JsonPropertyName("packageFileName")]
        public string PackageFileName { get; set; } = string.Empty;

        [JsonPropertyName("packageDownloadUrl")]
        public string PackageDownloadUrl { get; set; } = string.Empty;

        [JsonPropertyName("packageSha256")]
        public string PackageSha256 { get; set; } = string.Empty;

        [JsonPropertyName("packageSizeBytes")]
        public long PackageSizeBytes { get; set; }

        [JsonPropertyName("executableRelativePath")]
        public string ExecutableRelativePath { get; set; } = LauncherConfig.DefaultGameExeRelativePath;

        [JsonPropertyName("releaseNotes")]
        public string ReleaseNotes { get; set; } = string.Empty;

        public string Serialize()
        {
            return JsonSerializer.Serialize(this, JsonOptions) + "\n";
        }

        public static bool TryParse(string? json, out ReleaseManifest? manifest, out string error)
        {
            manifest = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Release manifest JSON is empty.";
                return false;
            }

            try
            {
                ReleaseManifest? parsed = JsonSerializer.Deserialize<ReleaseManifest>(json, JsonOptions);
                if (parsed == null)
                {
                    error = "Failed to deserialize release manifest.";
                    return false;
                }

                if (!SemanticVersion.TryParse(parsed.Version, out _))
                {
                    error = $"Invalid version in release manifest: '{parsed.Version}'.";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(parsed.PackageFileName))
                {
                    error = "Release manifest is missing 'packageFileName'.";
                    return false;
                }

                string normalizedHash = NormalizeSha256Hex(parsed.PackageSha256);
                if (normalizedHash.Length != 64)
                {
                    error = $"Invalid SHA-256 hash in release manifest: '{parsed.PackageSha256}'.";
                    return false;
                }

                parsed.PackageSha256 = normalizedHash;
                if (string.IsNullOrWhiteSpace(parsed.ExecutableRelativePath))
                {
                    parsed.ExecutableRelativePath = LauncherConfig.DefaultGameExeRelativePath;
                }

                manifest = parsed;
                return true;
            }
            catch (Exception ex)
            {
                error = "Invalid release manifest JSON: " + ex.Message;
                return false;
            }
        }

        public static string ComputeFileSha256Hex(string filePath)
        {
            using FileStream stream = File.OpenRead(filePath);
            byte[] hash = SHA256.HashData(stream);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public static bool VerifyFileSha256(string filePath, string expectedSha256Hex, out string actualSha256Hex)
        {
            actualSha256Hex = string.Empty;
            if (!File.Exists(filePath))
            {
                return false;
            }

            string normalizedExpected = NormalizeSha256Hex(expectedSha256Hex);
            if (normalizedExpected.Length != 64)
            {
                return false;
            }

            actualSha256Hex = ComputeFileSha256Hex(filePath);
            return CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(actualSha256Hex),
                Encoding.ASCII.GetBytes(normalizedExpected));
        }

        public static string NormalizeSha256Hex(string? hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
            {
                return string.Empty;
            }

            string trimmed = hex.Trim().ToLowerInvariant();
            if (trimmed.Length != 64)
            {
                return string.Empty;
            }

            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!isHex)
                {
                    return string.Empty;
                }
            }

            return trimmed;
        }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };
    }
}
