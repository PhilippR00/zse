using System;
using System.Reflection;

namespace ZSE.Launcher.Core
{
    /// <summary>
    /// Centralized version resolution helpers without legacy 0.1.0 fallback constants.
    /// </summary>
    public static class LauncherVersionHelper
    {
        public const string FallbackVersion = "0.0.0";

        public static string ResolveAssemblyVersion(Assembly? assembly)
        {
            if (assembly == null)
            {
                return FallbackVersion;
            }

            string? infoVer = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoVer) && SemanticVersion.TryParse(infoVer, out SemanticVersion parsedInfo))
            {
                return parsedInfo.ToString();
            }

            Version? ver = assembly.GetName().Version;
            if (ver != null)
            {
                int minor = Math.Max(0, ver.Minor);
                int build = Math.Max(0, ver.Build);
                return $"{Math.Max(0, ver.Major)}.{minor}.{build}";
            }

            return FallbackVersion;
        }

        public static string NormalizeOrFallback(string? version)
        {
            if (string.IsNullOrWhiteSpace(version))
            {
                return FallbackVersion;
            }

            if (SemanticVersion.TryParse(version, out SemanticVersion parsed))
            {
                return parsed.ToString();
            }

            return version.Trim();
        }
    }
}
