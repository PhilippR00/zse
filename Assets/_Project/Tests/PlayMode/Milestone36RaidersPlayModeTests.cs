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
            Array.Sort(sceneRaiders, (a, b) => string.CompareOrdinal(a.name, b.name));

            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            yield return null;

            GameObject streetPatrolsRoot = GameObject.Find("StreetPatrolEnemies");
            Assert.That(streetPatrolsRoot, Is.Not.Null, "Map01_Lindenstrasse must have StreetPatrolEnemies root.");
            ZombieEnemyController[] streetZombies = streetPatrolsRoot.GetComponentsInChildren<ZombieEnemyController>(true);
            Assert.That(streetZombies.Length, Is.GreaterThanOrEqualTo(2));
            Array.Sort(streetZombies, (a, b) => string.CompareOrdinal(a.name, b.name));

            RaiderEnemyController raider = sceneRaiders[0];
            for (int i = 1; i < sceneRaiders.Length; i++)
            {
                sceneRaiders[i].gameObject.SetActive(false);
            }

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

            // Pick a deterministic open outdoor arenaCenter + unobstructed 8m sightline on NavMesh
            // (deactivating actors temporarily so Physics.Linecast tests only static world geometry).
            raider.gameObject.SetActive(false);
            zombieNear.gameObject.SetActive(false);
            zombieListener.gameObject.SetActive(false);
            Physics.SyncTransforms();

            Vector3 arenaCenter = raider.transform.position;
            Vector3 clearDir = Vector3.forward;
            Vector3 nearPos = arenaCenter + Vector3.forward * 8.0f;
            bool foundClearArena = false;

            Vector3[] candidateCenters = new Vector3[sceneRaiders.Length + streetZombies.Length];
            for (int i = 0; i < sceneRaiders.Length; i++)
            {
                candidateCenters[i] = sceneRaiders[i].transform.position;
            }
            for (int i = 0; i < streetZombies.Length; i++)
            {
                candidateCenters[sceneRaiders.Length + i] = streetZombies[i].transform.position;
            }

            for (int c = 0; c < candidateCenters.Length && !foundClearArena; c++)
            {
                if (!NavMesh.SamplePosition(candidateCenters[c], out NavMeshHit cHit, 6.0f, NavMesh.AllAreas))
                {
                    continue;
                }

                Vector3 candCenter = cHit.position;
                // Require an open outdoor position (no ceiling/roof directly overhead).
                if (Physics.Raycast(candCenter + Vector3.up * 1.2f, Vector3.up, 15.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                for (int deg = 0; deg < 360; deg += 30)
                {
                    Vector3 dir = Quaternion.Euler(0f, deg, 0f) * Vector3.forward;
                    Vector3 probe = candCenter + dir * 8.0f;
                    if (!NavMesh.SamplePosition(probe, out NavMeshHit nh, 2.5f, NavMesh.AllAreas))
                    {
                        continue;
                    }

                    if (Mathf.Abs(nh.position.y - candCenter.y) > 1.25f)
                    {
                        continue;
                    }

                    if (Physics.Raycast(nh.position + Vector3.up * 1.2f, Vector3.up, 15.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        continue;
                    }

                    Vector3 flat = nh.position - candCenter;
                    flat.y = 0f;
                    if (flat.sqrMagnitude < 25.0f)
                    {
                        continue;
                    }

                    if (NavMesh.Raycast(candCenter, nh.position, out _, NavMesh.AllAreas))
                    {
                        continue;
                    }

                    Vector3 fromEye = candCenter + Vector3.up * 1.45f;
                    Vector3 toBody = nh.position + Vector3.up * 1.15f;
                    Vector3 fromChest = candCenter + Vector3.up * 1.10f;
                    Vector3 toChest = nh.position + Vector3.up * 1.00f;
                    if (!Physics.Linecast(fromEye, toBody, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                        !Physics.Linecast(fromChest, toChest, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        arenaCenter = candCenter;
                        clearDir = flat.normalized;
                        nearPos = nh.position;
                        foundClearArena = true;
                        break;
                    }
                }
            }

            Assert.That(foundClearArena, Is.True, "Map01_Lindenstrasse must provide a deterministic open outdoor NavMesh sightline for 3-faction combat.");

            // Park player safely behind Raider (outside Raider sight range, inside responsive AI LOD).
            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.transform.position = arenaCenter - clearDir * 55f + Vector3.up * 1.0f;
            if (cc != null) cc.enabled = true;

            raider.gameObject.SetActive(true);
            raider.ConfigureRaider(2901, useRandomStyle: false, explicitStyle: RaiderCombatStyle.FirearmLoud);
            raider.ResetForNewRaid(9991);
            if (raider.NavAgent != null)
            {
                if (!raider.NavAgent.enabled)
                {
                    raider.transform.position = arenaCenter;
                    raider.NavAgent.enabled = true;
                }
                raider.NavAgent.Warp(arenaCenter);
                raider.NavAgent.ResetPath();
            }
            raider.transform.rotation = Quaternion.LookRotation(clearDir);

            zombieNear.gameObject.SetActive(true);
            zombieNear.ResetForNewRaid();
            if (zombieNear.NavAgent != null)
            {
                if (!zombieNear.NavAgent.enabled)
                {
                    zombieNear.transform.position = nearPos;
                    zombieNear.NavAgent.enabled = true;
                }
                zombieNear.NavAgent.Warp(nearPos);
                zombieNear.NavAgent.ResetPath();
            }
            zombieNear.transform.rotation = Quaternion.LookRotation(-clearDir);

            Vector3 sideDir = Vector3.Cross(Vector3.up, clearDir).normalized;
            Vector3 listenerPos = arenaCenter + sideDir * 20f;
            if (NavMesh.SamplePosition(listenerPos, out NavMeshHit zlHit, 10f, NavMesh.AllAreas)) listenerPos = zlHit.position;
            zombieListener.gameObject.SetActive(true);
            zombieListener.ResetForNewRaid();
            if (zombieListener.NavAgent != null)
            {
                if (!zombieListener.NavAgent.enabled)
                {
                    zombieListener.transform.position = listenerPos;
                    zombieListener.NavAgent.enabled = true;
                }
                zombieListener.NavAgent.Warp(listenerPos);
                zombieListener.NavAgent.ResetPath();
            }
            zombieListener.transform.rotation = Quaternion.LookRotation(sideDir);

            Physics.SyncTransforms();
            coordinator.RefreshSceneCaches();
            yield return null;

            int nearHpBefore = zombieNear.State.CurrentHp;
            bool sawRaiderGunshotNoise = false;
            bool listenerReacted = false;

            float deadline = Time.realtimeSinceStartup + 5.0f;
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
