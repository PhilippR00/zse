using System;
using System.Collections;
using System.Collections.Generic;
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

        private static ZseGameApp CreateIsolatedApp(string tempDir)
        {
            ZseGameApp.DestroySingletonForTests();
            var go = new GameObject("ZseGameApp_OvernightQa");
            ZseGameApp app = go.AddComponent<ZseGameApp>();
            app.ConfigureIsolatedSaveStore(tempDir, reloadCatalog: true);
            app.CreateProfile("QaSurvivor");
            return app;
        }

        [Test]
        public void R1_09_R2_04_R6_05_GameRuntime_HasZeroPrivateStaticReadonlyReferenceFields()
        {
            Assembly runtimeAsm = typeof(RaidGameCoordinator).Assembly;
            var violations = new List<string>();
            Type[] types = runtimeAsm.GetTypes();
            for (int i = 0; i < types.Length; i++)
            {
                Type t = types[i];
                if (t.IsNestedPrivate || t.Name.StartsWith("<", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!typeof(MonoBehaviour).IsAssignableFrom(t))
                {
                    continue;
                }

                FieldInfo[] fields = t.GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int f = 0; f < fields.Length; f++)
                {
                    FieldInfo fi = fields[f];
                    if (!fi.IsInitOnly || !fi.IsPrivate || fi.Name.StartsWith("__autoCleanup_", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    Type ft = fi.FieldType;
                    if (ft.IsValueType || ft == typeof(string) || ft.Name.StartsWith("<", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    violations.Add($"{t.Name}.{fi.Name} ({ft.Name})");
                }
            }

            Assert.That(violations, Is.Empty,
                "MonoBehaviours in ZSE.Game.Runtime must not declare private static readonly reference-type fields (UAL0010/UAL0013): " +
                string.Join(", ", violations));
        }

        [Test]
        public void R2_06_OutdoorGroundWhitelist_AcceptsAllCompiledMapGroundColliderNames()
        {
            string[] expectedGroundNames =
            {
                "PavedZone_Center_3D",
                "Roads_Asphalt_3D",
                "Roads_Cobble_3D",
                "Alleys_Cobble_3D",
                "Alleys_3D",
                "Railyard_BallastBed_3D",
                "BridgeDeck_01",
                "BridgeRamp_01",
                "HelipadDeck_Klinik",
                "HelipadRamp_Klinik",
                "Sidewalks_3D",
                "Plazas_Cobble_3D",
                "Driveways_Pavers_3D",
                "Walkways_Pavers_3D"
            };

            for (int i = 0; i < expectedGroundNames.Length; i++)
            {
                string name = expectedGroundNames[i];
                Assert.That(EnemySpawnClearance.IsGroundLikeName(name), Is.True,
                    $"EnemySpawnClearance.IsGroundLikeName must accept '{name}'.");

                var go = new GameObject(name);
                try
                {
                    BoxCollider col = go.AddComponent<BoxCollider>();
                    Assert.That(LargeMapWorldRuntime.IsValidOutdoorGroundCollider(col), Is.True,
                        $"LargeMapWorldRuntime.IsValidOutdoorGroundCollider must accept '{name}'.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(go);
                }
            }
        }

        [Test]
        public void R2_08_RaiderOutpostRuntime_DetectsPoiV6DoorsInKeepOutZones()
        {
            var building = new GameObject("TestPoiV6Building");
            try
            {
                building.transform.position = Vector3.zero;
                var poiDoor = new GameObject("PoiDoor_F0_Front_Single");
                poiDoor.transform.SetParent(building.transform, false);
                poiDoor.transform.localPosition = new Vector3(0f, 1.1f, 0f);
                BoxCollider col = poiDoor.AddComponent<BoxCollider>();
                col.size = new Vector3(1.1f, 2.2f, 0.2f);

                bool clearRightInDoorway = RaiderOutpostRuntime.IsInteriorChestSpotClearOfDoorways(
                    new Vector3(0f, 0f, 0.2f),
                    Quaternion.identity,
                    building.transform);
                bool clearFarFromDoorway = RaiderOutpostRuntime.IsInteriorChestSpotClearOfDoorways(
                    new Vector3(5f, 0f, 5f),
                    Quaternion.identity,
                    building.transform);

                Assert.That(clearRightInDoorway, Is.False, "Chest spot right inside PoiDoor_* doorway must be rejected.");
                Assert.That(clearFarFromDoorway, Is.True, "Chest spot far from PoiDoor_* doorway should be allowed.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(building);
            }
        }

        [UnityTest]
        public IEnumerator R4_03_RequestQuitApplication_WhileInRaid_PreservesSecureContainerItemsInSavedProfile()
        {
            ZseGameApp app = CreateIsolatedApp(_tempDir);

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
            ProfileCatalogState reloadedCatalog = store.LoadCatalog();
            Assert.That(reloadedCatalog, Is.Not.Null);
            Assert.That(reloadedCatalog.ActiveProfile, Is.Not.Null);
            var restored = new PlayerProfileState(app.Session.Config);
            restored.RestoreFromSave(reloadedCatalog.ActiveProfile);
            Assert.That(restored.Stash.GetCount("med_antidote"), Is.GreaterThanOrEqualTo(1),
                "Quitting mid-raid must finalize as MIA so Secure Container items are never destroyed.");
        }

        [UnityTest]
        public IEnumerator R4_09_LockedCatalogFile_DoesNotThrowOnQuitOrBlockQuitCallback()
        {
            ZseGameApp app = CreateIsolatedApp(_tempDir);

            bool quitInvoked = false;
            app.QuitActionOverride = () => quitInvoked = true;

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

            p.Loadout.SecureGrid.Clear();
            ItemsAndLoadoutsConfig iCfg = ItemsAndLoadoutsConfig.Default();
            Assert.That(p.Loadout.SecureGrid.TryAutoAdd("med_antidote", 1, iCfg), Is.True);
            Assert.That(p.Loadout.SecureGrid.TryAutoAdd("med_bandage", 2, iCfg), Is.True);
            Assert.That(p.Loadout.SecureGrid.TryAutoAdd("ammo_9mm", 20, iCfg), Is.True);
            Assert.That(p.Loadout.SecureGrid.EntryCount, Is.EqualTo(3));

            int bpBefore = p.Loadout.BackpackGrid.GetCount("ammo_9mm");

            coord.ApplyClientInventorySplitOnHost(clientId, "ammo_9mm", 10, inSecure: true, targetInSecure: false);

            Assert.That(p.Loadout.SecureGrid.GetCount("ammo_9mm"), Is.EqualTo(10),
                "Atomic cross-grid split must leave 10 rounds safely inside SecureGrid.");
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(bpBefore + 10),
                "Atomic cross-grid split must place exactly 10 rounds into BackpackGrid.");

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
            ZseGameApp app = CreateIsolatedApp(_tempDir);

            var coordGo = new GameObject("OvernightQaLeakTestCoord");
            RaidGameCoordinator coord = coordGo.AddComponent<RaidGameCoordinator>();
            yield return null;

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

        [UnityTest]
        public IEnumerator R1_07_DualFirearm_OptimisticClientSlotSwitch_DoesNotSnapBackOnStaleHostSnapshot()
        {
            var go = new GameObject("OvernightQaCombatBridgeTest");
            PlayerCombatBridge bridge = go.AddComponent<PlayerCombatBridge>();
            yield return null;

            // Simulate pending optimistic client weapon switch to slot index 1 (second firearm)
            FieldInfo hasPending = typeof(PlayerCombatBridge).GetField("_hasPendingClientWeaponSwitch", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo pendingIdx = typeof(PlayerCombatBridge).GetField("_pendingClientSlotIndex", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo deadline = typeof(PlayerCombatBridge).GetField("_pendingClientWeaponSwitchDeadline", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(hasPending, Is.Not.Null);
            Assert.That(pendingIdx, Is.Not.Null);
            Assert.That(deadline, Is.Not.Null);

            hasPending.SetValue(bridge, true);
            pendingIdx.SetValue(bridge, (byte)1);
            deadline.SetValue(bridge, Time.unscaledTime + 1.0f);

            // Stale host snapshot with slot 0 must NOT snap back to 0!
            Assert.That(bridge.ResolveEffectiveReplicatedSlotIndex(0), Is.EqualTo((byte)1));
            // Confirming host snapshot with slot 1 clears pending and returns 1
            Assert.That(bridge.ResolveEffectiveReplicatedSlotIndex(1), Is.EqualTo((byte)1));
            Assert.That((bool)hasPending.GetValue(bridge), Is.False);

            UnityEngine.Object.Destroy(go);
            yield return null;
        }

        [Test]
        public void MS2_04_PoiV6FloorAndWallColliderNames_AreRecognizedByClearanceHelpers()
        {
            Assert.That(EnemySpawnClearance.IsFloorTileOrCombinedShellName("V6_Floor_Col"), Is.True);
            Assert.That(EnemySpawnClearance.IsFloorTileOrCombinedShellName("V6_Floor_Skybridge_Col"), Is.True);

            Assert.That(EnemySpawnClearance.IsWallOrCombinedWallName("V6_ExtWall_Col", out bool isExt), Is.True);
            Assert.That(isExt, Is.True);

            Assert.That(EnemySpawnClearance.IsWallOrCombinedWallName("V6_IntWall_Col", out bool isExtInt), Is.True);
            Assert.That(isExtInt, Is.False);
        }

        [Test]
        public void MS3_06_ProfileSaveStore_DeleteRemovesBak_AndRecoveryScansOrphanBak()
        {
            var store = new ProfileSaveStore(_tempDir);
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord p1 = catalog.CreateProfile("SurvivorOne", ItemsAndLoadoutsConfig.Default(), DateTime.UtcNow);
            store.SaveCatalog(catalog);
            // Save twice so .bak exists
            store.SaveCatalog(catalog);

            string p1Path = store.GetProfileFilePath(p1.ProfileId);
            string p1Bak = p1Path + ".bak";
            Assert.That(File.Exists(p1Bak), Is.True);

            // Delete must remove BOTH .json and .json.bak
            Assert.That(store.DeleteProfile(p1.ProfileId), Is.True);
            Assert.That(File.Exists(p1Path), Is.False);
            Assert.That(File.Exists(p1Bak), Is.False);

            // Orphan .json.bak recovery when catalog & primary .json are lost
            catalog = store.LoadCatalog();
            ProfileSaveRecord p2 = catalog.CreateProfile("SurvivorTwo", ItemsAndLoadoutsConfig.Default(), DateTime.UtcNow);
            store.SaveCatalog(catalog);
            store.SaveCatalog(catalog);
            string p2Path = store.GetProfileFilePath(p2.ProfileId);
            string p2Bak = p2Path + ".bak";
            Assert.That(File.Exists(p2Bak), Is.True);

            File.Delete(store.CatalogFilePath);
            if (File.Exists(store.CatalogFilePath + ".bak")) File.Delete(store.CatalogFilePath + ".bak");
            File.Delete(p2Path);

            ProfileCatalogState recovered = store.LoadCatalog();
            Assert.That(recovered.Profiles.Count, Is.EqualTo(1));
            Assert.That(recovered.Profiles[0].ProfileId, Is.EqualTo(p2.ProfileId));
        }

        [UnityTest]
        public IEnumerator MS3_04_ZseGameApp_BlocksSectorAndLoadoutEditsWhileInRaid()
        {
            ZseGameApp app = CreateIsolatedApp(_tempDir);
            string originalSector = app.SelectedSectorId;
            LoadoutSelection originalLoadout = app.SelectedLoadout;

            Assert.That(app.Session.TryStartRaid(originalLoadout), Is.True);
            Assert.That(app.Session.Phase, Is.EqualTo(GameLoopPhase.InRaid));

            // Attempting to change sector or loadout while InRaid must be ignored
            Assert.That(app.SelectSector("sector_02"), Is.False);
            Assert.That(app.SelectedSectorId, Is.EqualTo(originalSector));

            var mutated = new LoadoutSelection(false, "", WeaponAttachmentFlags.None, false, "", WeaponAttachmentFlags.None, 99, false, 9, 9, 9, 9);
            app.UpdateSelectedLoadout(mutated);
            Assert.That(app.SelectedLoadout.AmmoCount, Is.EqualTo(originalLoadout.AmmoCount));
            yield return null;
        }

        [UnityTest]
        public IEnumerator R6_07_FpWeaponArmsController_HasPostCameraExecutionOrder_AndSolvesOncePerSteadyFrame()
        {
            DefaultExecutionOrder orderAttr = (DefaultExecutionOrder)Attribute.GetCustomAttribute(
                typeof(FpWeaponArmsController), typeof(DefaultExecutionOrder));
            Assert.That(orderAttr, Is.Not.Null, "FpWeaponArmsController must declare [DefaultExecutionOrder] after camera LateUpdate.");
            Assert.That(orderAttr.order, Is.GreaterThan(0), "FpWeaponArmsController execution order must run after default (0) controllers.");

#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            UnityEngine.SceneManagement.SceneManager.LoadScene("Map01_Lindenstrasse", UnityEngine.SceneManagement.LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;

            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(combat, Is.Not.Null);
            combat.EquipWeaponsAndAttachments("melee_crowbar", "gun_carbine_556", WeaponAttachmentFlags.None, totalAmmo: 30, switchToFirearm: true);
            yield return null;

            FpWeaponArmsController arms = combat.FpArmsController;
            Assert.That(arms, Is.Not.Null);
            Assert.That(arms.HasValidRig, Is.True);
            Assert.That(arms.IsArmsVisible, Is.True);

            int solvesBefore = arms.SolveCount;
            const int steadyFrames = 5;
            for (int f = 0; f < steadyFrames; f++)
            {
                yield return null;
            }

            int solvesDelta = arms.SolveCount - solvesBefore;
            Assert.That(solvesDelta, Is.InRange(steadyFrames, steadyFrames + 1),
                $"R6-07: Expected ~1 SolveArmsNow() per steady frame ({steadyFrames} frames), got {solvesDelta} (was 2-3x/frame before fix).");
        }
    }
}
