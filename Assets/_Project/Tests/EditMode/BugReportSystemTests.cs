using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.EditMode
{
    [TestFixture]
    public sealed class BugReportSystemTests
    {
        [Test]
        public void Config_SerializeAndDeserialize_RoundTripsAndNormalizesCleanly()
        {
            var cfg = new BugReportConfig
            {
                GitHubOwner = " PhilippR00 ",
                GitHubRepo = " zse ",
                ArtifactsOwner = "PhilippR00",
                ArtifactsRepo = "zse-feedback",
                ArtifactsBranch = " alpha-bug-reports ",
                PersonalAccessToken = " ghp_1234567890abcdef ",
                ReporterName = " Philipp ",
                IncludeScreenshot = true,
                IncludeSnapshot = true,
                IncludeLogs = false,
                JpegQuality = 999,
                MaxScreenshotWidth = 300
            };

            string json = BugReportConfigSerializer.Serialize(cfg);
            Assert.That(BugReportConfigSerializer.TryDeserialize(json, out BugReportConfig loaded, out string error), Is.True, error);
            Assert.That(loaded.GitHubOwner, Is.EqualTo("PhilippR00"));
            Assert.That(loaded.GitHubRepo, Is.EqualTo("zse"));
            Assert.That(loaded.EffectiveArtifactsOwner, Is.EqualTo("PhilippR00"));
            Assert.That(loaded.EffectiveArtifactsRepo, Is.EqualTo("zse-feedback"));
            Assert.That(loaded.EffectiveArtifactsBranch, Is.EqualTo("alpha-bug-reports"));
            Assert.That(loaded.PersonalAccessToken, Is.EqualTo("ghp_1234567890abcdef"));
            Assert.That(loaded.ReporterName, Is.EqualTo("Philipp"));
            Assert.That(loaded.IncludeLogs, Is.False);
            Assert.That(loaded.JpegQuality, Is.EqualTo(95));
            Assert.That(loaded.MaxScreenshotWidth, Is.EqualTo(640));
            Assert.That(BugReportConfigSerializer.MaskToken(loaded.PersonalAccessToken), Is.EqualTo("ghp_...cdef"));
            Assert.That(BugReportConfigSerializer.MaskToken(""), Is.EqualTo("(nicht gesetzt)"));
        }

        [Test]
        public void LogRingBuffer_WrapsCorrectly_CountsLevels_AndRedactsTokens()
        {
            var ring = new BugLogRingBuffer(capacity: 12);
            var t0 = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

            for (int i = 0; i < 15; i++)
            {
                string level = i == 13 ? "Error" : (i == 12 ? "Warning" : "Log");
                string msg = i == 13
                    ? "Auth failed with ghp_SecretTokenValue9999 and github_pat_11AAbbCCddEEff"
                    : "Message #" + i;
                ring.Add(t0.AddSeconds(i), level, msg, "StackFrameA()\nStackFrameB()");
            }

            ring.GetCounts(out int buffered, out int totalLogs, out int totalWarnings, out int totalErrors);
            Assert.That(buffered, Is.EqualTo(12));
            Assert.That(totalLogs, Is.EqualTo(15));
            Assert.That(totalWarnings, Is.EqualTo(1));
            Assert.That(totalErrors, Is.EqualTo(1));

            List<BugLogEntry> entries = ring.SnapshotEntries(12);
            Assert.That(entries.Count, Is.EqualTo(12));
            Assert.That(entries[0].Message, Is.EqualTo("Message #3"));
            Assert.That(entries[0].StackTrace, Is.Empty, "Plain Log entries should not store heavy stack traces.");

            BugLogEntry errorEntry = entries[10]; // index 13 - 3 = 10
            Assert.That(errorEntry.Level, Is.EqualTo("Error"));
            Assert.That(errorEntry.Message, Does.Not.Contain("ghp_SecretTokenValue9999"));
            Assert.That(errorEntry.Message, Does.Not.Contain("github_pat_11AAbbCCddEEff"));
            Assert.That(errorEntry.Message, Does.Contain("[REDACTED_TOKEN]"));
            Assert.That(errorEntry.StackTrace, Does.Contain("StackFrameA"));
        }

        [Test]
        public void PayloadBuilder_BuildsExactCyclingProjectGitHubUrlsAndMarkdown()
        {
            string ticketId = BugReportPayloadBuilder.GenerateTicketId(new DateTime(2026, 12, 17, 14, 5, 9, DateTimeKind.Utc), "Ab12_Xy");
            Assert.That(ticketId, Is.EqualTo("zse-20261217-140509-ab12_xy"));

            string shotPath = BugReportPayloadBuilder.BuildScreenshotRepoPath(ticketId);
            string snapPath = BugReportPayloadBuilder.BuildSnapshotRepoPath(ticketId);
            Assert.That(shotPath, Is.EqualTo("tickets/zse-20261217-140509-ab12_xy/screenshot.jpg"));
            Assert.That(snapPath, Is.EqualTo("tickets/zse-20261217-140509-ab12_xy/snapshot.json"));

            string rawUrl = BugReportPayloadBuilder.BuildRawGitHubBlobUrl("PhilippR00", "zse", "alpha-bug-reports", shotPath);
            Assert.That(rawUrl, Is.EqualTo("https://github.com/PhilippR00/zse/blob/alpha-bug-reports/tickets/zse-20261217-140509-ab12_xy/screenshot.jpg?raw=true"));

            string contentsUrl = BugReportPayloadBuilder.BuildContentsApiUrl("PhilippR00", "zse", shotPath);
            Assert.That(contentsUrl, Is.EqualTo("https://api.github.com/repos/PhilippR00/zse/contents/tickets/zse-20261217-140509-ab12_xy/screenshot.jpg"));

            string issuesUrl = BugReportPayloadBuilder.BuildIssuesApiUrl("PhilippR00", "zse");
            Assert.That(issuesUrl, Is.EqualTo("https://api.github.com/repos/PhilippR00/zse/issues"));

            var snapshot = new GameSnapshotModel
            {
                TicketId = ticketId,
                CapturedAtUtc = "2026-12-17T14:05:09Z",
                AppVersion = "0.3.0",
                UnityVersion = "6000.7.0f1",
                Platform = "WindowsPlayer",
                ScreenWidth = 1920,
                ScreenHeight = 1080,
                DisplayMode = "Fullscreen",
                CurrentFps = 118.4f,
                SceneName = "Map01_Lindenstrasse",
                GameLoopPhase = "InRaid",
                ActiveScreen = "Raid",
                ProfileName = "Drakton",
                Credits = 1250,
                IsInRaid = true,
                HasPlayerTransform = true,
                PlayerPosition = new SimVector3(12.5f, 1.05f, -44.2f),
                Hp = 78f,
                MaxHp = 100f,
                ActiveWeaponName = "5.56 Karabiner",
                AmmoInMag = 24,
                AmmoReserve = 60,
                ZombiesAlive = 14,
                ZombiesTotal = 20,
                RaidersAlive = 2,
                RaidersTotal = 3,
                IsCoopSession = true,
                IsNetworkListening = true,
                IsAuthorityHost = true,
                CoopTransportMode = "SteamP2P",
                TotalLogCount = 4,
                TotalWarningCount = 1,
                TotalErrorCount = 1
            };
            snapshot.NearestEnemies.Add(new SnapshotEntitySummary
            {
                Name = "Zombie_Runner_04",
                Kind = "Runner",
                State = "Chasing",
                DistanceMeters = 8.4f,
                Hp = 55f,
                MaxHp = 80f,
                Position = new SimVector3(16f, 1f, -37f),
                IsActive = true
            });
            snapshot.RecentLogs.Add(new BugLogEntry
            {
                TimestampUtc = "14:05:08.112",
                Level = "Error",
                Message = "Door collider stuck near pharmacy",
                StackTrace = "RaidGameCoordinator.Update()"
            });

            var draft = new BugReportDraft
            {
                Title = "Apotheken-Tür klemmt im Raid",
                Description = "Ich bleibe im Türrahmen stecken. Token test: my_super_secret_pat_123",
                Category = BugReportCategory.Gameplay,
                Severity = BugReportSeverity.High,
                ReporterName = "Philipp"
            };

            var artifacts = new BugReportArtifactLinks
            {
                ArtifactsOwner = "PhilippR00",
                ArtifactsRepo = "zse",
                ArtifactsBranch = "alpha-bug-reports",
                ScreenshotRepoPath = shotPath,
                ScreenshotRawUrl = rawUrl,
                SnapshotRepoPath = snapPath,
                SnapshotRawUrl = BugReportPayloadBuilder.BuildRawGitHubBlobUrl("PhilippR00", "zse", "alpha-bug-reports", snapPath)
            };

            string title = BugReportPayloadBuilder.BuildIssueTitle(draft, snapshot);
            Assert.That(title, Is.EqualTo("[Alpha][Gameplay] Apotheken-Tür klemmt im Raid (Map01_Lindenstrasse)"));

            string body = BugReportPayloadBuilder.BuildIssueMarkdownBody(draft, snapshot, artifacts, "my_super_secret_pat_123");
            Assert.That(body, Does.Contain("![Screenshot](" + rawUrl + ")"));
            Assert.That(body, Does.Contain("`" + shotPath + "`"));
            Assert.That(body, Does.Contain("`" + snapPath + "`"));
            Assert.That(body, Does.Contain("5.56 Karabiner"));
            Assert.That(body, Does.Contain("Zombie_Runner_04"));
            Assert.That(body, Does.Contain("Door collider stuck near pharmacy"));
            Assert.That(body, Does.Not.Contain("my_super_secret_pat_123"));
            Assert.That(body, Does.Contain("[REDACTED_TOKEN]"));

            string snapJson = BugReportPayloadBuilder.SerializeSnapshotJson(snapshot, "my_super_secret_pat_123");
            Assert.That(snapJson, Does.Contain("\"ticketId\": \"" + ticketId + "\""));
            Assert.That(snapJson, Does.Contain("\"sceneName\": \"Map01_Lindenstrasse\""));
            Assert.That(snapJson, Does.Contain("\"nearestEnemies\": ["));

            string putJson = BugReportPayloadBuilder.BuildContentsPutBodyJson("chore: upload shot", "YWJj", "alpha-bug-reports");
            Assert.That(putJson, Does.Contain("\"content\": \"YWJj\""));
            Assert.That(putJson, Does.Contain("\"branch\": \"alpha-bug-reports\""));

            string issueJson = BugReportPayloadBuilder.BuildIssuePostBodyJson(title, body, BugReportPayloadBuilder.BuildIssueLabels(draft.Category, draft.Severity));
            Assert.That(issueJson, Does.Contain("\"labels\": [\"bug\", \"alpha-report\", \"area:gameplay\", \"severity:high\"]"));
        }

        [Test]
        public void ResponseExtractors_ParseGitHubIssueAndGitRefJson()
        {
            string issueResp = "{\"id\": 123, \"number\": 42, \"html_url\": \"https://github.com/PhilippR00/zse/issues/42\"}";
            Assert.That(BugReportPayloadBuilder.TryExtractIssueResponse(issueResp, out int num, out string url), Is.True);
            Assert.That(num, Is.EqualTo(42));
            Assert.That(url, Is.EqualTo("https://github.com/PhilippR00/zse/issues/42"));

            string refResp = "{\"ref\": \"refs/heads/main\", \"object\": {\"sha\": \"90e55ef1234567890abcdef\", \"type\": \"commit\"}}";
            Assert.That(BugReportPayloadBuilder.TryExtractGitRefSha(refResp, out string sha), Is.True);
            Assert.That(sha, Is.EqualTo("90e55ef1234567890abcdef"));
        }
    }
}
