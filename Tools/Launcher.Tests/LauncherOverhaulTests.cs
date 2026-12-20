using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSE.Launcher.Core;

namespace ZSE.Launcher.Tests
{
    [TestFixture]
    public sealed class LauncherOverhaulTests
    {
        private string _tempRoot = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "ZSE_LauncherOverhaulTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempRoot) && Directory.Exists(_tempRoot))
            {
                try { Directory.Delete(_tempRoot, recursive: true); } catch (IOException) { }
            }
        }

        [Test]
        public void VersionHelpers_DoNotUseLegacy010Fallback()
        {
            Assert.That(LauncherVersionHelper.FallbackVersion, Is.EqualTo("0.0.0"));
            Assert.That(LauncherVersionHelper.ResolveAssemblyVersion(null), Is.EqualTo("0.0.0"));
            Assert.That(LauncherVersionHelper.NormalizeOrFallback(null), Is.EqualTo("0.0.0"));
            Assert.That(LauncherVersionHelper.NormalizeOrFallback("   "), Is.EqualTo("0.0.0"));
            Assert.That(LauncherVersionHelper.NormalizeOrFallback("v0.5.3"), Is.EqualTo("0.5.3"));
            Assert.That(new ReleaseManifest().Version, Is.EqualTo("0.0.0"));
            Assert.That(new UninstallRegistration().DisplayVersion, Is.EqualTo("0.0.0"));
        }

        [Test]
        public async Task AtomicGameUpdater_LegacySwap_BlockedWhenGameProcessRunning()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_RunningLegacy");
            (string zip052, ReleaseManifest man052) = CreateMockZipRelease("0.5.2", "V052_PAYLOAD");
            (string zip053, ReleaseManifest man053) = CreateMockZipRelease("0.5.3", "V053_PAYLOAD");

            using var mockServer = new MinimalMockServer();
            mockServer.SetZipRelease(man052, zip052);

            var config = new LauncherConfig { ReleaseApiBaseUrl = mockServer.BaseUrl, InstallDirectory = installRoot };
            using var client = new GitHubReleaseClient(config);

            // Install 0.5.2 cleanly first
            var installerUpdater = new AtomicGameUpdater(installRoot, client, processChecker: new FakeProcessChecker(gameRunning: false));
            UpdateOutcome initial = await installerUpdater.EnsureUpToDateAsync();
            Assert.That(initial.Status, Is.EqualTo(UpdateOutcomeStatus.Installed));

            // Attempt update to 0.5.3 while zse.exe is reported running -> must abort before swap!
            mockServer.SetZipRelease(man053, zip053);
            var blockingUpdater = new AtomicGameUpdater(installRoot, client, processChecker: new FakeProcessChecker(gameRunning: true));
            UpdateOutcome blocked = await blockingUpdater.EnsureUpToDateAsync();

            Assert.That(blocked.Status, Is.EqualTo(UpdateOutcomeStatus.Failed));
            Assert.That(blocked.BlockedByRunningProcess, Is.True);
            Assert.That(blocked.Message, Does.Contain("zse.exe"));
            Assert.That(File.ReadAllText(blockingUpdater.GetInstalledExecutablePath()), Is.EqualTo("V052_PAYLOAD"));
            Assert.That(new InstalledStateStore(installRoot).Load()?.Version, Is.EqualTo("0.5.2"));
        }

        [Test]
        public async Task AtomicGameUpdater_DeltaSwap_BlockedWhenGameProcessRunning()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_RunningDelta");
            string gameDir = Path.Combine(installRoot, AtomicGameUpdater.GameSubFolderName);
            Directory.CreateDirectory(gameDir);
            string exePath = Path.Combine(gameDir, "zse.exe");
            File.WriteAllText(exePath, "DELTA_V052");
            new InstalledStateStore(installRoot).Save(new InstalledGameState
            {
                Version = "0.5.2",
                ExecutableRelativePath = "zse.exe"
            });

            string srcDir = Path.Combine(_tempRoot, "delta_src");
            string outDir = Path.Combine(_tempRoot, "delta_out");
            Directory.CreateDirectory(srcDir);
            File.WriteAllText(Path.Combine(srcDir, "zse.exe"), "DELTA_V053");

            DeltaPackResult packResult = DeltaPacker.Pack(new DeltaPackOptions
            {
                InputDirectory = srcDir,
                OutputDirectory = outDir,
                Version = "0.5.3",
                DownloadBaseUrl = "http://127.0.0.1/assets",
                ReleaseTag = "v0.5.3"
            });

            var manifest = new ReleaseManifest
            {
                SchemaVersion = ReleaseManifest.CurrentSchemaVersion,
                Version = "0.5.3",
                PublishedAtUtc = DateTime.UtcNow.ToString("O"),
                ExecutableRelativePath = "zse.exe",
                Delta = new DeltaManifestInfo
                {
                    IndexFileName = packResult.IndexFileName,
                    IndexDownloadUrl = "http://127.0.0.1/assets/" + packResult.IndexFileName,
                    IndexSizeBytes = packResult.IndexSizeBytes,
                    IndexSha256 = packResult.IndexSha256,
                    ChunkSizeBytes = DeltaChunkIndex.DefaultChunkSizeBytes
                }
            };

            var fakeFeed = new InMemoryDeltaFeedClient(manifest, packResult.IndexFilePath, packResult.PackFilePath);
            var updater = new AtomicGameUpdater(installRoot, fakeFeed, processChecker: new FakeProcessChecker(gameRunning: true));
            UpdateOutcome outcome = await updater.EnsureUpToDateAsync();

            Assert.That(outcome.Status, Is.EqualTo(UpdateOutcomeStatus.Failed));
            Assert.That(outcome.BlockedByRunningProcess, Is.True);
            Assert.That(outcome.UsedDeltaUpdate, Is.True);
            Assert.That(File.ReadAllText(exePath), Is.EqualTo("DELTA_V052"));
            Assert.That(new InstalledStateStore(installRoot).Load()?.Version, Is.EqualTo("0.5.2"));
        }

        [Test]
        public void WindowsInstallerService_InstallOptions_RespectsShortcutCheckboxesAndUninstallGuard()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_Options");
            string srcExe = Path.Combine(_tempRoot, "ZSE_Setup.exe");
            File.WriteAllText(srcExe, "EXE");
            string desktopDir = Path.Combine(_tempRoot, "Desktop");
            string startMenuDir = Path.Combine(_tempRoot, "StartMenu");

            var shortcuts = new FakeShortcutCreator();
            var registry = new FakeRegistryWriter();
            var installer = new WindowsInstallerService(shortcuts, registry, desktopDir, startMenuDir, new FakeProcessChecker(gameRunning: true));

            installer.InstallLauncherFilesAndShortcuts(
                installRoot,
                srcExe,
                null,
                LauncherConfig.CreateDefault(),
                "0.5.3",
                new InstallOptions { CreateDesktopShortcut = true, CreateStartMenuShortcut = false });

            Assert.That(shortcuts.Created, Contains.Key(installer.DesktopShortcutPath));
            Assert.That(shortcuts.Created, Does.Not.ContainKey(installer.StartMenuShortcutPath));
            Assert.That(shortcuts.Created, Does.Not.ContainKey(installer.StartMenuUninstallShortcutPath));
            Assert.That(registry.Entries[WindowsInstallerService.UninstallRegistryKeyName].DisplayVersion, Is.EqualTo("0.5.3"));

            // Running zse.exe must block TryUninstall
            Assert.That(installer.TryUninstall(installRoot, out string error), Is.False);
            Assert.That(error, Does.Contain("zse.exe"));
            Assert.That(shortcuts.Created, Contains.Key(installer.DesktopShortcutPath));

            // Self-delete guard: allows exe inside installRoot, blocks exe outside installRoot, never uses /s
            string insideCmd = WindowsInstallerService.BuildSelfDeleteCommandLine(Path.Combine(installRoot, "ZSE_Launcher.exe"), installRoot)!;
            Assert.That(insideCmd, Does.Contain("del /f /q"));
            Assert.That(insideCmd, Does.Contain("rmdir"));
            Assert.That(insideCmd, Does.Not.Contain("/s"));
            Assert.That(WindowsInstallerService.BuildSelfDeleteCommandLine(Path.Combine(_tempRoot, "Other.exe"), installRoot), Is.Null);
        }

        [Test]
        public void ReleaseNotesParser_ParsesHeadingsBulletsBoldCodeAndUnclosedMarkers()
        {
            const string md =
                "# ZSE 0.5.3\r\n" +
                "## Highlights\n" +
                "- **Delta-Updates** mit `64 KB` Chunks\n" +
                "* Zweiter Punkt mit **unclosed\n" +
                "\n" +
                "### Fixes\n" +
                "Normaler Absatz.\n";

            IReadOnlyList<ReleaseNoteBlock> blocks = ReleaseNotesParser.Parse(md);
            Assert.That(blocks.Count, Is.EqualTo(7));
            Assert.That(blocks[0].Kind, Is.EqualTo(ReleaseNoteBlockKind.Heading1));
            Assert.That(blocks[0].Spans[0].Text, Is.EqualTo("ZSE 0.5.3"));

            Assert.That(blocks[1].Kind, Is.EqualTo(ReleaseNoteBlockKind.Heading2));
            Assert.That(blocks[2].Kind, Is.EqualTo(ReleaseNoteBlockKind.Bullet));
            Assert.That(blocks[2].Spans[0].IsBold, Is.True);
            Assert.That(blocks[2].Spans[0].Text, Is.EqualTo("Delta-Updates"));
            Assert.That(blocks[2].Spans[2].IsCode, Is.True);
            Assert.That(blocks[2].Spans[2].Text, Is.EqualTo("64 KB"));

            Assert.That(blocks[3].Kind, Is.EqualTo(ReleaseNoteBlockKind.Bullet));
            Assert.That(blocks[3].Spans[0].IsBold, Is.False);
            Assert.That(blocks[3].Spans[0].Text, Is.EqualTo("Zweiter Punkt mit **unclosed"));

            Assert.That(blocks[4].Kind, Is.EqualTo(ReleaseNoteBlockKind.Spacer));
            Assert.That(blocks[5].Kind, Is.EqualTo(ReleaseNoteBlockKind.Heading3));
            Assert.That(blocks[6].Kind, Is.EqualTo(ReleaseNoteBlockKind.Paragraph));

            Assert.That(ReleaseNotesParser.Parse("   "), Is.Empty);
        }

        [Test]
        public void DiskSpaceHelper_EvaluatesSufficientInsufficientAndUnknown()
        {
            long req = 1536L * 1024 * 1024;
            DiskSpaceCheckResult ok = DiskSpaceHelper.EvaluateDiskSpace(
                Path.Combine(_tempRoot, "does", "not", "exist"),
                req,
                _ => 20L * 1024 * 1024 * 1024);
            Assert.That(ok.HasEnoughSpace, Is.True);
            Assert.That(ok.IsAvailable, Is.True);
            Assert.That(ok.SummaryText, Does.Contain("Frei"));

            DiskSpaceCheckResult low = DiskSpaceHelper.EvaluateDiskSpace(
                Path.Combine(_tempRoot, "low"),
                req,
                _ => 500L * 1024 * 1024);
            Assert.That(low.HasEnoughSpace, Is.False);
            Assert.That(low.SummaryText, Does.Contain("Zu wenig Speicherplatz"));

            DiskSpaceCheckResult unknown = DiskSpaceHelper.EvaluateDiskSpace(
                Path.Combine(_tempRoot, "unknown"),
                req,
                _ => null);
            Assert.That(unknown.IsAvailable, Is.False);
            Assert.That(unknown.HasEnoughSpace, Is.True);

            var manifestWithZip = new ReleaseManifest { PackageSizeBytes = 1024L * 1024 * 1024 };
            Assert.That(DiskSpaceHelper.EstimateRequiredBytes(manifestWithZip), Is.EqualTo(2048L * 1024 * 1024));
            Assert.That(DiskSpaceHelper.EstimateRequiredBytes(null), Is.EqualTo(DiskSpaceHelper.DefaultEstimatedInstallBytes));
            Assert.That(DiskSpaceHelper.FormatBytes(512), Is.EqualTo("512 B"));
        }

        [Test]
        public void DownloadSpeedEstimator_HandlesZeroValuesRateAndEtaFormatting()
        {
            var est = new DownloadSpeedEstimator(smoothingFactor: 1.0);
            DownloadMetrics zero = est.Update(0, 1024, 0);
            Assert.That(zero.BytesPerSecond, Is.EqualTo(0));
            Assert.That(zero.FormattedSpeed, Is.EqualTo("—"));
            Assert.That(zero.FormattedEta, Is.EqualTo("—"));

            DownloadMetrics m1 = est.Update(10L * 1024 * 1024, 30L * 1024 * 1024, 1.0);
            Assert.That(m1.BytesPerSecond, Is.EqualTo(10L * 1024 * 1024).Within(1024));
            Assert.That(m1.FormattedSpeed, Does.Contain("MB/s"));
            Assert.That(m1.FormattedEta, Is.EqualTo("~2 s"));

            // Byte regression resets phase cleanly instead of negative speed
            DownloadMetrics reset = est.Update(1024, 10240, 2.0);
            Assert.That(reset.BytesPerSecond, Is.EqualTo(0));

            Assert.That(DownloadSpeedEstimator.FormatEta(0.4), Is.EqualTo("gleich fertig"));
            Assert.That(DownloadSpeedEstimator.FormatEta(125), Is.EqualTo("~2 min 05 s"));
            Assert.That(DownloadSpeedEstimator.FormatEta(3665), Is.EqualTo("~1 h 01 min"));
            Assert.That(DownloadSpeedEstimator.FormatSpeed(double.NaN), Is.EqualTo("—"));
        }

        [Test]
        public void UpdateStepper_MapsAllSixPhasesDeltaAndMonotonicMinPhase()
        {
            Assert.That(UpdateStepper.Steps.Count, Is.EqualTo(6));

            UpdateStepState s1 = UpdateStepper.MapFromProgress(new UpdateProgress("Prüfe auf neue ZSE-Version...", 5));
            Assert.That(s1.ActivePhase, Is.EqualTo(UpdateStepPhase.CheckVersion));
            Assert.That(s1.StepStatuses[0], Is.EqualTo(StepVisualStatus.Active));

            UpdateStepState s2 = UpdateStepper.MapFromProgress(new UpdateProgress("Lade Delta-Chunks herunter...", 45, 500, 1000));
            Assert.That(s2.ActivePhase, Is.EqualTo(UpdateStepPhase.Download));
            Assert.That(s2.IsDelta, Is.True);
            Assert.That(s2.StepStatuses[0], Is.EqualTo(StepVisualStatus.Completed));
            Assert.That(s2.StepStatuses[1], Is.EqualTo(StepVisualStatus.Active));

            UpdateStepState s3 = UpdateStepper.MapFromProgress(new UpdateProgress("Prüfe SHA-256-Prüfsumme...", 82));
            Assert.That(s3.ActivePhase, Is.EqualTo(UpdateStepPhase.VerifySha256));

            UpdateStepState s4 = UpdateStepper.MapFromProgress(new UpdateProgress("Entpacke Spiel-Dateien...", 88));
            Assert.That(s4.ActivePhase, Is.EqualTo(UpdateStepPhase.Extract));

            // Monotonic minPhase prevents visual step regression during delta chunk assembly
            UpdateStepState clamped = UpdateStepper.MapFromProgress(
                new UpdateProgress("Verifiziere Dateien (1/4)...", 85),
                knownDelta: true,
                minPhase: UpdateStepPhase.Extract);
            Assert.That(clamped.ActivePhase, Is.EqualTo(UpdateStepPhase.Extract));
            Assert.That(clamped.IsDelta, Is.True);

            UpdateStepState s5 = UpdateStepper.MapFromProgress(new UpdateProgress("Wende Update atomar an...", 94));
            Assert.That(s5.ActivePhase, Is.EqualTo(UpdateStepPhase.Install));

            UpdateStepState s6 = UpdateStepper.MapFromProgress(new UpdateProgress("ZSE 0.5.3 bereit!", 100));
            Assert.That(s6.ActivePhase, Is.EqualTo(UpdateStepPhase.Ready));
            Assert.That(s6.IsCompleted, Is.True);
            Assert.That(s6.StepStatuses[5], Is.EqualTo(StepVisualStatus.Completed));

            UpdateStepState err = UpdateStepper.BuildState(UpdateStepPhase.Install, isDelta: false, isCompleted: false, hasError: true);
            Assert.That(err.StepStatuses[4], Is.EqualTo(StepVisualStatus.Error));
        }

        private (string zipPath, ReleaseManifest manifest) CreateMockZipRelease(string version, string payload)
        {
            string dir = Path.Combine(_tempRoot, "pkg_" + version + "_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "zse.exe"), payload);
            string zipName = $"ZSE_Win64_{version}.zip";
            string zipPath = Path.Combine(_tempRoot, zipName);
            ZipFile.CreateFromDirectory(dir, zipPath, CompressionLevel.Fastest, includeBaseDirectory: false);
            var manifest = new ReleaseManifest
            {
                SchemaVersion = ReleaseManifest.SchemaVersionV1,
                Version = version,
                PublishedAtUtc = DateTime.UtcNow.ToString("O"),
                PackageFileName = zipName,
                PackageSha256 = ReleaseManifest.ComputeFileSha256Hex(zipPath),
                PackageSizeBytes = new FileInfo(zipPath).Length,
                ExecutableRelativePath = "zse.exe"
            };
            return (zipPath, manifest);
        }

        private sealed class FakeProcessChecker : IGameProcessChecker
        {
            private readonly bool _gameRunning;
            private readonly bool _steamRunning;

            public FakeProcessChecker(bool gameRunning, bool steamRunning = false)
            {
                _gameRunning = gameRunning;
                _steamRunning = steamRunning;
            }

            public bool IsGameRunning(string gameExecutablePath) => _gameRunning;
            public bool IsSteamRunning() => _steamRunning;
        }

        private sealed class FakeShortcutCreator : IShortcutCreator
        {
            public Dictionary<string, string> Created { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public void CreateShortcut(string shortcutPath, string targetPath, string arguments, string workingDirectory, string description, string iconLocation) => Created[shortcutPath] = targetPath;
            public void DeleteShortcut(string shortcutPath) => Created.Remove(shortcutPath);
        }

        private sealed class FakeRegistryWriter : IUninstallRegistryWriter
        {
            public Dictionary<string, UninstallRegistration> Entries { get; } = new Dictionary<string, UninstallRegistration>(StringComparer.OrdinalIgnoreCase);
            public void WriteEntry(string uninstallKeyName, UninstallRegistration registration) => Entries[uninstallKeyName] = registration;
            public void DeleteEntry(string uninstallKeyName) => Entries.Remove(uninstallKeyName);
        }

        private sealed class InMemoryDeltaFeedClient : IReleaseFeedClient
        {
            private readonly ReleaseManifest _manifest;
            private readonly byte[] _indexBytes;
            private readonly byte[] _packBytes;

            public InMemoryDeltaFeedClient(ReleaseManifest manifest, string indexPath, string packPath)
            {
                _manifest = manifest;
                _indexBytes = File.ReadAllBytes(indexPath);
                _packBytes = File.ReadAllBytes(packPath);
            }

            public Task<ResolvedReleaseInfo> GetLatestReleaseAsync(CancellationToken cancellationToken) =>
                Task.FromResult(new ResolvedReleaseInfo(_manifest, string.Empty, false, "http://127.0.0.1/index", false));

            public Task<byte[]> DownloadBytesAsync(string url, bool useOctetStreamAssetAccept, CancellationToken cancellationToken) =>
                Task.FromResult(_indexBytes);

            public Task<RangeDownloadResult> DownloadRangeAsync(DeltaPackEntry pack, long startByte, long endByteInclusive, CancellationToken cancellationToken)
            {
                int len = checked((int)(endByteInclusive - startByte + 1));
                byte[] slice = new byte[len];
                Buffer.BlockCopy(_packBytes, checked((int)startByte), slice, 0, len);
                return Task.FromResult(new RangeDownloadResult(false, slice, startByte));
            }

            public Task DownloadPackageAsync(ResolvedReleaseInfo release, string destinationFilePath, IProgress<UpdateProgress>? progress, CancellationToken cancellationToken) =>
                throw new NotSupportedException();

            public Task DownloadFileAsync(string url, bool useOctetStreamAssetAccept, string destinationFilePath, IProgress<UpdateProgress>? progress, CancellationToken cancellationToken) =>
                throw new NotSupportedException();
        }

        private sealed class MinimalMockServer : IDisposable
        {
            private readonly HttpListener _listener = new HttpListener();
            private readonly CancellationTokenSource _cts = new CancellationTokenSource();
            private readonly Task _loop;
            private ReleaseManifest? _manifest;
            private string _zipPath = string.Empty;

            public string BaseUrl { get; }

            public MinimalMockServer()
            {
                var l = new TcpListener(IPAddress.Loopback, 0);
                l.Start();
                int port = ((IPEndPoint)l.LocalEndpoint).Port;
                l.Stop();
                BaseUrl = $"http://127.0.0.1:{port}";
                _listener.Prefixes.Add(BaseUrl + "/");
                _listener.Start();
                _loop = Task.Run(() => ServeAsync(_cts.Token));
            }

            public void SetZipRelease(ReleaseManifest manifest, string zipPath)
            {
                _manifest = manifest;
                _zipPath = zipPath;
            }

            private async Task ServeAsync(CancellationToken ct)
            {
                while (!ct.IsCancellationRequested)
                {
                    HttpListenerContext ctx;
                    try { ctx = await _listener.GetContextAsync().ConfigureAwait(false); }
                    catch { break; }

                    try
                    {
                        string path = ctx.Request.Url?.AbsolutePath ?? "/";
                        if (path.EndsWith("/releases/latest", StringComparison.OrdinalIgnoreCase) && _manifest != null)
                        {
                            var payload = new
                            {
                                tag_name = "v" + _manifest.Version,
                                assets = new object[]
                                {
                                    new { name = "release_manifest.json", browser_download_url = BaseUrl + "/assets/release_manifest.json" },
                                    new { name = _manifest.PackageFileName, browser_download_url = BaseUrl + "/assets/" + _manifest.PackageFileName }
                                }
                            };
                            byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
                            ctx.Response.ContentType = "application/json";
                            ctx.Response.ContentLength64 = bytes.Length;
                            await ctx.Response.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
                        }
                        else if (path.Equals("/assets/release_manifest.json", StringComparison.OrdinalIgnoreCase) && _manifest != null)
                        {
                            byte[] bytes = Encoding.UTF8.GetBytes(_manifest.Serialize());
                            ctx.Response.ContentType = "application/json";
                            ctx.Response.ContentLength64 = bytes.Length;
                            await ctx.Response.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
                        }
                        else if (_manifest != null && path.Equals("/assets/" + _manifest.PackageFileName, StringComparison.OrdinalIgnoreCase) && File.Exists(_zipPath))
                        {
                            byte[] bytes = await File.ReadAllBytesAsync(_zipPath, ct).ConfigureAwait(false);
                            ctx.Response.ContentType = "application/zip";
                            ctx.Response.ContentLength64 = bytes.Length;
                            await ctx.Response.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
                        }
                        else
                        {
                            ctx.Response.StatusCode = 404;
                        }
                    }
                    finally
                    {
                        ctx.Response.Close();
                    }
                }
            }

            public void Dispose()
            {
                _cts.Cancel();
                try { _listener.Stop(); } catch { }
                try { _listener.Close(); } catch { }
                try { _loop.Wait(1000); } catch { }
                _cts.Dispose();
            }
        }
    }
}
