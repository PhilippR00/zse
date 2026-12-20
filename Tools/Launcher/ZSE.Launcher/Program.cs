using System;
using System.IO;
using System.Reflection;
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
                return RunUninstall(resolvedInstallRoot, headlessUpdateOnly);
            }

            // Detect Setup/Installer mode automatically when launched outside %LOCALAPPDATA%\ZSE
            if (!installMode)
            {
                string normalizedExeDir = Path.GetFullPath(exeDir).TrimEnd(Path.DirectorySeparatorChar);
                string normalizedInstallRoot = Path.GetFullPath(resolvedInstallRoot).TrimEnd(Path.DirectorySeparatorChar);
                if (!string.Equals(normalizedExeDir, normalizedInstallRoot, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(exePath).Contains("Setup", StringComparison.OrdinalIgnoreCase))
                {
                    installMode = true;
                }
            }

            string currentLauncherVersion = GetCurrentLauncherVersion();

            if (headlessUpdateOnly)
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
            using var form = new LauncherForm(config, installMode, autoLaunchGame: !noLaunch, currentLauncherVersion, args);
            Application.Run(form);
            return 0;
        }

        internal static string GetCurrentLauncherVersion()
        {
            Assembly asm = typeof(Program).Assembly;
            string? infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoVer) && SemanticVersion.TryParse(infoVer, out SemanticVersion parsedInfo))
            {
                return parsedInfo.ToString();
            }

            Version? ver = asm.GetName().Version;
            if (ver != null)
            {
                return $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
            }

            return "0.1.0";
        }

        private static int RunUninstall(string installRoot, bool silent)
        {
            if (!silent)
            {
                DialogResult answer = MessageBox.Show(
                    "Möchtest du ZSE deinstallieren?\n\nDeine Spielstände (ZSE_Profiles) und Einstellungen (ZSE_Settings) bleiben vollständig erhalten.",
                    "ZSE Deinstallieren",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    return 0;
                }
            }

            var installer = new WindowsInstallerService(
                new WindowsShellShortcutCreator(),
                new HkcuUninstallRegistryWriter());
            installer.Uninstall(installRoot);

            if (!silent)
            {
                MessageBox.Show(
                    "ZSE wurde deinstalliert. Deine Spielstände und Einstellungen wurden nicht verändert.",
                    "ZSE Deinstalliert",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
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

            var updater = new AtomicGameUpdater(installRoot, feed, config.GameExeRelativePath);
            UpdateOutcome outcome = await updater.EnsureUpToDateAsync(prefetched, progress, CancellationToken.None).ConfigureAwait(false);
            Console.WriteLine($"STATUS={outcome.Status}");
            Console.WriteLine($"VERSION={outcome.InstalledVersion}");
            Console.WriteLine($"EXE={outcome.GameExecutablePath}");
            Console.WriteLine($"MESSAGE={outcome.Message}");

            if (installMode && outcome.CanLaunchGame)
            {
                var installer = new WindowsInstallerService(
                    new WindowsShellShortcutCreator(),
                    new HkcuUninstallRegistryWriter());
                string iconPath = Path.Combine(exeDir, WindowsInstallerService.InstalledIconFileName);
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
