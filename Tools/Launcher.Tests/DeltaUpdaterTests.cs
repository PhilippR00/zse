using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    public sealed class DeltaUpdaterTests
    {
        private string _tempRoot = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "ZSE_DeltaTests_" + Guid.NewGuid().ToString("N"));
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
        public void ReleaseManifest_V2RoundTripAndValidation_RejectsInvalidHashesAndTraversal()
        {
            string shaA = ReleaseManifest.ComputeBytesSha256Hex(Encoding.UTF8.GetBytes("INDEX_GZ"));
            string shaB = ReleaseManifest.ComputeBytesSha256Hex(Encoding.UTF8.GetBytes("LAUNCHER_EXE"));
            string shaC = ReleaseManifest.ComputeBytesSha256Hex(Encoding.UTF8.GetBytes("INPUT_HASH"));
            string shaZip = ReleaseManifest.ComputeBytesSha256Hex(Encoding.UTF8.GetBytes("TRANSITIONAL_ZIP"));

            var v2 = new ReleaseManifest
            {
                SchemaVersion = ReleaseManifest.CurrentSchemaVersion,
                Version = "0.5.4",
                PublishedAtUtc = "2026-12-20T18:00:00Z",
                ExecutableRelativePath = "zse.exe",
                ReleaseNotes = "Delta release v0.5.4",
                Delta = new DeltaManifestInfo
                {
                    IndexFileName = "ZSE_Chunks_0.5.4.json.gz",
                    IndexDownloadUrl = "https://example.invalid/ZSE_Chunks_0.5.4.json.gz",
                    IndexSizeBytes = 12345,
                    IndexSha256 = shaA,
                    ChunkSizeBytes = 65536,
                    BaselineVersion = "0.5.3"
                },
                Launcher = new LauncherManifestInfo
                {
                    Version = "0.5.4",
                    InputHash = shaC,
                    AssetName = "ZSE_Setup.exe",
                    DownloadUrl = "https://example.invalid/ZSE_Setup.exe",
                    SizeBytes = 72000000,
                    Sha256 = shaB
                },
                PackageFileName = "ZSE_Win64_0.5.4.zip",
                PackageDownloadUrl = "https://example.invalid/ZSE_Win64_0.5.4.zip",
                PackageSha256 = shaZip,
                PackageSizeBytes = 288000000
            };

            string json = v2.Serialize();
            Assert.That(ReleaseManifest.TryParse(json, out ReleaseManifest? parsed, out string err), Is.True, err);
            Assert.That(parsed, Is.Not.Null);
            Assert.That(parsed!.SchemaVersion, Is.EqualTo(2));
            Assert.That(parsed.HasDelta, Is.True);
            Assert.That(parsed.HasFullPackage, Is.True);
            Assert.That(parsed.Delta!.IndexSha256, Is.EqualTo(shaA));
            Assert.That(parsed.Launcher!.Sha256, Is.EqualTo(shaB));
            Assert.That(parsed.Launcher.InputHash, Is.EqualTo(shaC));

            // Schema v2 without optional full ZIP also parses cleanly
            v2.PackageFileName = null;
            v2.PackageDownloadUrl = null;
            v2.PackageSha256 = null;
            v2.PackageSizeBytes = 0;
            Assert.That(ReleaseManifest.TryParse(v2.Serialize(), out ReleaseManifest? parsedNoZip, out err), Is.True, err);
            Assert.That(parsedNoZip!.HasDelta, Is.True);
            Assert.That(parsedNoZip.HasFullPackage, Is.False);

            // Reject invalid hash
            v2.Delta.IndexSha256 = "not_a_valid_hash";
            Assert.That(ReleaseManifest.TryParse(v2.Serialize(), out _, out _), Is.False);
            v2.Delta.IndexSha256 = shaA;

            // Reject path traversal in executableRelativePath
            v2.ExecutableRelativePath = "../evil.exe";
            Assert.That(ReleaseManifest.TryParse(v2.Serialize(), out _, out _), Is.False);
            v2.ExecutableRelativePath = "C:\\Windows\\notepad.exe";
            Assert.That(ReleaseManifest.TryParse(v2.Serialize(), out _, out _), Is.False);
            v2.ExecutableRelativePath = "zse.exe";

            // Reject path traversal in delta index file name
            v2.Delta.IndexFileName = "..\\escape.json.gz";
            Assert.That(ReleaseManifest.TryParse(v2.Serialize(), out _, out _), Is.False);
            v2.Delta.IndexFileName = "ZSE_Chunks_0.5.4.json.gz";

            // Reject schemaVersion 2 without delta object
            v2.Delta = null;
            Assert.That(ReleaseManifest.TryParse(v2.Serialize(), out _, out _), Is.False);

            // Reject unsupported schemaVersion
            v2.SchemaVersion = 99;
            Assert.That(ReleaseManifest.TryParse(v2.Serialize(), out _, out _), Is.False);
        }

        [Test]
        public void DeltaChunkIndex_PathTraversalAndCorruptMetadata_AreRejected()
        {
            string zeroSha = ReleaseManifest.ComputeBytesSha256Hex(Array.Empty<byte>());
            var idx = new DeltaChunkIndex
            {
                SchemaVersion = 2,
                Version = "1.0.0",
                ChunkSizeBytes = 65536,
                Compression = DeltaChunkIndex.CompressionDeflate,
                Files = new List<DeltaFileEntry>
                {
                    new DeltaFileEntry { RelativePath = "../../pwned.dll", SizeBytes = 0, Sha256 = zeroSha }
                }
            };

            Assert.That(DeltaChunkIndex.ValidateAndNormalize(idx, out string err1), Is.False);
            Assert.That(err1, Does.Contain("traversal").IgnoreCase.Or.Contain("invalid").IgnoreCase);

            idx.Files[0].RelativePath = "/etc/passwd";
            Assert.That(DeltaChunkIndex.ValidateAndNormalize(idx, out _), Is.False);

            idx.Files[0].RelativePath = "C:/Windows/win.ini";
            Assert.That(DeltaChunkIndex.ValidateAndNormalize(idx, out _), Is.False);

            idx.Files[0].RelativePath = "zse_Data/./evil.bin";
            Assert.That(DeltaChunkIndex.ValidateAndNormalize(idx, out _), Is.False);
        }

        [Test]
        public void DeltaRangePlanner_CoalescesNearbyRangesAndDeduplicatesChunkIds()
        {
            string validSha = new string('b', 64);
            var index = new DeltaChunkIndex
            {
                SchemaVersion = 2,
                Version = "1.0.0",
                ChunkSizeBytes = 65536,
                Packs = new List<DeltaPackEntry>
                {
                    new DeltaPackEntry { PackId = 0, AssetName = "p0.pack", DownloadUrl = "http://x/p0.pack", SizeBytes = 500_000, Sha256 = validSha }
                },
                Chunks = new List<DeltaChunkEntry>
                {
                    new DeltaChunkEntry { PackId = 0, Offset = 0, CompressedSize = 10_000, RawSize = 65536, Sha256 = validSha },
                    new DeltaChunkEntry { PackId = 0, Offset = 20_000, CompressedSize = 10_000, RawSize = 65536, Sha256 = validSha }, // gap = 10_000 <= 64 KB -> coalesce
                    new DeltaChunkEntry { PackId = 0, Offset = 200_000, CompressedSize = 15_000, RawSize = 65536, Sha256 = validSha } // gap = 170_000 > 64 KB -> separate batch
                }
            };

            // Pass duplicates and out-of-order IDs
            List<PackRangeBatch> batches = DeltaRangePlanner.BuildBatches(index, new[] { 2, 1, 0, 1, 2 });
            Assert.That(batches.Count, Is.EqualTo(2));

            Assert.That(batches[0].StartByte, Is.EqualTo(0));
            Assert.That(batches[0].EndByteInclusive, Is.EqualTo(29_999));
            Assert.That(batches[0].Chunks.Count, Is.EqualTo(2));

            Assert.That(batches[1].StartByte, Is.EqualTo(200_000));
            Assert.That(batches[1].EndByteInclusive, Is.EqualTo(214_999));
            Assert.That(batches[1].Chunks.Count, Is.EqualTo(1));
        }

        [Test]
        public async Task DeltaEndToEnd_Install_UpdateWithAddModifyRenameDelete_SkipVersion_Repair_AndSavegameProtection()
        {
            string installRoot = Path.Combine(_tempRoot, "Install");
            string saveProfilesFile = Path.Combine(_tempRoot, "LocalLow", "ZSE_Profiles", "catalog.json");
            string saveSettingsFile = Path.Combine(_tempRoot, "LocalLow", "ZSE_Settings", "settings.json");
            Directory.CreateDirectory(Path.GetDirectoryName(saveProfilesFile)!);
            Directory.CreateDirectory(Path.GetDirectoryName(saveSettingsFile)!);
            File.WriteAllText(saveProfilesFile, "{\"profile\":\"philipp\"}");
            File.WriteAllText(saveSettingsFile, "{\"fov\":90}");

            using var server = new RangeMockGitHubServer();

            // Build deterministic multi-chunk synthetic builds: v1.0.0, v1.0.1, v1.0.2
            byte[] sharedLargeBlob = GenerateDeterministicBytes(seed: 100, length: 65536 * 6 + 1234); // ~394 KB (7 chunks)
            byte[] renamedBlob = GenerateDeterministicBytes(seed: 200, length: 65536 * 3);            // 192 KB (3 chunks)
            byte[] mutableBlobV1 = GenerateDeterministicBytes(seed: 300, length: 65536 * 5);          // 320 KB (5 chunks)
            byte[] mutableBlobV2 = (byte[])mutableBlobV1.Clone();
            // Change only chunk #2 (offset 131072..196607) in v1.0.1!
            byte[] patchChunk = GenerateDeterministicBytes(seed: 301, length: 4096);
            Array.Copy(patchChunk, 0, mutableBlobV2, 65536 * 2, patchChunk.Length);

            byte[] mutableBlobV3 = (byte[])mutableBlobV2.Clone();
            // Change only chunk #4 in v1.0.2!
            byte[] patchChunk3 = GenerateDeterministicBytes(seed: 302, length: 4096);
            Array.Copy(patchChunk3, 0, mutableBlobV3, 65536 * 4, patchChunk3.Length);

            byte[] deletedBlobV1 = GenerateDeterministicBytes(seed: 400, length: 65536 * 2);
            byte[] addedBlobV2 = GenerateDeterministicBytes(seed: 500, length: 65536 * 1 + 500);
            byte[] addedBlobV3 = GenerateDeterministicBytes(seed: 600, length: 65536 * 1 + 777);

            string build100 = CreateBuildDir("build_1.0.0", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("EXE_V100"),
                ["steam_appid.txt"] = Encoding.UTF8.GetBytes("480\n"),
                ["zse_Data/shared.assets"] = sharedLargeBlob,
                ["zse_Data/level_old_name.assets"] = renamedBlob,
                ["zse_Data/mutable.assets"] = mutableBlobV1,
                ["zse_Data/obsolete/remove_me.dat"] = deletedBlobV1,
                ["zse_Data/empty_marker.txt"] = Array.Empty<byte>()
            });

            string build101 = CreateBuildDir("build_1.0.1", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("EXE_V101"),
                ["steam_appid.txt"] = Encoding.UTF8.GetBytes("480\n"),
                ["zse_Data/shared.assets"] = sharedLargeBlob,          // unchanged
                ["zse_Data/level_new_name.assets"] = renamedBlob,      // moved/renamed! 0 new chunks!
                ["zse_Data/mutable.assets"] = mutableBlobV2,           // only 1 of 5 chunks changed!
                ["zse_Data/new_feature.dat"] = addedBlobV2,            // added
                ["zse_Data/empty_marker.txt"] = Array.Empty<byte>()
                // zse_Data/obsolete/remove_me.dat deleted!
            });

            string build102 = CreateBuildDir("build_1.0.2", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("EXE_V102"),
                ["steam_appid.txt"] = Encoding.UTF8.GetBytes("480\n"),
                ["zse_Data/shared.assets"] = sharedLargeBlob,
                ["zse_Data/level_new_name.assets"] = renamedBlob,
                ["zse_Data/mutable.assets"] = mutableBlobV3,           // 1 more chunk changed
                ["zse_Data/new_feature.dat"] = addedBlobV2,
                ["zse_Data/dlc_v102.dat"] = addedBlobV3,
                ["zse_Data/empty_marker.txt"] = Array.Empty<byte>()
            });

            // Pack v1.0.0 (baseline), v1.0.1 (delta from 1.0.0), v1.0.2 (delta from 1.0.1)
            (DeltaPackResult pack100, ReleaseManifest man100) = PackAndRegister(server, build100, "1.0.0", previousIndexPath: null);
            (DeltaPackResult pack101, ReleaseManifest man101) = PackAndRegister(server, build101, "1.0.1", previousIndexPath: pack100.IndexFilePath);
            (DeltaPackResult pack102, ReleaseManifest man102) = PackAndRegister(server, build102, "1.0.2", previousIndexPath: pack101.IndexFilePath);

            // Verify packer stats for v1.0.1
            Assert.That(pack101.FilesRemoved, Is.EqualTo(2)); // obsolete/remove_me.dat + level_old_name.assets
            Assert.That(pack101.FilesAdded, Is.EqualTo(2));   // new_feature.dat + level_new_name.assets
            Assert.That(pack101.FilesChanged, Is.EqualTo(2)); // zse.exe + mutable.assets
            Assert.That(pack101.FilesUnchanged, Is.EqualTo(3)); // steam_appid, shared.assets, empty_marker
            // Renamed file's 3 chunks MUST be reused from previous pack (0 new chunks for it)!
            Assert.That(pack101.PackSizeBytes, Is.LessThan(pack100.PackSizeBytes / 3));

            var config = new LauncherConfig { ReleaseApiBaseUrl = server.BaseUrl, InstallDirectory = installRoot };
            using var client = new GitHubReleaseClient(config);
            var updater = new AtomicGameUpdater(installRoot, client);

            // 1. Fresh install v1.0.0
            server.SetLatest("1.0.0");
            UpdateOutcome res100 = await updater.EnsureUpToDateAsync();
            Assert.That(res100.Status, Is.EqualTo(UpdateOutcomeStatus.Installed), res100.Message);
            Assert.That(res100.UsedDeltaUpdate, Is.True);
            AssertDirectoriesByteIdentical(build100, updater.GameDirectory);
            Assert.That(server.PartialContentResponseCount, Is.GreaterThan(0), "Must use HTTP 206 Partial Content.");

            // 2. Re-check on v1.0.0 -> UpToDate, 0 range downloads
            int rangeReqsBeforeUpToDate = server.RangeRequests.Count;
            UpdateOutcome upToDate = await updater.EnsureUpToDateAsync();
            Assert.That(upToDate.Status, Is.EqualTo(UpdateOutcomeStatus.UpToDate));
            Assert.That(server.RangeRequests.Count, Is.EqualTo(rangeReqsBeforeUpToDate));

            // 3. Update v1.0.0 -> v1.0.1 (modified + added + renamed + deleted)
            server.ResetStats();
            server.SetLatest("1.0.1");
            UpdateOutcome res101 = await updater.EnsureUpToDateAsync();
            Assert.That(res101.Status, Is.EqualTo(UpdateOutcomeStatus.Updated), res101.Message);
            AssertDirectoriesByteIdentical(build101, updater.GameDirectory);
            Assert.That(File.Exists(Path.Combine(updater.GameDirectory, "zse_Data", "obsolete", "remove_me.dat")), Is.False);
            Assert.That(Directory.Exists(Path.Combine(updater.GameDirectory, "zse_Data", "obsolete")), Is.False, "Empty deleted dir should be pruned.");
            Assert.That(File.Exists(Path.Combine(updater.GameDirectory, "zse_Data", "level_old_name.assets")), Is.False);
            Assert.That(File.Exists(Path.Combine(updater.GameDirectory, "zse_Data", "level_new_name.assets")), Is.True);
            // Verify ONLY changed chunks were requested via Range (reused unchanged + renamed + unchanged chunks of mutable.assets!)
            Assert.That(res101.DownloadedBytes, Is.EqualTo(pack101.PackSizeBytes));
            Assert.That(res101.ReusedChunkCount, Is.GreaterThanOrEqualTo(7)); // 3 from renamed + 4 unchanged from mutable.assets!
            Assert.That(server.RangeRequests.All(r => r.AssetName == pack101.PackFileName), Is.True, "Should NOT re-download anything from v1.0.0 pack!");

            // 4. Corrupt a local file in-place (same size!) and delete another -> auto-repair!
            string mutablePath = Path.Combine(updater.GameDirectory, "zse_Data", "mutable.assets");
            byte[] corrupted = File.ReadAllBytes(mutablePath);
            corrupted[10] ^= 0xFF; // flip 1 byte in chunk #0 only (same size!)
            File.WriteAllBytes(mutablePath, corrupted);
            File.Delete(Path.Combine(updater.GameDirectory, "zse_Data", "new_feature.dat"));

            server.ResetStats();
            UpdateOutcome repairRes = await updater.EnsureUpToDateAsync();
            Assert.That(repairRes.Status, Is.EqualTo(UpdateOutcomeStatus.Updated), repairRes.Message);
            AssertDirectoriesByteIdentical(build101, updater.GameDirectory);
            // Only the 1 damaged chunk of mutable.assets + 2 chunks of deleted new_feature.dat should be downloaded!
            Assert.That(repairRes.DownloadedChunkCount, Is.EqualTo(3));

            // 5. Skipped version jump: fresh install v1.0.0 in second directory -> jump directly to v1.0.2!
            string skipInstallRoot = Path.Combine(_tempRoot, "Install_Skip");
            var skipUpdater = new AtomicGameUpdater(skipInstallRoot, client);

            server.SetLatest("1.0.0");
            Assert.That((await skipUpdater.EnsureUpToDateAsync()).Status, Is.EqualTo(UpdateOutcomeStatus.Installed));

            server.ResetStats();
            server.SetLatest("1.0.2");
            UpdateOutcome skipRes = await skipUpdater.EnsureUpToDateAsync();
            Assert.That(skipRes.Status, Is.EqualTo(UpdateOutcomeStatus.Updated), skipRes.Message);
            AssertDirectoriesByteIdentical(build102, skipUpdater.GameDirectory);
            // Must download only needed chunks from pack101 + pack102 (never pack100, and never duplicate chunks!)
            Assert.That(server.RangeRequests.Any(r => r.AssetName == pack100.PackFileName), Is.False, "Should reuse all v1.0.0 chunks locally.");
            Assert.That(skipRes.DownloadedBytes, Is.LessThanOrEqualTo(pack101.PackSizeBytes + pack102.PackSizeBytes));

            // 6. Savegames strictly untouched
            Assert.That(File.ReadAllText(saveProfilesFile), Is.EqualTo("{\"profile\":\"philipp\"}"));
            Assert.That(File.ReadAllText(saveSettingsFile), Is.EqualTo("{\"fov\":90}"));
        }

        [Test]
        public async Task DeltaUpdater_CorruptPackChunk_AbortsAndPreservesExistingInstallation()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_CorruptChunk");
            using var server = new RangeMockGitHubServer();

            string build100 = CreateBuildDir("corrupt_1.0.0", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("GOOD_EXE_100"),
                ["data.bin"] = GenerateDeterministicBytes(10, 65536 * 2)
            });
            string build101 = CreateBuildDir("corrupt_1.0.1", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("NEW_EXE_101"),
                ["data.bin"] = GenerateDeterministicBytes(11, 65536 * 2)
            });

            (DeltaPackResult pack100, _) = PackAndRegister(server, build100, "1.0.0", null);
            (DeltaPackResult pack101, _) = PackAndRegister(server, build101, "1.0.1", pack100.IndexFilePath);

            var config = new LauncherConfig { ReleaseApiBaseUrl = server.BaseUrl, InstallDirectory = installRoot };
            using var client = new GitHubReleaseClient(config);
            var updater = new AtomicGameUpdater(installRoot, client);

            server.SetLatest("1.0.0");
            Assert.That((await updater.EnsureUpToDateAsync()).Status, Is.EqualTo(UpdateOutcomeStatus.Installed));

            // Tamper bytes inside v1.0.1 pack file on server
            byte[] packBytes = File.ReadAllBytes(pack101.PackFilePath);
            packBytes[packBytes.Length / 2] ^= 0x5A;
            File.WriteAllBytes(pack101.PackFilePath, packBytes);

            server.SetLatest("1.0.1");
            UpdateOutcome failed = await updater.EnsureUpToDateAsync();
            Assert.That(failed.Status, Is.EqualTo(UpdateOutcomeStatus.Failed));
            Assert.That(failed.CanLaunchGame, Is.True);
            AssertDirectoriesByteIdentical(build100, updater.GameDirectory);
            Assert.That(new InstalledStateStore(installRoot).Load()?.Version, Is.EqualTo("1.0.0"));
        }

        [Test]
        public async Task DeltaUpdater_WrongFileSha256InIndex_AbortsAndKeepsPreviousVersion()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_WrongFileSha");
            using var server = new RangeMockGitHubServer();

            string build100 = CreateBuildDir("fsha_1.0.0", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("GOOD_EXE_100"),
                ["data.bin"] = GenerateDeterministicBytes(20, 65536 + 100)
            });
            string build101 = CreateBuildDir("fsha_1.0.1", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("NEW_EXE_101"),
                ["data.bin"] = GenerateDeterministicBytes(21, 65536 + 100)
            });

            (DeltaPackResult pack100, _) = PackAndRegister(server, build100, "1.0.0", null);
            (DeltaPackResult pack101, ReleaseManifest man101) = PackAndRegister(server, build101, "1.0.1", pack100.IndexFilePath);

            var config = new LauncherConfig { ReleaseApiBaseUrl = server.BaseUrl, InstallDirectory = installRoot };
            using var client = new GitHubReleaseClient(config);
            var updater = new AtomicGameUpdater(installRoot, client);

            server.SetLatest("1.0.0");
            Assert.That((await updater.EnsureUpToDateAsync()).Status, Is.EqualTo(UpdateOutcomeStatus.Installed));

            // Tamper the expected file SHA-256 inside ZSE_Chunks_1.0.1.json.gz while keeping valid chunk SHA-256s & valid index SHA-256
            Assert.That(DeltaChunkIndex.TryLoadFile(pack101.IndexFilePath, out DeltaChunkIndex? tamperedIndex, out _), Is.True);
            tamperedIndex!.Files.First(f => f.RelativePath == "data.bin").Sha256 = new string('f', 64);
            tamperedIndex.WriteGzipFile(pack101.IndexFilePath);
            man101.Delta!.IndexSha256 = ReleaseManifest.ComputeFileSha256Hex(pack101.IndexFilePath);
            man101.Delta.IndexSizeBytes = new FileInfo(pack101.IndexFilePath).Length;
            server.RegisterRelease("1.0.1", man101, pack101);
            server.SetLatest("1.0.1");

            UpdateOutcome failed = await updater.EnsureUpToDateAsync();
            Assert.That(failed.Status, Is.EqualTo(UpdateOutcomeStatus.Failed));
            Assert.That(failed.Message, Does.Contain("SHA-256"));
            Assert.That(failed.CanLaunchGame, Is.True);
            AssertDirectoriesByteIdentical(build100, updater.GameDirectory);
            Assert.That(new InstalledStateStore(installRoot).Load()?.Version, Is.EqualTo("1.0.0"));
        }

        [Test]
        public async Task DeltaUpdater_OfflineFallback_AllowsLaunchOfDeltaInstalledVersion()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_DeltaOffline");
            string build100 = CreateBuildDir("off_1.0.0", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("DELTA_OFFLINE_100"),
                ["data.bin"] = GenerateDeterministicBytes(33, 65536 + 50)
            });

            using (var server = new RangeMockGitHubServer())
            {
                PackAndRegister(server, build100, "1.0.0", null);
                server.SetLatest("1.0.0");
                var onlineCfg = new LauncherConfig { ReleaseApiBaseUrl = server.BaseUrl, InstallDirectory = installRoot };
                using var onlineClient = new GitHubReleaseClient(onlineCfg);
                var onlineUpdater = new AtomicGameUpdater(installRoot, onlineClient);
                Assert.That((await onlineUpdater.EnsureUpToDateAsync()).Status, Is.EqualTo(UpdateOutcomeStatus.Installed));
            }

            int deadPort = GetFreeTcpPort();
            var offlineCfg = new LauncherConfig { ReleaseApiBaseUrl = $"http://127.0.0.1:{deadPort}", InstallDirectory = installRoot };
            using var offlineClient = new GitHubReleaseClient(offlineCfg);
            var offlineUpdater = new AtomicGameUpdater(installRoot, offlineClient);

            UpdateOutcome outcome = await offlineUpdater.EnsureUpToDateAsync();
            Assert.That(outcome.Status, Is.EqualTo(UpdateOutcomeStatus.OfflineFallback));
            Assert.That(outcome.CanLaunchGame, Is.True);
            Assert.That(outcome.InstalledVersion, Is.EqualTo("1.0.0"));
        }

        [Test]
        public async Task DeltaUpdater_SwapFailureMidway_RollsBackDeletedReplacedAndNewFiles()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_DeltaRollback");
            using var server = new RangeMockGitHubServer();

            string build100 = CreateBuildDir("rb_1.0.0", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("STABLE_100"),
                ["replaced.dat"] = Encoding.UTF8.GetBytes("OLD_REPLACED_CONTENT"),
                ["deleted_in_101.dat"] = Encoding.UTF8.GetBytes("MUST_BE_RESTORED"),
                ["unchanged.dat"] = Encoding.UTF8.GetBytes("SAME_FOREVER")
            });
            string build101 = CreateBuildDir("rb_1.0.1", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("NEW_101"),
                ["replaced.dat"] = Encoding.UTF8.GetBytes("NEW_REPLACED_CONTENT"),
                ["added_in_101.dat"] = Encoding.UTF8.GetBytes("MUST_BE_REMOVED_ON_ROLLBACK"),
                ["unchanged.dat"] = Encoding.UTF8.GetBytes("SAME_FOREVER")
            });

            (DeltaPackResult pack100, _) = PackAndRegister(server, build100, "1.0.0", null);
            PackAndRegister(server, build101, "1.0.1", pack100.IndexFilePath);

            var config = new LauncherConfig { ReleaseApiBaseUrl = server.BaseUrl, InstallDirectory = installRoot };
            using var client = new GitHubReleaseClient(config);

            server.SetLatest("1.0.0");
            var goodUpdater = new AtomicGameUpdater(installRoot, client);
            Assert.That((await goodUpdater.EnsureUpToDateAsync()).Status, Is.EqualTo(UpdateOutcomeStatus.Installed));

            // Fail on the 5th File.Move (after deleting deleted_in_101.dat, backing up zse.exe & replaced.dat, and placing at least one new file!)
            int moveCounter = 0;
            var failingUpdater = new AtomicGameUpdater(
                installRoot,
                client,
                fileMoveOverride: (src, dst) =>
                {
                    moveCounter++;
                    if (moveCounter == 5)
                    {
                        throw new IOException("Simulated file lock mid-swap.");
                    }

                    File.Move(src, dst, overwrite: true);
                });

            server.SetLatest("1.0.1");
            UpdateOutcome failed = await failingUpdater.EnsureUpToDateAsync();
            Assert.That(failed.Status, Is.EqualTo(UpdateOutcomeStatus.Failed));
            Assert.That(failed.CanLaunchGame, Is.True);

            // Prove exact byte-for-byte rollback to v1.0.0!
            AssertDirectoriesByteIdentical(build100, failingUpdater.GameDirectory);
            Assert.That(File.Exists(Path.Combine(failingUpdater.GameDirectory, "added_in_101.dat")), Is.False);
            Assert.That(File.Exists(Path.Combine(failingUpdater.GameDirectory, "deleted_in_101.dat")), Is.True);
            Assert.That(new InstalledStateStore(installRoot).Load()?.Version, Is.EqualTo("1.0.0"));
        }

        [Test]
        public async Task DeltaUpdater_Server200OkFallback_SucceedsWithout206Support()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_200Fallback");
            using var server = new RangeMockGitHubServer { ForceFull200InsteadOf206 = true };

            string build100 = CreateBuildDir("fb_1.0.0", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("EXE_200_FALLBACK"),
                ["blob.bin"] = GenerateDeterministicBytes(77, 65536 * 3 + 100)
            });

            PackAndRegister(server, build100, "1.0.0", null);
            server.SetLatest("1.0.0");

            var config = new LauncherConfig { ReleaseApiBaseUrl = server.BaseUrl, InstallDirectory = installRoot };
            using var client = new GitHubReleaseClient(config);
            var updater = new AtomicGameUpdater(installRoot, client);

            UpdateOutcome outcome = await updater.EnsureUpToDateAsync();
            Assert.That(outcome.Status, Is.EqualTo(UpdateOutcomeStatus.Installed), outcome.Message);
            Assert.That(server.PartialContentResponseCount, Is.EqualTo(0));
            Assert.That(server.Full200FallbackResponseCount, Is.EqualTo(1));
            AssertDirectoriesByteIdentical(build100, updater.GameDirectory);
        }

        [Test]
        public async Task DeltaUpdater_PrivateRepoRedirectFlow_StripsAuthOnCdnRedirectAndPreservesRange()
        {
            string installRoot = Path.Combine(_tempRoot, "Install_PrivateRedirect");
            using var apiServer = new RangeMockGitHubServer { RequireBearerToken = "ghp_secret_test_token" };
            using var cdnServer = new RangeMockGitHubServer { RejectAuthorizationHeader = true };

            string build100 = CreateBuildDir("priv_1.0.0", new Dictionary<string, byte[]>
            {
                ["zse.exe"] = Encoding.UTF8.GetBytes("PRIVATE_EXE"),
                ["asset.bin"] = GenerateDeterministicBytes(55, 65536 * 2 + 42)
            });

            // Pack with cdnServer URLs, register on both servers, configure apiServer to redirect /api-assets/* -> cdnServer/assets/*
            (DeltaPackResult pack100, ReleaseManifest man100) = PackAndRegister(apiServer, build100, "1.0.0", null);
            cdnServer.RegisterAssetFile(pack100.PackFileName, pack100.PackFilePath);
            cdnServer.RegisterAssetFile(pack100.IndexFileName, pack100.IndexFilePath);
            cdnServer.RegisterAssetBytes("release_manifest.json", Encoding.UTF8.GetBytes(man100.Serialize()));
            apiServer.RedirectApiAssetsToBaseUrl = cdnServer.BaseUrl;
            apiServer.SetLatest("1.0.0");

            var config = new LauncherConfig
            {
                ReleaseApiBaseUrl = apiServer.BaseUrl,
                AuthToken = "ghp_secret_test_token",
                InstallDirectory = installRoot
            };
            using var client = new GitHubReleaseClient(config);
            var updater = new AtomicGameUpdater(installRoot, client);

            UpdateOutcome outcome = await updater.EnsureUpToDateAsync();
            Assert.That(outcome.Status, Is.EqualTo(UpdateOutcomeStatus.Installed), outcome.Message);
            AssertDirectoriesByteIdentical(build100, updater.GameDirectory);
            Assert.That(cdnServer.PartialContentResponseCount, Is.GreaterThan(0));
            Assert.That(cdnServer.AuthHeaderViolationCount, Is.EqualTo(0), "Bearer token MUST NOT leak to cross-origin CDN!");
        }

        [Test]
        public async Task LauncherSelfUpdater_SwapsBinary_PreventsLoop_HandlesShaMismatchAndRollback_AndCleansOld()
        {
            string dir = Path.Combine(_tempRoot, "SelfUpdate");
            Directory.CreateDirectory(dir);
            string exePath = Path.Combine(dir, "ZSE_Launcher.exe");
            byte[] oldBinary = Encoding.UTF8.GetBytes("LAUNCHER_BINARY_V1");
            byte[] newBinary = Encoding.UTF8.GetBytes("LAUNCHER_BINARY_V2");
            File.WriteAllBytes(exePath, oldBinary);

            string newSha = ReleaseManifest.ComputeBytesSha256Hex(newBinary);
            var manifest = new ReleaseManifest
            {
                SchemaVersion = 2,
                Version = "0.5.4",
                Delta = new DeltaManifestInfo
                {
                    IndexFileName = "ZSE_Chunks_0.5.4.json.gz",
                    IndexSha256 = new string('c', 64),
                    ChunkSizeBytes = 65536
                },
                Launcher = new LauncherManifestInfo
                {
                    Version = "0.5.4",
                    AssetName = "ZSE_Setup.exe",
                    DownloadUrl = "https://example.invalid/ZSE_Setup.exe",
                    SizeBytes = newBinary.Length,
                    Sha256 = newSha
                }
            };
            var release = new ResolvedReleaseInfo(manifest, string.Empty, false, "https://example.invalid/idx", false, manifest.Launcher.DownloadUrl, false);

            // 1. Loop guard: --skip-self-update skips without downloading
            int downloadCalls = 0;
            var guardUpdater = new LauncherSelfUpdater(
                (_, _, _, _, _) => { downloadCalls++; return Task.CompletedTask; });
            SelfUpdateResult skipped = await guardUpdater.TryApplySelfUpdateAsync(
                release, exePath, "0.5.3", new[] { "--no-launch", "--skip-self-update" });
            Assert.That(skipped.Status, Is.EqualTo(SelfUpdateStatus.SkippedByGuard));
            Assert.That(downloadCalls, Is.EqualTo(0));

            // 2. Corrupt download SHA-256 -> fails safely, current binary untouched
            var corruptUpdater = new LauncherSelfUpdater(
                (_, _, dest, _, _) => { File.WriteAllBytes(dest, Encoding.UTF8.GetBytes("TAMPERED")); return Task.CompletedTask; });
            SelfUpdateResult corruptRes = await corruptUpdater.TryApplySelfUpdateAsync(
                release, exePath, "0.5.3", new[] { "--no-launch" });
            Assert.That(corruptRes.Status, Is.EqualTo(SelfUpdateStatus.Failed));
            Assert.That(File.ReadAllBytes(exePath), Is.EqualTo(oldBinary));
            Assert.That(File.Exists(exePath + ".new"), Is.False);

            // 3. Failure on second move (.new -> exe) -> rolls back .old -> exe
            int moves = 0;
            var rollbackUpdater = new LauncherSelfUpdater(
                (_, _, dest, _, _) => { File.WriteAllBytes(dest, newBinary); return Task.CompletedTask; },
                moveFileOverride: (src, dst) =>
                {
                    moves++;
                    if (moves == 2) throw new IOException("Simulated swap lock");
                    File.Move(src, dst, overwrite: true);
                });
            SelfUpdateResult rbRes = await rollbackUpdater.TryApplySelfUpdateAsync(
                release, exePath, "0.5.3", new[] { "--no-launch" });
            Assert.That(rbRes.Status, Is.EqualTo(SelfUpdateStatus.Failed));
            Assert.That(File.ReadAllBytes(exePath), Is.EqualTo(oldBinary));

            // 4. Successful self-update -> .old created, new exe in place, restarted with original args + --skip-self-update
            string? launchedExe = null;
            IReadOnlyList<string>? launchedArgs = null;
            var okUpdater = new LauncherSelfUpdater(
                (_, _, dest, _, _) => { File.WriteAllBytes(dest, newBinary); return Task.CompletedTask; },
                startProcessOverride: (exe, args) => { launchedExe = exe; launchedArgs = args; });

            SelfUpdateResult okRes = await okUpdater.TryApplySelfUpdateAsync(
                release, exePath, "0.5.3", new[] { "--no-launch" });
            Assert.That(okRes.Status, Is.EqualTo(SelfUpdateStatus.RestartRequired));
            Assert.That(File.ReadAllBytes(exePath), Is.EqualTo(newBinary));
            Assert.That(File.Exists(exePath + ".old"), Is.True);
            Assert.That(launchedExe, Is.EqualTo(exePath));
            Assert.That(launchedArgs, Is.EquivalentTo(new[] { "--no-launch", "--skip-self-update" }));

            // 5. Next startup cleans up .old
            LauncherSelfUpdater.CleanupOldBinary(exePath);
            Assert.That(File.Exists(exePath + ".old"), Is.False);
            Assert.That(File.ReadAllBytes(exePath), Is.EqualTo(newBinary));
        }

        private string CreateBuildDir(string name, Dictionary<string, byte[]> files)
        {
            string dir = Path.Combine(_tempRoot, name);
            Directory.CreateDirectory(dir);
            foreach (KeyValuePair<string, byte[]> kv in files)
            {
                string full = SafeRelativePath.CombineUnderRootOrThrow(dir, kv.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllBytes(full, kv.Value);
            }

            return dir;
        }

        private (DeltaPackResult PackResult, ReleaseManifest Manifest) PackAndRegister(
            RangeMockGitHubServer server,
            string buildDir,
            string version,
            string? previousIndexPath)
        {
            string outDir = Path.Combine(_tempRoot, "release_" + version + "_" + Guid.NewGuid().ToString("N"));
            DeltaPackResult result = DeltaPacker.Pack(new DeltaPackOptions
            {
                InputDirectory = buildDir,
                OutputDirectory = outDir,
                Version = version,
                ReleaseTag = "v" + version,
                DownloadBaseUrl = server.BaseUrl + "/assets",
                PreviousIndexPath = previousIndexPath,
                FullBaseline = string.IsNullOrWhiteSpace(previousIndexPath)
            });

            var manifest = new ReleaseManifest
            {
                SchemaVersion = ReleaseManifest.CurrentSchemaVersion,
                Version = version,
                PublishedAtUtc = DateTime.UtcNow.ToString("O"),
                ExecutableRelativePath = "zse.exe",
                ReleaseNotes = $"Mock delta release {version}",
                Delta = new DeltaManifestInfo
                {
                    IndexFileName = result.IndexFileName,
                    IndexDownloadUrl = result.IndexDownloadUrl,
                    IndexSizeBytes = result.IndexSizeBytes,
                    IndexSha256 = result.IndexSha256,
                    ChunkSizeBytes = result.ChunkSizeBytes,
                    BaselineVersion = result.BaselineVersion
                }
            };

            server.RegisterRelease(version, manifest, result);
            return (result, manifest);
        }

        private static byte[] GenerateDeterministicBytes(int seed, int length)
        {
            var rng = new Random(seed);
            byte[] data = new byte[length];
            // Mix compressible patterns + pseudorandom blocks for realistic deflate behavior
            rng.NextBytes(data);
            for (int i = 0; i < length; i += 64)
            {
                for (int j = 0; j < 24 && i + j < length; j++)
                {
                    data[i + j] = (byte)((seed + j) & 0xFF);
                }
            }

            return data;
        }

        private static void AssertDirectoriesByteIdentical(string expectedDir, string actualDir)
        {
            var expectedFiles = Directory.EnumerateFiles(expectedDir, "*", SearchOption.AllDirectories)
                .Select(p => SafeRelativePath.NormalizeOrThrow(Path.GetRelativePath(expectedDir, p)))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var actualFiles = Directory.EnumerateFiles(actualDir, "*", SearchOption.AllDirectories)
                .Select(p => SafeRelativePath.NormalizeOrThrow(Path.GetRelativePath(actualDir, p)))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();

            Assert.That(actualFiles, Is.EqualTo(expectedFiles), "File lists do not match.");

            foreach (string rel in expectedFiles)
            {
                string expPath = SafeRelativePath.CombineUnderRootOrThrow(expectedDir, rel);
                string actPath = SafeRelativePath.CombineUnderRootOrThrow(actualDir, rel);
                string expSha = ReleaseManifest.ComputeFileSha256Hex(expPath);
                string actSha = ReleaseManifest.ComputeFileSha256Hex(actPath);
                Assert.That(actSha, Is.EqualTo(expSha), $"SHA-256 mismatch for '{rel}'.");
            }
        }

        private static int GetFreeTcpPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        internal sealed record RecordedRangeRequest(string AssetName, long Start, long End);

        internal sealed class RangeMockGitHubServer : IDisposable
        {
            private readonly HttpListener _listener = new HttpListener();
            private readonly CancellationTokenSource _cts = new CancellationTokenSource();
            private readonly Task _loopTask;
            private readonly ConcurrentDictionary<string, string> _assetFiles = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            private readonly ConcurrentDictionary<string, byte[]> _assetBytes = new ConcurrentDictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            private readonly ConcurrentDictionary<string, (ReleaseManifest Manifest, List<string> AssetNames)> _releases = new ConcurrentDictionary<string, (ReleaseManifest, List<string>)>(StringComparer.OrdinalIgnoreCase);
            private string _latestVersion = string.Empty;

            public string BaseUrl { get; }
            public bool ForceFull200InsteadOf206 { get; set; }
            public string? RequireBearerToken { get; set; }
            public bool RejectAuthorizationHeader { get; set; }
            public string? RedirectApiAssetsToBaseUrl { get; set; }

            public ConcurrentBag<RecordedRangeRequest> RangeRequests { get; } = new ConcurrentBag<RecordedRangeRequest>();
            private int _partialCount;
            private int _full200Count;
            private int _authViolationCount;

            public int PartialContentResponseCount => _partialCount;
            public int Full200FallbackResponseCount => _full200Count;
            public int AuthHeaderViolationCount => _authViolationCount;

            public RangeMockGitHubServer()
            {
                int port = GetFreeTcpPort();
                BaseUrl = $"http://127.0.0.1:{port}";
                _listener.Prefixes.Add(BaseUrl + "/");
                _listener.Start();
                _loopTask = Task.Run(() => ServeLoopAsync(_cts.Token));
            }

            public void ResetStats()
            {
                while (RangeRequests.TryTake(out _)) { }
                Interlocked.Exchange(ref _partialCount, 0);
                Interlocked.Exchange(ref _full200Count, 0);
                Interlocked.Exchange(ref _authViolationCount, 0);
            }

            public void RegisterAssetFile(string assetName, string filePath)
            {
                _assetFiles[assetName] = filePath;
            }

            public void RegisterAssetBytes(string assetName, byte[] data)
            {
                _assetBytes[assetName] = data;
            }

            public void RegisterRelease(string version, ReleaseManifest manifest, DeltaPackResult pack)
            {
                var names = new List<string> { "release_manifest.json", pack.IndexFileName };
                RegisterAssetFile(pack.IndexFileName, pack.IndexFilePath);
                if (!string.IsNullOrEmpty(pack.PackFileName) && File.Exists(pack.PackFilePath))
                {
                    names.Add(pack.PackFileName);
                    RegisterAssetFile(pack.PackFileName, pack.PackFilePath);
                }

                _releases[version] = (manifest, names);
            }

            public void SetLatest(string version)
            {
                _latestVersion = version;
                if (_releases.TryGetValue(version, out (ReleaseManifest Manifest, List<string> AssetNames) rel))
                {
                    RegisterAssetBytes("release_manifest.json", Encoding.UTF8.GetBytes(rel.Manifest.Serialize()));
                }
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

                    _ = Task.Run(() => HandleRequestAsync(ctx, ct), ct);
                }
            }

            private async Task HandleRequestAsync(HttpListenerContext ctx, CancellationToken ct)
            {
                try
                {
                    string? auth = ctx.Request.Headers["Authorization"];
                    if (RejectAuthorizationHeader && !string.IsNullOrEmpty(auth))
                    {
                        Interlocked.Increment(ref _authViolationCount);
                        ctx.Response.StatusCode = 400;
                        return;
                    }

                    if (!string.IsNullOrEmpty(RequireBearerToken) &&
                        !string.Equals(auth, "Bearer " + RequireBearerToken, StringComparison.Ordinal))
                    {
                        ctx.Response.StatusCode = 401;
                        return;
                    }

                    string path = ctx.Request.Url?.AbsolutePath ?? "/";

                    if (path.EndsWith("/releases/latest", StringComparison.OrdinalIgnoreCase) &&
                        _releases.TryGetValue(_latestVersion, out (ReleaseManifest Manifest, List<string> AssetNames) latestRel))
                    {
                        await WriteReleaseJsonAsync(ctx, latestRel.Manifest, latestRel.AssetNames, ct).ConfigureAwait(false);
                        return;
                    }

                    int tagsIdx = path.IndexOf("/releases/tags/", StringComparison.OrdinalIgnoreCase);
                    if (tagsIdx >= 0)
                    {
                        string tag = Uri.UnescapeDataString(path.Substring(tagsIdx + "/releases/tags/".Length)).TrimStart('v', 'V');
                        if (_releases.TryGetValue(tag, out (ReleaseManifest Manifest, List<string> AssetNames) tagRel))
                        {
                            await WriteReleaseJsonAsync(ctx, tagRel.Manifest, tagRel.AssetNames, ct).ConfigureAwait(false);
                            return;
                        }
                    }

                    if (path.StartsWith("/api-assets/", StringComparison.OrdinalIgnoreCase))
                    {
                        string assetName = Uri.UnescapeDataString(path.Substring("/api-assets/".Length));
                        if (!string.IsNullOrEmpty(RedirectApiAssetsToBaseUrl))
                        {
                            ctx.Response.StatusCode = 302;
                            ctx.Response.RedirectLocation = RedirectApiAssetsToBaseUrl.TrimEnd('/') + "/assets/" + Uri.EscapeDataString(assetName);
                            return;
                        }

                        await ServeAssetAsync(ctx, assetName, ct).ConfigureAwait(false);
                        return;
                    }

                    if (path.StartsWith("/assets/", StringComparison.OrdinalIgnoreCase))
                    {
                        string assetName = Uri.UnescapeDataString(path.Substring("/assets/".Length));
                        await ServeAssetAsync(ctx, assetName, ct).ConfigureAwait(false);
                        return;
                    }

                    ctx.Response.StatusCode = 404;
                }
                catch
                {
                    try { ctx.Response.StatusCode = 500; } catch { }
                }
                finally
                {
                    try { ctx.Response.Close(); } catch { }
                }
            }

            private async Task WriteReleaseJsonAsync(
                HttpListenerContext ctx,
                ReleaseManifest manifest,
                List<string> assetNames,
                CancellationToken ct)
            {
                bool includeApiUrl = !string.IsNullOrEmpty(RequireBearerToken) || !string.IsNullOrEmpty(RedirectApiAssetsToBaseUrl);
                var assetsPayload = assetNames.Select(name => includeApiUrl
                    ? (object)new
                    {
                        name,
                        url = BaseUrl + "/api-assets/" + Uri.EscapeDataString(name),
                        browser_download_url = BaseUrl + "/assets/" + Uri.EscapeDataString(name)
                    }
                    : new
                    {
                        name,
                        browser_download_url = BaseUrl + "/assets/" + Uri.EscapeDataString(name)
                    }).ToArray();

                var payload = new { tag_name = "v" + manifest.Version, assets = assetsPayload };
                byte[] jsonBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/json";
                ctx.Response.ContentLength64 = jsonBytes.Length;
                await ctx.Response.OutputStream.WriteAsync(jsonBytes, ct).ConfigureAwait(false);
            }

            private async Task ServeAssetAsync(HttpListenerContext ctx, string assetName, CancellationToken ct)
            {
                byte[]? data = null;
                if (_assetBytes.TryGetValue(assetName, out byte[]? mem))
                {
                    data = mem;
                }
                else if (_assetFiles.TryGetValue(assetName, out string? fp) && File.Exists(fp))
                {
                    data = await File.ReadAllBytesAsync(fp, ct).ConfigureAwait(false);
                }

                if (data == null)
                {
                    ctx.Response.StatusCode = 404;
                    return;
                }

                string? rangeHeader = ctx.Request.Headers["Range"];
                if (!string.IsNullOrWhiteSpace(rangeHeader) &&
                    rangeHeader.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
                {
                    string spec = rangeHeader.Substring("bytes=".Length).Trim();
                    string[] parts = spec.Split('-');
                    if (parts.Length == 2 &&
                        long.TryParse(parts[0], out long start) &&
                        long.TryParse(parts[1], out long end) &&
                        start >= 0 && end >= start && end < data.LongLength)
                    {
                        RangeRequests.Add(new RecordedRangeRequest(assetName, start, end));

                        if (ForceFull200InsteadOf206)
                        {
                            Interlocked.Increment(ref _full200Count);
                            ctx.Response.StatusCode = 200;
                            ctx.Response.ContentType = "application/octet-stream";
                            ctx.Response.ContentLength64 = data.Length;
                            await ctx.Response.OutputStream.WriteAsync(data, ct).ConfigureAwait(false);
                            return;
                        }

                        Interlocked.Increment(ref _partialCount);
                        int len = checked((int)(end - start + 1));
                        ctx.Response.StatusCode = 206;
                        ctx.Response.ContentType = "application/octet-stream";
                        ctx.Response.Headers["Accept-Ranges"] = "bytes";
                        ctx.Response.Headers["Content-Range"] = $"bytes {start}-{end}/{data.LongLength}";
                        ctx.Response.ContentLength64 = len;
                        await ctx.Response.OutputStream.WriteAsync(data.AsMemory(checked((int)start), len), ct).ConfigureAwait(false);
                        return;
                    }
                }

                ctx.Response.StatusCode = 200;
                ctx.Response.ContentType = "application/octet-stream";
                ctx.Response.Headers["Accept-Ranges"] = "bytes";
                ctx.Response.ContentLength64 = data.Length;
                await ctx.Response.OutputStream.WriteAsync(data, ct).ConfigureAwait(false);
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
