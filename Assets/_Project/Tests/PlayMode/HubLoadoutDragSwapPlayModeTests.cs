using System;
using System.Collections;
using System.Collections.Generic;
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
    /// UI Toolkit PlayMode regression tests for Issue #249:
    /// dragging a weapon between Waffenslot 1 and Waffenslot 2 moves that exact weapon instance
    /// (never pulling a second stash copy of the same ItemId), swaps both instances &amp; mods when occupied,
    /// and treats same-slot drops as a no-op.
    /// </summary>
    [TestFixture]
    public sealed class HubLoadoutDragSwapPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";

        private const WeaponAttachmentFlags FullCarbineMods =
            WeaponAttachmentFlags.Suppressor |
            WeaponAttachmentFlags.Scope3x |
            WeaponAttachmentFlags.ExtendedMagazine |
            WeaponAttachmentFlags.TacticalLight |
            WeaponAttachmentFlags.VerticalGrip |
            WeaponAttachmentFlags.TacticalStock;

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
            _camGo = new GameObject("HubLoadout249TestCam");
            Camera cam = _camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            _uiGo = new GameObject("HubLoadout249TestUi");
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

        private static GridItemPlacement AddSingleStashWeapon(
            PlayerProfileState profile,
            string weaponId,
            WeaponAttachmentFlags attachments)
        {
            var before = new HashSet<string>(profile.StashGrid.Placements.Count, StringComparer.Ordinal);
            for (int i = 0; i < profile.StashGrid.Placements.Count; i++)
            {
                before.Add(profile.StashGrid.Placements[i].InstanceId);
            }

            Assert.That(profile.TryAddToStashAtomic(weaponId, 1, attachments), Is.True);
            for (int i = profile.StashGrid.Placements.Count - 1; i >= 0; i--)
            {
                GridItemPlacement p = profile.StashGrid.Placements[i];
                if (!before.Contains(p.InstanceId) && string.Equals(p.ItemId, weaponId, StringComparison.Ordinal))
                {
                    return p;
                }
            }

            Assert.Fail($"Failed to locate added stash placement for '{weaponId}'.");
            return null;
        }

        private void DragElement(VisualElement source, VisualElement target)
        {
            Vector2 start = source.worldBound.center;
            Vector2 end = target.worldBound.center;
            DispatchPointerDown(source, 0, start);
            DispatchPointerMove(rootVisualElement, 0, 1, end);
            DispatchPointerUp(rootVisualElement, 0, end);
        }

        [UnityTest]
        public IEnumerator Issue249_DragWeaponBetweenSlots_MovesExactInstance_SwapsSameItemId_AndSameSlotNoOp()
        {
            ItemsAndLoadoutsConfig itemsCfg = JsonConfigLoader.LoadItemsAndLoadouts(LoadDataTextAsset("items_and_loadouts.json"));
            TraderCatalogConfig tradersCfg = JsonConfigLoader.LoadTraderCatalog(LoadDataTextAsset("traders.json"));
            BunkerAndCraftingConfig bunkerCfg = JsonConfigLoader.LoadBunkerAndCrafting(LoadDataTextAsset("bunker_and_crafting.json"));
            SectorCatalogConfig sectorsCfg = JsonConfigLoader.LoadSectorCatalog(LoadDataTextAsset("sectors.json"));
            WeaponCatalogConfig weaponsCfg = JsonConfigLoader.LoadWeaponCatalog(LoadDataTextAsset("weapons.json"));

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord rec = catalog.CreateProfile("Pass249Tester", itemsCfg, new DateTime(2026, 12, 31, 16, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(rec, itemsCfg);
            session.ConfigureWeaponCatalog(weaponsCfg);

            PlayerProfileState profile = session.Profile;
            profile.Stash.Clear();
            profile.StashGrid.Clear();
            profile.ClearSelectedWeaponInSlot(0);
            profile.ClearSelectedWeaponInSlot(1);

            GridItemPlacement moddedCarbine = AddSingleStashWeapon(profile, "gun_carbine_556", FullCarbineMods);
            GridItemPlacement stockCarbine = AddSingleStashWeapon(profile, "gun_carbine_556", WeaponAttachmentFlags.None);
            Assert.That(session.TrySelectWeaponInstanceInSlot(0, moddedCarbine.InstanceId).Succeeded, Is.True);

            LoadoutSelection lastEmitted = default;
            int emittedCount = 0;

            HubBunkerUiController ui = SetupHubUi(out PanelRenderer panelRenderer);
            ui.LoadoutChanged += sel =>
            {
                lastEmitted = sel;
                emittedCount++;
            };

            yield return null;
            SetPanelRenderer(panelRenderer);
            simulate.FrameUpdate();

            ui.SetMainMenuVisible(false);
            ui.ApplyState(catalog, session, sectorsCfg, bunkerCfg.GetHubTreatmentCostCredits(1), tradersCfg, bunkerCfg);
            ui.SetSelectedLoadout(new LoadoutSelection(
                takeSlot1: true,
                slot1WeaponId: "gun_carbine_556",
                slot1Attachments: FullCarbineMods,
                takeSlot2: false,
                slot2WeaponId: string.Empty,
                slot2Attachments: WeaponAttachmentFlags.None,
                ammoCount: 0,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                slot1AmmoItemId: "ammo_556",
                slot2AmmoItemId: string.Empty));
            yield return null;
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            simulate.Click(rootVisualElement.Q<Button>("tab-loadout"));
            yield return null;
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            VisualElement slot1 = rootVisualElement.Q("loadout-melee-drop-slot");
            VisualElement slot2 = rootVisualElement.Q("loadout-firearm-drop-slot");
            Assert.That(slot1, Is.Not.Null);
            Assert.That(slot2, Is.Not.Null);

            // 1) Fall C: Drag Slot 1 onto Slot 1 -> pure no-op
            DragElement(slot1, slot1);
            yield return null;
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(emittedCount, Is.EqualTo(0));
            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(profile.SelectedSlot2WeaponId, Is.Empty);

            // 2) Fall A (#249 repro): Drag modded carbine from Slot 1 onto empty Slot 2 while 2nd SERIE copy sits in Stash
            DragElement(slot1, slot2);
            yield return null;
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(profile.SelectedSlot1WeaponId, Is.Empty);
            Assert.That(profile.SelectedSlot1InstanceId, Is.Empty);
            Assert.That(profile.SelectedSlot2WeaponId, Is.EqualTo("gun_carbine_556"));
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(profile.Stash.GetCount("gun_carbine_556"), Is.EqualTo(2));
            Assert.That(lastEmitted.TakeSlot1, Is.False);
            Assert.That(lastEmitted.TakeSlot2, Is.True);
            Assert.That(lastEmitted.Slot2Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(ui.CurrentLoadoutModFeedback, Does.Contain("Slot 2 verschoben"));
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-" + moddedCarbine.InstanceId)?.text, Is.EqualTo("SLOT 2"));
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-" + stockCarbine.InstanceId), Is.Null);

            // 3) Fall A reverse: Drag modded carbine from Slot 2 back onto empty Slot 1
            DragElement(slot2, slot1);
            yield return null;
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(profile.SelectedSlot2WeaponId, Is.Empty);
            Assert.That(lastEmitted.TakeSlot1, Is.True);
            Assert.That(lastEmitted.TakeSlot2, Is.False);
            Assert.That(ui.CurrentLoadoutModFeedback, Does.Contain("Slot 1 verschoben"));

            // 4) Fall B: Equip SERIE copy into Slot 2, then drag Slot 1 (modded) onto Slot 2 (SERIE) -> exact swap!
            Assert.That(session.TrySelectWeaponInstanceInSlot(1, stockCarbine.InstanceId).Succeeded, Is.True);
            ui.SetSelectedLoadout(new LoadoutSelection(
                takeSlot1: true,
                slot1WeaponId: "gun_carbine_556",
                slot1Attachments: FullCarbineMods,
                takeSlot2: true,
                slot2WeaponId: "gun_carbine_556",
                slot2Attachments: WeaponAttachmentFlags.None,
                ammoCount: 0,
                putAntidoteInSecureContainer: false,
                bandageCount: 0,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                slot1AmmoItemId: "ammo_556",
                slot2AmmoItemId: "ammo_556"));
            yield return null;
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            DragElement(slot1, slot2);
            yield return null;
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(profile.SelectedSlot1InstanceId, Is.EqualTo(stockCarbine.InstanceId));
            Assert.That(profile.EquippedSlot1Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(profile.SelectedSlot2InstanceId, Is.EqualTo(moddedCarbine.InstanceId));
            Assert.That(profile.EquippedSlot2Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(profile.Stash.GetCount("gun_carbine_556"), Is.EqualTo(2));
            Assert.That(lastEmitted.TakeSlot1, Is.True);
            Assert.That(lastEmitted.TakeSlot2, Is.True);
            Assert.That(lastEmitted.Slot1Attachments, Is.EqualTo(WeaponAttachmentFlags.None));
            Assert.That(lastEmitted.Slot2Attachments, Is.EqualTo(FullCarbineMods));
            Assert.That(ui.CurrentLoadoutModFeedback, Does.Contain("getauscht"));
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-" + stockCarbine.InstanceId)?.text, Is.EqualTo("SLOT 1"));
            Assert.That(rootVisualElement.Q<Label>("stash-equipped-badge-" + moddedCarbine.InstanceId)?.text, Is.EqualTo("SLOT 2"));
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
