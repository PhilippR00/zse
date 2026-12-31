using System;
using System.Collections;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class OvernightQaRuntimePlayModeTests
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "ZSE_OvernightQA_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
            try
            {
                if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
                {
                    Directory.Delete(_tempDir, recursive: true);
                }
            }
            catch
            {
                // Ignore transient cleanup lock
            }
        }

        [UnityTest]
        public IEnumerator R4_03_RequestQuitApplication_WhileInRaid_PreservesSecureContainerItemsInSavedProfile()
        {
            ZseGameApp app = ZseGameApp.EnsureInstance();
            app.ConfigureIsolatedSaveStore(_tempDir, reloadCatalog: true);

            bool quitInvoked = false;
            app.QuitActionOverride = () => quitInvoked = true;

            app.Session.Profile.AddToStash("med_antidote", 1);
            var sel = new LoadoutSelection(
                takeSlot1: false, slot1WeaponId: "", slot1Attachments: WeaponAttachmentFlags.None,
                takeSlot2: false, slot2WeaponId: "", slot2Attachments: WeaponAttachmentFlags.None,
                ammoCount: 0, putAntidoteInSecureContainer: true, bandageCount: 0, medkitCount: 0, foodCount: 0, waterCount: 0);

            Assert.That(app.Session.TryStartRaid(sel), Is.True);
            Assert.That(app.Session.Phase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(app.Session.CurrentRaid.SecureGrid.GetCount("med_antidote"), Is.EqualTo(1));

            app.RequestQuitApplication();
            yield return null;

            Assert.That(quitInvoked, Is.True);
            Assert.That(app.Session.Phase, Is.Not.EqualTo(GameLoopPhase.InRaid));

            // Reload from disk and verify antidote survived inside Stash
            var store = new ProfileSaveStore(_tempDir);
            Assert.That(store.TryLoadCatalog(out ProfileCatalogState reloadedCatalog, out string err), Is.True, err);
            Assert.That(reloadedCatalog.ActiveProfile, Is.Not.Null);
            var restored = new PlayerProfileState(app.Session.Config);
            restored.RestoreFromSave(reloadedCatalog.ActiveProfile);
            Assert.That(restored.Stash.GetCount("med_antidote"), Is.GreaterThanOrEqualTo(1),
                "Quitting mid-raid must finalize as MIA so Secure Container items are never destroyed.");
        }

        [UnityTest]
        public IEnumerator R4_09_LockedCatalogFile_DoesNotThrowOnQuitOrBlockQuitCallback()
        {
            ZseGameApp app = ZseGameApp.EnsureInstance();
            app.ConfigureIsolatedSaveStore(_tempDir, reloadCatalog: true);

            bool quitInvoked = false;
            app.QuitActionOverride = () => quitInvoked = true;

            // Lock profiles_catalog.json exclusively so writing throws IOException
            string[] existingJson = Directory.GetFiles(_tempDir, "*.json", SearchOption.AllDirectories);
            Assert.That(existingJson.Length, Is.GreaterThan(0));
            string lockTarget = existingJson[0];

            LogAssert.ignoreFailingMessages = true;
            try
            {
                using (var fs = new FileStream(lockTarget, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    Assert.DoesNotThrow(() => app.RequestQuitApplication());
                }
            }
            finally
            {
                LogAssert.ignoreFailingMessages = false;
            }

            yield return null;
            Assert.That(quitInvoked, Is.True, "QuitActionOverride must still execute even when disk save fails.");
        }

        [UnityTest]
        public IEnumerator R1_04_And_R4_05_CoopHostLocksProgressionMidRaid_AndSplitsFromFullSecureAtomically()
        {
            var coordGo = new GameObject("OvernightQaCoordTest");
            RaidGameCoordinator coord = coordGo.AddComponent<RaidGameCoordinator>();
            yield return null;

            coord.InitializeCoopParticipantSystemForRaid();
            const ulong clientId = 42UL;

            coord.RegisterOrUpdateClientParticipantDualSlotOnHost(
                clientId,
                "Client42",
                "melee_crowbar",
                0,
                "gun_pistol_9mm",
                0,
                1,
                "",
                0,
                "ammo_9mm",
                20,
                bandageCount: 1,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                antidoteCountInSecure: 1,
                isInitialSync: true);

            Assert.That(coord.ParticipantSystem.TryGetParticipant(clientId, out CoopRaidParticipantState p), Is.True);

            // Fill SecureGrid to 3/3 entries: med_antidote(1), med_bandage(2), ammo_9mm(20)
            p.Loadout.SecureGrid.Clear();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            Assert.That(p.Loadout.SecureGrid.TryAutoAdd("med_antidote", 1, iCfg), Is.True);
            Assert.That(p.Loadout.SecureGrid.TryAutoAdd("med_bandage", 2, iCfg), Is.True);
            Assert.That(p.Loadout.SecureGrid.TryAutoAdd("ammo_9mm", 20, iCfg), Is.True);
            Assert.That(p.Loadout.SecureGrid.EntryCount, Is.EqualTo(3));

            int bpBefore = p.Loadout.BackpackGrid.GetCount("ammo_9mm");

            // R4-05: Cross-grid split 10 ammo_9mm out of full 3/3 SecureGrid into BackpackGrid atomically
            coord.ApplyClientInventorySplitOnHost(clientId, "ammo_9mm", 10, inSecure: true, targetInSecure: false);

            Assert.That(p.Loadout.SecureGrid.GetCount("ammo_9mm"), Is.EqualTo(10),
                "Atomic cross-grid split must leave 10 rounds safely inside SecureGrid.");
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(bpBefore + 10),
                "Atomic cross-grid split must place exactly 10 rounds into BackpackGrid.");

            // R1-04: Because client has now interacted/entered loot, mid-raid progression RPC must be rejected
            float maxHpBefore = p.MaxHealth;
            coord.ApplyClientProgressionOnHost(clientId, "skill_vitality:5", "", false);
            Assert.That(p.MaxHealth, Is.EqualTo(maxHpBefore).Within(0.01f),
                "Mid-raid progression RPC must not alter MaxHealth/Health after combat/loot.");

            UnityEngine.Object.Destroy(coordGo);
            yield return null;
        }

        [UnityTest]
        public IEnumerator R6_02_RaidGameCoordinator_OnDestroy_UnsubscribesFromZseGameAppSettingsChanged()
        {
            ZseGameApp app = ZseGameApp.EnsureInstance();
            app.ConfigureIsolatedSaveStore(_tempDir, reloadCatalog: true);

            var coordGo = new GameObject("OvernightQaLeakTestCoord");
            RaidGameCoordinator coord = coordGo.AddComponent<RaidGameCoordinator>();
            yield return null;

            // Trigger EnsureGameSettingsSubscription via reflection so it binds to ZseGameApp.SettingsChanged
            MethodInfo ensureSub = typeof(RaidGameCoordinator).GetMethod("EnsureGameSettingsSubscription", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(ensureSub, Is.Not.Null);
            ensureSub.Invoke(coord, null);

            UnityEngine.Object.Destroy(coordGo);
            yield return null;

            FieldInfo evtField = typeof(ZseGameApp).GetField("SettingsChanged", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(evtField, Is.Not.Null);
            var del = evtField.GetValue(app) as Delegate;
            if (del != null)
            {
                Delegate[] list = del.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    Assert.That(ReferenceEquals(list[i].Target, coord), Is.False,
                        "Destroyed RaidGameCoordinator must not remain subscribed to ZseGameApp.SettingsChanged.");
                }
            }
        }
    }
}
