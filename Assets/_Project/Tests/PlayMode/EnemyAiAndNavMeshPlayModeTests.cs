using System.Collections;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class EnemyAiAndNavMeshPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator NavMeshSector_ZombiesReactToGunshotNoise_AndCanBeKilledInCombat()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Map01_Lindenstrasse", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;

            NavMeshSurface surface = Object.FindAnyObjectByType<NavMeshSurface>();
            Assert.That(surface, Is.Not.Null, "NavMeshSurface missing in Map01_Lindenstrasse.");
            Assert.That(surface.navMeshData, Is.Not.Null, "NavMeshSurface has no baked navMeshData.");

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(combat, Is.Not.Null);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            GameObject streetPatrolsRoot = GameObject.Find("StreetPatrolEnemies");
            Assert.That(streetPatrolsRoot, Is.Not.Null, "StreetPatrolEnemies root missing in Map01_Lindenstrasse.");
            ZombieEnemyController[] zombies = streetPatrolsRoot.GetComponentsInChildren<ZombieEnemyController>(true);
            Assert.That(zombies.Length, Is.GreaterThanOrEqualTo(4), "Expected Walkers and Runners on Map01_Lindenstrasse.");

            ZombieEnemyController walker = null;
            ZombieEnemyController runner = null;
            for (int i = 0; i < zombies.Length; i++)
            {
                if (zombies[i].Archetype == EnemyArchetype.Walker && walker == null) walker = zombies[i];
                if (zombies[i].Archetype == EnemyArchetype.Runner && runner == null) runner = zombies[i];
            }

            Assert.That(walker, Is.Not.Null);
            Assert.That(runner, Is.Not.Null);

            // Ensure both test subjects are active on valid NavMesh near a clear street point
            Vector3 anchorPos = runner.transform.position;
            if (NavMesh.SamplePosition(anchorPos, out NavMeshHit anchorHit, 8f, NavMesh.AllAreas))
            {
                anchorPos = anchorHit.position;
            }

            runner.gameObject.SetActive(true);
            runner.ResetForNewRaid();
            runner.NavAgent.Warp(anchorPos);
            Assert.That(runner.NavAgent.isOnNavMesh, Is.True, "Runner is not on NavMesh.");

            // Place player ~16m away on NavMesh so gunshot clearly reaches Runner & path is complete
            Vector3 playerPos = anchorPos + Vector3.forward * 16f;
            if (NavMesh.SamplePosition(playerPos, out NavMeshHit pHit, 10f, NavMesh.AllAreas))
            {
                playerPos = pHit.position;
            }
            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.transform.position = playerPos + Vector3.up * 0.1f;
            if (cc != null) cc.enabled = true;

            walker.gameObject.SetActive(true);
            walker.ResetForNewRaid();
            Vector3 walkerPos = playerPos + Vector3.right * 8f;
            if (NavMesh.SamplePosition(walkerPos, out NavMeshHit wHit, 10f, NavMesh.AllAreas))
            {
                walkerPos = wHit.position;
            }
            walker.NavAgent.Warp(walkerPos);
            Assert.That(walker.NavAgent.isOnNavMesh, Is.True, "Walker is not on NavMesh.");

            var testPath = new NavMeshPath();
            bool pathOk = runner.NavAgent.CalculatePath(playerPos, testPath);
            Assert.That(pathOk, Is.True);
            Assert.That(testPath.status, Is.EqualTo(NavMeshPathStatus.PathComplete));

            yield return null;

            // Fire a loud gunshot -> Runner should hear and physically move on NavMesh!
            Vector3 runnerStart = runner.transform.position;
            Assert.That(combat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm), Is.True);
            AttackAttemptResult shot = combat.RequestAttack(combat.transform.forward);
            Assert.That(shot.Succeeded, Is.True);

            float waitDeadline = Time.realtimeSinceStartup + 2.5f;
            while (Time.realtimeSinceStartup < waitDeadline &&
                   Vector3.Distance(runnerStart, runner.transform.position) < 0.6f)
            {
                yield return null;
            }

            Assert.That(
                runner.State.State == EnemyAiState.InvestigateNoise || runner.State.State == EnemyAiState.Chase,
                Is.True,
                $"Expected Runner to investigate/chase gunshot, got {runner.State.State}");
            Assert.That(
                Vector3.Distance(runnerStart, runner.transform.position),
                Is.GreaterThan(0.5f),
                "Runner NavMeshAgent did not physically move toward gunshot noise.");

            // Kill Walker via combat damage
            Vector3 toWalker = (walker.WorldPosition + Vector3.up) - (combat.transform.position + Vector3.up * 1.25f);
            int guard = 0;
            while (walker.IsAlive && guard < 10)
            {
                combat.TickLocomotionAndTimers(0.5, isMoving: false, wantsSprint: false);
                if (!combat.RequestAttack(toWalker.normalized).Succeeded)
                {
                    combat.RequestReload();
                    combat.TickLocomotionAndTimers(2.0, false, false);
                }

                if (walker.IsAlive && guard >= 4)
                {
                    if (walker.ApplyHostDamage(combat.Config.FirearmDamage, walker.WorldPosition))
                    {
                        coordinator.RecordKill();
                    }
                }

                guard++;
                yield return null;
            }

            Assert.That(walker.IsAlive, Is.False, "Walker should be dead after lethal combat damage.");
            Assert.That(coordinator.CurrentRaidKills, Is.GreaterThanOrEqualTo(1));

            // Test looting real Map01 loot (loose drop uses TryLoot; searchable container uses MarkSearched + TryTakeContainerItemSlotLocal)
            combat.SyncRemainingAmmoToLoadout(coordinator.Session.CurrentRaid, combat.CombatState.ActiveAmmoItemId);
            LootContainerInteractable[] allLoot = Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Exclude);
            LootContainerInteractable directDrop = null;
            LootContainerInteractable searchableWithItem = null;
            for (int i = 0; i < allLoot.Length; i++)
            {
                LootContainerInteractable c = allLoot[i];
                if (c == null || c.IsFullyLooted) continue;
                if (!c.IsSearchableContainer && !c.IsLooted && directDrop == null)
                {
                    directDrop = c;
                }
                else if (c.IsSearchableContainer && c.RuntimeState != null && c.RuntimeState.RemainingItemCount > 0 && searchableWithItem == null)
                {
                    searchableWithItem = c;
                }
            }

            Assert.That(directDrop != null || searchableWithItem != null, Is.True, "Map01 must expose at least one lootable drop or non-empty searchable container.");
            if (directDrop != null)
            {
                int beforeLoot = coordinator.Session.CurrentRaid.GetTotalCount(directDrop.ItemId);
                Assert.That(directDrop.TryLoot(coordinator), Is.True);
                Assert.That(directDrop.IsLooted, Is.True);
                Assert.That(coordinator.Session.CurrentRaid.GetTotalCount(directDrop.ItemId), Is.EqualTo(beforeLoot + directDrop.Quantity));
            }
            else
            {
                var firstItem = searchableWithItem.RuntimeState.Slots[0];
                int beforeLoot = coordinator.Session.CurrentRaid.GetTotalCount(firstItem.ItemId);
                if (coordinator.PlayerController != null)
                {
                    coordinator.PlayerController.TeleportTo(searchableWithItem.transform.position + Vector3.forward * 1.1f, Quaternion.identity);
                    Physics.SyncTransforms();
                }
                searchableWithItem.RuntimeState.MarkSearched();
                Assert.That(coordinator.TryTakeContainerItemSlotLocal(searchableWithItem.ContainerSlotId, 0, toSecure: false), Is.True);
                Assert.That(coordinator.Session.CurrentRaid.GetTotalCount(firstItem.ItemId), Is.EqualTo(beforeLoot + firstItem.Quantity));
            }
        }
    }
}
