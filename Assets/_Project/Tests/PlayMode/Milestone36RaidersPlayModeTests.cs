using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Scene & NavMesh PlayMode integration tests for Milestone 3.6 (Hostile Human Raiders & 3-Faction Sandbox):
    /// - Raider-vs-Player armor mitigation & bleed with 0% Zombie infection
    /// - True 3-faction NavMesh combat (FirearmLoud Raider attracts Zombies via Gunshot, fights Zombies, drops searchable loot)
    /// - Compiled sector integrity (Map01_Lindenstrasse & Map02_Altstadt)
    /// </summary>
    [TestFixture]
    public sealed class Milestone36RaidersPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator InRaid_RaiderHitOnPlayer_AppliesArmorMitigationAndBleed_NeverZombieInfection()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            PlayerCombatBridge combat = UnityEngine.Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);

            // End auto-started direct raid cleanly so we can hire Armor Specialist & start fresh raid with crew modifier active
            if (coordinator.CurrentPhase == GameLoopPhase.InRaid)
            {
                Assert.That(coordinator.RequestCompleteExtraction(isInfected: false), Is.True);
                Assert.That(coordinator.RequestReturnToHub(), Is.True);
            }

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

            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            yield return null;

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
                        clearDir = nh.position - arenaCenter;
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
            zombieListener.transform.rotation = Quaternion.LookRotation(sideDir);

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
            Assert.That(listenerReacted, Is.True, "Distant Zombie facing away must hear the Raider's Gunshot and switch out of IdlePatrol!");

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
            Assert.That(droppedPouch, Is.Not.Null, "Dropped Raider loot container should be labeled 'Plünderer-*'.");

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
