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

    public sealed class UninstallRegistration
    {
        public string DisplayName { get; set; } = "ZSE — Zombie Survival Extraction";
        public string DisplayVersion { get; set; } = "0.1.0";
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

        public WindowsInstallerService(
            IShortcutCreator shortcuts,
            IUninstallRegistryWriter registry,
            string? desktopFolderOverride = null,
            string? startMenuProgramsFolderOverride = null)
        {
            _shortcuts = shortcuts ?? throw new ArgumentNullException(nameof(shortcuts));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _desktopFolder = string.IsNullOrWhiteSpace(desktopFolderOverride)
                ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                : desktopFolderOverride;
            _startMenuProgramsFolder = string.IsNullOrWhiteSpace(startMenuProgramsFolderOverride)
                ? Environment.GetFolderPath(Environment.SpecialFolder.Programs)
                : startMenuProgramsFolderOverride;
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

            _shortcuts.CreateShortcut(
                DesktopShortcutPath,
                installedLauncherPath,
                string.Empty,
                fullInstallRoot,
                "ZSE — Zombie Survival Extraction (Auto-Updater & Launcher)",
                iconRef);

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

            _registry.WriteEntry(UninstallRegistryKeyName, new UninstallRegistration
            {
                DisplayName = "ZSE — Zombie Survival Extraction",
                DisplayVersion = string.IsNullOrWhiteSpace(displayVersion) ? "0.1.0" : displayVersion,
                Publisher = "Philipp (ZSE)",
                InstallLocation = fullInstallRoot,
                DisplayIcon = iconRef,
                UninstallString = $"\"{installedLauncherPath}\" --uninstall"
            });

            return installedLauncherPath;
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
            TryDeleteFile(Path.Combine(fullInstallRoot, InstalledLauncherExeName + LauncherSelfUpdater.OldBinarySuffix));
            TryDeleteFile(Path.Combine(fullInstallRoot, InstalledLauncherExeName + LauncherSelfUpdater.NewBinarySuffix));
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
