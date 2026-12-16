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
    public sealed class LauncherUpdaterTests
    {
        private string _tempRoot = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "ZSE_LauncherTests_" + Guid.NewGuid().ToString("N"));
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
        public void SemanticVersion_ParsesComparesAndHandlesPrefixesAndPrerelease()
        {
            Assert.That(SemanticVersion.TryParse("0.1.0", out SemanticVersion v010), Is.True);
            Assert.That(SemanticVersion.TryParse("v0.1.1", out SemanticVersion v011), Is.True);
            Assert.That(SemanticVersion.TryParse("V0.2.0-beta.1", out SemanticVersion v020Beta), Is.True);
            Assert.That(SemanticVersion.TryParse("0.2.0", out SemanticVersion v020), Is.True);
            Assert.That(SemanticVersion.TryParse("1.0.0+build42", out SemanticVersion v100), Is.True);

            Assert.That(v010 < v011, Is.True);
            Assert.That(v011 < v020Beta, Is.True);
            Assert.That(v020Beta < v020, Is.True);
            Assert.That(v020 < v100, Is.True);
            Assert.That(SemanticVersion.Parse("v0.1.1") == v011, Is.True);

            Assert.That(SemanticVersion.TryParse("", out _), Is.False);
            Assert.That(SemanticVersion.TryParse("abc", out _), Is.False);
            Assert.That(SemanticVersion.TryParse("1.2.3-", out _), Is.False);
            Assert.That(SemanticVersion.TryParse("-1.0.0", out _), Is.False);
        }

        [Test]
        public void ReleaseManifest_RoundTripAndSha256Verification_WorksCorrectly()
        {
            string sampleFile = Path.Combine(_tempRoot, "sample.bin");
            File.WriteAllBytes(sampleFile, Encoding.UTF8.GetBytes("ZSE_BUILD_PAYLOAD_010"));
            string hash = ReleaseManifest.ComputeFileSha256Hex(sampleFile);

            var manifest = new ReleaseManifest
            {
                Version = "0.1.0",
                PublishedAtUtc = "2026-12-16T22:00:00Z",
                PackageFileName = "ZSE_Win64_0.1.0.zip",
                PackageSha256 = hash,
                PackageSizeBytes = new FileInfo(sampleFile).Length,
                ExecutableRelativePath = "zse.exe",
                ReleaseNotes = "Initial release"
            };

            string json = manifest.Serialize();
            Assert.That(ReleaseManifest.TryParse(json, out ReleaseManifest? parsed, out string error), Is.True, error);
            Assert.That(parsed, Is.Not.Null);
            Assert.That(parsed!.Version, Is.EqualTo("0.1.0"));
            Assert.That(parsed.PackageSha256, Is.EqualTo(hash));

            Assert.That(ReleaseManifest.VerifyFileSha256(sampleFile, parsed.PackageSha256, out string actual), Is.True);
            Assert.That(actual, Is.EqualTo(hash));

            // Corrupt file fails SHA-256 verification
            File.WriteAllBytes(sampleFile, Encoding.UTF8.GetBytes("CORRUPTED_PAYLOAD"));
            Assert.That(ReleaseManifest.VerifyFileSha256(sampleFile, parsed.PackageSha256, out _), Is.False);
        }

        [Test]
        public async Task AtomicGameUpdater_EndToEnd_Install010_ThenUpdate011_PreservesSavegames()
        {
            string installRoot = Path.Combine(_tempRoot, "LocalAppData_ZSE");
            string saveProfilesDir = Path.Combine(_tempRoot, "LocalLow", "ZSE_Profiles");
            string saveSettingsDir = Path.Combine(_tempRoot, "LocalLow", "ZSE_Settings");
            Directory.CreateDirectory(saveProfilesDir);
            Directory.CreateDirectory(saveSettingsDir);
            string profileFile = Path.Combine(saveProfilesDir, "catalog.json");
            string settingsFile = Path.Combine(saveSettingsDir, "settings.json");
            File.WriteAllText(profileFile, "{\"activeProfileId\":\"philipp\"}");
            File.WriteAllText(settingsFile, "{\"displayMode\":\"Windowed\"}");

            (string zip010, ReleaseManifest man010) = CreateMockReleasePackage("0.1.0", "BUILD_BINARY_V010");
            (string zip011, ReleaseManifest man011) = CreateMockReleasePackage("0.1.1", "BUILD_BINARY_V011");

            using var mockServer = new LocalGitHubReleaseMockServer();
            mockServer.SetActiveRelease(man010, zip010);

            var config = new LauncherConfig
            {
                GitHubOwner = "PhilippR00",
                GitHubRepo = "zse",
                ReleaseApiBaseUrl = mockServer.BaseUrl,
                InstallDirectory = installRoot
            };

            using var client = new GitHubReleaseClient(config);
            var updater = new AtomicGameUpdater(installRoot, client);

            // 1. Fresh install 0.1.0
            var reportedStages = new List<string>();
            var progress = new Progress<UpdateProgress>(p => reportedStages.Add(p.Stage));
            UpdateOutcome installOutcome = await updater.EnsureUpToDateAsync(progress);

            Assert.That(installOutcome.Status, Is.EqualTo(UpdateOutcomeStatus.Installed), installOutcome.Message);
            Assert.That(installOutcome.InstalledVersion, Is.EqualTo("0.1.0"));
            Assert.That(installOutcome.CanLaunchGame, Is.True);
            Assert.That(File.ReadAllText(installOutcome.GameExecutablePath), Is.EqualTo("BUILD_BINARY_V010"));
            Assert.That(File.ReadAllText(Path.Combine(updater.GameDirectory, "steam_appid.txt")), Is.EqualTo("480\n"));

            // 2. Re-check on same version -> UpToDate (no redundant download)
            int downloadsBefore = mockServer.PackageDownloadCount;
            UpdateOutcome upToDate = await updater.EnsureUpToDateAsync();
            Assert.That(upToDate.Status, Is.EqualTo(UpdateOutcomeStatus.UpToDate));
            Assert.That(mockServer.PackageDownloadCount, Is.EqualTo(downloadsBefore));

            // 3. Publish 0.1.1 -> atomic swap 0.1.0 -> 0.1.1
            mockServer.SetActiveRelease(man011, zip011);
            UpdateOutcome updateOutcome = await updater.EnsureUpToDateAsync();

            Assert.That(updateOutcome.Status, Is.EqualTo(UpdateOutcomeStatus.Updated), updateOutcome.Message);
            Assert.That(updateOutcome.InstalledVersion, Is.EqualTo("0.1.1"));
            Assert.That(File.ReadAllText(updateOutcome.GameExecutablePath), Is.EqualTo("BUILD_BINARY_V011"));
            Assert.That(Directory.Exists(updater.BackupDirectory), Is.False, "Backup folder should be cleaned after successful swap.");

            // 4. Verify savegames & settings are 100% untouched
            Assert.That(File.ReadAllText(profileFile), Is.EqualTo("{\"activeProfileId\":\"philipp\"}"));
            Assert.That(File.ReadAllText(settingsFile), Is.EqualTo("{\"displayMode\":\"Windowed\"}"));
        }

        [Test]
        public async Task AtomicGameUpdater_CorruptSha256_RejectsUpdateAndKeepsExistingVersion()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_ShaMismatch");
            (string zip010, ReleaseManifest man010) = CreateMockReleasePackage("0.1.0", "GOOD_V010");
            (string zip011, ReleaseManifest man011) = CreateMockReleasePackage("0.1.1", "TAMPERED_V011");

            // Intentionally advertise wrong SHA-256 for 0.1.1
            man011.PackageSha256 = new string('a', 64);

            using var mockServer = new LocalGitHubReleaseMockServer();
            mockServer.SetActiveRelease(man010, zip010);

            var config = new LauncherConfig { ReleaseApiBaseUrl = mockServer.BaseUrl, InstallDirectory = installRoot };
            using var client = new GitHubReleaseClient(config);
            var updater = new AtomicGameUpdater(installRoot, client);

            UpdateOutcome initial = await updater.EnsureUpToDateAsync();
            Assert.That(initial.Status, Is.EqualTo(UpdateOutcomeStatus.Installed));

            mockServer.SetActiveRelease(man011, zip011);
            UpdateOutcome failed = await updater.EnsureUpToDateAsync();

            Assert.That(failed.Status, Is.EqualTo(UpdateOutcomeStatus.Failed));
            Assert.That(failed.Message, Does.Contain("SHA-256"));
            Assert.That(failed.CanLaunchGame, Is.True);
            Assert.That(File.ReadAllText(updater.GetInstalledExecutablePath()), Is.EqualTo("GOOD_V010"));
        }

        [Test]
        public async Task AtomicGameUpdater_SwapFailure_RollsBackCleanlyToPreviousVersion()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_Rollback");
            (string zip010, ReleaseManifest man010) = CreateMockReleasePackage("0.1.0", "STABLE_V010");
            (string zip011, ReleaseManifest man011) = CreateMockReleasePackage("0.1.1", "FAILING_SWAP_V011");

            using var mockServer = new LocalGitHubReleaseMockServer();
            mockServer.SetActiveRelease(man010, zip010);

            var config = new LauncherConfig { ReleaseApiBaseUrl = mockServer.BaseUrl, InstallDirectory = installRoot };
            using var client = new GitHubReleaseClient(config);

            // Install 0.1.0 normally
            var initialUpdater = new AtomicGameUpdater(installRoot, client);
            Assert.That((await initialUpdater.EnsureUpToDateAsync()).Status, Is.EqualTo(UpdateOutcomeStatus.Installed));

            // Inject failure on the second move (staged -> Game) during 0.1.1 update
            int moveCount = 0;
            var failingUpdater = new AtomicGameUpdater(
                installRoot,
                client,
                directoryMoveOverride: (src, dst) =>
                {
                    moveCount++;
                    if (moveCount == 2)
                    {
                        throw new IOException("Simulated disk lock during atomic swap.");
                    }

                    Directory.Move(src, dst);
                });

            mockServer.SetActiveRelease(man011, zip011);
            UpdateOutcome rollbackOutcome = await failingUpdater.EnsureUpToDateAsync();

            Assert.That(rollbackOutcome.Status, Is.EqualTo(UpdateOutcomeStatus.Failed));
            Assert.That(rollbackOutcome.CanLaunchGame, Is.True, "Previous installation must be restored after rollback.");
            Assert.That(File.ReadAllText(failingUpdater.GetInstalledExecutablePath()), Is.EqualTo("STABLE_V010"));
            Assert.That(new InstalledStateStore(installRoot).Load()?.Version, Is.EqualTo("0.1.0"));
        }

        [Test]
        public void AtomicGameUpdater_ZipSlipEntry_IsRejected()
        {
            string badZip = Path.Combine(_tempRoot, "zipslip.zip");
            using (ZipArchive archive = ZipFile.Open(badZip, ZipArchiveMode.Create))
            {
                ZipArchiveEntry evil = archive.CreateEntry("../../escaped.txt");
                using var writer = new StreamWriter(evil.Open());
                writer.Write("malicious");
            }

            string extractDir = Path.Combine(_tempRoot, "extract");
            Assert.Throws<InvalidDataException>(() => AtomicGameUpdater.ExtractZipSafely(badZip, extractDir));
        }

        [Test]
        public async Task AtomicGameUpdater_OfflineFallback_AllowsLaunchWhenInstalledAndFailsWhenEmpty()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_Offline");
            (string zip010, ReleaseManifest man010) = CreateMockReleasePackage("0.1.0", "OFFLINE_READY_V010");

            // Point to an unreachable localhost port
            int unusedPort = GetFreeTcpPort();
            var offlineConfig = new LauncherConfig
            {
                ReleaseApiBaseUrl = $"http://127.0.0.1:{unusedPort}",
                InstallDirectory = installRoot
            };

            // 1. Offline with nothing installed -> Failed
            using var offlineClient = new GitHubReleaseClient(offlineConfig);
            var emptyUpdater = new AtomicGameUpdater(installRoot, offlineClient);
            UpdateOutcome noInstallOutcome = await emptyUpdater.EnsureUpToDateAsync();
            Assert.That(noInstallOutcome.Status, Is.EqualTo(UpdateOutcomeStatus.Failed));
            Assert.That(noInstallOutcome.CanLaunchGame, Is.False);

            // 2. Install 0.1.0 online first, then go offline -> OfflineFallback & CanLaunchGame == true
            using (var mockServer = new LocalGitHubReleaseMockServer())
            {
                mockServer.SetActiveRelease(man010, zip010);
                var onlineConfig = new LauncherConfig { ReleaseApiBaseUrl = mockServer.BaseUrl, InstallDirectory = installRoot };
                using var onlineClient = new GitHubReleaseClient(onlineConfig);
                var onlineUpdater = new AtomicGameUpdater(installRoot, onlineClient);
                Assert.That((await onlineUpdater.EnsureUpToDateAsync()).Status, Is.EqualTo(UpdateOutcomeStatus.Installed));
            }

            UpdateOutcome fallback = await emptyUpdater.EnsureUpToDateAsync();
            Assert.That(fallback.Status, Is.EqualTo(UpdateOutcomeStatus.OfflineFallback));
            Assert.That(fallback.CanLaunchGame, Is.True);
            Assert.That(fallback.InstalledVersion, Is.EqualTo("0.1.0"));
        }

        [Test]
        public void WindowsInstallerService_InstallsShortcutsAndRegistry_AndUninstallPreservesSaves()
        {
            string installRoot = Path.Combine(_tempRoot, "AppData_Local_ZSE");
            string fakeSourceDir = Path.Combine(_tempRoot, "SourceSetup");
            string desktopDir = Path.Combine(_tempRoot, "Desktop");
            string startMenuDir = Path.Combine(_tempRoot, "StartMenu");
            Directory.CreateDirectory(fakeSourceDir);
            Directory.CreateDirectory(desktopDir);
            Directory.CreateDirectory(startMenuDir);

            string srcExe = Path.Combine(fakeSourceDir, "ZSE_Setup.exe");
            string srcIcon = Path.Combine(fakeSourceDir, "ZSE_DesktopIcon.ico");
            File.WriteAllText(srcExe, "LAUNCHER_EXE");
            File.WriteAllText(srcIcon, "ICON_BYTES");

            var fakeShortcuts = new FakeShortcutCreator();
            var fakeRegistry = new FakeUninstallRegistryWriter();
            var installer = new WindowsInstallerService(fakeShortcuts, fakeRegistry, desktopDir, startMenuDir);
            var cfg = LauncherConfig.CreateDefault();

            string installedExe = installer.InstallLauncherFilesAndShortcuts(installRoot, srcExe, srcIcon, cfg, "0.1.1");

            Assert.That(File.Exists(installedExe), Is.True);
            Assert.That(File.Exists(Path.Combine(installRoot, LauncherConfig.DefaultConfigFileName)), Is.True);
            Assert.That(File.Exists(Path.Combine(installRoot, WindowsInstallerService.InstalledIconFileName)), Is.True);
            Assert.That(fakeShortcuts.CreatedShortcuts, Contains.Key(installer.DesktopShortcutPath));
            Assert.That(fakeShortcuts.CreatedShortcuts, Contains.Key(installer.StartMenuShortcutPath));
            Assert.That(fakeShortcuts.CreatedShortcuts, Contains.Key(installer.StartMenuUninstallShortcutPath));
            Assert.That(fakeRegistry.WrittenEntries, Contains.Key(WindowsInstallerService.UninstallRegistryKeyName));
            Assert.That(fakeRegistry.WrittenEntries[WindowsInstallerService.UninstallRegistryKeyName].DisplayVersion, Is.EqualTo("0.1.1"));

            // Create fake Game/ directory and external save folder, then uninstall
            Directory.CreateDirectory(Path.Combine(installRoot, AtomicGameUpdater.GameSubFolderName));
            File.WriteAllText(Path.Combine(installRoot, AtomicGameUpdater.GameSubFolderName, "zse.exe"), "GAME");
            string externalSave = Path.Combine(_tempRoot, "ZSE_Profiles_External.json");
            File.WriteAllText(externalSave, "KEEP_ME");

            installer.Uninstall(installRoot);

            Assert.That(Directory.Exists(Path.Combine(installRoot, AtomicGameUpdater.GameSubFolderName)), Is.False);
            Assert.That(fakeShortcuts.CreatedShortcuts, Is.Empty);
            Assert.That(fakeRegistry.WrittenEntries, Is.Empty);
            Assert.That(File.Exists(externalSave), Is.True);
        }

        private (string zipPath, ReleaseManifest manifest) CreateMockReleasePackage(string version, string exePayload)
        {
            string buildDir = Path.Combine(_tempRoot, "pkg_src_" + version + "_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(buildDir, "zse_Data", "Plugins", "x86_64"));
            File.WriteAllText(Path.Combine(buildDir, "zse.exe"), exePayload);
            File.WriteAllText(Path.Combine(buildDir, "steam_appid.txt"), "480\n");
            File.WriteAllText(Path.Combine(buildDir, "zse_Data", "Plugins", "x86_64", "steam_api64.dll"), "STEAM_DLL");

            string fileName = $"ZSE_Win64_{version}.zip";
            string zipPath = Path.Combine(_tempRoot, fileName);
            if (File.Exists(zipPath)) File.Delete(zipPath);
            ZipFile.CreateFromDirectory(buildDir, zipPath, CompressionLevel.Fastest, includeBaseDirectory: false);

            var manifest = new ReleaseManifest
            {
                Version = version,
                PublishedAtUtc = DateTime.UtcNow.ToString("O"),
                PackageFileName = fileName,
                PackageSha256 = ReleaseManifest.ComputeFileSha256Hex(zipPath),
                PackageSizeBytes = new FileInfo(zipPath).Length,
                ExecutableRelativePath = "zse.exe",
                ReleaseNotes = $"Mock release {version}"
            };

            return (zipPath, manifest);
        }

        private static int GetFreeTcpPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private sealed class FakeShortcutCreator : IShortcutCreator
        {
            public Dictionary<string, string> CreatedShortcuts { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public void CreateShortcut(string shortcutPath, string targetPath, string arguments, string workingDirectory, string description, string iconLocation)
            {
                CreatedShortcuts[shortcutPath] = targetPath;
            }

            public void DeleteShortcut(string shortcutPath)
            {
                CreatedShortcuts.Remove(shortcutPath);
            }
        }

        private sealed class FakeUninstallRegistryWriter : IUninstallRegistryWriter
        {
            public Dictionary<string, UninstallRegistration> WrittenEntries { get; } = new Dictionary<string, UninstallRegistration>(StringComparer.OrdinalIgnoreCase);

            public void WriteEntry(string uninstallKeyName, UninstallRegistration registration)
            {
                WrittenEntries[uninstallKeyName] = registration;
            }

            public void DeleteEntry(string uninstallKeyName)
            {
                WrittenEntries.Remove(uninstallKeyName);
            }
        }

        private sealed class LocalGitHubReleaseMockServer : IDisposable
        {
            private readonly HttpListener _listener = new HttpListener();
            private readonly CancellationTokenSource _cts = new CancellationTokenSource();
            private readonly Task _loopTask;
            private ReleaseManifest? _manifest;
            private string _zipPath = string.Empty;

            public string BaseUrl { get; }
            public int PackageDownloadCount { get; private set; }

            public LocalGitHubReleaseMockServer()
            {
                int port = GetFreeTcpPort();
                BaseUrl = $"http://127.0.0.1:{port}";
                _listener.Prefixes.Add(BaseUrl + "/");
                _listener.Start();
                _loopTask = Task.Run(() => ServeLoopAsync(_cts.Token));
            }

            public void SetActiveRelease(ReleaseManifest manifest, string zipPath)
            {
                _manifest = manifest;
                _zipPath = zipPath;
            }

            private async Task ServeLoopAsync(CancellationToken ct)
            {
                while (!ct.IsCancellationRequested)
                {
                    HttpListenerContext ctx;
                    try
                    {
                        ctx = await _listener.GetContextAsync().ConfigureAwait(false);
                    }
                    catch
                    {
                        break;
                    }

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
                            PackageDownloadCount++;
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
                try { _loopTask.Wait(1000); } catch { }
                _cts.Dispose();
            }
        }
    }
}
