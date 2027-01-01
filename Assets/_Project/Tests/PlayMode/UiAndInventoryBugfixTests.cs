using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Isolated UI Toolkit PlayMode regression tests for Issues #166, #169, #170, and #171.
    /// Uses RuntimeUITestFixture only (no SceneManager.LoadSceneAsync in this fixture).
    /// </summary>
    [TestFixture]
    public sealed class UiAndInventoryBugfixTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string InventoryUxmlPath = "Assets/_Project/UI/HUD/RaidInventoryOverlay.uxml";
        private const string SummaryUxmlPath = "Assets/_Project/UI/Hub/HubAndSummaryOverlay.uxml";
        private const string HubUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        private GameObject _camGo;
        private GameObject _uiGo;

        [TearDown]
        public void Cleanup()
        {
            if (_uiGo != null)
            {
                UnityEngine.Object.Destroy(_uiGo);
                _uiGo = null;
            }

            if (_camGo != null)
            {
                UnityEngine.Object.Destroy(_camGo);
                _camGo = null;
            }
        }

        [UnityTest]
        public IEnumerator Issue166_ClickOnlySelects_MicroJitterAndUnpressedMoveDoNotDrag_HoldDragTransfers()
        {
            PanelRenderer pr = CreateOverlay<RaidInventoryOverlayController>(InventoryUxmlPath, out RaidInventoryOverlayController overlay);
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(cfg);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var infection = new InfectionState(InfectionConfig.Default());
            var survival = new PlayerSurvivalState(SurvivalConfig.Default());

            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 12, false, 0, 0, 1, 0)), Is.True);
            survival.SetVitalsForTesting(hunger: 50f, thirst: 90f, bleedStacks: 0);
            survival.Tick(0.0, session, combat, infection);

            overlay.UseItemRequested += (itemId, instId, fromSec) =>
            {
                survival.TryUseItem(session, combat, infection, itemId, instId, fromSec, completeImmediately: true);
                overlay.ApplyState(session, combat, infection, survival);
            };
            overlay.TransferItemRequested += (instId, fromSec, tx, ty, rot) =>
            {
                session.TryTransferRaidItem(instId, fromSec, tx, ty, rot);
                overlay.ApplyState(session, combat, infection, survival);
            };

            overlay.SetOpen(true);
            overlay.ApplyState(session, combat, infection, survival);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            GridItemPlacement food = FindInGrid(session.CurrentRaid.BackpackGrid, "loot_canned_food");
            Assert.That(food, Is.Not.Null);
            VisualElement backdrop = rootVisualElement.Q("raid-inventory-backdrop");
            VisualElement secPanel = rootVisualElement.Q("inv-secure-panel");
            Button foodRow = rootVisualElement.Q<Button>("list-item-bp-" + food.InstanceId);
            Assert.That(foodRow, Is.Not.Null);

            Vector2 start = foodRow.worldBound.center;

            // 1. Simple click + move mouse toward BENUTZEN with no button pressed -> MUST NOT drag
            DispatchPointerDown(foodRow, start, pressedButtons: 1);
            DispatchPointerUp(foodRow, start, pressedButtons: 0);
            DispatchSubmit(foodRow);
            simulate.FrameUpdate();
            DispatchPointerMove(backdrop, rootVisualElement.Q<Button>("inv-btn-use").worldBound.center, pressedButtons: 0);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.False, "Simple click followed by moving cursor must never activate sticky drag.");
            Assert.That(overlay.SelectedInstanceId, Is.EqualTo(food.InstanceId), "Simple click must keep item selected.");
            Assert.That(rootVisualElement.Q<Button>("inv-btn-use").enabledSelf, Is.True);

            // 2. Micro-jitter (6 px < 9 px threshold) while holding LMB, then release -> MUST NOT drag
            foodRow = rootVisualElement.Q<Button>("list-item-bp-" + food.InstanceId);
            DispatchPointerDown(foodRow, start, pressedButtons: 1);
            DispatchPointerMove(backdrop, start + new Vector2(6f, 0f), pressedButtons: 1);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.False, "6px micro-jitter below threshold must not start drag.");
            DispatchPointerUp(foodRow, start + new Vector2(6f, 0f), pressedButtons: 0);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.False);

            // 3. Even if PointerUp was swallowed before reaching backdrop, next unpressed move must cancel pending drag
            foodRow = rootVisualElement.Q<Button>("list-item-bp-" + food.InstanceId);
            DispatchPointerDown(foodRow, start, pressedButtons: 1);
            DispatchPointerMove(backdrop, start + new Vector2(180f, 0f), pressedButtons: 0);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.False, "Moving mouse without LMB held must cancel pending drag even if PointerUp was swallowed.");

            // 4. Using selected item works right away without having to put it down first
            float hungerBefore = survival.Hunger;
            DispatchSubmit(rootVisualElement.Q<Button>("inv-btn-use"));
            simulate.FrameUpdate();
            Assert.That(survival.Hunger, Is.GreaterThan(hungerBefore), "Quick use button must consume selected food immediately.");

            // 5. Hold LMB + move >= 9 px -> activates drag; child PointerCaptureOut does NOT cancel; drop moves to Secure
            Assert.That(session.TryAddRaidLoot("loot_water_bottle", 1, preferSecureContainer: false), Is.True);
            overlay.ApplyState(session, combat, infection, survival);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            GridItemPlacement water = FindInGrid(session.CurrentRaid.BackpackGrid, "loot_water_bottle");
            Assert.That(water, Is.Not.Null);
            Button waterRow = rootVisualElement.Q<Button>("list-item-bp-" + water.InstanceId);
            Assert.That(waterRow, Is.Not.Null);
            Vector2 wStart = waterRow.worldBound.center;

            DispatchPointerDown(waterRow, wStart, pressedButtons: 1);
            DispatchPointerMove(backdrop, wStart + new Vector2(12f, 0f), pressedButtons: 1);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.True, "Holding LMB and moving >= 9px must start drag.");

            // Capture handoff from child row must not cancel active drag
            DispatchPointerCaptureOut(waterRow, PointerId.mousePointerId);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.True, "Child row losing capture to backdrop must not cancel active drag.");

            // Drop onto Secure Container -> transfers cleanly and exits drag mode
            DispatchPointerMove(backdrop, secPanel.worldBound.center, pressedButtons: 1);
            DispatchPointerUp(backdrop, secPanel.worldBound.center, pressedButtons: 0);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.False);
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("loot_water_bottle"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator Issue169_RaidSummary_RemovesRedundantHeaderBadges_PreservesCardsAndXpBar()
        {
            PanelRenderer pr = CreateOverlay<HubOverlayController>(SummaryUxmlPath, out HubOverlayController controller);
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var session = new HubRaidSession(ItemsAndLoadoutsConfig.Default());
            Assert.That(session.TryStartRaid(session.Config.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.CompleteExtraction(isInfected: false, raidDurationSeconds: 95.0, kills: 2, zombieKills: 2, raiderKills: 0, headshotKills: 1), Is.True);

            controller.ApplySessionState(session);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(rootVisualElement.Q("summary-xp-gained"), Is.Null, "Header XP pill must be removed (Issue #169).");
            Assert.That(rootVisualElement.Q("summary-credits-gained"), Is.Null, "Header Credits pill must be removed (Issue #169).");
            Assert.That(rootVisualElement.Q(className: "profile-badges"), Is.Null, "Header profile-badges container must be removed (Issue #169).");
            Assert.That(rootVisualElement.Q<Label>("summary-earned-credits-value").text, Is.EqualTo("+100 CR"));
            Assert.That(rootVisualElement.Q<Label>("summary-run-xp-label").text, Does.StartWith("+"));
            Assert.That(rootVisualElement.Q<Label>("summary-run-xp-label").text, Does.EndWith("XP in diesem Run"));
        }

        [UnityTest]
        public IEnumerator Issue170_And_Issue171_HubDefaultsToLoadout_AndTradersHidesDuplicateCredits()
        {
            PanelRenderer pr = CreateOverlay<HubBunkerUiController>(HubUxmlPath, out HubBunkerUiController ui);
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            ItemsAndLoadoutsConfig itemsCfg = ItemsAndLoadoutsConfig.Default();
            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profile = catalog.CreateProfile("BugfixTester", itemsCfg, DateTime.UtcNow);
            HubRaidSession session = catalog.ApplyProfileToSession(profile, itemsCfg);

            // Issue #171: UXML and controller start directly on Loadout (AUSRÜSTUNG)
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Loadout));
            Assert.That(rootVisualElement.Q<Button>("tab-loadout").ClassListContains("nav-tab-active"), Is.True);
            Assert.That(rootVisualElement.Q<Button>("tab-deploy").ClassListContains("nav-tab-active"), Is.False);
            Assert.That(rootVisualElement.Q("view-loadout").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q("view-deploy").ClassListContains("hidden"), Is.True);

            ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), hubTreatmentCostCredits: 200, TraderCatalogConfig.Default(), BunkerAndCraftingConfig.Default(), CrewAndSkillsConfig.Default());
            ui.SetMainMenuVisible(false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Loadout));

            // Switch to Deploy, go back to Main Menu, re-enter Hub -> must reset to Loadout
            DispatchSubmit(rootVisualElement.Q<Button>("tab-deploy"));
            simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Deploy));
            ui.SetMainMenuVisible(true);
            simulate.FrameUpdate();
            ui.SetMainMenuVisible(false);
            simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Loadout));

            // Issue #170 & #254: Traders tab removes duplicate GUTHABEN & STASH FREI pills while keeping persistent top bar CR
            DispatchSubmit(rootVisualElement.Q<Button>("tab-traders"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("trader-credits-pill"), Is.Null, "Duplicate trader credits pill must be removed (Issue #170).");
            Assert.That(rootVisualElement.Q("trader-stash-cells-pill"), Is.Null, "Redundant trader stash cells pill must be removed (Issue #254).");
            Label traderHeading = rootVisualElement.Q("view-traders").Q<Label>(className: "panel-heading");
            Assert.That(traderHeading, Is.Not.Null);
            Assert.That(traderHeading.text, Does.Contain("HANDEL & AUFTRÄGE"));
            Label topBarCredits = rootVisualElement.Q<Label>("hub-credits-value");
            Assert.That(topBarCredits, Is.Not.Null);
            Assert.That(topBarCredits.text, Is.EqualTo(profile.Credits + " CR"));
        }

        private PanelRenderer CreateOverlay<TController>(string uxmlPath, out TController controller) where TController : Component
        {
            _camGo = new GameObject("UiBugfixTestCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("UiBugfixTestOverlay");
            _uiGo.SetActive(false);
            PanelRenderer pr = _uiGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            controller = _uiGo.AddComponent<TController>();
            _uiGo.SetActive(true);
            return pr;
        }

        private static GridItemPlacement FindInGrid(InventoryGrid grid, string itemId)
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

        private static void DispatchSubmit(Button button)
        {
            Assert.That(button, Is.Not.Null);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }

        private static void DispatchPointerDown(VisualElement target, Vector2 panelPos, int pressedButtons)
        {
            using var evt = PointerDownEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, PointerId.mousePointerId, 0, pressedButtons, panelPos);
            target.SendEvent(evt);
        }

        private static void DispatchPointerMove(VisualElement target, Vector2 panelPos, int pressedButtons)
        {
            using var evt = PointerMoveEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, PointerId.mousePointerId, -1, pressedButtons, panelPos);
            target.SendEvent(evt);
        }

        private static void DispatchPointerUp(VisualElement target, Vector2 panelPos, int pressedButtons)
        {
            using var evt = PointerUpEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, PointerId.mousePointerId, 0, pressedButtons, panelPos);
            target.SendEvent(evt);
        }

        private static void DispatchPointerCaptureOut(VisualElement target, int pointerId)
        {
            using var evt = PointerCaptureOutEvent.GetPooled(target, null, pointerId);
            evt.target = target;
            target.SendEvent(evt);
        }

        private static void SetPointerFields<T>(PointerEventBase<T> evt, int pointerId, int button, int pressedButtons, Vector2 panelPos)
            where T : PointerEventBase<T>, new()
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type baseType = typeof(PointerEventBase<T>);
            baseType.GetProperty("pointerId", Flags)?.SetValue(evt, pointerId);
            baseType.GetProperty("button", Flags)?.SetValue(evt, button);
            baseType.GetProperty("pressedButtons", Flags)?.SetValue(evt, pressedButtons);
            baseType.GetProperty("position", Flags)?.SetValue(evt, new Vector3(panelPos.x, panelPos.y, 0f));
            baseType.GetProperty("localPosition", Flags)?.SetValue(evt, new Vector3(panelPos.x, panelPos.y, 0f));
        }
    }
}
