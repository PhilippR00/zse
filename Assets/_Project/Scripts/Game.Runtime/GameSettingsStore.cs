using System;
using System.IO;
using System.Text;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Profile-independent, atomic filesystem store for persistent game settings
    /// under Application.persistentDataPath/ZSE_Settings/settings.json.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public sealed class GameSettingsStore
    {
        public const string DefaultFolderName = "ZSE_Settings";
        public const string SettingsFileName = "settings.json";

        private readonly UTF8Encoding _utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public string RootDirectoryPath { get; }
        public string SettingsFilePath { get; }

        public GameSettingsStore()
            : this(Path.Combine(Application.persistentDataPath, DefaultFolderName))
        {
        }

        public GameSettingsStore(string rootDirectoryPath)
        {
            string resolvedRoot = string.IsNullOrWhiteSpace(rootDirectoryPath)
                ? Path.Combine(Application.persistentDataPath, DefaultFolderName)
                : rootDirectoryPath.Trim();

            RootDirectoryPath = resolvedRoot;
            SettingsFilePath = Path.Combine(RootDirectoryPath, SettingsFileName);
        }

        public GameSettingsState Load()
        {
            if (TryLoadFromPath(SettingsFilePath, out GameSettingsState loaded, out string error))
            {
                return loaded;
            }

            string backupPath = SettingsFilePath + ".bak";
            if (TryLoadFromPath(backupPath, out GameSettingsState recovered, out _))
            {
                Debug.Log($"[ZSE] Recovered game settings from backup '{backupPath}'.");
                return recovered;
            }

            if (File.Exists(SettingsFilePath) && !string.IsNullOrEmpty(error))
            {
                Debug.LogWarning($"[ZSE] Game settings at '{SettingsFilePath}' are invalid ({error}); falling back to defaults.");
            }

            return GameSettingsState.CreateDefault();
        }

        public void Save(GameSettingsState settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (!Directory.Exists(RootDirectoryPath))
            {
                Directory.CreateDirectory(RootDirectoryPath);
            }

            string json = GameSettingsSerializer.Serialize(settings);
            WriteAllTextAtomic(SettingsFilePath, json);
        }

        private bool TryLoadFromPath(string path, out GameSettingsState settings, out string error)
        {
            settings = null;
            error = string.Empty;

            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                string json = File.ReadAllText(path, _utf8NoBom);
                return GameSettingsSerializer.TryDeserialize(json, out settings, out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Debug.LogWarning($"[ZSE] Failed to read game settings at '{path}': {ex.Message}");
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
                TryDeleteFile(tempPath);
                throw;
            }
        }

        private static void TryDeleteFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }

            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to clean up temp settings file '{path}': {ex.Message}");
            }
        }
    }
}
