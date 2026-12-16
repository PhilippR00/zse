using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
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
        public bool CanLaunchGame => !string.IsNullOrWhiteSpace(GameExecutablePath) && File.Exists(GameExecutablePath);

        public UpdateOutcome(
            UpdateOutcomeStatus status,
            string installedVersion,
            string remoteVersion,
            string gameExecutablePath,
            string message)
        {
            Status = status;
            InstalledVersion = installedVersion;
            RemoteVersion = remoteVersion;
            GameExecutablePath = gameExecutablePath;
            Message = message;
        }
    }

    /// <summary>
    /// Performs SHA-256 verified downloads, Zip-Slip-safe extraction, atomic directory swap with rollback,
    /// and offline fallback without ever touching AppData/LocalLow savegames (ZSE_Profiles / ZSE_Settings).
    /// </summary>
    public sealed class AtomicGameUpdater
    {
        public const string GameSubFolderName = "Game";
        public const string StagingSubFolderName = "Staging";
        public const string BackupSubFolderName = "Game.bak";

        private readonly string _installRoot;
        private readonly IReleaseFeedClient _feedClient;
        private readonly InstalledStateStore _stateStore;
        private readonly string _defaultExeRelativePath;
        private readonly Action<string, string>? _directoryMoveOverride;

        public string InstallRoot => _installRoot;
        public string GameDirectory => Path.Combine(_installRoot, GameSubFolderName);
        public string StagingDirectory => Path.Combine(_installRoot, StagingSubFolderName);
        public string BackupDirectory => Path.Combine(_installRoot, BackupSubFolderName);

        public AtomicGameUpdater(
            string installRoot,
            IReleaseFeedClient feedClient,
            string defaultExeRelativePath = LauncherConfig.DefaultGameExeRelativePath,
            Action<string, string>? directoryMoveOverride = null)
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
        }

        public string GetInstalledExecutablePath(InstalledGameState? state = null)
        {
            InstalledGameState? effective = state ?? _stateStore.Load();
            string rel = effective != null && !string.IsNullOrWhiteSpace(effective.ExecutableRelativePath)
                ? effective.ExecutableRelativePath
                : _defaultExeRelativePath;
            return Path.Combine(GameDirectory, rel);
        }

        public async Task<UpdateOutcome> EnsureUpToDateAsync(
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

            SemanticVersion remoteSemVer = SemanticVersion.Parse(latest.Manifest.Version);

            if (hasExistingInstall && hasInstalledVer && remoteSemVer <= installedSemVer)
            {
                progress?.Report(new UpdateProgress($"ZSE {installedVersionLabel} ist aktuell.", 100));
                return new UpdateOutcome(
                    UpdateOutcomeStatus.UpToDate,
                    installedVersionLabel,
                    latest.Manifest.Version,
                    existingExePath,
                    $"ZSE {installedVersionLabel} ist auf dem neuesten Stand.");
            }

            string runId = Guid.NewGuid().ToString("N");
            string zipPath = Path.Combine(StagingDirectory, $"pkg_{runId}.zip");
            string extractDir = Path.Combine(StagingDirectory, $"extract_{runId}");

            try
            {
                Directory.CreateDirectory(StagingDirectory);

                progress?.Report(new UpdateProgress($"Lade ZSE {latest.Manifest.Version} herunter...", 10));
                await _feedClient.DownloadPackageAsync(latest, zipPath, progress, cancellationToken).ConfigureAwait(false);

                progress?.Report(new UpdateProgress("Prüfe SHA-256-Prüfsumme...", 82));
                if (!ReleaseManifest.VerifyFileSha256(zipPath, latest.Manifest.PackageSha256, out string actualHash))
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
                string candidateExe = Path.Combine(candidateGameRoot, latest.Manifest.ExecutableRelativePath);
                if (!File.Exists(candidateExe))
                {
                    return new UpdateOutcome(
                        UpdateOutcomeStatus.Failed,
                        installedVersionLabel,
                        latest.Manifest.Version,
                        hasExistingInstall ? existingExePath : string.Empty,
                        $"Update-Archiv enthält '{latest.Manifest.ExecutableRelativePath}' nicht. Update abgebrochen.");
                }

                progress?.Report(new UpdateProgress("Installiere Update atomar...", 94));
                PerformAtomicSwapWithRollback(candidateGameRoot);

                var newState = new InstalledGameState
                {
                    Version = latest.Manifest.Version,
                    InstalledAtUtc = DateTime.UtcNow.ToString("O"),
                    ExecutableRelativePath = latest.Manifest.ExecutableRelativePath,
                    PackageSha256 = latest.Manifest.PackageSha256
                };
                _stateStore.Save(newState);

                TryDeleteDirectory(BackupDirectory);

                string finalExePath = GetInstalledExecutablePath(newState);
                UpdateOutcomeStatus status = hasExistingInstall ? UpdateOutcomeStatus.Updated : UpdateOutcomeStatus.Installed;
                string verb = hasExistingInstall ? $"erfolgreich auf Version {latest.Manifest.Version} aktualisiert" : $"Version {latest.Manifest.Version} erfolgreich installiert";

                progress?.Report(new UpdateProgress($"ZSE {latest.Manifest.Version} bereit!", 100));
                return new UpdateOutcome(
                    status,
                    latest.Manifest.Version,
                    latest.Manifest.Version,
                    finalExePath,
                    $"ZSE {verb}.");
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
            if (File.Exists(Path.Combine(extractDir, exeRelativePath)))
            {
                return extractDir;
            }

            // Support ZIP packages wrapped in a single top-level directory (e.g. ZSE_Win64_0.1.0/zse.exe)
            string[] subDirs = Directory.GetDirectories(extractDir);
            string[] rootFiles = Directory.GetFiles(extractDir);
            if (subDirs.Length == 1 && rootFiles.Length == 0)
            {
                string nested = subDirs[0];
                if (File.Exists(Path.Combine(nested, exeRelativePath)))
                {
                    return nested;
                }
            }

            return extractDir;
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
