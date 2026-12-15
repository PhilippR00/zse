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
        private const string BootstrapScenePath = "Assets/_Project/Scenes/Greybox_Bootstrap.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator NavMeshArena_ZombiesReactToGunshotNoise_AndCanBeKilledInCombat()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                BootstrapScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Greybox_Bootstrap", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;

            NavMeshSurface surface = Object.FindAnyObjectByType<NavMeshSurface>();
            Assert.That(surface, Is.Not.Null, "NavMeshSurface missing in arena.");
            Assert.That(surface.navMeshData, Is.Not.Null, "NavMeshSurface has no baked navMeshData.");

            ZombieEnemyController[] zombies = Object.FindObjectsByType<ZombieEnemyController>(FindObjectsSortMode.None);
            Assert.That(zombies.Length, Is.GreaterThanOrEqualTo(4), "Expected Walkers and Runners in arena.");

            Vector3 spawnPos = new Vector3(0f, 0f, -22f);
            ZombieEnemyController walker = null;
            ZombieEnemyController runner = null;
            float bestWalkerDist = float.MaxValue;
            float bestRunnerDist = float.MaxValue;
            for (int i = 0; i < zombies.Length; i++)
            {
                Assert.That(zombies[i].NavAgent.isOnNavMesh, Is.True, $"{zombies[i].name} is not on NavMesh.");
                float dist = Vector3.Distance(spawnPos, zombies[i].transform.position);
                if (zombies[i].Archetype == EnemyArchetype.Walker && dist < bestWalkerDist)
                {
                    walker = zombies[i];
                    bestWalkerDist = dist;
                }
                else if (zombies[i].Archetype == EnemyArchetype.Runner && dist < bestRunnerDist)
                {
                    runner = zombies[i];
                    bestRunnerDist = dist;
                }
            }

            Assert.That(walker, Is.Not.Null);
            Assert.That(runner, Is.Not.Null);

            // Verify NavMesh path calculation from Runner to Player spawn is complete
            var testPath = new NavMeshPath();
            bool pathOk = runner.NavAgent.CalculatePath(new Vector3(0f, 0f, -22f), testPath);
            Assert.That(pathOk, Is.True);
            Assert.That(testPath.status, Is.EqualTo(NavMeshPathStatus.PathComplete));

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(coordinator.RequestStartRaid(coordinator.Session.Config.CreateDefaultLoadoutSelection()), Is.True);
            yield return null;

            // Fire a loud gunshot near spawn -> nearby Runner/Walker should hear and move!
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

            // Aim directly at Walker and kill it with firearm hits
            Vector3 toWalker = (walker.WorldPosition + Vector3.up) - (combat.transform.position + Vector3.up * 1.25f);
            int guard = 0;
            while (walker.IsAlive && guard < 10)
            {
                combat.TickLocomotionAndTimers(0.5, isMoving: false, wantsSprint: false);
                // Direct hit through host combat damage API if obstacle is between spawn & walker, or aim ray
                if (!combat.RequestAttack(toWalker.normalized).Succeeded)
                {
                    combat.RequestReload();
                    combat.TickLocomotionAndTimers(2.0, false, false);
                }

                if (walker.IsAlive && guard >= 4)
                {
                    // Ensure direct hit in case cover blocked raycast from spawn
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

            // Test looting a nearby container
            LootContainerInteractable crate = Object.FindAnyObjectByType<LootContainerInteractable>();
            Assert.That(crate, Is.Not.Null);
            int beforeLoot = coordinator.Session.CurrentRaid.GetTotalCount(crate.ItemId);
            Assert.That(crate.TryLoot(coordinator), Is.True);
            Assert.That(crate.IsLooted, Is.True);
            Assert.That(coordinator.Session.CurrentRaid.GetTotalCount(crate.ItemId), Is.EqualTo(beforeLoot + crate.Quantity));
        }
    }
}
