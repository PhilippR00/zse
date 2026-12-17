using System;
using System.IO;
using System.Text;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Local atomic filesystem store for Alpha Bug Reporter configuration
    /// (Application.persistentDataPath/ZSE_Settings/bug_reporter.json, strictly outside Git)
    /// and local offline fallback archive bundles (Application.persistentDataPath/ZSE_BugReports/{ticketId}/).
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public sealed class BugReportConfigStore
    {
        public const string DefaultSettingsFolderName = "ZSE_Settings";
        public const string ConfigFileName = "bug_reporter.json";
        public const string DefaultArchiveFolderName = "ZSE_BugReports";
        public const string PrimaryTokenEnvVar = "ZSE_BUG_REPORT_TOKEN";
        public const string FallbackTokenEnvVar = "ZSE_GITHUB_TOKEN";

        private readonly UTF8Encoding _utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public string SettingsRootDirectoryPath { get; }
        public string ConfigFilePath { get; }
        public string ArchiveRootDirectoryPath { get; }

        public BugReportConfigStore()
            : this(
                Path.Combine(Application.persistentDataPath, DefaultSettingsFolderName),
                Path.Combine(Application.persistentDataPath, DefaultArchiveFolderName))
        {
        }

        public BugReportConfigStore(string settingsRootDirectoryPath, string archiveRootDirectoryPath)
        {
            SettingsRootDirectoryPath = string.IsNullOrWhiteSpace(settingsRootDirectoryPath)
                ? Path.Combine(Application.persistentDataPath, DefaultSettingsFolderName)
                : settingsRootDirectoryPath.Trim();
            ConfigFilePath = Path.Combine(SettingsRootDirectoryPath, ConfigFileName);
            ArchiveRootDirectoryPath = string.IsNullOrWhiteSpace(archiveRootDirectoryPath)
                ? Path.Combine(Application.persistentDataPath, DefaultArchiveFolderName)
                : archiveRootDirectoryPath.Trim();
        }

        public BugReportConfig Load()
        {
            if (TryLoadFromPath(ConfigFilePath, out BugReportConfig loaded))
            {
                return loaded;
            }

            if (TryLoadFromPath(ConfigFilePath + ".bak", out BugReportConfig backup))
            {
                return backup;
            }

            return BugReportConfig.CreateDefault();
        }

        public void Save(BugReportConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (!Directory.Exists(SettingsRootDirectoryPath))
            {
                Directory.CreateDirectory(SettingsRootDirectoryPath);
            }

            string json = BugReportConfigSerializer.Serialize(config);
            WriteAllTextAtomic(ConfigFilePath, json);
        }

        /// <summary>
        /// Resolves the active GitHub PAT from local config first, then environment variables
        /// (ZSE_BUG_REPORT_TOKEN, then ZSE_GITHUB_TOKEN). Never reads from Git-tracked files.
        /// </summary>
        public string ResolveEffectiveToken(BugReportConfig config, out string sourceLabel)
        {
            if (config != null && !string.IsNullOrWhiteSpace(config.PersonalAccessToken))
            {
                sourceLabel = "Lokale Konfiguration";
                return config.PersonalAccessToken.Trim();
            }

            string envPrimary = Environment.GetEnvironmentVariable(PrimaryTokenEnvVar);
            if (!string.IsNullOrWhiteSpace(envPrimary))
            {
                sourceLabel = "Umgebungsvariable (" + PrimaryTokenEnvVar + ")";
                return envPrimary.Trim();
            }

            string envFallback = Environment.GetEnvironmentVariable(FallbackTokenEnvVar);
            if (!string.IsNullOrWhiteSpace(envFallback))
            {
                sourceLabel = "Umgebungsvariable (" + FallbackTokenEnvVar + ")";
                return envFallback.Trim();
            }

            sourceLabel = "Kein Token konfiguriert";
            return string.Empty;
        }

        /// <summary>
        /// Saves a complete local archive copy (screenshot.jpg, snapshot.json, report.md) under
        /// Application.persistentDataPath/ZSE_BugReports/{ticketId}/ so reports are never lost offline.
        /// </summary>
        public string SaveLocalArchiveBundle(
            string ticketId,
            byte[] screenshotJpegBytes,
            string snapshotJson,
            string markdownBody)
        {
            string safeId = string.IsNullOrWhiteSpace(ticketId)
                ? BugReportPayloadBuilder.GenerateTicketId(DateTime.UtcNow, "local")
                : ticketId.Trim();
            string bundleDir = Path.Combine(ArchiveRootDirectoryPath, safeId);
            Directory.CreateDirectory(bundleDir);

            if (screenshotJpegBytes != null && screenshotJpegBytes.Length > 0)
            {
                File.WriteAllBytes(Path.Combine(bundleDir, "screenshot.jpg"), screenshotJpegBytes);
            }

            if (!string.IsNullOrWhiteSpace(snapshotJson))
            {
                File.WriteAllText(Path.Combine(bundleDir, "snapshot.json"), snapshotJson, _utf8NoBom);
            }

            if (!string.IsNullOrWhiteSpace(markdownBody))
            {
                File.WriteAllText(Path.Combine(bundleDir, "report.md"), markdownBody, _utf8NoBom);
            }

            return bundleDir;
        }

        private bool TryLoadFromPath(string path, out BugReportConfig config)
        {
            config = null;
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                string json = File.ReadAllText(path, _utf8NoBom);
                return BugReportConfigSerializer.TryDeserialize(json, out config, out _);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZSE BugReport] Konnte Konfiguration nicht laden (" + path + "): " + ex.Message);
                return false;
            }
        }

        private void WriteAllTextAtomic(string targetPath, string content)
        {
            string directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string backupPath = targetPath + ".bak";
            try
            {
                byte[] bytes = _utf8NoBom.GetBytes(content ?? string.Empty);
                using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(flushToDisk: true);
                }

                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Replace(tempPath, targetPath, backupPath, ignoreMetadataErrors: true);
                    }
                    catch (Exception ex) when (ex is IOException || ex is PlatformNotSupportedException)
                    {
                        File.Copy(targetPath, backupPath, overwrite: true);
                        File.Delete(targetPath);
                        File.Move(tempPath, targetPath);
                    }
                }
                else
                {
                    File.Move(tempPath, targetPath);
                }
            }
            catch
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch { }
                }

                throw;
            }
        }
    }
}
