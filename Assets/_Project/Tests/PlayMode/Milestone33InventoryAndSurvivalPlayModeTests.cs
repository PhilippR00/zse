using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    public sealed class Milestone33UiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string InventoryUxmlPath = "Assets/_Project/UI/HUD/RaidInventoryOverlay.uxml";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

        [UnityTest]
        public IEnumerator RaidInventoryOverlay_GridTransfer_Rotation_UseItem_AndDrop_WorkEndToEnd()
        {
            var camGo = new GameObject("InvUiTestCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var invGo = new GameObject("RaidInventoryOverlayTest");
            invGo.SetActive(false);
            PanelRenderer pr = invGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(InventoryUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            RaidInventoryOverlayController overlay = invGo.AddComponent<RaidInventoryOverlayController>();
            invGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var infection = new InfectionState(InfectionConfig.Default());
            var survival = new PlayerSurvivalState(SurvivalConfig.Default());

            Assert.That(session.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.TryAddRaidLoot("loot_med_kit", 1, preferSecureContainer: false), Is.True);
            combat.ResetFromRaidLoadout(session.CurrentRaid, itemsCfg.AmmoItemId);
            combat.ApplyDamage(40);
            survival.SetVitalsForTesting(hunger: 35f, thirst: 30f, bleedStacks: 1);
            survival.Tick(0.1, session, combat, infection);

            overlay.TransferItemRequested += (instId, fromSec, tx, ty, rot) =>
            {
                session.TryTransferRaidItem(instId, fromSec, tx, ty, rot);
                overlay.ApplyState(session, combat, infection, survival);
            };
            overlay.UseItemRequested += (itemId, instId, fromSec) =>
            {
                survival.TryUseItem(session, combat, infection, itemId, instId, fromSec, completeImmediately: true);
                overlay.ApplyState(session, combat, infection, survival);
            };
            overlay.DropItemRequested += (instId, fromSec) =>
            {
                session.TryDropRaidItem(instId, fromSec, out _);
                survival.Tick(0.0, session, combat, infection);
                overlay.ApplyState(session, combat, infection, survival);
            };

            overlay.SetOpen(true);
            overlay.ApplyState(session, combat, infection, survival);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // 1. Find loot_med_kit in weight-based list backpack and confirm legacy rotate/size elements are removed.
            GridItemPlacement medkit = FindPlacement(session.CurrentRaid.BackpackGrid, "loot_med_kit");
            Assert.That(medkit, Is.Not.Null);
            Assert.That(rootVisualElement.Q("inv-btn-rotate"), Is.Null);
            Assert.That(rootVisualElement.Q("inv-inspect-size"), Is.Null);
            Assert.That(rootVisualElement.Q<Label>("inv-inspect-qty"), Is.Not.Null);

            Button medkitRow = rootVisualElement.Q<Button>("list-item-bp-" + medkit.InstanceId);
            Assert.That(medkitRow, Is.Not.Null);
            Assert.That(medkitRow.layout.width, Is.GreaterThan(0f));
            ClickButton(medkitRow);
            simulate.FrameUpdate();

            // 2. Transfer medkit into 3-entry Secure Container (already holds antidote -> 2 / 3 ITEMS!)
            Button transferBtn = rootVisualElement.Q<Button>("inv-btn-transfer");
            ClickButton(transferBtn);
            simulate.FrameUpdate();
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("loot_med_kit"), Is.EqualTo(1));
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("loot_med_kit"), Is.EqualTo(0));
            Assert.That(rootVisualElement.Q<Label>("inv-secure-cells").text, Does.Contain("2 / 3 PLÄTZE"));

            // 3. Use bandage from backpack -> stops bleeding!
            GridItemPlacement bandage = FindPlacement(session.CurrentRaid.BackpackGrid, "med_bandage");
            Assert.That(bandage, Is.Not.Null);
            ClickButton(rootVisualElement.Q<Button>("list-item-bp-" + bandage.InstanceId));
            simulate.FrameUpdate();
            Assert.That(survival.IsBleeding, Is.True);

            ClickButton(rootVisualElement.Q<Button>("inv-btn-use"));
            simulate.FrameUpdate();
            Assert.That(survival.IsBleeding, Is.False);

            // 4. Use canned food -> restores hunger!
            float hungerBefore = survival.Hunger;
            GridItemPlacement food = FindPlacement(session.CurrentRaid.BackpackGrid, "loot_canned_food");
            Assert.That(food, Is.Not.Null);
            ClickButton(rootVisualElement.Q<Button>("list-item-bp-" + food.InstanceId));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("inv-btn-use"));
            simulate.FrameUpdate();
            Assert.That(survival.Hunger, Is.GreaterThan(hungerBefore));

            // 5. Drop water bottle -> removed from backpack & carry weight drops!
            float weightBeforeDrop = survival.CurrentCarryWeightKg;
            GridItemPlacement water = FindPlacement(session.CurrentRaid.BackpackGrid, "loot_water_bottle");
            Assert.That(water, Is.Not.Null);
            ClickButton(rootVisualElement.Q<Button>("list-item-bp-" + water.InstanceId));
            simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("inv-btn-drop"));
            simulate.FrameUpdate();
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("loot_water_bottle"), Is.EqualTo(0));
            Assert.That(survival.CurrentCarryWeightKg, Is.LessThan(weightBeforeDrop));

            UnityEngine.Object.Destroy(invGo);
            UnityEngine.Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator RaidHud_DisplaysSurvivalDebuffs_CapLocks_BleedingBadge_Weight_AndItemUseProgress()
        {
            var camGo = new GameObject("SurvivalHudTestCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hudGo = new GameObject("SurvivalRaidHudTest");
            hudGo.SetActive(false);
            PanelRenderer pr = hudGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);
#endif
            RaidHudController hud = hudGo.AddComponent<RaidHudController>();
            hudGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ApplySurvivalModifiers(effectiveMaxHp: 65, effectiveMaxMoveStamina: 60f, effectiveMaxCombatStamina: 60f, sprintStaminaCostMultiplier: 1.5f);
            combat.ApplyDamage(15);

            hud.SetHudVisible(true);
            hud.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 900.0);
            hud.SetSurvivalStatus(
                hungerPercent: 18f,
                hungerLevel: SurvivalNeedLevel.Critical,
                thirstPercent: 32f,
                thirstLevel: SurvivalNeedLevel.Warning,
                bleedStacks: 2,
                carryWeightKg: 24.5f,
                weightLevel: EncumbranceLevel.Heavy,
                isUsingItem: true,
                usingItemTitle: "Erste-Hilfe-Medkit",
                useProgress01: 0.55f,
                useRemainingSeconds: 1.4f);

            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(hud.IsBleedingBadgeVisible, Is.True);
            Assert.That(hud.IsItemUseCardVisible, Is.True);
            Assert.That(hud.CurrentHungerText, Is.EqualTo("18%"));
            Assert.That(hud.CurrentThirstText, Is.EqualTo("32%"));
            Assert.That(hud.CurrentWeightText, Does.Contain("24.5 kg"));
            Assert.That(hud.CurrentWeightText, Does.Contain("SCHWER"));

            VisualElement hpCapLock = rootVisualElement.Q("hp-bar-cap-lock");
            VisualElement moveCapLock = rootVisualElement.Q("move-stamina-bar-cap-lock");
            Assert.That(hpCapLock, Is.Not.Null);
            Assert.That(hpCapLock.ClassListContains("hidden"), Is.False);
            Assert.That(hpCapLock.layout.width, Is.GreaterThan(0f));
            Assert.That(moveCapLock, Is.Not.Null);
            Assert.That(moveCapLock.ClassListContains("hidden"), Is.False);
            Assert.That(moveCapLock.layout.width, Is.GreaterThan(0f));

            UnityEngine.Object.Destroy(hudGo);
            UnityEngine.Object.Destroy(camGo);
        }

        private static GridItemPlacement FindPlacement(InventoryGrid grid, string itemId)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                if (string.Equals(grid.Placements[i].ItemId, itemId, StringComparison.Ordinal))
                {
                    return grid.Placements[i];
                }
            }

            return null;
        }

        private static void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Attempted to click a null UI Toolkit Button.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
    }

    [TestFixture]
    public sealed class Milestone33SceneAndSurvivalPlayModeTests
    {
        private string _tempSaveRoot;

        [SetUp]
        public void SetUpTempSave()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_M33_SceneTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
        }

        [UnityTearDown]
        public IEnumerator TearDownTempSave()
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
                    // Ignore transient OS temp file lock
                }
            }
        }

        [UnityTest]
        public IEnumerator HubGridPreview_AndMap01Map02_LootPools_SurvivalLoop_NgoSync_AndSavePersistence_WorkEndToEnd()
        {
            // 1. Load Hub_Bunker & verify AUSRÜSTUNG grid previews + 3D Survivor intact
            AsyncOperation loadHub = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadHub.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController hubUi = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(hubUi, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("GridTester");
            sceneCtrl.PushStateToUi();
            yield return null;

            ClickButton(hubUi.Root.Q<Button>("enter-hub-button"));
            yield return null;
            ClickButton(hubUi.Root.Q<Button>("tab-loadout"));
            yield return null;

            // Issue #41: Stash grid preview box removed so the item list fills the left panel cleanly
            Assert.That(hubUi.Root.Q("stash-grid-preview-box"), Is.Null, "Stash grid preview box must be removed (Issue #41).");
            Assert.That(hubUi.Root.Q("hub-stash-grid-frame"), Is.Null, "Hub Stash grid preview frame must be removed (Issue #41).");
            Assert.That(hubUi.Root.Q("stash-capacity-value"), Is.Null, "Stash capacity preview value must be removed (Issue #41).");
            Assert.That(hubUi.Root.Q("stash-capacity-fill"), Is.Null, "Stash capacity preview fill must be removed (Issue #41).");

            ScrollView stashScroll = hubUi.Root.Q<ScrollView>("stash-scroll");
            VisualElement stashList = hubUi.Root.Q("stash-list");
            VisualElement bpList = hubUi.Root.Q("hub-backpack-list");
            VisualElement secList = hubUi.Root.Q("hub-secure-list");
            Assert.That(stashScroll, Is.Not.Null, "Stash scroll view must remain present (Issue #41).");
            Assert.That(stashList, Is.Not.Null, "Stash item list must remain present (Issue #41).");
            Assert.That(stashList.childCount, Is.GreaterThan(0), "Stash item list must render item cards (Issue #41).");
            Assert.That(hubUi.Root.Q("hub-backpack-grid-frame"), Is.Null, "Legacy Hub Backpack 2D grid must be removed (Issue #112).");
            Assert.That(hubUi.Root.Q("hub-secure-grid-frame"), Is.Null, "Legacy Hub Secure 2D grid must be removed (Issue #112).");
            Assert.That(bpList, Is.Not.Null, "Hub Backpack vertical list must exist (Issue #112).");
            Assert.That(secList, Is.Not.Null, "Hub Secure vertical list must exist (Issue #112).");
            Assert.That(bpList.childCount, Is.GreaterThan(0), "Hub Backpack list must render entries/placeholder.");
            Assert.That(secList.childCount, Is.GreaterThan(0), "Hub Secure Container list must render 3-slot entries.");
            Assert.That(GameObject.Find("HubSurvivorHero"), Is.Not.Null, "3D Survivor Showcase must stay intact.");

            // 2. Deploy to Map01_Lindenstrasse via EINSATZ tab (Issue #13: single deploy button) -> verify InventoryOverlay, Survival, and 10-building loot pool coverage
            ClickButton(hubUi.Root.Q<Button>("tab-deploy"));
            yield return null;
            ClickButton(hubUi.Root.Q<Button>("deploy-start-raid-button"));
            float deadline = Time.realtimeSinceStartup + 12f;
            while (SceneManager.GetActiveScene().name != "Map01_Lindenstrasse" && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            yield return null;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Map01_Lindenstrasse"));
            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.Survival, Is.Not.Null);
            Assert.That(coord.InventoryOverlay, Is.Not.Null);

            AssertSceneHasFullSurvivalLootPool("Map01_Lindenstrasse");

            // Test live survival & overlay toggle + NGO authority state push in Map01
            coord.ToggleInventoryOverlay();
            yield return null;
            Assert.That(coord.InventoryOverlay.IsOpen, Is.True);
            coord.ToggleInventoryOverlay();
            yield return null;
            Assert.That(coord.InventoryOverlay.IsOpen, Is.False);

            // Start NGO Host briefly to verify survival NetworkVariables sync cleanly
            NetworkManager nm = UnityEngine.Object.FindAnyObjectByType<NetworkManager>();
            RaidAuthorityNetworkState authNet = UnityEngine.Object.FindAnyObjectByType<RaidAuthorityNetworkState>();
            if (nm != null && authNet != null && !nm.IsListening)
            {
                Assert.That(nm.StartHost(), Is.True);
                yield return null;
            }

            coord.Survival.SetVitalsForTesting(hunger: 30f, thirst: 25f, bleedStacks: 1);
            coord.TickSurvival(0.1);
            yield return null;
            if (authNet != null && authNet.IsSpawned)
            {
                authNet.PushAuthoritativeState();
                Assert.That(authNet.PlayerBleedStacks.Value, Is.EqualTo(1));
                Assert.That(authNet.PlayerHunger.Value, Is.LessThan(35f));
                Assert.That(authNet.PlayerThirst.Value, Is.LessThan(30f));
                Assert.That(authNet.PlayerEffectiveMaxHp.Value, Is.LessThan(100));
                Assert.That(authNet.PlayerWeightKg.Value, Is.GreaterThan(4f));
            }

            // Heal bleeding with bandage -> extract -> verify v2 grid save persistence on disk
            ItemUseResult bandageUse = coord.RequestUseRaidItem("med_bandage", completeImmediately: true);
            Assert.That(bandageUse.Succeeded, Is.True);
            Assert.That(coord.Survival.IsBleeding, Is.False);

            Assert.That(coord.RequestCompleteExtraction(isInfected: false), Is.True);
            yield return null;

            var verifier = new ProfileSaveStore(_tempSaveRoot);
            ProfileCatalogState savedCat = verifier.LoadCatalog();
            Assert.That(savedCat.ActiveProfile, Is.Not.Null);
            Assert.That(savedCat.ActiveProfile.SchemaVersion, Is.EqualTo(ProfileSaveRecord.CurrentSchemaVersion));
            Assert.That(savedCat.ActiveProfile.StashGridPlacements.Count, Is.GreaterThan(0));

            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            // 3. Also verify Map02_Altstadt has InventoryOverlay, Survival, and full 5-item survival loot pool
            AsyncOperation loadMap02 = SceneManager.LoadSceneAsync("Map02_Altstadt", LoadSceneMode.Single);
            while (!loadMap02.isDone) yield return null;
            yield return null;

            RaidGameCoordinator map02Coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(map02Coord, Is.Not.Null);
            Assert.That(map02Coord.InventoryOverlay, Is.Not.Null);
            AssertSceneHasFullSurvivalLootPool("Map02_Altstadt");
        }

        private static void AssertSceneHasFullSurvivalLootPool(string sceneLabel)
        {
            LargeMapWorldRuntime runtime = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null, $"{sceneLabel} missing LargeMapWorldRuntime.");
            Assert.That(runtime.CandidateLootSlots.Count, Is.GreaterThanOrEqualTo(60),
                $"{sceneLabel} expected >= 60 CandidateLootSlots.");

            var candidateSpecs = new List<LootCandidateSlotSpec>(runtime.CandidateLootSlots.Count);
            for (int i = 0; i < runtime.CandidateLootSlots.Count; i++)
            {
                MapLootCandidateSlot s = runtime.CandidateLootSlots[i];
                if (s.SlotId <= 0) continue;
                candidateSpecs.Add(new LootCandidateSlotSpec(
                    s.SlotId,
                    s.BuildingId ?? string.Empty,
                    (LootBuildingClass)s.BuildingClass,
                    (LootRoomType)s.RoomType,
                    new SimVector3(s.WorldPosition.x, s.WorldPosition.y, s.WorldPosition.z),
                    s.YawDegrees,
                    s.MaxFootprintWidth > 0f ? s.MaxFootprintWidth : 1.5f,
                    s.MaxFootprintDepth > 0f ? s.MaxFootprintDepth : 1.0f,
                    s.AllowedVisualKindsMask,
                    s.IsOutdoorCurated,
                    s.DisplayContextLabel ?? string.Empty,
                    s.AllowPrivateSafe));
            }

            LootSystemConfig lootCfg = runtime.LoadLootSystemConfig();
            var itemIds = new HashSet<string>(StringComparer.Ordinal);
            int antidoteSeeds = 0;
            const int SeedCount = 200;

            for (int s = 0; s < SeedCount; s++)
            {
                int seed = 4000 + (s * 17);
                bool hasAntidote = false;
                List<PlannedContainerSpawn> planned = RaidLootContainerPlanner.PlanContainers(
                    seed, runtime.SectorId, isNight: (s % 2) == 1, candidateSpecs, lootCfg);
                for (int i = 0; i < planned.Count; i++)
                {
                    if (planned[i].Items == null) continue;
                    for (int j = 0; j < planned[i].Items.Count; j++)
                    {
                        string id = planned[i].Items[j].ItemId;
                        if (!string.IsNullOrWhiteSpace(id))
                        {
                            itemIds.Add(id);
                            if (string.Equals(id, "med_antidote", StringComparison.Ordinal))
                            {
                                hasAntidote = true;
                            }
                        }
                    }
                }

                if (hasAntidote) antidoteSeeds++;
            }

            Assert.That(itemIds.Contains("med_bandage"), Is.True, $"{sceneLabel} missing med_bandage across {SeedCount} seeds.");
            Assert.That(itemIds.Contains("loot_med_kit"), Is.True, $"{sceneLabel} missing loot_med_kit across {SeedCount} seeds.");
            Assert.That(itemIds.Contains("loot_canned_food"), Is.True, $"{sceneLabel} missing loot_canned_food across {SeedCount} seeds.");
            Assert.That(itemIds.Contains("loot_water_bottle"), Is.True, $"{sceneLabel} missing loot_water_bottle across {SeedCount} seeds.");
            Assert.That(itemIds.Contains("med_antidote"), Is.True, $"{sceneLabel} missing med_antidote across {SeedCount} seeds.");
            Assert.That(antidoteSeeds, Is.LessThan(SeedCount),
                $"{sceneLabel}: med_antidote must NOT be 100% guaranteed every raid (got {antidoteSeeds}/{SeedCount}).");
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
