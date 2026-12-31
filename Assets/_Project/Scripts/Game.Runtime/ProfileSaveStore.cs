using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Persistent filesystem store for ZSE player profiles and catalog metadata.
    /// Uses atomic temp-file writes and supports configurable root directories for isolated tests.
    /// </summary>
    public sealed class ProfileSaveStore
    {
        private const string DefaultFolderName = "ZSE_Profiles";
        private const string CatalogFileName = "catalog.json";
        private const string ProfilesSubFolderName = "profiles";

        private readonly UTF8Encoding _utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public string RootDirectoryPath { get; }
        public string CatalogFilePath { get; }
        public string ProfilesDirectoryPath { get; }

        public ProfileSaveStore()
            : this(Path.Combine(Application.persistentDataPath, DefaultFolderName))
        {
        }

        public ProfileSaveStore(string rootDirectoryPath)
        {
            string resolvedRoot = string.IsNullOrWhiteSpace(rootDirectoryPath)
                ? Path.Combine(Application.persistentDataPath, DefaultFolderName)
                : rootDirectoryPath.Trim();

            RootDirectoryPath = resolvedRoot;
            CatalogFilePath = Path.Combine(RootDirectoryPath, CatalogFileName);
            ProfilesDirectoryPath = Path.Combine(RootDirectoryPath, ProfilesSubFolderName);
        }

        public string GetProfileFilePath(string profileId)
        {
            string safeId = SanitizeProfileFileName(profileId);
            return Path.Combine(ProfilesDirectoryPath, safeId + ".json");
        }

        public ProfileCatalogState LoadCatalog()
        {
            if (TryLoadCatalogFromPath(CatalogFilePath, out ProfileCatalogState loaded, out string error))
            {
                return loaded;
            }

            string backupPath = CatalogFilePath + ".bak";
            if (TryLoadCatalogFromPath(backupPath, out ProfileCatalogState fromBackup, out _))
            {
                Debug.Log($"[ZSE] Recovered profile catalog from backup '{backupPath}'.");
                return fromBackup;
            }

            if (File.Exists(CatalogFilePath) && !string.IsNullOrEmpty(error))
            {
                Debug.LogWarning($"[ZSE] Profile catalog at '{CatalogFilePath}' is invalid ({error}); attempting profile recovery.");
            }

            return RecoverCatalogFromProfileFiles();
        }

        private bool TryLoadCatalogFromPath(string path, out ProfileCatalogState catalog, out string error)
        {
            catalog = null;
            error = string.Empty;
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                string json = File.ReadAllText(path, _utf8NoBom);
                return ProfileSaveSerializer.TryDeserializeCatalog(json, out catalog, out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Debug.LogWarning($"[ZSE] Failed to read profile catalog at '{path}': {ex.Message}");
                return false;
            }
        }

        public void SaveCatalog(ProfileCatalogState catalog)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            EnsureDirectoriesExist();

            var validFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < catalog.Profiles.Count; i++)
            {
                ProfileSaveRecord profile = catalog.Profiles[i];
                if (profile == null || string.IsNullOrWhiteSpace(profile.ProfileId))
                {
                    continue;
                }

                string profilePath = GetProfileFilePath(profile.ProfileId);
                validFileNames.Add(Path.GetFileName(profilePath));
                string profileJson = ProfileSaveSerializer.SerializeProfile(profile);
                WriteAllTextAtomic(profilePath, profileJson);
            }

            // Commit catalog.json atomically BEFORE pruning stale profile files so crashes never orphan the catalog.
            string catalogJson = ProfileSaveSerializer.SerializeCatalog(catalog);
            WriteAllTextAtomic(CatalogFilePath, catalogJson);

            // Clean up stale profile files that are no longer part of the catalog.
            if (Directory.Exists(ProfilesDirectoryPath))
            {
                string[] existingFiles = Directory.GetFiles(ProfilesDirectoryPath, "*.json");
                for (int i = 0; i < existingFiles.Length; i++)
                {
                    string fileName = Path.GetFileName(existingFiles[i]);
                    if (!validFileNames.Contains(fileName))
                    {
                        TryDeleteFile(existingFiles[i]);
                        TryDeleteFile(existingFiles[i] + ".bak");
                    }
                }
            }
        }

        public void SaveProfile(ProfileSaveRecord profile)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            if (string.IsNullOrWhiteSpace(profile.ProfileId))
            {
                throw new ArgumentException("ProfileId must not be empty.", nameof(profile));
            }

            EnsureDirectoriesExist();

            string profilePath = GetProfileFilePath(profile.ProfileId);
            string profileJson = ProfileSaveSerializer.SerializeProfile(profile);
            WriteAllTextAtomic(profilePath, profileJson);

            ProfileCatalogState catalog = LoadCatalog();
            catalog.UpsertProfile(profile, selectIfNoneActive: true);
            string catalogJson = ProfileSaveSerializer.SerializeCatalog(catalog);
            WriteAllTextAtomic(CatalogFilePath, catalogJson);
        }

        public bool DeleteProfile(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId))
            {
                return false;
            }

            ProfileCatalogState catalog = LoadCatalog();
            bool removedFromCatalog = catalog.TryDeleteProfile(profileId);

            string profilePath = GetProfileFilePath(profileId);
            bool removedFile = TryDeleteFile(profilePath);
            // MS3-06: Also remove the .bak copy so deleted profiles cannot resurrect on catalog recovery.
            bool removedBackup = TryDeleteFile(profilePath + ".bak");

            if (removedFromCatalog || File.Exists(CatalogFilePath))
            {
                EnsureDirectoriesExist();
                string catalogJson = ProfileSaveSerializer.SerializeCatalog(catalog);
                WriteAllTextAtomic(CatalogFilePath, catalogJson);
            }

            return removedFromCatalog || removedFile || removedBackup;
        }

        private ProfileCatalogState RecoverCatalogFromProfileFiles()
        {
            var recovered = new ProfileCatalogState();
            if (!Directory.Exists(ProfilesDirectoryPath))
            {
                return recovered;
            }

            string[] files = Directory.GetFiles(ProfilesDirectoryPath, "*.json");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            var processedBasePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                processedBasePaths.Add(files[i]);
                if (TryLoadProfileFromPath(files[i], out ProfileSaveRecord profile, out string error))
                {
                    recovered.UpsertProfile(profile, selectIfNoneActive: true);
                    continue;
                }

                string backupPath = files[i] + ".bak";
                if (TryLoadProfileFromPath(backupPath, out ProfileSaveRecord backupProfile, out _))
                {
                    recovered.UpsertProfile(backupProfile, selectIfNoneActive: true);
                    continue;
                }

                if (!string.IsNullOrEmpty(error))
                {
                    Debug.LogWarning($"[ZSE] Skipping invalid profile file '{files[i]}': {error}");
                }
            }

            // MS3-06: Also recover orphan .json.bak files when the primary .json was lost mid-crash.
            string[] backupFiles = Directory.GetFiles(ProfilesDirectoryPath, "*.json.bak");
            Array.Sort(backupFiles, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < backupFiles.Length; i++)
            {
                string primaryPath = backupFiles[i].Substring(0, backupFiles[i].Length - ".bak".Length);
                if (processedBasePaths.Contains(primaryPath))
                {
                    continue;
                }

                if (TryLoadProfileFromPath(backupFiles[i], out ProfileSaveRecord backupProfile, out _))
                {
                    recovered.UpsertProfile(backupProfile, selectIfNoneActive: true);
                }
            }

            return recovered;
        }

        private bool TryLoadProfileFromPath(string path, out ProfileSaveRecord profile, out string error)
        {
            profile = null;
            error = string.Empty;
            if (!File.Exists(path))
            {
                return false;
            }

            try
            {
                string json = File.ReadAllText(path, _utf8NoBom);
                return ProfileSaveSerializer.TryDeserializeProfile(json, out profile, out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Debug.LogWarning($"[ZSE] Failed to read profile file '{path}': {ex.Message}");
                return false;
            }
        }

        private void EnsureDirectoriesExist()
        {
            if (!Directory.Exists(RootDirectoryPath))
            {
                Directory.CreateDirectory(RootDirectoryPath);
            }

            if (!Directory.Exists(ProfilesDirectoryPath))
            {
                Directory.CreateDirectory(ProfilesDirectoryPath);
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
                        // Preserve last-known-good copy in .bak before fallback move so target is never lost.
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

        private static bool TryDeleteFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return false;
            }

            try
            {
                File.Delete(path);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZSE] Failed to delete file '{path}': {ex.Message}");
                return false;
            }
        }

        private static string SanitizeProfileFileName(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId))
            {
                return "profile";
            }

            var sb = new StringBuilder(profileId.Length);
            string trimmed = profileId.Trim();
            for (int i = 0; i < trimmed.Length; i++)
            {
                char ch = trimmed[i];
                if ((ch >= 'a' && ch <= 'z') ||
                    (ch >= 'A' && ch <= 'Z') ||
                    (ch >= '0' && ch <= '9') ||
                    ch == '_' ||
                    ch == '-')
                {
                    sb.Append(ch);
                }
                else
                {
                    sb.Append('_');
                }
            }

            string result = sb.ToString().Trim('_');
            if (string.IsNullOrEmpty(result))
            {
                return "profile";
            }

            if (IsWindowsReservedDeviceName(result))
            {
                return "p_" + result;
            }

            return result;
        }

        private static bool IsWindowsReservedDeviceName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }

            if (name.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("NUL", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (name.Length == 4 && name[3] >= '1' && name[3] <= '9')
            {
                if (name.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("LPT", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
