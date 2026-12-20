using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace ZSE.Launcher.Core
{
    public sealed class DeltaPackOptions
    {
        public string InputDirectory { get; set; } = string.Empty;
        public string OutputDirectory { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public string DownloadBaseUrl { get; set; } = string.Empty;
        public string? ReleaseTag { get; set; }
        public string? PreviousIndexPath { get; set; }
        public bool FullBaseline { get; set; }
        public int ChunkSizeBytes { get; set; } = DeltaChunkIndex.DefaultChunkSizeBytes;
        public List<string> ExcludedDirectoryPatterns { get; set; } = new List<string>
        {
            "BackUpThisFolder_ButDontShipItWithYourGame",
            "BurstDebugInformation_DoNotShip"
        };
    }

    public sealed class DeltaPackResult
    {
        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        [JsonPropertyName("baselineVersion")]
        public string? BaselineVersion { get; set; }

        [JsonPropertyName("chunkSizeBytes")]
        public int ChunkSizeBytes { get; set; }

        [JsonPropertyName("indexFileName")]
        public string IndexFileName { get; set; } = string.Empty;

        [JsonPropertyName("indexFilePath")]
        public string IndexFilePath { get; set; } = string.Empty;

        [JsonPropertyName("indexDownloadUrl")]
        public string IndexDownloadUrl { get; set; } = string.Empty;

        [JsonPropertyName("indexSizeBytes")]
        public long IndexSizeBytes { get; set; }

        [JsonPropertyName("indexSha256")]
        public string IndexSha256 { get; set; } = string.Empty;

        [JsonPropertyName("packFileName")]
        public string PackFileName { get; set; } = string.Empty;

        [JsonPropertyName("packFilePath")]
        public string PackFilePath { get; set; } = string.Empty;

        [JsonPropertyName("packDownloadUrl")]
        public string PackDownloadUrl { get; set; } = string.Empty;

        [JsonPropertyName("packSizeBytes")]
        public long PackSizeBytes { get; set; }

        [JsonPropertyName("packSha256")]
        public string PackSha256 { get; set; } = string.Empty;

        [JsonPropertyName("filesTotal")]
        public int FilesTotal { get; set; }

        [JsonPropertyName("filesAdded")]
        public int FilesAdded { get; set; }

        [JsonPropertyName("filesChanged")]
        public int FilesChanged { get; set; }

        [JsonPropertyName("filesRemoved")]
        public int FilesRemoved { get; set; }

        [JsonPropertyName("filesUnchanged")]
        public int FilesUnchanged { get; set; }

        [JsonPropertyName("chunksNew")]
        public int ChunksNew { get; set; }

        [JsonPropertyName("chunksReusedFromPrevious")]
        public int ChunksReusedFromPrevious { get; set; }

        [JsonPropertyName("chunksDeduplicatedInBuild")]
        public int ChunksDeduplicatedInBuild { get; set; }

        [JsonPropertyName("chunksUniqueTotal")]
        public int ChunksUniqueTotal { get; set; }

        [JsonPropertyName("chunksTotalReferences")]
        public int ChunksTotalReferences { get; set; }

        [JsonPropertyName("packsReferencedCount")]
        public int PacksReferencedCount { get; set; }

        [JsonPropertyName("rawTotalBytes")]
        public long RawTotalBytes { get; set; }

        [JsonIgnore]
        public DeltaChunkIndex Index { get; set; } = new DeltaChunkIndex();
    }

    /// <summary>
    /// Deterministic 64-KB content-addressed delta packer.
    /// Deduplicates chunks within files, across files (detecting renames/moves), and against a previous release index.
    /// Emits a single Deflate-compressed .pack blob for new chunks plus a compact gzipped JSON index.
    /// </summary>
    public static class DeltaPacker
    {
        public static DeltaPackResult Pack(DeltaPackOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrWhiteSpace(options.InputDirectory) || !Directory.Exists(options.InputDirectory))
            {
                throw new DirectoryNotFoundException($"Input directory not found: '{options.InputDirectory}'.");
            }

            if (string.IsNullOrWhiteSpace(options.OutputDirectory))
            {
                throw new ArgumentException("OutputDirectory is required.", nameof(options));
            }

            if (!SemanticVersion.TryParse(options.Version, out _))
            {
                throw new ArgumentException($"Invalid semantic version: '{options.Version}'.", nameof(options));
            }

            if (string.IsNullOrWhiteSpace(options.DownloadBaseUrl))
            {
                throw new ArgumentException("DownloadBaseUrl is required.", nameof(options));
            }

            if (options.ChunkSizeBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "ChunkSizeBytes must be positive.");
            }

            string inputRoot = Path.GetFullPath(options.InputDirectory);
            string outputRoot = Path.GetFullPath(options.OutputDirectory);
            Directory.CreateDirectory(outputRoot);

            string cleanVersion = options.Version.Trim().TrimStart('v', 'V');
            string releaseTag = string.IsNullOrWhiteSpace(options.ReleaseTag) ? "v" + cleanVersion : options.ReleaseTag.Trim();
            string baseUrl = options.DownloadBaseUrl.Trim().TrimEnd('/');

            DeltaChunkIndex? previousIndex = null;
            if (!options.FullBaseline && !string.IsNullOrWhiteSpace(options.PreviousIndexPath))
            {
                if (!DeltaChunkIndex.TryLoadFile(options.PreviousIndexPath, out previousIndex, out string prevErr) || previousIndex == null)
                {
                    throw new InvalidDataException($"Failed to load previous index '{options.PreviousIndexPath}': {prevErr}");
                }

                if (previousIndex.ChunkSizeBytes != options.ChunkSizeBytes)
                {
                    // Chunk size changed — ignore previous chunks and create a clean baseline.
                    previousIndex = null;
                }
            }

            // Build lookup maps from previous index
            var prevPackById = new Dictionary<int, DeltaPackEntry>();
            var prevChunkBySha = new Dictionary<string, (DeltaPackEntry Pack, DeltaChunkEntry Chunk)>(StringComparer.Ordinal);
            var prevFilesByPath = new Dictionary<string, DeltaFileEntry>(StringComparer.OrdinalIgnoreCase);

            if (previousIndex != null)
            {
                foreach (DeltaPackEntry p in previousIndex.Packs)
                {
                    prevPackById[p.PackId] = p;
                }

                foreach (DeltaChunkEntry c in previousIndex.Chunks)
                {
                    if (prevPackById.TryGetValue(c.PackId, out DeltaPackEntry? p))
                    {
                        prevChunkBySha.TryAdd(c.Sha256, (p, c));
                    }
                }

                foreach (DeltaFileEntry f in previousIndex.Files)
                {
                    prevFilesByPath[f.RelativePath] = f;
                }
            }

            // Collect and deterministically sort input files
            List<(string FullPath, string RelPath)> inputFiles = EnumerateInputFiles(inputRoot, options.ExcludedDirectoryPatterns);

            string packFileName = $"ZSE_Delta_{cleanVersion}.pack";
            string packFilePath = Path.Combine(outputRoot, packFileName);
            string packDownloadUrl = $"{baseUrl}/{packFileName}";
            string indexFileName = $"ZSE_Chunks_{cleanVersion}.json.gz";
            string indexFilePath = Path.Combine(outputRoot, indexFileName);
            string indexDownloadUrl = $"{baseUrl}/{indexFileName}";

            // State for output index (only referenced packs & chunks are emitted)
            var outputPacks = new List<DeltaPackEntry>();
            var packKeyToNewId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            var outputChunks = new List<DeltaChunkEntry>();
            var chunkShaToId = new Dictionary<string, int>(StringComparer.Ordinal);
            var outputFiles = new List<DeltaFileEntry>(inputFiles.Count);

            int currentPackId = -1;
            int chunksNew = 0;
            int chunksReusedFromPrev = 0;
            int chunksDeduplicatedInBuild = 0;
            int totalChunkRefs = 0;
            long rawTotalBytes = 0;
            long currentPackOffset = 0;

            int filesAdded = 0;
            int filesChanged = 0;
            int filesUnchanged = 0;

            byte[] buffer = new byte[options.ChunkSizeBytes];
            string tempPackPath = packFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                using (var packStream = new FileStream(tempPackPath, FileMode.Create, FileAccess.Write, FileShare.None, 131072))
                {
                    foreach ((string fullPath, string relPath) in inputFiles)
                    {
                        var fileChunkIds = new List<int>();
                        long fileSize = 0;

                        using IncrementalHash fileHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                        using FileStream fs = File.OpenRead(fullPath);

                        while (true)
                        {
                            int bytesRead = ReadFullChunk(fs, buffer);
                            if (bytesRead == 0)
                            {
                                break;
                            }

                            ReadOnlySpan<byte> chunkSpan = buffer.AsSpan(0, bytesRead);
                            fileHasher.AppendData(chunkSpan);
                            fileSize += bytesRead;
                            rawTotalBytes += bytesRead;
                            totalChunkRefs++;

                            string chunkSha = ReleaseManifest.ComputeBytesSha256Hex(chunkSpan);
                            if (chunkShaToId.TryGetValue(chunkSha, out int existingChunkId))
                            {
                                fileChunkIds.Add(existingChunkId);
                                chunksDeduplicatedInBuild++;
                                continue;
                            }

                            if (prevChunkBySha.TryGetValue(chunkSha, out (DeltaPackEntry Pack, DeltaChunkEntry Chunk) prevEntry) &&
                                prevEntry.Chunk.RawSize == bytesRead)
                            {
                                int mappedPackId = GetOrAddReferencedPackId(outputPacks, packKeyToNewId, prevEntry.Pack);
                                int newChunkId = outputChunks.Count;
                                outputChunks.Add(new DeltaChunkEntry
                                {
                                    PackId = mappedPackId,
                                    Offset = prevEntry.Chunk.Offset,
                                    CompressedSize = prevEntry.Chunk.CompressedSize,
                                    RawSize = prevEntry.Chunk.RawSize,
                                    Sha256 = chunkSha
                                });
                                chunkShaToId[chunkSha] = newChunkId;
                                fileChunkIds.Add(newChunkId);
                                chunksReusedFromPrev++;
                                continue;
                            }

                            // New chunk: compress and append to current release .pack
                            if (currentPackId < 0)
                            {
                                currentPackId = outputPacks.Count;
                                outputPacks.Add(new DeltaPackEntry
                                {
                                    PackId = currentPackId,
                                    ReleaseTag = releaseTag,
                                    AssetName = packFileName,
                                    DownloadUrl = packDownloadUrl,
                                    SizeBytes = 0,
                                    Sha256 = string.Empty
                                });
                            }

                            byte[] compressed = DeltaChunkIndex.CompressChunkDeflate(chunkSpan);
                            long chunkOffset = currentPackOffset;
                            packStream.Write(compressed, 0, compressed.Length);
                            currentPackOffset += compressed.Length;

                            int createdChunkId = outputChunks.Count;
                            outputChunks.Add(new DeltaChunkEntry
                            {
                                PackId = currentPackId,
                                Offset = chunkOffset,
                                CompressedSize = compressed.Length,
                                RawSize = bytesRead,
                                Sha256 = chunkSha
                            });
                            chunkShaToId[chunkSha] = createdChunkId;
                            fileChunkIds.Add(createdChunkId);
                            chunksNew++;
                        }

                        string fileSha = Convert.ToHexString(fileHasher.GetHashAndReset()).ToLowerInvariant();
                        outputFiles.Add(new DeltaFileEntry
                        {
                            RelativePath = relPath,
                            SizeBytes = fileSize,
                            Sha256 = fileSha,
                            ChunkIds = fileChunkIds
                        });

                        if (prevFilesByPath.TryGetValue(relPath, out DeltaFileEntry? prevFile))
                        {
                            if (string.Equals(prevFile.Sha256, fileSha, StringComparison.Ordinal) && prevFile.SizeBytes == fileSize)
                            {
                                filesUnchanged++;
                            }
                            else
                            {
                                filesChanged++;
                            }
                        }
                        else
                        {
                            filesAdded++;
                        }
                    }

                    packStream.Flush();
                }

                string packSha = string.Empty;
                long packSize = 0;

                if (currentPackId >= 0)
                {
                    File.Move(tempPackPath, packFilePath, overwrite: true);
                    packSize = new FileInfo(packFilePath).Length;
                    packSha = ReleaseManifest.ComputeFileSha256Hex(packFilePath);
                    outputPacks[currentPackId].SizeBytes = packSize;
                    outputPacks[currentPackId].Sha256 = packSha;
                }
                else
                {
                    // Zero new chunks: remove temp pack and any stale pack at destination
                    if (File.Exists(tempPackPath)) File.Delete(tempPackPath);
                    if (File.Exists(packFilePath)) File.Delete(packFilePath);
                }

                int filesRemoved = 0;
                if (previousIndex != null)
                {
                    var currentPaths = new HashSet<string>(outputFiles.Select(f => f.RelativePath), StringComparer.OrdinalIgnoreCase);
                    foreach (DeltaFileEntry prevFile in previousIndex.Files)
                    {
                        if (!currentPaths.Contains(prevFile.RelativePath))
                        {
                            filesRemoved++;
                        }
                    }
                }

                var index = new DeltaChunkIndex
                {
                    SchemaVersion = DeltaChunkIndex.CurrentSchemaVersion,
                    Version = cleanVersion,
                    CreatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                    ChunkSizeBytes = options.ChunkSizeBytes,
                    Compression = DeltaChunkIndex.CompressionDeflate,
                    BaselineVersion = previousIndex?.Version,
                    Packs = outputPacks,
                    Chunks = outputChunks,
                    Files = outputFiles
                };

                if (!DeltaChunkIndex.ValidateAndNormalize(index, out string validationErr))
                {
                    throw new InvalidDataException($"Generated delta index failed self-validation: {validationErr}");
                }

                index.WriteGzipFile(indexFilePath);
                long indexSize = new FileInfo(indexFilePath).Length;
                string indexSha = ReleaseManifest.ComputeFileSha256Hex(indexFilePath);

                return new DeltaPackResult
                {
                    Version = cleanVersion,
                    BaselineVersion = previousIndex?.Version,
                    ChunkSizeBytes = options.ChunkSizeBytes,
                    IndexFileName = indexFileName,
                    IndexFilePath = indexFilePath,
                    IndexDownloadUrl = indexDownloadUrl,
                    IndexSizeBytes = indexSize,
                    IndexSha256 = indexSha,
                    PackFileName = currentPackId >= 0 ? packFileName : string.Empty,
                    PackFilePath = currentPackId >= 0 ? packFilePath : string.Empty,
                    PackDownloadUrl = currentPackId >= 0 ? packDownloadUrl : string.Empty,
                    PackSizeBytes = packSize,
                    PackSha256 = packSha,
                    FilesTotal = outputFiles.Count,
                    FilesAdded = filesAdded,
                    FilesChanged = filesChanged,
                    FilesRemoved = filesRemoved,
                    FilesUnchanged = filesUnchanged,
                    ChunksNew = chunksNew,
                    ChunksReusedFromPrevious = chunksReusedFromPrev,
                    ChunksDeduplicatedInBuild = chunksDeduplicatedInBuild,
                    ChunksUniqueTotal = outputChunks.Count,
                    ChunksTotalReferences = totalChunkRefs,
                    PacksReferencedCount = outputPacks.Count,
                    RawTotalBytes = rawTotalBytes,
                    Index = index
                };
            }
            catch
            {
                try { if (File.Exists(tempPackPath)) File.Delete(tempPackPath); } catch { }
                throw;
            }
        }

        private static int GetOrAddReferencedPackId(
            List<DeltaPackEntry> outputPacks,
            Dictionary<string, int> packKeyToNewId,
            DeltaPackEntry sourcePack)
        {
            string key = sourcePack.Sha256 + "|" + sourcePack.DownloadUrl;
            if (packKeyToNewId.TryGetValue(key, out int existingId))
            {
                return existingId;
            }

            int assignedId = outputPacks.Count;
            outputPacks.Add(new DeltaPackEntry
            {
                PackId = assignedId,
                ReleaseTag = sourcePack.ReleaseTag,
                AssetName = sourcePack.AssetName,
                DownloadUrl = sourcePack.DownloadUrl,
                SizeBytes = sourcePack.SizeBytes,
                Sha256 = sourcePack.Sha256
            });
            packKeyToNewId[key] = assignedId;
            return assignedId;
        }

        private static List<(string FullPath, string RelPath)> EnumerateInputFiles(
            string inputRoot,
            IReadOnlyList<string>? excludedDirPatterns)
        {
            var results = new List<(string FullPath, string RelPath)>();
            EnumerateRecursive(inputRoot, inputRoot, excludedDirPatterns, results);
            results.Sort((a, b) => string.CompareOrdinal(a.RelPath, b.RelPath));
            return results;
        }

        private static void EnumerateRecursive(
            string root,
            string currentDir,
            IReadOnlyList<string>? excludedDirPatterns,
            List<(string FullPath, string RelPath)> results)
        {
            foreach (string file in Directory.GetFiles(currentDir))
            {
                // Skip top-level .zip artifacts in Builds/ (matching publish_release.ps1 behavior)
                if (string.Equals(currentDir, root, StringComparison.OrdinalIgnoreCase) &&
                    file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string rel = Path.GetRelativePath(root, file);
                string normalized = SafeRelativePath.NormalizeOrThrow(rel);
                results.Add((file, normalized));
            }

            foreach (string subDir in Directory.GetDirectories(currentDir))
            {
                string dirName = Path.GetFileName(subDir);
                if (IsExcludedDirectory(dirName, excludedDirPatterns))
                {
                    continue;
                }

                EnumerateRecursive(root, subDir, excludedDirPatterns, results);
            }
        }

        private static bool IsExcludedDirectory(string dirName, IReadOnlyList<string>? excludedDirPatterns)
        {
            if (excludedDirPatterns == null || excludedDirPatterns.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < excludedDirPatterns.Count; i++)
            {
                string pat = excludedDirPatterns[i];
                if (!string.IsNullOrWhiteSpace(pat) &&
                    dirName.Contains(pat, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static int ReadFullChunk(Stream stream, byte[] buffer)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                int read = stream.Read(buffer, total, buffer.Length - total);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }

            return total;
        }
    }
}
