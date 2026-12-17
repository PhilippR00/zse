using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ZSE.Core.Simulation
{
    public enum BugReportCategory
    {
        Gameplay = 0,
        Ui = 1,
        Graphics = 2,
        Audio = 3,
        Coop = 4,
        Performance = 5,
        Other = 6
    }

    public enum BugReportSeverity
    {
        Low = 0,
        Medium = 1,
        High = 2,
        Blocker = 3
    }

    /// <summary>
    /// Local user configuration for the Alpha GitHub Bug Reporter.
    /// Stored strictly outside Git in Application.persistentDataPath/ZSE_Settings/bug_reporter.json.
    /// </summary>
    public sealed class BugReportConfig
    {
        public const int CurrentSchemaVersion = 1;
        public const string DefaultOwner = "PhilippR00";
        public const string DefaultRepo = "zse";
        public const string DefaultArtifactsBranch = "alpha-bug-reports";
        public const int DefaultJpegQuality = 82;
        public const int DefaultMaxScreenshotWidth = 1920;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string GitHubOwner { get; set; } = DefaultOwner;
        public string GitHubRepo { get; set; } = DefaultRepo;
        public string ArtifactsOwner { get; set; } = string.Empty;
        public string ArtifactsRepo { get; set; } = string.Empty;
        public string ArtifactsBranch { get; set; } = DefaultArtifactsBranch;
        public string PersonalAccessToken { get; set; } = string.Empty;
        public string ReporterName { get; set; } = string.Empty;
        public bool IncludeScreenshot { get; set; } = true;
        public bool IncludeSnapshot { get; set; } = true;
        public bool IncludeLogs { get; set; } = true;
        public int JpegQuality { get; set; } = DefaultJpegQuality;
        public int MaxScreenshotWidth { get; set; } = DefaultMaxScreenshotWidth;

        public string EffectiveArtifactsOwner =>
            string.IsNullOrWhiteSpace(ArtifactsOwner) ? GitHubOwner : ArtifactsOwner.Trim();

        public string EffectiveArtifactsRepo =>
            string.IsNullOrWhiteSpace(ArtifactsRepo) ? GitHubRepo : ArtifactsRepo.Trim();

        public string EffectiveArtifactsBranch =>
            string.IsNullOrWhiteSpace(ArtifactsBranch) ? DefaultArtifactsBranch : ArtifactsBranch.Trim();

        public static BugReportConfig CreateDefault()
        {
            var cfg = new BugReportConfig();
            cfg.Normalize();
            return cfg;
        }

        public BugReportConfig Clone()
        {
            var copy = new BugReportConfig
            {
                SchemaVersion = SchemaVersion,
                GitHubOwner = GitHubOwner,
                GitHubRepo = GitHubRepo,
                ArtifactsOwner = ArtifactsOwner,
                ArtifactsRepo = ArtifactsRepo,
                ArtifactsBranch = ArtifactsBranch,
                PersonalAccessToken = PersonalAccessToken,
                ReporterName = ReporterName,
                IncludeScreenshot = IncludeScreenshot,
                IncludeSnapshot = IncludeSnapshot,
                IncludeLogs = IncludeLogs,
                JpegQuality = JpegQuality,
                MaxScreenshotWidth = MaxScreenshotWidth
            };
            copy.Normalize();
            return copy;
        }

        public void Normalize()
        {
            SchemaVersion = CurrentSchemaVersion;
            GitHubOwner = string.IsNullOrWhiteSpace(GitHubOwner) ? DefaultOwner : GitHubOwner.Trim();
            GitHubRepo = string.IsNullOrWhiteSpace(GitHubRepo) ? DefaultRepo : GitHubRepo.Trim();
            ArtifactsOwner = ArtifactsOwner != null ? ArtifactsOwner.Trim() : string.Empty;
            ArtifactsRepo = ArtifactsRepo != null ? ArtifactsRepo.Trim() : string.Empty;
            ArtifactsBranch = string.IsNullOrWhiteSpace(ArtifactsBranch) ? DefaultArtifactsBranch : ArtifactsBranch.Trim();
            PersonalAccessToken = PersonalAccessToken != null ? PersonalAccessToken.Trim() : string.Empty;
            ReporterName = ReporterName != null ? ReporterName.Trim() : string.Empty;
            JpegQuality = Math.Clamp(JpegQuality, 40, 95);
            MaxScreenshotWidth = Math.Clamp(MaxScreenshotWidth, 640, 3840);
        }

        public bool HasValidTargetRepository()
        {
            return !string.IsNullOrWhiteSpace(GitHubOwner) && !string.IsNullOrWhiteSpace(GitHubRepo);
        }
    }

    public static class BugReportConfigSerializer
    {
        public static string Serialize(BugReportConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            BugReportConfig norm = config.Clone();
            var sb = new StringBuilder(512);
            sb.Append("{\n");
            SimpleJsonCodec.WriteIntProperty(sb, "schemaVersion", norm.SchemaVersion, 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "githubOwner", norm.GitHubOwner, 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "githubRepo", norm.GitHubRepo, 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "artifactsOwner", norm.ArtifactsOwner, 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "artifactsRepo", norm.ArtifactsRepo, 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "artifactsBranch", norm.ArtifactsBranch, 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "personalAccessToken", norm.PersonalAccessToken, 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "reporterName", norm.ReporterName, 1, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "includeScreenshot", norm.IncludeScreenshot, 1, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "includeSnapshot", norm.IncludeSnapshot, 1, trailingComma: true);
            SimpleJsonCodec.WriteBoolProperty(sb, "includeLogs", norm.IncludeLogs, 1, trailingComma: true);
            SimpleJsonCodec.WriteIntProperty(sb, "jpegQuality", norm.JpegQuality, 1, trailingComma: true);
            SimpleJsonCodec.WriteIntProperty(sb, "maxScreenshotWidth", norm.MaxScreenshotWidth, 1, trailingComma: false);
            sb.Append("}\n");
            return sb.ToString();
        }

        public static bool TryDeserialize(string json, out BugReportConfig config, out string error)
        {
            config = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Bug report config JSON is empty.";
                return false;
            }

            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out string parseError))
            {
                error = "Invalid bug report config JSON: " + parseError;
                return false;
            }

            BugReportConfig parsed = BugReportConfig.CreateDefault();
            if (SimpleJsonCodec.TryGetInt(root, "schemaVersion", out int schema)) parsed.SchemaVersion = schema;
            if (SimpleJsonCodec.TryGetString(root, "githubOwner", out string owner)) parsed.GitHubOwner = owner;
            if (SimpleJsonCodec.TryGetString(root, "githubRepo", out string repo)) parsed.GitHubRepo = repo;
            if (SimpleJsonCodec.TryGetString(root, "artifactsOwner", out string artOwner)) parsed.ArtifactsOwner = artOwner;
            if (SimpleJsonCodec.TryGetString(root, "artifactsRepo", out string artRepo)) parsed.ArtifactsRepo = artRepo;
            if (SimpleJsonCodec.TryGetString(root, "artifactsBranch", out string branch)) parsed.ArtifactsBranch = branch;
            if (SimpleJsonCodec.TryGetString(root, "personalAccessToken", out string token)) parsed.PersonalAccessToken = token;
            if (SimpleJsonCodec.TryGetString(root, "reporterName", out string reporter)) parsed.ReporterName = reporter;
            if (SimpleJsonCodec.TryGetBool(root, "includeScreenshot", out bool incShot)) parsed.IncludeScreenshot = incShot;
            if (SimpleJsonCodec.TryGetBool(root, "includeSnapshot", out bool incSnap)) parsed.IncludeSnapshot = incSnap;
            if (SimpleJsonCodec.TryGetBool(root, "includeLogs", out bool incLogs)) parsed.IncludeLogs = incLogs;
            if (SimpleJsonCodec.TryGetInt(root, "jpegQuality", out int jpegQ)) parsed.JpegQuality = jpegQ;
            if (SimpleJsonCodec.TryGetInt(root, "maxScreenshotWidth", out int maxW)) parsed.MaxScreenshotWidth = maxW;

            parsed.Normalize();
            config = parsed;
            return true;
        }

        public static string MaskToken(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return "(nicht gesetzt)";
            }

            string trimmed = token.Trim();
            if (trimmed.Length <= 8)
            {
                return "****";
            }

            return trimmed.Substring(0, 4) + "..." + trimmed.Substring(trimmed.Length - 4);
        }
    }

    public sealed class BugLogEntry
    {
        public string TimestampUtc { get; set; } = string.Empty;
        public string Level { get; set; } = "Log";
        public string Message { get; set; } = string.Empty;
        public string StackTrace { get; set; } = string.Empty;
    }

    /// <summary>
    /// Thread-safe bounded ring buffer capturing recent Unity log/warning/error entries with automatic secret redaction.
    /// </summary>
    public sealed class BugLogRingBuffer
    {
        public const int DefaultCapacity = 150;
        public const int MaxMessageLength = 600;
        public const int MaxStackLength = 700;

        private readonly object _gate = new object();
        private readonly BugLogEntry[] _entries;
        private int _head;
        private int _count;
        private int _totalErrors;
        private int _totalWarnings;
        private int _totalLogs;

        public int Capacity => _entries.Length;

        public BugLogRingBuffer(int capacity = DefaultCapacity)
        {
            int safeCap = Math.Clamp(capacity, 10, 1000);
            _entries = new BugLogEntry[safeCap];
        }

        public void Add(DateTime utcNow, string level, string message, string stackTrace)
        {
            string normLevel = string.IsNullOrWhiteSpace(level) ? "Log" : level.Trim();
            string cleanMsg = Truncate(BugReportSecretRedactor.Redact(message ?? string.Empty, null), MaxMessageLength);
            bool includeStack = !string.Equals(normLevel, "Log", StringComparison.OrdinalIgnoreCase);
            string cleanStack = includeStack
                ? Truncate(BugReportSecretRedactor.Redact(stackTrace ?? string.Empty, null), MaxStackLength)
                : string.Empty;

            var entry = new BugLogEntry
            {
                TimestampUtc = utcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture),
                Level = normLevel,
                Message = cleanMsg,
                StackTrace = cleanStack
            };

            lock (_gate)
            {
                _entries[_head] = entry;
                _head = (_head + 1) % _entries.Length;
                if (_count < _entries.Length)
                {
                    _count++;
                }

                _totalLogs++;
                if (string.Equals(normLevel, "Error", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(normLevel, "Exception", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(normLevel, "Assert", StringComparison.OrdinalIgnoreCase))
                {
                    _totalErrors++;
                }
                else if (string.Equals(normLevel, "Warning", StringComparison.OrdinalIgnoreCase))
                {
                    _totalWarnings++;
                }
            }
        }

        public List<BugLogEntry> SnapshotEntries(int maxEntries = DefaultCapacity)
        {
            int limit = Math.Max(0, maxEntries);
            var list = new List<BugLogEntry>();
            if (limit == 0)
            {
                return list;
            }

            lock (_gate)
            {
                int take = Math.Min(_count, limit);
                int start = (_head - take + _entries.Length) % _entries.Length;
                for (int i = 0; i < take; i++)
                {
                    BugLogEntry e = _entries[(start + i) % _entries.Length];
                    if (e != null)
                    {
                        list.Add(new BugLogEntry
                        {
                            TimestampUtc = e.TimestampUtc,
                            Level = e.Level,
                            Message = e.Message,
                            StackTrace = e.StackTrace
                        });
                    }
                }
            }

            return list;
        }

        public void GetCounts(out int bufferedCount, out int totalLogs, out int totalWarnings, out int totalErrors)
        {
            lock (_gate)
            {
                bufferedCount = _count;
                totalLogs = _totalLogs;
                totalWarnings = _totalWarnings;
                totalErrors = _totalErrors;
            }
        }

        public void Clear()
        {
            lock (_gate)
            {
                Array.Clear(_entries, 0, _entries.Length);
                _head = 0;
                _count = 0;
                _totalErrors = 0;
                _totalWarnings = 0;
                _totalLogs = 0;
            }
        }

        private static string Truncate(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLen)
            {
                return text ?? string.Empty;
            }

            return text.Substring(0, maxLen) + "...";
        }
    }

    /// <summary>
    /// Redacts GitHub tokens and authorization headers so secrets never leak into public issues or snapshot files.
    /// </summary>
    public static class BugReportSecretRedactor
    {
        public static string Redact(string input, string activeToken)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            string result = input;
            if (!string.IsNullOrWhiteSpace(activeToken))
            {
                string trimmed = activeToken.Trim();
                if (trimmed.Length >= 6)
                {
                    result = result.Replace(trimmed, "[REDACTED_TOKEN]");
                }
            }

            result = RedactPrefixedToken(result, "github_pat_");
            result = RedactPrefixedToken(result, "ghp_");
            result = RedactPrefixedToken(result, "gho_");
            result = RedactPrefixedToken(result, "ghu_");
            result = RedactPrefixedToken(result, "ghs_");
            return result;
        }

        private static string RedactPrefixedToken(string text, string prefix)
        {
            int idx = text.IndexOf(prefix, StringComparison.Ordinal);
            if (idx < 0)
            {
                return text;
            }

            var sb = new StringBuilder(text.Length);
            int cursor = 0;
            while (idx >= 0)
            {
                sb.Append(text, cursor, idx - cursor);
                int end = idx + prefix.Length;
                while (end < text.Length && IsTokenChar(text[end]))
                {
                    end++;
                }

                if (end - (idx + prefix.Length) >= 6)
                {
                    sb.Append("[REDACTED_TOKEN]");
                }
                else
                {
                    sb.Append(text, idx, end - idx);
                }

                cursor = end;
                idx = text.IndexOf(prefix, cursor, StringComparison.Ordinal);
            }

            if (cursor < text.Length)
            {
                sb.Append(text, cursor, text.Length - cursor);
            }

            return sb.ToString();
        }

        private static bool IsTokenChar(char c)
        {
            return (c >= 'a' && c <= 'z') ||
                   (c >= 'A' && c <= 'Z') ||
                   (c >= '0' && c <= '9') ||
                   c == '_' || c == '-';
        }
    }

    public sealed class SnapshotEntitySummary
    {
        public string Name { get; set; } = string.Empty;
        public string Kind { get; set; } = string.Empty;
        public string State { get; set; } = string.Empty;
        public float DistanceMeters { get; set; }
        public float Hp { get; set; }
        public float MaxHp { get; set; }
        public SimVector3 Position { get; set; }
        public bool IsActive { get; set; }
    }

    public sealed class SnapshotSquadMemberSummary
    {
        public ulong ClientId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string LifeState { get; set; } = string.Empty;
        public float Hp { get; set; }
        public SimVector3 Position { get; set; }
        public bool IsHost { get; set; }
        public bool IsLocal { get; set; }
    }

    /// <summary>
    /// Complete structured, machine- and human-readable snapshot of the running ZSE game state
    /// captured at the exact frame the Bug Report button / F8 hotkey is pressed.
    /// </summary>
    public sealed class GameSnapshotModel
    {
        public string TicketId { get; set; } = string.Empty;
        public string CapturedAtUtc { get; set; } = string.Empty;
        public string AppVersion { get; set; } = string.Empty;
        public string UnityVersion { get; set; } = string.Empty;
        public string Platform { get; set; } = string.Empty;
        public int ScreenWidth { get; set; }
        public int ScreenHeight { get; set; }
        public string DisplayMode { get; set; } = string.Empty;
        public float CurrentFps { get; set; }
        public float TimeScale { get; set; } = 1f;
        public float UptimeSeconds { get; set; }

        // Scene & UI Context
        public string SceneName { get; set; } = string.Empty;
        public string GameLoopPhase { get; set; } = string.Empty;
        public string ActiveScreen { get; set; } = string.Empty;
        public string ActiveHubTab { get; set; } = string.Empty;
        public string ActiveModals { get; set; } = "None";
        public string CursorLockState { get; set; } = string.Empty;
        public bool CursorVisible { get; set; }

        // Profile & Meta
        public string ProfileName { get; set; } = string.Empty;
        public int Credits { get; set; }
        public int Xp { get; set; }
        public int RaidsPlayed { get; set; }
        public int Extractions { get; set; }
        public int Deaths { get; set; }
        public bool IsInfectedInHub { get; set; }
        public string SelectedSectorId { get; set; } = string.Empty;
        public string SelectedSectorName { get; set; } = string.Empty;
        public string SelectedTimeOfDay { get; set; } = string.Empty;
        public int StashItemCount { get; set; }
        public string BunkerSummary { get; set; } = string.Empty;

        // Raid & Player Telemetry
        public bool IsInRaid { get; set; }
        public bool IsNight { get; set; }
        public bool FlashlightOn { get; set; }
        public float FlashlightBatteryPct { get; set; }
        public double RaidElapsedSeconds { get; set; }
        public double RaidRemainingSeconds { get; set; }
        public int RaidKills { get; set; }
        public int BitesReceived { get; set; }
        public int RaiderHitsReceived { get; set; }
        public bool IsSpectating { get; set; }
        public string ActiveToast { get; set; } = string.Empty;

        public bool HasPlayerTransform { get; set; }
        public SimVector3 PlayerPosition { get; set; }
        public float PlayerYawDegrees { get; set; }
        public float PlayerPitchDegrees { get; set; }
        public bool PlayerGrounded { get; set; }
        public bool PlayerSprinting { get; set; }
        public float PlayerMoveSpeedMultiplier { get; set; } = 1f;

        public float Hp { get; set; }
        public float MaxHp { get; set; }
        public float MoveStamina { get; set; }
        public float MaxMoveStamina { get; set; }
        public float CombatStamina { get; set; }
        public float MaxCombatStamina { get; set; }
        public float HungerPct { get; set; }
        public float ThirstPct { get; set; }
        public bool IsBleeding { get; set; }
        public bool IsInfected { get; set; }
        public float InfectionRemainingSeconds { get; set; }
        public float CarryWeightKg { get; set; }
        public float MaxWeightKg { get; set; }
        public string EncumbranceTier { get; set; } = string.Empty;
        public int BackpackItemCount { get; set; }
        public int SecureItemCount { get; set; }

        // Active Weapon
        public string ActiveWeaponSlot { get; set; } = string.Empty;
        public string ActiveWeaponId { get; set; } = string.Empty;
        public string ActiveWeaponName { get; set; } = string.Empty;
        public int AmmoInMag { get; set; }
        public int AmmoReserve { get; set; }
        public string ActiveWeaponMods { get; set; } = string.Empty;
        public float CurrentNoiseMeters { get; set; }
        public bool IsReloading { get; set; }
        public bool IsAiming { get; set; }

        // World Entities
        public int ZombiesTotal { get; set; }
        public int ZombiesAlive { get; set; }
        public int ZombiesActive { get; set; }
        public int RaidersTotal { get; set; }
        public int RaidersAlive { get; set; }
        public int LootContainersTotal { get; set; }
        public int LootContainersOpened { get; set; }
        public int DynamicDropsCount { get; set; }
        public List<SnapshotEntitySummary> NearestEnemies { get; set; } = new List<SnapshotEntitySummary>();
        public List<SnapshotEntitySummary> ExtractionZones { get; set; } = new List<SnapshotEntitySummary>();

        // Co-op / Network
        public bool IsCoopSession { get; set; }
        public bool IsNetworkListening { get; set; }
        public bool IsAuthorityHost { get; set; } = true;
        public string CoopTransportMode { get; set; } = string.Empty;
        public bool SteamInitialized { get; set; }
        public string CoopLobbyStatus { get; set; } = string.Empty;
        public List<SnapshotSquadMemberSummary> SquadMembers { get; set; } = new List<SnapshotSquadMemberSummary>();

        // Logs
        public int TotalLogCount { get; set; }
        public int TotalWarningCount { get; set; }
        public int TotalErrorCount { get; set; }
        public List<BugLogEntry> RecentLogs { get; set; } = new List<BugLogEntry>();

        public string BuildCompactSummaryLine()
        {
            string scene = string.IsNullOrWhiteSpace(SceneName) ? "Unbekannt" : SceneName;
            if (IsInRaid)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} · HP {1:0}/{2:0} · Pos ({3:0.0}, {4:0.0}, {5:0.0}) · Gegner {6}Z/{7}R · {8} Logs ({9} Err)",
                    scene,
                    Hp,
                    MaxHp,
                    PlayerPosition.X,
                    PlayerPosition.Y,
                    PlayerPosition.Z,
                    ZombiesAlive,
                    RaidersAlive,
                    RecentLogs != null ? RecentLogs.Count : 0,
                    TotalErrorCount);
            }

            string screen = !string.IsNullOrWhiteSpace(ActiveHubTab)
                ? ActiveScreen + "/" + ActiveHubTab
                : (!string.IsNullOrWhiteSpace(ActiveScreen) ? ActiveScreen : GameLoopPhase);
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} ({1}) · Profil {2} · {3} CR · {4} Logs ({5} Err)",
                scene,
                string.IsNullOrWhiteSpace(screen) ? "Menü" : screen,
                string.IsNullOrWhiteSpace(ProfileName) ? "—" : ProfileName,
                Credits,
                RecentLogs != null ? RecentLogs.Count : 0,
                TotalErrorCount);
        }
    }

    public sealed class BugReportDraft
    {
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public BugReportCategory Category { get; set; } = BugReportCategory.Gameplay;
        public BugReportSeverity Severity { get; set; } = BugReportSeverity.Medium;
        public string ReporterName { get; set; } = string.Empty;
        public bool IncludeScreenshot { get; set; } = true;
        public bool IncludeSnapshot { get; set; } = true;
        public bool IncludeLogs { get; set; } = true;
    }

    public sealed class BugReportArtifactLinks
    {
        public string ArtifactsOwner { get; set; } = string.Empty;
        public string ArtifactsRepo { get; set; } = string.Empty;
        public string ArtifactsBranch { get; set; } = string.Empty;
        public string ScreenshotRepoPath { get; set; } = string.Empty;
        public string ScreenshotRawUrl { get; set; } = string.Empty;
        public string SnapshotRepoPath { get; set; } = string.Empty;
        public string SnapshotRawUrl { get; set; } = string.Empty;
    }

    /// <summary>
    /// Pure C# builder for GitHub Contents API &amp; Issues API payloads following the agent-readable
    /// Cycling-Projekt AuditTicketService.cs pattern (no user-attachments; committed repo artifacts + raw blob URLs).
    /// </summary>
    public static class BugReportPayloadBuilder
    {
        public static string GenerateTicketId(DateTime utcNow, string randomSuffix)
        {
            string stamp = utcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string suffix = SanitizeSlug(randomSuffix);
            if (string.IsNullOrEmpty(suffix))
            {
                suffix = "0000";
            }
            else if (suffix.Length > 8)
            {
                suffix = suffix.Substring(0, 8);
            }

            return "zse-" + stamp + "-" + suffix;
        }

        public static string BuildScreenshotRepoPath(string ticketId)
        {
            return "tickets/" + SanitizeSlug(ticketId) + "/screenshot.jpg";
        }

        public static string BuildSnapshotRepoPath(string ticketId)
        {
            return "tickets/" + SanitizeSlug(ticketId) + "/snapshot.json";
        }

        public static string BuildRawGitHubBlobUrl(string owner, string repo, string branch, string repoPath)
        {
            string o = (owner ?? string.Empty).Trim();
            string r = (repo ?? string.Empty).Trim();
            string b = (branch ?? "main").Trim();
            string p = (repoPath ?? string.Empty).Trim().TrimStart('/');
            return string.Format(
                CultureInfo.InvariantCulture,
                "https://github.com/{0}/{1}/blob/{2}/{3}?raw=true",
                Uri.EscapeDataString(o),
                Uri.EscapeDataString(r),
                Uri.EscapeDataString(b),
                EscapeRepoPathSegments(p));
        }

        public static string BuildContentsApiUrl(string owner, string repo, string repoPath)
        {
            string o = (owner ?? string.Empty).Trim();
            string r = (repo ?? string.Empty).Trim();
            string p = (repoPath ?? string.Empty).Trim().TrimStart('/');
            return string.Format(
                CultureInfo.InvariantCulture,
                "https://api.github.com/repos/{0}/{1}/contents/{2}",
                Uri.EscapeDataString(o),
                Uri.EscapeDataString(r),
                EscapeRepoPathSegments(p));
        }

        public static string BuildIssuesApiUrl(string owner, string repo)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "https://api.github.com/repos/{0}/{1}/issues",
                Uri.EscapeDataString((owner ?? string.Empty).Trim()),
                Uri.EscapeDataString((repo ?? string.Empty).Trim()));
        }

        public static string BuildGitRefApiUrl(string owner, string repo, string branch)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "https://api.github.com/repos/{0}/{1}/git/ref/heads/{2}",
                Uri.EscapeDataString((owner ?? string.Empty).Trim()),
                Uri.EscapeDataString((repo ?? string.Empty).Trim()),
                EscapeRepoPathSegments((branch ?? "main").Trim()));
        }

        public static string BuildCreateGitRefApiUrl(string owner, string repo)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "https://api.github.com/repos/{0}/{1}/git/refs",
                Uri.EscapeDataString((owner ?? string.Empty).Trim()),
                Uri.EscapeDataString((repo ?? string.Empty).Trim()));
        }

        public static string BuildCreateGitRefBodyJson(string branch, string sha)
        {
            var sb = new StringBuilder(160);
            sb.Append("{\n");
            SimpleJsonCodec.WriteStringProperty(sb, "ref", "refs/heads/" + (branch ?? string.Empty).Trim(), 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "sha", (sha ?? string.Empty).Trim(), 1, trailingComma: false);
            sb.Append("}\n");
            return sb.ToString();
        }

        public static string BuildContentsPutBodyJson(string commitMessage, string base64Content, string branch)
        {
            var sb = new StringBuilder((base64Content != null ? base64Content.Length : 0) + 256);
            sb.Append("{\n");
            SimpleJsonCodec.WriteStringProperty(sb, "message", commitMessage ?? "chore(bug-report): attach artifact", 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "content", base64Content ?? string.Empty, 1, trailingComma: !string.IsNullOrWhiteSpace(branch));
            if (!string.IsNullOrWhiteSpace(branch))
            {
                SimpleJsonCodec.WriteStringProperty(sb, "branch", branch.Trim(), 1, trailingComma: false);
            }
            sb.Append("}\n");
            return sb.ToString();
        }

        public static string BuildIssuePostBodyJson(string title, string bodyMarkdown, IReadOnlyList<string> labels)
        {
            var sb = new StringBuilder((bodyMarkdown != null ? bodyMarkdown.Length : 0) + 256);
            sb.Append("{\n");
            SimpleJsonCodec.WriteStringProperty(sb, "title", title ?? "[Alpha Bug] Report", 1, trailingComma: true);
            SimpleJsonCodec.WriteStringProperty(sb, "body", bodyMarkdown ?? string.Empty, 1, trailingComma: labels != null && labels.Count > 0);
            if (labels != null && labels.Count > 0)
            {
                SimpleJsonCodec.WriteIndent(sb, 1);
                sb.Append("\"labels\": [");
                for (int i = 0; i < labels.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append('"');
                    SimpleJsonCodec.AppendEscaped(sb, labels[i] ?? string.Empty);
                    sb.Append('"');
                }
                sb.Append("]\n");
            }
            sb.Append("}\n");
            return sb.ToString();
        }

        public static List<string> BuildIssueLabels(BugReportCategory category, BugReportSeverity severity)
        {
            return new List<string>
            {
                "bug",
                "alpha-report",
                "area:" + GetCategorySlug(category),
                "severity:" + GetSeveritySlug(severity)
            };
        }

        public static string BuildIssueTitle(BugReportDraft draft, GameSnapshotModel snapshot)
        {
            string cat = GetCategoryDisplayName(draft != null ? draft.Category : BugReportCategory.Other);
            string rawTitle = draft != null ? (draft.Title ?? string.Empty).Trim() : string.Empty;

            if (string.IsNullOrWhiteSpace(rawTitle) && draft != null && !string.IsNullOrWhiteSpace(draft.Description))
            {
                string desc = draft.Description.Trim();
                int nl = desc.IndexOfAny(new[] { '\r', '\n' });
                rawTitle = nl > 0 ? desc.Substring(0, nl).Trim() : desc;
            }

            if (string.IsNullOrWhiteSpace(rawTitle))
            {
                rawTitle = "Alpha Bug Report";
            }

            if (rawTitle.Length > 84)
            {
                rawTitle = rawTitle.Substring(0, 81).TrimEnd() + "...";
            }

            string sceneSuffix = snapshot != null && !string.IsNullOrWhiteSpace(snapshot.SceneName)
                ? " (" + snapshot.SceneName + ")"
                : string.Empty;

            return string.Format(CultureInfo.InvariantCulture, "[Alpha][{0}] {1}{2}", cat, rawTitle, sceneSuffix);
        }

        public static string BuildIssueMarkdownBody(
            BugReportDraft draft,
            GameSnapshotModel snapshot,
            BugReportArtifactLinks artifacts,
            string activeTokenForRedaction = null)
        {
            var sb = new StringBuilder(4096);
            string ticketId = snapshot != null && !string.IsNullOrWhiteSpace(snapshot.TicketId)
                ? snapshot.TicketId
                : "unknown-ticket";

            BugReportCategory cat = draft != null ? draft.Category : BugReportCategory.Other;
            BugReportSeverity sev = draft != null ? draft.Severity : BugReportSeverity.Medium;
            string reporter = draft != null && !string.IsNullOrWhiteSpace(draft.ReporterName)
                ? draft.ReporterName.Trim()
                : (snapshot != null && !string.IsNullOrWhiteSpace(snapshot.ProfileName) ? snapshot.ProfileName : "Tester");

            sb.Append("## Beschreibung\n\n");
            string desc = draft != null && !string.IsNullOrWhiteSpace(draft.Description)
                ? BugReportSecretRedactor.Redact(draft.Description.Trim(), activeTokenForRedaction)
                : "_(Keine Beschreibung eingegeben)_";
            sb.Append(desc).Append("\n\n");

            sb.Append("| Feld | Wert |\n|---|---|\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "| **Ticket-ID** | `{0}` |\n", ticketId);
            sb.AppendFormat(CultureInfo.InvariantCulture, "| **Kategorie** | `{0}` |\n", GetCategoryDisplayName(cat));
            sb.AppendFormat(CultureInfo.InvariantCulture, "| **Priorität** | `{0}` |\n", GetSeverityDisplayName(sev));
            sb.AppendFormat(CultureInfo.InvariantCulture, "| **Melder** | `{0}` |\n", EscapeMarkdownCell(reporter));
            if (snapshot != null)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "| **Zeitpunkt (UTC)** | `{0}` |\n", snapshot.CapturedAtUtc);
                sb.AppendFormat(CultureInfo.InvariantCulture, "| **Build / Engine** | `v{0}` · Unity `{1}` · `{2}` |\n",
                    snapshot.AppVersion, snapshot.UnityVersion, snapshot.Platform);
                sb.AppendFormat(CultureInfo.InvariantCulture, "| **Szene / Phase** | `{0}` · `{1}` ({2}) |\n",
                    snapshot.SceneName,
                    snapshot.GameLoopPhase,
                    !string.IsNullOrWhiteSpace(snapshot.ActiveHubTab) ? snapshot.ActiveScreen + "/" + snapshot.ActiveHubTab : snapshot.ActiveScreen);
            }
            sb.Append("\n");

            if (artifacts != null && !string.IsNullOrWhiteSpace(artifacts.ScreenshotRawUrl))
            {
                sb.Append("## Screenshot\n\n");
                sb.AppendFormat(CultureInfo.InvariantCulture, "![Screenshot]({0})\n\n", artifacts.ScreenshotRawUrl);
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "- **Repo-Pfad (Screenshot):** `{0}` (Repo: `{1}/{2}`, Branch: `{3}`)\n",
                    artifacts.ScreenshotRepoPath,
                    artifacts.ArtifactsOwner,
                    artifacts.ArtifactsRepo,
                    artifacts.ArtifactsBranch);
                if (!string.IsNullOrWhiteSpace(artifacts.SnapshotRepoPath))
                {
                    sb.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "- **Repo-Pfad (Full Snapshot JSON):** `{0}` ([Raw JSON]({1}))\n",
                        artifacts.SnapshotRepoPath,
                        artifacts.SnapshotRawUrl);
                }
                sb.Append("\n");
            }
            else if (artifacts != null && !string.IsNullOrWhiteSpace(artifacts.SnapshotRepoPath))
            {
                sb.Append("## Snapshot-Artefakt\n\n");
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "- **Repo-Pfad (Full Snapshot JSON):** `{0}` (Repo: `{1}/{2}`, Branch: `{3}`, [Raw JSON]({4}))\n\n",
                    artifacts.SnapshotRepoPath,
                    artifacts.ArtifactsOwner,
                    artifacts.ArtifactsRepo,
                    artifacts.ArtifactsBranch,
                    artifacts.SnapshotRawUrl);
            }

            if (snapshot != null && (draft == null || draft.IncludeSnapshot))
            {
                AppendSnapshotMarkdownTables(sb, snapshot, activeTokenForRedaction);
            }

            if (snapshot != null && (draft == null || draft.IncludeLogs))
            {
                AppendRecentLogsMarkdown(sb, snapshot, activeTokenForRedaction);
            }

            return sb.ToString();
        }

        private static void AppendSnapshotMarkdownTables(StringBuilder sb, GameSnapshotModel s, string token)
        {
            sb.Append("## Game Snapshot (Zahlen & Fakten)\n\n");

            sb.Append("### System, UI & Meta\n\n");
            sb.Append("| Parameter | Wert |\n|---|---|\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "| Auflösung / Modus | `{0}x{1}` · `{2}` |\n", s.ScreenWidth, s.ScreenHeight, EscapeMarkdownCell(s.DisplayMode));
            sb.AppendFormat(CultureInfo.InvariantCulture, "| FPS / TimeScale / Uptime | `{0:0.0} FPS` · `timeScale={1:0.##}` · `{2:0.0}s` |\n", s.CurrentFps, s.TimeScale, s.UptimeSeconds);
            sb.AppendFormat(CultureInfo.InvariantCulture, "| Aktive Modals / Cursor | `{0}` · `lock={1}, visible={2}` |\n",
                EscapeMarkdownCell(s.ActiveModals), EscapeMarkdownCell(s.CursorLockState), s.CursorVisible);
            sb.AppendFormat(CultureInfo.InvariantCulture, "| Profil / Ökonomie | `{0}` · `{1} CR` · `{2} XP` · Raids `{3}` (Exfil `{4}` / Tod `{5}`) · Stash `{6}` |\n",
                EscapeMarkdownCell(s.ProfileName), s.Credits, s.Xp, s.RaidsPlayed, s.Extractions, s.Deaths, s.StashItemCount);
            sb.AppendFormat(CultureInfo.InvariantCulture, "| Sektor / Tageszeit | `{0}` ({1}) · `{2}` |\n",
                EscapeMarkdownCell(s.SelectedSectorId), EscapeMarkdownCell(s.SelectedSectorName), EscapeMarkdownCell(s.SelectedTimeOfDay));
            if (!string.IsNullOrWhiteSpace(s.BunkerSummary))
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "| Bunker-Ausbau | `{0}` |\n", EscapeMarkdownCell(s.BunkerSummary));
            }
            sb.Append("\n");

            if (s.IsInRaid)
            {
                sb.Append("### Raid-Zustand, Spieler & Kampf\n\n");
                sb.Append("| Parameter | Wert |\n|---|---|\n");
                sb.AppendFormat(CultureInfo.InvariantCulture, "| Raid-Timer / Kills | Vergangen `{0:0.0}s` · Rest `{1:0.0}s` · Kills `{2}` · Bisse `{3}` · Raider-Treffer `{4}` |\n",
                    s.RaidElapsedSeconds, s.RaidRemainingSeconds, s.RaidKills, s.BitesReceived, s.RaiderHitsReceived);
                if (s.HasPlayerTransform)
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "| Spieler-Position & Blick | `({0:0.00}, {1:0.00}, {2:0.00})` · Yaw `{3:0.0}°` · Pitch `{4:0.0}°` · Grounded `{5}` · Sprint `{6}` · SpeedMul `{7:0.00}` |\n",
                        s.PlayerPosition.X, s.PlayerPosition.Y, s.PlayerPosition.Z,
                        s.PlayerYawDegrees, s.PlayerPitchDegrees, s.PlayerGrounded, s.PlayerSprinting, s.PlayerMoveSpeedMultiplier);
                }
                sb.AppendFormat(CultureInfo.InvariantCulture, "| Vitals | HP `{0:0.0}/{1:0.0}` · Lauf-Stamina `{2:0}/{3:0}` · Kampf-Stamina `{4:0}/{5:0}` · Blutung `{6}` |\n",
                    s.Hp, s.MaxHp, s.MoveStamina, s.MaxMoveStamina, s.CombatStamina, s.MaxCombatStamina, s.IsBleeding);
                sb.AppendFormat(CultureInfo.InvariantCulture, "| Survival & Infektion | Hunger `{0:0}%` · Durst `{1:0}%` · Infiziert `{2}` ({3:0.0}s) · Gewicht `{4:0.1}/{5:0.1} kg` ({6}) |\n",
                    s.HungerPct, s.ThirstPct, s.IsInfected, s.InfectionRemainingSeconds, s.CarryWeightKg, s.MaxWeightKg, EscapeMarkdownCell(s.EncumbranceTier));
                sb.AppendFormat(CultureInfo.InvariantCulture, "| Waffe & Lärm | Slot `{0}` · `{1}` (`{2}`) · Mag `{3}` / Res `{4}` · Mods `{5}` · Lärm `{6:0.0}m` · Reload `{7}` · ADS `{8}` |\n",
                    EscapeMarkdownCell(s.ActiveWeaponSlot), EscapeMarkdownCell(s.ActiveWeaponName), EscapeMarkdownCell(s.ActiveWeaponId),
                    s.AmmoInMag, s.AmmoReserve, EscapeMarkdownCell(s.ActiveWeaponMods), s.CurrentNoiseMeters, s.IsReloading, s.IsAiming);
                sb.AppendFormat(CultureInfo.InvariantCulture, "| Licht & Inventar | Nacht `{0}` · Lampe `{1}` (`{2:0}%`) · Rucksack `{3}` · Secure `{4}` · Spectator `{5}` |\n",
                    s.IsNight, s.FlashlightOn, s.FlashlightBatteryPct, s.BackpackItemCount, s.SecureItemCount, s.IsSpectating);
                sb.AppendFormat(CultureInfo.InvariantCulture, "| Welt-Entitäten | Zombies `{0}` lebend / `{1}` aktiv / `{2}` gesamt · Raider `{3}/{4}` · Loot `{5}/{6}` geöffnet · Drops `{7}` |\n",
                    s.ZombiesAlive, s.ZombiesActive, s.ZombiesTotal, s.RaidersAlive, s.RaidersTotal, s.LootContainersOpened, s.LootContainersTotal, s.DynamicDropsCount);
                if (!string.IsNullOrWhiteSpace(s.ActiveToast))
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "| Aktiver Toast | `{0}` |\n", EscapeMarkdownCell(BugReportSecretRedactor.Redact(s.ActiveToast, token)));
                }
                sb.Append("\n");

                if (s.NearestEnemies != null && s.NearestEnemies.Count > 0)
                {
                    sb.Append("**Nächste Gegner:**\n");
                    for (int i = 0; i < s.NearestEnemies.Count; i++)
                    {
                        SnapshotEntitySummary e = s.NearestEnemies[i];
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "- `{0}` ({1}) · Dist `{2:0.1}m` · HP `{3:0}/{4:0}` · State `{5}` · Pos `({6:0.1}, {7:0.1}, {8:0.1})` · Active `{9}`\n",
                            EscapeMarkdownCell(e.Name), EscapeMarkdownCell(e.Kind), e.DistanceMeters, e.Hp, e.MaxHp,
                            EscapeMarkdownCell(e.State), e.Position.X, e.Position.Y, e.Position.Z, e.IsActive);
                    }
                    sb.Append("\n");
                }

                if (s.ExtractionZones != null && s.ExtractionZones.Count > 0)
                {
                    sb.Append("**Extraktionszonen:**\n");
                    for (int i = 0; i < s.ExtractionZones.Count; i++)
                    {
                        SnapshotEntitySummary ex = s.ExtractionZones[i];
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "- `{0}` ({1}) · Dist `{2:0.1}m` · State `{3}` · Pos `({4:0.1}, {5:0.1}, {6:0.1})`\n",
                            EscapeMarkdownCell(ex.Name), EscapeMarkdownCell(ex.Kind), ex.DistanceMeters,
                            EscapeMarkdownCell(ex.State), ex.Position.X, ex.Position.Y, ex.Position.Z);
                    }
                    sb.Append("\n");
                }
            }

            if (s.IsCoopSession || s.IsNetworkListening || (s.SquadMembers != null && s.SquadMembers.Count > 0))
            {
                sb.Append("### Co-op & Netzwerk\n\n");
                sb.Append("| Parameter | Wert |\n|---|---|\n");
                sb.AppendFormat(CultureInfo.InvariantCulture, "| Session / Rolle | Co-op `{0}` · Listening `{1}` · Host `{2}` · Transport `{3}` · Steam `{4}` |\n",
                    s.IsCoopSession, s.IsNetworkListening, s.IsAuthorityHost, EscapeMarkdownCell(s.CoopTransportMode), s.SteamInitialized);
                if (!string.IsNullOrWhiteSpace(s.CoopLobbyStatus))
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "| Lobby-Status | `{0}` |\n", EscapeMarkdownCell(BugReportSecretRedactor.Redact(s.CoopLobbyStatus, token)));
                }
                sb.Append("\n");

                if (s.SquadMembers != null && s.SquadMembers.Count > 0)
                {
                    for (int i = 0; i < s.SquadMembers.Count; i++)
                    {
                        SnapshotSquadMemberSummary m = s.SquadMembers[i];
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "- Client `{0}` (`{1}`) · `{2}` · HP `{3:0}` · Pos `({4:0.1}, {5:0.1}, {6:0.1})` · Host `{7}` · Local `{8}`\n",
                            m.ClientId, EscapeMarkdownCell(m.Name), EscapeMarkdownCell(m.LifeState), m.Hp,
                            m.Position.X, m.Position.Y, m.Position.Z, m.IsHost, m.IsLocal);
                    }
                    sb.Append("\n");
                }
            }
        }

        private static void AppendRecentLogsMarkdown(StringBuilder sb, GameSnapshotModel s, string token)
        {
            int count = s.RecentLogs != null ? s.RecentLogs.Count : 0;
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "<details>\n<summary>Unity-Logs (letzte {0} Einträge · gesamt {1} Logs / {2} Warnings / {3} Errors)</summary>\n\n```text\n",
                Math.Min(count, 25),
                s.TotalLogCount,
                s.TotalWarningCount,
                s.TotalErrorCount);

            if (count == 0)
            {
                sb.Append("(Keine gepufferten Logs vorhanden)\n");
            }
            else
            {
                int start = Math.Max(0, count - 25);
                for (int i = start; i < count; i++)
                {
                    BugLogEntry e = s.RecentLogs[i];
                    string msg = BugReportSecretRedactor.Redact(e.Message, token).Replace("```", "'''");
                    sb.AppendFormat(CultureInfo.InvariantCulture, "[{0}] [{1}] {2}\n", e.TimestampUtc, e.Level, msg);
                    if (!string.IsNullOrWhiteSpace(e.StackTrace))
                    {
                        string st = BugReportSecretRedactor.Redact(e.StackTrace, token).Replace("```", "'''");
                        int firstNl = st.IndexOf('\n');
                        string firstLine = firstNl > 0 ? st.Substring(0, firstNl).Trim() : st.Trim();
                        if (!string.IsNullOrEmpty(firstLine))
                        {
                            sb.Append("    at ").Append(firstLine).Append('\n');
                        }
                    }
                }
            }

            sb.Append("```\n\n</details>\n");
        }

        public static string SerializeSnapshotJson(GameSnapshotModel s, string activeTokenForRedaction = null)
        {
            if (s == null)
            {
                return "{}\n";
            }

            var sb = new StringBuilder(4096);
            sb.Append("{\n");
            SimpleJsonCodec.WriteStringProperty(sb, "ticketId", s.TicketId, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "capturedAtUtc", s.CapturedAtUtc, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "appVersion", s.AppVersion, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "unityVersion", s.UnityVersion, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "platform", s.Platform, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "screenWidth", s.ScreenWidth, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "screenHeight", s.ScreenHeight, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "displayMode", s.DisplayMode, 1, true);
            WriteNumber(sb, "currentFps", s.CurrentFps, 1, true);
            WriteNumber(sb, "timeScale", s.TimeScale, 1, true);
            WriteNumber(sb, "uptimeSeconds", s.UptimeSeconds, 1, true);

            SimpleJsonCodec.WriteStringProperty(sb, "sceneName", s.SceneName, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "gameLoopPhase", s.GameLoopPhase, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "activeScreen", s.ActiveScreen, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "activeHubTab", s.ActiveHubTab, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "activeModals", s.ActiveModals, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "cursorLockState", s.CursorLockState, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "cursorVisible", s.CursorVisible, 1, true);

            SimpleJsonCodec.WriteStringProperty(sb, "profileName", s.ProfileName, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "credits", s.Credits, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "xp", s.Xp, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "raidsPlayed", s.RaidsPlayed, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "extractions", s.Extractions, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "deaths", s.Deaths, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isInfectedInHub", s.IsInfectedInHub, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "selectedSectorId", s.SelectedSectorId, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "selectedSectorName", s.SelectedSectorName, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "selectedTimeOfDay", s.SelectedTimeOfDay, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "stashItemCount", s.StashItemCount, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "bunkerSummary", s.BunkerSummary, 1, true);

            SimpleJsonCodec.WriteBoolProperty(sb, "isInRaid", s.IsInRaid, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isNight", s.IsNight, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "flashlightOn", s.FlashlightOn, 1, true);
            WriteNumber(sb, "flashlightBatteryPct", s.FlashlightBatteryPct, 1, true);
            WriteNumber(sb, "raidElapsedSeconds", s.RaidElapsedSeconds, 1, true);
            WriteNumber(sb, "raidRemainingSeconds", s.RaidRemainingSeconds, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "raidKills", s.RaidKills, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "bitesReceived", s.BitesReceived, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "raiderHitsReceived", s.RaiderHitsReceived, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isSpectating", s.IsSpectating, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "activeToast", BugReportSecretRedactor.Redact(s.ActiveToast, activeTokenForRedaction), 1, true);

            SimpleJsonCodec.WriteBoolProperty(sb, "hasPlayerTransform", s.HasPlayerTransform, 1, true);
            WriteVector3Property(sb, "playerPosition", s.PlayerPosition, 1, true);
            WriteNumber(sb, "playerYawDegrees", s.PlayerYawDegrees, 1, true);
            WriteNumber(sb, "playerPitchDegrees", s.PlayerPitchDegrees, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "playerGrounded", s.PlayerGrounded, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "playerSprinting", s.PlayerSprinting, 1, true);
            WriteNumber(sb, "playerMoveSpeedMultiplier", s.PlayerMoveSpeedMultiplier, 1, true);

            WriteNumber(sb, "hp", s.Hp, 1, true);
            WriteNumber(sb, "maxHp", s.MaxHp, 1, true);
            WriteNumber(sb, "moveStamina", s.MoveStamina, 1, true);
            WriteNumber(sb, "maxMoveStamina", s.MaxMoveStamina, 1, true);
            WriteNumber(sb, "combatStamina", s.CombatStamina, 1, true);
            WriteNumber(sb, "maxCombatStamina", s.MaxCombatStamina, 1, true);
            WriteNumber(sb, "hungerPct", s.HungerPct, 1, true);
            WriteNumber(sb, "thirstPct", s.ThirstPct, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isBleeding", s.IsBleeding, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isInfected", s.IsInfected, 1, true);
            WriteNumber(sb, "infectionRemainingSeconds", s.InfectionRemainingSeconds, 1, true);
            WriteNumber(sb, "carryWeightKg", s.CarryWeightKg, 1, true);
            WriteNumber(sb, "maxWeightKg", s.MaxWeightKg, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "encumbranceTier", s.EncumbranceTier, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "backpackItemCount", s.BackpackItemCount, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "secureItemCount", s.SecureItemCount, 1, true);

            SimpleJsonCodec.WriteStringProperty(sb, "activeWeaponSlot", s.ActiveWeaponSlot, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "activeWeaponId", s.ActiveWeaponId, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "activeWeaponName", s.ActiveWeaponName, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "ammoInMag", s.AmmoInMag, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "ammoReserve", s.AmmoReserve, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "activeWeaponMods", s.ActiveWeaponMods, 1, true);
            WriteNumber(sb, "currentNoiseMeters", s.CurrentNoiseMeters, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isReloading", s.IsReloading, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isAiming", s.IsAiming, 1, true);

            SimpleJsonCodec.WriteIntProperty(sb, "zombiesTotal", s.ZombiesTotal, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "zombiesAlive", s.ZombiesAlive, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "zombiesActive", s.ZombiesActive, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "raidersTotal", s.RaidersTotal, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "raidersAlive", s.RaidersAlive, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "lootContainersTotal", s.LootContainersTotal, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "lootContainersOpened", s.LootContainersOpened, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "dynamicDropsCount", s.DynamicDropsCount, 1, true);

            WriteEntitiesArray(sb, "nearestEnemies", s.NearestEnemies, 1, true);
            WriteEntitiesArray(sb, "extractionZones", s.ExtractionZones, 1, true);

            SimpleJsonCodec.WriteBoolProperty(sb, "isCoopSession", s.IsCoopSession, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isNetworkListening", s.IsNetworkListening, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "isAuthorityHost", s.IsAuthorityHost, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "coopTransportMode", s.CoopTransportMode, 1, true);
            SimpleJsonCodec.WriteBoolProperty(sb, "steamInitialized", s.SteamInitialized, 1, true);
            SimpleJsonCodec.WriteStringProperty(sb, "coopLobbyStatus", BugReportSecretRedactor.Redact(s.CoopLobbyStatus, activeTokenForRedaction), 1, true);
            WriteSquadArray(sb, "squadMembers", s.SquadMembers, 1, true);

            SimpleJsonCodec.WriteIntProperty(sb, "totalLogCount", s.TotalLogCount, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "totalWarningCount", s.TotalWarningCount, 1, true);
            SimpleJsonCodec.WriteIntProperty(sb, "totalErrorCount", s.TotalErrorCount, 1, true);
            WriteLogsArray(sb, "recentLogs", s.RecentLogs, activeTokenForRedaction, 1, false);

            sb.Append("}\n");
            return sb.ToString();
        }

        public static bool TryExtractIssueResponse(string json, out int issueNumber, out string htmlUrl)
        {
            issueNumber = 0;
            htmlUrl = string.Empty;
            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> obj, out _))
            {
                return false;
            }

            SimpleJsonCodec.TryGetInt(obj, "number", out issueNumber);
            SimpleJsonCodec.TryGetString(obj, "html_url", out htmlUrl);
            return issueNumber > 0 || !string.IsNullOrWhiteSpace(htmlUrl);
        }

        public static bool TryExtractGitRefSha(string json, out string sha)
        {
            sha = string.Empty;
            if (!SimpleJsonCodec.TryParseObject(json, out Dictionary<string, object> root, out _))
            {
                return false;
            }

            if (SimpleJsonCodec.TryGetObject(root, "object", out Dictionary<string, object> obj) &&
                SimpleJsonCodec.TryGetString(obj, "sha", out string parsed) &&
                !string.IsNullOrWhiteSpace(parsed))
            {
                sha = parsed.Trim();
                return true;
            }

            return false;
        }

        public static string GetCategoryDisplayName(BugReportCategory category)
        {
            switch (category)
            {
                case BugReportCategory.Gameplay: return "Gameplay";
                case BugReportCategory.Ui: return "UI / HUD";
                case BugReportCategory.Graphics: return "Grafik / Map";
                case BugReportCategory.Audio: return "Audio";
                case BugReportCategory.Coop: return "Co-op / Netzwerk";
                case BugReportCategory.Performance: return "Performance";
                default: return "Sonstiges";
            }
        }

        public static string GetCategorySlug(BugReportCategory category)
        {
            switch (category)
            {
                case BugReportCategory.Gameplay: return "gameplay";
                case BugReportCategory.Ui: return "ui";
                case BugReportCategory.Graphics: return "graphics";
                case BugReportCategory.Audio: return "audio";
                case BugReportCategory.Coop: return "coop";
                case BugReportCategory.Performance: return "performance";
                default: return "other";
            }
        }

        public static string GetSeverityDisplayName(BugReportSeverity severity)
        {
            switch (severity)
            {
                case BugReportSeverity.Low: return "Niedrig";
                case BugReportSeverity.Medium: return "Mittel";
                case BugReportSeverity.High: return "Hoch";
                case BugReportSeverity.Blocker: return "Blocker";
                default: return "Mittel";
            }
        }

        public static string GetSeveritySlug(BugReportSeverity severity)
        {
            switch (severity)
            {
                case BugReportSeverity.Low: return "low";
                case BugReportSeverity.Medium: return "medium";
                case BugReportSeverity.High: return "high";
                case BugReportSeverity.Blocker: return "blocker";
                default: return "medium";
            }
        }

        private static string EscapeRepoPathSegments(string repoPath)
        {
            if (string.IsNullOrEmpty(repoPath))
            {
                return string.Empty;
            }

            string[] parts = repoPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = Uri.EscapeDataString(parts[i]);
            }

            return string.Join("/", parts);
        }

        private static string SanitizeSlug(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = char.ToLowerInvariant(raw[i]);
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_')
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }

        private static string EscapeMarkdownCell(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "—";
            }

            return text.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }

        private static void WriteNumber(StringBuilder sb, string key, double value, int indent, bool trailingComma)
        {
            double safe = double.IsNaN(value) || double.IsInfinity(value) ? 0.0 : value;
            SimpleJsonCodec.WriteIndent(sb, indent);
            sb.Append('"');
            SimpleJsonCodec.AppendEscaped(sb, key);
            sb.Append("\": ");
            sb.Append(Math.Round(safe, 3).ToString("0.###", CultureInfo.InvariantCulture));
            if (trailingComma) sb.Append(',');
            sb.Append('\n');
        }

        private static void WriteVector3Property(StringBuilder sb, string key, SimVector3 vec, int indent, bool trailingComma)
        {
            SimpleJsonCodec.WriteIndent(sb, indent);
            sb.Append('"');
            SimpleJsonCodec.AppendEscaped(sb, key);
            sb.Append("\": { \"x\": ");
            sb.Append(Math.Round(vec.X, 3).ToString("0.###", CultureInfo.InvariantCulture));
            sb.Append(", \"y\": ");
            sb.Append(Math.Round(vec.Y, 3).ToString("0.###", CultureInfo.InvariantCulture));
            sb.Append(", \"z\": ");
            sb.Append(Math.Round(vec.Z, 3).ToString("0.###", CultureInfo.InvariantCulture));
            sb.Append(" }");
            if (trailingComma) sb.Append(',');
            sb.Append('\n');
        }

        private static void WriteEntitiesArray(StringBuilder sb, string key, List<SnapshotEntitySummary> list, int indent, bool trailingComma)
        {
            SimpleJsonCodec.WriteIndent(sb, indent);
            sb.Append('"');
            SimpleJsonCodec.AppendEscaped(sb, key);
            sb.Append("\": [");
            if (list != null && list.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < list.Count; i++)
                {
                    SnapshotEntitySummary e = list[i];
                    SimpleJsonCodec.WriteIndent(sb, indent + 1);
                    sb.Append("{\n");
                    SimpleJsonCodec.WriteStringProperty(sb, "name", e.Name, indent + 2, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "kind", e.Kind, indent + 2, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "state", e.State, indent + 2, true);
                    WriteNumber(sb, "distanceMeters", e.DistanceMeters, indent + 2, true);
                    WriteNumber(sb, "hp", e.Hp, indent + 2, true);
                    WriteNumber(sb, "maxHp", e.MaxHp, indent + 2, true);
                    WriteVector3Property(sb, "position", e.Position, indent + 2, true);
                    SimpleJsonCodec.WriteBoolProperty(sb, "isActive", e.IsActive, indent + 2, false);
                    SimpleJsonCodec.WriteIndent(sb, indent + 1);
                    sb.Append(i < list.Count - 1 ? "},\n" : "}\n");
                }
                SimpleJsonCodec.WriteIndent(sb, indent);
            }
            sb.Append(']');
            if (trailingComma) sb.Append(',');
            sb.Append('\n');
        }

        private static void WriteSquadArray(StringBuilder sb, string key, List<SnapshotSquadMemberSummary> list, int indent, bool trailingComma)
        {
            SimpleJsonCodec.WriteIndent(sb, indent);
            sb.Append('"');
            SimpleJsonCodec.AppendEscaped(sb, key);
            sb.Append("\": [");
            if (list != null && list.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < list.Count; i++)
                {
                    SnapshotSquadMemberSummary m = list[i];
                    SimpleJsonCodec.WriteIndent(sb, indent + 1);
                    sb.Append("{\n");
                    SimpleJsonCodec.WriteStringProperty(sb, "clientId", m.ClientId.ToString(CultureInfo.InvariantCulture), indent + 2, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "name", m.Name, indent + 2, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "lifeState", m.LifeState, indent + 2, true);
                    WriteNumber(sb, "hp", m.Hp, indent + 2, true);
                    WriteVector3Property(sb, "position", m.Position, indent + 2, true);
                    SimpleJsonCodec.WriteBoolProperty(sb, "isHost", m.IsHost, indent + 2, true);
                    SimpleJsonCodec.WriteBoolProperty(sb, "isLocal", m.IsLocal, indent + 2, false);
                    SimpleJsonCodec.WriteIndent(sb, indent + 1);
                    sb.Append(i < list.Count - 1 ? "},\n" : "}\n");
                }
                SimpleJsonCodec.WriteIndent(sb, indent);
            }
            sb.Append(']');
            if (trailingComma) sb.Append(',');
            sb.Append('\n');
        }

        private static void WriteLogsArray(StringBuilder sb, string key, List<BugLogEntry> list, string token, int indent, bool trailingComma)
        {
            SimpleJsonCodec.WriteIndent(sb, indent);
            sb.Append('"');
            SimpleJsonCodec.AppendEscaped(sb, key);
            sb.Append("\": [");
            if (list != null && list.Count > 0)
            {
                sb.Append('\n');
                for (int i = 0; i < list.Count; i++)
                {
                    BugLogEntry e = list[i];
                    SimpleJsonCodec.WriteIndent(sb, indent + 1);
                    sb.Append("{\n");
                    SimpleJsonCodec.WriteStringProperty(sb, "timestampUtc", e.TimestampUtc, indent + 2, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "level", e.Level, indent + 2, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "message", BugReportSecretRedactor.Redact(e.Message, token), indent + 2, true);
                    SimpleJsonCodec.WriteStringProperty(sb, "stackTrace", BugReportSecretRedactor.Redact(e.StackTrace, token), indent + 2, false);
                    SimpleJsonCodec.WriteIndent(sb, indent + 1);
                    sb.Append(i < list.Count - 1 ? "},\n" : "}\n");
                }
                SimpleJsonCodec.WriteIndent(sb, indent);
            }
            sb.Append(']');
            if (trailingComma) sb.Append(',');
            sb.Append('\n');
        }
    }
}
