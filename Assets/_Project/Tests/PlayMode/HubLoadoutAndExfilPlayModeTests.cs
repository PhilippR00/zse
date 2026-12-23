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
    /// UI Toolkit PlayMode verification for Alpha Pass #118 (no player-level gate in Bunker UI)
    /// and #125 (drag &amp; drop weapon from Hub Backpack directly into Melee/Firearm drop slot with swap &amp; mod preservation).
    /// </summary>
    [TestFixture]
    public sealed class HubLoadoutAndExfilPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        private GameObject _camGo;
        private GameObject _uiGo;

        [TearDown]
        public void TearDown()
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
            _camGo = new GameObject("HubLoadout125TestCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("HubLoadout125TestUi");
            _uiGo.SetActive(false);

            panelRenderer = _uiGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            panelRenderer.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            panelRenderer.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
            Assert.That(panelRenderer.panelSettings, Is.Not.Null);
            Assert.That(panelRenderer.visualTreeAsset, Is.Not.Null);
#endif
            HubBunkerUiController ui = _uiGo.AddComponent<HubBunkerUiController>();
            _uiGo.SetActive(true);
            return ui;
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
        public IEnumerator Issue118And125_BunkerShowsNoLevelGate_AndBackpackWeaponDragEquipsAndSwaps()
        {
            ItemsAndLoadoutsConfig itemsCfg = JsonConfigLoader.LoadItemsAndLoadouts(LoadDataTextAsset("items_and_loadouts.json"));
            TraderCatalogConfig tradersCfg = JsonConfigLoader.LoadTraderCatalog(LoadDataTextAsset("traders.json"));
            BunkerAndCraftingConfig bunkerCfg = JsonConfigLoader.LoadBunkerAndCrafting(LoadDataTextAsset("bunker_and_crafting.json"));
            SectorCatalogConfig sectorsCfg = JsonConfigLoader.LoadSectorCatalog(LoadDataTextAsset("sectors.json"));
            WeaponCatalogConfig weaponsCfg = JsonConfigLoader.LoadWeaponCatalog(LoadDataTextAsset("weapons.json"));

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile("Pass125Tester", itemsCfg, new DateTime(2026, 12, 23, 19, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(rec, itemsCfg);
            session.ConfigureWeaponCatalog(weaponsCfg);

            // Seed high XP (Lv 10) with zero upgrade materials -> Bunker upgrades MUST stay locked!
            session.Profile.AddXp(PlayerLevelCurve.Default.GetTotalXpForLevel(10));
            session.Profile.AddCredits(5000);

            // Mod starter pistol with Suppressor, and pack a modded SMG (Optic) into LoadoutBackpackGrid
            session.Profile.AddToStash("mod_suppressor", 1);
            Assert.That(session.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(session.Profile.LoadoutBackpackGrid.TryAutoAdd("gun_smg_9mm", 1, itemsCfg, WeaponAttachmentFlags.Optic), Is.True);
            GridItemPlacement smgTile = session.Profile.LoadoutBackpackGrid.FindWeaponPlacement("gun_smg_9mm");
            Assert.That(smgTile, Is.Not.Null);

            HubBunkerUiController ui = SetupHubUi(out PanelRenderer panelRenderer);
            yield return null;
            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, sectorsCfg, bunkerCfg.GetHubTreatmentCostCredits(1), tradersCfg, bunkerCfg);
            yield return null;
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // 1) Issue #118: Bunker UI has zero level-bypass labels and upgrade buttons stay disabled without materials
            simulate.Click(rootVisualElement.Q<Button>("tab-bunker"));
            yield return null;
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Label wbReq = rootVisualElement.Q<Label>("bunker-workbench-req");
            Button wbBtn = rootVisualElement.Q<Button>("bunker-upgrade-workbench-btn");
            Assert.That(wbReq, Is.Not.Null);
            Assert.That(wbReq.text, Does.Not.Contain("SPIELER-ST"));
            Assert.That(wbBtn, Is.Not.Null);
            Assert.That(wbBtn.enabledSelf, Is.False);
            Assert.That(wbBtn.text, Does.Not.Contain("STUFEN-BONUS"));

            // 2) Issue #125: Drag SMG from Backpack tile directly into Firearm drop slot -> equips SMG & swaps modded pistol into Backpack!
            simulate.Click(rootVisualElement.Q<Button>("tab-loadout"));
            yield return null;
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            VisualElement smgElem = rootVisualElement.Q($"hub-tile-2-{smgTile.InstanceId}");
            VisualElement firearmSlot = rootVisualElement.Q("loadout-firearm-drop-slot");
            Assert.That(smgElem, Is.Not.Null);
            Assert.That(firearmSlot, Is.Not.Null);

            Vector2 start = smgElem.worldBound.center;
            Vector2 target = firearmSlot.worldBound.center;

            DispatchPointerDown(smgElem, 0, start);
            DispatchPointerMove(rootVisualElement, 0, 1, target);
            DispatchPointerUp(rootVisualElement, 0, target);

            yield return null;
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(session.Profile.SelectedFirearmWeaponId, Is.EqualTo("gun_smg_9mm"));
            Assert.That(session.Profile.EquippedFirearmAttachments, Is.EqualTo(WeaponAttachmentFlags.Optic));
            Assert.That(session.Profile.LoadoutBackpackGrid.GetCount("gun_smg_9mm"), Is.EqualTo(0));

            GridItemPlacement swappedPistol = session.Profile.LoadoutBackpackGrid.FindWeaponPlacement("gun_pistol_9mm");
            Assert.That(swappedPistol, Is.Not.Null);
            Assert.That(swappedPistol.Attachments, Is.EqualTo(WeaponAttachmentFlags.Suppressor));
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
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            typeof(PointerEventBase<T>).GetProperty("pointerId", flags)?.SetValue(evt, pointerId);
            typeof(PointerEventBase<T>).GetProperty("button", flags)?.SetValue(evt, button);
            typeof(PointerEventBase<T>).GetProperty("pressedButtons", flags)?.SetValue(evt, pressedButtons);
            typeof(PointerEventBase<T>).GetProperty("position", flags)?.SetValue(evt, (Vector3)position);
            typeof(PointerEventBase<T>).GetProperty("localPosition", flags)?.SetValue(evt, (Vector3)position);
        }
    }
}
