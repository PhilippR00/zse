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
            // 2. BUG-035: ALL 7 Workbench Hero Weapons (incl. Firearms + All 4 Mods!)
            //    must lie genuinely FLAT (size.y <= 0.14m), flush on mat, and strictly INSIDE mat bounds!
            // -----------------------------------------------------------------
            ClickButton(ui.Root.Q<Button>("tab-crafting"));
            sceneCtrl.SnapCameraToTargetPose();
            yield return null;

            GameObject benchAnchor = GameObject.Find("Anchor_Workbench_HeroWeapon");
            Assert.That(benchAnchor, Is.Not.Null);
            Vector3 matCenter = benchAnchor.transform.position;
            const float matHalfX = 0.29f; // GunsmithMat width = 0.58m
            const float matHalfZ = 0.58f; // GunsmithMat length = 1.16m

            WeaponAttachmentFlags allMods = WeaponAttachmentFlags.None;
            foreach (WeaponAttachmentFlags f in WeaponCatalogConfig.GetSingleFlags())
            {
                allMods |= f;
            }

            (string weaponId, bool isFirearm, WeaponAttachmentFlags mods)[] weaponCases =
            {
                ("gun_pistol_9mm",     true,  WeaponAttachmentFlags.None),
                ("gun_pistol_9mm",     true,  allMods),
                ("gun_smg_9mm",        true,  WeaponAttachmentFlags.None),
                ("gun_smg_9mm",        true,  allMods),
                ("gun_shotgun_12g",    true,  WeaponAttachmentFlags.None),
                ("gun_shotgun_12g",    true,  allMods),
                ("gun_carbine_556",    true,  WeaponAttachmentFlags.None),
                ("gun_carbine_556",    true,  allMods),
                ("melee_crowbar",      false, WeaponAttachmentFlags.None),
                ("melee_combat_knife", false, WeaponAttachmentFlags.None),
                ("melee_fire_axe",     false, WeaponAttachmentFlags.None),
            };

            foreach (var (weaponId, isFirearm, mods) in weaponCases)
            {
                var testLoadout = new LoadoutSelection(
                    takeMelee: true,
                    takeFirearm: isFirearm,
                    ammoCount: 0,
                    putAntidoteInSecureContainer: false,
                    bandageCount: 0,
                    medkitCount: 0,
                    foodCount: 0,
                    waterCount: 0,
                    meleeWeaponId: isFirearm ? "melee_crowbar" : weaponId,
                    firearmWeaponId: isFirearm ? weaponId : string.Empty,
                    firearmAttachments: mods);

                stage.ApplyFullState(
                    app.Session.Profile,
                    testLoadout,
                    app.SectorCatalog,
                    app.SelectedSectorId,
                    app.SelectedTimeOfDay,
                    "trader_medic",
                    null,
                    snapAnimations: true);
                yield return null;

                Transform weaponTf = benchAnchor.transform.Find($"WorkbenchShowcase_{weaponId}");
                Assert.That(weaponTf, Is.Not.Null, $"Expected WorkbenchShowcase_{weaponId} under Anchor_Workbench_HeroWeapon.");

                Renderer[] wRends = weaponTf.GetComponentsInChildren<Renderer>(includeInactive: false);
                Assert.That(wRends.Length, Is.GreaterThan(0));
                Bounds wb = wRends[0].bounds;
                for (int i = 1; i < wRends.Length; i++) wb.Encapsulate(wRends[i].bounds);

                string label = mods != WeaponAttachmentFlags.None ? $"{weaponId}+ALLMODS" : weaponId;
                Assert.That(wb.min.y, Is.InRange(matCenter.y - 0.015f, matCenter.y + 0.020f),
                    $"[{label}] floating/sinking on mat (min.y={wb.min.y:F3} vs matY={matCenter.y:F3}).");
                Assert.That(wb.size.y, Is.LessThanOrEqualTo(0.14f),
                    $"[{label}] is standing upright on edge instead of lying flat on its side (size={wb.size}).");
                Assert.That(wb.min.x, Is.GreaterThanOrEqualTo(matCenter.x - matHalfX - 0.005f),
                    $"[{label}] overhangs west edge of GunsmithMat ({wb.min.x:F3} < {matCenter.x - matHalfX:F3}).");
                Assert.That(wb.max.x, Is.LessThanOrEqualTo(matCenter.x + matHalfX + 0.005f),
                    $"[{label}] overhangs east edge of GunsmithMat ({wb.max.x:F3} > {matCenter.x + matHalfX:F3}).");
                Assert.That(wb.min.z, Is.GreaterThanOrEqualTo(matCenter.z - matHalfZ - 0.005f),
                    $"[{label}] overhangs south edge of GunsmithMat ({wb.min.z:F3} < {matCenter.z - matHalfZ:F3}).");
                Assert.That(wb.max.z, Is.LessThanOrEqualTo(matCenter.z + matHalfZ + 0.005f),
                    $"[{label}] overhangs north edge of GunsmithMat ({wb.max.z:F3} > {matCenter.z + matHalfZ:F3}).");
            }

            // Restore default stage state before CO-OP check
            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return null;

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
            VisualElement bottomBar = ui.Root.Q<VisualElement>("hub-bottom-bar");
            Assert.That(topDock, Is.Not.Null);
            Assert.That(botDock, Is.Not.Null);
            Assert.That(bottomBar, Is.Not.Null);
            Assert.That(botDock.worldBound.yMax, Is.LessThanOrEqualTo(bottomBar.worldBound.yMin + 1f),
                $"CO-OP bottom dock overflows into hub bottom bar ({botDock.worldBound.yMax:F1} > {bottomBar.worldBound.yMin:F1}).");

            float topDockBottomNorm = topDock.worldBound.yMax / Mathf.Max(1f, rootRect.height);
            float botDockTopNorm = botDock.worldBound.yMin / Mathf.Max(1f, rootRect.height);
            float[] lampTopUiYs = new float[4];
            float[] lampBottomUiYs = new float[4];

            for (int i = 0; i < 4; i++)
            {
                Assert.That(lampVps[i].x, Is.InRange(0.10f, 0.90f), $"CO-OP lamp #{i} out of horizontal frame ({lampVps[i]}).");
                Assert.That(lampVps[i].y, Is.GreaterThan(topDockBottomNorm + 0.04f),
                    $"CO-OP lamp #{i} (or name chip above it) is clipped by top UI dock (lampY={lampVps[i].y:F3} <= topDockBottom+0.04={topDockBottomNorm + 0.04f:F3}).");
                Assert.That(lampVps[i].y, Is.LessThan(botDockTopNorm - 0.08f),
                    $"CO-OP lamp #{i} lower rim is grazed by bottom UI dock (lampY={lampVps[i].y:F3} >= botDockTop-0.08={botDockTopNorm - 0.08f:F3}).");

                // Also verify the actual 3D top & bottom rims of the circular lamp mesh stay unobstructed!
                GameObject lampGo = GameObject.Find($"Mod_Coop_Lamp_{i}");
                Assert.That(lampGo, Is.Not.Null, $"Expected Mod_Coop_Lamp_{i} in Hub_Bunker.");
                Renderer lampRenderer = lampGo.GetComponentInChildren<Renderer>();
                Assert.That(lampRenderer, Is.Not.Null);
                Bounds lb = lampRenderer.bounds;
                Vector3 lampTopVp = cam.WorldToViewportPoint(new Vector3(lb.center.x, lb.max.y, lb.center.z));
                Vector3 lampBottomVp = cam.WorldToViewportPoint(new Vector3(lb.center.x, lb.min.y, lb.center.z));
                lampTopUiYs[i] = (1f - lampTopVp.y) * rootRect.height;
                lampBottomUiYs[i] = (1f - lampBottomVp.y) * rootRect.height;
                Assert.That(lampBottomUiYs[i], Is.LessThanOrEqualTo(botDock.worldBound.yMin - 4f),
                    $"CO-OP lamp #{i} 3D lower rim clips behind .coop-bottom-dock (lampBottomUiY={lampBottomUiYs[i]:F1} > botDock.yMin-4={botDock.worldBound.yMin - 4f:F1}).");
            }

            // Occupied slot 0 shows translucent player name chip strictly between top dock & 3D lamp top rim; unoccupied slots 1..3 remain hidden!
            VisualElement chip0 = ui.Root.Q<VisualElement>("coop-lamp-chip-0");
            Label name0 = ui.Root.Q<Label>("coop-lamp-name-0");
            Assert.That(chip0, Is.Not.Null);
            Assert.That(chip0.ClassListContains("hidden"), Is.False, "Occupied slot 0 name chip must be visible.");
            Assert.That(name0.text, Does.Contain("PASS3COMMANDER"));
            Assert.That(chip0.worldBound.yMin, Is.GreaterThanOrEqualTo(topDock.worldBound.yMax + 2f),
                $"Solo CO-OP name chip clips top dock ({chip0.worldBound.yMin:F1} < {topDock.worldBound.yMax + 2f:F1}).");
            Assert.That(chip0.worldBound.yMax, Is.LessThanOrEqualTo(lampTopUiYs[0] - 2f),
                $"Solo CO-OP name chip overlaps 3D lamp #0 ({chip0.worldBound.yMax:F1} > {lampTopUiYs[0] - 2f:F1}).");
            Assert.That(chip0.worldBound.yMax, Is.LessThanOrEqualTo(botDock.worldBound.yMin - 2f),
                $"Solo CO-OP name chip clips bottom dock ({chip0.worldBound.yMax:F1} > {botDock.worldBound.yMin - 2f:F1}).");
            for (int i = 1; i < 4; i++)
            {
                VisualElement emptyChip = ui.Root.Q<VisualElement>($"coop-lamp-chip-{i}");
                Assert.That(emptyChip, Is.Not.Null);
                Assert.That(emptyChip.ClassListContains("hidden"), Is.True, $"Empty CO-OP slot #{i} chip must stay hidden.");
            }

            // 4-Player CO-OP Long Steam Name + 8 Active Steam Friend Lobbies Stress Test:
            // Must keep .coop-top-dock bounded (horizontal scroll), .coop-bottom-dock above #hub-bottom-bar,
            // 0 dock clipping, 0 chip-over-lamp overlap, and 0 horizontal chip-to-chip overlap!
            var eightFriendLobbies = new List<CoopFriendLobbyInfo>(8);
            for (int f = 0; f < 8; f++)
            {
                eightFriendLobbies.Add(new CoopFriendLobbyInfo(
                    (ulong)(9000 + f),
                    (ulong)(76561198000001000UL + (ulong)f),
                    $"STEAM_FREUND_0{f + 1}",
                    "sector_01_lindenstrasse",
                    RaidTimeOfDayPreset.LateAutumnDay,
                    currentPlayers: (f % 3) + 1,
                    maxPlayers: 4,
                    inRaid: f == 7));
            }
            ui.SetCoopSteamPresentationState(
                CoopTransportMode.SteamP2pLobby,
                steamAvailable: true,
                relayReady: true,
                detailText: "Steam-Server bereit (AppID 480)",
                activeInviteToken: string.Empty,
                isConnectingOrPending: false,
                friendLobbies: eightFriendLobbies);

            var fourPlayerLobby = new CoopLobbyState();
            fourPlayerLobby.StartHosting(
                1UL,
                new CoopJoinRequest("COMMANDER_LINDENSTRASSE_01", 5, 420, 4, "Karabiner", false),
                "sector_01_lindenstrasse",
                RaidTimeOfDayPreset.LateAutumnDay);
            fourPlayerLobby.TryAddClient(2UL, new CoopJoinRequest("VIKTOR_QUARANTAENE_MEDIC_02", 4, 310, 3, "Schrotflinte", false));
            fourPlayerLobby.TryAddClient(3UL, new CoopJoinRequest("SCHROTTPLATZ_MECHANIKER_03", 3, 210, 2, "MP5 9mm", true));
            fourPlayerLobby.TryAddClient(4UL, new CoopJoinRequest("ALTSTADT_AUFKLAERER_NORD_04", 6, 600, 6, "Pistole 9mm", false));
            ui.SetCoopLobbyState(fourPlayerLobby);

            // Temporarily pause HubBunkerSceneController.LateUpdate so it doesn't overwrite our 4-player mock lobby with solo state
            sceneCtrl.enabled = false;
            try
            {
                yield return null;
                ui.ApplyProjectedCoopLampLabels(lampVps, fourPlayerLobby, localInfected: false);
                yield return null;
                ui.ApplyProjectedCoopLampLabels(lampVps, fourPlayerLobby, localInfected: false);
                yield return null;

                Assert.That(botDock.worldBound.yMax, Is.LessThanOrEqualTo(bottomBar.worldBound.yMin + 1f),
                    $"With 8 active friend lobbies, .coop-bottom-dock overflows into #hub-bottom-bar ({botDock.worldBound.yMax:F1} > {bottomBar.worldBound.yMin:F1}).");

                Rect[] chipBounds = new Rect[4];
                for (int i = 0; i < 4; i++)
                {
                    VisualElement ch = ui.Root.Q<VisualElement>($"coop-lamp-chip-{i}");
                    Assert.That(ch.ClassListContains("hidden"), Is.False, $"4-player CO-OP chip #{i} must be visible.");
                    chipBounds[i] = ch.worldBound;
                    Assert.That(chipBounds[i].yMin, Is.GreaterThanOrEqualTo(topDock.worldBound.yMax + 2f),
                        $"4-player chip #{i} clips top dock with 8 friend lobbies ({chipBounds[i].yMin:F1} < {topDock.worldBound.yMax + 2f:F1}).");
                    Assert.That(chipBounds[i].yMax, Is.LessThanOrEqualTo(lampTopUiYs[i] - 2f),
                        $"4-player chip #{i} is pushed down onto 3D lamp #{i} ({chipBounds[i].yMax:F1} > {lampTopUiYs[i] - 2f:F1}).");
                    Assert.That(chipBounds[i].yMax, Is.LessThanOrEqualTo(botDock.worldBound.yMin - 2f),
                        $"4-player chip #{i} clips bottom dock ({chipBounds[i].yMax:F1} > {botDock.worldBound.yMin - 2f:F1}).");
                    Assert.That(lampBottomUiYs[i], Is.LessThanOrEqualTo(botDock.worldBound.yMin - 4f),
                        $"With 8 friend lobbies, CO-OP lamp #{i} lower rim clips bottom dock ({lampBottomUiYs[i]:F1} > {botDock.worldBound.yMin - 4f:F1}).");
                }

                // Sort by xMin in case lamp screen order is left-to-right or right-to-left and ensure zero horizontal overlap!
                Array.Sort(chipBounds, (a, b) => a.xMin.CompareTo(b.xMin));
                for (int i = 0; i < 3; i++)
                {
                    Assert.That(chipBounds[i].xMax, Is.LessThanOrEqualTo(chipBounds[i + 1].xMin + 1f),
                        $"4-player long-name CO-OP chips #{i} and #{i + 1} overlap horizontally ({chipBounds[i].xMax:F1} > {chipBounds[i + 1].xMin:F1}).");
                }
            }
            finally
            {
                sceneCtrl.enabled = true;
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
