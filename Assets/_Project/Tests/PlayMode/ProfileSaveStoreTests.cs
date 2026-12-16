using System;
using System.IO;
using NUnit.Framework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class ProfileSaveStoreTests
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "zse_savestore_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
            {
                try
                {
                    Directory.Delete(_tempDir, recursive: true);
                }
                catch (IOException)
                {
                    // Ignore transient OS temp lock
                }
            }
        }

        [Test]
        public void SaveCatalog_CreatesBackupAndRecoversWhenPrimaryCatalogCorrupted()
        {
            var store = new ProfileSaveStore(_tempDir);
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord p1 = catalog.CreateProfile("DRAKTON", ItemsAndLoadoutsConfig.Default(), DateTime.UtcNow);
            p1.Credits = 1234;
            store.SaveCatalog(catalog);

            // Second save triggers File.Replace -> generates catalog.json.bak
            p1.Credits = 2500;
            store.SaveCatalog(catalog);
            Assert.That(File.Exists(store.CatalogFilePath + ".bak"), Is.True);

            // Corrupt primary catalog.json -> LoadCatalog must recover cleanly via .bak!
            File.WriteAllText(store.CatalogFilePath, "{ CORRUPT_JSON_TRUNCATED");
            ProfileCatalogState recovered = store.LoadCatalog();
            Assert.That(recovered.Profiles.Count, Is.EqualTo(1));
            Assert.That(recovered.Profiles[0].DisplayName, Is.EqualTo("DRAKTON"));
            Assert.That(recovered.Profiles[0].Credits, Is.GreaterThanOrEqualTo(1234));
        }

        [Test]
        public void SaveCatalog_RecoversFromProfileFilesWhenCatalogAndBackupMissing()
        {
            var store = new ProfileSaveStore(_tempDir);
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord p = catalog.CreateProfile("VIKTOR", ItemsAndLoadoutsConfig.Default(), DateTime.UtcNow);
            p.Xp = 777;
            store.SaveCatalog(catalog);

            File.Delete(store.CatalogFilePath);
            if (File.Exists(store.CatalogFilePath + ".bak"))
            {
                File.Delete(store.CatalogFilePath + ".bak");
            }

            ProfileCatalogState recovered = store.LoadCatalog();
            Assert.That(recovered.Profiles.Count, Is.EqualTo(1));
            Assert.That(recovered.Profiles[0].DisplayName, Is.EqualTo("VIKTOR"));
            Assert.That(recovered.Profiles[0].Xp, Is.EqualTo(777));
        }

        [Test]
        public void GetProfileFilePath_EscapesWindowsReservedDeviceNamesAndPathTraversal()
        {
            var store = new ProfileSaveStore(_tempDir);

            string conPath = Path.GetFileNameWithoutExtension(store.GetProfileFilePath("CON"));
            string nulPath = Path.GetFileNameWithoutExtension(store.GetProfileFilePath("nul"));
            string com1Path = Path.GetFileNameWithoutExtension(store.GetProfileFilePath("COM1"));
            string traversalPath = store.GetProfileFilePath("../../etc/passwd");

            Assert.That(conPath, Is.Not.EqualTo("CON").IgnoreCase);
            Assert.That(nulPath, Is.Not.EqualTo("nul").IgnoreCase);
            Assert.That(com1Path, Is.Not.EqualTo("COM1").IgnoreCase);
            Assert.That(Path.GetFullPath(traversalPath).StartsWith(Path.GetFullPath(store.ProfilesDirectoryPath), StringComparison.OrdinalIgnoreCase), Is.True);
        }
    }
}
