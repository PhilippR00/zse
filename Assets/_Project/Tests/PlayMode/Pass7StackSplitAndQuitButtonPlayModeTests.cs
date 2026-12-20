using System.Collections;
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
    /// Pass 7 Block E (BUG-065 + BUG-067) PlayMode regression suite:
    /// 1. BUG-065: RaidInventoryOverlay HALBIEREN button splits a stack in half with total quantity preserved.
    /// 2. BUG-067: Quit Game button exists in Main Menu below OPTIONEN, in Options Modal, and in Raid [Esc] Pause
    ///    (with 2-click confirmation guard in-raid) and routes cleanly through ZseGameApp.RequestQuitApplication().
    /// </summary>
    [TestFixture]
    public sealed class Pass7StackSplitAndQuitButtonPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string HubBunkerScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";

        [UnityTest]
        public IEnumerator Bug065_RaidInventoryOverlay_SplitButtonSplitsStackInHalfAndPreservesTotal()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidInventoryOverlayController inv = Object.FindAnyObjectByType<RaidInventoryOverlayController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(inv, Is.Not.Null);

            Assert.That(coord.RequestAddRaidLoot("ammo_9mm", 10, preferSecureContainer: false), Is.True);
            GridItemPlacement targetStack = null;
            for (int i = 0; i < coord.Session.CurrentRaid.BackpackGrid.Placements.Count; i++)
            {
                GridItemPlacement p = coord.Session.CurrentRaid.BackpackGrid.Placements[i];
                if (p != null && p.ItemId == "ammo_9mm" && p.Quantity >= 2)
                {
                    targetStack = p;
                    break;
                }
            }
            Assert.That(targetStack, Is.Not.Null, "Must have a stackable ammo_9mm placement with Quantity >= 2.");

            int qtyBefore = targetStack.Quantity;
            int totalBefore = coord.Session.CurrentRaid.BackpackGrid.GetCount("ammo_9mm");
            int placementsBefore = coord.Session.CurrentRaid.BackpackGrid.Placements.Count;

            coord.SetInventoryOverlayOpen(true);
            yield return null;

            Button splitBtn = inv.Root.Q<Button>("inv-btn-split");
            Assert.That(splitBtn, Is.Not.Null, "BUG-065: RaidInventoryOverlay must have inv-btn-split button.");

            Assert.That(coord.RequestSplitRaidItem(false, targetStack.InstanceId), Is.True);
            yield return null;

            Assert.That(coord.Session.CurrentRaid.BackpackGrid.Placements.Count, Is.EqualTo(placementsBefore + 1),
                "BUG-065: Splitting a stack must create a second placement in the grid.");
            Assert.That(coord.Session.CurrentRaid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(totalBefore),
                "BUG-065: Total stack quantity must remain strictly invariant after splitting.");
            Assert.That(targetStack.Quantity, Is.EqualTo(qtyBefore - (qtyBefore / 2)));

            coord.SetInventoryOverlayOpen(false);
            yield return null;
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator Issue36_HubStashList_OffersOneHalfAllForEveryNonWeaponStack_ToBackpackAndSecure()
        {
#if UNITY_EDITOR
            string tempRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "zse_issue36_" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempRoot);
            try
            {
                AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    HubBunkerScenePath,
                    new LoadSceneParameters(LoadSceneMode.Single));
                Assert.That(loadOp, Is.Not.Null);
                while (!loadOp.isDone) yield return null;
                yield return null;

                ZseGameApp app = ZseGameApp.Instance;
                HubBunkerUiController ui = Object.FindAnyObjectByType<HubBunkerUiController>();
                HubBunkerSceneController sceneCtrl = Object.FindAnyObjectByType<HubBunkerSceneController>();
                Assert.That(app, Is.Not.Null);
                Assert.That(ui, Is.Not.Null);
                Assert.That(sceneCtrl, Is.Not.Null);

                app.ConfigureIsolatedSaveStore(tempRoot, reloadCatalog: true);
                app.CreateProfile("Splitter");
                PlayerProfileState profile = app.Session.Profile;

                // Deterministic stash: stackable non-weapon items (ammo, medical, consumable, loot) + one weapon.
                string[] stackables = { "ammo_9mm", "med_bandage", "loot_canned_food", "loot_scrap_metal" };
                for (int i = 0; i < stackables.Length; i++)
                {
                    profile.RemoveUpToFromStash(stackables[i], profile.Stash.GetCount(stackables[i]));
                }

                profile.AddToStash("ammo_9mm", 40);
                profile.AddToStash("med_bandage", 8);
                profile.AddToStash("loot_canned_food", 6);
                profile.AddToStash("loot_scrap_metal", 9);
                profile.AddToStash("melee_combat_knife", 1);

                ui.SetMainMenuVisible(false);
                ui.SelectTab(HubBunkerTab.Loadout, notify: false);
                sceneCtrl.PushStateToUi();
                yield return null;

                // 1. Every non-weapon stack (not only ammo) exposes +1 / +half / ALLE for Backpack AND Secure.
                for (int i = 0; i < stackables.Length; i++)
                {
                    string id = stackables[i];
                    Assert.That(ui.Root.Q<Button>("stash-pack-one-" + id), Is.Not.Null, "Missing BP +1 for " + id);
                    Assert.That(ui.Root.Q<Button>("stash-pack-half-" + id), Is.Not.Null, "Missing BP +half for " + id);
                    Assert.That(ui.Root.Q<Button>("stash-pack-all-" + id), Is.Not.Null, "Missing BP ALLE for " + id);
                    Assert.That(ui.Root.Q<Button>("stash-pack-sec-one-" + id), Is.Not.Null, "Missing SEC +1 for " + id);
                    Assert.That(ui.Root.Q<Button>("stash-pack-sec-half-" + id), Is.Not.Null, "Missing SEC +half for " + id);
                    Assert.That(ui.Root.Q<Button>("stash-pack-sec-all-" + id), Is.Not.Null, "Missing SEC ALLE for " + id);
                }

                // 2. Weapons keep single whole-item pack buttons only.
                Assert.That(ui.Root.Q<Button>("stash-pack-bp-melee_combat_knife"), Is.Not.Null);
                Assert.That(ui.Root.Q<Button>("stash-pack-half-melee_combat_knife"), Is.Null);
                Assert.That(ui.Root.Q<Button>("stash-pack-one-melee_combat_knife"), Is.Null);

                // 3. Real button clicks move exactly 1 / half / all with strictly invariant totals (scrap: 9 in stash).
                const string scrap = "loot_scrap_metal";
                ClickSubmit(ui.Root.Q<Button>("stash-pack-one-" + scrap));
                yield return null;
                Assert.That(profile.LoadoutBackpackGrid.GetCount(scrap), Is.EqualTo(1));
                Assert.That(profile.Stash.GetCount(scrap), Is.EqualTo(8));

                ClickSubmit(ui.Root.Q<Button>("stash-pack-half-" + scrap));
                yield return null;
                Assert.That(profile.LoadoutBackpackGrid.GetCount(scrap), Is.EqualTo(5));
                Assert.That(profile.Stash.GetCount(scrap), Is.EqualTo(4));

                ClickSubmit(ui.Root.Q<Button>("stash-pack-sec-one-" + scrap));
                yield return null;
                Assert.That(profile.LoadoutSecureGrid.GetCount(scrap), Is.EqualTo(1));
                Assert.That(profile.Stash.GetCount(scrap), Is.EqualTo(3));

                ClickSubmit(ui.Root.Q<Button>("stash-pack-sec-all-" + scrap));
                yield return null;
                Assert.That(profile.LoadoutSecureGrid.GetCount(scrap), Is.EqualTo(4));
                Assert.That(profile.Stash.GetCount(scrap), Is.EqualTo(0));
                Assert.That(profile.GetTotalPackedLoadoutCount(scrap), Is.EqualTo(9));

                // 4. Return path: partial unpack buttons for the selected loadout tile exist; core return keeps totals.
                Assert.That(ui.Root.Q<Button>("hub-tile-unpack-one-btn"), Is.Not.Null);
                Assert.That(ui.Root.Q<Button>("hub-tile-unpack-half-btn"), Is.Not.Null);
                GridItemPlacement secTile = profile.LoadoutSecureGrid.Placements[0];
                Assert.That(app.TryUnpackHubLoadoutInstanceToStash(secTile.InstanceId, true, 1, null, null, null), Is.True);
                Assert.That(profile.Stash.GetCount(scrap), Is.EqualTo(1));
                Assert.That(profile.GetTotalPackedLoadoutCount(scrap), Is.EqualTo(8));
            }
            finally
            {
                try
                {
                    System.IO.Directory.Delete(tempRoot, recursive: true);
                }
                catch (System.IO.IOException)
                {
                    // transient OS temp lock
                }
            }
#else
            yield return null;
#endif
        }

        private static void ClickSubmit(Button button)
        {
            Assert.That(button, Is.Not.Null, "Attempted to click a null UI Toolkit Button.");
            using (var evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = button;
                button.SendEvent(evt);
            }
        }

        [UnityTest]
        public IEnumerator Bug067_QuitButtons_ExistInMainMenuAndOptionsAndGuardInRaid()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                HubBunkerScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            HubBunkerUiController hubUi = Object.FindAnyObjectByType<HubBunkerUiController>();
            OptionsModalController options = Object.FindAnyObjectByType<OptionsModalController>();
            Assert.That(hubUi, Is.Not.Null);
            Assert.That(options, Is.Not.Null);
            Assert.That(ZseGameApp.Instance, Is.Not.Null);

            int quitCalls = 0;
            ZseGameApp.Instance.QuitActionOverride = () => quitCalls++;
            try
            {
                // 1. Main Menu: menu-quit-button directly below menu-options-button
                Button menuOptionsBtn = hubUi.Root.Q<Button>("menu-options-button");
                Button menuQuitBtn = hubUi.Root.Q<Button>("menu-quit-button");
                Assert.That(menuOptionsBtn, Is.Not.Null);
                Assert.That(menuQuitBtn, Is.Not.Null, "BUG-067: Profile selection menu must have menu-quit-button.");
                Assert.That(menuQuitBtn.text, Is.EqualTo("SPIEL BEENDEN"));

                using (var submitEvt = NavigationSubmitEvent.GetPooled())
                {
                    submitEvt.target = menuQuitBtn;
                    menuQuitBtn.SendEvent(submitEvt);
                }
                yield return null;
                Assert.That(quitCalls, Is.EqualTo(1), "BUG-067: Clicking menu-quit-button must invoke ZseGameApp.RequestQuitApplication().");

                // 2. Options Modal (from Hub): options-btn-quit quits immediately
                options.OpenOptions(ZseGameApp.Instance.GameSettings, openedFromRaid: false);
                yield return null;
                Button optQuitBtn = options.Root.Q<Button>("options-btn-quit");
                Assert.That(optQuitBtn, Is.Not.Null, "BUG-067: Options modal must have options-btn-quit.");
                using (var submitEvt = NavigationSubmitEvent.GetPooled())
                {
                    submitEvt.target = optQuitBtn;
                    optQuitBtn.SendEvent(submitEvt);
                }
                yield return null;
                Assert.That(quitCalls, Is.EqualTo(2), "BUG-067: Clicking options-btn-quit in Hub must invoke RequestQuitApplication().");

                // 3. In-Raid [Esc] Pause Menu: 2-click safety confirmation guard!
                options.OpenRaidPauseMenu(ZseGameApp.Instance.GameSettings);
                yield return null;
                Button pauseQuitBtn = options.Root.Q<Button>("raid-pause-quit-button");
                Assert.That(pauseQuitBtn, Is.Not.Null, "BUG-067: In-Raid Pause menu must have raid-pause-quit-button.");
                Assert.That(pauseQuitBtn.text, Is.EqualTo("SPIEL BEENDEN"));

                // First click arms confirmation, does NOT quit yet
                using (var submitEvt = NavigationSubmitEvent.GetPooled())
                {
                    submitEvt.target = pauseQuitBtn;
                    pauseQuitBtn.SendEvent(submitEvt);
                }
                yield return null;
                Assert.That(quitCalls, Is.EqualTo(2), "BUG-067: First click in-raid must arm confirmation without quitting.");
                Assert.That(pauseQuitBtn.text, Is.EqualTo("WIRKLICH BEENDEN?"));

                // Second click confirms and quits
                using (var submitEvt = NavigationSubmitEvent.GetPooled())
                {
                    submitEvt.target = pauseQuitBtn;
                    pauseQuitBtn.SendEvent(submitEvt);
                }
                yield return null;
                Assert.That(quitCalls, Is.EqualTo(3), "BUG-067: Second click in-raid must invoke RequestQuitApplication().");
            }
            finally
            {
                if (ZseGameApp.Instance != null)
                {
                    ZseGameApp.Instance.QuitActionOverride = null;
                }
            }
#else
            yield return null;
#endif
        }
    }
}
