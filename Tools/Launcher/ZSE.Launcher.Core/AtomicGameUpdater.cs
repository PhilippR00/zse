using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace ZSE.Launcher.Core
{
    public enum UpdateOutcomeStatus
    {
        UpToDate = 0,
        Updated = 1,
        Installed = 2,
        OfflineFallback = 3,
        Failed = 4
    }

    public sealed class UpdateOutcome
    {
        public UpdateOutcomeStatus Status { get; }
        public string InstalledVersion { get; }
        public string RemoteVersion { get; }
        public string GameExecutablePath { get; }
        public string Message { get; }
        public bool UsedDeltaUpdate { get; }
        public long DownloadedBytes { get; }
        public int RangeRequestCount { get; }
        public int ReusedChunkCount { get; }
        public int DownloadedChunkCount { get; }
        public bool BlockedByRunningProcess { get; }
        public bool CanLaunchGame => !string.IsNullOrWhiteSpace(GameExecutablePath) && File.Exists(GameExecutablePath);

        public UpdateOutcome(
            UpdateOutcomeStatus status,
            string installedVersion,
            string remoteVersion,
            string gameExecutablePath,
            string message,
            bool usedDeltaUpdate = false,
            long downloadedBytes = 0,
            int rangeRequestCount = 0,
            int reusedChunkCount = 0,
            int downloadedChunkCount = 0,
            bool blockedByRunningProcess = false)
        {
            Status = status;
            InstalledVersion = installedVersion;
            RemoteVersion = remoteVersion;
            GameExecutablePath = gameExecutablePath;
            Message = message;
            UsedDeltaUpdate = usedDeltaUpdate;
            DownloadedBytes = downloadedBytes;
            RangeRequestCount = rangeRequestCount;
            ReusedChunkCount = reusedChunkCount;
            DownloadedChunkCount = downloadedChunkCount;
            BlockedByRunningProcess = blockedByRunningProcess;
        }
    }

    /// <summary>
    /// Performs SHA-256 verified updates for both schemaVersion 2 (64-KB chunk delta via HTTP Range Requests
    /// with fast in-place atomic swap + rollback + auto-repair) and legacy schemaVersion 1 (full ZIP).
    /// Never touches AppData/LocalLow savegames (ZSE_Profiles / ZSE_Settings).
    /// </summary>
    public sealed class AtomicGameUpdater
    {
        public const string GameSubFolderName = "Game";
        public const string StagingSubFolderName = "Staging";
        public const string BackupSubFolderName = "Game.bak";
        public const int DefaultMaxParallelRangeRequests = 4;

        public const string GameRunningErrorMessage =
            "ZSE läuft noch! Bitte beende ZSE (zse.exe) vollständig, bevor das Update installiert wird.";

        private readonly string _installRoot;
        private readonly IReleaseFeedClient _feedClient;
        private readonly InstalledStateStore _stateStore;
        private readonly string _defaultExeRelativePath;
        private readonly Action<string, string>? _directoryMoveOverride;
        private readonly Action<string, string>? _fileMoveOverride;
        private readonly int _maxParallelRangeRequests;
        private readonly IGameProcessChecker? _processChecker;

        public string InstallRoot => _installRoot;
        public string GameDirectory => Path.Combine(_installRoot, GameSubFolderName);
        public string StagingDirectory => Path.Combine(_installRoot, StagingSubFolderName);
        public string BackupDirectory => Path.Combine(_installRoot, BackupSubFolderName);

        public AtomicGameUpdater(
            string installRoot,
            IReleaseFeedClient feedClient,
            string defaultExeRelativePath = LauncherConfig.DefaultGameExeRelativePath,
            Action<string, string>? directoryMoveOverride = null,
            Action<string, string>? fileMoveOverride = null,
            int maxParallelRangeRequests = DefaultMaxParallelRangeRequests,
            IGameProcessChecker? processChecker = null)
        {
            if (string.IsNullOrWhiteSpace(installRoot))
            {
                throw new ArgumentException("Install root must not be empty.", nameof(installRoot));
            }

            _installRoot = Path.GetFullPath(installRoot);
            _feedClient = feedClient ?? throw new ArgumentNullException(nameof(feedClient));
            _stateStore = new InstalledStateStore(_installRoot);
            _defaultExeRelativePath = string.IsNullOrWhiteSpace(defaultExeRelativePath)
                ? LauncherConfig.DefaultGameExeRelativePath
                : defaultExeRelativePath.Trim();
            _directoryMoveOverride = directoryMoveOverride;
            _fileMoveOverride = fileMoveOverride;
            _maxParallelRangeRequests = Math.Clamp(maxParallelRangeRequests, 1, 8);
            _processChecker = processChecker;
        }

        public InstalledGameState? LoadInstalledState() => _stateStore.Load();

        public string GetInstalledExecutablePath(InstalledGameState? state = null)
        {
            InstalledGameState? effective = state ?? _stateStore.Load();
            string rel = effective != null && !string.IsNullOrWhiteSpace(effective.ExecutableRelativePath)
                ? effective.ExecutableRelativePath
                : _defaultExeRelativePath;
            return SafeRelativePath.CombineUnderRootOrThrow(GameDirectory, rel);
        }

        public async Task<UpdateOutcome> EnsureUpToDateAsync(
            IProgress<UpdateProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            return await EnsureUpToDateAsync(prefetchedRelease: null, progress, cancellationToken).ConfigureAwait(false);
        }

        public async Task<UpdateOutcome> EnsureUpToDateAsync(
            ResolvedReleaseInfo? prefetchedRelease,
            IProgress<UpdateProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            return await EnsureUpToDateAsync(prefetchedRelease, forceRepair: false, progress, cancellationToken).ConfigureAwait(false);
        }

        public async Task<UpdateOutcome> EnsureUpToDateAsync(
            ResolvedReleaseInfo? prefetchedRelease,
            bool forceRepair,
            IProgress<UpdateProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(_installRoot);

            InstalledGameState? installedState = _stateStore.Load();
            string existingExePath = GetInstalledExecutablePath(installedState);
            bool hasExistingInstall = File.Exists(existingExePath);
            SemanticVersion installedSemVer = default;
            bool hasInstalledVer = installedState != null && SemanticVersion.TryParse(installedState.Version, out installedSemVer);
            string installedVersionLabel = hasInstalledVer && installedState != null ? installedState.Version : string.Empty;

            progress?.Report(new UpdateProgress("Prüfe auf neue ZSE-Version...", 5));

            ResolvedReleaseInfo latest;
            if (prefetchedRelease != null)
            {
                latest = prefetchedRelease;
            }
            else
            {
                try
                {
                    latest = await _feedClient.GetLatestReleaseAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (IsNetworkOrOfflineException(ex, cancellationToken))
                {
                    if (hasExistingInstall)
                    {
                        progress?.Report(new UpdateProgress("Offline-Modus: Lokale Version bereit.", 100));
                        return new UpdateOutcome(
                            UpdateOutcomeStatus.OfflineFallback,
                            installedVersionLabel,
                            string.Empty,
                            existingExePath,
                            $"Update-Server nicht erreichbar ({ex.Message}). Starte lokal installierte Version {installedVersionLabel}.");
                    }

                    return new UpdateOutcome(
                        UpdateOutcomeStatus.Failed,
                        string.Empty,
                        string.Empty,
                        string.Empty,
                        $"Keine Verbindung zum Update-Server und keine lokale Installation vorhanden ({ex.Message}).");
                }
                catch (Exception ex)
                {
                    if (hasExistingInstall)
                    {
                        return new UpdateOutcome(
                            UpdateOutcomeStatus.OfflineFallback,
                            installedVersionLabel,
                            string.Empty,
                            existingExePath,
                            $"Update-Prüfung fehlgeschlagen ({ex.Message}). Lokale Version {installedVersionLabel} bleibt startbereit.");
                    }

                    return new UpdateOutcome(
                        UpdateOutcomeStatus.Failed,
                        string.Empty,
                        string.Empty,
                        string.Empty,
                        $"Update-Prüfung fehlgeschlagen: {ex.Message}");
                }
            }

            SemanticVersion remoteSemVer = SemanticVersion.Parse(latest.Manifest.Version);
            bool needsIntegrityRepair = forceRepair;

            if (!forceRepair && hasExistingInstall && hasInstalledVer && remoteSemVer <= installedSemVer)
            {
                // For delta-managed installations, verify local files against installed_chunks.json
                // so missing or corrupted files are repaired seamlessly.
                if (latest.Manifest.HasDelta && latest.Manifest.Delta != null)
                {
                    InstalledChunkCache? cache = _stateStore.LoadChunkCache();
                    if (cache != null && !VerifyLocalInstallationMatchesCache(cache))
                    {
                        needsIntegrityRepair = true;
                    }
                }

                if (!needsIntegrityRepair)
                {
                    progress?.Report(new UpdateProgress($"ZSE {installedVersionLabel} ist aktuell.", 100));
                    return new UpdateOutcome(
                        UpdateOutcomeStatus.UpToDate,
                        installedVersionLabel,
                        latest.Manifest.Version,
                        existingExePath,
                        $"ZSE {installedVersionLabel} ist auf dem neuesten Stand.");
                }
            }

            if (latest.Manifest.HasDelta)
            {
                return await ApplyDeltaUpdateAsync(
                    latest,
                    hasExistingInstall,
                    installedVersionLabel,
                    existingExePath,
                    isRepair: needsIntegrityRepair,
                    progress,
                    cancellationToken).ConfigureAwait(false);
            }

            return await ApplyLegacyFullZipUpdateAsync(
                latest,
                hasExistingInstall,
                installedVersionLabel,
                existingExePath,
                progress,
                cancellationToken).ConfigureAwait(false);
        }

        private bool VerifyLocalInstallationMatchesCache(InstalledChunkCache cache)
        {
            if (cache.Files.Count == 0 || !Directory.Exists(GameDirectory))
            {
                return false;
            }

            for (int i = 0; i < cache.Files.Count; i++)
            {
                CachedFileEntry entry = cache.Files[i];
                if (!SafeRelativePath.TryNormalize(entry.RelativePath, out string safeRel, out _))
                {
                    return false;
                }

                string fullPath = SafeRelativePath.CombineUnderRootOrThrow(GameDirectory, safeRel);
                if (!File.Exists(fullPath))
                {
                    return false;
                }

                var fi = new FileInfo(fullPath);
                if (fi.Length != entry.SizeBytes)
                {
                    return false;
                }

                if (!ReleaseManifest.VerifyFileSha256(fullPath, entry.Sha256, out _))
                {
                    return false;
                }
            }

            return true;
        }

        private sealed class LocalChunkSource
        {
            public string FilePath { get; }
            public long Offset { get; }
            public int RawSize { get; }
            public bool IsFromCacheHint { get; }

            public LocalChunkSource(string filePath, long offset, int rawSize, bool isFromCacheHint)
            {
                FilePath = filePath;
                Offset = offset;
                RawSize = rawSize;
                IsFromCacheHint = isFromCacheHint;
            }
        }

        private async Task<UpdateOutcome> ApplyDeltaUpdateAsync(
            ResolvedReleaseInfo latest,
            bool hasExistingInstall,
            string installedVersionLabel,
            string existingExePath,
            bool isRepair,
            IProgress<UpdateProgress>? progress,
            CancellationToken cancellationToken)
        {
            DeltaManifestInfo deltaInfo = latest.Manifest.Delta!;
            string runId = Guid.NewGuid().ToString("N");
            string runStageDir = Path.Combine(StagingDirectory, $"delta_{runId}");
            string stagedFilesDir = Path.Combine(runStageDir, "files");
            string downloadedChunkStorePath = Path.Combine(runStageDir, "_chunks.bin");

            try
            {
                Directory.CreateDirectory(runStageDir);

                // 1. Download & SHA-256 verify ZSE_Chunks_<ver>.json.gz
                progress?.Report(new UpdateProgress($"Lade Delta-Index für ZSE {latest.Manifest.Version}...", 8));
                byte[] indexBytes = await _feedClient.DownloadBytesAsync(
                    latest.DeltaIndexDownloadUrl,
                    latest.DeltaIndexUseOctetStream,
                    cancellationToken).ConfigureAwait(false);

                if (!ReleaseManifest.VerifyBytesSha256(indexBytes, deltaInfo.IndexSha256, out string actualIndexSha))
                {
                    return new UpdateOutcome(
                        UpdateOutcomeStatus.Failed,
                        installedVersionLabel,
                        latest.Manifest.Version,
                        hasExistingInstall && File.Exists(existingExePath) ? existingExePath : string.Empty,
                        $"Delta-Index SHA-256-Prüfung fehlgeschlagen! Erwartet {deltaInfo.IndexSha256}, erhalten {actualIndexSha}.");
                }

                if (!DeltaChunkIndex.TryParseBytes(indexBytes, out DeltaChunkIndex? index, out string idxError) || index == null)
                {
                    return new UpdateOutcome(
                        UpdateOutcomeStatus.Failed,
                        installedVersionLabel,
                        latest.Manifest.Version,
                        hasExistingInstall && File.Exists(existingExePath) ? existingExePath : string.Empty,
                        $"Ungültiger Delta-Index: {idxError}");
                }

                // Ensure manifest executable exists in target index
                bool exeInIndex = index.Files.Any(f =>
                    string.Equals(f.RelativePath, latest.Manifest.ExecutableRelativePath, StringComparison.OrdinalIgnoreCase));
                if (!exeInIndex)
                {
                    return new UpdateOutcome(
                        UpdateOutcomeStatus.Failed,
                        installedVersionLabel,
                        latest.Manifest.Version,
                        hasExistingInstall && File.Exists(existingExePath) ? existingExePath : string.Empty,
                        $"Delta-Index enthält '{latest.Manifest.ExecutableRelativePath}' nicht. Update abgebrochen.");
                }

                // 2. Analyze local Game/ directory: identify unchanged files (SHA-256 verified) & build reusable 64-KB chunk index
                progress?.Report(new UpdateProgress("Prüfe lokale Dateien & vorhandene Chunks...", 14));
                InstalledChunkCache? chunkCache = _stateStore.LoadChunkCache();
                var cachedByPath = new Dictionary<string, CachedFileEntry>(StringComparer.OrdinalIgnoreCase);
                if (chunkCache != null && chunkCache.ChunkSizeBytes == index.ChunkSizeBytes)
                {
                    foreach (CachedFileEntry cfe in chunkCache.Files)
                    {
                        if (SafeRelativePath.TryNormalize(cfe.RelativePath, out string normRel, out _))
                        {
                            cachedByPath[normRel] = cfe;
                        }
                    }
                }

                var localChunkIndex = new Dictionary<string, LocalChunkSource>(StringComparer.Ordinal);
                var unchangedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var filesToBuild = new List<DeltaFileEntry>();
                var targetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (DeltaFileEntry targetFile in index.Files)
                {
                    targetPaths.Add(targetFile.RelativePath);
                    string localPath = SafeRelativePath.CombineUnderRootOrThrow(GameDirectory, targetFile.RelativePath);

                    if (File.Exists(localPath))
                    {
                        var fi = new FileInfo(localPath);
                        if (fi.Length == targetFile.SizeBytes &&
                            ReleaseManifest.VerifyFileSha256(localPath, targetFile.Sha256, out _))
                        {
                            unchangedPaths.Add(targetFile.RelativePath);
                            // Since full-file SHA-256 matched, every chunk of this file is verified at its known offset
                            long off = 0;
                            for (int c = 0; c < targetFile.ChunkIds.Count; c++)
                            {
                                DeltaChunkEntry ce = index.Chunks[targetFile.ChunkIds[c]];
                                localChunkIndex.TryAdd(ce.Sha256, new LocalChunkSource(localPath, off, ce.RawSize, isFromCacheHint: false));
                                off += ce.RawSize;
                            }

                            continue;
                        }
                    }

                    filesToBuild.Add(targetFile);
                }

                // Determine obsolete files in Game/ to delete on swap, and index reusable chunks from all other local files
                var filesToDelete = new List<string>();
                var nonUnchangedLocalFiles = new List<(string RelPath, string FullPath)>();

                if (Directory.Exists(GameDirectory))
                {
                    foreach (string existingFull in Directory.EnumerateFiles(GameDirectory, "*", SearchOption.AllDirectories))
                    {
                        string relRaw = Path.GetRelativePath(GameDirectory, existingFull);
                        if (!SafeRelativePath.TryNormalize(relRaw, out string normRel, out _))
                        {
                            continue;
                        }

                        if (!targetPaths.Contains(normRel))
                        {
                            filesToDelete.Add(normRel);
                        }

                        if (!unchangedPaths.Contains(normRel))
                        {
                            nonUnchangedLocalFiles.Add((normRel, existingFull));
                        }
                    }
                }

                // Collect unique chunk IDs required to build changed/new/repaired files
                var neededChunkIds = new HashSet<int>();
                foreach (DeltaFileEntry f in filesToBuild)
                {
                    for (int c = 0; c < f.ChunkIds.Count; c++)
                    {
                        neededChunkIds.Add(f.ChunkIds[c]);
                    }
                }

                // Index chunks from changed/deleted/moved local files (using installed_chunks.json as fast-path hint when size+mtime match)
                if (neededChunkIds.Count > 0 && nonUnchangedLocalFiles.Count > 0)
                {
                    var neededChunkShas = new HashSet<string>(
                        neededChunkIds.Select(id => index.Chunks[id].Sha256),
                        StringComparer.Ordinal);

                    byte[] scanBuf = new byte[index.ChunkSizeBytes];
                    foreach ((string relPath, string fullPath) in nonUnchangedLocalFiles)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var fi = new FileInfo(fullPath);
                        if (cachedByPath.TryGetValue(relPath, out CachedFileEntry? cachedFile) &&
                            cachedFile.SizeBytes == fi.Length &&
                            cachedFile.LastWriteTimeUtcTicks == fi.LastWriteTimeUtc.Ticks)
                        {
                            foreach (CachedChunkRef cr in cachedFile.Chunks)
                            {
                                if (neededChunkShas.Contains(cr.Sha256))
                                {
                                    localChunkIndex.TryAdd(
                                        cr.Sha256,
                                        new LocalChunkSource(fullPath, cr.Offset, cr.RawSize, isFromCacheHint: true));
                                }
                            }
                        }
                        else
                        {
                            ScanLocalFileChunks(fullPath, scanBuf, neededChunkShas, localChunkIndex);
                        }
                    }
                }

                // Verify any hinted local chunks before building the download plan so stale hints fall back to download
                var verifiedLocalChunkSources = new Dictionary<int, LocalChunkSource>();
                var missingChunkIds = new List<int>();
                foreach (int chunkId in neededChunkIds)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    DeltaChunkEntry chunk = index.Chunks[chunkId];
                    if (localChunkIndex.TryGetValue(chunk.Sha256, out LocalChunkSource? src) &&
                        src.RawSize == chunk.RawSize)
                    {
                        if (!src.IsFromCacheHint || VerifyLocalChunkOnDisk(src, chunk.Sha256))
                        {
                            verifiedLocalChunkSources[chunkId] = src;
                            continue;
                        }
                    }

                    missingChunkIds.Add(chunkId);
                }

                // 3. Plan & execute HTTP Range downloads for missing chunks only
                List<PackRangeBatch> batches = DeltaRangePlanner.BuildBatches(index, missingChunkIds);
                long plannedRangeBytes = batches.Sum(b => b.LengthBytes);
                long totalDownloadedBytes = 0;
                int totalRangeRequests = 0;

                var downloadedChunkOffsets = new Dictionary<int, (long Offset, int Length)>(missingChunkIds.Count);

                if (batches.Count > 0)
                {
                    progress?.Report(new UpdateProgress(
                        $"Lade {missingChunkIds.Count} geänderte Chunks ({plannedRangeBytes / (1024.0 * 1024.0):F2} MB)...",
                        20,
                        0,
                        plannedRangeBytes));

                    (totalDownloadedBytes, totalRangeRequests) = await DownloadAndVerifyBatchesAsync(
                        batches,
                        runStageDir,
                        downloadedChunkStorePath,
                        downloadedChunkOffsets,
                        plannedRangeBytes,
                        progress,
                        cancellationToken).ConfigureAwait(false);
                }

                // 4. Assemble changed/new files into Staging/<runId>/files/ and verify every chunk & file SHA-256
                if (filesToBuild.Count > 0)
                {
                    Directory.CreateDirectory(stagedFilesDir);
                    progress?.Report(new UpdateProgress($"Setze {filesToBuild.Count} aktualisierte Dateien zusammen...", 82));

                    using FileStream? downloadedChunkStore = downloadedChunkOffsets.Count > 0
                        ? new FileStream(downloadedChunkStorePath, FileMode.Open, FileAccess.Read, FileShare.Read, 131072)
                        : null;

                    var localReadCache = new Dictionary<string, FileStream>(StringComparer.OrdinalIgnoreCase);
                    try
                    {
                        for (int i = 0; i < filesToBuild.Count; i++)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            DeltaFileEntry targetFile = filesToBuild[i];
                            string stagedPath = SafeRelativePath.CombineUnderRootOrThrow(stagedFilesDir, targetFile.RelativePath);
                            string? parentDir = Path.GetDirectoryName(stagedPath);
                            if (!string.IsNullOrEmpty(parentDir))
                            {
                                Directory.CreateDirectory(parentDir);
                            }

                            AssembleAndVerifyStagedFile(
                                targetFile,
                                index,
                                stagedPath,
                                verifiedLocalChunkSources,
                                downloadedChunkOffsets,
                                downloadedChunkStore,
                                localReadCache);

                            int pct = 82 + (int)(((i + 1L) * 10L) / filesToBuild.Count);
                            progress?.Report(new UpdateProgress($"Verifiziere Dateien ({i + 1}/{filesToBuild.Count})...", pct));
                        }
                    }
                    finally
                    {
                        foreach (FileStream fs in localReadCache.Values)
                        {
                            fs.Dispose();
                        }
                    }
                }

                // 5. Fast atomic in-place swap with full rollback (handles replaced, added, and deleted files)
                if (hasExistingInstall && _processChecker != null && _processChecker.IsGameRunning(existingExePath))
                {
                    return new UpdateOutcome(
                        UpdateOutcomeStatus.Failed,
                        installedVersionLabel,
                        latest.Manifest.Version,
                        File.Exists(existingExePath) ? existingExePath : string.Empty,
                        GameRunningErrorMessage,
                        usedDeltaUpdate: true,
                        blockedByRunningProcess: true);
                }

                progress?.Report(new UpdateProgress("Wende Update atomar an...", 94));
                PerformIncrementalAtomicSwapWithRollback(stagedFilesDir, filesToBuild, filesToDelete);

                // 6. Persist updated chunk cache + installed state atomically
                InstalledChunkCache updatedCache = BuildInstalledChunkCache(index, deltaInfo.IndexSha256);
                _stateStore.SaveChunkCache(updatedCache);

                var newState = new InstalledGameState
                {
                    Version = latest.Manifest.Version,
                    InstalledAtUtc = DateTime.UtcNow.ToString("O"),
                    ExecutableRelativePath = latest.Manifest.ExecutableRelativePath,
                    PackageSha256 = latest.Manifest.PackageSha256 ?? string.Empty,
                    DeltaIndexSha256 = deltaInfo.IndexSha256
                };
                _stateStore.Save(newState);

                TryDeleteDirectory(BackupDirectory);

                string finalExePath = GetInstalledExecutablePath(newState);
                UpdateOutcomeStatus status = hasExistingInstall ? UpdateOutcomeStatus.Updated : UpdateOutcomeStatus.Installed;
                string verb = isRepair
                    ? $"Version {latest.Manifest.Version} erfolgreich repariert"
                    : (hasExistingInstall
                        ? $"erfolgreich per Delta-Update auf Version {latest.Manifest.Version} aktualisiert"
                        : $"Version {latest.Manifest.Version} erfolgreich installiert");

                progress?.Report(new UpdateProgress($"ZSE {latest.Manifest.Version} bereit!", 100));
                return new UpdateOutcome(
                    status,
                    latest.Manifest.Version,
                    latest.Manifest.Version,
                    finalExePath,
                    $"ZSE {verb} ({totalDownloadedBytes / (1024.0 * 1024.0):F2} MB geladen).",
                    usedDeltaUpdate: true,
                    downloadedBytes: totalDownloadedBytes,
                    rangeRequestCount: totalRangeRequests,
                    reusedChunkCount: verifiedLocalChunkSources.Count,
                    downloadedChunkCount: missingChunkIds.Count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new UpdateOutcome(
                    UpdateOutcomeStatus.Failed,
                    installedVersionLabel,
                    latest.Manifest.Version,
                    hasExistingInstall && File.Exists(existingExePath) ? existingExePath : string.Empty,
                    $"Delta-Update auf {latest.Manifest.Version} fehlgeschlagen: {ex.Message}",
                    usedDeltaUpdate: true);
            }
            finally
            {
                TryDeleteDirectory(runStageDir);
            }
        }

        private async Task<(long TotalBytes, int RequestCount)> DownloadAndVerifyBatchesAsync(
            List<PackRangeBatch> batches,
            string runStageDir,
            string chunkStorePath,
            Dictionary<int, (long Offset, int Length)> downloadedChunkOffsets,
            long plannedRangeBytes,
            IProgress<UpdateProgress>? progress,
            CancellationToken cancellationToken)
        {
            long totalDownloadedBytes = 0;
            int totalRequests = 0;
            long completedSpanBytes = 0;

            var storeLock = new object();
            var fallbackPackFiles = new ConcurrentDictionary<int, string>();
            var fallbackPackLocks = new ConcurrentDictionary<int, SemaphoreSlim>();

            using var storeStream = new FileStream(chunkStorePath, FileMode.Create, FileAccess.Write, FileShare.None, 131072);
            using var concurrency = new SemaphoreSlim(_maxParallelRangeRequests);

            async Task ProcessBatchAsync(PackRangeBatch batch)
            {
                await concurrency.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    byte[] batchData;
                    long batchBaseOffset;

                    // If an earlier batch for this pack already hit a 200 OK full-pack fallback, read locally!
                    if (fallbackPackFiles.TryGetValue(batch.Pack.PackId, out string? existingFallbackPath))
                    {
                        batchData = ReadSliceFromFile(existingFallbackPath, batch.StartByte, checked((int)batch.LengthBytes));
                        batchBaseOffset = batch.StartByte;
                    }
                    else
                    {
                        SemaphoreSlim packGate = fallbackPackLocks.GetOrAdd(batch.Pack.PackId, _ => new SemaphoreSlim(1, 1));
                        // Quick check under no contention; if another request is saving a fallback pack, wait briefly.
                        RangeDownloadResult dl = await _feedClient.DownloadRangeAsync(
                            batch.Pack,
                            batch.StartByte,
                            batch.EndByteInclusive,
                            cancellationToken).ConfigureAwait(false);

                        Interlocked.Increment(ref totalRequests);
                        Interlocked.Add(ref totalDownloadedBytes, dl.Data.LongLength);

                        if (dl.IsFullContentFallback)
                        {
                            await packGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                            try
                            {
                                if (!fallbackPackFiles.ContainsKey(batch.Pack.PackId))
                                {
                                    string fbPath = Path.Combine(runStageDir, $"fallback_pack_{batch.Pack.PackId}.pack");
                                    await File.WriteAllBytesAsync(fbPath, dl.Data, cancellationToken).ConfigureAwait(false);
                                    fallbackPackFiles[batch.Pack.PackId] = fbPath;
                                }
                            }
                            finally
                            {
                                packGate.Release();
                            }

                            batchData = dl.Data;
                            batchBaseOffset = 0;
                        }
                        else
                        {
                            batchData = dl.Data;
                            batchBaseOffset = dl.RangeStart;
                        }
                    }

                    // Decompress and SHA-256 verify every chunk in this batch before writing to chunk store
                    var verifiedChunks = new List<(int ChunkId, byte[] RawBytes)>(batch.Chunks.Count);
                    for (int i = 0; i < batch.Chunks.Count; i++)
                    {
                        PlannedChunkDownload planned = batch.Chunks[i];
                        long relOffLong = planned.Chunk.Offset - batchBaseOffset;
                        if (relOffLong < 0 || relOffLong + planned.Chunk.CompressedSize > batchData.LongLength)
                        {
                            throw new InvalidDataException(
                                $"Downloaded range buffer for pack '{batch.Pack.AssetName}' does not cover chunk {planned.ChunkId}.");
                        }

                        int relOff = checked((int)relOffLong);
                        byte[] raw = DeltaChunkIndex.DecompressChunkDeflate(
                            batchData,
                            relOff,
                            planned.Chunk.CompressedSize,
                            planned.Chunk.RawSize);

                        if (!ReleaseManifest.VerifyBytesSha256(raw, planned.Chunk.Sha256, out string actualSha))
                        {
                            throw new InvalidDataException(
                                $"Chunk SHA-256 mismatch for chunk {planned.ChunkId} in '{batch.Pack.AssetName}': expected {planned.Chunk.Sha256}, got {actualSha}.");
                        }

                        verifiedChunks.Add((planned.ChunkId, raw));
                    }

                    lock (storeLock)
                    {
                        for (int i = 0; i < verifiedChunks.Count; i++)
                        {
                            (int chunkId, byte[] raw) = verifiedChunks[i];
                            long writePos = storeStream.Position;
                            storeStream.Write(raw, 0, raw.Length);
                            downloadedChunkOffsets[chunkId] = (writePos, raw.Length);
                        }
                    }

                    long done = Interlocked.Add(ref completedSpanBytes, batch.LengthBytes);
                    int pct = plannedRangeBytes > 0
                        ? (int)Math.Clamp(20 + (done * 60L) / plannedRangeBytes, 20, 80)
                        : 80;
                    progress?.Report(new UpdateProgress(
                        $"Lade Delta-Chunks herunter...",
                        pct,
                        Interlocked.Read(ref totalDownloadedBytes),
                        plannedRangeBytes));
                }
                finally
                {
                    concurrency.Release();
                }
            }

            try
            {
                var tasks = new List<Task>(batches.Count);
                for (int i = 0; i < batches.Count; i++)
                {
                    tasks.Add(ProcessBatchAsync(batches[i]));
                }

                await Task.WhenAll(tasks).ConfigureAwait(false);
                storeStream.Flush();
            }
            finally
            {
                foreach (SemaphoreSlim gate in fallbackPackLocks.Values)
                {
                    gate.Dispose();
                }
            }

            return (totalDownloadedBytes, totalRequests);
        }

        private static byte[] ReadSliceFromFile(string filePath, long offset, int length)
        {
            byte[] data = new byte[length];
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            fs.Seek(offset, SeekOrigin.Begin);
            ReadExactly(fs, data, 0, length);
            return data;
        }

        private static void ScanLocalFileChunks(
            string fullPath,
            byte[] buffer,
            HashSet<string> neededChunkShas,
            Dictionary<string, LocalChunkSource> localChunkIndex)
        {
            try
            {
                using FileStream fs = File.OpenRead(fullPath);
                long offset = 0;
                while (true)
                {
                    int read = ReadUpTo(fs, buffer);
                    if (read == 0)
                    {
                        break;
                    }

                    string sha = ReleaseManifest.ComputeBytesSha256Hex(buffer.AsSpan(0, read));
                    if (neededChunkShas.Contains(sha))
                    {
                        localChunkIndex.TryAdd(sha, new LocalChunkSource(fullPath, offset, read, isFromCacheHint: false));
                    }

                    offset += read;
                }
            }
            catch
            {
                // Ignore unreadable local files; missing chunks will be downloaded cleanly.
            }
        }

        private static bool VerifyLocalChunkOnDisk(LocalChunkSource src, string expectedSha256)
        {
            try
            {
                byte[] buf = new byte[src.RawSize];
                using var fs = new FileStream(src.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (fs.Length < src.Offset + src.RawSize)
                {
                    return false;
                }

                fs.Seek(src.Offset, SeekOrigin.Begin);
                ReadExactly(fs, buf, 0, src.RawSize);
                return ReleaseManifest.VerifyBytesSha256(buf, expectedSha256, out _);
            }
            catch
            {
                return false;
            }
        }

        private static void AssembleAndVerifyStagedFile(
            DeltaFileEntry targetFile,
            DeltaChunkIndex index,
            string stagedPath,
            Dictionary<int, LocalChunkSource> localSources,
            Dictionary<int, (long Offset, int Length)> downloadedSources,
            FileStream? downloadedChunkStore,
            Dictionary<string, FileStream> openLocalFiles)
        {
            using IncrementalHash fileHasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var output = new FileStream(stagedPath, FileMode.Create, FileAccess.Write, FileShare.None, 131072);

            byte[] chunkBuffer = new byte[index.ChunkSizeBytes];
            long totalWritten = 0;

            for (int i = 0; i < targetFile.ChunkIds.Count; i++)
            {
                int chunkId = targetFile.ChunkIds[i];
                DeltaChunkEntry chunkEntry = index.Chunks[chunkId];
                int rawSize = chunkEntry.RawSize;

                if (downloadedSources.TryGetValue(chunkId, out (long Offset, int Length) dlLoc))
                {
                    if (downloadedChunkStore == null || dlLoc.Length != rawSize)
                    {
                        throw new InvalidDataException($"Downloaded chunk {chunkId} is missing or size-mismatched.");
                    }

                    downloadedChunkStore.Seek(dlLoc.Offset, SeekOrigin.Begin);
                    ReadExactly(downloadedChunkStore, chunkBuffer, 0, rawSize);
                }
                else if (localSources.TryGetValue(chunkId, out LocalChunkSource? localSrc))
                {
                    if (!openLocalFiles.TryGetValue(localSrc.FilePath, out FileStream? localFs))
                    {
                        localFs = new FileStream(localSrc.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                        openLocalFiles[localSrc.FilePath] = localFs;
                    }

                    localFs.Seek(localSrc.Offset, SeekOrigin.Begin);
                    ReadExactly(localFs, chunkBuffer, 0, rawSize);
                }
                else
                {
                    throw new InvalidDataException($"Required chunk {chunkId} for '{targetFile.RelativePath}' is unavailable.");
                }

                ReadOnlySpan<byte> chunkSpan = chunkBuffer.AsSpan(0, rawSize);
                if (!ReleaseManifest.VerifyBytesSha256(chunkSpan, chunkEntry.Sha256, out string actualChunkSha))
                {
                    throw new InvalidDataException(
                        $"Chunk integrity check failed while assembling '{targetFile.RelativePath}' (chunk {chunkId}): expected {chunkEntry.Sha256}, got {actualChunkSha}.");
                }

                fileHasher.AppendData(chunkSpan);
                output.Write(chunkSpan);
                totalWritten += rawSize;
            }

            output.Flush();

            string assembledSha = Convert.ToHexString(fileHasher.GetHashAndReset()).ToLowerInvariant();
            if (totalWritten != targetFile.SizeBytes || !ReleaseManifest.FixedTimeEqualsAscii(assembledSha, targetFile.Sha256))
            {
                throw new InvalidDataException(
                    $"File SHA-256 verification failed for '{targetFile.RelativePath}': expected {targetFile.Sha256} ({targetFile.SizeBytes} B), got {assembledSha} ({totalWritten} B).");
            }
        }

        private void PerformIncrementalAtomicSwapWithRollback(
            string stagedFilesDir,
            List<DeltaFileEntry> stagedFiles,
            List<string> filesToDelete)
        {
            TryDeleteDirectory(BackupDirectory);
            Directory.CreateDirectory(GameDirectory);

            var backedUpFiles = new List<(string BackupPath, string GamePath)>();
            var placedNewFiles = new List<string>();

            try
            {
                // 1. Move deleted files out of Game/ -> Game.bak/
                for (int i = 0; i < filesToDelete.Count; i++)
                {
                    string rel = filesToDelete[i];
                    string gamePath = SafeRelativePath.CombineUnderRootOrThrow(GameDirectory, rel);
                    if (!File.Exists(gamePath))
                    {
                        continue;
                    }

                    string bakPath = SafeRelativePath.CombineUnderRootOrThrow(BackupDirectory, rel);
                    EnsureParentDir(bakPath);
                    MoveFile(gamePath, bakPath);
                    backedUpFiles.Add((bakPath, gamePath));
                }

                // 2. Move replaced files out of Game/ -> Game.bak/
                var replacedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < stagedFiles.Count; i++)
                {
                    string rel = stagedFiles[i].RelativePath;
                    string gamePath = SafeRelativePath.CombineUnderRootOrThrow(GameDirectory, rel);
                    if (!File.Exists(gamePath))
                    {
                        continue;
                    }

                    string bakPath = SafeRelativePath.CombineUnderRootOrThrow(BackupDirectory, rel);
                    EnsureParentDir(bakPath);
                    MoveFile(gamePath, bakPath);
                    backedUpFiles.Add((bakPath, gamePath));
                    replacedSet.Add(rel);
                }

                // 3. Move staged files into Game/
                for (int i = 0; i < stagedFiles.Count; i++)
                {
                    string rel = stagedFiles[i].RelativePath;
                    string stagedPath = SafeRelativePath.CombineUnderRootOrThrow(stagedFilesDir, rel);
                    string gamePath = SafeRelativePath.CombineUnderRootOrThrow(GameDirectory, rel);
                    EnsureParentDir(gamePath);
                    MoveFile(stagedPath, gamePath);
                    if (!replacedSet.Contains(rel))
                    {
                        placedNewFiles.Add(gamePath);
                    }
                }

                // 4. Clean up empty subdirectories left behind by deleted files
                PruneEmptySubdirectories(GameDirectory);
            }
            catch
            {
                // Full rollback: remove newly added files and restore all backed-up (replaced + deleted) files
                for (int i = placedNewFiles.Count - 1; i >= 0; i--)
                {
                    TryDeleteFile(placedNewFiles[i]);
                }

                for (int i = backedUpFiles.Count - 1; i >= 0; i--)
                {
                    (string bakPath, string gamePath) = backedUpFiles[i];
                    try
                    {
                        if (File.Exists(gamePath))
                        {
                            File.Delete(gamePath);
                        }

                        if (File.Exists(bakPath))
                        {
                            EnsureParentDir(gamePath);
                            File.Move(bakPath, gamePath, overwrite: true);
                        }
                    }
                    catch
                    {
                        // Best-effort rollback; original exception still propagates
                    }
                }

                PruneEmptySubdirectories(GameDirectory);
                TryDeleteDirectory(BackupDirectory);
                throw;
            }
        }

        private InstalledChunkCache BuildInstalledChunkCache(DeltaChunkIndex index, string deltaIndexSha256)
        {
            var cache = new InstalledChunkCache
            {
                SchemaVersion = InstalledChunkCache.CurrentSchemaVersion,
                Version = index.Version,
                DeltaIndexSha256 = deltaIndexSha256,
                ChunkSizeBytes = index.ChunkSizeBytes,
                Files = new List<CachedFileEntry>(index.Files.Count)
            };

            foreach (DeltaFileEntry f in index.Files)
            {
                string fullPath = SafeRelativePath.CombineUnderRootOrThrow(GameDirectory, f.RelativePath);
                long mtimeTicks = File.Exists(fullPath) ? File.GetLastWriteTimeUtc(fullPath).Ticks : 0L;

                var chunkRefs = new List<CachedChunkRef>(f.ChunkIds.Count);
                long offset = 0;
                for (int i = 0; i < f.ChunkIds.Count; i++)
                {
                    DeltaChunkEntry c = index.Chunks[f.ChunkIds[i]];
                    chunkRefs.Add(new CachedChunkRef
                    {
                        Offset = offset,
                        RawSize = c.RawSize,
                        Sha256 = c.Sha256
                    });
                    offset += c.RawSize;
                }

                cache.Files.Add(new CachedFileEntry
                {
                    RelativePath = f.RelativePath,
                    SizeBytes = f.SizeBytes,
                    LastWriteTimeUtcTicks = mtimeTicks,
                    Sha256 = f.Sha256,
                    Chunks = chunkRefs
                });
            }

            return cache;
        }

        private async Task<UpdateOutcome> ApplyLegacyFullZipUpdateAsync(
            ResolvedReleaseInfo latest,
            bool hasExistingInstall,
            string installedVersionLabel,
            string existingExePath,
            IProgress<UpdateProgress>? progress,
            CancellationToken cancellationToken)
        {
            string runId = Guid.NewGuid().ToString("N");
            string zipPath = Path.Combine(StagingDirectory, $"pkg_{runId}.zip");
            string extractDir = Path.Combine(StagingDirectory, $"extract_{runId}");

            try
            {
                Directory.CreateDirectory(StagingDirectory);

                progress?.Report(new UpdateProgress($"Lade ZSE {latest.Manifest.Version} herunter...", 10));
                await _feedClient.DownloadPackageAsync(latest, zipPath, progress, cancellationToken).ConfigureAwait(false);
                long downloadedBytes = File.Exists(zipPath) ? new FileInfo(zipPath).Length : 0L;

                progress?.Report(new UpdateProgress("Prüfe SHA-256-Prüfsumme...", 82));
                if (!ReleaseManifest.VerifyFileSha256(zipPath, latest.Manifest.PackageSha256 ?? string.Empty, out string actualHash))
                {
                    return new UpdateOutcome(
                        UpdateOutcomeStatus.Failed,
                        installedVersionLabel,
                        latest.Manifest.Version,
                        hasExistingInstall ? existingExePath : string.Empty,
                        $"SHA-256-Prüfung fehlgeschlagen! Erwartet {latest.Manifest.PackageSha256}, erhalten {actualHash}. Vorherige Version bleibt unangetastet.");
                }

                progress?.Report(new UpdateProgress("Entpacke Spiel-Dateien...", 88));
                ExtractZipSafely(zipPath, extractDir);

                string candidateGameRoot = ResolveExtractedGameRoot(extractDir, latest.Manifest.ExecutableRelativePath);
                string candidateExe = SafeRelativePath.CombineUnderRootOrThrow(candidateGameRoot, latest.Manifest.ExecutableRelativePath);
                if (!File.Exists(candidateExe))
                {
                    return new UpdateOutcome(
                        UpdateOutcomeStatus.Failed,
                        installedVersionLabel,
                        latest.Manifest.Version,
                        hasExistingInstall ? existingExePath : string.Empty,
                        $"Update-Archiv enthält '{latest.Manifest.ExecutableRelativePath}' nicht. Update abgebrochen.");
                }

                if (hasExistingInstall && _processChecker != null && _processChecker.IsGameRunning(existingExePath))
                {
                    return new UpdateOutcome(
                        UpdateOutcomeStatus.Failed,
                        installedVersionLabel,
                        latest.Manifest.Version,
                        File.Exists(existingExePath) ? existingExePath : string.Empty,
                        GameRunningErrorMessage,
                        usedDeltaUpdate: false,
                        blockedByRunningProcess: true);
                }

                progress?.Report(new UpdateProgress("Installiere Update atomar...", 94));
                PerformAtomicSwapWithRollback(candidateGameRoot);

                _stateStore.DeleteChunkCache();
                var newState = new InstalledGameState
                {
                    Version = latest.Manifest.Version,
                    InstalledAtUtc = DateTime.UtcNow.ToString("O"),
                    ExecutableRelativePath = latest.Manifest.ExecutableRelativePath,
                    PackageSha256 = latest.Manifest.PackageSha256 ?? string.Empty
                };
                _stateStore.Save(newState);

                TryDeleteDirectory(BackupDirectory);

                string finalExePath = GetInstalledExecutablePath(newState);
                UpdateOutcomeStatus status = hasExistingInstall ? UpdateOutcomeStatus.Updated : UpdateOutcomeStatus.Installed;
                string verb = hasExistingInstall
                    ? $"erfolgreich auf Version {latest.Manifest.Version} aktualisiert"
                    : $"Version {latest.Manifest.Version} erfolgreich installiert";

                progress?.Report(new UpdateProgress($"ZSE {latest.Manifest.Version} bereit!", 100));
                return new UpdateOutcome(
                    status,
                    latest.Manifest.Version,
                    latest.Manifest.Version,
                    finalExePath,
                    $"ZSE {verb}.",
                    usedDeltaUpdate: false,
                    downloadedBytes: downloadedBytes);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new UpdateOutcome(
                    UpdateOutcomeStatus.Failed,
                    installedVersionLabel,
                    latest.Manifest.Version,
                    hasExistingInstall && File.Exists(existingExePath) ? existingExePath : string.Empty,
                    $"Update auf {latest.Manifest.Version} fehlgeschlagen: {ex.Message}");
            }
            finally
            {
                TryDeleteFile(zipPath);
                TryDeleteDirectory(extractDir);
            }
        }

        private void PerformAtomicSwapWithRollback(string stagedGameRoot)
        {
            TryDeleteDirectory(BackupDirectory);

            bool movedOldToBackup = false;
            try
            {
                if (Directory.Exists(GameDirectory))
                {
                    MoveDirectory(GameDirectory, BackupDirectory);
                    movedOldToBackup = true;
                }

                MoveDirectory(stagedGameRoot, GameDirectory);
            }
            catch
            {
                // Roll back cleanly so an existing installation is NEVER left broken
                TryDeleteDirectory(GameDirectory);
                if (movedOldToBackup && Directory.Exists(BackupDirectory))
                {
                    try
                    {
                        Directory.Move(BackupDirectory, GameDirectory);
                    }
                    catch
                    {
                        // Best-effort rollback; original exception still propagates
                    }
                }

                throw;
            }
        }

        private void MoveDirectory(string source, string destination)
        {
            if (_directoryMoveOverride != null)
            {
                _directoryMoveOverride(source, destination);
                return;
            }

            Directory.Move(source, destination);
        }

        private void MoveFile(string source, string destination)
        {
            if (_fileMoveOverride != null)
            {
                _fileMoveOverride(source, destination);
                return;
            }

            File.Move(source, destination, overwrite: true);
        }

        public static void ExtractZipSafely(string zipPath, string destinationDirectory)
        {
            Directory.CreateDirectory(destinationDirectory);
            string fullDestRoot = Path.GetFullPath(destinationDirectory);
            if (!fullDestRoot.EndsWith(Path.DirectorySeparatorChar))
            {
                fullDestRoot += Path.DirectorySeparatorChar;
            }

            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                string targetPath = Path.GetFullPath(Path.Combine(fullDestRoot, entry.FullName));
                if (!targetPath.StartsWith(fullDestRoot, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"Zip-Slip path traversal detected in archive entry: '{entry.FullName}'.");
                }

                if (string.IsNullOrEmpty(entry.Name))
                {
                    Directory.CreateDirectory(targetPath);
                    continue;
                }

                string? parentDir = Path.GetDirectoryName(targetPath);
                if (!string.IsNullOrEmpty(parentDir))
                {
                    Directory.CreateDirectory(parentDir);
                }

                entry.ExtractToFile(targetPath, overwrite: true);
            }
        }

        private static string ResolveExtractedGameRoot(string extractDir, string exeRelativePath)
        {
            if (File.Exists(SafeRelativePath.CombineUnderRootOrThrow(extractDir, exeRelativePath)))
            {
                return extractDir;
            }

            string[] subDirs = Directory.GetDirectories(extractDir);
            string[] rootFiles = Directory.GetFiles(extractDir);
            if (subDirs.Length == 1 && rootFiles.Length == 0)
            {
                string nested = subDirs[0];
                if (File.Exists(SafeRelativePath.CombineUnderRootOrThrow(nested, exeRelativePath)))
                {
                    return nested;
                }
            }

            return extractDir;
        }

        private static int ReadUpTo(Stream stream, byte[] buffer)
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

        private static void ReadExactly(Stream stream, byte[] buffer, int offset, int count)
        {
            int remaining = count;
            int currentOffset = offset;
            while (remaining > 0)
            {
                int read = stream.Read(buffer, currentOffset, remaining);
                if (read == 0)
                {
                    throw new EndOfStreamException($"Unexpected EOF while reading {count} bytes (remaining {remaining}).");
                }

                currentOffset += read;
                remaining -= read;
            }
        }

        private static void EnsureParentDir(string filePath)
        {
            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        private static void PruneEmptySubdirectories(string rootDir)
        {
            if (!Directory.Exists(rootDir))
            {
                return;
            }

            try
            {
                string[] dirs = Directory.GetDirectories(rootDir, "*", SearchOption.AllDirectories);
                Array.Sort(dirs, (a, b) => b.Length.CompareTo(a.Length));
                for (int i = 0; i < dirs.Length; i++)
                {
                    try
                    {
                        if (Directory.Exists(dirs[i]) && Directory.GetFileSystemEntries(dirs[i]).Length == 0)
                        {
                            Directory.Delete(dirs[i]);
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        private static bool IsNetworkOrOfflineException(Exception ex, CancellationToken callerToken)
        {
            if (ex is HttpRequestException)
            {
                return true;
            }

            if (ex is TaskCanceledException && !callerToken.IsCancellationRequested)
            {
                return true;
            }

            return false;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            }
            catch
            {
            }
        }
    }
}
