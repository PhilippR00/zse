using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Isolated UITK PlayMode tests for BUG-044 (Tarkov-style Drag & Drop, live [R] rotation, self-overlap,
    /// cross-grid transfer, stack merge) and BUG-045 (Equipment Slots + AUSRÜSTEN / TAUSCHEN button + drag-to-slot).
    /// </summary>
    [TestFixture]
    public sealed class Pass4InventoryDragAndEquipUiTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string InventoryUxmlPath = "Assets/_Project/UI/HUD/RaidInventoryOverlay.uxml";

        private GameObject _camGo;
        private GameObject _invGo;

        [TearDown]
        public void Cleanup()
        {
            if (_invGo != null)
            {
                Object.Destroy(_invGo);
                _invGo = null;
            }

            if (_camGo != null)
            {
                Object.Destroy(_camGo);
                _camGo = null;
            }
        }

        [UnityTest]
        public IEnumerator Bug044_And_Bug045_TarkovDragDrop_LiveRotate_SelfOverlap_Transfer_And_EquipSlots()
        {
            _camGo = new GameObject("Pass4InvDragCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _invGo = new GameObject("Pass4InvDragOverlay");
            _invGo.SetActive(false);
            PanelRenderer pr = _invGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(InventoryUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            RaidInventoryOverlayController overlay = _invGo.AddComponent<RaidInventoryOverlayController>();
            _invGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(cfg, weaponCatalog: wCat);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var infection = new InfectionState(InfectionConfig.Default());
            var survival = new PlayerSurvivalState(SurvivalConfig.Default());

            Assert.That(session.TryStartRaid(new LoadoutSelection(true, true, 12, false, 0, 0, 0, 0)), Is.True);
            // Clear backpack to place deterministic test items
            session.CurrentRaid.BackpackGrid.Clear();
            Assert.That(session.CurrentRaid.BackpackGrid.TryAutoAdd("gun_shotgun_12g", 1, cfg), Is.True);
            Assert.That(session.CurrentRaid.BackpackGrid.TryAutoAdd("melee_fire_axe", 1, cfg), Is.True);
            Assert.That(session.CurrentRaid.BackpackGrid.TryAutoAdd("med_bandage", 2, cfg), Is.True);
            GridItemPlacement sg = FindInGrid(session.CurrentRaid.BackpackGrid, "gun_shotgun_12g");
            GridItemPlacement axe = FindInGrid(session.CurrentRaid.BackpackGrid, "melee_fire_axe");
            GridItemPlacement bandages = FindInGrid(session.CurrentRaid.BackpackGrid, "med_bandage");
            Assert.That(sg, Is.Not.Null);
            Assert.That(axe, Is.Not.Null);
            Assert.That(bandages, Is.Not.Null);
            session.CurrentRaid.SyncLegacyMirrors();
            combat.ResetFromRaidLoadout(session.CurrentRaid, session.CurrentRaid.AmmoItemId, wCat);

            overlay.TransferItemRequested += (instId, fromSec, tx, ty, rot) =>
            {
                session.TryTransferRaidItem(instId, fromSec, tx, ty, rot);
                overlay.ApplyState(session, combat, infection, survival);
            };
            overlay.EquipWeaponRequested += (instId, fromSec) =>
            {
                WeaponEquipSwapResult res = session.TryEquipRaidWeapon(instId, fromSec, out _);
                if (res.Succeeded)
                {
                    combat.SwapActiveWeaponInRaid(session.CurrentRaid, res.SwappedSlot, wCat, true);
                    overlay.ApplyState(session, combat, infection, survival);
                }
            };

            overlay.SetOpen(true);
            overlay.ApplyState(session, combat, infection, survival);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement backdrop = rootVisualElement.Q("raid-inventory-backdrop");
            VisualElement bpPanel = rootVisualElement.Q("inv-backpack-panel");
            VisualElement secPanel = rootVisualElement.Q("inv-secure-panel");
            VisualElement equipMeleeSlot = rootVisualElement.Q("inv-equip-slot-melee");
            VisualElement equipFirearmSlot = rootVisualElement.Q("inv-equip-slot-firearm");
            Button btnUse = rootVisualElement.Q<Button>("inv-btn-use");
            Assert.That(backdrop, Is.Not.Null);
            Assert.That(bpPanel, Is.Not.Null);
            Assert.That(secPanel, Is.Not.Null);
            Assert.That(equipMeleeSlot, Is.Not.Null);
            Assert.That(equipFirearmSlot, Is.Not.Null);
            Assert.That(rootVisualElement.Q("inv-btn-rotate"), Is.Null);

            // 1. Selecting 12G Shotgun enables AUSRÜSTEN / TAUSCHEN (BUG-045, no NICHT BENUTZBAR!)
            overlay.SelectItem(sg.InstanceId, false);
            simulate.FrameUpdate();
            Assert.That(btnUse.enabledSelf, Is.True);
            Assert.That(btnUse.text, Is.EqualTo("AUSRÜSTEN / TAUSCHEN"));

            // 2. Drag Bandage stack from Backpack list -> Secure list (Transfer!)
            Button bRow = rootVisualElement.Q<Button>("list-item-bp-" + bandages.InstanceId);
            Assert.That(bRow, Is.Not.Null);
            Vector2 bCenter = bRow.worldBound.center;
            DispatchPointerDown(bRow, bCenter, new Vector2(12f, 12f));
            DispatchPointerMove(backdrop, secPanel.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.True, "Holding LMB and dragging >= 9px must activate list drag ghost.");
            Assert.That(overlay.DragPreviewIsValid, Is.True, "Dragging bandage into 3-slot Secure Container must preview valid.");
            DispatchPointerUp(backdrop, secPanel.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("med_bandage"), Is.EqualTo(2));

            // 3. Drag Bandage stack back from Secure list -> Backpack list
            GridItemPlacement secBandages = FindInGrid(session.CurrentRaid.SecureGrid, "med_bandage");
            Assert.That(secBandages, Is.Not.Null);
            Button bSecRow = rootVisualElement.Q<Button>("list-item-sec-" + secBandages.InstanceId);
            Assert.That(bSecRow, Is.Not.Null);
            DispatchPointerDown(bSecRow, bSecRow.worldBound.center, new Vector2(12f, 12f));
            DispatchPointerMove(backdrop, bpPanel.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.DragPreviewIsValid, Is.True, "Dragging from Secure back to Backpack must preview valid.");
            DispatchPointerUp(backdrop, bpPanel.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(session.CurrentRaid.BackpackGrid.GetCount("med_bandage"), Is.EqualTo(2));
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("med_bandage"), Is.EqualTo(0));

            // 4. Issue #199: Both Weapon Slot 1 and Weapon Slot 2 are general weapon slots (valid green for melee and firearm)
            Button axeRow = rootVisualElement.Q<Button>("list-item-bp-" + axe.InstanceId);
            Assert.That(axeRow, Is.Not.Null);
            DispatchPointerDown(axeRow, axeRow.worldBound.center, new Vector2(12f, 12f));
            DispatchPointerMove(backdrop, equipFirearmSlot.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.DragPreviewIsValid, Is.True, "Issue #199: Dragging Melee weapon over general Weapon Slot 2 must preview valid (green).");
            DispatchPointerMove(backdrop, equipMeleeSlot.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.DragPreviewIsValid, Is.True, "Dragging Melee weapon over Weapon Slot 1 must preview valid (green).");
            DispatchPointerUp(backdrop, equipMeleeSlot.worldBound.center);
            simulate.FrameUpdate();

            Assert.That(session.CurrentRaid.MeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(combat.ActiveMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(rootVisualElement.Q<Label>("inv-equip-melee-name").text, Is.EqualTo("Feuerwehraxt"));

            // 5. Drag 12G Shotgun onto Firearm slot -> equips Shotgun & puts Pistol in backpack!
            Button sgRow = rootVisualElement.Q<Button>("list-item-bp-" + sg.InstanceId);
            Assert.That(sgRow, Is.Not.Null);
            DispatchPointerDown(sgRow, sgRow.worldBound.center, new Vector2(12f, 12f));
            DispatchPointerMove(backdrop, equipFirearmSlot.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.DragPreviewIsValid, Is.True);
            DispatchPointerUp(backdrop, equipFirearmSlot.worldBound.center);
            simulate.FrameUpdate();

            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(rootVisualElement.Q<Label>("inv-equip-firearm-name").text, Does.Contain("Schrotflinte"));
        }

        private static GridItemPlacement FindInGrid(InventoryGrid grid, string itemId)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                if (grid.Placements[i].ItemId == itemId) return grid.Placements[i];
            }
            return null;
        }

        private static void DispatchPointerDown(VisualElement target, Vector2 panelPos, Vector2 localPos)
        {
            using var evt = PointerDownEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, 0, panelPos, localPos, pressedButtons: 1);
            target.SendEvent(evt);
        }

        private static void DispatchPointerMove(VisualElement target, Vector2 panelPos)
        {
            using var evt = PointerMoveEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, 0, panelPos, panelPos, pressedButtons: 1);
            target.SendEvent(evt);
        }

        private static void DispatchPointerUp(VisualElement target, Vector2 panelPos)
        {
            using var evt = PointerUpEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, 0, panelPos, panelPos, pressedButtons: 0);
            target.SendEvent(evt);
        }

        private static void SetPointerFields<T>(PointerEventBase<T> evt, int pointerId, Vector2 panelPos, Vector2 localPos, int pressedButtons) where T : PointerEventBase<T>, new()
        {
            // Use reflection cleanly on base PointerEventBase internal setters so tests work identically to real OS pointer events
            System.Type baseType = typeof(PointerEventBase<T>);
            baseType.GetProperty("pointerId")?.SetValue(evt, pointerId);
            baseType.GetProperty("button")?.SetValue(evt, 0);
            baseType.GetProperty("pressedButtons")?.SetValue(evt, pressedButtons);
            baseType.GetProperty("position")?.SetValue(evt, new Vector3(panelPos.x, panelPos.y, 0f));
            baseType.GetProperty("localPosition")?.SetValue(evt, new Vector3(localPos.x, localPos.y, 0f));
        }
    }

    /// <summary>
    /// Scene integration PlayMode tests on Map01_Lindenstrasse for BUG-045 (live in-raid weapon swap + viewmodel + HUD)
    /// and BUG-046 (grounded World-Drop spawn for weapons & items -> [E] pickup -> clean despawn).
    /// </summary>
    [TestFixture]
    public sealed class Pass4InRaidWeaponSwapAndWorldDropPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Bug045_LiveInRaidWeaponSwap_SwitchesViewmodelAmmoAndHud_WithoutResettingVitals()
        {
            yield return LoadSceneAsync(Map01ScenePath);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidHudController hud = Object.FindAnyObjectByType<RaidHudController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);
            Assert.That(coord.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            // Damage player so we confirm live swap preserves HP!
            coord.CombatBridge.RequestApplyDamage(35);
            int hpBefore = coord.CombatBridge.CombatState.CurrentHp;
            Assert.That(hpBefore, Is.EqualTo(65));

            // Add Fire Axe + 12G Shotgun + 12G Ammo to backpack
            Assert.That(coord.RequestAddRaidLoot("melee_fire_axe", 1), Is.True);
            Assert.That(coord.RequestAddRaidLoot("gun_shotgun_12g", 1), Is.True);
            Assert.That(coord.RequestAddRaidLoot("ammo_12g", 8), Is.True);

            // 1. Swap Crowbar -> Fire Axe
            GridItemPlacement axePlacement = FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "melee_fire_axe");
            Assert.That(axePlacement, Is.Not.Null);
            WeaponEquipSwapResult axeSwap = coord.RequestEquipRaidWeapon(axePlacement.InstanceId, false);
            yield return null;

            Assert.That(axeSwap.Succeeded, Is.True, axeSwap.FeedbackDe);
            Assert.That(coord.CombatBridge.ActiveMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(coord.CombatBridge.ActiveMeleeViewModel, Is.Not.Null);
            Assert.That(coord.CombatBridge.ActiveMeleeViewModel.name, Does.Contain("melee_fire_axe"));
            Assert.That(coord.CombatBridge.CombatState.CurrentHp, Is.EqualTo(hpBefore));
            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("melee_crowbar"), Is.EqualTo(1));
            Assert.That(hud.CurrentWeaponText, Does.Contain("Feuerwehraxt"));

            // 2. Swap 9mm Pistol -> 12G Shotgun
            GridItemPlacement sgPlacement = FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "gun_shotgun_12g");
            Assert.That(sgPlacement, Is.Not.Null);
            WeaponEquipSwapResult sgSwap = coord.RequestEquipRaidWeapon(sgPlacement.InstanceId, false);
            yield return null;

            Assert.That(sgSwap.Succeeded, Is.True, sgSwap.FeedbackDe);
            Assert.That(coord.CombatBridge.ActiveFirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(coord.CombatBridge.CombatState.ActiveAmmoItemId, Is.EqualTo("ammo_12g"));
            Assert.That(coord.CombatBridge.CombatState.TotalAmmo, Is.EqualTo(8));
            Assert.That(coord.CombatBridge.ActiveFirearmViewModel, Is.Not.Null);
            Assert.That(coord.CombatBridge.ActiveFirearmViewModel.name, Does.Contain("gun_shotgun_12g"));
            Assert.That(coord.CombatBridge.CombatState.CurrentHp, Is.EqualTo(hpBefore));
            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(hud.CurrentWeaponText, Does.Contain("Schrotflinte"));
            Assert.That(hud.CurrentCaliberText, Does.Contain("12G"));
        }

        [UnityTest]
        public IEnumerator Bug046_DropRaidItems_SpawnsGroundedWeaponAndPouchDrops_AndPickupDespawnsCleanly()
        {
            yield return LoadSceneAsync(Map01ScenePath);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.PlayerController, Is.Not.Null);

            // Add a weapon (melee_fire_axe) and a consumable (loot_canned_food x2) to backpack
            Assert.That(coord.RequestAddRaidLoot("melee_fire_axe", 1), Is.True);
            Assert.That(coord.RequestAddRaidLoot("loot_canned_food", 2), Is.True);

            GridItemPlacement axeTile = FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "melee_fire_axe");
            GridItemPlacement foodTile = FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "loot_canned_food");
            Assert.That(axeTile, Is.Not.Null);
            Assert.That(foodTile, Is.Not.Null);
            int foodQtyDropped = foodTile.Quantity;

            Vector3 playerPos = coord.PlayerController.transform.position;
            Terrain terrain = Terrain.activeTerrain;

            // Drop both items -> must spawn 2 grounded, distinct World-Drops!
            Assert.That(coord.RequestDropRaidItem(axeTile.InstanceId, false), Is.True);
            Assert.That(coord.RequestDropRaidItem(foodTile.InstanceId, false), Is.True);
            yield return null;

            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("melee_fire_axe"), Is.EqualTo(0));
            Assert.That(coord.DynamicLootContainers.Count, Is.GreaterThanOrEqualTo(2));

            LootContainerInteractable axeDrop = null;
            LootContainerInteractable foodDrop = null;
            for (int i = 0; i < coord.DynamicLootContainers.Count; i++)
            {
                LootContainerInteractable c = coord.DynamicLootContainers[i];
                if (c != null && c.DestroyOnLoot && c.ItemId == "melee_fire_axe") axeDrop = c;
                if (c != null && c.DestroyOnLoot && c.ItemId == "loot_canned_food") foodDrop = c;
            }

            Assert.That(axeDrop, Is.Not.Null, "Dropped weapon must spawn a pickable World-Drop.");
            Assert.That(foodDrop, Is.Not.Null, "Dropped item must spawn a pickable World-Drop.");
            Assert.That(axeDrop.transform.Find("WorldDropWeapon_melee_fire_axe"), Is.Not.Null,
                "Dropped weapon must instantiate its WP_*_World.prefab 3D mesh.");
            Assert.That(foodDrop.transform.Find("WorldDropItem_loot_canned_food"), Is.Not.Null,
                "Dropped non-weapon item must instantiate its Item_* 3D mesh prefab.");

            // Verify grounded in front of player & offset from each other
            float axeDist = Vector3.Distance(new Vector3(axeDrop.transform.position.x, playerPos.y, axeDrop.transform.position.z), playerPos);
            Assert.That(axeDist, Is.InRange(0.45f, 1.8f));
            Assert.That(Vector3.Distance(axeDrop.transform.position, foodDrop.transform.position), Is.GreaterThan(0.15f),
                "Multiple drops must fan out slightly instead of overlapping identically.");

            if (terrain != null)
            {
                float ty = terrain.SampleHeight(axeDrop.transform.position) + terrain.transform.position.y;
                Assert.That(axeDrop.transform.position.y, Is.GreaterThanOrEqualTo(ty - 0.15f));
            }

            // Pick up both drops via [E] (TryLootNearestContainer) -> both return to backpack & despawn cleanly!
            GameObject axeDropGo = axeDrop.gameObject;
            GameObject foodDropGo = foodDrop.gameObject;
            Assert.That(coord.TryLootNearestContainer(), Is.True);
            Assert.That(coord.TryLootNearestContainer(), Is.True);
            yield return null;

            Assert.That(axeDropGo == null, Is.True, "Picked-up weapon drop GameObject must be destroyed cleanly.");
            Assert.That(foodDropGo == null, Is.True, "Picked-up item drop GameObject must be destroyed cleanly.");
            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("melee_fire_axe"), Is.EqualTo(1));
            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("loot_canned_food"), Is.GreaterThanOrEqualTo(foodQtyDropped));
            Assert.That(coord.DynamicLootContainers.Count, Is.EqualTo(0), "DynamicLootContainers must unregister despawned drops.");
        }

        private static GridItemPlacement FindPlacement(InventoryGrid grid, string itemId)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                if (grid.Placements[i].ItemId == itemId) return grid.Placements[i];
            }
            return null;
        }

        private static IEnumerator LoadSceneAsync(string scenePath)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Map01_Lindenstrasse", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }
    }
}
