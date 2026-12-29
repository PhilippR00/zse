using System.Collections;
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
    /// Isolated UITK PlayMode tests for Issues #210 and #212:
    /// - Auto-equip into empty Slot 2 without losing modded SMG in Slot 1
    /// - Bidirectional Drag &amp; Drop: Backpack/Secure &lt;-&gt; Slot 1/2, Slot 1 &lt;-&gt; Slot 2
    /// - Mod badges displayed on Slot 1 when holding a modded firearm
    /// - "IN RUCKSACK LEGEN" and enabled "ABLEGEN / DROPPEN" buttons on selected equipped weapon slot
    /// </summary>
    [TestFixture]
    public sealed class Issues210And212WeaponSlotsUiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string InventoryUxmlPath = "Assets/_Project/UI/HUD/RaidInventoryOverlay.uxml";

        private const WeaponAttachmentFlags SmgMods =
            WeaponAttachmentFlags.Suppressor |
            WeaponAttachmentFlags.Optic |
            WeaponAttachmentFlags.ExtendedMagazine |
            WeaponAttachmentFlags.VerticalGrip;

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
        public IEnumerator Issues210And212_BidirectionalDragDrop_SlotBadges_AndUnequipButton()
        {
            _camGo = new GameObject("Issues210212Cam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _invGo = new GameObject("Issues210212Overlay");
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

            session.Profile.AddToStash("gun_smg_9mm", 1, SmgMods);
            Assert.That(session.TrySelectWeaponInSlot(0, "gun_smg_9mm").Succeeded, Is.True);
            session.Profile.ClearSelectedWeaponInSlot(1);
            var sel = new LoadoutSelection(
                takeSlot1: true,
                slot1WeaponId: "gun_smg_9mm",
                slot1Attachments: SmgMods,
                takeSlot2: false,
                slot2WeaponId: string.Empty,
                slot2Attachments: WeaponAttachmentFlags.None,
                ammoCount: 0,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0);
            Assert.That(session.TryStartRaid(sel), Is.True);
            Assert.That(session.TryAddRaidLoot("melee_crowbar", 1), Is.True);
            Assert.That(session.TryAddRaidLoot("ammo_9mm", 60), Is.True);
            combat.ResetFromRaidLoadout(session.CurrentRaid, "ammo_9mm", wCat);

            int dropSlotCallbackValue = -1;
            overlay.EquipWeaponRequested += (instId, fromSec) =>
            {
                WeaponEquipSwapResult res = session.TryEquipRaidWeapon(instId, fromSec, out _, combat.GetTotalAmmoForCaliber("ammo_9mm"), true, combat.ActiveSlotIndex);
                if (res.Succeeded)
                {
                    combat.SwapWeaponInLoadoutSlot(session.CurrentRaid, res.SwappedSlotIndex, wCat, true);
                    overlay.ApplyState(session, combat, infection, survival);
                }
            };
            overlay.EquipWeaponToSlotRequested += (slotIdx, instId, fromSec) =>
            {
                WeaponEquipSwapResult res = session.TryEquipRaidWeaponToSlot(slotIdx, instId, fromSec, out _, combat.GetTotalAmmoForCaliber("ammo_9mm"), true);
                if (res.Succeeded)
                {
                    combat.SwapWeaponInLoadoutSlot(session.CurrentRaid, slotIdx, wCat, true);
                    overlay.ApplyState(session, combat, infection, survival);
                }
            };
            overlay.UnequipWeaponSlotRequested += (slotIdx, toSec) =>
            {
                WeaponEquipSwapResult res = session.TryUnequipRaidWeaponSlot(slotIdx, toSec, combat.GetTotalAmmoForCaliber("ammo_9mm"));
                if (res.Succeeded)
                {
                    combat.SwapWeaponInLoadoutSlot(session.CurrentRaid, slotIdx, wCat, true);
                    overlay.ApplyState(session, combat, infection, survival);
                }
            };
            overlay.SwapWeaponSlotsRequested += () =>
            {
                if (session.TrySwapRaidWeaponSlots(out _))
                {
                    combat.SwapWeaponSlots(session.CurrentRaid, wCat, true);
                    overlay.ApplyState(session, combat, infection, survival);
                }
            };
            overlay.DropEquippedWeaponSlotRequested += slotIdx => dropSlotCallbackValue = slotIdx;

            overlay.SetOpen(true);
            overlay.ApplyState(session, combat, infection, survival);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement backdrop = rootVisualElement.Q("raid-inventory-backdrop");
            VisualElement bpPanel = rootVisualElement.Q("inv-backpack-panel");
            VisualElement secPanel = rootVisualElement.Q("inv-secure-panel");
            VisualElement slot1El = rootVisualElement.Q("inv-equip-slot-melee");
            VisualElement slot2El = rootVisualElement.Q("inv-equip-slot-firearm");
            VisualElement slot1ModsRow = rootVisualElement.Q("inv-equip-slot1-mods");
            Button btnUse = rootVisualElement.Q<Button>("inv-btn-use");
            Button btnTransfer = rootVisualElement.Q<Button>("inv-btn-transfer");
            Button btnDrop = rootVisualElement.Q<Button>("inv-btn-drop");

            // Slot 1 shows all 4 mod badges for modded SMG!
            Assert.That(slot1ModsRow, Is.Not.Null);
            Assert.That(slot1ModsRow.childCount, Is.EqualTo(4));

            // 1. Issue #210: Select crowbar -> button shows "AUSRÜSTEN (SLOT 2)" -> click -> Slot 2 filled, Slot 1 SMG preserved!
            GridItemPlacement cb = FindInGrid(session.CurrentRaid.BackpackGrid, "melee_crowbar", WeaponAttachmentFlags.None);
            Assert.That(cb, Is.Not.Null);
            overlay.SelectItem(cb.InstanceId, false);
            simulate.FrameUpdate();
            Assert.That(btnUse.text, Is.EqualTo("AUSRÜSTEN (SLOT 2)"));
            ClickButton(btnUse);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.CurrentRaid.Slot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.CurrentRaid.Slot1Attachments, Is.EqualTo(SmgMods));
            Assert.That(session.CurrentRaid.Slot2WeaponId, Is.EqualTo("melee_crowbar"));

            // 2. Issue #212: Drag Slot 1 <-> Slot 2 swaps weapons preserving exact mods!
            DispatchPointerDown(slot1El, slot1El.worldBound.center);
            DispatchPointerMove(backdrop, slot2El.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.True);
            Assert.That(overlay.DragPreviewIsValid, Is.True);
            Assert.That(slot2El.ClassListContains("inv-equip-slot-drop-valid"), Is.True);
            DispatchPointerUp(backdrop, slot2El.worldBound.center);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.CurrentRaid.Slot1WeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(session.CurrentRaid.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.CurrentRaid.Slot2Attachments, Is.EqualTo(SmgMods));

            // 3. Issue #212: Drag modded SMG from Slot 2 -> Backpack (green highlight, mods preserved!)
            DispatchPointerDown(slot2El, slot2El.worldBound.center);
            DispatchPointerMove(backdrop, bpPanel.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.IsDragging, Is.True);
            Assert.That(overlay.DragPreviewIsValid, Is.True);
            Assert.That(rootVisualElement.Q("inv-backpack-scroll").ClassListContains("inv-list-drop-valid"), Is.True);
            DispatchPointerUp(backdrop, bpPanel.worldBound.center);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.CurrentRaid.Slot2WeaponId, Is.Empty);
            GridItemPlacement stowedSmg = FindInGrid(session.CurrentRaid.BackpackGrid, "gun_smg_9mm", SmgMods);
            Assert.That(stowedSmg, Is.Not.Null);

            // 4. Issue #212: Drag modded SMG from Backpack -> Secure works via Slot 2 round-trip (Slot 2 -> Secure)!
            Button smgRow = rootVisualElement.Q<Button>("list-item-bp-" + stowedSmg.InstanceId);
            Assert.That(smgRow, Is.Not.Null);
            DispatchPointerDown(smgRow, smgRow.worldBound.center);
            DispatchPointerMove(backdrop, slot2El.worldBound.center);
            simulate.FrameUpdate();
            DispatchPointerUp(backdrop, slot2El.worldBound.center);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(session.CurrentRaid.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));

            DispatchPointerDown(slot2El, slot2El.worldBound.center);
            DispatchPointerMove(backdrop, secPanel.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(overlay.DragPreviewIsValid, Is.True);
            DispatchPointerUp(backdrop, secPanel.worldBound.center);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(session.CurrentRaid.Slot2WeaponId, Is.Empty);
            Assert.That(FindInGrid(session.CurrentRaid.SecureGrid, "gun_smg_9mm", SmgMods), Is.Not.Null);

            // 5. Issue #212: Select Slot 1 Crowbar -> "IN RUCKSACK LEGEN" & "ABLEGEN / DROPPEN" enabled!
            overlay.SelectEquippedMelee();
            simulate.FrameUpdate();
            Assert.That(btnTransfer.enabledSelf, Is.True);
            Assert.That(btnTransfer.text, Is.EqualTo("IN RUCKSACK LEGEN"));
            Assert.That(btnDrop.enabledSelf, Is.True);

            ClickButton(btnDrop);
            Assert.That(dropSlotCallbackValue, Is.EqualTo(0));

            ClickButton(btnTransfer);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(session.CurrentRaid.Slot1WeaponId, Is.Empty);
            Assert.That(FindInGrid(session.CurrentRaid.BackpackGrid, "melee_crowbar", WeaponAttachmentFlags.None), Is.Not.Null);
            Assert.That(combat.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Unarmed));
            Assert.That(combat.ActiveFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
        }

        private static GridItemPlacement FindInGrid(InventoryGrid grid, string itemId, WeaponAttachmentFlags mods)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (p != null && p.ItemId == itemId && p.Attachments == mods) return p;
            }
            return null;
        }

        private static void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }

        private static void DispatchPointerDown(VisualElement target, Vector2 panelPos)
        {
            using var evt = PointerDownEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, 0, panelPos, pressedButtons: 1);
            target.SendEvent(evt);
        }

        private static void DispatchPointerMove(VisualElement target, Vector2 panelPos)
        {
            using var evt = PointerMoveEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, 0, panelPos, pressedButtons: 1);
            target.SendEvent(evt);
        }

        private static void DispatchPointerUp(VisualElement target, Vector2 panelPos)
        {
            using var evt = PointerUpEvent.GetPooled();
            evt.target = target;
            SetPointerFields(evt, 0, panelPos, pressedButtons: 0);
            target.SendEvent(evt);
        }

        private static void SetPointerFields<T>(PointerEventBase<T> evt, int pointerId, Vector2 panelPos, int pressedButtons)
            where T : PointerEventBase<T>, new()
        {
            System.Type baseType = typeof(PointerEventBase<T>);
            baseType.GetProperty("pointerId")?.SetValue(evt, pointerId);
            baseType.GetProperty("button")?.SetValue(evt, 0);
            baseType.GetProperty("pressedButtons")?.SetValue(evt, pressedButtons);
            baseType.GetProperty("position")?.SetValue(evt, new Vector3(panelPos.x, panelPos.y, 0f));
            baseType.GetProperty("localPosition")?.SetValue(evt, new Vector3(panelPos.x, panelPos.y, 0f));
        }
    }

    /// <summary>
    /// Scene integration PlayMode regression test on Map01_Lindenstrasse for Issues #210/#212 via RaidGameCoordinator.
    /// </summary>
    [TestFixture]
    public sealed class Issues210And212ScenePlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const WeaponAttachmentFlags SmgMods =
            WeaponAttachmentFlags.Suppressor |
            WeaponAttachmentFlags.Optic |
            WeaponAttachmentFlags.ExtendedMagazine |
            WeaponAttachmentFlags.VerticalGrip;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Issues210And212_Map01_EquipToEmptySlot2_Unequip_Swap_AndDropEquippedWeapon()
        {
            yield return LoadSceneAsync(Map01ScenePath);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            // Clear both slots, put modded SMG in Slot 1, leave Slot 2 empty
            Assert.That(coord.RequestUnequipRaidWeaponSlot(0).Succeeded, Is.True);
            Assert.That(coord.RequestUnequipRaidWeaponSlot(1).Succeeded, Is.True);
            yield return null;

            Assert.That(coord.RequestAddRaidLoot("gun_smg_9mm", 1, false, SmgMods), Is.True);
            Assert.That(coord.RequestAddRaidLoot("melee_crowbar", 1), Is.True);
            GridItemPlacement smg = FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "gun_smg_9mm", SmgMods);
            GridItemPlacement cb = FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "melee_crowbar", WeaponAttachmentFlags.None);
            Assert.That(smg, Is.Not.Null);
            Assert.That(cb, Is.Not.Null);

            Assert.That(coord.RequestEquipRaidWeapon(smg.InstanceId, false).SwappedSlotIndex, Is.EqualTo(0));
            yield return null;

            // Exact Issue #210: Crowbar auto-equips into empty Slot 2; modded SMG stays in Slot 1!
            WeaponEquipSwapResult eqCb = coord.RequestEquipRaidWeapon(cb.InstanceId, false);
            yield return null;
            Assert.That(eqCb.Succeeded, Is.True, eqCb.FeedbackDe);
            Assert.That(eqCb.SwappedSlotIndex, Is.EqualTo(1));
            Assert.That(coord.Session.CurrentRaid.Slot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(coord.Session.CurrentRaid.Slot1Attachments, Is.EqualTo(SmgMods));
            Assert.That(coord.Session.CurrentRaid.Slot2WeaponId, Is.EqualTo("melee_crowbar"));

            // Swap Slot 1 <-> Slot 2
            Assert.That(coord.RequestSwapRaidWeaponSlots(), Is.True);
            yield return null;
            Assert.That(coord.Session.CurrentRaid.Slot1WeaponId, Is.EqualTo("melee_crowbar"));
            Assert.That(coord.Session.CurrentRaid.Slot2WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(coord.Session.CurrentRaid.Slot2Attachments, Is.EqualTo(SmgMods));

            // Unequip modded SMG from Slot 2 to backpack, then drop Crowbar from Slot 1 -> Unarmed Fists!
            Assert.That(coord.RequestUnequipRaidWeaponSlot(1).Succeeded, Is.True);
            yield return null;
            Assert.That(FindPlacement(coord.Session.CurrentRaid.BackpackGrid, "gun_smg_9mm", SmgMods), Is.Not.Null);
            Assert.That(coord.CombatBridge.ActiveFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));

            Assert.That(coord.RequestDropEquippedRaidWeaponSlot(0), Is.True);
            yield return null;
            Assert.That(coord.CombatBridge.CombatState.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Unarmed));
            Assert.That(coord.CombatBridge.ActiveFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.None));
        }

        [UnityTest]
        public IEnumerator Issue210_Map01_HostDualSlotValidation_RejectsCheats_KeepsAmmoOnUnequip_AndClampsFirearmInSlot1()
        {
            yield return LoadSceneAsync(Map01ScenePath);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.ParticipantSystem, Is.Not.Null);

            const ulong clientId = 77UL;
            ItemsAndLoadoutsConfig iCfg = coord.Session.Config;
            WeaponCatalogConfig wCat = coord.WeaponCatalog ?? WeaponCatalogConfig.Default();
            ActiveRaidLoadout clientLoadout = ActiveRaidLoadout.CreateWithDualSlots(
                "gun_smg_9mm",
                SmgMods,
                string.Empty,
                WeaponAttachmentFlags.None,
                iCfg.SecureContainerCapacity,
                iCfg);
            Assert.That(clientLoadout.TryAddInitialBackpackItem("ammo_9mm", 60), Is.True);

            coord.ParticipantSystem.RegisterOrUpdateParticipant(
                clientId,
                "ClientTest",
                clientLoadout,
                100f,
                100f,
                100f,
                ammoInMag: 28,
                ammoReserve: 32,
                equippedWeaponIndex: 1,
                weaponCatalog: wCat);

            // 1. Invalid (actionKind=0, targetSlotIndex=-1) must be rejected — never spawns spoofed weapons/mods!
            coord.ApplyClientDualSlotLoadoutUpdateOnHost(
                clientId,
                "gun_sniper_308",
                WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope6x,
                "gun_dmr_sks",
                WeaponAttachmentFlags.Scope3x,
                "ammo_308",
                9999,
                activeSlotIndex: 1,
                actionKind: 0,
                targetSlotIndex: -1,
                toOrFromSecure: false);
            yield return null;

            CoopRaidParticipantState p = coord.ParticipantSystem.GetParticipant(clientId);
            Assert.That(p.Loadout.Slot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(p.Loadout.Slot1Attachments, Is.EqualTo(SmgMods));
            Assert.That(p.Loadout.Slot2WeaponId, Is.Empty);
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(60));
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_308"), Is.EqualTo(0));

            // 2. ActiveWeaponSlot.Firearm (1) with firearm in Slot 1 & Slot 2 empty MUST remain 1 (never clamped to 0!)
            coord.ApplyClientDualSlotLoadoutUpdateOnHost(
                clientId,
                "gun_smg_9mm",
                SmgMods,
                string.Empty,
                WeaponAttachmentFlags.None,
                "ammo_9mm",
                60,
                activeSlotIndex: 1,
                actionKind: 2, // Swap Slot 1 -> Slot 2
                targetSlotIndex: -1,
                toOrFromSecure: false);
            coord.ApplyClientDualSlotLoadoutUpdateOnHost(
                clientId,
                string.Empty,
                WeaponAttachmentFlags.None,
                "gun_smg_9mm",
                SmgMods,
                "ammo_9mm",
                60,
                activeSlotIndex: 1,
                actionKind: 2, // Swap Slot 2 -> back to Slot 1
                targetSlotIndex: -1,
                toOrFromSecure: false);
            Assert.That(p.Loadout.Slot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(p.Loadout.Slot2WeaponId, Is.Empty);
            Assert.That(p.EquippedWeaponIndex, Is.EqualTo((byte)1));

            // 3. Unequipping sole firearm with client-sent totalAmmo=0 MUST NOT wipe backpack ammo_9mm (stays 60)!
            coord.ApplyClientDualSlotLoadoutUpdateOnHost(
                clientId,
                string.Empty,
                WeaponAttachmentFlags.None,
                string.Empty,
                WeaponAttachmentFlags.None,
                "ammo_9mm",
                totalAmmo: 0,
                activeSlotIndex: 2,
                actionKind: 1, // Unequip Slot 1 to Backpack
                targetSlotIndex: 0,
                toOrFromSecure: false);
            Assert.That(p.Loadout.Slot1WeaponId, Is.Empty);
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(60), "Client totalAmmo=0 must NEVER wipe Host backpack ammo!");
            Assert.That(FindPlacement(p.Loadout.BackpackGrid, "gun_smg_9mm", SmgMods), Is.Not.Null);
            Assert.That(p.EquippedWeaponIndex, Is.EqualTo((byte)2));

            // 4. Equipping from Backpack with spoofed totalAmmo=9999 must NOT mint ammo on Host!
            coord.ApplyClientDualSlotLoadoutUpdateOnHost(
                clientId,
                "gun_smg_9mm",
                SmgMods,
                string.Empty,
                WeaponAttachmentFlags.None,
                "ammo_9mm",
                totalAmmo: 9999,
                activeSlotIndex: 1,
                actionKind: 0,
                targetSlotIndex: 0,
                toOrFromSecure: false);
            Assert.That(p.Loadout.Slot1WeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(p.Loadout.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(60), "Spoofed totalAmmo must NEVER mint ammo on Host!");
            Assert.That(p.EquippedWeaponIndex, Is.EqualTo((byte)1));
            Assert.That(p.AmmoInMag + p.AmmoReserve, Is.EqualTo(60));
        }

        private static GridItemPlacement FindPlacement(InventoryGrid grid, string itemId, WeaponAttachmentFlags mods)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                GridItemPlacement p = grid.Placements[i];
                if (p != null && p.ItemId == itemId && p.Attachments == mods) return p;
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
