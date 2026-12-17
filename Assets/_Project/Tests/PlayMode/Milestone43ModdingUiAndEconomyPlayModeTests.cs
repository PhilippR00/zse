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

            Button knifeBtn = rootVisualElement.Q<Button>("select-weapon-melee_combat_knife");
            Assert.That(knifeBtn, Is.Not.Null);
            simulate.Click(knifeBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Button shotgunBtn = rootVisualElement.Q<Button>("select-weapon-gun_shotgun_12g");
            Assert.That(shotgunBtn, Is.Not.Null);
            simulate.Click(shotgunBtn);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            Assert.That(session.Profile.SelectedMeleeWeaponId, Is.EqualTo("melee_combat_knife"));
            Assert.That(session.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_shotgun_12g"));
            Assert.That(session.Profile.SelectedAmmoItemId, Is.EqualTo("ammo_12g"));
            Assert.That(rootVisualElement.Q<Label>("hub-loadout-weight-pill"), Is.Not.Null);
            Assert.That(rootVisualElement.Q<Label>("slot-melee-value").text, Does.Contain("Kampfmesser"));
            Assert.That(rootVisualElement.Q<Label>("slot-firearm-value").text, Does.Contain("Schrotflinte"));
            Assert.That(rootVisualElement.Q<Label>("loadout-stat-damage").text, Does.Contain("×8"));

            Button carbineBtn = rootVisualElement.Q<Button>("select-weapon-gun_carbine_556");
            Assert.That(carbineBtn, Is.Not.Null);
            simulate.Click(carbineBtn);
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();
            Assert.That(session.Profile.SelectedAmmoItemId, Is.EqualTo("ammo_556"));
            Assert.That(rootVisualElement.Q<Label>("slot-firearm-value").text, Does.Contain("Karabiner"));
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

            // 1. Switch to 12G Shotgun and verify incompatible Suppressor shows clear error feedback without consuming mod
            simulate.Click(rootVisualElement.Q<Button>("select-weapon-gun_shotgun_12g"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            ScrollView loadoutScroll = rootVisualElement.Q<ScrollView>("loadout-right-scroll");
            Button muzzleBtn = rootVisualElement.Q<Button>("mod-slot-btn-Muzzle");
            Assert.That(muzzleBtn, Is.Not.Null);
            Assert.That(muzzleBtn.enabledSelf, Is.True, "Owned incompatible suppressor button stays clickable to emit incompatibility error.");
            loadoutScroll?.ScrollTo(muzzleBtn);
            simulate.FrameUpdate();
            simulate.Click(muzzleBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.Profile.EquippedFirearmAttachments & WeaponAttachmentFlags.Suppressor, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
            Assert.That(ui.CurrentLoadoutModFeedback, Does.Contain("nicht kompatibel"));

            // 2. Switch to 5.56 Carbine and mount all 4 mods from StashGrid, verifying live stats + [SD] stealth readout
            Button carbineBtn = rootVisualElement.Q<Button>("select-weapon-gun_carbine_556");
            loadoutScroll?.ScrollTo(carbineBtn);
            simulate.FrameUpdate();
            simulate.Click(carbineBtn);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            string[] modSlotButtons =
            {
                "mod-slot-btn-Muzzle",
                "mod-slot-btn-Optic",
                "mod-slot-btn-Magazine",
                "mod-slot-btn-Rail"
            };
            for (int m = 0; m < modSlotButtons.Length; m++)
            {
                Button btn = rootVisualElement.Q<Button>(modSlotButtons[m]);
                Assert.That(btn, Is.Not.Null, $"Missing mod button '{modSlotButtons[m]}'.");
                loadoutScroll?.ScrollTo(btn);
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

            Assert.That(rootVisualElement.Q<Label>("loadout-mod-badges-pill").text, Is.EqualTo("[SD] [OPT] [MAG] [LGT]"));
            Assert.That(rootVisualElement.Q<Label>("loadout-stat-noise").text, Does.Contain("[SD]"));
            Assert.That(rootVisualElement.Q<Label>("stat-noise-value").text, Does.StartWith("LEISE"));
            Assert.That(int.Parse(rootVisualElement.Q<Label>("loadout-stat-magazine").text), Is.GreaterThan(24));

            // 3. Full StashGrid blocks detach cleanly with error toast, then succeeds once space is freed
            int safetyFill = 0;
            while (safetyFill++ < 200 && session.Profile.TryAddToStashAtomic("melee_combat_knife", 1))
            {
            }
            Assert.That(session.Profile.StashGrid.FreeCells, Is.EqualTo(0));
            ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            simulate.Click(rootVisualElement.Q<Button>("mod-slot-btn-Muzzle"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(session.Profile.EquippedFirearmAttachments & WeaponAttachmentFlags.Suppressor, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(ui.CurrentLoadoutModFeedback, Does.Contain("Kein Platz"));

            Assert.That(session.Profile.TryRemoveFromStash("melee_combat_knife", 1), Is.True);
            ui.ApplyState(catalog, session, SectorCatalogConfig.Default(), 200, traderCfg, bunkerCfg);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            // 4. Detach suppressor returns it atomically to StashGrid
            simulate.Click(rootVisualElement.Q<Button>("mod-slot-btn-Muzzle"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.Profile.EquippedFirearmAttachments & WeaponAttachmentFlags.Suppressor, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
            Assert.That(rootVisualElement.Q<Label>("stat-noise-value").text, Does.StartWith("LAUT"));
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
