using System;
using System.Collections.Generic;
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

        [JsonPropertyName("deltaIndexSha256")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? DeltaIndexSha256 { get; set; }
    }

    public sealed class CachedChunkRef
    {
        [JsonPropertyName("offset")]
        public long Offset { get; set; }

        [JsonPropertyName("rawSize")]
        public int RawSize { get; set; }

        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; } = string.Empty;
    }

    public sealed class CachedFileEntry
    {
        [JsonPropertyName("relativePath")]
        public string RelativePath { get; set; } = string.Empty;

        [JsonPropertyName("sizeBytes")]
        public long SizeBytes { get; set; }

        [JsonPropertyName("lastWriteTimeUtcTicks")]
        public long LastWriteTimeUtcTicks { get; set; }

        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; } = string.Empty;

        [JsonPropertyName("chunks")]
        public List<CachedChunkRef> Chunks { get; set; } = new List<CachedChunkRef>();
    }

    /// <summary>
    /// Fast-path local hint cache (installed_chunks.json) mapping installed files to their 64-KB chunk hashes.
    /// Size and MTime act as fast-path hints only; final file and chunk integrity is always verified via SHA-256.
    /// </summary>
    public sealed class InstalledChunkCache
    {
        public const int CurrentSchemaVersion = 2;

        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        [JsonPropertyName("deltaIndexSha256")]
        public string DeltaIndexSha256 { get; set; } = string.Empty;

        [JsonPropertyName("chunkSizeBytes")]
        public int ChunkSizeBytes { get; set; } = DeltaChunkIndex.DefaultChunkSizeBytes;

        [JsonPropertyName("files")]
        public List<CachedFileEntry> Files { get; set; } = new List<CachedFileEntry>();
    }

    /// <summary>
    /// Atomic store for %LOCALAPPDATA%\ZSE\installed_version.json and installed_chunks.json.
    /// </summary>
    public sealed class InstalledStateStore
    {
        public const string StateFileName = "installed_version.json";
        public const string ChunkCacheFileName = "installed_chunks.json";

        private readonly string _stateFilePath;
        private readonly string _chunkCacheFilePath;

        public string StateFilePath => _stateFilePath;
        public string ChunkCacheFilePath => _chunkCacheFilePath;

        public InstalledStateStore(string installRoot)
        {
            _stateFilePath = Path.Combine(installRoot, StateFileName);
            _chunkCacheFilePath = Path.Combine(installRoot, ChunkCacheFileName);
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
            WriteAtomicJson(_stateFilePath, state, JsonOptions);
        }

        public InstalledChunkCache? LoadChunkCache()
        {
            if (!File.Exists(_chunkCacheFilePath))
            {
                return null;
            }

            try
            {
                string json = File.ReadAllText(_chunkCacheFilePath, Encoding.UTF8);
                InstalledChunkCache? cache = JsonSerializer.Deserialize<InstalledChunkCache>(json, CompactJsonOptions);
                if (cache == null || cache.SchemaVersion != InstalledChunkCache.CurrentSchemaVersion)
                {
                    return null;
                }

                cache.Files ??= new List<CachedFileEntry>();
                return cache;
            }
            catch
            {
                return null;
            }
        }

        public void SaveChunkCache(InstalledChunkCache cache)
        {
            WriteAtomicJson(_chunkCacheFilePath, cache, CompactJsonOptions);
        }

        public void DeleteChunkCache()
        {
            try
            {
                if (File.Exists(_chunkCacheFilePath))
                {
                    File.Delete(_chunkCacheFilePath);
                }
            }
            catch
            {
            }
        }

        private static void WriteAtomicJson<T>(string targetPath, T value, JsonSerializerOptions options)
        {
            string? dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(value, options) + "\n";
            string tempPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));
            File.Move(tempPath, targetPath, overwrite: true);
        }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private static readonly JsonSerializerOptions CompactJsonOptions = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNameCaseInsensitive = true
        };
    }
}
