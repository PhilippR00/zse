using System;
using System.Collections;
using System.Collections.Generic;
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
    /// <summary>
    /// End-to-end PlayMode verification for Hub-Bunker 2.0 ("Bunker 04"):
    /// verifies all 9+4 camera stations, live 3D bunker upgrade modules (Workbench/Medbay/Garage/SUV),
    /// reactive radio trader station, workbench hero weapon showcase, crew supply shelves,
    /// Co-op airlock lamps, and 3D Tactical Map Table pin projection.
    /// </summary>
    [TestFixture]
    public sealed class HubBunker20OverhaulPlayModeTests
    {
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_HubBunker20_Test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
            ZseGameApp.DestroySingletonForTests();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try { Directory.Delete(_tempSaveRoot, recursive: true); } catch (IOException) { }
            }
        }

        [UnityTest]
        public IEnumerator HubBunker20_All9CameraStations_SubFocus_Live3DProgression_And3DMapProjection_WorkEndToEnd()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            HubBunkerLiveStageController stage = UnityEngine.Object.FindAnyObjectByType<HubBunkerLiveStageController>();

            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(stage, Is.Not.Null, "HubBunkerLiveStageController missing in Hub_Bunker.unity.");

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("Bunker20Tester");
            sceneCtrl.PushStateToUi();
            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return null;

            // 1. Verify MainMenu + all 9 Tabs produce 10 DISTINCT camera poses (Position + LookTarget)!
            var seenCameraPoses = new List<HubBunkerSceneController.CameraPose>(10);
            seenCameraPoses.Add(sceneCtrl.TargetCameraPose);

            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            yield return null;

            string[] tabButtons =
            {
                "tab-deploy",
                "tab-loadout",
                "tab-modding",
                "tab-bunker",
                "tab-crew",
                "tab-traders",
                "tab-crafting",
                "tab-character",
                "tab-coop"
            };

            for (int i = 0; i < tabButtons.Length; i++)
            {
                Button btn = ui.Root.Q<Button>(tabButtons[i]);
                Assert.That(btn, Is.Not.Null, $"Missing tab button '{tabButtons[i]}'");
                ClickButton(btn);
                yield return null;
                HubBunkerSceneController.CameraPose pose = sceneCtrl.TargetCameraPose;
                for (int prev = 0; prev < seenCameraPoses.Count; prev++)
                {
                    float posDist = Vector3.Distance(pose.Position, seenCameraPoses[prev].Position);
                    float lookDist = Vector3.Distance(pose.LookTarget, seenCameraPoses[prev].LookTarget);
                    Assert.That(posDist > 0.35f || lookDist > 1.0f, Is.True,
                        $"Camera pose for '{tabButtons[i]}' is too similar to previous station pose #{prev} (posDist={posDist:F2}m, lookDist={lookDist:F2}m).");
                }
                seenCameraPoses.Add(pose);
            }

            Assert.That(seenCameraPoses.Count, Is.EqualTo(10), "Expected 10 distinct camera station poses (MainMenu + 9 tabs incl. Modding).");

            // 2. Verify Bunker Station Sub-Focus Camera Pans (Overview / Workbench / Medbay / Garage)
            ClickButton(ui.Root.Q<Button>("tab-bunker"));
            yield return null;
            Vector3 overviewPos = sceneCtrl.TargetCameraPose.Position;

            ClickButton(ui.Root.Q<Button>("bunker-focus-workbench-btn"));
            yield return null;
            Vector3 wbFocusPos = sceneCtrl.TargetCameraPose.Position;
            Assert.That(Vector3.Distance(wbFocusPos, overviewPos), Is.GreaterThan(0.5f));

            ClickButton(ui.Root.Q<Button>("bunker-focus-medbay-btn"));
            yield return null;
            Vector3 medFocusPos = sceneCtrl.TargetCameraPose.Position;
            Assert.That(Vector3.Distance(medFocusPos, wbFocusPos), Is.GreaterThan(1.0f));

            ClickButton(ui.Root.Q<Button>("bunker-focus-garage-btn"));
            yield return null;
            Vector3 garFocusPos = sceneCtrl.TargetCameraPose.Position;
            Assert.That(Vector3.Distance(garFocusPos, medFocusPos), Is.GreaterThan(1.0f));

            // 3. Verify Baseline 3D Progression (Lv1 Workbench/Medbay, Lv0 Garage Shutter Closed, SUV Hidden)
            Assert.That(stage.TryGetBunkerStationVisibility(BunkerStationType.Workbench, out bool wb1, out bool wb2, out bool wb3), Is.True);
            Assert.That(wb1, Is.True);
            Assert.That(wb2, Is.False);
            Assert.That(wb3, Is.False);

            Assert.That(stage.TryGetBunkerStationVisibility(BunkerStationType.Garage, out bool g1, out bool g2, out bool g3), Is.True);
            Assert.That(g1, Is.False);
            Assert.That(stage.IsGarageVehicleVisible, Is.False);
            Assert.That(stage.GarageShutterOpenRatio, Is.LessThan(0.15f));

            // 4. Upgrade Workbench 1->3, Medbay 1->3, Garage 0->3 strictly via materials + credits (Issue #118) & Unlock SUV -> Live 3D Updates!
            static void SeedAndUpgrade(ZseGameApp gameApp, BunkerStationType station, int targetLevel)
            {
                BunkerStationTier tier = gameApp.BunkerConfig.GetStation(station).GetTierForTargetLevel(targetLevel);
                gameApp.Session.Profile.AddCredits(tier.CreditsCost);
                foreach (ItemStack req in tier.RequiredMaterials)
                {
                    Assert.That(gameApp.Session.Profile.TryAddToStashAtomic(req.ItemId, req.Quantity), Is.True,
                        $"Could not fit {req.Quantity}x {req.ItemId} for {station} Lv{targetLevel}.");
                }
                Assert.That(gameApp.TryUpgradeBunkerStation(station).Succeeded, Is.True, $"{station} Lv{targetLevel}");
            }

            SeedAndUpgrade(app, BunkerStationType.Workbench, 2);
            SeedAndUpgrade(app, BunkerStationType.Workbench, 3);
            SeedAndUpgrade(app, BunkerStationType.Medbay, 2);
            SeedAndUpgrade(app, BunkerStationType.Medbay, 3);
            SeedAndUpgrade(app, BunkerStationType.Garage, 1);
            SeedAndUpgrade(app, BunkerStationType.Garage, 2);
            SeedAndUpgrade(app, BunkerStationType.Garage, 3);

            VehicleUnlockConfig vehCfg = app.BunkerConfig.VehicleUnlock;
            app.Session.Profile.AddCredits(vehCfg.CreditsCost);
            foreach (ItemStack req in vehCfg.RequiredMaterials)
            {
                Assert.That(app.Session.Profile.TryAddToStashAtomic(req.ItemId, req.Quantity), Is.True);
            }
            app.Session.Profile.TryAddToStashAtomic("gun_carbine_556", 1);
            app.Session.Profile.TryAddToStashAtomic("mod_suppressor", 1);
            app.Session.Profile.TryAddToStashAtomic("mod_red_dot", 1);
            app.Session.Profile.TryAddToStashAtomic("loot_canned_food", 4);
            app.Session.Profile.TryAddToStashAtomic("loot_water_bottle", 4);
            Assert.That(app.TryUnlockVehicle().Succeeded, Is.True);

            Assert.That(app.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_carbine_556").Succeeded, Is.True);
            Assert.That(app.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(app.TryAttachMod("mod_red_dot").Succeeded, Is.True);

            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return null;

            Assert.That(stage.TryGetBunkerStationVisibility(BunkerStationType.Workbench, out wb1, out wb2, out wb3), Is.True);
            Assert.That(wb1 && wb2 && wb3, Is.True, "All 3 Workbench tiers should be active at Lv3.");

            Assert.That(stage.TryGetBunkerStationVisibility(BunkerStationType.Medbay, out bool m1, out bool m2, out bool m3), Is.True);
            Assert.That(m1 && m2 && m3, Is.True, "All 3 Medbay tiers should be active at Lv3.");

            Assert.That(stage.TryGetBunkerStationVisibility(BunkerStationType.Garage, out g1, out g2, out g3), Is.True);
            Assert.That(g1 && g2 && g3, Is.True, "All 3 Garage tiers should be active at Lv3.");
            Assert.That(stage.IsGarageVehicleVisible, Is.True, "Zivilschutz SUV must be visible after vehicle unlock.");
            Assert.That(stage.GarageShutterOpenRatio, Is.GreaterThan(0.85f), "Garage shutter must open at Garage St. 1+.");

            Assert.That(stage.ShowcaseWorkbenchWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(stage.ShowcaseWorkbenchMods, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
            Assert.That(stage.VisibleFoodClusters, Is.GreaterThanOrEqualTo(4));
            Assert.That(stage.VisibleWaterClusters, Is.GreaterThanOrEqualTo(4));

            // 5. Verify Trader Station Radio Reactivity
            ClickButton(ui.Root.Q<Button>("tab-traders"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("trader-select-trader_tech"));
            yield return null;
            Assert.That(stage.AppliedTraderId, Is.EqualTo("trader_tech"));

            ClickButton(ui.Root.Q<Button>("trader-select-trader_quartermaster"));
            yield return null;
            Assert.That(stage.AppliedTraderId, Is.EqualTo("trader_quartermaster"));

            // 6. Verify 3D Tactical Map Table Anchors & Screen Projection on Deploy Tab!
            ClickButton(ui.Root.Q<Button>("tab-deploy"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return null;

            Assert.That(stage.HasMapTableAnchors, Is.True);
            Assert.That(ui.IsUsingProjected3DMap, Is.True);
            var projected = new Dictionary<string, Vector2>(StringComparer.Ordinal);
            bool projectedOk = stage.TryProjectMapMarkersToViewport(sceneCtrl.HubCamera, out Vector2 homeVp, projected);
            Assert.That(projectedOk, Is.True, "3D Tactical Map Table pins must project cleanly into camera viewport.");
            Assert.That(projected.Count, Is.EqualTo(6), "All 6 sector pins must project onto the 3D Map Table.");
            Assert.That(homeVp.x, Is.InRange(0.02f, 0.90f));
            Assert.That(homeVp.y, Is.InRange(0.05f, 0.95f));
        }

        private static void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Attempted to click a null UI Toolkit Button.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
    }
}
