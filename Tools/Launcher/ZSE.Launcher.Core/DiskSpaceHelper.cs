using System;
using System.Globalization;
using System.IO;

namespace ZSE.Launcher.Core
{
    public sealed class DiskSpaceCheckResult
    {
        public bool IsAvailable { get; }
        public long FreeBytes { get; }
        public long RequiredBytes { get; }
        public bool HasEnoughSpace { get; }
        public string DriveRoot { get; }
        public string SummaryText { get; }

        public DiskSpaceCheckResult(
            bool isAvailable,
            long freeBytes,
            long requiredBytes,
            bool hasEnoughSpace,
            string driveRoot,
            string summaryText)
        {
            IsAvailable = isAvailable;
            FreeBytes = freeBytes;
            RequiredBytes = requiredBytes;
            HasEnoughSpace = hasEnoughSpace;
            DriveRoot = driveRoot;
            SummaryText = summaryText;
        }
    }

    /// <summary>
    /// Evaluates available disk space against estimated installation footprint for any target path,
    /// even when the directory does not exist yet.
    /// </summary>
    public static class DiskSpaceHelper
    {
        public const long DefaultEstimatedInstallBytes = 1536L * 1024L * 1024L; // 1.5 GB
        public const long MinimumEstimatedInstallBytes = 512L * 1024L * 1024L;  // 512 MB

        private static readonly CultureInfo GermanCulture = CultureInfo.GetCultureInfo("de-DE");

        public static long EstimateRequiredBytes(ReleaseManifest? manifest)
        {
            if (manifest != null && manifest.PackageSizeBytes > 0)
            {
                return Math.Max(MinimumEstimatedInstallBytes, manifest.PackageSizeBytes * 2L);
            }

            return DefaultEstimatedInstallBytes;
        }

        public static DiskSpaceCheckResult EvaluateDiskSpace(
            string targetPath,
            long requiredBytes,
            Func<string, long?>? freeSpaceProvider = null)
        {
            long sanitizedRequired = Math.Max(0L, requiredBytes);

            if (string.IsNullOrWhiteSpace(targetPath))
            {
                return new DiskSpaceCheckResult(
                    isAvailable: false,
                    freeBytes: 0,
                    requiredBytes: sanitizedRequired,
                    hasEnoughSpace: false,
                    driveRoot: string.Empty,
                    summaryText: "Bitte einen gültigen Installationspfad wählen.");
            }

            string driveRoot;
            try
            {
                string fullPath = Path.GetFullPath(targetPath.Trim());
                driveRoot = Path.GetPathRoot(fullPath) ?? string.Empty;
            }
            catch
            {
                return new DiskSpaceCheckResult(
                    isAvailable: false,
                    freeBytes: 0,
                    requiredBytes: sanitizedRequired,
                    hasEnoughSpace: false,
                    driveRoot: string.Empty,
                    summaryText: "Ungültiger Installationspfad.");
            }

            if (string.IsNullOrWhiteSpace(driveRoot))
            {
                return new DiskSpaceCheckResult(
                    isAvailable: false,
                    freeBytes: 0,
                    requiredBytes: sanitizedRequired,
                    hasEnoughSpace: false,
                    driveRoot: string.Empty,
                    summaryText: "Speicherplatz konnte nicht ermittelt werden.");
            }

            long? freeBytesNullable;
            try
            {
                freeBytesNullable = freeSpaceProvider != null
                    ? freeSpaceProvider(driveRoot)
                    : QueryDriveAvailableFreeSpace(driveRoot);
            }
            catch
            {
                freeBytesNullable = null;
            }

            if (!freeBytesNullable.HasValue || freeBytesNullable.Value < 0)
            {
                return new DiskSpaceCheckResult(
                    isAvailable: false,
                    freeBytes: 0,
                    requiredBytes: sanitizedRequired,
                    hasEnoughSpace: true, // Do not hard-block when OS cannot report quota/network space
                    driveRoot: driveRoot,
                    summaryText: $"Speicherplatz auf {driveRoot} unbekannt · Benötigt: ca. {FormatBytes(sanitizedRequired)}");
            }

            long freeBytes = freeBytesNullable.Value;
            bool enough = freeBytes >= sanitizedRequired;
            string summary = enough
                ? $"Frei ({driveRoot}): {FormatBytes(freeBytes)}  ·  Benötigt: ca. {FormatBytes(sanitizedRequired)}"
                : $"Zu wenig Speicherplatz auf {driveRoot} (Frei: {FormatBytes(freeBytes)} · Benötigt: ca. {FormatBytes(sanitizedRequired)})";

            return new DiskSpaceCheckResult(
                isAvailable: true,
                freeBytes: freeBytes,
                requiredBytes: sanitizedRequired,
                hasEnoughSpace: enough,
                driveRoot: driveRoot,
                summaryText: summary);
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0)
            {
                bytes = 0;
            }

            const double kb = 1024.0;
            const double mb = kb * 1024.0;
            const double gb = mb * 1024.0;

            if (bytes >= gb)
            {
                return string.Format(GermanCulture, "{0:F1} GB", bytes / gb);
            }

            if (bytes >= mb)
            {
                return string.Format(GermanCulture, "{0:F0} MB", bytes / mb);
            }

            if (bytes >= kb)
            {
                return string.Format(GermanCulture, "{0:F0} KB", bytes / kb);
            }

            return string.Format(GermanCulture, "{0} B", bytes);
        }

        private static long? QueryDriveAvailableFreeSpace(string driveRoot)
        {
            var info = new DriveInfo(driveRoot);
            if (!info.IsReady)
            {
                return null;
            }

            return info.AvailableFreeSpace;
        }
    }
}
