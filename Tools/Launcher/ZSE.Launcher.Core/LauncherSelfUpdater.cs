using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ZSE.Launcher.Core
{
    public enum SelfUpdateStatus
    {
        NotNeeded = 0,
        SkippedByGuard = 1,
        RestartRequired = 2,
        Failed = 3
    }

    public sealed class SelfUpdateResult
    {
        public SelfUpdateStatus Status { get; }
        public string Message { get; }
        public IReadOnlyList<string> RestartArguments { get; }

        public SelfUpdateResult(SelfUpdateStatus status, string message, IReadOnlyList<string>? restartArguments = null)
        {
            Status = status;
            Message = message;
            RestartArguments = restartArguments ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// Safe Windows launcher self-updater:
    /// Downloads new binary to &lt;exe&gt;.new, verifies SHA-256, renames running &lt;exe&gt; -&gt; &lt;exe&gt;.old,
    /// moves .new -&gt; &lt;exe&gt;, restarts with original args + --skip-self-update (loop guard),
    /// and cleans up .old on the next launch.
    /// </summary>
    public sealed class LauncherSelfUpdater
    {
        public const string SkipSelfUpdateArg = "--skip-self-update";
        public const string NewBinarySuffix = ".new";
        public const string OldBinarySuffix = ".old";

        private readonly Func<string, bool, string, IProgress<UpdateProgress>?, CancellationToken, Task> _downloadFileAsync;
        private readonly Action<string, string> _moveFile;
        private readonly Action<string, IReadOnlyList<string>> _startProcess;

        public LauncherSelfUpdater(
            IReleaseFeedClient feedClient,
            Action<string, string>? moveFileOverride = null,
            Action<string, IReadOnlyList<string>>? startProcessOverride = null)
            : this(
                (url, octet, dest, prog, ct) => feedClient.DownloadFileAsync(url, octet, dest, prog, ct),
                moveFileOverride,
                startProcessOverride)
        {
            if (feedClient == null) throw new ArgumentNullException(nameof(feedClient));
        }

        public LauncherSelfUpdater(
            Func<string, bool, string, IProgress<UpdateProgress>?, CancellationToken, Task> downloadFileAsync,
            Action<string, string>? moveFileOverride = null,
            Action<string, IReadOnlyList<string>>? startProcessOverride = null)
        {
            _downloadFileAsync = downloadFileAsync ?? throw new ArgumentNullException(nameof(downloadFileAsync));
            _moveFile = moveFileOverride ?? ((src, dst) => File.Move(src, dst, overwrite: true));
            _startProcess = startProcessOverride ?? DefaultStartProcess;
        }

        public static void CleanupOldBinary(string currentExePath)
        {
            if (string.IsNullOrWhiteSpace(currentExePath))
            {
                return;
            }

            TryDeleteWithShortRetry(currentExePath + OldBinarySuffix);
            TryDeleteWithShortRetry(currentExePath + NewBinarySuffix);
        }

        public static bool HasSkipSelfUpdateArg(IEnumerable<string>? args)
        {
            if (args == null)
            {
                return false;
            }

            foreach (string arg in args)
            {
                if (string.Equals(arg, SkipSelfUpdateArg, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static IReadOnlyList<string> BuildRestartArguments(IEnumerable<string>? originalArgs)
        {
            var result = new List<string>();
            bool hasSkip = false;
            if (originalArgs != null)
            {
                foreach (string arg in originalArgs)
                {
                    if (string.Equals(arg, SkipSelfUpdateArg, StringComparison.OrdinalIgnoreCase))
                    {
                        hasSkip = true;
                    }

                    result.Add(arg);
                }
            }

            if (!hasSkip)
            {
                result.Add(SkipSelfUpdateArg);
            }

            return result;
        }

        public async Task<SelfUpdateResult> TryApplySelfUpdateAsync(
            ResolvedReleaseInfo release,
            string currentExePath,
            string? currentLauncherVersion,
            IReadOnlyList<string>? originalArgs,
            IProgress<UpdateProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (release == null) throw new ArgumentNullException(nameof(release));

            if (HasSkipSelfUpdateArg(originalArgs))
            {
                return new SelfUpdateResult(SelfUpdateStatus.SkippedByGuard, "Self-Update durch --skip-self-update übersprungen.");
            }

            LauncherManifestInfo? launcherInfo = release.Manifest.Launcher;
            if (launcherInfo == null ||
                string.IsNullOrWhiteSpace(launcherInfo.Sha256) ||
                string.IsNullOrWhiteSpace(release.LauncherDownloadUrl))
            {
                return new SelfUpdateResult(SelfUpdateStatus.NotNeeded, "Keine Launcher-Update-Metadaten im Manifest.");
            }

            if (string.IsNullOrWhiteSpace(currentExePath) || !File.Exists(currentExePath))
            {
                return new SelfUpdateResult(SelfUpdateStatus.NotNeeded, "Aktuelle Launcher-Datei nicht gefunden.");
            }

            // Never downgrade a newer local launcher build
            if (!string.IsNullOrWhiteSpace(currentLauncherVersion) &&
                !string.IsNullOrWhiteSpace(launcherInfo.Version) &&
                SemanticVersion.TryParse(currentLauncherVersion, out SemanticVersion localVer) &&
                SemanticVersion.TryParse(launcherInfo.Version, out SemanticVersion remoteVer) &&
                remoteVer < localVer)
            {
                return new SelfUpdateResult(SelfUpdateStatus.NotNeeded, $"Lokaler Launcher ({localVer}) ist neuer als Remote ({remoteVer}).");
            }

            string currentSha = ReleaseManifest.ComputeFileSha256Hex(currentExePath);
            if (ReleaseManifest.FixedTimeEqualsAscii(currentSha, launcherInfo.Sha256))
            {
                return new SelfUpdateResult(SelfUpdateStatus.NotNeeded, "Launcher ist bereits aktuell.");
            }

            string newPath = currentExePath + NewBinarySuffix;
            string oldPath = currentExePath + OldBinarySuffix;
            bool movedCurrentToOld = false;
            bool movedNewToCurrent = false;

            try
            {
                TryDeleteFile(newPath);
                progress?.Report(new UpdateProgress($"Lade neuen Launcher ({launcherInfo.Version}) herunter...", 10));

                await _downloadFileAsync(
                    release.LauncherDownloadUrl,
                    release.LauncherUseOctetStream,
                    newPath,
                    progress,
                    cancellationToken).ConfigureAwait(false);

                progress?.Report(new UpdateProgress("Prüfe Launcher-SHA-256...", 85));
                if (!ReleaseManifest.VerifyFileSha256(newPath, launcherInfo.Sha256, out string actualSha))
                {
                    TryDeleteFile(newPath);
                    return new SelfUpdateResult(
                        SelfUpdateStatus.Failed,
                        $"Launcher-SHA-256-Prüfung fehlgeschlagen (erwartet {launcherInfo.Sha256}, erhalten {actualSha}).");
                }

                TryDeleteFile(oldPath);

                progress?.Report(new UpdateProgress("Installiere neuen Launcher...", 92));
                _moveFile(currentExePath, oldPath);
                movedCurrentToOld = true;

                _moveFile(newPath, currentExePath);
                movedNewToCurrent = true;

                IReadOnlyList<string> restartArgs = BuildRestartArguments(originalArgs);
                progress?.Report(new UpdateProgress("Starte aktualisierten Launcher neu...", 98));
                _startProcess(currentExePath, restartArgs);

                return new SelfUpdateResult(
                    SelfUpdateStatus.RestartRequired,
                    $"Launcher auf Version {launcherInfo.Version} aktualisiert. Neustart eingeleitet.",
                    restartArgs);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Roll back cleanly so the installed launcher is never left missing
                if (movedNewToCurrent && File.Exists(currentExePath) && File.Exists(oldPath))
                {
                    TryDeleteFile(currentExePath);
                }

                if (movedCurrentToOld && File.Exists(oldPath) && !File.Exists(currentExePath))
                {
                    try
                    {
                        _moveFile(oldPath, currentExePath);
                    }
                    catch
                    {
                        try { File.Move(oldPath, currentExePath, overwrite: true); } catch { }
                    }
                }

                TryDeleteFile(newPath);
                return new SelfUpdateResult(SelfUpdateStatus.Failed, $"Launcher-Self-Update fehlgeschlagen: {ex.Message}");
            }
        }

        private static void DefaultStartProcess(string exePath, IReadOnlyList<string> args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory,
                UseShellExecute = false
            };

            for (int i = 0; i < args.Count; i++)
            {
                psi.ArgumentList.Add(args[i]);
            }

            Process.Start(psi);
        }

        private static void TryDeleteWithShortRetry(string path)
        {
            if (!File.Exists(path))
            {
                return;
            }

            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    File.Delete(path);
                    return;
                }
                catch
                {
                    if (attempt < 2)
                    {
                        Thread.Sleep(100);
                    }
                }
            }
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
    }
}
