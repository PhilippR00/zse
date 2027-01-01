using System;
using System.Collections;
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
    /// M4.3 Part A UI Toolkit & Icon PlayMode tests.
    /// Kept strictly separate from LoadSceneAsync tests per RuntimeUITestFixture isolation rule.
    /// </summary>
    [TestFixture]
    public sealed class Milestone43ModdingUiAndHudTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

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
            _camGo = new GameObject("M43HubUiTestCamera");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("M43HubUiTest");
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

        private static HubRaidSession CreateRichModdingSession(
            out ProfileCatalogState catalog,
            out ItemsAndLoadoutsConfig itemsCfg,
            out TraderCatalogConfig traderCfg,
            out BunkerAndCraftingConfig bunkerCfg)
        {
            itemsCfg = JsonConfigLoader.LoadItemsAndLoadouts(LoadDataTextAsset("items_and_loadouts.json"));
            traderCfg = JsonConfigLoader.LoadTraderCatalog(LoadDataTextAsset("traders.json"));
            bunkerCfg = JsonConfigLoader.LoadBunkerAndCrafting(LoadDataTextAsset("bunker_and_crafting.json"));
            catalog = new ProfileCatalogState();
            ProfileSaveRecord profile = catalog.CreateProfile("ModTester", itemsCfg, new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profile, itemsCfg);
            session.ConfigureWeaponCatalog(JsonConfigLoader.LoadWeaponCatalog(LoadDataTextAsset("weapons.json")));

            session.Profile.AddCredits(2500);
            session.Profile.TryAddToStashAtomic("melee_combat_knife", 1);
            session.Profile.TryAddToStashAtomic("melee_fire_axe", 1);
            session.Profile.TryAddToStashAtomic("gun_smg_9mm", 1);
            session.Profile.TryAddToStashAtomic("gun_shotgun_12g", 1);
            session.Profile.TryAddToStashAtomic("gun_carbine_556", 1);
            session.Profile.TryAddToStashAtomic("ammo_12g", 16);
            session.Profile.TryAddToStashAtomic("ammo_556", 36);
            session.Profile.TryAddToStashAtomic("mod_suppressor", 1);
            session.Profile.TryAddToStashAtomic("mod_red_dot", 1);
            session.Profile.TryAddToStashAtomic("mod_extended_mag", 1);
            session.Profile.TryAddToStashAtomic("mod_tactical_light", 1);
            return session;
        }

        private static void WireSessionModCallbacks(HubBunkerUiController ui, HubRaidSession session, ItemsAndLoadoutsConfig itemsCfg, TraderCatalogConfig traderCfg, BunkerAndCraftingConfig bunkerCfg, ProfileCatalogState catalog)
        {
            ui.WeaponSelectRequested += (slot, weaponId) =>
            {
                WeaponModdingActionResult res = session.TrySelectWeapon(slot, weaponId);
                ui.SetLoadoutModFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    LoadoutSelection current = ui.GetSelectedLoadout();
                    LoadoutSelection updated = session.CreateCurrentLoadoutSelection(
                        current.TakeMelee,
                        current.TakeFirearm,
                        Math.Min(current.AmmoCount, session.Profile.Stash.GetCount(session.Profile.SelectedAmmoItemId)),
                        current.PutAntidoteInSecureContainer,
                        current.BandageCount,
                        current.MedkitCount,
                        current.FoodCount,
                        current.WaterCount);
                    ui.BeginBatchUpdate();
                    ui.SetSelectedLoadout(updated, notify: false);
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                    ui.EndBatchUpdate();
                }
            };

            ui.ModAttachRequested += modItemId =>
            {
                WeaponModdingActionResult res = session.TryAttachMod(modItemId);
                ui.SetLoadoutModFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                }
            };

            ui.ModDetachRequested += flag =>
            {
                WeaponModdingActionResult res = session.TryDetachMod(flag);
                ui.SetLoadoutModFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                }
            };

            ui.WeaponInstanceSelectInSlotRequested += (slotIndex, stashInstanceId) =>
            {
                WeaponModdingActionResult res = session.TrySelectWeaponInstanceInSlot(slotIndex, stashInstanceId);
                ui.SetLoadoutModFeedback(res.MessageDe, !res.Succeeded);
                ui.SetModdingFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    PlayerProfileState p = session.Profile;
                    LoadoutSelection current = ui.GetSelectedLoadout();
                    bool takeSlot1 = slotIndex == 0
                        ? true
                        : (current.TakeSlot1 && !string.IsNullOrWhiteSpace(p.SelectedSlot1WeaponId));
                    bool takeSlot2 = slotIndex == 1
                        ? true
                        : (current.TakeSlot2 && !string.IsNullOrWhiteSpace(p.SelectedSlot2WeaponId));
                    string activeAmmo = p.SelectedAmmoItemId;
                    int availAmmo = !string.IsNullOrWhiteSpace(activeAmmo) ? p.Stash.GetCount(activeAmmo) : 0;
                    LoadoutSelection updated = new LoadoutSelection(
                        takeSlot1,
                        p.SelectedSlot1WeaponId,
                        p.EquippedSlot1Attachments,
                        takeSlot2,
                        p.SelectedSlot2WeaponId,
                        p.EquippedSlot2Attachments,
                        Math.Min(current.AmmoCount, availAmmo),
                        current.PutAntidoteInSecureContainer,
                        current.BandageCount,
                        current.MedkitCount,
                        current.FoodCount,
                        current.WaterCount,
                        p.SelectedSlot1AmmoItemId,
                        p.SelectedSlot2AmmoItemId);
                    ui.BeginBatchUpdate();
                    ui.SetSelectedLoadout(updated, notify: false);
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                    ui.EndBatchUpdate();
                }
            };

            ui.ModAttachInstanceRequested += (target, modItemId) =>
            {
                WeaponModdingActionResult res = session.TryAttachModToInstance(target, modItemId);
                ui.SetModdingFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                }
            };

            ui.ModDetachInstanceRequested += (target, flag) =>
            {
                WeaponModdingActionResult res = session.TryDetachModFromInstance(target, flag);
                ui.SetModdingFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                }
            };

            ui.ModDetachAllInstanceRequested += target =>
            {
                WeaponModdingActionResult res = session.TryDetachAllModsFromInstance(target);
                ui.SetModdingFeedback(res.MessageDe, !res.Succeeded);
                if (res.Succeeded)
                {
                    ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
                }
            };
        }

        [UnityTest]
        public IEnumerator HubLoadout_WeaponSelectorsSyncCaliberAndAll11NewIconsLoad()
        {
            var iconLookup = new ItemIconLookup();
            string[] newItemIds =
            {
                "melee_combat_knife",
                "melee_fire_axe",
                "gun_smg_9mm",
                "gun_shotgun_12g",
                "gun_carbine_556",
                "ammo_12g",
                "ammo_556",
                "mod_suppressor",
                "mod_red_dot",
                "mod_extended_mag",
                "mod_tactical_light"
            };
            ItemCategory[] newCats =
            {
                ItemCategory.MeleeWeapon,
                ItemCategory.MeleeWeapon,
                ItemCategory.Firearm,
                ItemCategory.Firearm,
                ItemCategory.Firearm,
                ItemCategory.Ammo,
                ItemCategory.Ammo,
                ItemCategory.WeaponAttachment,
                ItemCategory.WeaponAttachment,
                ItemCategory.WeaponAttachment,
                ItemCategory.WeaponAttachment
            };

            for (int i = 0; i < newItemIds.Length; i++)
            {
                Texture2D tex = iconLookup.Resolve(newItemIds[i], newCats[i]);
                Assert.That(tex, Is.Not.Null, $"Expected UI icon in Resources/UI/Icons for '{newItemIds[i]}'.");
                Assert.That(tex.width, Is.LessThanOrEqualTo(512));
                Assert.That(tex.height, Is.LessThanOrEqualTo(512));
            }

            HubBunkerUiController ui = SetupHubUi(out PanelRenderer pr);
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            HubRaidSession session = CreateRichModdingSession(
                out ProfileCatalogState catalog,
                out ItemsAndLoadoutsConfig itemsCfg,
                out TraderCatalogConfig traderCfg,
                out BunkerAndCraftingConfig bunkerCfg);
            WireSessionModCallbacks(ui, session, itemsCfg, traderCfg, bunkerCfg, catalog);

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
            ui.SelectTab(HubBunkerTab.Loadout, notify: false);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // Issue #42: Weapon selection via drag & drop from Stash list into explicit weapon drop slots
            DragStashCardToSlot("stash-item-melee_combat_knife", "loadout-melee-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_shotgun_12g"), "loadout-firearm-drop-slot");
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(session.Profile.SelectedMeleeWeaponId, Is.EqualTo("melee_combat_knife"));
            Assert.That(session.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(session.Profile.SelectedAmmoItemId, Is.EqualTo("ammo_12g"));
            Assert.That(rootVisualElement.Q<Label>("hub-loadout-weight-pill"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Label>("loadout-melee-title").text, Does.Contain("Kampfmesser"));
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-title").text, Does.Contain("Schrotflinte"));
            Assert.That(rootVisualElement.Q("slot-melee-value"), Is.Null);
            Assert.That(rootVisualElement.Q("slot-firearm-value"), Is.Null);

            ScrollView loadoutScroll = rootVisualElement.Q<ScrollView>("loadout-right-scroll");
            Button slot2ModBtn = rootVisualElement.Q<Button>("loadout-slot2-mod-btn");
            Assert.That(slot2ModBtn, Is.Not.Null);
            loadoutScroll?.ScrollTo(slot2ModBtn);
            simulate.FrameUpdate();
            simulate.Click(slot2ModBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Modding));
            Assert.That(rootVisualElement.Q<Label>("modding-stat-damage").text, Does.Contain("×8"));

            ui.SelectTab(HubBunkerTab.Loadout, notify: false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_carbine_556"), "loadout-firearm-drop-slot");
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();
            Assert.That(session.Profile.SelectedAmmoItemId, Is.EqualTo("ammo_556"));
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-title").text, Does.Contain("Karabiner"));
        }

        [UnityTest]
        public IEnumerator HubLoadout_FourSlotModAttachDetach_AndIncompatibilityOrFullStashFeedback()
        {
            HubBunkerUiController ui = SetupHubUi(out PanelRenderer pr);
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            HubRaidSession session = CreateRichModdingSession(
                out ProfileCatalogState catalog,
                out ItemsAndLoadoutsConfig itemsCfg,
                out TraderCatalogConfig traderCfg,
                out BunkerAndCraftingConfig bunkerCfg);
            WireSessionModCallbacks(ui, session, itemsCfg, traderCfg, bunkerCfg, catalog);

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
            ui.SelectTab(HubBunkerTab.Loadout, notify: false);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // 1. Switch to 12G Shotgun via Drag & Drop, open MODDING tab, verify incompatible Suppressor is omitted and rejected atomically
            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_shotgun_12g"), "loadout-firearm-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            ScrollView loadoutScroll = rootVisualElement.Q<ScrollView>("loadout-right-scroll");
            Button slot2ModBtnShotgun = rootVisualElement.Q<Button>("loadout-slot2-mod-btn");
            Assert.That(slot2ModBtnShotgun, Is.Not.Null);
            loadoutScroll?.ScrollTo(slot2ModBtnShotgun);
            simulate.FrameUpdate();
            simulate.Click(slot2ModBtnShotgun);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Modding));
            Assert.That(rootVisualElement.Q("modding-slot-card-Muzzle"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Button>("modding-attach-btn-mod_suppressor"), Is.Null,
                "Incompatible Suppressor must not offer an attach button on 12G Shotgun.");

            WeaponModdingActionResult incompatRes = session.TryAttachModToInstance(ui.SelectedModdingTarget, "mod_suppressor");
            Assert.That(incompatRes.Succeeded, Is.False);
            Assert.That(incompatRes.MessageDe, Does.Contain("nicht kompatibel"));
            Assert.That(session.Profile.EquippedFirearmAttachments & WeaponAttachmentFlags.Suppressor, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));

            // 2. Switch to 5.56 Carbine via Drag & Drop, open MODDING tab, and mount all 4 mods from StashGrid
            ui.SelectTab(HubBunkerTab.Loadout, notify: false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_carbine_556"), "loadout-firearm-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Button slot2ModBtnCarbine = rootVisualElement.Q<Button>("loadout-slot2-mod-btn");
            Assert.That(slot2ModBtnCarbine, Is.Not.Null);
            loadoutScroll?.ScrollTo(slot2ModBtnCarbine);
            simulate.FrameUpdate();
            simulate.Click(slot2ModBtnCarbine);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Modding));

            ScrollView modSlotsScroll = rootVisualElement.Q<ScrollView>("modding-slots-scroll");
            string[] modAttachButtons =
            {
                "modding-attach-btn-mod_suppressor",
                "modding-attach-btn-mod_red_dot",
                "modding-attach-btn-mod_extended_mag",
                "modding-attach-btn-mod_tactical_light"
            };
            for (int m = 0; m < modAttachButtons.Length; m++)
            {
                Button btn = rootVisualElement.Q<Button>(modAttachButtons[m]);
                Assert.That(btn, Is.Not.Null, $"Missing mod button '{modAttachButtons[m]}'.");
                modSlotsScroll?.ScrollTo(btn);
                simulate.FrameUpdate();
                simulate.Click(btn);
                for (int f = 0; f < 2; f++) simulate.FrameUpdate();
            }

            WeaponAttachmentFlags allFour =
                WeaponAttachmentFlags.Suppressor |
                WeaponAttachmentFlags.Optic |
                WeaponAttachmentFlags.ExtendedMagazine |
                WeaponAttachmentFlags.TacticalLight;
            Assert.That(session.Profile.EquippedFirearmAttachments, Is.EqualTo(allFour));
            Assert.That(session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(session.Profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(0));
            Assert.That(session.Profile.Stash.GetCount("mod_extended_mag"), Is.EqualTo(0));
            Assert.That(session.Profile.Stash.GetCount("mod_tactical_light"), Is.EqualTo(0));

            Assert.That(rootVisualElement.Q<Label>("modding-detail-badges-pill").text, Is.EqualTo("[SD] [OPT] [MAG] [LGT]"));
            Assert.That(rootVisualElement.Q<Label>("modding-stat-noise").text, Does.Contain("[SD]"));
            Assert.That(int.Parse(rootVisualElement.Q<Label>("modding-stat-magazine").text), Is.GreaterThan(24));

            ui.SelectTab(HubBunkerTab.Loadout, notify: false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Label>("stat-noise-value").text, Does.StartWith("LEISE"));

            // 3. Issue #198: Unlimited Stash accepts 200+ items and never blocks mod detach
            for (int fill = 0; fill < 200; fill++)
            {
                Assert.That(session.Profile.TryAddToStashAtomic("melee_combat_knife", 1), Is.True);
            }
            Assert.That(session.Profile.StashGrid.IsUnlimitedList, Is.True);
            ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
            ui.SelectTab(HubBunkerTab.Modding, notify: false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            // 4. Detach suppressor returns it atomically to unlimited StashGrid even with 200+ items
            Button detachMuzzleBtn = rootVisualElement.Q<Button>("modding-detach-btn-Muzzle");
            Assert.That(detachMuzzleBtn, Is.Not.Null);
            modSlotsScroll?.ScrollTo(detachMuzzleBtn);
            simulate.FrameUpdate();
            simulate.Click(detachMuzzleBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.Profile.EquippedFirearmAttachments & WeaponAttachmentFlags.Suppressor, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
            ui.SelectTab(HubBunkerTab.Loadout, notify: false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Label>("stat-noise-value").text, Does.StartWith("LAUT"));
        }

        [UnityTest]
        public IEnumerator HubLoadout_Issues41And42_StashPreviewRemoved_AndWeaponDropSlotsWorkEndToEnd()
        {
            HubBunkerUiController ui = SetupHubUi(out PanelRenderer pr);
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            HubRaidSession session = CreateRichModdingSession(
                out ProfileCatalogState catalog,
                out ItemsAndLoadoutsConfig itemsCfg,
                out TraderCatalogConfig traderCfg,
                out BunkerAndCraftingConfig bunkerCfg);
            WireSessionModCallbacks(ui, session, itemsCfg, traderCfg, bunkerCfg, catalog);

            int loadoutChangedCount = 0;
            LoadoutSelection lastLoadout = ui.GetSelectedLoadout();
            ui.LoadoutChanged += sel =>
            {
                loadoutChangedCount++;
                lastLoadout = sel;
            };

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
            ui.SelectTab(HubBunkerTab.Loadout, notify: false);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // Issue #41: Stash preview box removed, item list + summary retained
            Assert.That(rootVisualElement.Q("stash-grid-preview-box"), Is.Null);
            Assert.That(rootVisualElement.Q("hub-stash-grid-frame"), Is.Null);
            Assert.That(rootVisualElement.Q("stash-capacity-value"), Is.Null);
            Assert.That(rootVisualElement.Q("stash-capacity-fill"), Is.Null);
            Assert.That(rootVisualElement.Q<ScrollView>("stash-scroll"), Is.Not.Null);
            Assert.That(rootVisualElement.Q("stash-list").childCount, Is.GreaterThan(0));
            Assert.That(rootVisualElement.Q("loadout-stash-summary"), Is.Null, "Redundant #loadout-stash-summary must be removed (#252).");

            // Issue #42: Legacy AKTIV buttons and pill strips removed
            Assert.That(rootVisualElement.Q<Button>("toggle-melee-button"), Is.Null);
            Assert.That(rootVisualElement.Q<Button>("toggle-firearm-button"), Is.Null);
            Assert.That(rootVisualElement.Q("loadout-melee-choices"), Is.Null);
            Assert.That(rootVisualElement.Q("loadout-firearm-choices"), Is.Null);

            VisualElement meleeSlot = rootVisualElement.Q("loadout-melee-drop-slot");
            VisualElement firearmSlot = rootVisualElement.Q("loadout-firearm-drop-slot");
            VisualElement stashPanel = rootVisualElement.Q("stash-panel");
            Button slot1ModBtn = rootVisualElement.Q<Button>("loadout-slot1-mod-btn");
            Button slot2ModBtn = rootVisualElement.Q<Button>("loadout-slot2-mod-btn");
            Assert.That(meleeSlot, Is.Not.Null);
            Assert.That(firearmSlot, Is.Not.Null);
            Assert.That(rootVisualElement.Q("loadout-modding-panel"), Is.Null, "Legacy modding panel must be removed from AUSRÜSTUNG.");
            Assert.That(slot1ModBtn, Is.Not.Null);
            Assert.That(slot2ModBtn, Is.Not.Null);
            Assert.That(stashPanel, Is.Not.Null);

            // Default start state: equipped weapons visible in slots, Slot 2 MODDEN → button visible, stash still holds weapons with badge
            string initialMeleeId = session.Profile.SelectedMeleeWeaponId;
            string initialFirearmId = session.Profile.SelectedFirearmWeaponId;
            string initialFirearmInstId = session.Profile.GetSelectedInstanceIdInSlot(1);
            int initialMeleeCount = session.Profile.Stash.GetCount(initialMeleeId);
            int initialFirearmCount = session.Profile.Stash.GetCount(initialFirearmId);
            Assert.That(meleeSlot.ClassListContains("loadout-weapon-drop-slot-equipped"), Is.True);
            Assert.That(firearmSlot.ClassListContains("loadout-weapon-drop-slot-equipped"), Is.True);
            Assert.That(slot1ModBtn.ClassListContains("hidden"), Is.True);
            Assert.That(slot2ModBtn.ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Label>("loadout-melee-status-pill").text, Is.EqualTo("AUSGERÜSTET"));
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-status-pill").text, Is.EqualTo("AUSGERÜSTET"));
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-" + initialMeleeId), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-" + initialFirearmInstId), Is.Not.Null);

            // Plain left click inside occupied slot must NOT unequip
            ScrollView loadoutScroll = rootVisualElement.Q<ScrollView>("loadout-right-scroll");
            loadoutScroll?.ScrollTo(meleeSlot);
            simulate.FrameUpdate();
            Vector2 meleeCenter = meleeSlot.worldBound.center;
            DispatchPointerDown(meleeSlot, 0, meleeCenter);
            DispatchPointerUp(rootVisualElement, 0, meleeCenter);
            simulate.FrameUpdate();
            Assert.That(ui.GetSelectedLoadout().TakeMelee, Is.True);

            // Unequip Melee via × button -> placeholder state, paper-doll Leer, stash badge gone, weapon retained in Stash
            Button meleeUnequipBtn = rootVisualElement.Q<Button>("loadout-melee-unequip-button");
            Assert.That(meleeUnequipBtn.ClassListContains("hidden"), Is.False);
            simulate.Click(meleeUnequipBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(ui.GetSelectedLoadout().TakeMelee, Is.False);
            Assert.That(lastLoadout.TakeMelee, Is.False);
            Assert.That(loadoutChangedCount, Is.EqualTo(1));
            Assert.That(meleeSlot.ClassListContains("loadout-weapon-drop-slot-empty"), Is.True);
            Assert.That(rootVisualElement.Q<Label>("loadout-melee-status-pill").text, Is.EqualTo("LEER"));
            Assert.That(meleeUnequipBtn.ClassListContains("hidden"), Is.True);
            Assert.That(rootVisualElement.Q<Label>("loadout-melee-title").text, Is.EqualTo("WAFFEN-SLOT 1 LEER"));
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-" + initialMeleeId), Is.Null);
            Assert.That(session.Profile.Stash.GetCount(initialMeleeId), Is.EqualTo(initialMeleeCount));

            // Unequip Firearm via right-click -> placeholder state & Slot 2 MODDEN → button hidden
            loadoutScroll?.ScrollTo(firearmSlot);
            simulate.FrameUpdate();
            DispatchPointerDown(firearmSlot, 1, firearmSlot.worldBound.center);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(ui.GetSelectedLoadout().TakeFirearm, Is.False);
            Assert.That(lastLoadout.TakeFirearm, Is.False);
            Assert.That(firearmSlot.ClassListContains("loadout-weapon-drop-slot-empty"), Is.True);
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-status-pill").text, Is.EqualTo("LEER"));
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-title").text, Is.EqualTo("WAFFEN-SLOT 2 LEER"));
            Assert.That(slot2ModBtn.ClassListContains("hidden"), Is.True, "Slot 2 MODDEN → must hide when Slot 2 is empty.");
            Assert.That(session.Profile.Stash.GetCount(initialFirearmId), Is.EqualTo(initialFirearmCount));

            // #199: Non-weapon drops are rejected; BOTH Slot 1 and Slot 2 accept ANY melee OR firearm weapon!
            DragStashCardToSlot("stash-item-ammo_9mm", "loadout-firearm-drop-slot");
            simulate.FrameUpdate();
            Assert.That(ui.GetSelectedLoadout().TakeFirearm, Is.False);
            Assert.That(ui.CurrentLoadoutModFeedback, Does.Contain("Waffen"));

            // Equip firearm into Slot 1 and firearm into Slot 2 -> Fäuste [3] automatically active & both MODDEN → buttons visible!
            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_shotgun_12g"), "loadout-melee-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(session.Profile.SelectedSlot1WeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(slot1ModBtn.ClassListContains("hidden"), Is.False);

            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_carbine_556"), "loadout-firearm-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(session.Profile.SelectedSlot2WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(slot2ModBtn.ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Label>("loadout-fists-auto-badge").ClassListContains("hidden"), Is.False,
                "Fäuste [3] auto badge must show when 2 firearms are equipped (#199).");

            // Swap melee back into Slot 1 -> Fäuste auto badge & Slot 1 MODDEN → hide cleanly
            DragStashCardToSlot("stash-item-melee_fire_axe", "loadout-melee-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(ui.GetSelectedLoadout().TakeMelee, Is.True);
            Assert.That(session.Profile.SelectedSlot1WeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(session.Profile.Stash.GetCount("melee_fire_axe"), Is.EqualTo(1));
            Assert.That(rootVisualElement.Q<Label>("loadout-melee-title").text, Does.Contain("Feuerwehraxt"));
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-melee_fire_axe"), Is.Not.Null);
            Assert.That(slot1ModBtn.ClassListContains("hidden"), Is.True);
            Assert.That(rootVisualElement.Q<Label>("loadout-fists-auto-badge").ClassListContains("hidden"), Is.True);

            // Drag Shotgun into Slot 2 -> equipped, Slot 2 MODDEN → visible, ammo caliber synced
            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_shotgun_12g"), "loadout-firearm-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(ui.GetSelectedLoadout().TakeFirearm, Is.True);
            Assert.That(session.Profile.SelectedSlot2WeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(session.Profile.SelectedAmmoItemId, Is.EqualTo("ammo_12g"));
            Assert.That(session.Profile.Stash.GetCount("gun_shotgun_12g"), Is.EqualTo(1));
            Assert.That(slot2ModBtn.ClassListContains("hidden"), Is.False);
            Assert.That(rootVisualElement.Q<Label>("loadout-firearm-title").text, Does.Contain("Schrotflinte"));
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-" + session.Profile.GetSelectedInstanceIdInSlot(1)), Is.Not.Null);

            // Dragging equipped Firearm out to Stash panel unequips it back to placeholder
            loadoutScroll?.ScrollTo(firearmSlot);
            simulate.FrameUpdate();
            Vector2 dragFromFirearm = firearmSlot.worldBound.center;
            Vector2 dropOnStash = stashPanel.worldBound.center;
            DispatchPointerDown(firearmSlot, 0, dragFromFirearm);
            DispatchPointerMove(rootVisualElement, 0, 1, dropOnStash);
            DispatchPointerUp(rootVisualElement, 0, dropOnStash);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(ui.GetSelectedLoadout().TakeFirearm, Is.False);
            Assert.That(firearmSlot.ClassListContains("loadout-weapon-drop-slot-empty"), Is.True);
            Assert.That(slot2ModBtn.ClassListContains("hidden"), Is.True);
            Assert.That(session.Profile.Stash.GetCount("gun_shotgun_12g"), Is.EqualTo(1));

            // Re-dragging the SAME weapon back into the slot re-equips it cleanly
            DragStashCardToSlot(FindStashFirearmCardName(session.Profile, "gun_shotgun_12g"), "loadout-firearm-drop-slot");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(ui.GetSelectedLoadout().TakeFirearm, Is.True);
            Assert.That(session.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(slot2ModBtn.ClassListContains("hidden"), Is.False);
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

        [UnityTest]
        public IEnumerator HubTradersAndCrafting_NewWeaponsAmmoModsRenderCleanly()
        {
            HubBunkerUiController ui = SetupHubUi(out PanelRenderer pr);
            yield return null;
            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            HubRaidSession session = CreateRichModdingSession(
                out ProfileCatalogState catalog,
                out ItemsAndLoadoutsConfig itemsCfg,
                out TraderCatalogConfig traderCfg,
                out BunkerAndCraftingConfig bunkerCfg);

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
            ui.SelectTab(HubBunkerTab.Traders, notify: false);
            ui.SelectTrader("trader_quartermaster");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(rootVisualElement.Q<Button>("trader-buy-qm_smg_9mm"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Button>("trader-buy-qm_shotgun_12g"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Button>("trader-buy-qm_carbine_556"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Button>("trader-buy-qm_ammo_12g_8"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Button>("trader-buy-qm_ammo_556_12"), Is.Not.Null);

            ui.SelectTrader("trader_tech");
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Button>("trader-buy-tech_mod_reddot"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Button>("trader-buy-tech_mod_taclight"), Is.Not.Null);

            ui.SelectTab(HubBunkerTab.Crafting, notify: false);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(rootVisualElement.Q<Button>("craft-btn-craft_ammo_12g"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Button>("craft-btn-craft_ammo_556"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Button>("craft-btn-craft_mod_suppressor"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Button>("craft-btn-craft_smg_9mm"), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator RaidHud_DisplaysCaliberModBadgesAndStealthVsLoudNoiseProfile()
        {
            _camGo = new GameObject("M43RaidHudCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("M43RaidHudTest");
            _uiGo.SetActive(false);

            PanelRenderer pr = _uiGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            RaidHudController controller = _uiGo.AddComponent<RaidHudController>();
            _uiGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            WeaponCatalogConfig weaponCatalog = JsonConfigLoader.LoadWeaponCatalog(LoadDataTextAsset("weapons.json"));
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());

            // 1) Suppressed 5.56 Carbine with all 4 mods -> LEISE profile & 4 badges
            HubRaidSession carbineSession = CreateRichModdingSession(out _, out _, out _, out _);
            var suppressedLoadout = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 36,
                putAntidoteInSecureContainer: true,
                bandageCount: 1,
                medkitCount: 0,
                foodCount: 1,
                waterCount: 1,
                meleeWeaponId: "melee_combat_knife",
                firearmWeaponId: "gun_carbine_556",
                ammoItemId: "ammo_556",
                firearmAttachments: WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine | WeaponAttachmentFlags.TacticalLight);
            Assert.That(carbineSession.TryStartRaid(suppressedLoadout), Is.True);
            combat.ResetFromRaidLoadout(carbineSession.CurrentRaid, weaponCatalog: weaponCatalog);
            combat.SwitchWeapon(ActiveWeaponSlot.Firearm);

            controller.SetHudVisible(true);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 120.0);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(controller.CurrentWeaponText, Does.Contain("Karabiner"));
            Assert.That(controller.CurrentCaliberText, Is.EqualTo("5.56mm"));
            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.Suppressor), Is.True);
            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.Optic), Is.True);
            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.ExtendedMagazine), Is.True);
            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.TacticalLight), Is.True);
            Assert.That(controller.CurrentNoiseProfileText, Does.StartWith("LEISE · "));
            Assert.That(controller.CurrentWeaponSlotHintText, Does.Contain("Kampfmesser"));
            Assert.That(controller.CurrentWeaponSlotHintText, Does.Contain("Karabiner").IgnoreCase);

            // 2) Loud 12G Shotgun with Optic only -> LAUT profile & only [OPT] badge
            HubRaidSession shotgunSession = CreateRichModdingSession(out _, out _, out _, out _);
            var loudLoadout = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 12,
                putAntidoteInSecureContainer: true,
                bandageCount: 1,
                medkitCount: 0,
                foodCount: 1,
                waterCount: 1,
                meleeWeaponId: "melee_fire_axe",
                firearmWeaponId: "gun_shotgun_12g",
                ammoItemId: "ammo_12g",
                firearmAttachments: WeaponAttachmentFlags.Optic);
            Assert.That(shotgunSession.TryStartRaid(loudLoadout), Is.True);
            combat.ResetFromRaidLoadout(shotgunSession.CurrentRaid, weaponCatalog: weaponCatalog);
            combat.SwitchWeapon(ActiveWeaponSlot.Firearm);
            controller.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 125.0);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(controller.CurrentCaliberText, Is.EqualTo("12G"));
            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.Suppressor), Is.False);
            Assert.That(controller.IsModBadgeVisible(WeaponAttachmentFlags.Optic), Is.True);
            Assert.That(controller.CurrentNoiseProfileText, Does.StartWith("LAUT · "));
        }
    }

    /// <summary>
    /// Scene-based PlayMode tests verifying live Hub 3D SurvivorAppearanceRig weapon+mod updates
    /// and ZseGameApp Auto-Save persistence across reload. Kept separate from RuntimeUITestFixture.
    /// </summary>
    [TestFixture]
    public sealed class Milestone43HubModdingScenePersistencePlayModeTests
    {
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_M43HubModTest_" + Guid.NewGuid().ToString("N"));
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
                try { Directory.Delete(_tempSaveRoot, recursive: true); } catch { }
            }
        }

        [UnityTest]
        public IEnumerator HubBunkerScene_WeaponSwapAndModding_Updates3dSurvivorAndAutoSaves()
        {
            AsyncOperation op = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            Assert.That(op, Is.Not.Null);
            while (!op.isDone)
            {
                yield return null;
            }
            yield return null;

            ZseGameApp app = ZseGameApp.Instance != null ? ZseGameApp.Instance : UnityEngine.Object.FindAnyObjectByType<ZseGameApp>();
            Assert.That(app, Is.Not.Null);
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("M43SaveTester");
            app.MarkEnterHubIntent();

            // Seed rich Stash items for weapon + mod switching
            app.Session.Profile.TryAddToStashAtomic("melee_fire_axe", 1);
            app.Session.Profile.TryAddToStashAtomic("gun_carbine_556", 1);
            app.Session.Profile.TryAddToStashAtomic("ammo_556", 24);
            app.Session.Profile.TryAddToStashAtomic("mod_suppressor", 1);
            app.Session.Profile.TryAddToStashAtomic("mod_red_dot", 1);

            WeaponModdingActionResult selMelee = app.TrySelectWeapon(ActiveWeaponSlot.Melee, "melee_fire_axe");
            WeaponModdingActionResult selGun = app.TrySelectWeapon(ActiveWeaponSlot.Firearm, "gun_carbine_556");
            WeaponModdingActionResult attSd = app.TryAttachMod("mod_suppressor");
            WeaponModdingActionResult attOpt = app.TryAttachMod("mod_red_dot");
            Assert.That(selMelee.Succeeded, Is.True, selMelee.MessageDe);
            Assert.That(selGun.Succeeded, Is.True, selGun.MessageDe);
            Assert.That(attSd.Succeeded, Is.True, attSd.MessageDe);
            Assert.That(attOpt.Succeeded, Is.True, attOpt.MessageDe);

            yield return null;

            SurvivorAppearanceRig rig = UnityEngine.Object.FindAnyObjectByType<SurvivorAppearanceRig>();
            Assert.That(rig, Is.Not.Null);
            Assert.That(rig.ActiveMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(rig.ActiveFirearmWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(rig.ActiveFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
            Assert.That(rig.IsMeleeVisible, Is.True);
            Assert.That(rig.IsFirearmVisible, Is.True);

            // Reload from disk into same isolated store and verify persisted weapon IDs + attachments
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            yield return null;

            Assert.That(app.ActiveProfile, Is.Not.Null);
            Assert.That(app.ActiveProfile.LastLoadout.MeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(app.ActiveProfile.LastLoadout.FirearmWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(app.ActiveProfile.LastLoadout.AmmoItemId, Is.EqualTo("ammo_556"));
            Assert.That(app.ActiveProfile.LastLoadout.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
            Assert.That(app.Session.Profile.SelectedMeleeWeaponId, Is.EqualTo("melee_fire_axe"));
            Assert.That(app.Session.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(app.Session.Profile.SelectedAmmoItemId, Is.EqualTo("ammo_556"));
            Assert.That(app.Session.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
            Assert.That(app.SelectedLoadout.FirearmWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(app.SelectedLoadout.FirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic));
        }
    }
}
