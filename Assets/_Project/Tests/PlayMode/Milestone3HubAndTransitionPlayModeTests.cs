using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using Unity.AI.Navigation;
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
    [TestFixture]
    public sealed class Milestone3HubAndTransitionPlayModeTests
    {
        private const string HubBunkerSceneName = "Hub_Bunker";
        private const string Map01SceneName = "Map01_Lindenstrasse";

        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "ZSE_Milestone3_Test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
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
                    // Ignore transient file lock in OS temp folder
                }
            }
        }

        [UnityTest]
        public IEnumerator HubBunkerScene_IsClean3DBunkerDiorama_WithNoRaidEntities_AndZeroDefaultMaterials()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(HubBunkerSceneName, LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(HubBunkerSceneName));

            // 1. Clean separation: ZERO raid entities, ZERO zombies, ZERO NavMeshSurface
            Assert.That(UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include).Length, Is.EqualTo(0),
                "Hub_Bunker must not contain any Zombies.");
            Assert.That(UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include).Length, Is.EqualTo(0),
                "Hub_Bunker must not contain any Raid LootContainers.");
            Assert.That(UnityEngine.Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Include).Length, Is.EqualTo(0),
                "Hub_Bunker must not contain any ExtractionZones.");
            Assert.That(UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include).Length, Is.EqualTo(0),
                "Hub_Bunker must not contain a Raid NavMeshSurface.");

            // 2. 3D Bunker Diorama + 5-Layer Survivor + Controllers present
            Assert.That(GameObject.Find("Env_HubBunker"), Is.Not.Null, "Env_HubBunker diorama missing.");
            GameObject survivorHero = GameObject.Find("HubSurvivorHero");
            Assert.That(survivorHero, Is.Not.Null, "HubSurvivorHero 5-layer survivor missing.");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>(), Is.Not.Null, "HubBunkerUiController missing.");
            Assert.That(UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>(), Is.Not.Null, "HubBunkerSceneController missing.");
            Assert.That(ZseGameApp.Instance, Is.Not.Null, "ZseGameApp singleton missing.");
            ZseGameApp.Instance.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);

            // 2b. Rigged Unity-Humanoid Survivor clean survival layers (no plate carrier/gaiter/holster) & bilateral backpack weapon anchors
            SurvivorAppearanceRig survivorRig = survivorHero.GetComponent<SurvivorAppearanceRig>();
            Assert.That(survivorRig, Is.Not.Null, "HubSurvivorHero must have SurvivorAppearanceRig.");
            Assert.That(survivorRig.HasValidHumanoidAvatar, Is.True, "HubSurvivorHero must have a valid Unity Humanoid Avatar.");
            Assert.That(survivorRig.HasActiveAnimator, Is.True, "HubSurvivorHero must have an active Animator controller.");
            Assert.That(survivorRig.SkinnedLayerCount, Is.EqualTo(5), "HubSurvivorHero must expose 5 clean L0..L4 survival skinned submeshes (without tactical armor rig).");
            Assert.That(survivorRig.HasArmorLayer, Is.False, "Pilot Viktor must not have L3_Armor_PlateCarrierRig.");
            Assert.That(survivorHero.transform.Find(SurvivorAppearanceRig.Layer3ArmorName), Is.Null, "L3_Armor_PlateCarrierRig must be removed from Pilot Viktor.");
            Assert.That(survivorRig.AnchorBackMelee, Is.Not.Null, "Anchor_Back_Crowbar must exist on Spine2 backpack side.");
            Assert.That(survivorRig.AnchorBackFirearm, Is.Not.Null, "Anchor_Back_Firearm must exist on opposite Spine2 backpack side.");
            Assert.That(survivorRig.AnchorHipPistol, Is.Null, "Anchor_Hip_Pistol must be removed (all firearms mount on backpack side).");
            Assert.That(survivorRig.HasCompressedUnderVestBlendShape, Is.True, "L2_Outer_FieldJacket must retain Compressed_UnderVest BlendShape for future modular armor.");

            survivorRig.SetLayerVisibility(showJacket: true, showArmor: false, showPack: true, showHeadgear: false);
            Assert.That(survivorRig.JacketUnderVestBlendShapeWeight, Is.EqualTo(0f).Within(0.1f), "Compressed_UnderVest must stay relaxed at 0 when no armor is equipped.");
            Assert.That(survivorRig.HairCompressedBlendShapeWeight, Is.EqualTo(0f).Within(0.1f), "Compressed_Hair should relax to 0 when beanie is hidden.");

            survivorRig.SetLayerVisibility(showJacket: true, showArmor: true, showPack: true, showHeadgear: true);
            Assert.That(survivorRig.JacketUnderVestBlendShapeWeight, Is.EqualTo(0f).Within(0.1f), "Compressed_UnderVest stays 0 without an active L3 armor mesh.");
            Assert.That(survivorRig.HairCompressedBlendShapeWeight, Is.EqualTo(100f).Within(0.1f), "Compressed_Hair should engage to 100 when beanie is shown.");

            survivorRig.ApplyLoadout(new LoadoutSelection(takeMelee: true, takeFirearm: false, ammoCount: 0, putAntidoteInSecureContainer: true));
            Assert.That(survivorRig.IsCrowbarVisible, Is.True, "Crowbar attachment should be visible when TakeMelee is true.");
            Assert.That(survivorRig.IsPistolVisible, Is.False, "Pistol attachment should hide when TakeFirearm is false.");
            Assert.That(survivorRig.ActiveMeleeWorldObject.transform.parent, Is.EqualTo(survivorRig.AnchorBackMelee), "Melee weapon must mount on Anchor_Back_Crowbar.");

            survivorRig.ApplyLoadout(new LoadoutSelection(takeMelee: false, takeFirearm: true, ammoCount: 24, putAntidoteInSecureContainer: true));
            Assert.That(survivorRig.IsCrowbarVisible, Is.False, "Crowbar attachment should hide when TakeMelee is false.");
            Assert.That(survivorRig.IsPistolVisible, Is.True, "Pistol attachment should be visible when TakeFirearm is true.");
            Assert.That(survivorRig.ActiveFirearmWorldObject.transform.parent, Is.EqualTo(survivorRig.AnchorBackFirearm), "9mm Pistol must mount on Anchor_Back_Firearm (backpack side, not hip).");

            survivorRig.ApplyLoadout(new LoadoutSelection(takeMelee: true, takeFirearm: true, ammoCount: 24, putAntidoteInSecureContainer: true));
            Vector3 meleeLocal = survivorHero.transform.InverseTransformPoint(survivorRig.AnchorBackMelee.position);
            Vector3 firearmLocal = survivorHero.transform.InverseTransformPoint(survivorRig.AnchorBackFirearm.position);
            Assert.That(meleeLocal.x * firearmLocal.x, Is.LessThan(0f), "Melee and Firearm anchors must sit on opposite left/right sides of the backpack.");

            // 3. URP Post-Processing & Zero Default-Material / Zero Plaster-Normal-On-Characters gate
            Camera cam = Camera.main;
            Assert.That(cam, Is.Not.Null);
            Assert.That(cam.TryGetComponent(out UniversalAdditionalCameraData camData), Is.True);
            Assert.That(camData.renderPostProcessing, Is.True, "Hub camera must have URP post-processing enabled.");

            Volume vol = UnityEngine.Object.FindAnyObjectByType<Volume>();
            Assert.That(vol, Is.Not.Null);
            Assert.That(vol.sharedProfile, Is.Not.Null);
            Assert.That(vol.sharedProfile.TryGet(out Tonemapping tm) && tm.active, Is.True);
            Assert.That(vol.sharedProfile.TryGet(out Bloom bloom) && bloom.active, Is.True);
            Assert.That(vol.sharedProfile.TryGet(out Vignette vig) && vig.active, Is.True);

            Renderer[] renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude);
            Assert.That(renderers.Length, Is.GreaterThan(0));
            foreach (Renderer r in renderers)
            {
                if (!r.enabled) continue;
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    Assert.That(mats[i].name, Does.Not.Contain("Default-Material"), $"Default-Material found on {r.name}");
                    if (r is SkinnedMeshRenderer && mats[i].HasProperty("_BumpMap"))
                    {
                        Texture bump = mats[i].GetTexture("_BumpMap");
                        if (bump != null)
                        {
                            Assert.That(bump.name, Does.Not.Contain("T_Plaster"), $"House plaster normal map found on character {r.name} ({mats[i].name})");
                        }
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator FullFlow_ProfileSaveSwitch_All8Tabs_SectorPins_DeployToMap01_ExtractAndDeathReturnToHub()
        {
            AsyncOperation loadHub = SceneManager.LoadSceneAsync(HubBunkerSceneName, LoadSceneMode.Single);
            while (!loadHub.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();

            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(ui.Root, Is.Not.Null);

            // Isolate persistence to temp directory
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            sceneCtrl.PushStateToUi();
            yield return null;

            // 1. Main Menu -> Create 2 named profiles, switch, verify disk persistence
            Assert.That(ui.IsMainMenuVisible, Is.True, "Main menu should be visible initially.");

            TextField nameInput = ui.Root.Q<TextField>("profile-name-input");
            Button createBtn = ui.Root.Q<Button>("profile-create-button");
            Button enterHubBtn = ui.Root.Q<Button>("enter-hub-button");
            Assert.That(nameInput, Is.Not.Null);
            Assert.That(createBtn, Is.Not.Null);
            Assert.That(enterHubBtn, Is.Not.Null);

            nameInput.value = "Viktor";
            ClickButton(createBtn);
            yield return null;

            Assert.That(app.ActiveProfile, Is.Not.Null);
            Assert.That(app.ActiveProfile.DisplayName, Is.EqualTo("Viktor"));
            string viktorId = app.ActiveProfile.ProfileId;

            nameInput.value = "Hannah";
            ClickButton(createBtn);
            yield return null;
            Assert.That(app.ActiveProfile.DisplayName, Is.EqualTo("Hannah"));
            Assert.That(app.Catalog.Profiles.Count, Is.EqualTo(2));

            // Reload from disk with fresh ProfileSaveStore to verify atomic persistence
            var verifierStore = new ProfileSaveStore(_tempSaveRoot);
            ProfileCatalogState reloadedCatalog = verifierStore.LoadCatalog();
            Assert.That(reloadedCatalog.Profiles.Count, Is.EqualTo(2));
            Assert.That(reloadedCatalog.FindById(viktorId), Is.Not.Null);

            // Switch back to Viktor via profile card button
            Button selectViktorBtn = ui.Root.Q<Button>($"profile-select-{viktorId}");
            Assert.That(selectViktorBtn, Is.Not.Null, "Profile select button missing for Viktor.");
            ClickButton(selectViktorBtn);
            yield return null;
            Assert.That(app.ActiveProfile.ProfileId, Is.EqualTo(viktorId));

            // 2. Enter Bunker Hub -> Verify all 8 tabs switch cleanly
            ClickButton(enterHubBtn);
            yield return null;
            Assert.That(ui.IsHubVisible, Is.True, "Hub shell should be visible after entering bunker.");

            var tabPairs = new (string buttonName, HubBunkerTab tab)[]
            {
                ("tab-deploy", HubBunkerTab.Deploy),
                ("tab-loadout", HubBunkerTab.Loadout),
                ("tab-bunker", HubBunkerTab.Bunker),
                ("tab-crew", HubBunkerTab.Crew),
                ("tab-traders", HubBunkerTab.Traders),
                ("tab-crafting", HubBunkerTab.Crafting),
                ("tab-character", HubBunkerTab.Character),
                ("tab-coop", HubBunkerTab.Coop),
            };

            for (int i = 0; i < tabPairs.Length; i++)
            {
                Button tabBtn = ui.Root.Q<Button>(tabPairs[i].buttonName);
                Assert.That(tabBtn, Is.Not.Null, $"Missing tab button: {tabPairs[i].buttonName}");
                ClickButton(tabBtn);
                yield return null;
                Assert.That(ui.ActiveTab, Is.EqualTo(tabPairs[i].tab));
            }

            // Return to Deploy tab and verify all 6 sector pins (3 Foot, 3 Vehicle, all 6 sectors 01..06 deployable)
            ClickButton(ui.Root.Q<Button>("tab-deploy"));
            yield return null;

            Assert.That(app.SectorCatalog.Sectors.Count, Is.EqualTo(6));
            int footCount = 0;
            int vehicleCount = 0;
            int playableCount = 0;
            foreach (SectorDefinition sec in app.SectorCatalog.Sectors)
            {
                if (sec.TravelMode == SectorTravelMode.Foot) footCount++;
                else vehicleCount++;
                if (sec.IsPlayableInBuild) playableCount++;

                Button pin = ui.Root.Q<Button>($"sector-pin-{sec.SectorId}");
                Assert.That(pin, Is.Not.Null, $"Missing sector map pin for {sec.SectorId}");
            }

            Assert.That(footCount, Is.EqualTo(3), "Expected 3 Foot sectors.");
            Assert.That(vehicleCount, Is.EqualTo(3), "Expected 3 Vehicle sectors.");
            Assert.That(playableCount, Is.EqualTo(6), "All 6 sectors (01..06) should be playable in this build.");

            // Verify vehicle-gated sectors block deploy without vehicle
            Button startRaidBtn = ui.Root.Q<Button>("deploy-start-raid-button");
            Assert.That(startRaidBtn, Is.Not.Null);

            VisualElement threatsCell = ui.Root.Q("deploy-threats-cell");
            Label threatsValue = ui.Root.Q<Label>("deploy-threats-value");
            Assert.That(threatsCell, Is.Not.Null, "Missing deploy-threats-cell in deploy dossier.");
            Assert.That(threatsValue, Is.Not.Null, "Missing deploy-threats-value in deploy dossier.");

            ClickButton(ui.Root.Q<Button>("sector-pin-sector_04_klinik"));
            yield return null;
            Assert.That(app.EvaluateSelectedSectorDeployment().ReasonCode, Is.EqualTo(SectorDeployCheck.CodeVehicleRequired));
            Assert.That(startRaidBtn.enabledSelf, Is.False);
            Assert.That(threatsValue.text, Is.EqualTo("Alle 6 Typen · inkl. Crawler, Howler, Riot"));
            Assert.That(threatsValue.ClassListContains("intel-value-escalated"), Is.True,
                "Sector 04 should highlight escalated infected archetypes.");
            Assert.That(threatsCell.ClassListContains("intel-wide-cell-escalated"), Is.True,
                "Sector 04 threats cell should carry escalated styling class.");

            ClickButton(ui.Root.Q<Button>("sector-pin-sector_06_chemiepark"));
            yield return null;
            Assert.That(app.EvaluateSelectedSectorDeployment().ReasonCode, Is.EqualTo(SectorDeployCheck.CodeVehicleRequired));
            Assert.That(startRaidBtn.enabledSelf, Is.False);

            ClickButton(ui.Root.Q<Button>("sector-pin-sector_03_klaerwerk"));
            yield return null;
            Assert.That(app.EvaluateSelectedSectorDeployment().CanDeploy, Is.True);
            Assert.That(startRaidBtn.enabledSelf, Is.True);

            ClickButton(ui.Root.Q<Button>("sector-pin-sector_02_altstadt"));
            yield return null;
            Assert.That(app.EvaluateSelectedSectorDeployment().CanDeploy, Is.True);
            Assert.That(startRaidBtn.enabledSelf, Is.True);

            // Select Sector 01 Lindenstrasse + toggle Quarantine Night + deploy!
            ClickButton(ui.Root.Q<Button>("sector-pin-sector_01_lindenstrasse"));
            yield return null;
            Assert.That(app.EvaluateSelectedSectorDeployment().CanDeploy, Is.True);
            Assert.That(startRaidBtn.enabledSelf, Is.True);
            Assert.That(threatsValue.text, Is.EqualTo("Walker · Runner · Bruiser"));
            Assert.That(threatsValue.ClassListContains("intel-value-escalated"), Is.False,
                "Sector 01 must not carry escalated archetype highlight.");
            Assert.That(threatsCell.ClassListContains("intel-wide-cell-escalated"), Is.False,
                "Sector 01 threats cell must not carry escalated styling class.");

            Button todBtn = ui.Root.Q<Button>("deploy-timeofday-button");
            Assert.That(todBtn, Is.Not.Null);
            ClickButton(todBtn);
            yield return null;
            Assert.That(app.SelectedTimeOfDay, Is.EqualTo(RaidTimeOfDayPreset.QuarantineNight));

            // 3. Click EINSATZ STARTEN -> loads Map01_Lindenstrasse directly into InRaid!
            ClickButton(startRaidBtn);

            float deadline = Time.realtimeSinceStartup + 10f;
            while (SceneManager.GetActiveScene().name != Map01SceneName && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            yield return null;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(Map01SceneName), "Failed to transition to Map01_Lindenstrasse.");

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            HubOverlayController raidOverlay = UnityEngine.Object.FindAnyObjectByType<HubOverlayController>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(coord.IsUsingPersistentGameApp, Is.True, "Coordinator must adopt persistent ZseGameApp raid session.");
            Assert.That(coord.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid), "Map01 must start directly in InRaid without Hub overlay.");
            Assert.That(coord.Atmosphere.TimeOfDay, Is.EqualTo(RaidTimeOfDayPreset.QuarantineNight), "Selected TimeOfDay must carry across scenes.");
            Assert.That(raidOverlay == null || raidOverlay.Root == null || raidOverlay.Root.Q("hub-screen") == null, Is.True, "Legacy Hub popup must be completely removed.");

            // Verify prefab entities exist in Map01_Lindenstrasse
            Assert.That(UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include).Length, Is.GreaterThanOrEqualTo(6));
            Assert.That(UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include).Length, Is.GreaterThanOrEqualTo(5));
            Assert.That(UnityEngine.Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Include).Length, Is.GreaterThanOrEqualTo(2));

            // 4. Loot electronics & extract -> Summary screen + auto-save on disk!
            Assert.That(coord.RequestAddRaidLoot("loot_electronics", 1, preferSecureContainer: false), Is.True);
            Assert.That(coord.RequestCompleteExtraction(isInfected: false), Is.True);
            yield return null;

            Assert.That(coord.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(raidOverlay.IsSummaryVisible, Is.True);

            ProfileCatalogState afterExtractDisk = verifierStore.LoadCatalog();
            ProfileSaveRecord viktorAfterExtract = afterExtractDisk.FindById(viktorId);
            Assert.That(viktorAfterExtract, Is.Not.Null);
            Assert.That(viktorAfterExtract.RaidsCompleted, Is.EqualTo(1));
            Assert.That(viktorAfterExtract.RaidsExtracted, Is.EqualTo(1));
            Assert.That(viktorAfterExtract.Credits, Is.EqualTo(550));
            Assert.That(viktorAfterExtract.Xp, Is.GreaterThan(0));

            // 5. Click ZURÜCK ZUM HUB -> cleanly returns to Hub_Bunker.unity directly into Hub shell!
            Button returnHubBtn = raidOverlay.Root.Q<Button>("return-hub-button");
            Assert.That(returnHubBtn, Is.Not.Null);
            ClickButton(returnHubBtn);

            deadline = Time.realtimeSinceStartup + 10f;
            while (SceneManager.GetActiveScene().name != HubBunkerSceneName && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            yield return null;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(HubBunkerSceneName), "Failed to return to Hub_Bunker.");
            HubBunkerUiController hubUiAfterReturn = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            Assert.That(hubUiAfterReturn, Is.Not.Null);
            Assert.That(hubUiAfterReturn.IsHubVisible, Is.True, "Returning from Raid should land directly in Hub Bunker shell.");
            Assert.That(app.Session.Profile.Credits, Is.EqualTo(550));
            Assert.That(app.Session.Profile.Stash.GetCount("loot_electronics"), Is.EqualTo(1));

            // 6. Second raid -> Hardcore death persists RaidsDied == 1 & preserves Secure Container antidote
            Assert.That(app.DeployToSelectedSector(loadScene: true), Is.True);
            deadline = Time.realtimeSinceStartup + 10f;
            while (SceneManager.GetActiveScene().name != Map01SceneName && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            yield return null;
            yield return null;

            RaidGameCoordinator coord2 = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord2, Is.Not.Null);
            Assert.That(coord2.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(coord2.RequestCompleteDeath(RaidOutcome.Died), Is.True);
            yield return null;

            ProfileSaveRecord viktorAfterDeath = verifierStore.LoadCatalog().FindById(viktorId);
            Assert.That(viktorAfterDeath.RaidsCompleted, Is.EqualTo(2));
            Assert.That(viktorAfterDeath.RaidsDied, Is.EqualTo(1));
            Assert.That(app.Session.Profile.Stash.GetCount("med_antidote"), Is.EqualTo(1), "Secure container antidote must survive hardcore death.");
        }

        [UnityTest]
        public IEnumerator HubToMap02Altstadt_Deploy_Terrain_10WalkableBuildings_NavMesh_AndZeroOverlap()
        {
            AsyncOperation loadHub = SceneManager.LoadSceneAsync(HubBunkerSceneName, LoadSceneMode.Single);
            while (!loadHub.isDone) yield return null;
            yield return null;
            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            HubBunkerUiController ui = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            Assert.That(app, Is.Not.Null);
            Assert.That(ui, Is.Not.Null);

            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.CreateProfile("AltstadtScout");
            sceneCtrl.PushStateToUi();
            yield return null;

            ClickButton(ui.Root.Q<Button>("enter-hub-button"));
            yield return null;
            ClickButton(ui.Root.Q<Button>("sector-pin-sector_02_altstadt"));
            yield return null;

            Assert.That(app.EvaluateSelectedSectorDeployment().CanDeploy, Is.True);
            ClickButton(ui.Root.Q<Button>("deploy-start-raid-button"));

            float deadline = Time.realtimeSinceStartup + 12f;
            while (SceneManager.GetActiveScene().name != "Map02_Altstadt" && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            yield return null;
            yield return null;

            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("Map02_Altstadt"), "Failed to deploy from Hub_Bunker to Map02_Altstadt.");

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            LargeMapWorldRuntime worldRt = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Terrain terrain = UnityEngine.Object.FindAnyObjectByType<Terrain>();
            Assert.That(coord, Is.Not.Null);
            Assert.That(worldRt, Is.Not.Null);
            Assert.That(terrain, Is.Not.Null);
            Assert.That(coord.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(coord.Extraction.Config.RaidDurationSeconds, Is.EqualTo(1680.0), "Map02_Altstadt must use 28-minute (1680s) raid timer.");
            Assert.That(terrain.terrainData.size.x, Is.EqualTo(600f).Within(0.5f));
            Assert.That(terrain.terrainData.size.z, Is.EqualTo(600f).Within(0.5f));

            BuildingEnemySpawnZone[] buildings = UnityEngine.Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            Assert.That(buildings.Length, Is.GreaterThanOrEqualTo(10), "Map02_Altstadt must contain at least all 10 walkable compiled POI buildings (Pipeline v4 includes walkable neighborhood archetypes).");
            Assert.That(UnityEngine.Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude).Length, Is.EqualTo(4));

            // Verify ZERO loot-vs-prop overlap across all 10 Altstadt buildings
            foreach (BuildingEnemySpawnZone b in buildings)
            {
                Transform propsRoot = b.transform.Find("InteriorProps");
                Transform lootRoot = b.transform.Find("InteriorLoot");
                if (propsRoot == null || lootRoot == null) continue;
                Collider[] propCols = propsRoot.GetComponentsInChildren<Collider>(false);
                foreach (LootContainerInteractable crate in lootRoot.GetComponentsInChildren<LootContainerInteractable>(false))
                {
                    Bounds crateBounds = new Bounds(crate.transform.position, new Vector3(0.75f, 0.65f, 0.55f));
                    foreach (Collider propCol in propCols)
                    {
                        Assert.That(crateBounds.Intersects(propCol.bounds), Is.False,
                            $"Loot crate '{crate.name}' in '{b.name}' clips into interior prop '{propCol.name}'!");
                    }
                }
            }

            // Verify NavMesh path from player spawn to central Marktplatz AND inside Grundschule EG -> 1.OG
            UnityEngine.AI.NavMeshHit hitA, hitB;
            Assert.That(UnityEngine.AI.NavMesh.SamplePosition(worldRt.PlayerSpawns[0].Position, out hitA, 2.5f, UnityEngine.AI.NavMesh.AllAreas), Is.True);
            Assert.That(UnityEngine.AI.NavMesh.SamplePosition(new Vector3(310f, terrain.SampleHeight(new Vector3(310f, 0f, 305f)), 296f), out hitB, 3.0f, UnityEngine.AI.NavMesh.AllAreas), Is.True);
            var streetPath = new UnityEngine.AI.NavMeshPath();
            Assert.That(UnityEngine.AI.NavMesh.CalculatePath(hitA.position, hitB.position, UnityEngine.AI.NavMesh.AllAreas, streetPath) &&
                        streetPath.status == UnityEngine.AI.NavMeshPathStatus.PathComplete, Is.True, "NavMesh must connect Südtor spawn to Marktplatz.");

            GameObject school = GameObject.Find("Environment/Buildings/Compiled_building_grundschule");
            Assert.That(school, Is.Not.Null, "Compiled Grundschule Am Wall missing.");
            Vector3 sc = school.transform.position;
            Assert.That(UnityEngine.AI.NavMesh.SamplePosition(sc + new Vector3(-12f, 0f, -2f), out hitA, 2.5f, UnityEngine.AI.NavMesh.AllAreas), Is.True, "Grundschule outside navmesh missing.");
            Assert.That(UnityEngine.AI.NavMesh.SamplePosition(sc + new Vector3(4f, 3.5f, 4f), out hitB, 2.5f, UnityEngine.AI.NavMesh.AllAreas), Is.True, "Grundschule 1.OG navmesh missing.");
            var schoolPath = new UnityEngine.AI.NavMeshPath();
            Assert.That(UnityEngine.AI.NavMesh.CalculatePath(hitA.position, hitB.position, UnityEngine.AI.NavMesh.AllAreas, schoolPath) &&
                        schoolPath.status == UnityEngine.AI.NavMeshPathStatus.PathComplete, Is.True, "NavMesh must reach Grundschule 1.OG via staircase.");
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
