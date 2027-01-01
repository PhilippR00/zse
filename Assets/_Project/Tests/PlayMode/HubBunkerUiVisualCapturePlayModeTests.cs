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
    /// <summary>
    /// On-demand 1080p visual capture for the Hub-Bunker UI overhaul (#251–#261).
    /// Runs ONLY when environment variable ZSE_CAPTURE_HUB_UI_OVERHAUL=1 (never marked [Explicit],
    /// because Unity CLI --filter ignores [Explicit] tests).
    /// </summary>
    [TestFixture]
    public sealed class HubBunkerUiVisualCapturePlayModeTests
    {
        private const string EnvVarName = "ZSE_CAPTURE_HUB_UI_OVERHAUL";
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_HubUiOverhaulCap_" + Guid.NewGuid().ToString("N"));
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
                try
                {
                    Directory.Delete(_tempSaveRoot, recursive: true);
                }
                catch (IOException)
                {
                    // Ignore transient OS temp folder lock.
                }
            }
        }

        [UnityTest]
        public IEnumerator Capture_HubBunkerUiOverhaul_All13Screens_1080p()
        {
            if (!string.Equals(Environment.GetEnvironmentVariable(EnvVarName), "1", StringComparison.Ordinal))
            {
                yield break;
            }

            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string outDir = Path.Combine(projectRoot, "Temp", "BugTriage", "verify_hub_ui");
            Directory.CreateDirectory(outDir);

            yield return LoadHubSceneAsync();

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            Assert.That(app, Is.Not.Null, "Missing ZseGameApp in Hub_Bunker.");
            Assert.That(ui, Is.Not.Null, "Missing HubBunkerUiController in Hub_Bunker.");
            Assert.That(sceneCtrl, Is.Not.Null, "Missing HubBunkerSceneController in Hub_Bunker.");

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("Viktor");

            SeedRichDemoProfile(app);
            sceneCtrl.PushStateToUi();
            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return WaitFrames(4);

            // 01: Main Menu
            yield return CaptureShot(Path.Combine(outDir, "01_main_menu.png"));

            // Enter Hub
            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return WaitFrames(4);

            // 02: Deploy Map
            ClickButton(ui.Root.Q<Button>("tab-deploy"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "02_deploy_map.png"));

            // 03: Loadout
            ClickButton(ui.Root.Q<Button>("tab-loadout"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "03_loadout.png"));

            // 04: Modding
            ClickButton(ui.Root.Q<Button>("tab-modding"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "04_modding.png"));

            // 05: Bunker Overview
            ClickButton(ui.Root.Q<Button>("tab-bunker"));
            ClickButton(ui.Root.Q<Button>("bunker-focus-overview-btn"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "05_bunker_overview.png"));

            // 06: Bunker Workbench
            ClickButton(ui.Root.Q<Button>("bunker-focus-workbench-btn"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "06_bunker_workbench.png"));

            // 07: Bunker Medbay
            ClickButton(ui.Root.Q<Button>("bunker-focus-medbay-btn"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "07_bunker_medbay.png"));

            // 08: Bunker Garage
            ClickButton(ui.Root.Q<Button>("bunker-focus-garage-btn"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "08_bunker_garage.png"));

            // 09: Crew
            ClickButton(ui.Root.Q<Button>("tab-crew"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "09_crew.png"));

            // 10: Traders
            ClickButton(ui.Root.Q<Button>("tab-traders"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "10_traders.png"));

            // 11: Crafting (including live search bar filter + clear verification!)
            ClickButton(ui.Root.Q<Button>("tab-crafting"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return WaitFrames(4);
            VerifyCraftingSearchLive(ui.Root);
            yield return CaptureShot(Path.Combine(outDir, "11_crafting.png"));

            // 12: Character tab -> Melee skill tree + weapon legend bar
            ClickButton(ui.Root.Q<Button>("tab-character"));
            ClickButton(ui.Root.Q<Button>("skill-tab-melee"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "12_character_melee.png"));

            // 13: Co-op (4-player mock squad)
            var lobby = new CoopLobbyState();
            lobby.StartHosting(0UL, new CoopJoinRequest("Viktor", 4, 4800, 5, "Feuerwehraxt · Karabiner", false), "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay);
            lobby.TryAddClient(1UL, new CoopJoinRequest("Philipp", 3, 1850, 3, "Brechstange · Schrotflinte", false));
            lobby.TryAddClient(2UL, new CoopJoinRequest("Jonas", 2, 920, 1, "Machete · 9mm MP", false));
            lobby.TryAddClient(3UL, new CoopJoinRequest("Lukas", 1, 450, 0, "Kampfmesser · 9mm Pistole", true));
            lobby.TrySetReady(0UL, true);
            lobby.TrySetReady(1UL, true);
            lobby.TrySetReady(2UL, false);
            ui.SetCoopLobbyState(lobby);
            ClickButton(ui.Root.Q<Button>("tab-coop"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return CaptureShot(Path.Combine(outDir, "13_coop.png"));

            // Allow final CaptureScreenshot flush before teardown.
            yield return WaitFrames(4);
        }

        private static void SeedRichDemoProfile(ZseGameApp app)
        {
            PlayerProfileState p = app.Session.Profile;
            p.AddCredits(5200);
            p.AddXp(PlayerLevelCurve.Default.GetTotalXpForLevel(5));
            p.AddToStash("loot_scrap_metal", 42);
            p.AddToStash("loot_electronics", 20);
            p.AddToStash("loot_med_supplies", 18);
            p.AddToStash("loot_vehicle_parts", 16);
            p.AddToStash("loot_canned_food", 14);
            p.AddToStash("loot_water_bottle", 14);
            p.AddToStash("ammo_9mm", 90);
            p.AddToStash("ammo_12g", 36);
            p.AddToStash("ammo_556", 90);
            p.AddToStash("mod_suppressor", 1);
            p.AddToStash("mod_red_dot", 1);
            p.AddToStash("mod_extended_mag", 1);
            p.AddToStash("mod_tactical_light", 1);
            p.AddToStash("melee_fire_axe", 1);
            p.AddToStash("gun_shotgun_12g", 1);
            p.AddToStash(
                "gun_carbine_556",
                1,
                WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine | WeaponAttachmentFlags.TacticalLight);
            p.SetSelectedMeleeWeapon("melee_fire_axe");
            p.SetSelectedFirearmWeapon("gun_carbine_556", "ammo_556");
            p.SetEquippedFirearmAttachments(
                WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine | WeaponAttachmentFlags.TacticalLight);

            p.SetBunkerStationLevel(BunkerStationType.Workbench, 2);
            p.SetBunkerStationLevel(BunkerStationType.Medbay, 2);
            p.SetBunkerStationLevel(BunkerStationType.Garage, 2);
            p.SetVehicleUnlocked(true);

            p.AddCrewRole("crew_medic");
            p.AddCrewRole("crew_weapons");
            p.AddCrewRole("crew_armor");
            p.AddCrewRole("crew_cook");
            p.SetCrewUndersupplied(false);

            p.AddTraderVolume("trader_medic", 240);
            p.AddTraderVolume("trader_tech", 310);
            p.AddTraderVolume("trader_quartermaster", 180);

            app.TryAllocateSkill("skill_melee_basics");
            app.TryAllocateSkill("skill_strength_carry");
            app.TryAllocateSkill("skill_silent_step");
        }

        private static void VerifyCraftingSearchLive(VisualElement root)
        {
            TextField searchInput = root.Q<TextField>("crafting-search-input");
            Button clearBtn = root.Q<Button>("crafting-search-clear-btn");
            VisualElement recipeList = root.Q("crafting-recipe-list");
            Assert.That(searchInput, Is.Not.Null, "Missing #crafting-search-input.");
            Assert.That(clearBtn, Is.Not.Null, "Missing #crafting-search-clear-btn.");
            Assert.That(recipeList, Is.Not.Null, "Missing #crafting-recipe-list.");
            Assert.That(searchInput.focusable, Is.True);
            Assert.That(searchInput.isReadOnly, Is.False);
            Assert.That(searchInput.pickingMode, Is.EqualTo(PickingMode.Position));

            int fullCount = recipeList.Query(className: "craft-card-live").ToList().Count;
            Assert.That(fullCount, Is.GreaterThan(1), "Expected multiple Workbench recipes before filtering.");

            searchInput.value = "Schrot";
            int filteredCount = recipeList.Query(className: "craft-card-live").ToList().Count;
            Assert.That(filteredCount, Is.GreaterThan(0), "Expected 'Schrot' filter to match at least one recipe.");
            Assert.That(filteredCount, Is.LessThan(fullCount), "Expected 'Schrot' filter to narrow recipe list.");
            Assert.That(clearBtn.ClassListContains("hidden"), Is.False, "Expected #crafting-search-clear-btn visible during active search.");

            ClickButton(clearBtn);
            Assert.That(searchInput.value, Is.EqualTo(string.Empty));
            Assert.That(clearBtn.ClassListContains("hidden"), Is.True);
            Assert.That(recipeList.Query(className: "craft-card-live").ToList().Count, Is.EqualTo(fullCount));
        }

        private static IEnumerator LoadHubSceneAsync()
        {
#if UNITY_EDITOR
            AsyncOperation op = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                HubScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(op, Is.Not.Null);
            while (!op.isDone) yield return null;
#else
            SceneManager.LoadScene("Hub_Bunker", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }

        private static IEnumerator CaptureShot(string fullPath)
        {
            yield return new WaitForSecondsRealtime(0.6f);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(fullPath);
            yield return null;
            yield return null;
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private static void ClickButton(Button btn)
        {
            Assert.That(btn, Is.Not.Null, "Attempted to click a null UI Toolkit Button.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = btn;
            btn.SendEvent(evt);
        }
    }
}
