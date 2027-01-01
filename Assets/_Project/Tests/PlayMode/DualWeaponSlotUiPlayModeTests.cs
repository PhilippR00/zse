using System;
using System.Collections;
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
    /// Regression PlayMode tests for Issue #201:
    /// Dual weapon slots (two firearms / two melee) must stay synced across SetSelectedLoadout echoes
    /// (ZseGameApp.UpdateSelectedLoadout -> StateChanged -> PushStateToUi), weapon drop-slot tooltips
    /// must update in place without stacking or lingering after unequip, alternate mod buttons must
    /// target the active modding weapon slot, and unequipping clears the slot so single-copy weapons
    /// can move cleanly to the other slot.
    /// </summary>
    [TestFixture]
    public sealed class DualWeaponSlotUiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        private GameObject _camGo;
        private GameObject _uiGo;

        [TearDown]
        public void CleanupUiObjects()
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

        private HubBunkerUiController SetupHubUi(out PanelRenderer panelRenderer)
        {
            _camGo = new GameObject("DualWeaponSlotUiTestCamera");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("DualWeaponSlotUiTest");
            _uiGo.SetActive(false);

            panelRenderer = _uiGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
            Assert.That(panelRenderer.panelSettings, Is.Not.Null);
            Assert.That(panelRenderer.visualTreeAsset, Is.Not.Null);
#endif
            HubBunkerUiController controller = _uiGo.AddComponent<HubBunkerUiController>();
            _uiGo.SetActive(true);
            return controller;
        }

        private static TextAsset LoadDataTextAsset(string fileName)
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/_Project/Data/" + fileName);
#else
            return null;
#endif
        }

        [UnityTest]
        public IEnumerator DualFirearms_StayVisibleAfterLoadoutEcho_UpdateTooltips_AndTargetActiveModSlot()
        {
            HubBunkerUiController ui = SetupHubUi(out PanelRenderer panelRenderer);
            yield return null;
            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            ItemsAndLoadoutsConfig itemsCfg = JsonConfigLoader.LoadItemsAndLoadouts(LoadDataTextAsset("items_and_loadouts.json"));
            WeaponCatalogConfig weaponCfg = JsonConfigLoader.LoadWeaponCatalog(LoadDataTextAsset("weapons.json"));
            TraderCatalogConfig traderCfg = JsonConfigLoader.LoadTraderCatalog(LoadDataTextAsset("traders.json"));
            BunkerAndCraftingConfig bunkerCfg = JsonConfigLoader.LoadBunkerAndCrafting(LoadDataTextAsset("bunker_and_crafting.json"));

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profile = catalog.CreateProfile("DualSlot201", itemsCfg, new DateTime(2026, 12, 28, 19, 30, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profile, itemsCfg);
            session.ConfigureWeaponCatalog(weaponCfg);

            session.Profile.TryAddToStashAtomic("melee_fire_axe", 1);
            session.Profile.TryAddToStashAtomic("gun_shotgun_12g", 1);
            session.Profile.TryAddToStashAtomic("gun_smg_9mm", 2);
            session.Profile.TryAddToStashAtomic("gun_carbine_556", 1);
            session.Profile.TryAddToStashAtomic("mod_red_dot", 1);
            session.Profile.TryAddToStashAtomic("mod_scope_3x", 1);

            Assert.That(session.TrySelectWeaponInSlot(0, "melee_fire_axe").Succeeded, Is.True);
            Assert.That(session.TrySelectWeaponInSlot(1, "gun_smg_9mm").Succeeded, Is.True);

            // Simulate the exact ZseGameApp.UpdateSelectedLoadout -> StateChanged -> PushStateToUi echo!
            ui.LoadoutChanged += sel => ui.SetSelectedLoadout(sel, notify: false);

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
            ui.SelectTab(HubBunkerTab.Loadout, notify: false);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement slot1 = rootVisualElement.Q("loadout-melee-drop-slot");
            VisualElement slot2 = rootVisualElement.Q("loadout-firearm-drop-slot");
            VisualElement tooltip = rootVisualElement.Q("hub-item-tooltip");
            Assert.That(slot1, Is.Not.Null);
            Assert.That(slot2, Is.Not.Null);
            Assert.That(tooltip, Is.Not.Null);

            // Verify initial Slot 1 hover tooltip shows Feuerwehraxt
            DispatchPointerEnter(slot1, slot1.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(tooltip.ClassListContains("hidden"), Is.False);
            Assert.That(tooltip.Q<Label>(className: "hub-tooltip-title")?.text, Does.Contain("Feuerwehraxt"));
            DispatchPointerLeave(slot1, slot1.worldBound.center);

            // Drag 12G Shotgun into Slot 1 while 9mm SMG sits in Slot 2 (exact screenshot #201 scenario!)
            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_shotgun_12g"), "loadout-melee-drop-slot");
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            LoadoutSelection afterDualFirearms = ui.GetSelectedLoadout();
            Assert.That(afterDualFirearms.TakeMelee, Is.False, "Legacy TakeMelee is expected to be false with two firearms.");
            Assert.That(afterDualFirearms.TakeSlot1, Is.True);
            Assert.That(afterDualFirearms.TakeSlot2, Is.True);

            string slot1ShotgunInstId = session.Profile.GetSelectedInstanceIdInSlot(0);
            string slot2SmgInstId = session.Profile.GetSelectedInstanceIdInSlot(1);
            Assert.That(slot1ShotgunInstId, Is.Not.Empty);
            Assert.That(slot2SmgInstId, Is.Not.Empty);

            Assert.That(ui.CurrentLoadoutModFeedback, Does.Contain("Slot 1: 12G Pump-Action Schrotflinte"));
            Assert.That(slot1.ClassListContains("loadout-weapon-drop-slot-equipped"), Is.True);
            Assert.That(slot2.ClassListContains("loadout-weapon-drop-slot-equipped"), Is.True);
            Assert.That(rootVisualElement.Q<Label>("loadout-melee-status-pill").text, Is.EqualTo("AUSGERÜSTET"));
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-status-pill").text, Is.EqualTo("AUSGERÜSTET"));
            Assert.That(rootVisualElement.Q<Label>("loadout-melee-title").text, Is.EqualTo("12G Pump-Action Schrotflinte"));
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-title").text, Is.EqualTo("9mm Maschinenpistole"));
            Assert.That(rootVisualElement.Q("slot-melee-value"), Is.Null, "Legacy paperdoll #slot-melee-value must be removed (#251).");
            Assert.That(rootVisualElement.Q("slot-firearm-value"), Is.Null, "Legacy paperdoll #slot-firearm-value must be removed (#251).");
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-" + slot1ShotgunInstId), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-" + slot2SmgInstId), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Label>("loadout-fists-auto-badge").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q("loadout-modding-panel"), Is.Null, "Legacy modding panel must be moved to the MODDING tab.");
            Assert.That(rootVisualElement.Q<Button>("loadout-slot1-mod-btn").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Button>("loadout-slot2-mod-btn").ClassListContains("hidden"), Is.False);

            // Hover Slot 1 -> MUST show 12G Shotgun, NOT stale Feuerwehraxt!
            DispatchPointerEnter(slot1, slot1.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(tooltip.ClassListContains("hidden"), Is.False);
            Assert.That(tooltip.Q<Label>(className: "hub-tooltip-title")?.text, Does.Contain("12G Pump-Action Schrotflinte"));
            DispatchPointerLeave(slot1, slot1.worldBound.center);

            // Hover Slot 2 -> MUST show 9mm SMG
            DispatchPointerEnter(slot2, slot2.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(tooltip.ClassListContains("hidden"), Is.False);
            Assert.That(tooltip.Q<Label>(className: "hub-tooltip-title")?.text, Does.Contain("9mm Maschinenpistole"));
            DispatchPointerLeave(slot2, slot2.worldBound.center);

            // Unequip Slot 1 -> tooltip cleared & single-copy shotgun can now move cleanly to Slot 2!
            ScrollView loadoutScroll = rootVisualElement.Q<ScrollView>("loadout-right-scroll");
            if (loadoutScroll != null) loadoutScroll.scrollOffset = Vector2.zero;
            simulate.FrameUpdate();
            Button slot1Unequip = rootVisualElement.Q<Button>("loadout-melee-unequip-button");
            simulate.Click(slot1Unequip);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.Profile.SelectedSlot1WeaponId, Is.Empty);
            Assert.That(slot1.ClassListContains("loadout-weapon-drop-slot-empty"), Is.True);
            Assert.That(slot2.ClassListContains("loadout-weapon-drop-slot-equipped"), Is.True);
            DispatchPointerEnter(slot1, slot1.worldBound.center);
            simulate.FrameUpdate();
            Assert.That(tooltip.ClassListContains("hidden"), Is.True, "Emptied weapon slot must not display a stale tooltip.");

            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_shotgun_12g"), "loadout-firearm-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(session.Profile.SelectedSlot2WeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-title").text, Is.EqualTo("12G Pump-Action Schrotflinte"));

            // Put Carbine in Slot 1 + SMG in Slot 2, jump via Slot 1 MODDEN → button into HubBunkerTab.Modding, mount 3x scope!
            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_carbine_556"), "loadout-melee-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_smg_9mm"), "loadout-firearm-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            string carbineSlot1InstId = session.Profile.GetSelectedInstanceIdInSlot(0);
            Button slot1ModBtn = rootVisualElement.Q<Button>("loadout-slot1-mod-btn");
            Assert.That(slot1ModBtn, Is.Not.Null);
            loadoutScroll?.ScrollTo(slot1ModBtn);
            simulate.FrameUpdate();
            simulate.Click(slot1ModBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Modding));
            Assert.That(ui.SelectedModdingTarget, Is.EqualTo(HubWeaponTarget.ForStash(carbineSlot1InstId)));

            ScrollView modSlotsScroll = rootVisualElement.Q<ScrollView>("modding-slots-scroll");
            Button scope3xAttachBtn = rootVisualElement.Q<Button>("modding-attach-btn-mod_scope_3x");
            Assert.That(scope3xAttachBtn, Is.Not.Null, "Expected attach button for mod_scope_3x on Slot 1 carbine.");
            modSlotsScroll?.ScrollTo(scope3xAttachBtn);
            simulate.FrameUpdate();
            simulate.Click(scope3xAttachBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.Profile.EquippedSlot1Attachments & WeaponAttachmentFlags.Scope3x, Is.EqualTo(WeaponAttachmentFlags.Scope3x));
            Assert.That(session.Profile.EquippedSlot2Attachments & WeaponAttachmentFlags.Scope3x, Is.EqualTo(WeaponAttachmentFlags.None));

            // Deploy tab no longer shows the removed loadout-readiness box (#265),
            // and both equipped firearms remain selected across tab switches (#201).
            ui.SelectTab(HubBunkerTab.Deploy, notify: false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q("deploy-loadout-summary"), Is.Null, "#265: deploy-loadout-summary must be removed.");
            Assert.That(rootVisualElement.Q("deploy-loadout-badges"), Is.Null, "#265: deploy-loadout-badges must be removed.");
            Assert.That(rootVisualElement.Q("deploy-edit-loadout-button"), Is.Null, "#265: deploy-edit-loadout-button must be removed.");
            Assert.That(rootVisualElement.Q(className: "dossier-loadout-box"), Is.Null, "#265: dossier-loadout-box must be removed.");
            LoadoutSelection duringDeploy = ui.GetSelectedLoadout();
            Assert.That(duringDeploy.TakeSlot1, Is.True);
            Assert.That(duringDeploy.TakeSlot2, Is.True);
            Assert.That(session.Profile.SelectedSlot1WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(session.Profile.SelectedSlot2WeaponId, Is.EqualTo("gun_smg_9mm"));
            ui.SelectTab(HubBunkerTab.Loadout, notify: false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Label>("loadout-melee-title").text, Is.EqualTo("5.56 Karabiner"));
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-title").text, Is.EqualTo("9mm Maschinenpistole"));

            // Dual melee stays visible across SetSelectedLoadout echo (TakeFirearm=false must NOT clear Slot 2)
            DragStashCardToSlot("stash-item-melee_crowbar", "loadout-melee-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            DragStashCardToSlot("stash-item-melee_fire_axe", "loadout-firearm-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            LoadoutSelection afterDualMelee = ui.GetSelectedLoadout();
            Assert.That(afterDualMelee.TakeFirearm, Is.False);
            Assert.That(afterDualMelee.TakeSlot1, Is.True);
            Assert.That(afterDualMelee.TakeSlot2, Is.True);
            Assert.That(slot1.ClassListContains("loadout-weapon-drop-slot-equipped"), Is.True);
            Assert.That(slot2.ClassListContains("loadout-weapon-drop-slot-equipped"), Is.True);
            Assert.That(rootVisualElement.Q<Label>("loadout-melee-title").text, Is.EqualTo("Brechstange"));
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-title").text, Is.EqualTo("Feuerwehraxt"));
        }

        [UnityTest]
        public IEnumerator SurvivorAppearanceRig_DisplaysBothBackWeaponsForDualFirearmsAndDualMelee()
        {
            var rigGo = new GameObject("DualWeaponRigTest");
            var spineGo = new GameObject("mixamorig:Spine2");
            spineGo.transform.SetParent(rigGo.transform, false);
            var meleeAnchor = new GameObject(SurvivorAppearanceRig.AnchorBackMeleeName);
            meleeAnchor.transform.SetParent(spineGo.transform, false);
            meleeAnchor.transform.localPosition = new Vector3(0.20f, 0.04f, -0.22f);
            var firearmAnchor = new GameObject(SurvivorAppearanceRig.AnchorBackFirearmName);
            firearmAnchor.transform.SetParent(spineGo.transform, false);
            firearmAnchor.transform.localPosition = new Vector3(-0.20f, 0.04f, -0.22f);

            var shotgunPrefab = new GameObject("StubShotgun");
            var smgPrefab = new GameObject("StubSmg");
            var crowbarPrefab = new GameObject("StubCrowbar");
            var axePrefab = new GameObject("StubAxe");
            shotgunPrefab.SetActive(false);
            smgPrefab.SetActive(false);
            crowbarPrefab.SetActive(false);
            axePrefab.SetActive(false);

            try
            {
                SurvivorAppearanceRig rig = rigGo.AddComponent<SurvivorAppearanceRig>();
                rig.RegisterWorldWeaponPrefabOverride("gun_shotgun_12g", shotgunPrefab);
                rig.RegisterWorldWeaponPrefabOverride("gun_smg_9mm", smgPrefab);
                rig.RegisterWorldWeaponPrefabOverride("melee_crowbar", crowbarPrefab);
                rig.RegisterWorldWeaponPrefabOverride("melee_fire_axe", axePrefab);

                var dualFirearms = new LoadoutSelection(
                    true, "gun_shotgun_12g", WeaponAttachmentFlags.None,
                    true, "gun_smg_9mm", WeaponAttachmentFlags.Suppressor,
                    24, false, 0, 0, 0, 0);
                rig.ApplyLoadout(dualFirearms);
                yield return null;

                Assert.That(rig.IsMeleeVisible, Is.False);
                Assert.That(rig.IsFirearmVisible, Is.True);
                Assert.That(rig.ActiveFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
                Assert.That(rig.IsSecondaryFirearmVisible, Is.True);
                Assert.That(rig.ActiveSecondaryFirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
                Assert.That(rig.IsSecondaryMeleeVisible, Is.False);

                var dualMelee = new LoadoutSelection(
                    true, "melee_crowbar", WeaponAttachmentFlags.None,
                    true, "melee_fire_axe", WeaponAttachmentFlags.None,
                    0, false, 0, 0, 0, 0);
                rig.ApplyLoadout(dualMelee);
                yield return null;

                Assert.That(rig.IsFirearmVisible, Is.False);
                Assert.That(rig.IsSecondaryFirearmVisible, Is.False);
                Assert.That(rig.IsMeleeVisible, Is.True);
                Assert.That(rig.ActiveMeleeWeaponId, Is.EqualTo("melee_crowbar"));
                Assert.That(rig.IsSecondaryMeleeVisible, Is.True);
                Assert.That(rig.ActiveSecondaryMeleeWeaponId, Is.EqualTo("melee_fire_axe"));

                var standard = new LoadoutSelection(
                    true, "melee_crowbar", WeaponAttachmentFlags.None,
                    true, "gun_smg_9mm", WeaponAttachmentFlags.None,
                    24, false, 0, 0, 0, 0);
                rig.ApplyLoadout(standard);
                yield return null;

                Assert.That(rig.IsMeleeVisible, Is.True);
                Assert.That(rig.IsFirearmVisible, Is.True);
                Assert.That(rig.IsSecondaryFirearmVisible, Is.False);
                Assert.That(rig.IsSecondaryMeleeVisible, Is.False);
            }
            finally
            {
                UnityEngine.Object.Destroy(shotgunPrefab);
                UnityEngine.Object.Destroy(smgPrefab);
                UnityEngine.Object.Destroy(crowbarPrefab);
                UnityEngine.Object.Destroy(axePrefab);
                UnityEngine.Object.Destroy(rigGo);
            }
        }

        private static string FindStashFirearmCardName(PlayerProfileState profile, string itemId)
        {
            profile.ReconcileStashGridWithLegacyContainer();
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (p != null && p.Quantity > 0 && string.Equals(p.ItemId, itemId, StringComparison.Ordinal))
                {
                    return "stash-item-" + p.ItemId + "-" + p.InstanceId;
                }
            }

            Assert.Fail($"No stash placement found for firearm '{itemId}'.");
            return string.Empty;
        }

        private void DragStashCardToSlot(string stashCardName, string targetSlotName)
        {
            ScrollView stashScroll = rootVisualElement.Q<ScrollView>("stash-scroll");
            ScrollView loadoutScroll = rootVisualElement.Q<ScrollView>("loadout-right-scroll");
            VisualElement card = rootVisualElement.Q(stashCardName);
            VisualElement slot = rootVisualElement.Q(targetSlotName);
            Assert.That(card, Is.Not.Null, $"Missing stash card '{stashCardName}'.");
            Assert.That(slot, Is.Not.Null, $"Missing weapon drop slot '{targetSlotName}'.");

            stashScroll?.ScrollTo(card);
            loadoutScroll?.ScrollTo(slot);
            simulate.FrameUpdate();

            Vector2 startPos = card.worldBound.center;
            Vector2 endPos = slot.worldBound.center;
            DispatchPointerDown(card, 0, startPos);
            DispatchPointerMove(rootVisualElement, 0, 1, endPos);
            DispatchPointerUp(rootVisualElement, 0, endPos);
        }

        private static void DispatchPointerEnter(VisualElement target, Vector2 position)
        {
            using var evt = PointerEnterEvent.GetPooled();
            evt.target = target;
            SetPointerEventFields(evt, PointerId.mousePointerId, -1, 0, position);
            target.SendEvent(evt);
        }

        private static void DispatchPointerLeave(VisualElement target, Vector2 position)
        {
            using var evt = PointerLeaveEvent.GetPooled();
            evt.target = target;
            SetPointerEventFields(evt, PointerId.mousePointerId, -1, 0, position);
            target.SendEvent(evt);
        }

        private static void DispatchPointerDown(VisualElement target, int button, Vector2 position)
        {
            using var evt = PointerDownEvent.GetPooled();
            evt.target = target;
            SetPointerEventFields(evt, PointerId.mousePointerId, button, button == 1 ? 2 : 1, position);
            target.SendEvent(evt);
        }

        private static void DispatchPointerMove(VisualElement target, int button, int pressedButtons, Vector2 position)
        {
            using var evt = PointerMoveEvent.GetPooled();
            evt.target = target;
            SetPointerEventFields(evt, PointerId.mousePointerId, button, pressedButtons, position);
            target.SendEvent(evt);
        }

        private static void DispatchPointerUp(VisualElement target, int button, Vector2 position)
        {
            using var evt = PointerUpEvent.GetPooled();
            evt.target = target;
            SetPointerEventFields(evt, PointerId.mousePointerId, button, 0, position);
            target.SendEvent(evt);
        }

        private static void SetPointerEventFields<T>(PointerEventBase<T> evt, int pointerId, int button, int pressedButtons, Vector2 position)
            where T : PointerEventBase<T>, new()
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            typeof(PointerEventBase<T>).GetProperty("pointerId", flags)?.SetValue(evt, pointerId);
            typeof(PointerEventBase<T>).GetProperty("button", flags)?.SetValue(evt, button);
            typeof(PointerEventBase<T>).GetProperty("pressedButtons", flags)?.SetValue(evt, pressedButtons);
            typeof(PointerEventBase<T>).GetProperty("position", flags)?.SetValue(evt, (Vector3)position);
            typeof(PointerEventBase<T>).GetProperty("localPosition", flags)?.SetValue(evt, (Vector3)position);
        }
    }
}
