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
            if (File.Exists(CatalogFilePath))
            {
                try
                {
                    string json = File.ReadAllText(CatalogFilePath, _utf8NoBom);
                    if (ProfileSaveSerializer.TryDeserializeCatalog(json, out ProfileCatalogState loaded, out string error))
                    {
                        return loaded;
                    }

                    Debug.LogWarning($"[ZSE] Profile catalog at '{CatalogFilePath}' is invalid ({error}); attempting profile recovery.");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[ZSE] Failed to read profile catalog at '{CatalogFilePath}': {ex.Message}");
                }
            }

            return RecoverCatalogFromProfileFiles();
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
                    }
                }
            }

            string catalogJson = ProfileSaveSerializer.SerializeCatalog(catalog);
            WriteAllTextAtomic(CatalogFilePath, catalogJson);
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

            if (removedFromCatalog || File.Exists(CatalogFilePath))
            {
                EnsureDirectoriesExist();
                string catalogJson = ProfileSaveSerializer.SerializeCatalog(catalog);
                WriteAllTextAtomic(CatalogFilePath, catalogJson);
            }

            return removedFromCatalog || removedFile;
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

            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    string json = File.ReadAllText(files[i], _utf8NoBom);
                    if (ProfileSaveSerializer.TryDeserializeProfile(json, out ProfileSaveRecord profile, out string error))
                    {
                        recovered.UpsertProfile(profile, selectIfNoneActive: true);
                    }
                    else
                    {
                        Debug.LogWarning($"[ZSE] Skipping invalid profile file '{files[i]}': {error}");
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[ZSE] Failed to read profile file '{files[i]}': {ex.Message}");
                }
            }

            return recovered;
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

            string tempPath = targetPath + ".tmp";
            try
            {
                File.WriteAllText(tempPath, content, _utf8NoBom);

                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Replace(tempPath, targetPath, null);
                    }
                    catch (IOException)
                    {
                        File.Delete(targetPath);
                        File.Move(tempPath, targetPath);
                    }
                    catch (PlatformNotSupportedException)
                    {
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
            return string.IsNullOrEmpty(result) ? "profile" : result;
        }
    }
}
