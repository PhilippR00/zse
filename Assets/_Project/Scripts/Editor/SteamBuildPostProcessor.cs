using System;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Editor
{
    /// <summary>
    /// Automatically writes steam_appid.txt (sourced from Assets/_Project/Data/coop_raid.json)
    /// next to every Desktop Standalone build executable and verifies that steam_api64.dll
    /// is present in Windows x64 builds.
    /// </summary>
    public sealed class SteamBuildPostProcessor : IPostprocessBuildWithReport
    {
        public const string DefaultCoopRaidJsonAssetPath = "Assets/_Project/Data/coop_raid.json";
        public const string SteamAppIdFileName = "steam_appid.txt";
        public const string WindowsSteamApiDllName = "steam_api64.dll";

        public int callbackOrder => 100;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report == null)
            {
                return;
            }

            BuildTarget target = report.summary.platform;
            if (target != BuildTarget.StandaloneWindows &&
                target != BuildTarget.StandaloneWindows64 &&
                target != BuildTarget.StandaloneLinux64 &&
                target != BuildTarget.StandaloneOSX)
            {
                return;
            }

            string outputPath = report.summary.outputPath;
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                return;
            }

            string outputDir = Directory.Exists(outputPath)
                ? outputPath
                : Path.GetDirectoryName(outputPath);
            if (string.IsNullOrWhiteSpace(outputDir))
            {
                return;
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string coopJsonFullPath = Path.Combine(projectRoot, DefaultCoopRaidJsonAssetPath.Replace('/', Path.DirectorySeparatorChar));
            bool checkWindowsDll = target == BuildTarget.StandaloneWindows64;

            bool ok = PrepareSteamBuildOutput(
                outputDir,
                coopJsonFullPath,
                verifyWindowsSteamDll: checkWindowsDll,
                out uint appId,
                out string appIdFilePath,
                out bool steamDllFound,
                out string message);

            if (!ok)
            {
                Debug.LogError("[ZSE SteamBuildPostProcessor] " + message);
            }
            else if (checkWindowsDll && !steamDllFound)
            {
                Debug.LogError("[ZSE SteamBuildPostProcessor] " + message);
            }
            else
            {
                Debug.Log(string.Format(
                    CultureInfo.InvariantCulture,
                    "[ZSE SteamBuildPostProcessor] Wrote {0} (AppID {1}). {2}",
                    appIdFilePath,
                    appId,
                    message));
            }
        }

        /// <summary>
        /// Deterministic, unit-testable build-output preparer &amp; verifier.
        /// Reads steamAppId from coop_raid.json, writes steam_appid.txt into outputDirectory,
        /// and optionally checks for steam_api64.dll anywhere inside outputDirectory.
        /// </summary>
        public static bool PrepareSteamBuildOutput(
            string outputDirectory,
            string coopRaidJsonPath,
            bool verifyWindowsSteamDll,
            out uint resolvedAppId,
            out string steamAppIdPath,
            out bool steamDllFound,
            out string diagnosticMessage)
        {
            resolvedAppId = CoopRaidConfig.DefaultSteamAppId;
            steamAppIdPath = string.Empty;
            steamDllFound = false;
            diagnosticMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(outputDirectory) || !Directory.Exists(outputDirectory))
            {
                diagnosticMessage = "Build output directory does not exist: " + (outputDirectory ?? "<null>");
                return false;
            }

            resolvedAppId = ReadConfiguredSteamAppId(coopRaidJsonPath);
            steamAppIdPath = Path.Combine(outputDirectory, SteamAppIdFileName);

            try
            {
                File.WriteAllText(steamAppIdPath, resolvedAppId.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
            }
            catch (Exception ex)
            {
                diagnosticMessage = "Failed to write steam_appid.txt: " + ex.Message;
                return false;
            }

            if (verifyWindowsSteamDll)
            {
                steamDllFound = FindWindowsSteamApiDll(outputDirectory, out string foundPath);
                diagnosticMessage = steamDllFound
                    ? "Verified steam_api64.dll at " + foundPath
                    : "WARNING: steam_api64.dll was NOT found in Windows x64 build output (" + outputDirectory + "). Ensure com.rlabrecque.steamworks.net plugin is enabled for Windows x86_64.";
            }
            else
            {
                diagnosticMessage = "steam_appid.txt synchronized.";
            }

            return true;
        }

        public static uint ReadConfiguredSteamAppId(string coopRaidJsonPath)
        {
            if (!string.IsNullOrWhiteSpace(coopRaidJsonPath) && File.Exists(coopRaidJsonPath))
            {
                try
                {
                    string json = File.ReadAllText(coopRaidJsonPath);
                    if (CoopRaidConfig.TryFromJson(json, out CoopRaidConfig config, out _) && config != null)
                    {
                        return config.SteamAppId;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ZSE SteamBuildPostProcessor] Failed reading coop_raid.json; falling back to AppID 480. " + ex.Message);
                }
            }

            return CoopRaidConfig.DefaultSteamAppId;
        }

        public static bool FindWindowsSteamApiDll(string outputDirectory, out string foundPath)
        {
            foundPath = string.Empty;
            if (string.IsNullOrWhiteSpace(outputDirectory) || !Directory.Exists(outputDirectory))
            {
                return false;
            }

            string[] matches = Directory.GetFiles(outputDirectory, WindowsSteamApiDllName, SearchOption.AllDirectories);
            if (matches.Length > 0)
            {
                foundPath = matches[0];
                return true;
            }

            return false;
        }

        /// <summary>
        /// Synchronizes the project-root steam_appid.txt with Assets/_Project/Data/coop_raid.json for Editor testing.
        /// </summary>
        [MenuItem("ZSE/Co-op/Sync Editor steam_appid.txt from coop_raid.json")]
        public static void SyncProjectRootSteamAppIdFile()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string coopJsonPath = Path.Combine(projectRoot, DefaultCoopRaidJsonAssetPath.Replace('/', Path.DirectorySeparatorChar));
            uint appId = ReadConfiguredSteamAppId(coopJsonPath);
            string rootAppIdFile = Path.Combine(projectRoot, SteamAppIdFileName);
            File.WriteAllText(rootAppIdFile, appId.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[ZSE] Synced {0} -> AppID {1}", rootAppIdFile, appId));
        }
    }
}
