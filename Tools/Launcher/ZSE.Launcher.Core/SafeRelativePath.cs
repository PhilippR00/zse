using System;
using System.IO;

namespace ZSE.Launcher.Core
{
    /// <summary>
    /// Path-traversal defense for relative paths inside release manifests, chunk indexes, and archives.
    /// Rejects rooted paths, drive specifiers, control characters, and '.' / '..' segments.
    /// </summary>
    public static class SafeRelativePath
    {
        public static bool TryNormalize(string? rawPath, out string normalizedPath, out string error)
        {
            normalizedPath = string.Empty;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(rawPath))
            {
                error = "Relative path must not be empty.";
                return false;
            }

            string trimmed = rawPath.Trim();
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (c == '\0' || char.IsControl(c))
                {
                    error = $"Path contains invalid control character: '{rawPath}'.";
                    return false;
                }
            }

            if (trimmed.StartsWith("/", StringComparison.Ordinal) ||
                trimmed.StartsWith("\\", StringComparison.Ordinal) ||
                trimmed.Contains(':', StringComparison.Ordinal) ||
                Path.IsPathRooted(trimmed))
            {
                error = $"Absolute or rooted path is not allowed: '{rawPath}'.";
                return false;
            }

            string slashNormalized = trimmed.Replace('\\', '/');
            string[] segments = slashNormalized.Split('/');
            for (int i = 0; i < segments.Length; i++)
            {
                string segment = segments[i];
                if (string.IsNullOrEmpty(segment) ||
                    segment == "." ||
                    segment == "..")
                {
                    error = $"Path traversal or invalid segment detected in '{rawPath}'.";
                    return false;
                }
            }

            normalizedPath = string.Join("/", segments);
            return true;
        }

        public static string NormalizeOrThrow(string? rawPath)
        {
            if (!TryNormalize(rawPath, out string normalized, out string error))
            {
                throw new InvalidDataException(error);
            }

            return normalized;
        }

        public static string CombineUnderRootOrThrow(string rootDirectory, string relativePath)
        {
            string normalized = NormalizeOrThrow(relativePath);
            string fullRoot = Path.GetFullPath(rootDirectory);
            if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
            {
                fullRoot += Path.DirectorySeparatorChar;
            }

            string osRelative = normalized.Replace('/', Path.DirectorySeparatorChar);
            string combined = Path.GetFullPath(Path.Combine(fullRoot, osRelative));
            if (!combined.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Path escapes target root directory: '{relativePath}'.");
            }

            return combined;
        }
    }
}
