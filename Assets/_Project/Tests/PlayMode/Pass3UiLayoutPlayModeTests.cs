using System;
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
    /// Regression tests for BUG-030 (Hub header & pill vertical compression with long ScrollViews)
    /// across all 8 Hub tabs in Hub_Bunker.unity.
    /// Kept separate from RuntimeUITestFixture because LoadSceneAsync resets the test panel.
    /// </summary>
    [TestFixture]
    public sealed class Pass3HubLayoutPlayModeTests
    {
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_Pass3HubLayout_" + Guid.NewGuid().ToString("N"));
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
                try { Directory.Delete(_tempSaveRoot, recursive: true); } catch (IOException) { }
            }
        }

        [UnityTest]
        public IEnumerator Bug030_All8HubTabs_PanelHeadersAndPills_AreUncrushedAndNonOverlapping()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();

            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("LayoutTester");
            sceneCtrl.PushStateToUi();
            yield return null;

            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            yield return null;
            yield return null;

            string[] tabButtons =
            {
                "tab-deploy",
                "tab-loadout",
                "tab-bunker",
                "tab-crew",
                "tab-traders",
                "tab-crafting",
                "tab-character",
                "tab-coop"
            };

            string[] tabViewNames =
            {
                "view-deploy",
                "view-loadout",
                "view-bunker",
                "view-crew",
                "view-traders",
                "view-crafting",
                "view-character",
                "view-coop"
            };

            int totalHeadersChecked = 0;

            for (int t = 0; t < tabButtons.Length; t++)
            {
                Button tabBtn = ui.Root.Q<Button>(tabButtons[t]);
                Assert.That(tabBtn, Is.Not.Null, $"Missing tab button '{tabButtons[t]}'.");
                ClickButton(tabBtn);
                yield return null;
                yield return null;

                VisualElement view = ui.Root.Q<VisualElement>(tabViewNames[t]);
                Assert.That(view, Is.Not.Null, $"Missing tab view '{tabViewNames[t]}'.");
                Assert.That(view.ClassListContains("hidden"), Is.False, $"Tab view '{tabViewNames[t]}' stayed hidden.");

                List<VisualElement> headers = view.Query<VisualElement>(className: "panel-header-row").ToList();
                for (int h = 0; h < headers.Count; h++)
                {
                    VisualElement header = headers[h];
                    if (!IsElementEffectivelyVisible(header))
                    {
                        continue;
                    }

                    Rect hb = header.worldBound;
                    Assert.That(hb.width, Is.GreaterThan(40f), $"Tab '{tabViewNames[t]}' header #{h} has collapsed width ({hb.width:F1}px).");
                    Assert.That(hb.height, Is.GreaterThanOrEqualTo(34f),
                        $"Tab '{tabViewNames[t]}' header #{h} is vertically crushed (height={hb.height:F1}px < 34px).");

                    totalHeadersChecked++;

                    // Verify heading & eyebrow stay strictly inside header bounds
                    Label heading = header.Q<Label>(className: "panel-heading");
                    if (heading != null && IsElementEffectivelyVisible(heading))
                    {
                        Rect headB = heading.worldBound;
                        Assert.That(headB.yMax, Is.LessThanOrEqualTo(hb.yMax + 1.5f),
                            $"Tab '{tabViewNames[t]}' heading '{heading.text}' overflows bottom of header ({headB.yMax:F1} > {hb.yMax:F1}).");
                        Assert.That(headB.yMin, Is.GreaterThanOrEqualTo(hb.yMin - 1.5f),
                            $"Tab '{tabViewNames[t]}' heading '{heading.text}' overflows top of header.");
                    }

                    // Verify every micro-pill / status-pill inside header is uncrushed and inside header bounds
                    List<VisualElement> pills = header.Query<VisualElement>(className: "micro-pill").ToList();
                    pills.AddRange(header.Query<VisualElement>(className: "status-pill").ToList());
                    for (int p = 0; p < pills.Count; p++)
                    {
                        VisualElement pill = pills[p];
                        if (!IsElementEffectivelyVisible(pill))
                        {
                            continue;
                        }

                        Rect pb = pill.worldBound;
                        Assert.That(pb.height, Is.GreaterThanOrEqualTo(20f),
                            $"Tab '{tabViewNames[t]}' pill '{pill.name}' is vertically squished (height={pb.height:F1}px).");
                        Assert.That(pb.yMin, Is.GreaterThanOrEqualTo(hb.yMin - 1.5f),
                            $"Tab '{tabViewNames[t]}' pill '{pill.name}' clips above header.");
                        Assert.That(pb.yMax, Is.LessThanOrEqualTo(hb.yMax + 1.5f),
                            $"Tab '{tabViewNames[t]}' pill '{pill.name}' clips below header ({pb.yMax:F1} > {hb.yMax:F1}).");
                    }

                    // Verify title stack and pill group do not overlap horizontally
                    VisualElement titleStack = header.Q<VisualElement>(className: "panel-title-stack");
                    VisualElement pillGroup = header.Q<VisualElement>(className: "header-pill-group");
                    if (titleStack != null && pillGroup != null &&
                        IsElementEffectivelyVisible(titleStack) && IsElementEffectivelyVisible(pillGroup))
                    {
                        Rect tb = titleStack.worldBound;
                        Rect pg = pillGroup.worldBound;
                        Assert.That(tb.xMax, Is.LessThanOrEqualTo(pg.xMin + 1.5f),
                            $"Tab '{tabViewNames[t]}' header title overlaps pill group ({tb.xMax:F1} > {pg.xMin:F1}).");
                    }

                    // Verify header does not overlap the immediate next visible sibling (banner / scrollview)
                    VisualElement parent = header.parent;
                    if (parent != null)
                    {
                        int idx = parent.IndexOf(header);
                        for (int s = idx + 1; s < parent.childCount; s++)
                        {
                            VisualElement sib = parent[s];
                            if (!IsElementEffectivelyVisible(sib))
                            {
                                continue;
                            }

                            Rect sb = sib.worldBound;
                            if (sb.height > 1f)
                            {
                                Assert.That(hb.yMax, Is.LessThanOrEqualTo(sb.yMin + 1.5f),
                                    $"Tab '{tabViewNames[t]}' header overlaps following sibling '{sib.name}' ({hb.yMax:F1} > {sb.yMin:F1}).");
                                break;
                            }
                        }
                    }
                }
            }

            Assert.That(totalHeadersChecked, Is.GreaterThanOrEqualTo(8), "Expected to validate headers across Hub tabs.");
        }

        private static bool IsElementEffectivelyVisible(VisualElement el)
        {
            VisualElement cur = el;
            while (cur != null)
            {
                if (cur.ClassListContains("hidden") || cur.resolvedStyle.display == DisplayStyle.None)
                {
                    return false;
                }
                cur = cur.parent;
            }
            return el.worldBound.width > 0.5f && el.worldBound.height > 0.5f;
        }

        private static void ClickButton(Button btn)
        {
            Assert.That(btn, Is.Not.Null);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = btn;
            btn.SendEvent(evt);
        }
    }

    /// <summary>
    /// Regression tests for BUG-032 (In-Raid Inventory Overlay 6x5 backpack breakout,
    /// Secure Container header overlap, and TRAGEGEWICHT stat overflow).
    /// </summary>
    [TestFixture]
    public sealed class Pass3RaidInventoryLayoutPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string InventoryUxmlPath = "Assets/_Project/UI/HUD/RaidInventoryOverlay.uxml";

        [UnityTest]
        public IEnumerator Bug032_RaidInventoryOverlay_GridContainment_HeaderBadges_AndStatRows_HaveZeroOverlapOrOverflow()
        {
            var camGo = new GameObject("Pass3InvLayoutCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var invGo = new GameObject("Pass3RaidInventoryOverlay");
            invGo.SetActive(false);
            PanelRenderer pr = invGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(InventoryUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            RaidInventoryOverlayController overlay = invGo.AddComponent<RaidInventoryOverlayController>();
            invGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var session = new HubRaidSession(itemsCfg);
            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            var infection = new InfectionState(InfectionConfig.Default());
            var survival = new PlayerSurvivalState(SurvivalConfig.Default());

            Assert.That(session.TryStartRaid(itemsCfg.CreateDefaultLoadoutSelection()), Is.True);
            // Populate realistic heavy loot (2x2 vehicle parts, electronics, water, bandage, medkit)
            session.TryAddRaidLoot("loot_vehicle_parts", 1, preferSecureContainer: false);
            session.TryAddRaidLoot("loot_electronics", 2, preferSecureContainer: false);
            session.TryAddRaidLoot("loot_water_bottle", 2, preferSecureContainer: false);
            session.TryAddRaidLoot("loot_bandage", 1, preferSecureContainer: false);
            session.TryAddRaidLoot("loot_med_kit", 1, preferSecureContainer: false);
            combat.ResetFromRaidLoadout(session.CurrentRaid, itemsCfg.AmmoItemId);
            combat.ApplyDamage(58);
            survival.SetVitalsForTesting(hunger: 81f, thirst: 73f, bleedStacks: 0);
            survival.Tick(0.1, session, combat, infection);

            overlay.SetOpen(true);
            overlay.ApplyState(session, combat, infection, survival);
            for (int i = 0; i < 4; i++) simulate.FrameUpdate();

            // Select an item with a long description to trigger worst-case inspector intrinsic text width
            GridItemPlacement vp = session.CurrentRaid.BackpackGrid.Placements[0];
            Button row = rootVisualElement.Q<Button>("list-item-bp-" + vp.InstanceId);
            Assert.That(row, Is.Not.Null);
            using (var evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = row;
                row.SendEvent(evt);
            }
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            VisualElement modal = rootVisualElement.Q<VisualElement>("raid-inventory-modal");
            VisualElement bpPanel = rootVisualElement.Q<VisualElement>("inv-backpack-panel");
            VisualElement bpScroll = rootVisualElement.Q<VisualElement>("inv-backpack-scroll");
            VisualElement weightBar = rootVisualElement.Q<VisualElement>("inv-weight-bar-panel");
            VisualElement midCol = rootVisualElement.Q<VisualElement>("inv-middle-col");
            VisualElement secPanel = rootVisualElement.Q<VisualElement>("inv-secure-panel");
            VisualElement secList = rootVisualElement.Q<VisualElement>("inv-secure-list");
            VisualElement survPanel = rootVisualElement.Q<VisualElement>("inv-survival-panel");
            VisualElement inspPanel = rootVisualElement.Q<VisualElement>("inv-inspector-panel");
            VisualElement inspScroll = rootVisualElement.Q<VisualElement>("inv-inspect-scroll");
            VisualElement actionsStack = rootVisualElement.Q<VisualElement>(className: "inv-actions-stack");
            Label bpBadge = rootVisualElement.Q<Label>("inv-backpack-cells");
            Label secCells = rootVisualElement.Q<Label>("inv-secure-cells");
            Label encVal = rootVisualElement.Q<Label>("inv-stat-encumbrance");

            Assert.That(modal, Is.Not.Null);
            Assert.That(bpPanel, Is.Not.Null);
            Assert.That(bpScroll, Is.Not.Null);
            Assert.That(weightBar, Is.Not.Null);
            Assert.That(midCol, Is.Not.Null);
            Assert.That(secPanel, Is.Not.Null);
            Assert.That(secList, Is.Not.Null);
            Assert.That(survPanel, Is.Not.Null);
            Assert.That(inspPanel, Is.Not.Null);
            Assert.That(inspScroll, Is.Not.Null);
            Assert.That(actionsStack, Is.Not.Null);
            Assert.That(bpBadge, Is.Not.Null);
            Assert.That(secCells, Is.Not.Null);
            Assert.That(encVal, Is.Not.Null);

            // UI Hygiene: zero legacy Tetris labels or rotate controls remain
            Assert.That(rootVisualElement.Q("inv-btn-rotate"), Is.Null);
            Assert.That(rootVisualElement.Q("inv-inspect-size"), Is.Null);
            Assert.That(bpBadge.text, Does.Contain("POSTEN"));
            Assert.That(bpBadge.text, Does.Contain("kg"));
            Assert.That(bpBadge.text, Does.Not.Contain("ZELLEN"));
            Assert.That(secCells.text, Does.Contain("/ 3 PLÄTZE"));
            Assert.That(secCells.text, Does.Not.Contain("ZELLEN"));

            Rect modalB = modal.worldBound;
            Rect bpPanelB = bpPanel.worldBound;
            Rect bpScrollB = bpScroll.worldBound;
            Rect midColB = midCol.worldBound;
            Rect secPanelB = secPanel.worldBound;
            Rect secListB = secList.worldBound;
            Rect survPanelB = survPanel.worldBound;
            Rect inspPanelB = inspPanel.worldBound;
            Rect actionsB = actionsStack.worldBound;

            // 1. Backpack scrollable list strictly contained inside backpack panel & modal
            Assert.That(bpScrollB.width, Is.GreaterThanOrEqualTo(340f), "Backpack list width unexpectedly shrunk.");
            Assert.That(bpScrollB.height, Is.GreaterThanOrEqualTo(120f), "Backpack scroll view must have usable vertical height.");
            Assert.That(bpScrollB.xMin, Is.GreaterThanOrEqualTo(bpPanelB.xMin + 2f),
                $"Backpack list overflows left of its panel ({bpScrollB.xMin:F1} < {bpPanelB.xMin:F1}).");
            Assert.That(bpScrollB.xMax, Is.LessThanOrEqualTo(bpPanelB.xMax - 2f),
                $"Backpack list overflows right of its panel ({bpScrollB.xMax:F1} > {bpPanelB.xMax:F1}).");
            Assert.That(bpScrollB.yMax, Is.LessThanOrEqualTo(bpPanelB.yMax),
                $"Backpack list overflows bottom of its panel ({bpScrollB.yMax:F1} > {bpPanelB.yMax:F1}).");

            // 2. Three columns strictly non-overlapping and inside modal; inspector action buttons never clipped
            Assert.That(bpPanelB.xMax, Is.LessThanOrEqualTo(midColB.xMin + 0.5f),
                $"Backpack column overlaps middle column ({bpPanelB.xMax:F1} > {midColB.xMin:F1}).");
            Assert.That(midColB.xMax, Is.LessThanOrEqualTo(inspPanelB.xMin + 0.5f),
                $"Middle column overlaps inspector column ({midColB.xMax:F1} > {inspPanelB.xMin:F1}).");
            Assert.That(inspPanelB.xMax, Is.LessThanOrEqualTo(modalB.xMax + 0.5f),
                $"Inspector column overflows modal right edge ({inspPanelB.xMax:F1} > {modalB.xMax:F1}).");
            Assert.That(inspPanelB.width, Is.GreaterThanOrEqualTo(260f),
                $"Inspector column too narrow ({inspPanelB.width:F1}px).");
            Assert.That(actionsB.yMax, Is.LessThanOrEqualTo(inspPanelB.yMax + 0.5f),
                $"Inspector action buttons clipped at bottom ({actionsB.yMax:F1} > {inspPanelB.yMax:F1}).");

            // 3. Secure container 3-slot list strictly inside secure panel, and header text does not overlap badge
            Assert.That(secListB.xMin, Is.GreaterThanOrEqualTo(secPanelB.xMin + 2f));
            Assert.That(secListB.xMax, Is.LessThanOrEqualTo(secPanelB.xMax - 2f));

            VisualElement secHeaderLeft = secPanel.Q<VisualElement>(className: "inv-panel-header-left");
            Assert.That(secHeaderLeft, Is.Not.Null);
            Rect secLeftB = secHeaderLeft.worldBound;
            Rect secBadgeB = secCells.worldBound;
            Assert.That(secLeftB.xMax, Is.LessThanOrEqualTo(secBadgeB.xMin + 1.0f),
                $"Secure container header text overlaps badge ({secLeftB.xMax:F1} > {secBadgeB.xMin:F1}).");
            Assert.That(secBadgeB.xMax, Is.LessThanOrEqualTo(secPanelB.xMax),
                $"Secure container badge overflows right edge ({secBadgeB.xMax:F1} > {secPanelB.xMax:F1}).");

            // 4. All survival stat rows (especially TRAGEGEWICHT) stay strictly inside survival panel & non-overlapping
            List<VisualElement> statRows = survPanel.Query<VisualElement>(className: "inv-stat-row").ToList();
            Assert.That(statRows.Count, Is.EqualTo(6));
            for (int r = 0; r < statRows.Count; r++)
            {
                Label lbl = statRows[r].Q<Label>(className: "inv-stat-label");
                Label val = statRows[r].Q<Label>(className: "inv-stat-value");
                Assert.That(lbl, Is.Not.Null);
                Assert.That(val, Is.Not.Null);

                Rect lb = lbl.worldBound;
                Rect vb = val.worldBound;
                Assert.That(lb.xMax, Is.LessThanOrEqualTo(vb.xMin + 1.0f),
                    $"Stat row '{lbl.text}' label overlaps value ({lb.xMax:F1} > {vb.xMin:F1}).");
                Assert.That(vb.xMax, Is.LessThanOrEqualTo(survPanelB.xMax - 2f),
                    $"Stat row '{lbl.text}' value '{val.text}' overflows survival panel ({vb.xMax:F1} > {survPanelB.xMax:F1}).");
            }

            UnityEngine.Object.Destroy(invGo);
            UnityEngine.Object.Destroy(camGo);
            yield return null;
        }
    }
}
