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
            Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("gun_shotgun_12g", 1, 0, 0, false, cfg, out GridItemPlacement sg), Is.True);
            Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("melee_fire_axe", 1, 0, 2, false, cfg, out GridItemPlacement axe), Is.True);
            Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("med_bandage", 1, 3, 2, false, cfg, out GridItemPlacement b1), Is.True);
            Assert.That(session.CurrentRaid.BackpackGrid.TryPlaceNew("med_bandage", 1, 4, 2, false, cfg, out GridItemPlacement b2), Is.True);
            session.CurrentRaid.SyncLegacyMirrors();
            combat.ResetFromRaidLoadout(session.CurrentRaid, session.CurrentRaid.AmmoItemId, wCat);

            overlay.MoveItemRequested += (inSec, instId, tx, ty, rot) =>
            {
                session.TryMoveRaidItem(inSec, instId, tx, ty, rot);
                overlay.ApplyState(session, combat, infection, survival);
            };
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
            VisualElement bpFrame = rootVisualElement.Q("inv-backpack-grid-frame");
            VisualElement secFrame = rootVisualElement.Q("inv-secure-grid-frame");
            VisualElement equipMeleeSlot = rootVisualElement.Q("inv-equip-slot-melee");
            VisualElement equipFirearmSlot = rootVisualElement.Q("inv-equip-slot-firearm");
            Button btnUse = rootVisualElement.Q<Button>("inv-btn-use");
            Assert.That(backdrop, Is.Not.Null);
            Assert.That(bpFrame, Is.Not.Null);
            Assert.That(secFrame, Is.Not.Null);
            Assert.That(equipMeleeSlot, Is.Not.Null);
            Assert.That(equipFirearmSlot, Is.Not.Null);

            // 1. Selecting 12G Shotgun enables AUSRÜSTEN / TAUSCHEN (BUG-045, no NICHT BENUTZBAR!)
            overlay.SelectItem(sg.InstanceId, false);
            simulate.FrameUpdate();
            Assert.That(btnUse.enabledSelf, Is.True);
            Assert.That(btnUse.text, Is.EqualTo("AUSRÜSTEN / TAUSCHEN"));

            // 2. Drag 3x1 Shotgun 1 cell right (0,0 -> 1,0 overlapping own old footprint!)
            Button sgTile = rootVisualElement.Q<Button>("grid-item-bp-" + sg.InstanceId);
            Assert.That(sgTile, Is.Not.Null);
            Vector2 sgGrabPos = new Vector2(bpFrame.worldBound.xMin + 29f, bpFrame.worldBound.yMin + 29f);
            Vector2 sgDropSelfOverlapPos = new Vector2(bpFrame.worldBound.xMin + 58f + 29f, bpFrame.worldBound.yMin + 29f);

            DispatchPointerDown(sgTile, sgGrabPos, new Vector2(29f, 29f));
            DispatchPointerMove(backdrop, sgDropSelfOverlapPos);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.True, "Dragging >= 5px must activate Tarkov drag ghost.");
            Assert.That(overlay.DragPreviewIsValid, Is.True, "Self-overlapping move (0,0 -> 1,0) must show valid green preview.");
            DispatchPointerUp(backdrop, sgDropSelfOverlapPos);
            simulate.FrameUpdate();

            Assert.That(overlay.IsDragging, Is.False);
            Assert.That(sg.X, Is.EqualTo(1));
            Assert.That(sg.Y, Is.EqualTo(0));

            // 3. Drag 3x1 Shotgun with LIVE [R] rotation during drag -> vertical 1x3 at (5,0)!
            sgTile = rootVisualElement.Q<Button>("grid-item-bp-" + sg.InstanceId);
            Vector2 sgGrab2 = new Vector2(bpFrame.worldBound.xMin + 58f + 29f, bpFrame.worldBound.yMin + 29f);
            Vector2 col5Top = new Vector2(bpFrame.worldBound.xMin + (5 * 58f) + 29f, bpFrame.worldBound.yMin + 29f);
            DispatchPointerDown(sgTile, sgGrab2, new Vector2(29f, 29f));
            DispatchPointerMove(backdrop, col5Top);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.True);
            Assert.That(overlay.DragIsRotated, Is.False);

            overlay.TriggerRotateSelected(); // [R] during drag!
            simulate.FrameUpdate();
            Assert.That(overlay.DragIsRotated, Is.True, "Pressing [R] during drag must rotate ghost live.");
            Assert.That(overlay.DragPreviewIsValid, Is.True);
            DispatchPointerUp(backdrop, col5Top);
            simulate.FrameUpdate();

            Assert.That(sg.X, Is.EqualTo(5));
            Assert.That(sg.Y, Is.EqualTo(0));
            Assert.That(sg.IsRotated, Is.True);

            // 4. Drag Bandage b1 onto Bandage b2 -> Stack Merge!
            Button b1Tile = rootVisualElement.Q<Button>("grid-item-bp-" + b1.InstanceId);
            Vector2 b1Pos = new Vector2(bpFrame.worldBound.xMin + (3 * 58f) + 29f, bpFrame.worldBound.yMin + (2 * 58f) + 29f);
            Vector2 b2Pos = new Vector2(bpFrame.worldBound.xMin + (4 * 58f) + 29f, bpFrame.worldBound.yMin + (2 * 58f) + 29f);
            DispatchPointerDown(b1Tile, b1Pos, new Vector2(29f, 29f));
            DispatchPointerMove(backdrop, b2Pos);
            simulate.FrameUpdate();
            Assert.That(overlay.DragPreviewIsValid, Is.True, "Dropping bandage onto matching bandage stack must preview valid merge.");
            DispatchPointerUp(backdrop, b2Pos);
            simulate.FrameUpdate();
            Assert.That(b2.Quantity, Is.EqualTo(2));

            // 5. Drag merged Bandage stack into Secure Container (0,0) -> Transfer!
            Button b2Tile = rootVisualElement.Q<Button>("grid-item-bp-" + b2.InstanceId);
            Vector2 secCell00 = new Vector2(secFrame.worldBound.xMin + 29f, secFrame.worldBound.yMin + 29f);
            DispatchPointerDown(b2Tile, b2Pos, new Vector2(29f, 29f));
            DispatchPointerMove(backdrop, secCell00);
            simulate.FrameUpdate();
            Assert.That(overlay.DragPreviewIsValid, Is.True);
            DispatchPointerUp(backdrop, secCell00);
            simulate.FrameUpdate();
            Assert.That(session.CurrentRaid.SecureGrid.GetCount("med_bandage"), Is.EqualTo(2));

            // 6. Drag Fire Axe onto Firearm slot (invalid red) then onto Melee slot (valid green -> equips Fire Axe!)
            Button axeTile = rootVisualElement.Q<Button>("grid-item-bp-" + axe.InstanceId);
            Vector2 axePos = new Vector2(bpFrame.worldBound.xMin + 29f, bpFrame.worldBound.yMin + (2 * 58f) + 29f);
            DispatchPointerDown(axeTile, axePos, new Vector2(29f, 29f));
            DispatchPointerMove(backdrop, equipFirearmSlot.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.DragPreviewIsValid, Is.False, "Dragging Melee weapon over Firearm slot must preview invalid (red).");
            DispatchPointerMove(backdrop, equipMeleeSlot.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.DragPreviewIsValid, Is.True, "Dragging Melee weapon over Melee slot must preview valid (green).");
            DispatchPointerUp(backdrop, equipMeleeSlot.worldBound.center);
            simulate.FrameUpdate();

            Assert.That(session.CurrentRaid.MeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(combat.ActiveMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(rootVisualElement.Q<Label>("inv-equip-melee-name").text, Is.EqualTo("Feuerwehraxt"));

            // 7. Drag 12G Shotgun onto Firearm slot -> equips Shotgun & puts Pistol in backpack!
            sgTile = rootVisualElement.Q<Button>("grid-item-bp-" + sg.InstanceId);
            DispatchPointerDown(sgTile, col5Top, new Vector2(29f, 29f));
            DispatchPointerMove(backdrop, equipFirearmSlot.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.DragPreviewIsValid, Is.True);
            DispatchPointerUp(backdrop, equipFirearmSlot.worldBound.center);
            simulate.FrameUpdate();

            Assert.That(session.CurrentRaid.FirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(combat.ActiveFirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(rootVisualElement.Q<Label>("inv-equip-firearm-name").text, Does.Contain("Schrotflinte"));
        }

        private static void DispatchPointerDown(VisualElement target, Vector2 panelPos, Vector2 localPos)
        {
            using var evt = PointerDownEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, 0, panelPos, localPos);
            target.SendEvent(evt);
        }

        private static void DispatchPointerMove(VisualElement target, Vector2 panelPos)
        {
            using var evt = PointerMoveEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, 0, panelPos, panelPos);
            target.SendEvent(evt);
        }

        private static void DispatchPointerUp(VisualElement target, Vector2 panelPos)
        {
            using var evt = PointerUpEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, 0, panelPos, panelPos);
            target.SendEvent(evt);
        }

        private static void SetPointerFields<T>(PointerEventBase<T> evt, int pointerId, Vector2 panelPos, Vector2 localPos) where T : PointerEventBase<T>, new()
        {
            // Use reflection cleanly on base PointerEventBase internal setters so tests work identically to real OS pointer events
            System.Type baseType = typeof(PointerEventBase<T>);
            baseType.GetProperty("pointerId")?.SetValue(evt, pointerId);
            baseType.GetProperty("button")?.SetValue(evt, 0);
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
