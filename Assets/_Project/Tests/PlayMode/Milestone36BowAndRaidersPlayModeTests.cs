using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Isolated RuntimeUITestFixture tests for Milestone 3.6 UITK flows
    /// (Hub AUSRÜSTUNG Bow/Arrows toggle & stepper, Hagen Brandt offers, RaidHud Bow draw bar & crosshair).
    /// Strictly separated from SceneManager.LoadSceneAsync tests per ZSE guardrail.
    /// </summary>
    public sealed class Milestone36BowUiPlayModeTests : RuntimeUITestFixture
    {
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string HubBunkerUxmlPath = "Assets/_Project/UI/Hub/HubBunkerScreen.uxml";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

        [UnityTest]
        public IEnumerator HubEquipmentTab_BowToggleArrowsStepperAndHagenOffers_WorkViaUIToolkit()
        {
            var camGo = new GameObject("M36HubUiCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hubGo = new GameObject("M36HubUiTest");
            hubGo.SetActive(false);
            PanelRenderer pr = hubGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HubBunkerUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            HubBunkerUiController ui = hubGo.AddComponent<HubBunkerUiController>();
            hubGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var itemsCfg = ItemsAndLoadoutsConfig.Default();
            var sectorsCfg = SectorCatalogConfig.Default();
            var tradersCfg = TraderCatalogConfig.Default();
            var bunkerCfg = BunkerAndCraftingConfig.Default();
            var csCfg = CrewAndSkillsConfig.Default();

            var catalog = new ProfileCatalogState();
            ProfileSaveRecord profileRec = catalog.CreateProfile("Bogenschuetze", itemsCfg, new DateTime(2026, 12, 15, 22, 0, 0, DateTimeKind.Utc));
            HubRaidSession session = catalog.ApplyProfileToSession(profileRec, itemsCfg);
            session.ConfigureCrewAndSkills(csCfg);
            session.Profile.AddCredits(1200);

            void RefreshUi()
            {
                catalog.UpdateProfileFromSession(
                    profileRec.ProfileId,
                    session,
                    ui.GetSelectedLoadout(),
                    ui.SelectedSectorId,
                    RaidTimeOfDayPreset.LateAutumnDay,
                    DateTime.UtcNow);
                PlayerProgressionModifiers mods = session.ComputeProgressionModifiers();
                int cost = bunkerCfg.GetHubTreatmentCostCredits(session.Profile.BunkerMedbayLevel, 200, mods);
                ui.ApplyState(catalog, session, sectorsCfg, cost, tradersCfg, bunkerCfg, csCfg);
            }

            ui.TraderBuyRequested += (traderId, offerId) =>
            {
                TradeTransactionResult res = TraderService.TryBuyOffer(
                    session.Profile,
                    traderId,
                    offerId,
                    tradersCfg,
                    itemsCfg);
                ui.SetTraderFeedback(res.MessageDe, !res.Succeeded);
                RefreshUi();
            };

            ui.SetMainMenuVisible(false);
            RefreshUi();
            for (int i = 0; i < 3; i++) simulate.FrameUpdate();

            // 1. Verify Bow & Arrows can be bought at Hagen Brandt (HÄNDLER tab)
            ClickButton(rootVisualElement.Q<Button>("tab-traders"));
            simulate.FrameUpdate();
            ui.SelectTrader("trader_quartermaster");
            simulate.FrameUpdate();

            Button buyBowBtn = rootVisualElement.Q<Button>("trader-buy-qm_bow");
            Assert.That(buyBowBtn, Is.Not.Null, "Hagen Brandt must offer Jagdbogen (qm_bow).");
            ClickButton(buyBowBtn);
            simulate.FrameUpdate();

            // Re-query after RefreshUi() rebuilt the trader offer DOM!
            Button buyArrowsBtn = rootVisualElement.Q<Button>("trader-buy-qm_arrows_12");
            Assert.That(buyArrowsBtn, Is.Not.Null, "Hagen Brandt must offer Jagdpfeile (qm_arrows_12).");
            ClickButton(buyArrowsBtn);
            simulate.FrameUpdate();

            Assert.That(session.Profile.Stash.GetCount("weapon_bow"), Is.GreaterThanOrEqualTo(1));
            Assert.That(session.Profile.Stash.GetCount("ammo_arrows"), Is.GreaterThanOrEqualTo(12));

            // 2. Switch to AUSRÜSTUNG tab: toggle Bow ON, step Arrows up/down, check Paper-Doll & LoadoutSelection
            ClickButton(rootVisualElement.Q<Button>("tab-loadout"));
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();
            Assert.That(ui.ActiveTab, Is.EqualTo(HubBunkerTab.Loadout));

            Button toggleBowBtn = rootVisualElement.Q<Button>("toggle-bow-button");
            Button arrowsPlusBtn = rootVisualElement.Q<Button>("arrows-plus-button");
            Button arrowsMinusBtn = rootVisualElement.Q<Button>("arrows-minus-button");
            Label arrowsCountLbl = rootVisualElement.Q<Label>("arrows-count-value");
            Label slotBowValue = rootVisualElement.Q<Label>("slot-bow-value");

            Assert.That(toggleBowBtn, Is.Not.Null);
            Assert.That(arrowsPlusBtn, Is.Not.Null);
            Assert.That(arrowsMinusBtn, Is.Not.Null);
            Assert.That(slotBowValue, Is.Not.Null);

            Assert.That(ui.GetSelectedLoadout().TakeBow, Is.False);
            ClickButton(toggleBowBtn);
            simulate.FrameUpdate();
            Assert.That(ui.GetSelectedLoadout().TakeBow, Is.True);
            Assert.That(toggleBowBtn.text, Is.EqualTo("AKTIV"));
            Assert.That(slotBowValue.text, Does.Contain("Jagdbogen").IgnoreCase);

            ClickButton(arrowsPlusBtn);
            simulate.FrameUpdate();
            ClickButton(arrowsPlusBtn);
            simulate.FrameUpdate();
            Assert.That(ui.GetSelectedLoadout().ArrowCount, Is.EqualTo(12));
            Assert.That(arrowsCountLbl.text, Is.EqualTo("12"));

            ClickButton(arrowsMinusBtn);
            simulate.FrameUpdate();
            Assert.That(ui.GetSelectedLoadout().ArrowCount, Is.EqualTo(6));
            Assert.That(arrowsCountLbl.text, Is.EqualTo("6"));

            UnityEngine.Object.Destroy(hubGo);
            UnityEngine.Object.Destroy(camGo);
        }

        [UnityTest]
        public IEnumerator RaidHud_BowActiveSlotArrowCounterAndDrawBar_UpdateLiveViaUIToolkit()
        {
            var camGo = new GameObject("M36HudCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.13f);

            var hudGo = new GameObject("M36RaidHudTest");
            hudGo.SetActive(false);
            PanelRenderer pr = hudGo.AddComponent<PanelRenderer>();
#if UNITY_EDITOR
            pr.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            pr.visualTreeAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);
            Assert.That(pr.panelSettings, Is.Not.Null);
            Assert.That(pr.visualTreeAsset, Is.Not.Null);
#endif
            RaidHudController hud = hudGo.AddComponent<RaidHudController>();
            hudGo.SetActive(true);
            yield return null;

            SetPanelRenderer(pr);
            simulate.FrameUpdate();

            var combat = new PlayerCombatState(CombatAndNoiseConfig.Default());
            combat.ResetForRaid(hasMelee: true, hasFirearm: true, totalAmmo: 12, hasBow: true, arrowCount: 12);
            Assert.That(combat.SwitchWeapon(ActiveWeaponSlot.Bow), Is.True);

            hud.SetHudVisible(true);
            hud.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 10.0);
            for (int i = 0; i < 2; i++) simulate.FrameUpdate();

            Assert.That(hud.CurrentWeaponText, Is.EqualTo("Jagdbogen"));
            Assert.That(hud.CurrentAmmoText, Does.Contain("12 PFEILE"));
            Assert.That(hud.IsBowDrawBarVisible, Is.False);

            var bus = new NoiseEventBus();

            // Begin drawing -> draw bar becomes visible and crosshair switches to drawing state
            Assert.That(combat.TryBeginBowDraw(), Is.True);
            combat.Tick(0.55, isMoving: false, wantsSprint: false, SimVector3.Zero, bus);
            hud.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 10.55);
            simulate.FrameUpdate();

            VisualElement crosshair = rootVisualElement.Q("crosshair-reticle");
            Assert.That(hud.IsBowDrawBarVisible, Is.True);
            Assert.That(crosshair.ClassListContains("crosshair-bow-drawing"), Is.True);

            // Full draw -> crosshair switches to full-tension state
            combat.Tick(0.65, isMoving: false, wantsSprint: false, SimVector3.Zero, bus);
            hud.ApplyCombatState(combat, antidoteCount: 1, raidTimeSeconds: 11.20);
            simulate.FrameUpdate();

            Assert.That(combat.BowDrawProgress01, Is.GreaterThanOrEqualTo(0.99f));
            Assert.That(crosshair.ClassListContains("crosshair-bow-full"), Is.True);
            Label drawLabel = rootVisualElement.Q<Label>("bow-draw-label");
            Assert.That(drawLabel.text, Does.Contain("VOLLER AUSZUG"));

            UnityEngine.Object.Destroy(hudGo);
            UnityEngine.Object.Destroy(camGo);
        }

        private void ClickButton(Button btn)
        {
            Assert.That(btn, Is.Not.Null, "Expected UI Toolkit Button to exist.");
            using (var evt = NavigationSubmitEvent.GetPooled())
            {
                evt.target = btn;
                btn.SendEvent(evt);
            }
        }
    }

    /// <summary>
    /// Scene & NavMesh PlayMode integration tests for Milestone 3.6:
    /// - First-Person Bow draw/Arm-stamina/skill_bow_precision/Silent-Noise
    /// - Raider-vs-Player armor mitigation & bleed with 0% Zombie infection
    /// - True 3-faction NavMesh combat (FirearmLoud Raider attracts Zombies via Gunshot, fights Zombies, drops searchable loot)
    /// - Compiled sector integrity (Map01_Lindenstrasse & Map02_Altstadt)
    /// </summary>
    [TestFixture]
    public sealed class Milestone36CombatAndRaidersScenePlayModeTests
    {
        private const string BootstrapScenePath = "Assets/_Project/Scenes/Greybox_Bootstrap.unity";
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator InRaid_BowDrawArmStaminaSkillBonusAndSilentNoise_WorkEndToEnd()
        {
            yield return LoadSceneAsync(BootstrapScenePath, "Greybox_Bootstrap");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();

            Assert.That(coordinator, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(player, Is.Not.Null);

            // Prepare profile with Hunting Bow + 12 Arrows + skill_bow_precision rank 2
            coordinator.Session.Profile.AddToStash("weapon_bow", 1);
            coordinator.Session.Profile.AddToStash("ammo_arrows", 12);
            coordinator.Session.Profile.AddXp(900);
            SkillTreeSystem.TryAllocateSkill(coordinator.Session.Profile, "skill_bow_precision", coordinator.Session.CrewAndSkillsConfig);
            SkillTreeSystem.TryAllocateSkill(coordinator.Session.Profile, "skill_bow_precision", coordinator.Session.CrewAndSkillsConfig);

            var loadout = new LoadoutSelection(
                takeMelee: true,
                takeFirearm: true,
                ammoCount: 12,
                putAntidoteInSecureContainer: true,
                bandageCount: 1,
                medkitCount: 0,
                foodCount: 0,
                waterCount: 0,
                takeBow: true,
                arrowCount: 12);

            Assert.That(coordinator.RequestStartRaid(loadout), Is.True);
            yield return null;

            Assert.That(combat.CombatState.HasBow, Is.True);
            Assert.That(combat.CombatState.ArrowCount, Is.EqualTo(12));
            Assert.That(combat.RequestSwitchWeapon(ActiveWeaponSlot.Bow), Is.True);
            Assert.That(combat.CombatState.ActiveSlot, Is.EqualTo(ActiveWeaponSlot.Bow));

            // Place an idle Zombie >= 12m away on valid NavMesh inside the Greybox arena, facing AWAY from the player
            ZombieEnemyController distantZombie = UnityEngine.Object.FindAnyObjectByType<ZombieEnemyController>();
            Assert.That(distantZombie, Is.Not.Null);
            distantZombie.ResetForNewRaid();
            Vector3 farPos = distantZombie.transform.position;
            float bestDist = 0f;
            for (int deg = 0; deg < 360; deg += 30)
            {
                Vector3 dir = Quaternion.Euler(0f, deg, 0f) * Vector3.forward;
                Vector3 probe = player.transform.position + dir * 16f;
                if (NavMesh.SamplePosition(probe, out NavMeshHit zHit, 4f, NavMesh.AllAreas))
                {
                    float d = Vector3.Distance(player.transform.position, zHit.position);
                    if (d > bestDist)
                    {
                        bestDist = d;
                        farPos = zHit.position;
                    }
                }
            }

            Assert.That(bestDist, Is.GreaterThan(11.5f), "Expected a valid NavMesh spot > 11.5m from player.");
            distantZombie.NavAgent.Warp(farPos);
            Vector3 awayFromPlayer = farPos - player.transform.position;
            awayFromPlayer.y = 0f;
            distantZombie.transform.rotation = Quaternion.LookRotation(awayFromPlayer.normalized);
            yield return null;

            // Draw bow for 1.1s -> drains Combat/Arm stamina ONLY, Leg/Move stamina untouched!
            float legBefore = combat.CombatState.CurrentMoveStamina;
            float armBefore = combat.CombatState.CurrentCombatStamina;
            Assert.That(combat.RequestBeginBowDraw(), Is.True);
            combat.TickLocomotionAndTimers(1.1, isMoving: false, wantsSprint: false);

            Assert.That(combat.CombatState.CurrentMoveStamina, Is.EqualTo(legBefore).Within(0.01f), "Bow draw must NOT drain Leg/Move stamina.");
            Assert.That(combat.CombatState.CurrentCombatStamina, Is.LessThan(armBefore), "Bow draw must drain Combat/Arm stamina.");

            // Release shot -> consumes 1 arrow, emits silent BowShot noise (< 10m), distant Zombie stays Idle
            AttackAttemptResult shot = combat.RequestReleaseBowShot(player.transform.forward);
            Assert.That(shot.Succeeded, Is.True);
            Assert.That(combat.CombatState.ArrowCount, Is.EqualTo(11));
            Assert.That(shot.EmittedNoise.SourceType, Is.EqualTo(NoiseSourceType.BowShot));
            Assert.That(shot.EmittedNoise.RadiusMeters, Is.LessThan(10f));

            // Advance a few frames to verify distant Zombie did NOT hear the silent bow shot
            for (int i = 0; i < 6; i++) yield return null;
            Assert.That(distantZombie.State.State, Is.EqualTo(EnemyAiState.IdlePatrol), "Silent bow shot at 18m must not alert distant Zombie.");
        }

        [UnityTest]
        public IEnumerator InRaid_RaiderHitOnPlayer_AppliesArmorMitigationAndBleed_NeverZombieInfection()
        {
            yield return LoadSceneAsync(BootstrapScenePath, "Greybox_Bootstrap");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            // Hire Armor Specialist (crew_armor) so armor mitigation applies to Raider damage
            coordinator.Session.Profile.AddCredits(1000);
            CrewSystem.TryHireRole(coordinator.Session.Profile, "crew_armor", coordinator.Session.CrewAndSkillsConfig);

            Assert.That(coordinator.RequestStartRaid(coordinator.Session.Config.CreateDefaultLoadoutSelection()), Is.True);
            yield return null;

            int hpBefore = combat.CombatState.CurrentHp;
            combat.RequestApplyDamage(20);
            coordinator.NotifyPlayerHitByRaider(1.0f, RaiderCombatStyle.FirearmLoud);
            yield return null;

            int damageTaken = hpBefore - combat.CombatState.CurrentHp;
            Assert.That(damageTaken, Is.GreaterThan(0).And.LessThan(20), "Armor Specialist should mitigate Raider damage below raw 20.");
            Assert.That(coordinator.Survival.IsBleeding, Is.True, "Raider hit with 100% bleed chance must inflict bleeding.");
            Assert.That(coordinator.Infection.IsInfected, Is.False, "Raider hits must NEVER inflict Zombie infection!");
        }

        [UnityTest]
        public IEnumerator Map01_ThreeFactionNavMeshCombat_RaiderGunshotAttractsZombiesFightsAndDropsLoot()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();

            Assert.That(coordinator, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(player, Is.Not.Null);

            RaiderEnemyController[] sceneRaiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
            Assert.That(sceneRaiders.Length, Is.GreaterThanOrEqualTo(4), "Map01_Lindenstrasse must have wired Raider patrol instances.");

            Assert.That(coordinator.RequestStartRaid(coordinator.Session.Config.CreateDefaultLoadoutSelection()), Is.True);
            yield return null;

            // Use the first wired Raider's street position on NavMesh and find an unobstructed 8m sightline on NavMesh:
            // - Move Player 75m away so Raider & Zombies strictly engage each other
            // - Raider (FirearmLoud) faces Zombie A at ~8m with verified clear Line of Sight
            // - Zombie B stands ~20m away facing away -> hears Raider's loud Gunshot (42m radius) and reacts!
            RaiderEnemyController raider = sceneRaiders[0];
            Vector3 arenaCenter = raider.transform.position;
            if (NavMesh.SamplePosition(arenaCenter, out NavMeshHit rHit, 8f, NavMesh.AllAreas))
            {
                arenaCenter = rHit.position;
            }

            // Pick a guaranteed unobstructed direction around arenaCenter on NavMesh
            Vector3 clearDir = Vector3.forward;
            Vector3 nearPos = arenaCenter + Vector3.forward * 8.0f;
            for (int deg = 0; deg < 360; deg += 30)
            {
                Vector3 dir = Quaternion.Euler(0f, deg, 0f) * Vector3.forward;
                Vector3 probe = arenaCenter + dir * 8.0f;
                if (NavMesh.SamplePosition(probe, out NavMeshHit nh, 3.0f, NavMesh.AllAreas))
                {
                    Vector3 fromEye = arenaCenter + Vector3.up * 1.45f;
                    Vector3 toBody = nh.position + Vector3.up * 1.15f;
                    if (!Physics.Linecast(fromEye, toBody, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        clearDir = (nh.position - arenaCenter);
                        clearDir.y = 0f;
                        clearDir.Normalize();
                        nearPos = nh.position;
                        break;
                    }
                }
            }

            // Park player safely far away from the staged engagement
            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.transform.position = arenaCenter - clearDir * 80f + Vector3.up * 1.0f;
            if (cc != null) cc.enabled = true;

            // Disable other raiders so our staged Raider is unambiguous
            for (int i = 1; i < sceneRaiders.Length; i++)
            {
                sceneRaiders[i].gameObject.SetActive(false);
            }

            raider.gameObject.SetActive(true);
            raider.ConfigureRaider(2901, useRandomStyle: false, explicitStyle: RaiderCombatStyle.FirearmLoud);
            raider.ResetForNewRaid(9991);
            if (raider.NavAgent != null) raider.NavAgent.Warp(arenaCenter);
            raider.transform.rotation = Quaternion.LookRotation(clearDir);

            GameObject streetPatrolsRoot = GameObject.Find("StreetPatrolEnemies");
            Assert.That(streetPatrolsRoot, Is.Not.Null, "Map01_Lindenstrasse must have StreetPatrolEnemies root.");
            ZombieEnemyController[] streetZombies = streetPatrolsRoot.GetComponentsInChildren<ZombieEnemyController>(true);
            Assert.That(streetZombies.Length, Is.GreaterThanOrEqualTo(2));

            // Disable all unrelated zombies so Raider strictly targets zombieNear
            ZombieEnemyController zombieNear = streetZombies[0];
            ZombieEnemyController zombieListener = streetZombies[1];
            ZombieEnemyController[] allZombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);
            for (int i = 0; i < allZombies.Length; i++)
            {
                if (allZombies[i] != zombieNear && allZombies[i] != zombieListener)
                {
                    allZombies[i].gameObject.SetActive(false);
                }
            }

            zombieNear.gameObject.SetActive(true);
            zombieNear.ResetForNewRaid();
            if (zombieNear.NavAgent != null) zombieNear.NavAgent.Warp(nearPos);
            zombieNear.transform.rotation = Quaternion.LookRotation(-clearDir);

            Vector3 sideDir = Vector3.Cross(Vector3.up, clearDir).normalized;
            Vector3 listenerPos = arenaCenter + sideDir * 20f;
            if (NavMesh.SamplePosition(listenerPos, out NavMeshHit zlHit, 10f, NavMesh.AllAreas)) listenerPos = zlHit.position;
            zombieListener.gameObject.SetActive(true);
            zombieListener.ResetForNewRaid();
            if (zombieListener.NavAgent != null) zombieListener.NavAgent.Warp(listenerPos);
            zombieListener.transform.rotation = Quaternion.LookRotation(sideDir); // facing away from Raider!

            coordinator.RefreshSceneCaches();
            yield return null;

            int nearHpBefore = zombieNear.State.CurrentHp;
            bool sawRaiderGunshotNoise = false;
            bool listenerReacted = false;

            float deadline = Time.realtimeSinceStartup + 3.0f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (coordinator.NoiseBus.TryGetLatest(out NoiseEvent latest) &&
                    latest.SourceType == NoiseSourceType.Gunshot &&
                    latest.SourceFaction == CombatFaction.Raider)
                {
                    sawRaiderGunshotNoise = true;
                }

                if (zombieListener.State != null && zombieListener.State.State != EnemyAiState.IdlePatrol)
                {
                    listenerReacted = true;
                }

                if (sawRaiderGunshotNoise && listenerReacted && zombieNear.State.CurrentHp < nearHpBefore)
                {
                    break;
                }

                yield return null;
            }

            Assert.That(sawRaiderGunshotNoise, Is.True, "FirearmLoud Raider must emit a Raider-faction Gunshot NoiseEvent when shooting Zombies.");
            Assert.That(zombieNear.State.CurrentHp, Is.LessThan(nearHpBefore), "FirearmLoud Raider must deal real damage to hostile Zombies.");
            Assert.That(listenerReacted, Is.True, "Distant Zombie facing away must hear the Raider's Gunshot and switch out of Idle!");

            // Kill Raider -> verify searchable loot pouch drops and can be looted into 2D backpack grid
            int cratesBefore = UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include).Length;
            raider.ApplyHostDamage(250, raider.transform.position + Vector3.up);
            yield return null;

            Assert.That(raider.IsAlive, Is.False);
            LootContainerInteractable[] cratesAfter = UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include);
            Assert.That(cratesAfter.Length, Is.EqualTo(cratesBefore + 1), "Killing a Raider must drop a searchable loot pouch.");

            LootContainerInteractable droppedPouch = null;
            for (int i = 0; i < cratesAfter.Length; i++)
            {
                if (cratesAfter[i].ContainerLabel.IndexOf("Plünderer", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    droppedPouch = cratesAfter[i];
                    break;
                }
            }
            Assert.That(droppedPouch, Is.Not.Null, "Dropped Raider loot container should be labeled 'Plünderer-Tasche'.");

            // Move player beside dropped pouch and loot it
            if (cc != null) cc.enabled = false;
            player.transform.position = droppedPouch.transform.position + new Vector3(0f, 0.2f, -0.8f);
            if (cc != null) cc.enabled = true;
            yield return null;

            Assert.That(coordinator.TryLootNearestContainer(), Is.True, "Player must be able to loot the dropped Raider pouch into the 2D grid.");
            Assert.That(droppedPouch.IsLooted, Is.True);
        }

        [UnityTest]
        public IEnumerator Map02Altstadt_HasWiredRaidersOnNavMesh()
        {
            yield return LoadSceneAsync(Map02ScenePath, "Map02_Altstadt");

            RaiderEnemyController[] raiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
            Assert.That(raiders.Length, Is.GreaterThanOrEqualTo(4), "Map02_Altstadt must have wired Raider patrol instances.");

            int onNavMesh = 0;
            for (int i = 0; i < raiders.Length; i++)
            {
                if (NavMesh.SamplePosition(raiders[i].transform.position, out _, 4.0f, NavMesh.AllAreas))
                {
                    onNavMesh++;
                }
            }

            Assert.That(onNavMesh, Is.EqualTo(raiders.Length), "Every Raider patrol on Map02_Altstadt must stand on or right beside valid NavMesh.");
        }

        private static IEnumerator LoadSceneAsync(string scenePath, string fallbackName)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene(fallbackName, LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }
    }
}
