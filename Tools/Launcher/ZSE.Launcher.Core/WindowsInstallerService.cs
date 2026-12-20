using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace ZSE.Launcher.Core
{
    public interface IShortcutCreator
    {
        void CreateShortcut(string shortcutPath, string targetPath, string arguments, string workingDirectory, string description, string iconLocation);
        void DeleteShortcut(string shortcutPath);
    }

    public interface IUninstallRegistryWriter
    {
        void WriteEntry(string uninstallKeyName, UninstallRegistration registration);
        void DeleteEntry(string uninstallKeyName);
    }

    public sealed class InstallOptions
    {
        public bool CreateDesktopShortcut { get; set; } = true;
        public bool CreateStartMenuShortcut { get; set; } = true;
    }

    public sealed class UninstallRegistration
    {
        public string DisplayName { get; set; } = "ZSE — Zombie Survival Extraction";
        public string DisplayVersion { get; set; } = LauncherVersionHelper.FallbackVersion;
        public string Publisher { get; set; } = "Philipp (ZSE)";
        public string InstallLocation { get; set; } = string.Empty;
        public string DisplayIcon { get; set; } = string.Empty;
        public string UninstallString { get; set; } = string.Empty;
    }

    /// <summary>
    /// Creates standard Windows .lnk shortcuts without COM interop dependencies via PowerShell WScript.Shell.
    /// </summary>
    public sealed class WindowsShellShortcutCreator : IShortcutCreator
    {
        public void CreateShortcut(string shortcutPath, string targetPath, string arguments, string workingDirectory, string description, string iconLocation)
        {
            string? dir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string script =
                "$ws = New-Object -ComObject WScript.Shell; " +
                $"$sc = $ws.CreateShortcut('{EscapePs(shortcutPath)}'); " +
                $"$sc.TargetPath = '{EscapePs(targetPath)}'; " +
                $"$sc.Arguments = '{EscapePs(arguments)}'; " +
                $"$sc.WorkingDirectory = '{EscapePs(workingDirectory)}'; " +
                $"$sc.Description = '{EscapePs(description)}'; " +
                (!string.IsNullOrWhiteSpace(iconLocation) ? $"$sc.IconLocation = '{EscapePs(iconLocation)}'; " : string.Empty) +
                "$sc.Save();";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -Command \"{script.Replace("\"", "\\\"")}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using Process? proc = Process.Start(psi);
            proc?.WaitForExit(15000);
        }

        public void DeleteShortcut(string shortcutPath)
        {
            try
            {
                if (File.Exists(shortcutPath))
                {
                    File.Delete(shortcutPath);
                }
            }
            catch
            {
            }
        }

        private static string EscapePs(string input) => (input ?? string.Empty).Replace("'", "''");
    }

    /// <summary>
    /// Writes per-user (no admin rights required) HKCU Uninstall entry for Windows Apps &amp; Features.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public sealed class HkcuUninstallRegistryWriter : IUninstallRegistryWriter
    {
        private const string UninstallBasePath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

        public void WriteEntry(string uninstallKeyName, UninstallRegistration registration)
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(UninstallBasePath + "\\" + uninstallKeyName);
            if (key == null)
            {
                return;
            }

            key.SetValue("DisplayName", registration.DisplayName, RegistryValueKind.String);
            key.SetValue("DisplayVersion", registration.DisplayVersion, RegistryValueKind.String);
            key.SetValue("Publisher", registration.Publisher, RegistryValueKind.String);
            key.SetValue("InstallLocation", registration.InstallLocation, RegistryValueKind.String);
            key.SetValue("DisplayIcon", registration.DisplayIcon, RegistryValueKind.String);
            key.SetValue("UninstallString", registration.UninstallString, RegistryValueKind.String);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        public void DeleteEntry(string uninstallKeyName)
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallBasePath + "\\" + uninstallKeyName, throwOnMissingSubKey: false);
            }
            catch
            {
            }
        }
    }

    /// <summary>
    /// Installs and uninstalls the ZSE Launcher into %LOCALAPPDATA%\ZSE\ (no elevation required),
    /// creates Desktop &amp; Start Menu shortcuts + HKCU Uninstall entry, and NEVER touches savegames
    /// (%USERPROFILE%\AppData\LocalLow\...\ZSE_Profiles and ZSE_Settings).
    /// </summary>
    public sealed class WindowsInstallerService
    {
        public const string UninstallRegistryKeyName = "ZSE_ZombieSurvivalExtraction";
        public const string InstalledLauncherExeName = "ZSE_Launcher.exe";
        public const string InstalledIconFileName = "ZSE_DesktopIcon.ico";

        private readonly IShortcutCreator _shortcuts;
        private readonly IUninstallRegistryWriter _registry;
        private readonly string _desktopFolder;
        private readonly string _startMenuProgramsFolder;
        private readonly IGameProcessChecker? _processChecker;

        public WindowsInstallerService(
            IShortcutCreator shortcuts,
            IUninstallRegistryWriter registry,
            string? desktopFolderOverride = null,
            string? startMenuProgramsFolderOverride = null,
            IGameProcessChecker? processChecker = null)
        {
            _shortcuts = shortcuts ?? throw new ArgumentNullException(nameof(shortcuts));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _desktopFolder = string.IsNullOrWhiteSpace(desktopFolderOverride)
                ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                : desktopFolderOverride;
            _startMenuProgramsFolder = string.IsNullOrWhiteSpace(startMenuProgramsFolderOverride)
                ? Environment.GetFolderPath(Environment.SpecialFolder.Programs)
                : startMenuProgramsFolderOverride;
            _processChecker = processChecker;
        }

        public string DesktopShortcutPath => Path.Combine(_desktopFolder, "ZSE.lnk");
        public string StartMenuFolderPath => Path.Combine(_startMenuProgramsFolder, "ZSE");
        public string StartMenuShortcutPath => Path.Combine(StartMenuFolderPath, "ZSE.lnk");
        public string StartMenuUninstallShortcutPath => Path.Combine(StartMenuFolderPath, "ZSE Deinstallieren.lnk");

        public string InstallLauncherFilesAndShortcuts(
            string installRoot,
            string sourceLauncherExePath,
            string? sourceIconPath,
            LauncherConfig config,
            string displayVersion)
        {
            return InstallLauncherFilesAndShortcuts(
                installRoot,
                sourceLauncherExePath,
                sourceIconPath,
                config,
                displayVersion,
                options: null);
        }

        public string InstallLauncherFilesAndShortcuts(
            string installRoot,
            string sourceLauncherExePath,
            string? sourceIconPath,
            LauncherConfig config,
            string displayVersion,
            InstallOptions? options)
        {
            InstallOptions effectiveOptions = options ?? new InstallOptions();
            string fullInstallRoot = Path.GetFullPath(installRoot);
            Directory.CreateDirectory(fullInstallRoot);

            string installedLauncherPath = Path.Combine(fullInstallRoot, InstalledLauncherExeName);
            if (!string.IsNullOrWhiteSpace(sourceLauncherExePath) && File.Exists(sourceLauncherExePath))
            {
                string fullSource = Path.GetFullPath(sourceLauncherExePath);
                if (!string.Equals(fullSource, installedLauncherPath, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(fullSource, installedLauncherPath, overwrite: true);
                }
            }

            string installedIconPath = Path.Combine(fullInstallRoot, InstalledIconFileName);
            if (!string.IsNullOrWhiteSpace(sourceIconPath) && File.Exists(sourceIconPath))
            {
                string fullIconSrc = Path.GetFullPath(sourceIconPath);
                if (!string.Equals(fullIconSrc, installedIconPath, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(fullIconSrc, installedIconPath, overwrite: true);
                }
            }

            string iconRef = File.Exists(installedIconPath) ? installedIconPath : installedLauncherPath;

            string configPath = Path.Combine(fullInstallRoot, LauncherConfig.DefaultConfigFileName);
            config.Save(configPath);

            if (effectiveOptions.CreateDesktopShortcut)
            {
                _shortcuts.CreateShortcut(
                    DesktopShortcutPath,
                    installedLauncherPath,
                    string.Empty,
                    fullInstallRoot,
                    "ZSE — Zombie Survival Extraction (Auto-Updater & Launcher)",
                    iconRef);
            }

            if (effectiveOptions.CreateStartMenuShortcut)
            {
                _shortcuts.CreateShortcut(
                    StartMenuShortcutPath,
                    installedLauncherPath,
                    string.Empty,
                    fullInstallRoot,
                    "ZSE — Zombie Survival Extraction",
                    iconRef);

                _shortcuts.CreateShortcut(
                    StartMenuUninstallShortcutPath,
                    installedLauncherPath,
                    "--uninstall",
                    fullInstallRoot,
                    "ZSE deinstallieren (Spielstände bleiben erhalten)",
                    iconRef);
            }

            _registry.WriteEntry(UninstallRegistryKeyName, new UninstallRegistration
            {
                DisplayName = "ZSE — Zombie Survival Extraction",
                DisplayVersion = LauncherVersionHelper.NormalizeOrFallback(displayVersion),
                Publisher = "Philipp (ZSE)",
                InstallLocation = fullInstallRoot,
                DisplayIcon = iconRef,
                UninstallString = $"\"{installedLauncherPath}\" --uninstall"
            });

            return installedLauncherPath;
        }

        public bool TryUninstall(string installRoot, out string error)
        {
            error = string.Empty;
            string fullInstallRoot = Path.GetFullPath(installRoot);
            string gameExePath = Path.Combine(fullInstallRoot, AtomicGameUpdater.GameSubFolderName, LauncherConfig.DefaultGameExeRelativePath);

            if (_processChecker != null && _processChecker.IsGameRunning(gameExePath))
            {
                error = "ZSE läuft noch! Bitte beende ZSE (zse.exe) vollständig, bevor du das Spiel deinstallierst.";
                return false;
            }

            Uninstall(fullInstallRoot);
            return true;
        }

        public void Uninstall(string installRoot)
        {
            string fullInstallRoot = Path.GetFullPath(installRoot);

            _shortcuts.DeleteShortcut(DesktopShortcutPath);
            _shortcuts.DeleteShortcut(StartMenuShortcutPath);
            _shortcuts.DeleteShortcut(StartMenuUninstallShortcutPath);
            try
            {
                if (Directory.Exists(StartMenuFolderPath) &&
                    Directory.GetFileSystemEntries(StartMenuFolderPath).Length == 0)
                {
                    Directory.Delete(StartMenuFolderPath);
                }
            }
            catch
            {
            }

            _registry.DeleteEntry(UninstallRegistryKeyName);

            // Remove game & staging folders only — NEVER touch AppData/LocalLow savegames (ZSE_Profiles / ZSE_Settings)!
            TryDeleteDir(Path.Combine(fullInstallRoot, AtomicGameUpdater.GameSubFolderName));
            TryDeleteDir(Path.Combine(fullInstallRoot, AtomicGameUpdater.StagingSubFolderName));
            TryDeleteDir(Path.Combine(fullInstallRoot, AtomicGameUpdater.BackupSubFolderName));
            TryDeleteFile(Path.Combine(fullInstallRoot, InstalledStateStore.StateFileName));
            TryDeleteFile(Path.Combine(fullInstallRoot, InstalledStateStore.ChunkCacheFileName));
            TryDeleteFile(Path.Combine(fullInstallRoot, LauncherConfig.DefaultConfigFileName));
            TryDeleteFile(Path.Combine(fullInstallRoot, InstalledIconFileName));
            TryDeleteFile(Path.Combine(fullInstallRoot, LauncherLogger.LogFileName));
            TryDeleteFile(Path.Combine(fullInstallRoot, LauncherLogger.LogFileName + ".1"));
            TryDeleteFile(Path.Combine(fullInstallRoot, InstalledLauncherExeName + LauncherSelfUpdater.OldBinarySuffix));
            TryDeleteFile(Path.Combine(fullInstallRoot, InstalledLauncherExeName + LauncherSelfUpdater.NewBinarySuffix));
        }

        public static string ResolveSavegamesDirectory(string? userProfileOverride = null)
        {
            string userProfile = string.IsNullOrWhiteSpace(userProfileOverride)
                ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                : userProfileOverride;
            string localLow = Path.Combine(userProfile, "AppData", "LocalLow");
            string defaultDir = Path.Combine(localLow, "DefaultCompany", "zse");

            if (Directory.Exists(defaultDir))
            {
                return defaultDir;
            }

            try
            {
                if (Directory.Exists(localLow))
                {
                    foreach (string companyDir in Directory.EnumerateDirectories(localLow))
                    {
                        string candidate = Path.Combine(companyDir, "zse");
                        if (Directory.Exists(Path.Combine(candidate, "ZSE_Profiles")) ||
                            Directory.Exists(Path.Combine(candidate, "ZSE_Settings")))
                        {
                            return candidate;
                        }
                    }

                    return defaultDir;
                }
            }
            catch
            {
            }

            return defaultDir;
        }

        public static string? BuildSelfDeleteCommandLine(string exePath, string installRoot)
        {
            if (string.IsNullOrWhiteSpace(exePath) || string.IsNullOrWhiteSpace(installRoot))
            {
                return null;
            }

            string fullExe;
            string fullRoot;
            try
            {
                fullExe = Path.GetFullPath(exePath);
                fullRoot = Path.GetFullPath(installRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return null;
            }

            string rootPrefix = fullRoot + Path.DirectorySeparatorChar;
            if (!fullExe.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                // Safety guard: never schedule deletion for binaries outside the install root.
                return null;
            }

            // ping gives the exiting process ~2 seconds to release its file lock; rmdir (without /s) only removes an empty folder.
            return $"/c ping 127.0.0.1 -n 3 > nul & del /f /q \"{fullExe}\" & rmdir \"{fullRoot}\" 2>nul";
        }

        public static bool ScheduleSelfDelete(string exePath, string installRoot)
        {
            string? args = BuildSelfDeleteCommandLine(exePath, installRoot);
            if (string.IsNullOrEmpty(args))
            {
                return false;
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = args,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void TryDeleteDir(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
