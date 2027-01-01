using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// End-to-end PlayMode / UITK / URP regression suite for GitHub Issues #1..#14 (Pass 8).
    /// </summary>
    [TestFixture]
    public sealed class Pass8IssuesRegressionPlayModeTests
    {
        private const string HubScenePath = "Assets/_Project/Scenes/Hub_Bunker.unity";
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_pass8_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
            ZseGameApp.DestroySingletonForTests();
            if (!string.IsNullOrEmpty(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try { Directory.Delete(_tempSaveRoot, recursive: true); } catch { }
            }
        }

        [UnityTest]
        public IEnumerator HubBunker_Issues1_8_9_11_12_13_FullUiAndLoadoutRegression()
        {
            yield return LoadSceneAsync(HubScenePath, "Hub_Bunker");

            ZseGameApp app = ZseGameApp.Instance;
            Assert.That(app, Is.Not.Null, "Missing ZseGameApp in Hub_Bunker.");
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            HubBunkerUiController hubUi = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(hubUi, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("Pass8Tester");

            // Give extra ammo + consumables + firearm mods so we can verify #1 and #8 thoroughly
            app.Session.Profile.TryAddToStashAtomic("ammo_9mm", 120);
            app.Session.Profile.TryAddToStashAtomic("loot_med_kit", 2);
            app.Session.Profile.TryAddToStashAtomic("loot_canned_food", 2);
            app.Session.Profile.TryAddToStashAtomic("loot_water_bottle", 2);
            app.Session.Profile.TryAddToStashAtomic("mod_suppressor", 1);
            sceneCtrl.PushStateToUi();
            yield return null;

            ClickButton(hubUi.Root.Q<Button>("enter-hub-button"));
            yield return null;

            // Issue #9: PROTAGONIST · 5-LAYER-AUSRÜSTUNG pill must be completely removed
            Assert.That(hubUi.Root.Q(className: "stage-top-pill"), Is.Null,
                "Redundant .stage-top-pill ('PROTAGONIST · 5-LAYER-AUSRÜSTUNG') must be removed (Issue #9).");

            // Issue #13: Redundant deploy buttons removed & Co-op button disabled in Solo mode
            Assert.That(hubUi.Root.Q<Button>("footer-quick-deploy-button"), Is.Null,
                "Redundant #footer-quick-deploy-button must be removed from bottom bar (Issue #13).");
            Assert.That(hubUi.Root.Q<Button>("loadout-start-raid-button"), Is.Null,
                "Redundant #loadout-start-raid-button must be removed from Ausrüstung tab (Issue #13).");
            ClickButton(hubUi.Root.Q<Button>("tab-coop"));
            yield return null;
            Button coopDeployBtn = hubUi.Root.Q<Button>("coop-deploy-button");
            Assert.That(coopDeployBtn, Is.Not.Null);
            Assert.That(coopDeployBtn.enabledSelf, Is.False,
                "Co-op deploy button must be disabled in Solo mode (Issue #13).");
            Assert.That(coopDeployBtn.text, Does.Contain("LOBBY"),
                "Co-op deploy button in Solo mode should clearly indicate a lobby is required (Issue #13).");

            // #178: Crafting has only WERKBANK and MEDBAY tabs (ALLE removed), plus search & sub-filters.
            ClickButton(hubUi.Root.Q<Button>("tab-crafting"));
            yield return null;
            Assert.That(hubUi.Root.Q<Button>("crafting-filter-all"), Is.Null, "#crafting-filter-all must be removed (#178).");
            Button filterWb = hubUi.Root.Q<Button>("crafting-filter-workbench");
            Button filterMed = hubUi.Root.Q<Button>("crafting-filter-medbay");
            Assert.That(filterWb, Is.Not.Null, "Missing #crafting-filter-workbench (Issue #11 / #178).");
            Assert.That(filterMed, Is.Not.Null, "Missing #crafting-filter-medbay (Issue #11 / #178).");
            Assert.That(hubUi.Root.Q<TextField>("crafting-search-input"), Is.Not.Null, "Missing #crafting-search-input (#178).");

            ClickButton(filterWb);
            yield return null;
            int wbCardsAll = hubUi.Root.Query(className: "craft-card-workbench").ToList().Count;
            Assert.That(wbCardsAll, Is.GreaterThan(0), "Crafting must tag Workbench cards with .craft-card-workbench (Issue #11).");
            Assert.That(hubUi.Root.Query(className: "craft-card-medbay").ToList().Count, Is.EqualTo(0),
                "Workbench filter must hide Medbay recipes (Issue #11).");

            ClickButton(filterMed);
            yield return null;
            int medCardsAll = hubUi.Root.Query(className: "craft-card-medbay").ToList().Count;
            Assert.That(medCardsAll, Is.GreaterThan(0), "Crafting must tag Medbay cards with .craft-card-medbay (Issue #11).");
            Assert.That(hubUi.Root.Query(className: "craft-card-workbench").ToList().Count, Is.EqualTo(0),
                "Medbay filter must hide Workbench recipes (Issue #11).");

            ClickButton(filterWb);
            yield return null;
            Assert.That(hubUi.Root.Query(className: "craft-card-medbay").ToList().Count, Is.EqualTo(0),
                "Workbench filter must hide Medbay recipes (Issue #11).");
            Assert.That(hubUi.Root.Query(className: "craft-card-workbench").ToList().Count, Is.EqualTo(wbCardsAll));

            // Issue #12 / Progression v2: Character tab FÄHIGKEITEN with 4 discipline tabs + firearms weapon filter
            ClickButton(hubUi.Root.Q<Button>("tab-character"));
            yield return null;
            Assert.That(hubUi.Root.Q<Button>("skill-tab-firearms"), Is.Not.Null, "Missing #skill-tab-firearms (Progression v2).");
            Assert.That(hubUi.Root.Q<Button>("skill-tab-melee"), Is.Not.Null, "Missing #skill-tab-melee (Progression v2).");
            Assert.That(hubUi.Root.Q<Button>("skill-tab-stealth"), Is.Not.Null, "Missing #skill-tab-stealth (Progression v2).");
            Assert.That(hubUi.Root.Q<Button>("skill-tab-logistics"), Is.Not.Null, "Missing #skill-tab-logistics (Progression v2).");
            ClickButton(hubUi.Root.Q<Button>("skill-tab-melee"));
            yield return null;
            Assert.That(hubUi.Root.Q<Button>("skill-tab-melee").ClassListContains("filter-pill-active"), Is.True);

            // Issue #8: Pack unlimited ammo (>48), medkit, food, water into Backpack & Secure Container in Hub Loadout
            ClickButton(hubUi.Root.Q<Button>("tab-loadout"));
            yield return null;
            Assert.That(hubUi.Root.Q("hub-loadout-weight-pill"), Is.Not.Null, "Missing live #hub-loadout-weight-pill (Issue #8).");
            Assert.That(app.TryPackItemToHubLoadout("ammo_9mm", 80, toSecureContainer: false), Is.True, "Must allow packing > 48 ammo into Loadout Backpack (Issue #8).");
            Assert.That(app.TryPackItemToHubLoadout("loot_med_kit", 1, toSecureContainer: true), Is.True, "Must allow packing Medkit into Secure Container (Issue #8).");
            Assert.That(app.TryPackItemToHubLoadout("loot_canned_food", 1, toSecureContainer: false), Is.True, "Must allow packing Food into Loadout Backpack (Issue #8).");
            Assert.That(app.TryPackItemToHubLoadout("loot_water_bottle", 1, toSecureContainer: false), Is.True, "Must allow packing Water into Loadout Backpack (Issue #8).");
            sceneCtrl.PushStateToUi();
            yield return null;

            Assert.That(app.Session.Profile.LoadoutBackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(80));
            Assert.That(app.Session.Profile.LoadoutBackpackGrid.GetCount("loot_canned_food"), Is.EqualTo(1));
            Assert.That(app.Session.Profile.LoadoutBackpackGrid.GetCount("loot_water_bottle"), Is.EqualTo(1));
            Assert.That(app.Session.Profile.LoadoutSecureGrid.GetCount("loot_med_kit"), Is.EqualTo(1));

            // Issue #1: Mount Suppressor on equipped 9mm pistol, sell ALL owned 9mm pistols at Trader -> slot clears, modding hides, Suppressor returns to Stash
            Assert.That(app.TryAttachMod("mod_suppressor").Succeeded, Is.True);
            Assert.That(app.Session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(0));
            int ownedPistols = app.Session.Profile.Stash.GetCount("gun_pistol_9mm");
            Assert.That(ownedPistols, Is.GreaterThanOrEqualTo(1));
            TradeTransactionResult sellRes = app.TrySellToTrader("trader_quartermaster", "gun_pistol_9mm", ownedPistols);
            Assert.That(sellRes.Succeeded, Is.True);
            sceneCtrl.PushStateToUi();
            yield return null;

            Assert.That(app.Session.Profile.SelectedFirearmWeaponId, Is.EqualTo(string.Empty),
                "Selling equipped firearm must clear SelectedFirearmWeaponId (Issue #1).");
            Assert.That(app.Session.Profile.Stash.GetCount("mod_suppressor"), Is.EqualTo(1),
                "Mounted Suppressor must safely return to Stash when its weapon is sold (Issue #1).");
            Assert.That(hubUi.Root.Q("loadout-modding-panel"), Is.Null,
                "Legacy #loadout-modding-panel must be moved to dedicated MODDING tab.");
            Button slot2ModBtn = hubUi.Root.Q<Button>("loadout-slot2-mod-btn");
            Assert.That(slot2ModBtn, Is.Not.Null);
            Assert.That(slot2ModBtn.ClassListContains("hidden"), Is.True,
                "Slot 2 MODDEN → button must hide when no firearm is equipped (Issue #1).");
            Assert.That(hubUi.Root.Q("slot-firearm-value"), Is.Null,
                "Legacy paperdoll #slot-firearm-value must be removed (#251).");
            Label slot2StatusPill = hubUi.Root.Q<Label>("loadout-firearm-status-pill");
            Assert.That(slot2StatusPill != null && slot2StatusPill.text == "LEER", Is.True,
                "Slot 2 status pill must show 'LEER' after selling the only firearm (Issue #1).");
            Label slot2Title = hubUi.Root.Q<Label>("loadout-firearm-title");
            Assert.That(slot2Title != null && slot2Title.text.Contains("LEER"), Is.True,
                "Slot 2 title must show 'WAFFEN-SLOT 2 LEER' after selling the only firearm (Issue #1).");

            ClickButton(hubUi.Root.Q<Button>("tab-modding"));
            yield return null;
            Assert.That(hubUi.Root.Q("modding-empty-state").ClassListContains("hidden"), Is.False,
                "MODDING tab must show empty state after selling all firearms (Issue #1).");

            // Deploy into Raid via EINSATZ tab -> verify packed #8 items arrive 1:1 in CurrentRaid!
            ClickButton(hubUi.Root.Q<Button>("tab-deploy"));
            yield return null;
            ClickButton(hubUi.Root.Q<Button>("deploy-start-raid-button"));
            float deadline = Time.realtimeSinceStartup + 12f;
            while (SceneManager.GetActiveScene().name != "Map01_Lindenstrasse" && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            yield return null;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Map01_Lindenstrasse"));
            Assert.That(app.Session.CurrentRaid, Is.Not.Null);
            Assert.That(app.Session.CurrentRaid.FirearmWeaponId, Is.EqualTo(string.Empty),
                "Deploying without a firearm must NOT ghost-spawn the sold 9mm pistol (Issue #1).");
            Assert.That(app.Session.CurrentRaid.BackpackGrid.GetCount("ammo_9mm"), Is.EqualTo(80),
                "Packed 80x 9mm ammo must carry over into Raid Backpack (Issue #8).");
            Assert.That(app.Session.CurrentRaid.BackpackGrid.GetCount("loot_canned_food"), Is.EqualTo(1));
            Assert.That(app.Session.CurrentRaid.BackpackGrid.GetCount("loot_water_bottle"), Is.EqualTo(1));
            Assert.That(app.Session.CurrentRaid.SecureGrid.GetCount("loot_med_kit"), Is.EqualTo(1),
                "Packed Medkit must carry over into Raid Secure Container (Issue #8).");
        }

        [UnityTest]
        public IEnumerator RaidMap01_Issues2_3_4_5_6_RenderingLayersFlashlightAndFireAxeGripRegression()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");
            yield return null;
            yield return null;

            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            SuburbAtmosphereController atmo = UnityEngine.Object.FindAnyObjectByType<SuburbAtmosphereController>();
            Assert.That(combat, Is.Not.Null);
            Assert.That(atmo, Is.Not.Null);
            Assert.That(atmo.PlayerFlashlight, Is.Not.Null);

            // Issues #2, #3, #4: Flashlight Rendering Layer excludes FP Viewmodels (Bit 2) and casts high-res soft shadows
            UniversalAdditionalLightData flashUrp = atmo.PlayerFlashlight.GetUniversalAdditionalLightData();
            Assert.That(flashUrp, Is.Not.Null);
            uint flashMask = flashUrp.renderingLayers;
            Assert.That(flashMask, Is.EqualTo(ZseRenderingLayers.FlashlightLightMask),
                $"PlayerFlashlight renderingLayers must equal Environment|Character ({ZseRenderingLayers.FlashlightLightMask}), got {flashMask} (Issues #2/#3).");
            Assert.That((flashMask & ZseRenderingLayers.FirstPersonViewmodelMask), Is.EqualTo(0u),
                "PlayerFlashlight must NEVER illuminate FirstPersonViewmodelMask (Issues #2/#3).");
            Assert.That(atmo.PlayerFlashlight.shadows, Is.EqualTo(LightShadows.Soft));
            Assert.That(flashUrp.additionalLightsShadowResolutionTier, Is.EqualTo(UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh),
                "PlayerFlashlight must use URP High (1024px) additional-light shadow tier without Built-In shadowResolution warnings (Issue #4).");
            Assert.That(flashUrp.softShadowQuality, Is.EqualTo(SoftShadowQuality.High),
                "PlayerFlashlight must use SoftShadowQuality.High for crisp shadows (Issue #4).");

            // Equip 5.56 Carbine + Suppressor + Optic + TacticalLight and verify ALL FP weapon + mod + arm renderers use FirstPersonViewmodelMask
            WeaponAttachmentFlags allMods = WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.TacticalLight | WeaponAttachmentFlags.ExtendedMagazine;
            combat.EquipWeaponsAndAttachments("melee_fire_axe", "gun_carbine_556", allMods, 60, switchToFirearm: true);
            yield return null;
            yield return null;

            Assert.That(combat.ActiveFirearmViewModel, Is.Not.Null);
            foreach (Renderer r in combat.ActiveFirearmViewModel.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(r.renderingLayerMask, Is.EqualTo(ZseRenderingLayers.FirstPersonViewmodelMask),
                    $"FP Firearm/Mod renderer '{r.name}' must use FirstPersonViewmodelMask to avoid flashlight glare (Issues #2/#3).");
            }
            Assert.That(combat.FpArmsController != null && combat.FpArmsController.ArmsInstance != null, Is.True);
            foreach (Renderer r in combat.FpArmsController.ArmsInstance.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(r.renderingLayerMask, Is.EqualTo(ZseRenderingLayers.FirstPersonViewmodelMask),
                    $"FP Arm renderer '{r.name}' must use FirstPersonViewmodelMask (Issues #2/#3).");
            }

            // Issue #5: All Zombie & Raider renderers use CharacterMask (Bit 1, NO Bit 0) so Decals (Bit 0) NEVER project onto them!
            ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Exclude);
            Assert.That(zombies.Length, Is.GreaterThan(0));
            for (int i = 0; i < zombies.Length; i++)
            {
                foreach (Renderer r in zombies[i].GetComponentsInChildren<Renderer>(true))
                {
                    Assert.That(r.renderingLayerMask, Is.EqualTo(ZseRenderingLayers.CharacterMask),
                        $"Zombie renderer '{r.name}' must use CharacterMask (excludes Decals — Issue #5).");
                }
            }
            RaiderEnemyController[] raiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Exclude);
            Assert.That(raiders.Length, Is.GreaterThan(0));
            for (int i = 0; i < raiders.Length; i++)
            {
                foreach (Renderer r in raiders[i].GetComponentsInChildren<Renderer>(true))
                {
                    if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                    Assert.That(r.renderingLayerMask, Is.EqualTo(ZseRenderingLayers.CharacterMask),
                        $"Raider renderer '{r.name}' must use CharacterMask (excludes Decals — Issue #5).");
                }
            }

            // Issue #6: Fire Axe dominant Right Hand sits ABOVE Left Support Hand (non-crossing natural grip!)
            combat.EquipWeaponsAndAttachments("melee_fire_axe", "gun_carbine_556", allMods, 60, switchToFirearm: false);
            yield return null;
            yield return null;

            Assert.That(combat.ActiveMeleeViewModel, Is.Not.Null);
            Transform gripR = FindDescendant(combat.ActiveMeleeViewModel.transform, "Anchor_Grip_R");
            Transform gripL = FindDescendant(combat.ActiveMeleeViewModel.transform, "Anchor_Grip_L");
            Assert.That(gripR, Is.Not.Null);
            Assert.That(gripL, Is.Not.Null);
            Assert.That(gripR.position.y, Is.GreaterThan(gripL.position.y + 0.12f),
                $"WP_FireAxe Anchor_Grip_R (y={gripR.position.y:F3}) must sit above Anchor_Grip_L (y={gripL.position.y:F3}) so left arm never crosses over right arm (Issue #6).");
            float rErr = Vector3.Distance(combat.FpArmsController.RightPalmWorldPosition, gripR.position);
            float lErr = Vector3.Distance(combat.FpArmsController.LeftPalmWorldPosition, gripL.position);
            Assert.That(rErr, Is.LessThan(0.035f), $"FireAxe right palm drift {rErr:F4}m.");
            Assert.That(lErr, Is.LessThan(0.035f), $"FireAxe left palm drift {lErr:F4}m.");
        }

        [UnityTest]
        [Explicit("Captures Pass 8 visual verification screenshots into scratch/verify_shots.")]
        public IEnumerator Capture_Pass8_VisualVerification_HubAndRaid()
        {
#if UNITY_EDITOR
            const string outDir = @"C:\Users\phili\.gemini\antigravity\brain\29f6a5df-af86-4657-a66f-e3da966186f1\scratch\verify_shots";
            Directory.CreateDirectory(outDir);

            // A) Hub UI screenshots (#1, #8, #9, #10, #11, #12, #13, #14)
            yield return LoadSceneAsync(HubScenePath, "Hub_Bunker");
            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            HubBunkerUiController hubUi = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("Pass8Visual");
            app.Session.Profile.TryAddToStashAtomic("ammo_9mm", 96);
            app.Session.Profile.TryAddToStashAtomic("loot_med_kit", 2);
            app.Session.Profile.TryAddToStashAtomic("loot_canned_food", 2);
            app.Session.Profile.TryAddToStashAtomic("loot_water_bottle", 2);
            app.TryPackItemToHubLoadout("ammo_9mm", 60, toSecureContainer: false);
            app.TryPackItemToHubLoadout("loot_canned_food", 1, toSecureContainer: false);
            app.TryPackItemToHubLoadout("loot_med_kit", 1, toSecureContainer: true);
            sceneCtrl.PushStateToUi();
            yield return null;

            ClickButton(hubUi.Root.Q<Button>("enter-hub-button"));
            yield return WaitFrames(4);

            ClickButton(hubUi.Root.Q<Button>("tab-loadout"));
            yield return WaitFrames(8);
            yield return CaptureScreenPng(Path.Combine(outDir, "08_issue8_9_13_hub_loadout_ui.png"));

            ClickButton(hubUi.Root.Q<Button>("tab-bunker"));
            yield return WaitFrames(10);
            yield return CaptureScreenPng(Path.Combine(outDir, "10_issue10_hub_bunker_ui.png"));

            ClickButton(hubUi.Root.Q<Button>("tab-crafting"));
            yield return WaitFrames(8);
            yield return CaptureScreenPng(Path.Combine(outDir, "11_issue11_hub_crafting_ui.png"));

            ClickButton(hubUi.Root.Q<Button>("tab-character"));
            yield return WaitFrames(55);
            yield return CaptureScreenPng(Path.Combine(outDir, "12_issue12_hub_character_ui.png"));

            ClickButton(hubUi.Root.Q<Button>("tab-coop"));
            yield return WaitFrames(45);
            yield return CaptureScreenPng(Path.Combine(outDir, "13_issue13_hub_coop_ui.png"));

            ClickButton(hubUi.Root.Q<Button>("tab-crew"));
            yield return WaitFrames(55);
            yield return CaptureScreenPng(Path.Combine(outDir, "14_issue14_hub_crew_ui.png"));

            // B) Raid Night Weapon, Flashlight, Decals & FireAxe screenshots (#2, #3, #4, #5, #6)
            ZseGameApp.DestroySingletonForTests();
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");
            yield return WaitFrames(4);

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            SuburbAtmosphereController atmo = UnityEngine.Object.FindAnyObjectByType<SuburbAtmosphereController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(atmo, Is.Not.Null);

            // Force Night + Flashlight ON + 5.56 Carbine + Suppressor + Optic + TacticalLight
            atmo.ApplyPresetImmediate(RaidTimeOfDayPreset.QuarantineNight);
            if (atmo.State != null)
            {
                atmo.State.SetTimeOfDay(RaidTimeOfDayPreset.QuarantineNight);
                if (!atmo.State.IsFlashlightOn) atmo.State.ToggleFlashlight();
            }
            atmo.SetTacticalLightUpgrade(true);
            WeaponAttachmentFlags allMods = WeaponAttachmentFlags.Suppressor | WeaponAttachmentFlags.Optic | WeaponAttachmentFlags.TacticalLight | WeaponAttachmentFlags.ExtendedMagazine;
            combat.EquipWeaponsAndAttachments("melee_fire_axe", "gun_carbine_556", allMods, 90, switchToFirearm: true);
            combat.SetAimDownSightsInput(false);
            yield return WaitFrames(8);
            yield return CaptureScreenPng(Path.Combine(outDir, "02_issue2_night_suppressor_flashlight_hip.png"));

            // #3: Night ADS with Flashlight ON
            combat.SetAimDownSightsInput(true);
            float adsDeadline = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < adsDeadline && combat.AdsBlend01 < 0.95f)
            {
                yield return null;
            }
            yield return WaitFrames(6);
            yield return CaptureScreenPng(Path.Combine(outDir, "03_issue3_night_ads_flashlight.png"));
            combat.SetAimDownSightsInput(false);
            yield return WaitFrames(6);

            // #6: Fire Axe First-Person Grip (Daylight so hands & shaft are super clear!)
            atmo.ApplyPresetImmediate(RaidTimeOfDayPreset.LateAutumnDay);
            if (atmo.State != null) atmo.State.SetTimeOfDay(RaidTimeOfDayPreset.LateAutumnDay);
            combat.EquipWeaponsAndAttachments("melee_fire_axe", "gun_carbine_556", allMods, 90, switchToFirearm: false);
            yield return WaitFrames(8);
            yield return CaptureScreenPng(Path.Combine(outDir, "06_issue6_fireaxe_fp_grip.png"));

            // #4 & #5: Night Flashlight on dead zombie lying directly on top of a floor decal!
            atmo.ApplyPresetImmediate(RaidTimeOfDayPreset.QuarantineNight);
            if (atmo.State != null)
            {
                atmo.State.SetTimeOfDay(RaidTimeOfDayPreset.QuarantineNight);
                if (!atmo.State.IsFlashlightOn) atmo.State.ToggleFlashlight();
            }
            DecalProjector[] decals = UnityEngine.Object.FindObjectsByType<DecalProjector>(FindObjectsInactive.Exclude);
            ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Exclude);
            if (decals.Length > 0 && zombies.Length > 0)
            {
                DecalProjector targetDecal = decals[0];
                for (int i = 0; i < decals.Length; i++)
                {
                    if (decals[i].size.x >= 1.5f && decals[i].size.y >= 1.5f) { targetDecal = decals[i]; break; }
                }
                ZombieEnemyController z = zombies[0];
                if (z.NavAgent != null) z.NavAgent.enabled = false;
                Vector3 groundPos = targetDecal.transform.position;
                if (Physics.Raycast(groundPos + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 8f))
                {
                    groundPos = hit.point;
                }
                z.transform.position = groundPos;
                z.ApplyHostDamage(9999, groundPos + Vector3.up * 1.2f);
                // Position player looking down at the dead zombie + decal with Flashlight ON
                if (coord.PlayerController != null)
                {
                    CharacterController cc = coord.PlayerController.GetComponent<CharacterController>();
                    if (cc != null) cc.enabled = false;
                    coord.PlayerController.transform.position = groundPos + new Vector3(0f, 0.05f, -2.4f);
                    coord.PlayerController.transform.rotation = Quaternion.LookRotation((groundPos - coord.PlayerController.transform.position).normalized, Vector3.up);
                    if (cc != null) cc.enabled = true;
                }
                Camera mainCam = Camera.main;
                if (mainCam != null)
                {
                    Transform camT = coord.PlayerController != null ? coord.PlayerController.transform.Find("CameraTarget") : null;
                    if (camT != null) camT.LookAt(groundPos + Vector3.up * 0.25f);
                }
                yield return WaitFrames(30);
                yield return CaptureScreenPng(Path.Combine(outDir, "04_05_issue4_5_night_flashlight_shadow_and_decal_corpse.png"));
            }
#else
            yield return null;
#endif
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private static IEnumerator CaptureScreenPng(string fullPath)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex != null)
            {
                File.WriteAllBytes(fullPath, tex.EncodeToPNG());
                UnityEngine.Object.Destroy(tex);
            }
        }

        private static IEnumerator LoadSceneAsync(string scenePath, string fallbackName)
        {
#if UNITY_EDITOR
            AsyncOperation op = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!op.isDone) yield return null;
#else
            SceneManager.LoadScene(fallbackName, LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }

        private static void ClickButton(Button btn)
        {
            Assert.That(btn, Is.Not.Null, "Expected clickable Button in UI.");
            using (var evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = btn;
                btn.SendEvent(evt);
            }
        }

        private static Transform FindDescendant(Transform root, string targetName)
        {
            if (root == null) return null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(t.name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return t;
                }
            }
            return null;
        }
    }
}
