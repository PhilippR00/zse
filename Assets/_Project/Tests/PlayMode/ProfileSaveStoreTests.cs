using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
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

        [UnityTest]
        public IEnumerator Issue40_CreateSecondProfile_KeepsFirstProfileSelectableViaLadenButtonAndWholeCard()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Project/Scenes/Hub_Bunker.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempDir, reloadCatalog: true);
            sceneCtrl.PushStateToUi();
            yield return null;

            TextField nameInput = ui.Root.Q<TextField>("profile-name-input");
            Button createBtn = ui.Root.Q<Button>("profile-create-button");
            Assert.That(nameInput, Is.Not.Null);
            Assert.That(createBtn, Is.Not.Null);

            nameInput.value = "Tester";
            Submit(createBtn);
            yield return null;
            string testerId = app.ActiveProfile.ProfileId;
            int testerStartCredits = app.Session.Profile.Credits;

            // Unflushed live progress of the first profile must survive creating a second profile.
            app.Session.Profile.AddCredits(321);

            nameInput.value = "Drakton";
            Submit(createBtn);
            yield return null;
            string draktonId = app.ActiveProfile.ProfileId;
            Assert.That(app.ActiveProfile.DisplayName, Is.EqualTo("Drakton"));
            Assert.That(app.Catalog.Profiles.Count, Is.EqualTo(2));

            // Both cards are rendered; the previously active profile is selectable (LADEN enabled), the new one shows GELADEN.
            Button selectTester = ui.Root.Q<Button>("profile-select-" + testerId);
            Button selectDrakton = ui.Root.Q<Button>("profile-select-" + draktonId);
            Assert.That(selectTester, Is.Not.Null, "Previous profile card must remain in the list.");
            Assert.That(selectTester.enabledSelf, Is.True, "LADEN of the previous profile must stay enabled.");
            Assert.That(selectTester.text, Is.EqualTo("LADEN"));
            Assert.That(selectDrakton.enabledSelf, Is.False);

            // 1. LADEN button switches back to the first profile and keeps its progress.
            Submit(selectTester);
            yield return null;
            Assert.That(app.ActiveProfile.ProfileId, Is.EqualTo(testerId));
            Assert.That(app.Session.Profile.Credits, Is.EqualTo(testerStartCredits + 321));

            // 2. Clicking anywhere on an inactive profile card selects it as well.
            VisualElement draktonCard = ui.Root.Q<VisualElement>("profile-card-" + draktonId);
            Assert.That(draktonCard, Is.Not.Null);
            using (var click = ClickEvent.GetPooled())
            {
                click.target = draktonCard;
                draktonCard.SendEvent(click);
            }
            yield return null;
            Assert.That(app.ActiveProfile.ProfileId, Is.EqualTo(draktonId));

            // 3. Repeated switching never loses a profile; disk catalog holds both.
            Submit(ui.Root.Q<Button>("profile-select-" + testerId));
            yield return null;
            Assert.That(app.ActiveProfile.ProfileId, Is.EqualTo(testerId));
            ProfileCatalogState onDisk = new ProfileSaveStore(_tempDir).LoadCatalog();
            Assert.That(onDisk.Profiles.Count, Is.EqualTo(2));
            Assert.That(onDisk.ActiveProfileId, Is.EqualTo(testerId));
            Assert.That(onDisk.FindById(testerId).Credits, Is.EqualTo(testerStartCredits + 321));
#else
            yield return null;
#endif
        }

        private static void Submit(Button button)
        {
            Assert.That(button, Is.Not.Null, "Attempted to click a null UI Toolkit Button.");
            using (var evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = button;
                button.SendEvent(evt);
            }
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
