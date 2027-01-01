using System;
using System.Collections;
using System.Collections.Generic;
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
    /// End-to-end PlayMode verification suite for the dedicated Hub MODDING tab
    /// (HubBunkerTab.Modding), unstacked firearm instance management, jump links,
    /// live 3D workbench showcase &amp; orbit inspection, and hover stat delta previews.
    /// </summary>
    [TestFixture]
    public sealed class HubWeaponModdingTabPlayModeTests
    {
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_HubModdingTab_Test_" + Guid.NewGuid().ToString("N"));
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
                    // Ignore transient OS temp folder lock
                }
            }
        }

        private IEnumerator LoadHubAndCreateProfile(string profileName, Action<ZseGameApp, HubBunkerUiController, HubBunkerSceneController, HubBunkerLiveStageController> onReady)
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            HubBunkerLiveStageController liveStage = UnityEngine.Object.FindAnyObjectByType<HubBunkerLiveStageController>();

            Assert.That(app, Is.Not.Null, "Missing ZseGameApp singleton in Hub_Bunker.");
            Assert.That(ui, Is.Not.Null, "Missing HubBunkerUiController in Hub_Bunker.");
            Assert.That(sceneCtrl, Is.Not.Null, "Missing HubBunkerSceneController in Hub_Bunker.");
            Assert.That(liveStage, Is.Not.Null, "Missing HubBunkerLiveStageController in Hub_Bunker.");

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile(profileName);
            sceneCtrl.PushStateToUi();
            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return null;

            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            yield return null;
            yield return null;

            onReady?.Invoke(app, ui, sceneCtrl, liveStage);
        }

        [UnityTest]
        public IEnumerator TopBar_ShowsAll9Tabs_ModdingNextToLoadout_NoOverlapOrClipping_AndLoadoutPanelRemoved()
        {
            ZseGameApp app = null;
            HubBunkerUiController ui = null;
            HubBunkerSceneController sceneCtrl = null;
            HubBunkerLiveStageController liveStage = null;
            yield return LoadHubAndCreateProfile("TopBar9Tabs", (a, u, s, l) => { app = a; ui = u; sceneCtrl = s; liveStage = l; });
            Assert.That(app, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(liveStage, Is.Not.Null);

            VisualElement topBar = ui.Root.Q("hub-top-bar");
            Assert.That(topBar, Is.Not.Null, "Missing #hub-top-bar.");
            Rect barRect = topBar.worldBound;
            Assert.That(barRect.width, Is.GreaterThan(400f));

            string[] tabOrder =
            {
                "tab-deploy",
                "tab-loadout",
                "tab-modding",
                "tab-bunker",
                "tab-crew",
                "tab-traders",
                "tab-crafting",
                "tab-character",
                "tab-coop"
            };

            Rect prevRect = default;
            Rect loadoutRect = default;
            Rect moddingRect = default;

            for (int i = 0; i < tabOrder.Length; i++)
            {
                Button btn = ui.Root.Q<Button>(tabOrder[i]);
                Assert.That(btn, Is.Not.Null, $"Missing top-bar button '{tabOrder[i]}'.");
                Assert.That(btn.resolvedStyle.display, Is.Not.EqualTo(DisplayStyle.None), $"Tab '{tabOrder[i]}' must be visible.");

                Rect r = btn.worldBound;
                Assert.That(r.width, Is.GreaterThan(18f), $"Tab '{tabOrder[i]}' width collapsed ({r.width:F1}px).");
                Assert.That(r.height, Is.GreaterThan(14f), $"Tab '{tabOrder[i]}' height collapsed ({r.height:F1}px).");
                Assert.That(r.xMin, Is.GreaterThanOrEqualTo(barRect.xMin - 1.5f), $"Tab '{tabOrder[i]}' clips past left edge of hub-top-bar.");
                Assert.That(r.xMax, Is.LessThanOrEqualTo(barRect.xMax + 1.5f), $"Tab '{tabOrder[i]}' clips past right edge of hub-top-bar.");
                Assert.That(r.yMin, Is.GreaterThanOrEqualTo(barRect.yMin - 1.5f), $"Tab '{tabOrder[i]}' clips above hub-top-bar.");
                Assert.That(r.yMax, Is.LessThanOrEqualTo(barRect.yMax + 1.5f), $"Tab '{tabOrder[i]}' clips below hub-top-bar.");

                if (i > 0)
                {
                    Assert.That(prevRect.xMax, Is.LessThanOrEqualTo(r.xMin + 1.5f),
                        $"Tab '{tabOrder[i - 1]}' overlaps '{tabOrder[i]}' ({prevRect.xMax:F1} > {r.xMin:F1}).");
                }

                if (tabOrder[i] == "tab-loadout") loadoutRect = r;
                if (tabOrder[i] == "tab-modding") moddingRect = r;
                prevRect = r;
            }

            Assert.That(moddingRect.xMin, Is.GreaterThanOrEqualTo(loadoutRect.xMax - 1.5f),
                "tab-modding must sit directly to the right of tab-loadout.");

            VisualElement viewLoadout = ui.Root.Q("view-loadout");
            Assert.That(viewLoadout, Is.Not.Null);
            Assert.That(viewLoadout.Q("loadout-modding-panel"), Is.Null, "Legacy #loadout-modding-panel must be removed from view-loadout.");
            Assert.That(ui.Root.Q("loadout-modding-panel"), Is.Null, "Legacy #loadout-modding-panel must not exist anywhere in HubBunkerScreen.");
        }

        [UnityTest]
        public IEnumerator TwoIdenticalFirearms_StayUnstackedInStash_TraderSell_AndModding_AndSellingFreeCopyPreservesSlot2()
        {
            ZseGameApp app = null;
            HubBunkerUiController ui = null;
            HubBunkerSceneController sceneCtrl = null;
            HubBunkerLiveStageController liveStage = null;
            yield return LoadHubAndCreateProfile("UnstackedPistols", (a, u, s, l) => { app = a; ui = u; sceneCtrl = s; liveStage = l; });
            Assert.That(liveStage, Is.Not.Null);

            PlayerProfileState profile = app.Session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();
            string instA = profile.GetSelectedInstanceIdInSlot(1);
            Assert.That(instA, Is.Not.Empty, "Default profile should have a 9mm pistol bound to Slot 2.");
            Assert.That(profile.SelectedSlot2WeaponId, Is.EqualTo("gun_pistol_9mm"));

            // Ensure exactly 2 gun_pistol_9mm instances exist in Stash (default startingStash already includes 2x).
            while (profile.Stash.GetCount("gun_pistol_9mm") < 2)
            {
                Assert.That(profile.TryAddToStashAtomic("gun_pistol_9mm", 1), Is.True);
            }
            Assert.That(profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(2));
            Assert.That(profile.TryAddToStashAtomic("mod_suppressor", 1), Is.True);
            Assert.That(profile.TryAddToStashAtomic("mod_red_dot", 1), Is.True);

            string instB = FindOtherInstanceId(profile, "gun_pistol_9mm", instA);
            Assert.That(instB, Is.Not.Empty, "Expected second distinct gun_pistol_9mm instance in Stash.");

            Assert.That(app.TryAttachModToInstance(HubWeaponTarget.ForStash(instA), "mod_suppressor").Succeeded, Is.True);
            Assert.That(app.TryAttachModToInstance(HubWeaponTarget.ForStash(instB), "mod_red_dot").Succeeded, Is.True);

            sceneCtrl.PushStateToUi();
            yield return null;

            // 1. AUSRÜSTUNG stash-list: 2 separate firearm cards with distinct mod badges, only instA carries SLOT 2 badge
            ClickButton(ui.Root.Q<Button>("tab-loadout"));
            yield return null;
            VisualElement stashList = ui.Root.Q("stash-list");
            Assert.That(stashList, Is.Not.Null);
            List<VisualElement> firearmCards = stashList.Query(className: "stash-firearm-instance-card").ToList();
            Assert.That(firearmCards.Count, Is.EqualTo(2), "Two gun_pistol_9mm instances must render as 2 separate cards in stash-list.");
            Assert.That(stashList.Q("stash-item-gun_pistol_9mm-" + instA), Is.Not.Null);
            Assert.That(stashList.Q("stash-item-gun_pistol_9mm-" + instB), Is.Not.Null);
            Assert.That(stashList.Q<Label>("stash-mod-badges-" + instA).text, Does.Contain("[SD]").And.Not.Contain("[OPT]"));
            Assert.That(stashList.Q<Label>("stash-mod-badges-" + instB).text, Does.Contain("[OPT]").And.Not.Contain("[SD]"));
            Label badgeA = stashList.Q<Label>("stash-equipped-badge-" + instA);
            Assert.That(badgeA, Is.Not.Null);
            Assert.That(badgeA.text, Is.EqualTo("SLOT 2"));
            Assert.That(stashList.Q("stash-equipped-badge-" + instB), Is.Null, "Un-equipped instance B must not show an equipped badge.");

            // 2. MODDING modding-weapon-list: 2 separate cards, equipped instance A first, free instance B second
            ClickButton(ui.Root.Q<Button>("tab-modding"));
            yield return null;
            VisualElement modWeaponList = ui.Root.Q("modding-weapon-list");
            Assert.That(modWeaponList, Is.Not.Null);
            Assert.That(modWeaponList.childCount, Is.EqualTo(2));
            Assert.That(modWeaponList[0].name, Is.EqualTo("modding-weapon-card-Stash-" + instA));
            Assert.That(modWeaponList[1].name, Is.EqualTo("modding-weapon-card-Stash-" + instB));

            // 3. HÄNDLER sell list: 2 separate instance rows with individual sell buttons, no ALLE button
            ClickButton(ui.Root.Q<Button>("tab-traders"));
            yield return null;
            VisualElement sellList = ui.Root.Q("trader-sell-list");
            Assert.That(sellList, Is.Not.Null);
            List<VisualElement> sellFirearmRows = sellList.Query(className: "trader-sell-firearm-instance").ToList();
            Assert.That(sellFirearmRows.Count, Is.EqualTo(2));
            Assert.That(sellList.Q("trader-sell-row-" + instA), Is.Not.Null);
            Assert.That(sellList.Q("trader-sell-row-" + instB), Is.Not.Null);
            Assert.That(sellList.Q<Label>("trader-sell-mod-badges-" + instA).text, Does.Contain("[SD]"));
            Assert.That(sellList.Q<Label>("trader-sell-mod-badges-" + instB).text, Does.Contain("[OPT]"));
            Assert.That(sellList.Q<Button>("trader-sell-all-gun_pistol_9mm"), Is.Null, "Firearms must never show a bulk sell ALLE button.");
            Assert.That(sellList.Q<Button>("trader-sell-one-gun_pistol_9mm"), Is.Null, "Firearms must use per-instance sell buttons.");

            Button sellInstBBtn = sellList.Q<Button>("trader-sell-inst-" + instB);
            Assert.That(sellInstBBtn, Is.Not.Null);
            ClickButton(sellInstBBtn);
            yield return null;

            // Selling free instance B removes ONLY B, leaves Slot 2 (instA + [SD]) intact, and returns [OPT] to Stash!
            Assert.That(profile.StashGrid.FindByInstanceId(instB), Is.Null);
            Assert.That(profile.StashGrid.FindByInstanceId(instA), Is.Not.Null);
            Assert.That(profile.GetSelectedInstanceIdInSlot(1), Is.EqualTo(instA));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(profile.Stash.GetCount("gun_pistol_9mm"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(1), "Optic from sold free pistol B must return to Stash.");
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0), "Suppressor mounted on Slot 2 pistol A must stay mounted.");
        }

        [UnityTest]
        public IEnumerator JumpButtons_FromLoadoutSlot2AndStashCard_OpenModdingOnExactInstance()
        {
            ZseGameApp app = null;
            HubBunkerUiController ui = null;
            HubBunkerSceneController sceneCtrl = null;
            HubBunkerLiveStageController liveStage = null;
            yield return LoadHubAndCreateProfile("JumpButtons", (a, u, s, l) => { app = a; ui = u; sceneCtrl = s; liveStage = l; });
            Assert.That(liveStage, Is.Not.Null);

            PlayerProfileState profile = app.Session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();
            string instA = profile.GetSelectedInstanceIdInSlot(1);
            Assert.That(profile.TryAddToStashAtomic("gun_pistol_9mm", 1), Is.True);
            string instB = FindOtherInstanceId(profile, "gun_pistol_9mm", instA);
            Assert.That(instB, Is.Not.Empty);

            sceneCtrl.PushStateToUi();
            yield return null;

            ClickButton(ui.Root.Q<Button>("tab-loadout"));
            yield return null;

            Button slot2ModBtn = ui.Root.Q<Button>("loadout-slot2-mod-btn");
            Assert.That(slot2ModBtn, Is.Not.Null);
            ClickButton(slot2ModBtn);
            yield return null;
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Modding));
            Assert.That(ui.SelectedModdingTarget, Is.EqualTo(HubWeaponTarget.ForStash(instA)));

            ClickButton(ui.Root.Q<Button>("tab-loadout"));
            yield return null;

            Button stashModBtnB = ui.Root.Q<Button>("stash-mod-btn-" + instB);
            Assert.That(stashModBtnB, Is.Not.Null);
            ClickButton(stashModBtnB);
            yield return null;
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Modding));
            Assert.That(ui.SelectedModdingTarget, Is.EqualTo(HubWeaponTarget.ForStash(instB)));
        }

        [UnityTest]
        public IEnumerator FreeStashWeapon_AttachSwapDetachAndStripAll_UpdateLive3DShowcaseAndStats()
        {
            ZseGameApp app = null;
            HubBunkerUiController ui = null;
            HubBunkerSceneController sceneCtrl = null;
            HubBunkerLiveStageController liveStage = null;
            yield return LoadHubAndCreateProfile("FreeStashModding", (a, u, s, l) => { app = a; ui = u; sceneCtrl = s; liveStage = l; });

            PlayerProfileState profile = app.Session.Profile;
            string slot2PistolInstId = profile.GetSelectedInstanceIdInSlot(1);

            Assert.That(profile.TryAddToStashAtomic("gun_carbine_556", 1), Is.True);
            Assert.That(profile.TryAddToStashAtomic("mod_suppressor", 1), Is.True);
            Assert.That(profile.TryAddToStashAtomic("mod_muzzle_brake", 1), Is.True);
            Assert.That(profile.TryAddToStashAtomic("mod_red_dot", 1), Is.True);
            Assert.That(profile.TryAddToStashAtomic("mod_extended_mag", 1), Is.True);

            string carbineInstId = FindOtherInstanceId(profile, "gun_carbine_556", string.Empty);
            Assert.That(carbineInstId, Is.Not.Empty);

            sceneCtrl.PushStateToUi();
            yield return null;

            // Open MODDING directly on the un-equipped stash carbine via its Stash card button
            ClickButton(ui.Root.Q<Button>("tab-loadout"));
            yield return null;
            Button carbineModBtn = ui.Root.Q<Button>("stash-mod-btn-" + carbineInstId);
            Assert.That(carbineModBtn, Is.Not.Null);
            ClickButton(carbineModBtn);
            yield return null;
            yield return null;

            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Modding));
            Assert.That(ui.SelectedModdingTarget, Is.EqualTo(HubWeaponTarget.ForStash(carbineInstId)));
            Assert.That(liveStage.ShowcaseWorkbenchWeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(liveStage.ShowcaseWorkbenchMods, Is.EqualTo(WeaponAttachmentFlags.None));

            // 1. Attach Suppressor
            ClickButton(ui.Root.Q<Button>("modding-attach-btn-mod_suppressor"));
            yield return null;
            Assert.That(liveStage.ShowcaseWorkbenchMods, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
            Assert.That(ui.Root.Q<Label>("modding-stat-noise").text, Does.Contain("[SD]"));
            Assert.That(ui.Root.Q<Label>("modding-stat-weight").text, Is.EqualTo("3.4 kg"));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));

            // 2. Swap same slot (Muzzle): MuzzleBrake replaces Suppressor atomically
            ClickButton(ui.Root.Q<Button>("modding-attach-btn-mod_muzzle_brake"));
            yield return null;
            Assert.That(liveStage.ShowcaseWorkbenchMods, Is.EqualTo(WeaponAttachmentFlags.MuzzleBrake));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("mod_muzzle_brake"), Is.EqualTo(0));
            Assert.That(ui.Root.Q<Label>("modding-stat-noise").text, Does.Not.Contain("[SD]"));

            // 3. Detach Muzzle
            ClickButton(ui.Root.Q<Button>("modding-detach-btn-Muzzle"));
            yield return null;
            Assert.That(liveStage.ShowcaseWorkbenchMods, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.Stash.GetCount("mod_muzzle_brake"), Is.EqualTo(1));

            // 4. Mount 3 mods, then strip all via ALLE ABMONTIEREN
            ClickButton(ui.Root.Q<Button>("modding-attach-btn-mod_suppressor"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("modding-attach-btn-mod_red_dot"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("modding-attach-btn-mod_extended_mag"));
            yield return null;

            WeaponAttachmentFlags expectedThree = WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine;
            Assert.That(liveStage.ShowcaseWorkbenchMods, Is.EqualTo(expectedThree));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(0));
            Assert.That(profile.Stash.GetCount("mod_extended_mag"), Is.EqualTo(0));

            Button stripAllBtn = ui.Root.Q<Button>("modding-strip-all-btn");
            Assert.That(stripAllBtn, Is.Not.Null);
            Assert.That(stripAllBtn.ClassListContains("hidden"), Is.False);
            ClickButton(stripAllBtn);
            yield return null;

            Assert.That(liveStage.ShowcaseWorkbenchMods, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(1));
            Assert.That(profile.Stash.GetCount("mod_extended_mag"), Is.EqualTo(1));
            Assert.That(ui.Root.Q<Label>("modding-detail-badges-pill").text, Is.EqualTo("SERIE"));
            Assert.That(ui.Root.Q<Label>("modding-stat-weight").text, Is.EqualTo("3.1 kg"));
            Assert.That(ui.Root.Q<Label>("modding-stat-noise").text, Does.Not.Contain("[SD]"));

            // Equipped Slot 2 pistol remained completely untouched
            Assert.That(profile.GetSelectedInstanceIdInSlot(1), Is.EqualTo(slot2PistolInstId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
        }

        [UnityTest]
        public IEnumerator HoverStatDeltaPreview_ShowsArrowsAndDeltaClasses_AndClearsCleanly()
        {
            ZseGameApp app = null;
            HubBunkerUiController ui = null;
            HubBunkerSceneController sceneCtrl = null;
            HubBunkerLiveStageController liveStage = null;
            yield return LoadHubAndCreateProfile("HoverDelta", (a, u, s, l) => { app = a; ui = u; sceneCtrl = s; liveStage = l; });
            Assert.That(app, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(liveStage, Is.Not.Null);

            ClickButton(ui.Root.Q<Button>("tab-modding"));
            yield return null;

            Label noiseLbl = ui.Root.Q<Label>("modding-stat-noise");
            Label weightLbl = ui.Root.Q<Label>("modding-stat-weight");
            Assert.That(noiseLbl, Is.Not.Null);
            Assert.That(weightLbl, Is.Not.Null);
            Assert.That(ui.IsModdingPreviewActive, Is.False);
            Assert.That(noiseLbl.text, Does.Not.Contain("→"));
            Assert.That(weightLbl.text, Does.Not.Contain("→"));

            ui.SetModdingHoverPreview(WeaponAttachmentFlags.Suppressor, isDetach: false);
            Assert.That(ui.IsModdingPreviewActive, Is.True);
            Assert.That(noiseLbl.text, Does.Contain("→"));
            Assert.That(noiseLbl.ClassListContains("mod-stat-delta-better"), Is.True, "Lower noise radius must use mod-stat-delta-better.");
            Assert.That(weightLbl.text, Does.Contain("→"));
            Assert.That(weightLbl.ClassListContains("mod-stat-delta-worse"), Is.True, "Higher weight must use mod-stat-delta-worse.");

            ui.ClearModdingHoverPreview();
            Assert.That(ui.IsModdingPreviewActive, Is.False);
            Assert.That(noiseLbl.text, Does.Not.Contain("→"));
            Assert.That(noiseLbl.ClassListContains("mod-stat-delta-better"), Is.False);
            Assert.That(weightLbl.text, Does.Not.Contain("→"));
            Assert.That(weightLbl.ClassListContains("mod-stat-delta-worse"), Is.False);
        }

        [UnityTest]
        public IEnumerator MissingCompatibleMod_RendersCraftAndTraderLinks_AndNavigatesWithContextFilters()
        {
            ZseGameApp app = null;
            HubBunkerUiController ui = null;
            HubBunkerSceneController sceneCtrl = null;
            HubBunkerLiveStageController liveStage = null;
            yield return LoadHubAndCreateProfile("ModLinks", (a, u, s, l) => { app = a; ui = u; sceneCtrl = s; liveStage = l; });
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(liveStage, Is.Not.Null);

            Assert.That(app.Session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            Assert.That(app.Session.Profile.Stash.GetCount("mod_red_dot"), Is.EqualTo(0));

            ClickButton(ui.Root.Q<Button>("tab-modding"));
            yield return null;

            Button craftSuppressorLink = ui.Root.Q<Button>("modding-craft-link-mod_suppressor");
            Button traderSuppressorLink = ui.Root.Q<Button>("modding-trader-link-mod_suppressor");
            Button traderRedDotLink = ui.Root.Q<Button>("modding-trader-link-mod_red_dot");
            Assert.That(craftSuppressorLink, Is.Not.Null, "Missing mod_suppressor should render crafting jump link.");
            Assert.That(traderSuppressorLink, Is.Not.Null, "Missing mod_suppressor should render trader jump link.");
            Assert.That(traderRedDotLink, Is.Not.Null, "Missing mod_red_dot should render trader jump link.");

            // 1. CRAFTEN → opens Crafting filtered to Workbench + search text "Schalldämpfer"
            ClickButton(craftSuppressorLink);
            yield return null;
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Crafting));
            Assert.That(ui.ActiveCraftingStationFilter, Is.EqualTo(CraftingStationFilter.Workbench));
            Assert.That(ui.Root.Q<TextField>("crafting-search-input").value, Is.EqualTo("Schalldämpfer"));

            // 2. HÄNDLER → for mod_suppressor opens Traders (offers mode) on trader_quartermaster (lowest Rep tier)
            ClickButton(ui.Root.Q<Button>("tab-modding"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("modding-trader-link-mod_suppressor"));
            yield return null;
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Traders));
            Assert.That(ui.IsTraderContractsModeActive, Is.False);
            Assert.That(ui.SelectedTraderId, Is.EqualTo("trader_quartermaster"));

            // 3. HÄNDLER → for mod_red_dot opens Traders (offers mode) on trader_tech
            ClickButton(ui.Root.Q<Button>("tab-modding"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("modding-trader-link-mod_red_dot"));
            yield return null;
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Traders));
            Assert.That(ui.IsTraderContractsModeActive, Is.False);
            Assert.That(ui.SelectedTraderId, Is.EqualTo("trader_tech"));
        }

        [UnityTest]
        public IEnumerator OrbitButtonsZoomAndReset_DriveLiveStageAndCameraFov_AndResetFlushOnTabExit()
        {
            ZseGameApp app = null;
            HubBunkerUiController ui = null;
            HubBunkerSceneController sceneCtrl = null;
            HubBunkerLiveStageController liveStage = null;
            yield return LoadHubAndCreateProfile("OrbitZoom", (a, u, s, l) => { app = a; ui = u; sceneCtrl = s; liveStage = l; });
            Assert.That(app, Is.Not.Null);

            ClickButton(ui.Root.Q<Button>("tab-modding"));
            yield return null;
            yield return null;

            Assert.That(liveStage.IsModdingInteractiveInspectionActive, Is.True);
            Assert.That(liveStage.WorkbenchWeaponInstance, Is.Not.Null);
            Assert.That(ui.Root.Q("modding-weapon-count-pill"), Is.Null, "Legacy #modding-weapon-count-pill must be removed.");
            Assert.That(ui.Root.Q("modding-rotate-left-btn"), Is.Null, "Legacy #modding-rotate-left-btn must be removed.");
            Assert.That(ui.Root.Q("modding-rotate-right-btn"), Is.Null, "Legacy #modding-rotate-right-btn must be removed.");
            VisualElement stageWindow = ui.Root.Q("modding-stage-window");
            Assert.That(stageWindow, Is.Not.Null, "Missing #modding-stage-window for drag orbit.");
            Assert.That(stageWindow.pickingMode, Is.EqualTo(PickingMode.Position));
            Quaternion rotBefore = liveStage.WorkbenchWeaponInstance.transform.rotation;
            float baseFov = sceneCtrl.TargetCameraPose.FieldOfView;
            Assert.That(baseFov, Is.EqualTo(36f).Within(0.1f));

            // Drag right on modding stage (+64px -> ~+35° target yaw)
            Vector2 center = stageWindow.worldBound.center;
            DispatchPointerDown(stageWindow, button: 0, position: center);
            DispatchPointerMove(stageWindow, button: 0, pressedButtons: 1, position: center + new Vector2(64f, 0f));
            DispatchPointerUp(stageWindow, button: 0, position: center + new Vector2(64f, 0f));
            Assert.That(liveStage.ModdingOrbitTargetYaw, Is.GreaterThan(20f));
            for (int i = 0; i < 8; i++) yield return null;
            Assert.That(liveStage.ModdingOrbitYaw, Is.GreaterThan(0.5f), "Orbit yaw must interpolate smoothly toward positive target yaw.");
            Assert.That(Quaternion.Angle(rotBefore, liveStage.WorkbenchWeaponInstance.transform.rotation), Is.GreaterThan(0.5f));

            // Drag left on modding stage (-128px -> negative target yaw)
            float yawAfterRight = liveStage.ModdingOrbitYaw;
            DispatchPointerDown(stageWindow, button: 0, position: center + new Vector2(64f, 0f));
            DispatchPointerMove(stageWindow, button: 0, pressedButtons: 1, position: center + new Vector2(-64f, 0f));
            DispatchPointerUp(stageWindow, button: 0, position: center + new Vector2(-64f, 0f));
            Assert.That(liveStage.ModdingOrbitTargetYaw, Is.LessThan(-20f));
            for (int i = 0; i < 8; i++) yield return null;
            Assert.That(liveStage.ModdingOrbitYaw, Is.LessThan(yawAfterRight));

            // Zoom toggle
            ClickButton(ui.Root.Q<Button>("modding-zoom-btn"));
            yield return null;
            Assert.That(ui.IsModdingZoomActive, Is.True);
            Assert.That(sceneCtrl.IsModdingZoomActive, Is.True);
            Assert.That(sceneCtrl.TargetCameraPose.FieldOfView, Is.EqualTo(24f).Within(0.1f));
            Assert.That(sceneCtrl.TargetCameraPose.FieldOfView, Is.LessThan(baseFov));

            // Reset orbit
            ClickButton(ui.Root.Q<Button>("modding-reset-orbit-btn"));
            yield return null;
            Assert.That(liveStage.ModdingOrbitTargetYaw, Is.EqualTo(0f).Within(0.001f));
            Assert.That(liveStage.ModdingOrbitTargetPitch, Is.EqualTo(0f).Within(0.001f));

            // Leaving MODDING tab clears interactive inspection, zoom, and resets weapon flush to workbench
            ClickButton(ui.Root.Q<Button>("tab-loadout"));
            yield return null;
            Assert.That(liveStage.IsModdingInteractiveInspectionActive, Is.False);
            Assert.That(sceneCtrl.IsModdingZoomActive, Is.False);
            Assert.That(liveStage.ModdingOrbitYaw, Is.EqualTo(0f).Within(0.001f));
            Assert.That(liveStage.ModdingOrbitPitch, Is.EqualTo(0f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator EmptyState_ZeroFirearms_Clears3DWorkbenchShowcase()
        {
            ZseGameApp app = null;
            HubBunkerUiController ui = null;
            HubBunkerSceneController sceneCtrl = null;
            HubBunkerLiveStageController liveStage = null;
            yield return LoadHubAndCreateProfile("EmptyFirearms", (a, u, s, l) => { app = a; ui = u; sceneCtrl = s; liveStage = l; });
            Assert.That(sceneCtrl, Is.Not.Null);

            PlayerProfileState profile = app.Session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();
            WeaponCatalogConfig wCfg = app.Session.WeaponCatalog ?? WeaponCatalogConfig.Default();
            var firearmInstIds = new List<string>();
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (p != null && p.Quantity > 0 && wCfg.TryGetWeapon(p.ItemId, out WeaponDefinition wDef) && wDef.Slot == ActiveWeaponSlot.Firearm)
                {
                    firearmInstIds.Add(p.InstanceId);
                }
            }

            Assert.That(firearmInstIds.Count, Is.GreaterThanOrEqualTo(1));
            for (int i = 0; i < firearmInstIds.Count; i++)
            {
                Assert.That(app.TrySellStashInstanceToTrader("trader_quartermaster", firearmInstIds[i]).Succeeded, Is.True);
            }

            // 1. Enter MODDING directly with 0 firearms -> empty state visible and 3D workbench completely cleared
            ClickButton(ui.Root.Q<Button>("tab-modding"));
            yield return null;
            yield return null;

            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Modding));
            Assert.That(ui.Root.Q("modding-empty-state").ClassListContains("hidden"), Is.False,
                "MODDING empty state must be visible when player owns 0 firearms.");
            Assert.That(liveStage.ShowcaseWorkbenchWeaponId, Is.EqualTo(string.Empty),
                "3D workbench ShowcaseWorkbenchWeaponId must be cleared when entering MODDING with 0 firearms.");
            Assert.That(liveStage.WorkbenchWeaponInstance, Is.Null,
                "3D workbench weapon instance must be destroyed when entering MODDING with 0 firearms.");
            Assert.That(liveStage.IsModdingInteractiveInspectionActive, Is.False);

            // 2. Leave to Loadout (restores fallback bench showcase) and re-enter MODDING -> clears workbench again
            ClickButton(ui.Root.Q<Button>("tab-loadout"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("tab-modding"));
            yield return null;
            yield return null;

            Assert.That(liveStage.ShowcaseWorkbenchWeaponId, Is.EqualTo(string.Empty));
            Assert.That(liveStage.WorkbenchWeaponInstance, Is.Null);
        }

        [UnityTest]
        [Explicit]
        public IEnumerator Capture_4x_1080p_ModdingTabVerifyScreenshots()
        {
            ZseGameApp app = null;
            HubBunkerUiController ui = null;
            HubBunkerSceneController sceneCtrl = null;
            HubBunkerLiveStageController liveStage = null;
            yield return LoadHubAndCreateProfile("ModdingVerify", (a, u, s, l) => { app = a; ui = u; sceneCtrl = s; liveStage = l; });
            Assert.That(liveStage, Is.Not.Null);

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "ModdingVerify");
            Directory.CreateDirectory(outDir);

            PlayerProfileState profile = app.Session.Profile;
            profile.ReconcileStashGridWithLegacyContainer();
            string pistolA = profile.GetSelectedInstanceIdInSlot(1);
            while (profile.Stash.GetCount("gun_pistol_9mm") < 2)
            {
                profile.TryAddToStashAtomic("gun_pistol_9mm", 1);
            }
            string pistolB = FindOtherInstanceId(profile, "gun_pistol_9mm", pistolA);

            profile.TryAddToStashAtomic("gun_carbine_556", 1);
            string carbineId = FindOtherInstanceId(profile, "gun_carbine_556", string.Empty);

            profile.TryAddToStashAtomic("mod_suppressor", 2);
            profile.TryAddToStashAtomic("mod_red_dot", 2);
            profile.TryAddToStashAtomic("mod_extended_mag", 1);
            profile.TryAddToStashAtomic("mod_vertical_grip", 1);
            profile.TryAddToStashAtomic("mod_tactical_light", 1);

            app.TryAttachModToInstance(HubWeaponTarget.ForStash(pistolA), "mod_suppressor");
            app.TryAttachModToInstance(HubWeaponTarget.ForStash(pistolB), "mod_red_dot");
            app.TryAttachModToInstance(HubWeaponTarget.ForStash(carbineId), "mod_suppressor");
            app.TryAttachModToInstance(HubWeaponTarget.ForStash(carbineId), "mod_red_dot");
            app.TryAttachModToInstance(HubWeaponTarget.ForStash(carbineId), "mod_extended_mag");
            app.TryAttachModToInstance(HubWeaponTarget.ForStash(carbineId), "mod_vertical_grip");
            // Keep mod_tactical_light in Stash (1x) and leave mod_muzzle_brake, mod_scope_3x, mod_quick_mag, mod_tactical_stock at 0 so CRAFTEN/HÄNDLER links show cleanly!

            sceneCtrl.PushStateToUi();
            sceneCtrl.SyncLiveStage(snapAnimations: true);

            // Screenshot 1: AUSRÜSTUNG with unstacked firearms, mod badges & MODDEN -> buttons
            ClickButton(ui.Root.Q<Button>("tab-loadout"));
            ui.SetStashFilter(StashFilterCategory.Weapons);
            sceneCtrl.SnapCameraToTargetPose();
            yield return WaitFrames(6);
            yield return CapturePng(Path.Combine(outDir, "01_loadout_unstacked.png"));

            // Screenshot 2: MODDING standard view with 5.56 Carbine + 4 mounted 3D mods on workbench
            ui.OpenModdingForWeapon(HubWeaponTarget.ForStash(carbineId));
            sceneCtrl.SnapCameraToTargetPose();
            yield return WaitFrames(8);
            yield return CapturePng(Path.Combine(outDir, "02_modding_default.png"));

            // Screenshot 3: MODDING in ZOOM mode with rotated 3D weapon + hover stat-delta preview (Scope3x replacing RedDot) + missing mod CRAFTEN/HÄNDLER links
            ClickButton(ui.Root.Q<Button>("modding-zoom-btn"));
            liveStage.AddModdingWeaponOrbit(45f, 12f);
            sceneCtrl.SnapCameraToTargetPose();
            yield return WaitFrames(24);
            ui.SetModdingHoverPreview(WeaponAttachmentFlags.Scope3x, isDetach: false);
            yield return WaitFrames(4);
            yield return CapturePng(Path.Combine(outDir, "03_modding_zoom_delta.png"));
            ui.ClearModdingHoverPreview();

            // Screenshot 4: HÄNDLER sell list with individually listed firearm instances & mod badges
            ClickButton(ui.Root.Q<Button>("tab-traders"));
            ui.SelectTrader("trader_quartermaster");
            sceneCtrl.SnapCameraToTargetPose();
            yield return WaitFrames(6);
            Button sellWeaponsFilter = ui.Root.Q<Button>("trader-sell-filter-weapons");
            if (sellWeaponsFilter != null) ClickButton(sellWeaponsFilter);
            yield return WaitFrames(4);
            yield return CapturePng(Path.Combine(outDir, "04_trader_sell_unstacked.png"));
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private static IEnumerator CapturePng(string fullPath)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) yield break;
            try
            {
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.Destroy(tex);
            }
        }

        private static string FindOtherInstanceId(PlayerProfileState profile, string itemId, string excludeInstanceId)
        {
            profile.ReconcileStashGridWithLegacyContainer();
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (p == null || p.Quantity <= 0) continue;
                if (!string.Equals(p.ItemId, itemId, StringComparison.Ordinal)) continue;
                if (!string.IsNullOrEmpty(excludeInstanceId) && string.Equals(p.InstanceId, excludeInstanceId, StringComparison.Ordinal)) continue;
                return p.InstanceId;
            }

            return string.Empty;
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

        private static void ClickButton(Button button)
        {
            Assert.That(button, Is.Not.Null, "Attempted to click a null UI Toolkit Button.");
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = button;
            button.SendEvent(evt);
        }
    }
}
