using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class RuntimeAuditRegressionTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [Test]
        public void JsonConfigLoader_HandlesNullAssetsSafelyWithAlignedDefaults()
        {
            Assert.That(JsonConfigLoader.LoadItemsAndLoadouts(null).ItemsById.Count, Is.GreaterThanOrEqualTo(12));
            Assert.That(JsonConfigLoader.LoadCombatAndNoise(null).SprintStaminaPerSecond, Is.EqualTo(15.0f).Within(0.01f));
            Assert.That(JsonConfigLoader.LoadEnemies(null).Walker.MaxHp, Is.EqualTo(95));
            Assert.That(JsonConfigLoader.LoadInfection(null).InfectionTimerSeconds, Is.EqualTo(420.0));
            Assert.That(JsonConfigLoader.LoadExtraction(null).RaidDurationSeconds, Is.EqualTo(1500.0));
            Assert.That(JsonConfigLoader.LoadAtmosphere(null).NightSightMultiplierFlashlightOn, Is.EqualTo(1.15f).Within(0.01f));
            Assert.That(JsonConfigLoader.LoadSectorCatalog(null).Sectors.Count, Is.EqualTo(6));
            Assert.That(JsonConfigLoader.LoadSurvival(null).MaxHunger, Is.EqualTo(100.0f));
            Assert.That(JsonConfigLoader.LoadTraderCatalog(null).Traders.Count, Is.EqualTo(3));
            Assert.That(JsonConfigLoader.LoadBunkerAndCrafting(null).Stations.Count, Is.EqualTo(3));
            Assert.That(JsonConfigLoader.LoadCrewAndSkills(null).Skills.Count, Is.EqualTo(44));
        }

        [UnityTest]
        public IEnumerator DynamicPoiZombies_ReceiveUniqueSimulationEntityIdsAndRegisterWithCoordinator()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map01_Lindenstrasse", LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coordinator, Is.Not.Null);

            GameObject pharmacy = GameObject.Find("Environment/Compiled_building_linden_apotheke");
            Assert.That(pharmacy, Is.Not.Null);
            BuildingEnemySpawnZone spawner = pharmacy.GetComponent<BuildingEnemySpawnZone>();
            Assert.That(spawner, Is.Not.Null);

            int spawned = spawner.RespawnForNewRaid(explicitSeed: 424242);
            yield return null;

            Assert.That(spawned, Is.GreaterThanOrEqualTo(1));
            var seenIds = new HashSet<int>();
            for (int i = 0; i < spawner.SpawnedEnemies.Count; i++)
            {
                ZombieEnemyController z = spawner.SpawnedEnemies[i];
                Assert.That(z, Is.Not.Null);
                Assert.That(z.State, Is.Not.Null);
                Assert.That(z.State.EnemyId, Is.EqualTo(z.EnemyId), "Dynamic zombie simulation EnemyId must match configured EnemyId.");
                Assert.That(seenIds.Add(z.State.EnemyId), Is.True, $"Duplicate dynamic zombie EnemyId {z.State.EnemyId} detected.");

                bool registeredInCoordinator = false;
                for (int j = 0; j < coordinator.ActiveZombies.Count; j++)
                {
                    if (coordinator.ActiveZombies[j] == z)
                    {
                        registeredInCoordinator = true;
                        break;
                    }
                }

                Assert.That(registeredInCoordinator, Is.True, $"Dynamic POI zombie '{z.name}' must be registered in RaidGameCoordinator.ActiveZombies.");
            }
        }
    }
}
