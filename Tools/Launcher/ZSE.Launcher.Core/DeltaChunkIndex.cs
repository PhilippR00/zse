using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZSE.Launcher.Core
{
    public sealed class DeltaPackEntry
    {
        [JsonPropertyName("packId")]
        public int PackId { get; set; }

        [JsonPropertyName("releaseTag")]
        public string ReleaseTag { get; set; } = string.Empty;

        [JsonPropertyName("assetName")]
        public string AssetName { get; set; } = string.Empty;

        [JsonPropertyName("downloadUrl")]
        public string DownloadUrl { get; set; } = string.Empty;

        [JsonPropertyName("sizeBytes")]
        public long SizeBytes { get; set; }

        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; } = string.Empty;
    }

    public sealed class DeltaChunkEntry
    {
        [JsonPropertyName("packId")]
        public int PackId { get; set; }

        [JsonPropertyName("offset")]
        public long Offset { get; set; }

        [JsonPropertyName("compressedSize")]
        public int CompressedSize { get; set; }

        [JsonPropertyName("rawSize")]
        public int RawSize { get; set; }

        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; } = string.Empty;
    }

    public sealed class DeltaFileEntry
    {
        [JsonPropertyName("relativePath")]
        public string RelativePath { get; set; } = string.Empty;

        [JsonPropertyName("sizeBytes")]
        public long SizeBytes { get; set; }

        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; } = string.Empty;

        [JsonPropertyName("chunkIds")]
        public List<int> ChunkIds { get; set; } = new List<int>();
    }

    /// <summary>
    /// Complete target-state chunk index serialized as ZSE_Chunks_&lt;ver&gt;.json.gz.
    /// Shared directly between ZSE.Packer and ZSE.Launcher.Core so schema drift is impossible.
    /// </summary>
    public sealed class DeltaChunkIndex
    {
        public const int CurrentSchemaVersion = 2;
        public const int DefaultChunkSizeBytes = 65536;
        public const string CompressionDeflate = "deflate";

        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        [JsonPropertyName("createdAtUtc")]
        public string CreatedAtUtc { get; set; } = string.Empty;

        [JsonPropertyName("chunkSizeBytes")]
        public int ChunkSizeBytes { get; set; } = DefaultChunkSizeBytes;

        [JsonPropertyName("compression")]
        public string Compression { get; set; } = CompressionDeflate;

        [JsonPropertyName("baselineVersion")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? BaselineVersion { get; set; }

        [JsonPropertyName("packs")]
        public List<DeltaPackEntry> Packs { get; set; } = new List<DeltaPackEntry>();

        [JsonPropertyName("chunks")]
        public List<DeltaChunkEntry> Chunks { get; set; } = new List<DeltaChunkEntry>();

        [JsonPropertyName("files")]
        public List<DeltaFileEntry> Files { get; set; } = new List<DeltaFileEntry>();

        public string SerializeJson()
        {
            return JsonSerializer.Serialize(this, CompactJsonOptions);
        }

        public byte[] SerializeGzipBytes()
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(SerializeJson());
            using var ms = new MemoryStream();
            using (var gzip = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            {
                gzip.Write(utf8, 0, utf8.Length);
            }

            return ms.ToArray();
        }

        public void WriteGzipFile(string filePath)
        {
            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            byte[] gzBytes = SerializeGzipBytes();
            File.WriteAllBytes(filePath, gzBytes);
        }

        public static bool TryLoadFile(string filePath, out DeltaChunkIndex? index, out string error)
        {
            index = null;
            error = string.Empty;

            if (!File.Exists(filePath))
            {
                error = $"Delta index file not found: '{filePath}'.";
                return false;
            }

            try
            {
                byte[] raw = File.ReadAllBytes(filePath);
                return TryParseBytes(raw, out index, out error);
            }
            catch (Exception ex)
            {
                error = $"Failed to read delta index '{filePath}': {ex.Message}";
                return false;
            }
        }

        public static bool TryParseBytes(byte[] bytes, out DeltaChunkIndex? index, out string error)
        {
            index = null;
            error = string.Empty;

            if (bytes == null || bytes.Length == 0)
            {
                error = "Delta index payload is empty.";
                return false;
            }

            try
            {
                string json;
                if (bytes.Length >= 2 && bytes[0] == 0x1F && bytes[1] == 0x8B)
                {
                    using var input = new MemoryStream(bytes);
                    using var gzip = new GZipStream(input, CompressionMode.Decompress);
                    using var reader = new StreamReader(gzip, Encoding.UTF8);
                    json = reader.ReadToEnd();
                }
                else
                {
                    json = Encoding.UTF8.GetString(bytes);
                }

                return TryParseJson(json, out index, out error);
            }
            catch (Exception ex)
            {
                error = "Failed to decode delta index payload: " + ex.Message;
                return false;
            }
        }

        public static bool TryParseJson(string? json, out DeltaChunkIndex? index, out string error)
        {
            index = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Delta index JSON is empty.";
                return false;
            }

            try
            {
                DeltaChunkIndex? parsed = JsonSerializer.Deserialize<DeltaChunkIndex>(json, ParseJsonOptions);
                if (parsed == null)
                {
                    error = "Failed to deserialize delta index JSON.";
                    return false;
                }

                if (!ValidateAndNormalize(parsed, out error))
                {
                    return false;
                }

                index = parsed;
                return true;
            }
            catch (Exception ex)
            {
                error = "Invalid delta index JSON: " + ex.Message;
                return false;
            }
        }

        public static bool ValidateAndNormalize(DeltaChunkIndex index, out string error)
        {
            error = string.Empty;

            if (index.SchemaVersion != CurrentSchemaVersion)
            {
                error = $"Unsupported delta index schemaVersion: {index.SchemaVersion}.";
                return false;
            }

            if (!SemanticVersion.TryParse(index.Version, out _))
            {
                error = $"Invalid delta index version: '{index.Version}'.";
                return false;
            }

            if (index.ChunkSizeBytes <= 0)
            {
                error = $"Invalid chunkSizeBytes: {index.ChunkSizeBytes}.";
                return false;
            }

            if (!string.Equals(index.Compression, CompressionDeflate, StringComparison.OrdinalIgnoreCase))
            {
                error = $"Unsupported delta compression '{index.Compression}'. Expected '{CompressionDeflate}'.";
                return false;
            }

            index.Compression = CompressionDeflate;
            index.Packs ??= new List<DeltaPackEntry>();
            index.Chunks ??= new List<DeltaChunkEntry>();
            index.Files ??= new List<DeltaFileEntry>();

            var packMap = new Dictionary<int, DeltaPackEntry>(index.Packs.Count);
            for (int i = 0; i < index.Packs.Count; i++)
            {
                DeltaPackEntry pack = index.Packs[i];
                if (pack.PackId < 0)
                {
                    error = $"Invalid packId: {pack.PackId}.";
                    return false;
                }

                if (!packMap.TryAdd(pack.PackId, pack))
                {
                    error = $"Duplicate packId: {pack.PackId}.";
                    return false;
                }

                if (!SafeRelativePath.TryNormalize(pack.AssetName, out _, out string assetErr))
                {
                    error = $"Invalid pack assetName '{pack.AssetName}': {assetErr}";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(pack.DownloadUrl))
                {
                    error = $"Pack {pack.PackId} is missing downloadUrl.";
                    return false;
                }

                if (pack.SizeBytes < 0)
                {
                    error = $"Pack {pack.PackId} has negative sizeBytes: {pack.SizeBytes}.";
                    return false;
                }

                string packSha = ReleaseManifest.NormalizeSha256Hex(pack.Sha256);
                if (packSha.Length != 64)
                {
                    error = $"Pack {pack.PackId} has invalid sha256: '{pack.Sha256}'.";
                    return false;
                }

                pack.Sha256 = packSha;
            }

            for (int i = 0; i < index.Chunks.Count; i++)
            {
                DeltaChunkEntry chunk = index.Chunks[i];
                if (!packMap.TryGetValue(chunk.PackId, out DeltaPackEntry? pack))
                {
                    error = $"Chunk {i} references unknown packId {chunk.PackId}.";
                    return false;
                }

                if (chunk.Offset < 0 || chunk.CompressedSize <= 0)
                {
                    error = $"Chunk {i} has invalid offset/compressedSize ({chunk.Offset}/{chunk.CompressedSize}).";
                    return false;
                }

                if (chunk.Offset + chunk.CompressedSize > pack.SizeBytes)
                {
                    error = $"Chunk {i} range [{chunk.Offset}..{chunk.Offset + chunk.CompressedSize}) exceeds pack {pack.PackId} size ({pack.SizeBytes}).";
                    return false;
                }

                if (chunk.RawSize <= 0 || chunk.RawSize > index.ChunkSizeBytes)
                {
                    error = $"Chunk {i} has invalid rawSize {chunk.RawSize} (chunkSizeBytes={index.ChunkSizeBytes}).";
                    return false;
                }

                string chunkSha = ReleaseManifest.NormalizeSha256Hex(chunk.Sha256);
                if (chunkSha.Length != 64)
                {
                    error = $"Chunk {i} has invalid sha256: '{chunk.Sha256}'.";
                    return false;
                }

                chunk.Sha256 = chunkSha;
            }

            var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < index.Files.Count; i++)
            {
                DeltaFileEntry file = index.Files[i];
                if (!SafeRelativePath.TryNormalize(file.RelativePath, out string normPath, out string pathErr))
                {
                    error = $"File entry {i} has invalid relativePath: {pathErr}";
                    return false;
                }

                if (!seenPaths.Add(normPath))
                {
                    error = $"Duplicate file relativePath in delta index: '{normPath}'.";
                    return false;
                }

                file.RelativePath = normPath;

                if (file.SizeBytes < 0)
                {
                    error = $"File '{normPath}' has negative sizeBytes: {file.SizeBytes}.";
                    return false;
                }

                string fileSha = ReleaseManifest.NormalizeSha256Hex(file.Sha256);
                if (fileSha.Length != 64)
                {
                    error = $"File '{normPath}' has invalid sha256: '{file.Sha256}'.";
                    return false;
                }

                file.Sha256 = fileSha;
                file.ChunkIds ??= new List<int>();

                long expectedSize = 0;
                for (int c = 0; c < file.ChunkIds.Count; c++)
                {
                    int cid = file.ChunkIds[c];
                    if (cid < 0 || cid >= index.Chunks.Count)
                    {
                        error = $"File '{normPath}' references out-of-range chunkId {cid}.";
                        return false;
                    }

                    expectedSize += index.Chunks[cid].RawSize;
                }

                if (expectedSize != file.SizeBytes)
                {
                    error = $"File '{normPath}' sizeBytes ({file.SizeBytes}) does not match sum of chunk rawSizes ({expectedSize}).";
                    return false;
                }
            }

            return true;
        }

        public static byte[] CompressChunkDeflate(ReadOnlySpan<byte> rawBytes)
        {
            using var ms = new MemoryStream(rawBytes.Length);
            using (var deflate = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            {
                deflate.Write(rawBytes);
            }

            return ms.ToArray();
        }

        public static byte[] DecompressChunkDeflate(byte[] compressedBytes, int offset, int count, int expectedRawSize)
        {
            using var input = new MemoryStream(compressedBytes, offset, count, writable: false);
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream(expectedRawSize);
            deflate.CopyTo(output);
            byte[] result = output.ToArray();
            if (result.Length != expectedRawSize)
            {
                throw new InvalidDataException($"Decompressed chunk size mismatch: expected {expectedRawSize} bytes, got {result.Length} bytes.");
            }

            return result;
        }

        private static readonly JsonSerializerOptions CompactJsonOptions = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNameCaseInsensitive = true
        };

        private static readonly JsonSerializerOptions ParseJsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };
    }
}
