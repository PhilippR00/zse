using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// Dedicated UI Toolkit PlayMode suite for Issues #111 &amp; #112:
    /// - Weight-based scrollable backpack list (zero Tetris remnants, skill weight bonus readout)
    /// - Fixed 3-entry Secure Container list (X / 3 ITEMS, 4th item blocked, Raid-Only blocked)
    /// - Clickable equipment strip + live In-Raid modding UI (equipped, backpack, secure, quick-attach)
    /// - Lock notices while using an item / downed-or-dead &amp; zero bottom clipping of action buttons
    /// </summary>
    [TestFixture]
    public sealed class InventoryListAndRaidModdingUiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string InventoryUxmlPath = "Assets/_Project/UI/HUD/RaidInventoryOverlay.uxml";

        private GameObject _camGo;
        private GameObject _invGo;

        [TearDown]
        public void TearDown()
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
        public IEnumerator Issue112_ListInventory_UnlimitedBackpack_WeightBarWithSkillBonus_And_ThreeEntrySecureCap()
        {
            yield return SetupOverlayFixture();
            RaidInventoryOverlayController overlay = _invGo.GetComponent<RaidInventoryOverlayController>();

            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            CrewAndSkillsConfig csCfg = CrewAndSkillsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(cfg, csCfg, wCat);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var infection = new InfectionState(InfectionConfig.Default());
            var survival = new PlayerSurvivalState(SurvivalConfig.Default());

            // Apply 4 ranks of Carry Weight skill (+10.0 kg bonus) via public API.
            session.Profile.SetSkillRank("skill_strength_carry", 4);
            PlayerProgressionModifiers skillMods = session.ComputeProgressionModifiers();
            Assert.That(skillMods.CarryWeightBonusKg, Is.EqualTo(10.0f).Within(0.01f));

            Assert.That(session.TryStartRaid(cfg.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(session.CurrentRaid.BackpackGrid.IsUnlimitedList, Is.True);
            Assert.That(session.CurrentRaid.SecureGrid.MaxEntries, Is.EqualTo(3));

            // Add 35 non-stackable items to exceed old 30-cell Tetris grid limit.
            for (int i = 0; i < 35; i++)
            {
                Assert.That(session.TryAddRaidLoot("melee_combat_knife", 1, preferSecureContainer: false), Is.True);
            }

            // Fill Secure Container to exact 3-entry cap; 4th distinct item must fail.
            session.CurrentRaid.SecureGrid.Clear();
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("med_antidote", 1), Is.True);
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("mod_suppressor", 1), Is.True);
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("mod_red_dot", 1), Is.True);
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("mod_tactical_stock", 1), Is.False);

            survival.ApplyProgressionModifiers(skillMods);
            survival.UpdateCarryWeight(session.CurrentRaid.ComputeTotalCarriedWeightKg(cfg, wCat));
            combat.ResetFromRaidLoadout(session.CurrentRaid, cfg.AmmoItemId, wCat);

            overlay.SetOpen(true);
            overlay.ApplyState(session, combat, infection, survival);
            for (int i = 0; i < 4; i++) simulate.FrameUpdate();

            // Zero Tetris remnants anywhere in header/badges/controls
            Assert.That(rootVisualElement.Q("inv-btn-rotate"), Is.Null);
            Assert.That(rootVisualElement.Q("inv-inspect-size"), Is.Null);
            Assert.That(rootVisualElement.Q("inv-backpack-grid-frame"), Is.Null);
            Assert.That(rootVisualElement.Q("inv-secure-grid-frame"), Is.Null);
            Assert.That(rootVisualElement.Q<Label>(className: "inv-eyebrow").text, Does.Contain("GEWICHTSLISTE"));
            Assert.That(rootVisualElement.Q<Label>(className: "inv-eyebrow").text, Does.Not.Contain("TETRIS"));

            Label bpBadge = rootVisualElement.Q<Label>("inv-backpack-cells");
            Label secBadge = rootVisualElement.Q<Label>("inv-secure-cells");
            Label weightLabel = rootVisualElement.Q<Label>("inv-weight-bar-label");
            Label weightEffects = rootVisualElement.Q<Label>("inv-weight-bar-effects");
            Assert.That(bpBadge.text, Does.Contain("POSTEN"));
            Assert.That(bpBadge.text, Does.Contain("kg"));
            Assert.That(bpBadge.text, Does.Not.Contain("ZELLEN"));
            Assert.That(secBadge.text, Is.EqualTo("3 / 3 PLÄTZE"));
            Assert.That(weightLabel.text, Does.Contain("kg"));
            Assert.That(weightEffects.text, Does.Contain("Arm-Ausdauer unberührt"));
            Assert.That(weightEffects.text, Does.Contain("+10.0 kg Skill"));

            // ScrollView hosts > 30 list rows cleanly.
            ScrollView bpScroll = rootVisualElement.Q<ScrollView>("inv-backpack-scroll");
            VisualElement bpList = rootVisualElement.Q("inv-backpack-list");
            Assert.That(bpScroll, Is.Not.Null);
            Assert.That(bpList.childCount, Is.GreaterThanOrEqualTo(35));

            // Selecting a Raid-Only item (outpost key) blocks Secure transfer cleanly.
            Assert.That(session.TryAddRaidLoot(RaiderLootPlanner.OutpostKeyItemId, 1, preferSecureContainer: false), Is.True);
            GridItemPlacement keyItem = FindPlacement(session.CurrentRaid.BackpackGrid, RaiderLootPlanner.OutpostKeyItemId);
            Assert.That(keyItem, Is.Not.Null);
            overlay.ApplyState(session, combat, infection, survival);
            overlay.SelectItem(keyItem.InstanceId, false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Button transferBtn = rootVisualElement.Q<Button>("inv-btn-transfer");
            Assert.That(transferBtn.enabledSelf, Is.False);
            Assert.That(transferBtn.text, Is.EqualTo("NUR IN-RAID"));
        }

        [UnityTest]
        public IEnumerator Issue111_ModdingUi_EquippedBackpackSecure_QuickAttach_LockStates_AndNoActionClipping()
        {
            yield return SetupOverlayFixture();
            RaidInventoryOverlayController overlay = _invGo.GetComponent<RaidInventoryOverlayController>();

            ItemsAndLoadoutsConfig cfg = ItemsAndLoadoutsConfig.Default();
            WeaponCatalogConfig wCat = WeaponCatalogConfig.Default();
            var session = new HubRaidSession(cfg, weaponCatalog: wCat);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var infection = new InfectionState(InfectionConfig.Default());
            var survival = new PlayerSurvivalState(SurvivalConfig.Default());

            session.Profile.AddToStash("gun_carbine_556", 1);
            var sel = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 60,
                putAntidoteInSecureContainer: false,
                bandageCount: 1,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_carbine_556",
                ammoItemId: "ammo_556");
            Assert.That(session.TryStartRaid(sel), Is.True);

            // Backpack weapon, Secure weapon, and mods across slots.
            Assert.That(session.TryAddRaidLoot("gun_dmr_sks", 1, preferSecureContainer: false), Is.True);
            Assert.That(session.CurrentRaid.TryAddInitialSecureItem("gun_pistol_9mm", 1), Is.True);
            Assert.That(session.TryAddRaidLoot("mod_suppressor", 2, preferSecureContainer: false), Is.True);
            Assert.That(session.TryAddRaidLoot("mod_scope_3x", 1, preferSecureContainer: false), Is.True);
            Assert.That(session.TryAddRaidLoot("mod_extended_mag", 1, preferSecureContainer: false), Is.True);
            Assert.That(session.TryAddRaidLoot("mod_tactical_light", 1, preferSecureContainer: false), Is.True);
            Assert.That(session.TryAddRaidLoot("mod_vertical_grip", 1, preferSecureContainer: false), Is.True);
            Assert.That(session.TryAddRaidLoot("mod_tactical_stock", 1, preferSecureContainer: false), Is.True);

            combat.ResetFromRaidLoadout(session.CurrentRaid, "ammo_556", wCat);
            survival.UpdateCarryWeight(session.CurrentRaid.ComputeTotalCarriedWeightKg(cfg, wCat));

            overlay.AttachModRequested += (target, instId, modId, prefInst, prefSec) =>
            {
                session.TryAttachModInRaid(target, instId, modId, combat, survival, false, prefInst, prefSec, wCat);
                overlay.ApplyState(session, combat, infection, survival);
            };
            overlay.DetachModRequested += (target, instId, flag) =>
            {
                session.TryDetachModInRaid(target, instId, flag, combat, survival, false, wCat);
                overlay.ApplyState(session, combat, infection, survival);
            };

            overlay.SetOpen(true);
            overlay.ApplyState(session, combat, infection, survival);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // 1. Click equipped firearm slot in top strip -> highlighted & all 6 mod slots shown.
            VisualElement firearmSlot = rootVisualElement.Q("inv-equip-slot-firearm");
            Assert.That(firearmSlot, Is.Not.Null);
            using (var click = ClickEvent.GetPooled())
            {
                click.target = firearmSlot;
                firearmSlot.SendEvent(click);
            }
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(overlay.IsEquippedFirearmSelected, Is.True);
            Assert.That(firearmSlot.ClassListContains("inv-equip-slot-selected"), Is.True);
            Assert.That(rootVisualElement.Q("inv-mod-slot-card-Muzzle"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("inv-mod-slot-card-Optic"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("inv-mod-slot-card-Magazine"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("inv-mod-slot-card-Rail"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("inv-mod-slot-card-Underbarrel"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("inv-mod-slot-card-Stock"), Is.Not.Null);

            // Attach Suppressor, 3x Scope, Extended Mag, Vertical Grip, Stock on active firearm.
            ClickButton(rootVisualElement.Q<Button>("inv-mod-attach-Muzzle-mod_suppressor"));
            ClickButton(rootVisualElement.Q<Button>("inv-mod-attach-Optic-mod_scope_3x"));
            ClickButton(rootVisualElement.Q<Button>("inv-mod-attach-Magazine-mod_extended_mag"));
            ClickButton(rootVisualElement.Q<Button>("inv-mod-attach-Underbarrel-mod_vertical_grip"));
            ClickButton(rootVisualElement.Q<Button>("inv-mod-attach-Stock-mod_tactical_stock"));
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That((session.CurrentRaid.FirearmAttachments & WeaponAttachmentFlags.Suppressor) != 0, Is.True);
            Assert.That((session.CurrentRaid.FirearmAttachments & WeaponAttachmentFlags.Scope3x) != 0, Is.True);
            Assert.That((session.CurrentRaid.FirearmAttachments & WeaponAttachmentFlags.ExtendedMagazine) != 0, Is.True);
            Assert.That((session.CurrentRaid.FirearmAttachments & WeaponAttachmentFlags.VerticalGrip) != 0, Is.True);
            Assert.That((session.CurrentRaid.FirearmAttachments & WeaponAttachmentFlags.TacticalStock) != 0, Is.True);
            Assert.That(rootVisualElement.Q<Label>("inv-equip-mod-sd").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Label>("inv-equip-mod-opt").text, Is.EqualTo("[3X]"));
            Assert.That(rootVisualElement.Q<Label>("inv-equip-mod-mag").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Label>("inv-equip-mod-grp").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Label>("inv-equip-mod-stk").ClassListContains("hidden"), Is.False);

            // Action footer must stay strictly unclipped inside inspector panel.
            VisualElement inspPanel = rootVisualElement.Q("inv-inspector-panel");
            VisualElement actionsStack = rootVisualElement.Q(className: "inv-actions-stack");
            Assert.That(actionsStack.worldBound.yMax, Is.LessThanOrEqualTo(inspPanel.worldBound.yMax + 0.5f));

            // 2. Quick-attach mod_tactical_light directly from Backpack item view.
            GridItemPlacement lightMod = FindPlacement(session.CurrentRaid.BackpackGrid, "mod_tactical_light");
            Assert.That(lightMod, Is.Not.Null);
            overlay.SelectItem(lightMod.InstanceId, false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Button quickAttachBtn = rootVisualElement.Q<Button>("inv-btn-quick-attach-mod");
            Assert.That(quickAttachBtn.ClassListContains("hidden"), Is.False);
            Assert.That(quickAttachBtn.enabledSelf, Is.True);
            ClickButton(quickAttachBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That((session.CurrentRaid.FirearmAttachments & WeaponAttachmentFlags.TacticalLight) != 0, Is.True);
            Assert.That(rootVisualElement.Q<Label>("inv-equip-mod-lgt").ClassListContains("hidden"), Is.False);

            // 3. Modding a weapon inside Backpack (SKS) and inside Secure Container (Pistol).
            GridItemPlacement sks = FindPlacement(session.CurrentRaid.BackpackGrid, "gun_dmr_sks");
            Assert.That(sks, Is.Not.Null);
            overlay.SelectItem(sks.InstanceId, false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("inv-mod-attach-Muzzle-mod_suppressor"));
            simulate.FrameUpdate();
            Assert.That((sks.Attachments & WeaponAttachmentFlags.Suppressor) != 0, Is.True);
            ClickButton(rootVisualElement.Q<Button>("inv-mod-detach-Muzzle"));
            simulate.FrameUpdate();
            Assert.That((sks.Attachments & WeaponAttachmentFlags.Suppressor) == 0, Is.True);

            GridItemPlacement secPistol = FindPlacement(session.CurrentRaid.SecureGrid, "gun_pistol_9mm");
            Assert.That(secPistol, Is.Not.Null);
            overlay.SelectItem(secPistol.InstanceId, true);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            ClickButton(rootVisualElement.Q<Button>("inv-mod-attach-Muzzle-mod_suppressor"));
            simulate.FrameUpdate();
            Assert.That((secPistol.Attachments & WeaponAttachmentFlags.Suppressor) != 0, Is.True);

            // 4. Downed/Dead lock disables modding buttons and shows clear notice.
            overlay.SelectEquippedFirearm();
            overlay.ApplyState(session, combat, infection, survival, isDownedOrDead: true);
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Label>("inv-mod-lock-notice").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Button>("inv-mod-detach-Muzzle").enabledSelf, Is.False);

            // 5. Using item lock disables active firearm modding buttons.
            survival.SetVitalsForTesting(hunger: 50f, thirst: 50f, bleedStacks: 1);
            Assert.That(survival.TryUseItem(session, combat, infection, "med_bandage", null, false, completeImmediately: false).Succeeded, Is.True);
            overlay.ApplyState(session, combat, infection, survival, isDownedOrDead: false);
            simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Label>("inv-mod-lock-notice").ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Button>("inv-mod-detach-Muzzle").enabledSelf, Is.False);
        }

        private IEnumerator SetupOverlayFixture()
        {
            _camGo = new GameObject("InvListModTestCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _invGo = new GameObject("InvListModTestOverlay");
            _invGo.SetActive(false);
            PanelRenderer pr = _invGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(InventoryUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            _invGo.AddComponent<RaidInventoryOverlayController>();
            _invGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();
        }

        private static GridItemPlacement FindPlacement(InventoryGrid grid, string itemId)
        {
            for (int i = 0; i < grid.Placements.Count; i++)
            {
                if (grid.Placements[i].ItemId == itemId) return grid.Placements[i];
            }
            return null;
        }

        private static void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Attempted to click a null Button.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
    }

    /// <summary>
    /// Scene integration PlayMode tests on Map01_Lindenstrasse for live in-raid attachment updates
    /// (suppressor noise, 3x scope FOV zoom, tactical light, extended mag overflow &amp; reload cancel)
    /// and Host-authoritative Co-op firearm attachment RPC validation.
    /// </summary>
    [TestFixture]
    public sealed class InventoryListAndRaidModdingScenePlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Issue111_Map01_LiveAttachDetach_UpdatesNoiseOpticFovTacLight_MagOverflow_AndCancelsReload()
        {
            yield return LoadSceneAsync(Map01ScenePath);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.CombatBridge, Is.Not.Null);

            if (coord.CurrentPhase == GameLoopPhase.InRaid)
            {
                Assert.That(coord.RequestCompleteExtraction(isInfected: false), Is.True);
            }
            if (coord.CurrentPhase == GameLoopPhase.RaidSummary)
            {
                Assert.That(coord.RequestReturnToHub(), Is.True);
            }

            coord.Session.Profile.AddToStash("gun_carbine_556", 1);
            coord.Session.Profile.AddToStash("ammo_556", 60);
            var sel = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 60,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_carbine_556",
                ammoItemId: "ammo_556");
            Assert.That(coord.RequestStartRaid(sel), Is.True);
            Assert.That(coord.CombatBridge.RequestSwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            yield return null;

            Assert.That(coord.RequestAddRaidLoot("mod_suppressor", 1), Is.True);
            Assert.That(coord.RequestAddRaidLoot("mod_scope_3x", 1), Is.True);
            Assert.That(coord.RequestAddRaidLoot("mod_tactical_light", 1), Is.True);
            Assert.That(coord.RequestAddRaidLoot("mod_extended_mag", 1), Is.True);

            float baseNoise = coord.CombatBridge.ActiveFirearmStats.NoiseRadiusMeters;
            float baseAdsFov = coord.CombatBridge.TargetAdsFov;
            int baseMagCap = coord.CombatBridge.CombatState.ActiveFirearmMagazineCapacity;

            // 1. Suppressor immediately reduces noise & mounts 3D attachment if anchor exists.
            RaidWeaponModdingActionResult supRes = coord.RequestAttachRaidMod(
                RaidModWeaponTarget.EquippedFirearm, string.Empty, "mod_suppressor");
            yield return null;
            Assert.That(supRes.Succeeded, Is.True, supRes.MessageDe);
            Assert.That(coord.CombatBridge.ActiveFirearmStats.NoiseRadiusMeters, Is.LessThan(baseNoise));
            GameObject supGo = coord.CombatBridge.GetMountedAttachmentObject(WeaponAttachmentFlags.Suppressor);
            if (coord.CombatBridge.FindActiveFirearmAnchor(WeaponVisualCatalog.Shared.GetMountAnchorName(WeaponAttachmentFlags.Suppressor)) != null)
            {
                Assert.That(supGo, Is.Not.Null, "Mounted suppressor 3D GameObject should be active immediately.");
            }

            // 2. Scope 3x immediately tightens TargetAdsFov.
            RaidWeaponModdingActionResult optRes = coord.RequestAttachRaidMod(
                RaidModWeaponTarget.EquippedFirearm, string.Empty, "mod_scope_3x");
            yield return null;
            Assert.That(optRes.Succeeded, Is.True, optRes.MessageDe);
            Assert.That(coord.CombatBridge.TargetAdsFov, Is.LessThan(baseAdsFov - 6.0f));

            // 3. Tactical light immediately activates tactical light upgrade on combat bridge.
            RaidWeaponModdingActionResult lightRes = coord.RequestAttachRaidMod(
                RaidModWeaponTarget.EquippedFirearm, string.Empty, "mod_tactical_light");
            yield return null;
            Assert.That(lightRes.Succeeded, Is.True, lightRes.MessageDe);
            Assert.That(coord.CombatBridge.IsTacticalLightEquippedAndActive, Is.True);
            Assert.That(coord.CombatBridge.ActiveTacticalLightRangeMultiplier, Is.GreaterThan(1.0f));

            // 4. Extended mag expands capacity, fills mag, starts reload, then detaching cancels reload & returns overflow losslessly.
            RaidWeaponModdingActionResult magRes = coord.RequestAttachRaidMod(
                RaidModWeaponTarget.EquippedFirearm, string.Empty, "mod_extended_mag");
            yield return null;
            Assert.That(magRes.Succeeded, Is.True, magRes.MessageDe);
            int extMagCap = coord.CombatBridge.CombatState.ActiveFirearmMagazineCapacity;
            Assert.That(extMagCap, Is.GreaterThan(baseMagCap));

            Assert.That(coord.CombatBridge.RequestReload(), Is.True);
            for (int i = 0; i < 60 && coord.CombatBridge.CombatState.IsReloading; i++)
            {
                coord.CombatBridge.TickLocomotionAndTimers(0.1, false, false);
            }
            Assert.That(coord.CombatBridge.CombatState.AmmoInMagazine, Is.EqualTo(extMagCap));

            // Fire 1 round and start reloading, then detach extended magazine mid-reload!
            Assert.That(coord.CombatBridge.RequestAttack(Vector3.forward).Succeeded, Is.True);
            coord.CombatBridge.TickLocomotionAndTimers(0.5, false, false);
            int totalBeforeDetach = coord.CombatBridge.CombatState.TotalAmmo;
            Assert.That(coord.CombatBridge.RequestReload(), Is.True);
            Assert.That(coord.CombatBridge.CombatState.IsReloading, Is.True);

            RaidWeaponModdingActionResult detachRes = coord.RequestDetachRaidMod(
                RaidModWeaponTarget.EquippedFirearm, string.Empty, WeaponAttachmentFlags.ExtendedMagazine);
            yield return null;
            Assert.That(detachRes.Succeeded, Is.True, detachRes.MessageDe);
            Assert.That(detachRes.ReloadCancelled, Is.True, "Detaching magazine mod mid-reload must cancel active reload.");
            Assert.That(detachRes.MagOverflowRounds, Is.GreaterThan(0), "Excess rounds above base mag capacity must return to backpack.");
            Assert.That(coord.CombatBridge.CombatState.IsReloading, Is.False);
            Assert.That(coord.CombatBridge.CombatState.AmmoInMagazine, Is.EqualTo(baseMagCap));
            Assert.That(coord.CombatBridge.CombatState.TotalAmmo, Is.EqualTo(totalBeforeDetach));
            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("ammo_556"), Is.EqualTo(totalBeforeDetach));
        }

        [UnityTest]
        public IEnumerator Issue111_HostRpcValidation_SanitizesIncompatibleModsAndUpdatesReplicatedFlags()
        {
            yield return LoadSceneAsync(Map01ScenePath);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.ParticipantSystem, Is.Not.Null);

            ItemsAndLoadoutsConfig cfg = coord.Session.Config;
            WeaponCatalogConfig wCat = coord.WeaponCatalog ?? WeaponCatalogConfig.Default();
            const ulong remoteClientId = 77UL;
            var remoteLoadout = new ActiveRaidLoadout(
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_pistol_9mm",
                secureContainerCapacity: cfg.SecureContainerCapacity,
                config: cfg,
                ammoItemId: "ammo_9mm");
            Assert.That(remoteLoadout.TryAddInitialBackpackItem("ammo_9mm", 24), Is.True);

            CoopRaidParticipantState p = coord.ParticipantSystem.RegisterOrUpdateParticipant(
                remoteClientId,
                "ModRpcClient",
                remoteLoadout,
                maxHealth: 100f,
                maxLegStamina: 100f,
                maxArmStamina: 100f,
                ammoInMag: 12,
                ammoReserve: 12,
                initialPosition: SimVector3.Zero,
                equippedWeaponIndex: 1,
                weaponCatalog: wCat);
            Assert.That(p, Is.Not.Null);

            WeaponAttachmentFlags requested =
                WeaponAttachmentFlags.Suppressor |
                WeaponAttachmentFlags.ExtendedMagazine |
                WeaponAttachmentFlags.Scope6x; // incompatible with 9mm pistol
            WeaponAttachmentFlags expectedSanitized = wCat.SanitizeAttachmentsForWeapon("gun_pistol_9mm", requested);

            coord.ApplyClientFirearmAttachmentsUpdateOnHost(remoteClientId, requested, reportedBackpackAmmoTotal: 24);
            yield return null;

            Assert.That(p.ActiveAttachments, Is.EqualTo(expectedSanitized));
            Assert.That((p.ActiveAttachments & WeaponAttachmentFlags.Suppressor) != 0, Is.True);
            Assert.That((p.ActiveAttachments & WeaponAttachmentFlags.Scope6x) == 0, Is.True,
                "Host must reject incompatible attachments (Scope6x on 9mm pistol).");
            Assert.That(p.AmmoInMag + p.AmmoReserve, Is.EqualTo(24));
        }

        [UnityTest]
        public IEnumerator Capture_HubLoadoutAndRaidInventory_1080pScreenshots_ToTemp()
        {
#if UNITY_EDITOR
            // 1. Hub Loadout screen (vertical backpack list + weight bar + 3-slot secure container)
            string tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_verify_111_112_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempSaveRoot);
            try
            {
                yield return LoadSceneAsync("Assets/_Project/Scenes/Hub_Bunker.unity");
                ZseGameApp app = ZseGameApp.Instance;
                HubBunkerUiController hubUi = Object.FindAnyObjectByType<HubBunkerUiController>();
                HubBunkerSceneController sceneCtrl = Object.FindAnyObjectByType<HubBunkerSceneController>();
                Assert.That(app, Is.Not.Null);
                Assert.That(hubUi, Is.Not.Null);
                Assert.That(sceneCtrl, Is.Not.Null);

                app.ConfigureIsolatedSaveStore(tempSaveRoot, reloadCatalog: true);
                app.CreateProfile("VisualAudit");
                PlayerProfileState prof = app.Session.Profile;
                prof.AddToStash("gun_carbine_556", 1, WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic);
                prof.AddToStash("ammo_556", 60);
                prof.AddToStash("mod_extended_mag", 1);
                prof.AddToStash("loot_med_kit", 2);
                prof.AddToStash("loot_electronics", 2);
                prof.AddToStash("loot_fuel_canister", 1);
                prof.SetSkillRank("skill_strength_carry", 2);
                prof.TryPackItemFromStashToLoadout("ammo_9mm", 36, toSecureContainer: false);
                prof.TryPackItemFromStashToLoadout("med_bandage", 2, toSecureContainer: false);
                prof.TryPackItemFromStashToLoadout("loot_med_kit", 1, toSecureContainer: false);
                prof.TryPackItemFromStashToLoadout("loot_canned_food", 2, toSecureContainer: false);
                prof.TryPackItemFromStashToLoadout("loot_electronics", 1, toSecureContainer: false);
                prof.TryPackItemFromStashToLoadout("gun_carbine_556", 1, toSecureContainer: false);
                prof.TryPackItemFromStashToLoadout("med_antidote", 1, toSecureContainer: true);
                prof.TryPackItemFromStashToLoadout("mod_extended_mag", 1, toSecureContainer: true);

                hubUi.SetMainMenuVisible(false);
                hubUi.SelectTab(HubBunkerTab.Loadout, notify: false);
                sceneCtrl.PushStateToUi();
                yield return null;
                yield return null;
                yield return CaptureScreenPng("Temp/verify_hub_loadout_1080p.png");
            }
            finally
            {
                try { Directory.Delete(tempSaveRoot, recursive: true); } catch (IOException) { }
            }

            // 2. Raid Inventory Overlay (backpack list + weight bar + 3-slot secure + active firearm selected with mod slots)
            yield return LoadSceneAsync(Map01ScenePath);
            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);
            if (coord.Session.Phase == GameLoopPhase.InRaid)
            {
                coord.Session.CompleteExtraction(false, 1.0, 0);
                coord.RequestReturnToHub();
            }

            coord.Session.Profile.AddToStash("gun_carbine_556", 1, WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x);
            coord.Session.Profile.AddToStash("ammo_556", 48);
            var sel = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 48,
                putAntidoteInSecureContainer: true,
                bandageCount: 2,
                medkitCount: 1,
                foodCount: 1,
                waterCount: 1,
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_carbine_556",
                ammoItemId: "ammo_556",
                firearmAttachments: WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Scope3x);
            Assert.That(coord.RequestStartRaid(sel), Is.True);
            coord.RequestAddRaidLoot("mod_extended_mag", 1, preferSecureContainer: false);
            coord.RequestAddRaidLoot("mod_tactical_light", 1, preferSecureContainer: false);
            coord.RequestAddRaidLoot("mod_vertical_grip", 1, preferSecureContainer: false);
            coord.RequestAddRaidLoot("gun_pistol_9mm", 1, preferSecureContainer: false);
            coord.RequestAddRaidLoot("loot_electronics", 2, preferSecureContainer: false);
            coord.RequestAddRaidLoot("loot_med_kit", 1, preferSecureContainer: true);
            yield return null;

            coord.SetInventoryOverlayOpen(true);
            yield return null;
            coord.InventoryOverlay.SelectEquippedFirearm();
            yield return null;
            yield return null;
            yield return CaptureScreenPng("Temp/verify_raid_inventory_1080p.png");
            coord.SetInventoryOverlayOpen(false);
            yield return null;
#else
            yield return null;
#endif
        }

        private static IEnumerator CaptureScreenPng(string relativePath)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null)
            {
                yield break;
            }

            try
            {
                string fullPath = Path.Combine(Directory.GetCurrentDirectory(), relativePath);
                string dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            }
            finally
            {
                Object.Destroy(tex);
            }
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
