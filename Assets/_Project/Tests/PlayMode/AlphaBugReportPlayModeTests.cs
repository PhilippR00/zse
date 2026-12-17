using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    internal sealed class MockBugReportHttpTransport : IBugReportHttpTransport
    {
        public readonly List<BugReportHttpRequest> RecordedRequests = new List<BugReportHttpRequest>();
        public Func<BugReportHttpRequest, BugReportHttpResponse> Responder;

        public IEnumerator SendAsync(BugReportHttpRequest request, Action<BugReportHttpResponse> onCompleted)
        {
            RecordedRequests.Add(new BugReportHttpRequest
            {
                Method = request.Method,
                Url = request.Url,
                BodyJson = request.BodyJson,
                AuthorizationToken = request.AuthorizationToken
            });

            yield return null;
            BugReportHttpResponse response = Responder != null
                ? Responder(request)
                : new BugReportHttpResponse { StatusCode = 200, Body = "{}" };
            onCompleted?.Invoke(response);
        }
    }

    /// <summary>
    /// Isolated UI Toolkit unit &amp; visual-capture tests for AlphaBugReportController.
    /// Separated from scene-loading tests per RuntimeUITestFixture isolation rule.
    /// </summary>
    [TestFixture]
    public sealed class AlphaBugReportUiTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string OverlayUxmlPath = "Assets/_Project/UI/Shared/AlphaBugReportOverlay.uxml";

        private string _tempDir;
        private Camera _cam;
        private GameObject _overlayGo;
        private AlphaBugReportController _ctrl;

        [TearDown]
        public void CleanupOverlayAndTemp()
        {
            if (_overlayGo != null)
            {
                UnityEngine.Object.DestroyImmediate(_overlayGo);
                _overlayGo = null;
            }

            if (_cam != null)
            {
                UnityEngine.Object.DestroyImmediate(_cam.gameObject);
                _cam = null;
            }

            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                try { Directory.Delete(_tempDir, recursive: true); } catch { }
            }
        }

        [UnityTest]
        public IEnumerator AlphaBugReportOverlay_FullWorkflow_MockGitHubUpload_AndVisualCaptures()
        {
            // Destroy any preexisting persistent singleton from an earlier test so our isolated test owns Instance.
            if (AlphaBugReportController.Instance != null)
            {
                UnityEngine.Object.DestroyImmediate(AlphaBugReportController.Instance.gameObject);
            }

            _tempDir = Path.Combine(Path.GetTempPath(), "zse_bugreport_ui_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);

            var camGo = new GameObject("BugReportUiTestCamera");
            _cam = camGo.AddComponent<Camera>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _overlayGo = new GameObject("TestAlphaBugReportOverlay");
            _overlayGo.SetActive(false);
            PanelRenderer pr = _overlayGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(OverlayUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            pr.sortingOrder = AlphaBugReportController.OverlaySortingOrder;
            _overlayGo.AddComponent<BugReportLogCollector>();
            _ctrl = _overlayGo.AddComponent<AlphaBugReportController>();
            _overlayGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var store = new BugReportConfigStore(
                Path.Combine(_tempDir, "settings"),
                Path.Combine(_tempDir, "archive"));

            var mockTransport = new MockBugReportHttpTransport();
            bool branchCreated = false;
            mockTransport.Responder = req =>
            {
                if (req.Method == "GET" && req.Url.EndsWith("/git/ref/heads/alpha-bug-reports", StringComparison.Ordinal))
                {
                    return branchCreated
                        ? new BugReportHttpResponse { StatusCode = 200, Body = "{\"ref\":\"refs/heads/alpha-bug-reports\",\"object\":{\"sha\":\"deadbeef\"}}" }
                        : new BugReportHttpResponse { StatusCode = 404, Body = "{\"message\":\"Not Found\"}" };
                }

                if (req.Method == "GET" && req.Url.EndsWith("/git/ref/heads/main", StringComparison.Ordinal))
                {
                    return new BugReportHttpResponse { StatusCode = 200, Body = "{\"ref\":\"refs/heads/main\",\"object\":{\"sha\":\"90e55ef1234567890\"}}" };
                }

                if (req.Method == "POST" && req.Url.EndsWith("/git/refs", StringComparison.Ordinal))
                {
                    branchCreated = true;
                    return new BugReportHttpResponse { StatusCode = 201, Body = "{\"ref\":\"refs/heads/alpha-bug-reports\"}" };
                }

                if (req.Method == "PUT" && req.Url.Contains("/contents/tickets/"))
                {
                    return new BugReportHttpResponse { StatusCode = 201, Body = "{\"content\":{\"path\":\"tickets/ok\"}}" };
                }

                if (req.Method == "POST" && req.Url.EndsWith("/issues", StringComparison.Ordinal))
                {
                    return new BugReportHttpResponse
                    {
                        StatusCode = 201,
                        Body = "{\"number\":99,\"html_url\":\"https://github.com/PhilippR00/zse/issues/99\"}"
                    };
                }

                return new BugReportHttpResponse { StatusCode = 500, Body = "unexpected request: " + req.Method + " " + req.Url };
            };

            var testCfg = BugReportConfig.CreateDefault();
            testCfg.PersonalAccessToken = "ghp_TestSecretToken1234567890";
            testCfg.ReporterName = "Philipp";
            _ctrl.ConfigureServicesForTest(store, mockTransport, testCfg);
            simulate.FrameUpdate();

            // 1. Capture default persistent trigger pill on dark and light backgrounds
            Assert.That(_ctrl.IsModalOpen, Is.False);
            yield return CaptureState("bug-trigger-pill", darkAndLight: true, null, "bug-trigger-pill");

            // 2. Open modal with synthetic Raid screenshot + snapshot and capture
            GameSnapshotModel raidSnap = BuildSampleRaidSnapshot();
            Texture2D fakeShot = BuildSyntheticPreviewTexture(640, 360);
            byte[] fakeJpg = fakeShot.EncodeToJPG(80);

            yield return CaptureState("bug-modal-raid", darkAndLight: false, () =>
            {
                _ctrl.OpenWithSyntheticCaptureForTest(raidSnap, BuildSyntheticPreviewTexture(640, 360), fakeJpg);
                _ctrl.SetDraftTextForTest("Kollision an der Apotheken-Eingangstür", "Beim Rückwärtslaufen gegen die Tür der Linden-Apotheke bleibt der Charakter kurz hängen.");
            }, "bug-modal-card", "bug-title-input", "bug-desc-input", "bug-screenshot-frame", "bug-submit-btn", "bug-save-local-btn");

            UnityEngine.Object.DestroyImmediate(fakeShot);

            // Verify category & severity chip switching via simulated clicks
            ClickElement(_ctrl.Root.Q<Button>("bug-cat-graphics"));
            simulate.FrameUpdate();
            Assert.That(_ctrl.SelectedCategory, Is.EqualTo(BugReportCategory.Graphics));
            Assert.That(_ctrl.Root.Q<Button>("bug-cat-graphics").ClassListContains("bug-chip-btn-active"), Is.True);

            ClickElement(_ctrl.Root.Q<Button>("bug-sev-high"));
            simulate.FrameUpdate();
            Assert.That(_ctrl.SelectedSeverity, Is.EqualTo(BugReportSeverity.High));
            Assert.That(_ctrl.Root.Q<Button>("bug-sev-high").ClassListContains("bug-chip-btn-active"), Is.True);

            // 3. Toggle GitHub Setup Drawer open, verify layout, capture, and test config save
            yield return CaptureState("bug-modal-setup-drawer", darkAndLight: false, () =>
            {
                _ctrl.SetSetupDrawerOpen(true);
            }, "bug-setup-drawer", "bug-cfg-owner", "bug-cfg-repo", "bug-cfg-branch", "bug-cfg-token", "bug-cfg-save-btn");

            ClickElement(_ctrl.Root.Q<Button>("bug-cfg-save-btn"));
            simulate.FrameUpdate();
            Assert.That(File.Exists(store.ConfigFilePath), Is.True, "Config should be persisted atomically outside Git.");

            // Close setup drawer before submitting
            _ctrl.SetSetupDrawerOpen(false);
            simulate.FrameUpdate();

            // 4. Submit report via mocked GitHub REST API and verify full Cycling-Projekt sequence
            BugReportSubmissionResult completedResult = null;
            _ctrl.SubmissionCompleted += res => completedResult = res;

            ClickElement(_ctrl.Root.Q<Button>("bug-submit-btn"));
            for (int i = 0; i < 40 && completedResult == null; i++)
            {
                simulate.FrameUpdate();
                yield return null;
            }

            Assert.That(completedResult, Is.Not.Null, "Submission did not complete.");
            Assert.That(completedResult.Succeeded, Is.True, completedResult.StatusMessageDe);
            Assert.That(completedResult.IssueNumber, Is.EqualTo(99));
            Assert.That(completedResult.IssueHtmlUrl, Is.EqualTo("https://github.com/PhilippR00/zse/issues/99"));

            // Verify exact 6 REST calls: GET branch (404) -> GET main -> POST refs -> PUT screenshot.jpg -> PUT snapshot.json -> POST issues
            Assert.That(mockTransport.RecordedRequests.Count, Is.EqualTo(6));
            Assert.That(mockTransport.RecordedRequests[0].Method, Is.EqualTo("GET"));
            Assert.That(mockTransport.RecordedRequests[1].Method, Is.EqualTo("GET"));
            Assert.That(mockTransport.RecordedRequests[2].Method, Is.EqualTo("POST"));
            Assert.That(mockTransport.RecordedRequests[3].Method, Is.EqualTo("PUT"));
            Assert.That(mockTransport.RecordedRequests[3].Url, Does.EndWith("/contents/tickets/zse-20261217-123000-ab12/screenshot.jpg"));
            Assert.That(mockTransport.RecordedRequests[4].Method, Is.EqualTo("PUT"));
            Assert.That(mockTransport.RecordedRequests[4].Url, Does.EndWith("/contents/tickets/zse-20261217-123000-ab12/snapshot.json"));
            Assert.That(mockTransport.RecordedRequests[5].Method, Is.EqualTo("POST"));
            Assert.That(mockTransport.RecordedRequests[5].Url, Does.EndWith("/repos/PhilippR00/zse/issues"));

            string issuePayload = mockTransport.RecordedRequests[5].BodyJson;
            Assert.That(issuePayload, Does.Contain("https://github.com/PhilippR00/zse/blob/alpha-bug-reports/tickets/zse-20261217-123000-ab12/screenshot.jpg?raw=true"));
            Assert.That(issuePayload, Does.Contain("tickets/zse-20261217-123000-ab12/screenshot.jpg"));
            Assert.That(issuePayload, Does.Contain("tickets/zse-20261217-123000-ab12/snapshot.json"));
            Assert.That(issuePayload, Does.Not.Contain("ghp_TestSecretToken1234567890"), "PAT must NEVER appear in issue body!");

            // Capture post-submit success state (Issue #99 + ISSUE ÖFFNEN button visible)
            yield return CaptureState("bug-modal-success", darkAndLight: false, null, "bug-status-label", "bug-open-issue-btn");

            // 5. Verify local save button writes offline archive bundle cleanly
            ClickElement(_ctrl.Root.Q<Button>("bug-save-local-btn"));
            simulate.FrameUpdate();
            string expectedArchiveDir = Path.Combine(store.ArchiveRootDirectoryPath, raidSnap.TicketId);
            Assert.That(File.Exists(Path.Combine(expectedArchiveDir, "screenshot.jpg")), Is.True);
            Assert.That(File.Exists(Path.Combine(expectedArchiveDir, "snapshot.json")), Is.True);
            Assert.That(File.Exists(Path.Combine(expectedArchiveDir, "report.md")), Is.True);

            // 6. Close modal and confirm trigger pill returns
            ClickElement(_ctrl.Root.Q<Button>("bug-close-btn"));
            simulate.FrameUpdate();
            Assert.That(_ctrl.IsModalOpen, Is.False);
            Assert.That(_ctrl.Root.Q<Button>("bug-trigger-pill").ClassListContains("hidden"), Is.False);
        }

        private IEnumerator CaptureState(string stateName, bool darkAndLight, Action setup, params string[] sizedElements)
        {
            var backgrounds = darkAndLight
                ? new[] { ("dark", new Color(0.06f, 0.08f, 0.11f)), ("light", new Color(0.88f, 0.90f, 0.92f)) }
                : new[] { ("dark", new Color(0.06f, 0.08f, 0.11f)) };

            foreach (var (bgName, bgColor) in backgrounds)
            {
                _cam.backgroundColor = bgColor;
                setup?.Invoke();
                for (int f = 0; f < 5; f++)
                {
                    simulate.FrameUpdate();
                }

                yield return new WaitForEndOfFrame();

                string log = $"[UI check] {stateName}-{bgName}:";
                foreach (string name in sizedElements)
                {
                    VisualElement el = rootVisualElement.Q(name);
                    Assert.That(el, Is.Not.Null, $"Missing UI element '{name}' in state '{stateName}'");
                    Assert.That(el.layout.width > 0f && el.layout.height > 0f,
                        $"Element '{name}' has invalid size {el.layout.width}x{el.layout.height} in state '{stateName}'");
                    log += $" {name}={el.layout.width:0}x{el.layout.height:0}";
                }

                Debug.Log(log);

                if (!Application.isBatchMode)
                {
                    Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
                    if (shot != null)
                    {
                        Directory.CreateDirectory("Temp/UIStates");
                        File.WriteAllBytes($"Temp/UIStates/{stateName}-{bgName}.png", shot.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(shot);
                    }
                }
            }
        }

        private void ClickElement(VisualElement element)
        {
            Assert.That(element, Is.Not.Null);
            simulate.Click(element);
        }

        private static GameSnapshotModel BuildSampleRaidSnapshot()
        {
            var snap = new GameSnapshotModel
            {
                TicketId = "zse-20261217-123000-ab12",
                CapturedAtUtc = "2026-12-17T12:30:00Z",
                AppVersion = Application.version,
                UnityVersion = Application.unityVersion,
                Platform = Application.platform.ToString(),
                ScreenWidth = 1920,
                ScreenHeight = 1080,
                DisplayMode = "FullScreenWindow",
                CurrentFps = 114.2f,
                SceneName = "Map01_Lindenstrasse",
                GameLoopPhase = "InRaid",
                ActiveScreen = "Raid",
                ProfileName = "Drakton",
                Credits = 2950,
                IsInRaid = true,
                HasPlayerTransform = true,
                PlayerPosition = new SimVector3(24.6f, 1.08f, -18.4f),
                Hp = 78f,
                MaxHp = 100f,
                MoveStamina = 64f,
                MaxMoveStamina = 100f,
                CombatStamina = 90f,
                MaxCombatStamina = 100f,
                ActiveWeaponSlot = "Firearm",
                ActiveWeaponId = "gun_carbine_556",
                ActiveWeaponName = "5.56 Karabiner",
                AmmoInMag = 24,
                AmmoReserve = 60,
                ZombiesAlive = 14,
                ZombiesActive = 6,
                ZombiesTotal = 20,
                RaidersAlive = 2,
                RaidersTotal = 3,
                TotalLogCount = 38,
                TotalWarningCount = 1,
                TotalErrorCount = 0
            };
            snap.RecentLogs.Add(new BugLogEntry
            {
                TimestampUtc = "12:29:59.104",
                Level = "Warning",
                Message = "Doorway navmesh seam check triggered near Linden-Apotheke",
                StackTrace = "RaidGameCoordinator.Update()"
            });
            return snap;
        }

        private static Texture2D BuildSyntheticPreviewTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGB24, mipChain: false);
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = y / (float)height;
                for (int x = 0; x < width; x++)
                {
                    float nx = x / (float)width;
                    byte r = (byte)(36 + Mathf.RoundToInt(42 * ny));
                    byte g = (byte)(44 + Mathf.RoundToInt(38 * ny));
                    byte b = (byte)(52 + Mathf.RoundToInt(30 * (1f - nx)));
                    // Draw a warm autumn horizon & amber crosshair block so the preview reads clearly
                    if (Mathf.Abs(ny - 0.52f) < 0.02f) { r = 186; g = 148; b = 88; }
                    if (Mathf.Abs(nx - 0.5f) < 0.015f && Mathf.Abs(ny - 0.5f) < 0.03f) { r = 217; g = 164; b = 38; }
                    pixels[(y * width) + x] = new Color32(r, g, b, 255);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return tex;
        }
    }

    /// <summary>
    /// Separate scene-loading integration test verifying persistent Resources prefab auto-bootstrap
    /// and live GameSnapshotCollector capture inside Hub_Bunker.unity.
    /// </summary>
    [TestFixture]
    public sealed class AlphaBugReportSceneIntegrationTests
    {
        [UnityTest]
        public IEnumerator HubBunker_AutoBootstrapsPersistentBugReporter_AndCapturesLiveSnapshotAndLogs()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone)
            {
                yield return null;
            }

            yield return null;
            yield return null;

            AlphaBugReportController reporter = AlphaBugReportController.Instance;
            Assert.That(reporter, Is.Not.Null, "AlphaBugReportController should auto-bootstrap via ZseGameApp in Hub_Bunker.");
            Assert.That(reporter.Root, Is.Not.Null, "AlphaBugReportOverlay UI tree should be loaded.");
            Assert.That(reporter.Root.Q<Button>("bug-trigger-pill"), Is.Not.Null);

            string marker = "[AlphaBugReportTestMarker_" + Guid.NewGuid().ToString("N").Substring(0, 8) + "]";
            Debug.Log(marker);
            yield return null;

            GameSnapshotModel snap = GameSnapshotCollector.CaptureLiveSnapshot("zse-live-hub-test", reporter.LogCollector, 60f);
            Assert.That(snap.SceneName, Is.EqualTo("Hub_Bunker"));
            Assert.That(snap.IsInRaid, Is.False);
            Assert.That(snap.RecentLogs.Exists(e => e.Message != null && e.Message.Contains(marker)), Is.True,
                "BugReportLogCollector should capture live Unity Debug.Log messages.");
        }
    }
}
