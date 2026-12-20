using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ZSE.Launcher.Core;

namespace ZSE.Launcher
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string exePath = Application.ExecutablePath;
            string exeDir = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;

            // Clean up leftover .old / .new files from a completed self-update
            LauncherSelfUpdater.CleanupOldBinary(exePath);

            bool installMode = false;
            bool uninstallMode = false;
            bool headlessUpdateOnly = false;
            bool noLaunch = false;
            LauncherPreviewMode previewMode = LauncherPreviewMode.None;
            string? installDirOverride = null;
            string? apiUrlOverride = null;
            string? ownerOverride = null;
            string? repoOverride = null;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg.Equals("--install", StringComparison.OrdinalIgnoreCase))
                {
                    installMode = true;
                }
                else if (arg.Equals("--uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    uninstallMode = true;
                }
                else if (arg.Equals("--update-only", StringComparison.OrdinalIgnoreCase) ||
                         arg.Equals("--check-only", StringComparison.OrdinalIgnoreCase))
                {
                    headlessUpdateOnly = true;
                    noLaunch = true;
                }
                else if (arg.Equals("--no-launch", StringComparison.OrdinalIgnoreCase))
                {
                    noLaunch = true;
                }
                else if (arg.Equals("--preview-mode", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    previewMode = ParsePreviewMode(args[++i]);
                    noLaunch = true;
                }
                else if (arg.Equals(LauncherSelfUpdater.SkipSelfUpdateArg, StringComparison.OrdinalIgnoreCase))
                {
                    // Handled by LauncherSelfUpdater via original args
                }
                else if (arg.Equals("--install-dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    installDirOverride = args[++i];
                }
                else if (arg.Equals("--api-url", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    apiUrlOverride = args[++i];
                }
                else if (arg.Equals("--owner", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    ownerOverride = args[++i];
                }
                else if (arg.Equals("--repo", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    repoOverride = args[++i];
                }
            }

            string configPath = Path.Combine(exeDir, LauncherConfig.DefaultConfigFileName);

            LauncherConfig config = LauncherConfig.LoadOrDefault(configPath);
            if (!string.IsNullOrWhiteSpace(installDirOverride)) config.InstallDirectory = installDirOverride;
            if (!string.IsNullOrWhiteSpace(apiUrlOverride)) config.ReleaseApiBaseUrl = apiUrlOverride;
            if (!string.IsNullOrWhiteSpace(ownerOverride)) config.GitHubOwner = ownerOverride;
            if (!string.IsNullOrWhiteSpace(repoOverride)) config.GitHubRepo = repoOverride;
            config.Normalize();

            string resolvedInstallRoot = config.ResolveInstallDirectory();

            if (uninstallMode)
            {
                return RunUninstall(resolvedInstallRoot, exePath, headlessUpdateOnly);
            }

            // Detect Setup/Installer mode automatically when launched outside %LOCALAPPDATA%\ZSE
            if (!installMode && previewMode == LauncherPreviewMode.None)
            {
                string normalizedExeDir = Path.GetFullPath(exeDir).TrimEnd(Path.DirectorySeparatorChar);
                string normalizedInstallRoot = Path.GetFullPath(resolvedInstallRoot).TrimEnd(Path.DirectorySeparatorChar);
                if (!string.Equals(normalizedExeDir, normalizedInstallRoot, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(exePath).Contains("Setup", StringComparison.OrdinalIgnoreCase))
                {
                    installMode = true;
                }
            }

            if (previewMode == LauncherPreviewMode.Setup)
            {
                installMode = true;
            }

            string currentLauncherVersion = GetCurrentLauncherVersion();

            if (headlessUpdateOnly && previewMode == LauncherPreviewMode.None)
            {
                return RunHeadlessUpdateAsync(
                    config,
                    resolvedInstallRoot,
                    installMode,
                    exePath,
                    exeDir,
                    currentLauncherVersion,
                    args).GetAwaiter().GetResult();
            }

            ApplicationConfiguration.Initialize();
            using var form = new LauncherForm(
                config,
                installMode,
                autoLaunchGame: !noLaunch,
                currentLauncherVersion,
                args,
                previewMode);
            Application.Run(form);
            return 0;
        }

        private static LauncherPreviewMode ParsePreviewMode(string value)
        {
            if (value.Equals("setup", StringComparison.OrdinalIgnoreCase)) return LauncherPreviewMode.Setup;
            if (value.Equals("installed", StringComparison.OrdinalIgnoreCase)) return LauncherPreviewMode.Installed;
            if (value.Equals("updating", StringComparison.OrdinalIgnoreCase)) return LauncherPreviewMode.Updating;
            if (value.Equals("error", StringComparison.OrdinalIgnoreCase)) return LauncherPreviewMode.Error;
            return LauncherPreviewMode.None;
        }

        internal static string GetCurrentLauncherVersion()
        {
            return LauncherVersionHelper.ResolveAssemblyVersion(typeof(Program).Assembly);
        }

        private static int RunUninstall(string installRoot, string exePath, bool silent)
        {
            var processChecker = new SystemGameProcessChecker();
            var installer = new WindowsInstallerService(
                new WindowsShellShortcutCreator(),
                new HkcuUninstallRegistryWriter(),
                processChecker: processChecker);

            if (silent)
            {
                if (!installer.TryUninstall(installRoot, out string error))
                {
                    Console.Error.WriteLine(error);
                    return 1;
                }

                WindowsInstallerService.ScheduleSelfDelete(exePath, installRoot);
                return 0;
            }

            ApplicationConfiguration.Initialize();
            using var dlg = new UninstallDialogForm(
                installRoot,
                processChecker,
                () => installer.TryUninstall(installRoot, out _));
            Application.Run(dlg);

            if (dlg.UninstallConfirmedAndSucceeded)
            {
                WindowsInstallerService.ScheduleSelfDelete(exePath, installRoot);
            }

            return 0;
        }

        private static async Task<int> RunHeadlessUpdateAsync(
            LauncherConfig config,
            string installRoot,
            bool installMode,
            string exePath,
            string exeDir,
            string currentLauncherVersion,
            string[] originalArgs)
        {
            using var feed = new GitHubReleaseClient(config);
            var progress = new Progress<UpdateProgress>(p =>
            {
                Console.WriteLine($"[{p.Percent,3}%] {p.Stage}");
            });

            ResolvedReleaseInfo? prefetched = null;
            if (!installMode && !LauncherSelfUpdater.HasSkipSelfUpdateArg(originalArgs))
            {
                try
                {
                    prefetched = await feed.GetLatestReleaseAsync(CancellationToken.None).ConfigureAwait(false);
                    var selfUpdater = new LauncherSelfUpdater(feed);
                    SelfUpdateResult selfRes = await selfUpdater.TryApplySelfUpdateAsync(
                        prefetched,
                        exePath,
                        currentLauncherVersion,
                        originalArgs,
                        progress,
                        CancellationToken.None).ConfigureAwait(false);

                    if (selfRes.Status == SelfUpdateStatus.RestartRequired)
                    {
                        Console.WriteLine("SELF_UPDATE=RestartRequired");
                        Console.WriteLine($"MESSAGE={selfRes.Message}");
                        return 0;
                    }
                }
                catch
                {
                    // Let AtomicGameUpdater handle offline fallback gracefully
                    prefetched = null;
                }
            }

            var updater = new AtomicGameUpdater(
                installRoot,
                feed,
                config.GameExeRelativePath,
                processChecker: new SystemGameProcessChecker());
            UpdateOutcome outcome = await updater.EnsureUpToDateAsync(prefetched, progress, CancellationToken.None).ConfigureAwait(false);
            Console.WriteLine($"STATUS={outcome.Status}");
            Console.WriteLine($"VERSION={outcome.InstalledVersion}");
            Console.WriteLine($"EXE={outcome.GameExecutablePath}");
            Console.WriteLine($"MESSAGE={outcome.Message}");

            if (installMode && outcome.CanLaunchGame)
            {
                var installer = new WindowsInstallerService(
                    new WindowsShellShortcutCreator(),
                    new HkcuUninstallRegistryWriter(),
                    processChecker: new SystemGameProcessChecker());
                string iconPath = Path.Combine(exeDir, WindowsInstallerService.InstalledIconFileName);
                if (!File.Exists(iconPath))
                {
                    string targetIcon = Path.Combine(installRoot, WindowsInstallerService.InstalledIconFileName);
                    iconPath = ZsePalette.ExtractEmbeddedIconTo(targetIcon) ?? string.Empty;
                }
                installer.InstallLauncherFilesAndShortcuts(
                    installRoot,
                    exePath,
                    File.Exists(iconPath) ? iconPath : null,
                    config,
                    outcome.InstalledVersion);
            }

            return outcome.CanLaunchGame ? 0 : 1;
        }
    }
}
