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
    /// Captures comprehensive UI overhaul screenshots into Docs/Art/UiOverhaul/
    /// covering Main Menu, all 8 Hub tabs (incl. Garage Lv0/Lv3, Loadout empty/equipped,
    /// Crew supplied/undersupplied, Co-op 3-4 players), Raid HUD (day, night, ADS+low-HP+infected, F1 help),
    /// Field Inventory, Raid Summary, OptionsModal, Loading Screen, and 4K layout simulation.
    /// Marked [Explicit] so it runs on demand via --include-explicit.
    /// </summary>
    [TestFixture]
    [Explicit]
    public sealed class UiOverhaulScreenshotCaptureTests
    {
        private const string OutDir = "Docs/Art/UiOverhaul";
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_UiOverhaul_Cap_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
            Directory.CreateDirectory(OutDir);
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
        public IEnumerator Capture_01_HubAndMainMenu_AllTabsAndStates()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Project/Scenes/Hub_Bunker.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
            yield return WaitFrames(3);

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("Viktor");
            PlayerProfileState p = app.Session.Profile;
            p.AddCredits(4800);
            p.AddXp(1250);
            p.AddToStash("loot_scrap_metal", 40);
            p.AddToStash("loot_electronics", 20);
            p.AddToStash("loot_med_supplies", 18);
            p.AddToStash("loot_vehicle_parts", 16);
            p.AddToStash("loot_canned_food", 14);
            p.AddToStash("loot_water_bottle", 14);
            p.AddToStash("ammo_9mm", 60);
            p.AddToStash("ammo_556", 60);
            p.AddToStash("mod_suppressor", 1);
            p.AddToStash("mod_red_dot", 1);
            p.AddToStash("mod_extended_mag", 1);
            p.AddToStash("mod_tactical_light", 1);
            p.AddToStash("gun_carbine_556", 1, WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine | WeaponAttachmentFlags.TacticalLight);
            p.AddToStash("gun_shotgun_12g", 1);
            p.AddToStash("melee_fire_axe", 1);
            p.SetSelectedFirearmWeapon("gun_carbine_556", "ammo_556");
            p.SetEquippedFirearmAttachments(WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.ExtendedMagazine | WeaponAttachmentFlags.TacticalLight);
            p.AddTraderVolume("trader_medic", 240);
            p.AddTraderVolume("trader_tech", 310);
            p.AddTraderVolume("trader_quartermaster", 180);

            sceneCtrl.PushStateToUi();
            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return WaitFrames(3);

            // 01: Main Menu
            yield return Capture("01_main_menu.png");

            // Enter Hub
            Click(ui.Root.Q<Button>("enter-hub-button"));
            yield return WaitFrames(4);

            // 02: EINSATZ
            Click(ui.Root.Q<Button>("tab-deploy"));
            yield return WaitFrames(4);
            yield return Capture("02_hub_deploy.png");

            // 03: AUSRÜSTUNG (equipped with Carbine + Mods)
            Click(ui.Root.Q<Button>("tab-loadout"));
            yield return WaitFrames(4);
            yield return Capture("03_hub_loadout_equipped.png");

            // 04: AUSRÜSTUNG (empty slots)
            Click(ui.Root.Q<Button>("loadout-melee-unequip-button"));
            yield return WaitFrames(2);
            Click(ui.Root.Q<Button>("loadout-firearm-unequip-button"));
            yield return WaitFrames(3);
            yield return Capture("04_hub_loadout_empty.png");

            // 05: BUNKER (Garage Lv0 focus)
            Click(ui.Root.Q<Button>("tab-bunker"));
            yield return WaitFrames(3);
            Click(ui.Root.Q<Button>("bunker-focus-garage-btn"));
            yield return WaitFrames(25);
            yield return Capture("05_hub_bunker_garage_lv0.png");

            // 06: BUNKER (Workbench Lv2, Medbay Lv2, Garage Lv3 + SUV unlocked)
            p.SetBunkerStationLevel(BunkerStationType.Workbench, 2);
            p.SetBunkerStationLevel(BunkerStationType.Medbay, 2);
            p.SetBunkerStationLevel(BunkerStationType.Garage, 3);
            p.SetVehicleUnlocked(true);
            sceneCtrl.PushStateToUi();
            sceneCtrl.SyncLiveStage(snapAnimations: true);
            yield return WaitFrames(15);
            yield return Capture("06_hub_bunker_garage_lv3.png");

            // 07: CREW (supplied, 4 hired -> shows new portraits + balance card!)
            p.AddCrewRole("crew_medic");
            p.AddCrewRole("crew_weapons");
            p.AddCrewRole("crew_armor");
            p.AddCrewRole("crew_cook");
            p.SetCrewUndersupplied(false);
            Click(ui.Root.Q<Button>("tab-crew"));
            sceneCtrl.PushStateToUi();
            yield return WaitFrames(5);
            yield return Capture("07_hub_crew_supplied.png");

            // 08: CREW (undersupplied warning)
            p.SetCrewUndersupplied(true);
            sceneCtrl.PushStateToUi();
            yield return WaitFrames(3);
            yield return Capture("08_hub_crew_undersupplied.png");
            p.SetCrewUndersupplied(false);

            // 09: HÄNDLER
            Click(ui.Root.Q<Button>("tab-traders"));
            sceneCtrl.PushStateToUi();
            yield return WaitFrames(5);
            yield return Capture("09_hub_traders.png");

            // 10: CRAFTING
            Click(ui.Root.Q<Button>("tab-crafting"));
            yield return WaitFrames(5);
            yield return Capture("10_hub_crafting.png");

            // 11: CHARAKTER
            app.TryAllocateSkill("skill_silent_step");
            app.TryAllocateSkill("skill_crowbar_impact");
            Click(ui.Root.Q<Button>("tab-character"));
            sceneCtrl.PushStateToUi();
            yield return WaitFrames(5);
            yield return Capture("11_hub_character.png");

            // 12: CO-OP (4-player squad simulation)
            var lobby = new CoopLobbyState();
            lobby.StartHosting(0UL, new CoopJoinRequest("Viktor", 3, 4800, 4, "Feueraxt · Karabiner", false), "sector_01_lindenstrasse", RaidTimeOfDayPreset.LateAutumnDay);
            lobby.TryAddClient(1UL, new CoopJoinRequest("Philipp", 2, 1250, 2, "Brechstange · 9mm Pistole", false));
            lobby.TryAddClient(2UL, new CoopJoinRequest("Jonas", 2, 920, 1, "Messer · MP 9mm", false));
            lobby.TryAddClient(3UL, new CoopJoinRequest("Lukas", 1, 450, 0, "Brechstange · Schrotflinte", true));
            lobby.TrySetReady(0UL, true);
            lobby.TrySetReady(1UL, true);
            lobby.TrySetReady(2UL, false);
            ui.SetCoopLobbyState(lobby);
            Click(ui.Root.Q<Button>("tab-coop"));
            yield return WaitFrames(5);
            yield return Capture("12_hub_coop_4players.png");

            // 13: OPTIONS MODAL (Gameplay tab with new toggles)
            OptionsModalController optCtrl = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();
            if (optCtrl != null)
            {
                optCtrl.OpenOptions(app.GameSettings, openedFromRaid: false);
                yield return WaitFrames(2);
                Click(optCtrl.Root.Q<Button>("options-tab-gameplay"));
                yield return WaitFrames(3);
                yield return Capture("20_options_modal_gameplay.png");
                optCtrl.Close(notify: false);
                yield return WaitFrames(2);
            }

            // 14: 4K layout simulation check on Hub (3840x2160 ref scaling)
            Click(ui.Root.Q<Button>("tab-deploy"));
            yield return WaitFrames(2);
            PanelRenderer pr = ui.GetComponent<PanelRenderer>();
            if (pr != null && pr.panelSettings != null)
            {
                Vector2Int origRef = pr.panelSettings.referenceResolution;
                pr.panelSettings.referenceResolution = new Vector2Int(3840, 2160);
                yield return WaitFrames(4);
                yield return Capture("22_hub_4k_scaler_check.png");
                pr.panelSettings.referenceResolution = origRef;
            }
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator Capture_02_RaidHud_Inventory_Summary_And_Loading()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
            yield return WaitFrames(4);

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidHudController hud = UnityEngine.Object.FindAnyObjectByType<RaidHudController>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            HubOverlayController summary = UnityEngine.Object.FindAnyObjectByType<HubOverlayController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);

            // 13: Day HUD + Compass + Status Cluster
            hud.SetSectorContext("SEKTOR 01", "Lindenstraße", false);
            hud.SetHudPreferences(showControlsHint: false, showCompassStrip: true);
            hud.SetCompassHeading(42f, 18f, 130f);
            yield return WaitFrames(3);
            yield return Capture("13_raid_hud_day.png");

            // 16: F1 Controls Help Expanded
            hud.SetHudPreferences(showControlsHint: true, showCompassStrip: true);
            yield return WaitFrames(2);
            yield return Capture("16_raid_hud_help_f1.png");
            hud.SetHudPreferences(showControlsHint: false, showCompassStrip: true);

            // 14: Night + Flashlight
            SuburbAtmosphereController atmo = UnityEngine.Object.FindAnyObjectByType<SuburbAtmosphereController>();
            if (coord.Atmosphere != null)
            {
                coord.Atmosphere.ResetForRaid(RaidTimeOfDayPreset.QuarantineNight);
                coord.Atmosphere.SetFlashlight(true);
            }
            if (atmo != null)
            {
                atmo.ApplyPresetImmediate(RaidTimeOfDayPreset.QuarantineNight);
            }
            hud.SetSectorContext("SEKTOR 01", "Lindenstraße", true);
            yield return WaitFrames(4);
            yield return Capture("14_raid_hud_night_flashlight.png");

            // 15: ADS + Low-HP + Infection + Bleeding
            if (combat != null)
            {
                combat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm);
                combat.SetAimDownSightsInput(true);
            }
            coord.CombatBridge?.CombatState?.ApplyDamage(68, applyArmorMitigation: false);
            coord.Infection?.ForceInfect();
            coord.Survival?.SetVitalsForTesting(76f, 62f, 1);
            yield return WaitFrames(15);
            yield return Capture("15_raid_hud_ads_lowhp_infected.png");
            if (combat != null) combat.SetAimDownSightsInput(null);

            // 17: Field Inventory
            coord.RequestAddRaidLoot("ammo_9mm", 24, preferSecureContainer: false);
            coord.RequestAddRaidLoot("med_bandage", 3, preferSecureContainer: false);
            coord.RequestAddRaidLoot("loot_canned_food", 2, preferSecureContainer: false);
            coord.RequestAddRaidLoot("loot_water_bottle", 2, preferSecureContainer: false);
            coord.SetInventoryOverlayOpen(true);
            yield return WaitFrames(3);
            yield return Capture("17_raid_inventory.png");
            coord.SetInventoryOverlayOpen(false);
            yield return WaitFrames(2);

            // 18: Raid Summary (Extracted)
            coord.Session.CompleteExtraction(false, 94.5, 4);
            if (summary != null)
            {
                summary.SetRaidContext("SEKTOR 01", "Lindenstraße", true);
                summary.ApplySessionState(coord.Session);
            }
            yield return WaitFrames(3);
            yield return Capture("18_raid_summary_extracted.png");

            // 21: Loading Screen
            SceneLoadingOverlayController loader = SceneLoadingOverlayController.EnsureInstance();
            SectorDefinition sec2 = SectorCatalogConfig.Default().FindById("sector_02_altstadt");
            loader.Show(SceneLoadingContext.CreateForSectorDeploy(sec2, RaidTimeOfDayPreset.LateAutumnDay, isCoop: false));
            yield return WaitFrames(4);
            yield return Capture("21_loading_screen.png");
            loader.Hide();
#else
            yield return null;
#endif
        }

        private static void Click(Button btn)
        {
            if (btn == null) return;
            using var ev = NavigationSubmitEvent.GetPooled();
            ev.target = btn;
            btn.SendEvent(ev);
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private static IEnumerator Capture(string fileName)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) yield break;
            try
            {
                byte[] png = tex.EncodeToPNG();
                string fullPath = Path.Combine(OutDir, fileName);
                File.WriteAllBytes(fullPath, png);
            }
            finally
            {
                UnityEngine.Object.Destroy(tex);
            }
        }
    }
}
