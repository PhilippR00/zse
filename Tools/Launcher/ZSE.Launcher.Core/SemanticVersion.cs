using System;
using System.Globalization;

namespace ZSE.Launcher.Core
{
    /// <summary>
    /// Strict Semantic Version (Major.Minor.Patch[-Prerelease]) with optional leading 'v' prefix support.
    /// </summary>
    public readonly struct SemanticVersion : IComparable<SemanticVersion>, IEquatable<SemanticVersion>
    {
        public int Major { get; }
        public int Minor { get; }
        public int Patch { get; }
        public string PreRelease { get; }

        public SemanticVersion(int major, int minor, int patch, string? preRelease = null)
        {
            if (major < 0 || minor < 0 || patch < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(major), "Version components must be non-negative.");
            }

            Major = major;
            Minor = minor;
            Patch = patch;
            PreRelease = string.IsNullOrWhiteSpace(preRelease) ? string.Empty : preRelease.Trim();
        }

        public static bool TryParse(string? raw, out SemanticVersion version)
        {
            version = default;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            string trimmed = raw.Trim();
            if (trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(1);
            }

            // Strip build metadata (+...)
            int plusIdx = trimmed.IndexOf('+');
            if (plusIdx >= 0)
            {
                trimmed = trimmed.Substring(0, plusIdx);
            }

            string preRelease = string.Empty;
            int dashIdx = trimmed.IndexOf('-');
            if (dashIdx >= 0)
            {
                preRelease = trimmed.Substring(dashIdx + 1).Trim();
                trimmed = trimmed.Substring(0, dashIdx);
                if (string.IsNullOrEmpty(preRelease))
                {
                    return false;
                }
            }

            string[] parts = trimmed.Split('.');
            if (parts.Length < 2 || parts.Length > 3)
            {
                return false;
            }

            if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int major) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minor))
            {
                return false;
            }

            int patch = 0;
            if (parts.Length == 3 &&
                !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out patch))
            {
                return false;
            }

            version = new SemanticVersion(major, minor, patch, preRelease);
            return true;
        }

        public static SemanticVersion Parse(string raw)
        {
            if (!TryParse(raw, out SemanticVersion version))
            {
                throw new FormatException($"Invalid semantic version: '{raw}'.");
            }

            return version;
        }

        public int CompareTo(SemanticVersion other)
        {
            int cmp = Major.CompareTo(other.Major);
            if (cmp != 0) return cmp;

            cmp = Minor.CompareTo(other.Minor);
            if (cmp != 0) return cmp;

            cmp = Patch.CompareTo(other.Patch);
            if (cmp != 0) return cmp;

            bool thisHasPre = !string.IsNullOrEmpty(PreRelease);
            bool otherHasPre = !string.IsNullOrEmpty(other.PreRelease);

            if (!thisHasPre && !otherHasPre) return 0;
            if (!thisHasPre) return 1;  // Release > PreRelease
            if (!otherHasPre) return -1;

            return string.Compare(PreRelease, other.PreRelease, StringComparison.OrdinalIgnoreCase);
        }

        public bool Equals(SemanticVersion other)
        {
            return Major == other.Major
                   && Minor == other.Minor
                   && Patch == other.Patch
                   && string.Equals(PreRelease, other.PreRelease, StringComparison.OrdinalIgnoreCase);
        }

        public override bool Equals(object? obj) => obj is SemanticVersion other && Equals(other);

        public override int GetHashCode()
        {
            return HashCode.Combine(Major, Minor, Patch, PreRelease.ToUpperInvariant());
        }

        public override string ToString()
        {
            string core = string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}", Major, Minor, Patch);
            return string.IsNullOrEmpty(PreRelease) ? core : $"{core}-{PreRelease}";
        }

        public static bool operator ==(SemanticVersion left, SemanticVersion right) => left.Equals(right);
        public static bool operator !=(SemanticVersion left, SemanticVersion right) => !left.Equals(right);
        public static bool operator >(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) > 0;
        public static bool operator <(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) < 0;
        public static bool operator >=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) >= 0;
        public static bool operator <=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) <= 0;
    }
}
