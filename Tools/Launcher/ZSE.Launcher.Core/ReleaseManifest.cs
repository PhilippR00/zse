using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZSE.Launcher.Core
{
    /// <summary>
    /// Delta index reference inside a schemaVersion 2 release_manifest.json.
    /// </summary>
    public sealed class DeltaManifestInfo
    {
        public const int DefaultChunkSizeBytes = 65536;

        [JsonPropertyName("indexFileName")]
        public string IndexFileName { get; set; } = string.Empty;

        [JsonPropertyName("indexDownloadUrl")]
        public string IndexDownloadUrl { get; set; } = string.Empty;

        [JsonPropertyName("indexSizeBytes")]
        public long IndexSizeBytes { get; set; }

        [JsonPropertyName("indexSha256")]
        public string IndexSha256 { get; set; } = string.Empty;

        [JsonPropertyName("chunkSizeBytes")]
        public int ChunkSizeBytes { get; set; } = DefaultChunkSizeBytes;

        [JsonPropertyName("baselineVersion")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? BaselineVersion { get; set; }
    }

    /// <summary>
    /// Launcher binary metadata inside a schemaVersion 2 release_manifest.json.
    /// Allows skipping ZSE_Setup.exe rebuilds/uploads when launcher sources are unchanged
    /// and enables SHA-256 verified launcher self-updates.
    /// </summary>
    public sealed class LauncherManifestInfo
    {
        public const string DefaultAssetName = "ZSE_Setup.exe";

        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        [JsonPropertyName("inputHash")]
        public string InputHash { get; set; } = string.Empty;

        [JsonPropertyName("assetName")]
        public string AssetName { get; set; } = DefaultAssetName;

        [JsonPropertyName("downloadUrl")]
        public string DownloadUrl { get; set; } = string.Empty;

        [JsonPropertyName("sizeBytes")]
        public long SizeBytes { get; set; }

        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; } = string.Empty;
    }

    /// <summary>
    /// Serializable release_manifest.json contract published alongside every ZSE GitHub Release.
    /// Supports both legacy schemaVersion 1 (full ZIP) and schemaVersion 2 (64-KB chunk delta + optional transitional ZIP + launcher metadata).
    /// </summary>
    public sealed class ReleaseManifest
    {
        public const int SchemaVersionV1 = 1;
        public const int CurrentSchemaVersion = 2;

        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = SchemaVersionV1;

        [JsonPropertyName("version")]
        public string Version { get; set; } = LauncherVersionHelper.FallbackVersion;

        [JsonPropertyName("publishedAtUtc")]
        public string PublishedAtUtc { get; set; } = string.Empty;

        [JsonPropertyName("packageFileName")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PackageFileName { get; set; } = string.Empty;

        [JsonPropertyName("packageDownloadUrl")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PackageDownloadUrl { get; set; } = string.Empty;

        [JsonPropertyName("packageSha256")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PackageSha256 { get; set; } = string.Empty;

        [JsonPropertyName("packageSizeBytes")]
        public long PackageSizeBytes { get; set; }

        [JsonPropertyName("executableRelativePath")]
        public string ExecutableRelativePath { get; set; } = LauncherConfig.DefaultGameExeRelativePath;

        [JsonPropertyName("releaseNotes")]
        public string ReleaseNotes { get; set; } = string.Empty;

        [JsonPropertyName("delta")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DeltaManifestInfo? Delta { get; set; }

        [JsonPropertyName("launcher")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public LauncherManifestInfo? Launcher { get; set; }

        [JsonIgnore]
        public bool HasDelta => SchemaVersion >= CurrentSchemaVersion && Delta != null && !string.IsNullOrWhiteSpace(Delta.IndexFileName);

        [JsonIgnore]
        public bool HasFullPackage => !string.IsNullOrWhiteSpace(PackageFileName) && !string.IsNullOrWhiteSpace(PackageSha256);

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

                if (parsed.SchemaVersion != SchemaVersionV1 && parsed.SchemaVersion != CurrentSchemaVersion)
                {
                    error = $"Unsupported release manifest schemaVersion: {parsed.SchemaVersion}.";
                    return false;
                }

                if (!SemanticVersion.TryParse(parsed.Version, out _))
                {
                    error = $"Invalid version in release manifest: '{parsed.Version}'.";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(parsed.ExecutableRelativePath))
                {
                    parsed.ExecutableRelativePath = LauncherConfig.DefaultGameExeRelativePath;
                }

                if (!SafeRelativePath.TryNormalize(parsed.ExecutableRelativePath, out string safeExePath, out string exePathError))
                {
                    error = $"Invalid executableRelativePath in release manifest: {exePathError}";
                    return false;
                }

                parsed.ExecutableRelativePath = safeExePath;

                if (parsed.SchemaVersion == SchemaVersionV1)
                {
                    if (string.IsNullOrWhiteSpace(parsed.PackageFileName))
                    {
                        error = "Release manifest is missing 'packageFileName'.";
                        return false;
                    }

                    if (!SafeRelativePath.TryNormalize(parsed.PackageFileName, out _, out string pkgPathErr))
                    {
                        error = $"Invalid packageFileName in release manifest: {pkgPathErr}";
                        return false;
                    }

                    string normalizedHash = NormalizeSha256Hex(parsed.PackageSha256);
                    if (normalizedHash.Length != 64)
                    {
                        error = $"Invalid SHA-256 hash in release manifest: '{parsed.PackageSha256}'.";
                        return false;
                    }

                    if (parsed.PackageSizeBytes < 0)
                    {
                        error = $"Invalid packageSizeBytes in release manifest: {parsed.PackageSizeBytes}.";
                        return false;
                    }

                    parsed.PackageSha256 = normalizedHash;
                }
                else
                {
                    if (parsed.Delta == null)
                    {
                        error = "Schema v2 release manifest is missing 'delta' object.";
                        return false;
                    }

                    if (string.IsNullOrWhiteSpace(parsed.Delta.IndexFileName))
                    {
                        error = "Schema v2 release manifest is missing 'delta.indexFileName'.";
                        return false;
                    }

                    if (!SafeRelativePath.TryNormalize(parsed.Delta.IndexFileName, out _, out string idxPathErr))
                    {
                        error = $"Invalid delta.indexFileName in release manifest: {idxPathErr}";
                        return false;
                    }

                    string normalizedIdxHash = NormalizeSha256Hex(parsed.Delta.IndexSha256);
                    if (normalizedIdxHash.Length != 64)
                    {
                        error = $"Invalid delta.indexSha256 in release manifest: '{parsed.Delta.IndexSha256}'.";
                        return false;
                    }

                    if (parsed.Delta.IndexSizeBytes < 0)
                    {
                        error = $"Invalid delta.indexSizeBytes in release manifest: {parsed.Delta.IndexSizeBytes}.";
                        return false;
                    }

                    if (parsed.Delta.ChunkSizeBytes <= 0)
                    {
                        error = $"Invalid delta.chunkSizeBytes in release manifest: {parsed.Delta.ChunkSizeBytes}.";
                        return false;
                    }

                    if (!string.IsNullOrWhiteSpace(parsed.Delta.BaselineVersion) &&
                        !SemanticVersion.TryParse(parsed.Delta.BaselineVersion, out _))
                    {
                        error = $"Invalid delta.baselineVersion in release manifest: '{parsed.Delta.BaselineVersion}'.";
                        return false;
                    }

                    parsed.Delta.IndexSha256 = normalizedIdxHash;

                    // Optional transitional full ZIP fields (for -UploadFullZip)
                    bool hasPkgName = !string.IsNullOrWhiteSpace(parsed.PackageFileName);
                    bool hasPkgHash = !string.IsNullOrWhiteSpace(parsed.PackageSha256);
                    if (hasPkgName || hasPkgHash)
                    {
                        if (!hasPkgName)
                        {
                            error = "Release manifest specifies packageSha256 without packageFileName.";
                            return false;
                        }

                        if (!SafeRelativePath.TryNormalize(parsed.PackageFileName, out _, out string pkgPathErr))
                        {
                            error = $"Invalid packageFileName in release manifest: {pkgPathErr}";
                            return false;
                        }

                        string normalizedPkgHash = NormalizeSha256Hex(parsed.PackageSha256);
                        if (normalizedPkgHash.Length != 64)
                        {
                            error = $"Invalid packageSha256 in release manifest: '{parsed.PackageSha256}'.";
                            return false;
                        }

                        if (parsed.PackageSizeBytes < 0)
                        {
                            error = $"Invalid packageSizeBytes in release manifest: {parsed.PackageSizeBytes}.";
                            return false;
                        }

                        parsed.PackageSha256 = normalizedPkgHash;
                    }
                }

                if (parsed.Launcher != null)
                {
                    if (!ValidateLauncherInfo(parsed.Launcher, out string launcherErr))
                    {
                        error = launcherErr;
                        return false;
                    }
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

        private static bool ValidateLauncherInfo(LauncherManifestInfo launcher, out string error)
        {
            error = string.Empty;

            if (!string.IsNullOrWhiteSpace(launcher.Version) && !SemanticVersion.TryParse(launcher.Version, out _))
            {
                error = $"Invalid launcher.version in release manifest: '{launcher.Version}'.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(launcher.AssetName))
            {
                error = "Release manifest launcher info is missing 'assetName'.";
                return false;
            }

            if (!SafeRelativePath.TryNormalize(launcher.AssetName, out _, out string assetPathErr))
            {
                error = $"Invalid launcher.assetName in release manifest: {assetPathErr}";
                return false;
            }

            string normalizedSha = NormalizeSha256Hex(launcher.Sha256);
            if (normalizedSha.Length != 64)
            {
                error = $"Invalid launcher.sha256 in release manifest: '{launcher.Sha256}'.";
                return false;
            }

            launcher.Sha256 = normalizedSha;

            if (!string.IsNullOrWhiteSpace(launcher.InputHash))
            {
                string normalizedInputHash = NormalizeSha256Hex(launcher.InputHash);
                if (normalizedInputHash.Length != 64)
                {
                    error = $"Invalid launcher.inputHash in release manifest: '{launcher.InputHash}'.";
                    return false;
                }

                launcher.InputHash = normalizedInputHash;
            }

            if (launcher.SizeBytes < 0)
            {
                error = $"Invalid launcher.sizeBytes in release manifest: {launcher.SizeBytes}.";
                return false;
            }

            return true;
        }

        public static string ComputeBytesSha256Hex(ReadOnlySpan<byte> data)
        {
            Span<byte> hash = stackalloc byte[32];
            SHA256.HashData(data, hash);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public static string ComputeFileSha256Hex(string filePath)
        {
            using FileStream stream = File.OpenRead(filePath);
            byte[] hash = SHA256.HashData(stream);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public static bool VerifyBytesSha256(ReadOnlySpan<byte> data, string? expectedSha256Hex, out string actualSha256Hex)
        {
            actualSha256Hex = string.Empty;
            string normalizedExpected = NormalizeSha256Hex(expectedSha256Hex);
            if (normalizedExpected.Length != 64)
            {
                return false;
            }

            actualSha256Hex = ComputeBytesSha256Hex(data);
            return FixedTimeEqualsAscii(actualSha256Hex, normalizedExpected);
        }

        public static bool VerifyFileSha256(string filePath, string? expectedSha256Hex, out string actualSha256Hex)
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
            return FixedTimeEqualsAscii(actualSha256Hex, normalizedExpected);
        }

        public static bool FixedTimeEqualsAscii(string a, string b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }

            return CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(a),
                Encoding.ASCII.GetBytes(b));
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
