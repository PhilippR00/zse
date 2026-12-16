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
    /// End-to-end PlayMode verification for Hub 2.0 Pass 3 3D & Camera Fixes:
    ///   - BUG-033: 3D Tactical Map Table viewport corner orientation (TL left-top, TR right-top, BL left-bottom, BR right-bottom)
    ///              and West-left (BUNKER 04) / East-right (Klinik/Chemiepark) projection.
    ///   - BUG-035: Workbench hero weapon seated flat & flush on the rubber gunsmith mat (0 clipping, 0 floating).
    ///   - BUG-036: CO-OP airlock camera zoom frames all 4 lamps unobstructed below top dock + translucent player name chips.
    /// </summary>
    [TestFixture]
    public sealed class Pass3Hub3DVerificationPlayModeTests
    {
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_Pass3Hub3D_" + Guid.NewGuid().ToString("N"));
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
        public IEnumerator Pass3_MapTableOrientation_FlatWorkbenchWeapon_AndCoopLampZoomWithNameChips_VerifyEndToEnd()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Hub_Bunker", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            HubBunkerLiveStageController stage = UnityEngine.Object.FindAnyObjectByType<HubBunkerLiveStageController>();

            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(stage, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("Pass3Commander");
            sceneCtrl.PushStateToUi();
            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return null;

            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            yield return null;

            // -----------------------------------------------------------------
            // 1. BUG-033: Deploy Map Table Viewport Orientation & Pin Order
            // -----------------------------------------------------------------
            ClickButton(ui.Root.Q<Button>("tab-deploy"));
            sceneCtrl.SnapCameraToTargetPose();
            sceneCtrl.UpdateProjectedMapPins();
            yield return null;

            Camera cam = sceneCtrl.HubCamera;
            Assert.That(cam, Is.Not.Null);
            Assert.That(
                stage.TryGetMapTableCornerViewports(cam, out Vector2 tl, out Vector2 tr, out Vector2 bl, out Vector2 br, out Vector3 normal),
                Is.True,
                "Failed to project 3D map table corners.");

            Assert.That(tl.x, Is.LessThan(tr.x), $"TL must be LEFT of TR (tl={tl}, tr={tr}).");
            Assert.That(bl.x, Is.LessThan(br.x), $"BL must be LEFT of BR (bl={bl}, br={br}).");
            Assert.That(tl.y, Is.LessThan(bl.y), $"TL must be ABOVE BL in top-down UI coords (tl={tl}, bl={bl}).");
            Assert.That(tr.y, Is.LessThan(br.y), $"TR must be ABOVE BR in top-down UI coords (tr={tr}, br={br}).");
            Assert.That(Vector3.Dot(normal, -cam.transform.forward), Is.GreaterThan(0.55f),
                "Map table surface normal must face toward the Deploy camera.");

            var sectorVps = new Dictionary<string, Vector2>(StringComparer.Ordinal);
            Assert.That(stage.TryProjectMapMarkersToViewport(cam, out Vector2 homeVp, sectorVps), Is.True);
            Assert.That(sectorVps.ContainsKey("sector_01_lindenstrasse"), Is.True);
            Assert.That(sectorVps.ContainsKey("sector_04_klinik"), Is.True);
            Assert.That(sectorVps.ContainsKey("sector_06_chemiepark"), Is.True);
            Assert.That(homeVp.x, Is.LessThan(sectorVps["sector_01_lindenstrasse"].x),
                "BUNKER 04 must be LEFT of Sektor 01 Lindenstrasse.");
            Assert.That(sectorVps["sector_01_lindenstrasse"].x, Is.LessThan(sectorVps["sector_04_klinik"].x),
                "Sektor 01 (FUSS) must be LEFT of Sektor 04 Klinik (KFZ).");
            Assert.That(sectorVps["sector_02_altstadt"].y, Is.LessThan(sectorVps["sector_03_klaerwerk"].y),
                "Sektor 02 Altstadt (North) must be ABOVE Sektor 03 Klaerwerk (South).");
            Assert.That(sectorVps["sector_04_klinik"].y, Is.LessThan(sectorVps["sector_06_chemiepark"].y),
                "Sektor 04 Klinik (North) must be ABOVE Sektor 06 Chemiepark (South).");

            // -----------------------------------------------------------------
            // 2. BUG-035: Workbench Hero Weapon Lies Flat & Flush on Rubber Mat
            // -----------------------------------------------------------------
            ClickButton(ui.Root.Q<Button>("tab-crafting"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return null;

            GameObject benchAnchor = GameObject.Find("Anchor_Workbench_HeroWeapon");
            Assert.That(benchAnchor, Is.Not.Null);
            Transform weaponTf = null;
            for (int i = 0; i < benchAnchor.transform.childCount; i++)
            {
                Transform ch = benchAnchor.transform.GetChild(i);
                if (ch.name.StartsWith("WorkbenchShowcase_", StringComparison.Ordinal))
                {
                    weaponTf = ch;
                    break;
                }
            }
            Assert.That(weaponTf, Is.Not.Null, "Expected spawned WorkbenchShowcase weapon under Anchor_Workbench_HeroWeapon.");

            Renderer[] wRends = weaponTf.GetComponentsInChildren<Renderer>(includeInactive: false);
            Assert.That(wRends.Length, Is.GreaterThan(0));
            Bounds wb = wRends[0].bounds;
            for (int i = 1; i < wRends.Length; i++) wb.Encapsulate(wRends[i].bounds);

            float matY = benchAnchor.transform.position.y;
            Assert.That(wb.min.y, Is.InRange(matY - 0.015f, matY + 0.020f),
                $"Workbench weapon is floating or sinking into mat (min.y={wb.min.y:F3} vs matY={matY:F3}).");
            Assert.That(wb.size.y, Is.LessThan(Mathf.Max(wb.size.x, wb.size.z)),
                $"Workbench weapon must lie flat on its side, not stand upright (size={wb.size}).");

            // -----------------------------------------------------------------
            // 3. BUG-036: CO-OP Airlock Zoom, Unobstructed Lamps & Name Chips
            // -----------------------------------------------------------------
            ClickButton(ui.Root.Q<Button>("tab-coop"));
            sceneCtrl.SnapCameraToTargetPose();
            sceneCtrl.UpdateProjectedCoopLampLabels();
            yield return null;
            yield return null;
            sceneCtrl.UpdateProjectedCoopLampLabels();
            yield return null;

            var lampVps = new Vector2[4];
            Assert.That(stage.TryProjectCoopLampsToViewport(cam, lampVps), Is.True, "CO-OP lamps failed to project.");

            Rect rootRect = ui.Root.worldBound;
            VisualElement topDock = ui.Root.Q<VisualElement>(className: "coop-top-dock");
            VisualElement botDock = ui.Root.Q<VisualElement>(className: "coop-bottom-dock");
            Assert.That(topDock, Is.Not.Null);
            Assert.That(botDock, Is.Not.Null);

            float topDockBottomNorm = topDock.worldBound.yMax / Mathf.Max(1f, rootRect.height);
            float botDockTopNorm = botDock.worldBound.yMin / Mathf.Max(1f, rootRect.height);

            for (int i = 0; i < 4; i++)
            {
                Assert.That(lampVps[i].x, Is.InRange(0.10f, 0.90f), $"CO-OP lamp #{i} out of horizontal frame ({lampVps[i]}).");
                Assert.That(lampVps[i].y, Is.GreaterThan(topDockBottomNorm + 0.04f),
                    $"CO-OP lamp #{i} (or name chip above it) is clipped by top UI dock (lampY={lampVps[i].y:F3} <= topDockBottom+0.04={topDockBottomNorm + 0.04f:F3}).");
                Assert.That(lampVps[i].y, Is.LessThan(botDockTopNorm - 0.08f),
                    $"CO-OP lamp #{i} lower rim is grazed by bottom UI dock (lampY={lampVps[i].y:F3} >= botDockTop-0.08={botDockTopNorm - 0.08f:F3}).");
            }

            // Occupied slot 0 shows translucent player name chip; unoccupied slots 1..3 remain hidden!
            VisualElement chip0 = ui.Root.Q<VisualElement>("coop-lamp-chip-0");
            Label name0 = ui.Root.Q<Label>("coop-lamp-name-0");
            Assert.That(chip0, Is.Not.Null);
            Assert.That(chip0.ClassListContains("hidden"), Is.False, "Occupied slot 0 name chip must be visible.");
            Assert.That(name0.text, Does.Contain("PASS3COMMANDER"));
            for (int i = 1; i < 4; i++)
            {
                VisualElement emptyChip = ui.Root.Q<VisualElement>($"coop-lamp-chip-{i}");
                Assert.That(emptyChip, Is.Not.Null);
                Assert.That(emptyChip.ClassListContains("hidden"), Is.True, $"Empty CO-OP slot #{i} chip must stay hidden.");
            }
        }

        private static void ClickButton(Button btn)
        {
            Assert.That(btn, Is.Not.Null);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = btn;
            btn.SendEvent(evt);
        }
    }
}
