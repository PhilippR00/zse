using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class LivingWorldPhase1PlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        private static IEnumerator LoadMap01()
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
            yield return null;
        }

        [UnityTest]
        public IEnumerator ZombieAndRaider_FreeRoamAwayFromHomePosition_InIdlePatrol()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            RaiderEnemyController raider = FindLivingRaider(coordinator.ActiveRaiders);
            Assert.That(raider, Is.Not.Null, "Expected at least one living raider on Map01.");

            ZombieEnemyController zombie = FindLivingCalmZombieFarFrom(
                coordinator.ActiveZombies,
                player.transform.position,
                25f,
                raider.transform.position,
                60f);
            Assert.That(zombie, Is.Not.Null, "Expected at least one living zombie >= 60m away from raider and >= 25m from player on Map01.");

            // Isolate test to just this single zombie & raider so 3-faction combat never interrupts Patrol.
            for (int i = 0; i < coordinator.ActiveZombies.Count; i++)
            {
                ZombieEnemyController other = coordinator.ActiveZombies[i];
                if (other != null && other != zombie)
                {
                    other.gameObject.SetActive(false);
                }
            }

            for (int i = 0; i < coordinator.ActiveRaiders.Count; i++)
            {
                RaiderEnemyController otherR = coordinator.ActiveRaiders[i];
                if (otherR != null && otherR != raider)
                {
                    otherR.gameObject.SetActive(false);
                }
            }

            // Push player to the farthest map corner from both zombie and raider so neither detects the player.
            Vector3 farCorner = PickFarthestMapCorner(zombie.transform.position, raider.transform.position, player.transform.position.y);
            TeleportPlayer(player, farCorner);
            coordinator.NoiseBus.Clear();

            var fastRoam = new RoamBehaviorConfig(
                enabled: true,
                roamRadiusMeters: 60f,
                minStepMeters: 10f,
                maxStepMeters: 22f,
                minPauseSeconds: 0f,
                maxPauseSeconds: 0.05f,
                reanchorAfterAlert: true,
                worldMinBoundMeters: 18f,
                worldMaxBoundMeters: 582f);

            LivingWorldConfig cfg = LivingWorldConfig.Default();
            zombie.ResetForNewRaid();
            if (zombie.NavAgent != null && !zombie.NavAgent.isOnNavMesh &&
                NavMesh.SamplePosition(zombie.transform.position, out NavMeshHit zNavHit, 10f, NavMesh.AllAreas))
            {
                zombie.NavAgent.Warp(zNavHit.position);
            }
            zombie.ConfigureLivingWorldProfile(fastRoam, cfg, isPooledOutdoorRoamer: false);
            raider.ResetForNewRaid(12345);
            if (raider.NavAgent != null && !raider.NavAgent.isOnNavMesh &&
                NavMesh.SamplePosition(raider.transform.position, out NavMeshHit rNavHit, 10f, NavMesh.AllAreas))
            {
                raider.NavAgent.Warp(rNavHit.position);
            }
            raider.ConfigureLivingWorldRoaming(fastRoam, cfg);
            coordinator.NoiseBus.Clear();

            Vector3 zombieStart = zombie.transform.position;
            Vector3 raiderStart = raider.transform.position;
            float zombieMaxDist = 0f;
            float raiderMaxDist = 0f;

            float simElapsed = 0f;
            float wallDeadline = Time.realtimeSinceStartup + 12.0f;
            while (simElapsed < 5.0f && Time.realtimeSinceStartup < wallDeadline && (zombieMaxDist < 0.8f || raiderMaxDist < 0.8f))
            {
                simElapsed += Time.deltaTime;
                if (zombie != null && zombie.IsAlive)
                {
                    float zd = Vector3.Distance(
                        new Vector3(zombieStart.x, 0f, zombieStart.z),
                        new Vector3(zombie.transform.position.x, 0f, zombie.transform.position.z));
                    if (zd > zombieMaxDist) zombieMaxDist = zd;
                }

                if (raider != null && raider.IsAlive)
                {
                    float rd = Vector3.Distance(
                        new Vector3(raiderStart.x, 0f, raiderStart.z),
                        new Vector3(raider.transform.position.x, 0f, raider.transform.position.z));
                    if (rd > raiderMaxDist) raiderMaxDist = rd;
                }

                yield return null;
            }

            Assert.That(zombie.State.State, Is.EqualTo(EnemyAiState.IdlePatrol), "Zombie should remain in IdlePatrol while roaming.");
            Assert.That(zombieMaxDist, Is.GreaterThan(0.8f), $"Zombie did not roam away from HomePosition (moved {zombieMaxDist:F2}m).");
            Assert.That(raider.State.State, Is.EqualTo(RaiderAiState.Patrol), "Raider should remain in Patrol while roaming.");
            Assert.That(raiderMaxDist, Is.GreaterThan(0.8f), $"Raider did not roam away from HomePosition (moved {raiderMaxDist:F2}m).");
        }

        [UnityTest]
        public IEnumerator ZombieHerding_AlertingOneZombie_PullsNearbyNeighborIntoChase()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            LargeMapWorldRuntime largeMap = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(largeMap, Is.Not.Null);
            Assert.That(largeMap.WalkerPrefab, Is.Not.Null);

            Vector3 anchor = player.transform.position + player.transform.forward * 12f;
            if (!NavMesh.SamplePosition(anchor, out NavMeshHit anchorHit, 18f, NavMesh.AllAreas))
            {
                Assert.Fail("Could not sample open NavMesh spot near player spawn for herding test.");
            }

            Vector3 posA = anchorHit.position;
            Vector3 toPlayer = (player.transform.position - posA);
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.01f) toPlayer = Vector3.back;
            toPlayer.Normalize();

            Vector3 side = Vector3.Cross(Vector3.up, toPlayer).normalized;
            Vector3 posB = posA + side * 8.0f;
            if (NavMesh.SamplePosition(posB, out NavMeshHit bHit, 8f, NavMesh.AllAreas))
            {
                posB = bHit.position;
            }

            // Place player 6m directly in front of zombie A.
            Vector3 stagedPlayerPos = posA + toPlayer * 6.0f;
            if (NavMesh.SamplePosition(stagedPlayerPos, out NavMeshHit pHit, 6f, NavMesh.AllAreas))
            {
                stagedPlayerPos = pHit.position;
            }
            TeleportPlayer(player, stagedPlayerPos + Vector3.up * 0.2f);
            coordinator.NoiseBus.Clear();

            var calmRoam = new RoamBehaviorConfig(
                enabled: false,
                roamRadiusMeters: 20f,
                minStepMeters: 5f,
                maxStepMeters: 10f,
                minPauseSeconds: 5f,
                maxPauseSeconds: 8f,
                reanchorAfterAlert: true,
                worldMinBoundMeters: 18f,
                worldMaxBoundMeters: 582f);
            LivingWorldConfig cfg = LivingWorldConfig.Default();

            GameObject goA = Object.Instantiate(largeMap.WalkerPrefab, posA, Quaternion.LookRotation(toPlayer, Vector3.up));
            GameObject goB = Object.Instantiate(largeMap.WalkerPrefab, posB, Quaternion.LookRotation(-toPlayer, Vector3.up));
            ZombieEnemyController zombieA = goA.GetComponent<ZombieEnemyController>();
            ZombieEnemyController zombieB = goB.GetComponent<ZombieEnemyController>();
            Assert.That(zombieA, Is.Not.Null);
            Assert.That(zombieB, Is.Not.Null);

            try
            {
                zombieA.ConfigureDynamicEnemyId(49001);
                zombieB.ConfigureDynamicEnemyId(49002);
                zombieA.ConfigureLivingWorldProfile(calmRoam, cfg, isPooledOutdoorRoamer: false);
                zombieB.ConfigureLivingWorldProfile(calmRoam, cfg, isPooledOutdoorRoamer: false);
                coordinator.RegisterDynamicZombie(zombieA);
                coordinator.RegisterDynamicZombie(zombieB);

                // Ensure zombie B starts completely calm facing away from the player.
                Assert.That(zombieA.State.State, Is.EqualTo(EnemyAiState.IdlePatrol));
                Assert.That(zombieB.State.State, Is.EqualTo(EnemyAiState.IdlePatrol));

                float deadline = Time.realtimeSinceStartup + 2.5f;
                while (Time.realtimeSinceStartup < deadline &&
                       (!zombieA.IsChasingOrAttacking || !zombieB.IsChasingOrAttacking))
                {
                    yield return null;
                }

                Assert.That(zombieA.IsChasingOrAttacking, Is.True, "Zombie A should detect player and enter Chase/Attack.");
                Assert.That(zombieB.IsChasingOrAttacking, Is.True,
                    $"Zombie B (8m away, facing away) should be pulled into Chase by herding (state={zombieB.State.State}).");
            }
            finally
            {
                coordinator.UnregisterDynamicZombie(zombieA);
                coordinator.UnregisterDynamicZombie(zombieB);
                Object.Destroy(goA);
                Object.Destroy(goB);
            }
        }

        [UnityTest]
        public IEnumerator Map01_LivingWorldDirector_PopulatesHighDensityOutdoorHordesHousesAndExfils()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            LargeMapWorldRuntime largeMap = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(largeMap, Is.Not.Null);
            Assert.That(largeMap.ActiveLivingWorldConfig, Is.Not.Null);
            Assert.That(largeMap.ActiveLivingWorldConfig.Enabled, Is.True);
            Assert.That(largeMap.DiscoveredResidentialZoneCount, Is.GreaterThanOrEqualTo(40),
                $"Expected residential archetype houses under WalkableNeighborhood to be discovered (found {largeMap.DiscoveredResidentialZoneCount}).");

            // Tick several outdoor evaluation intervals so the living-world ring ramps toward target density.
            for (int i = 0; i < 6; i++)
            {
                largeMap.TickHost(2.6f, player.transform.position, coordinator);
                yield return null;
            }

            int livingActiveCount = CountLivingActiveZombies(coordinator.ActiveZombies);
            Assert.That(livingActiveCount, Is.GreaterThanOrEqualTo(30),
                $"Expected high active zombie density (>= 30) on Map01, got {livingActiveCount} (total registered={coordinator.ActiveZombies.Count}).");
            Assert.That(largeMap.ActiveOutdoorRoamerCount, Is.GreaterThan(0),
                "Expected outdoor roamer ring to spawn active roamers on Map01.");

            // Move near a deterministic ExtractionZoneBehaviour to guarantee exfil guard streaming activates.
            ExtractionZoneBehaviour[] exfils = Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            Assert.That(exfils.Length, Is.GreaterThanOrEqualTo(1));
            System.Array.Sort(exfils, (a, b) => string.CompareOrdinal(a.gameObject.name, b.gameObject.name));
            ExtractionZoneBehaviour targetExfil = exfils[0];
            TeleportPlayer(player, targetExfil.transform.position + Vector3.up * 0.5f);
            largeMap.TickHost(0.6f, player.transform.position, coordinator);
            yield return null;

            Assert.That(largeMap.ActiveExfilGuardCount, Is.GreaterThan(0),
                "Expected exfil guard belt to materialize when player approaches an extraction zone.");
        }

        [UnityTest]
        public IEnumerator LoudExtraction_20sCountdown_130mAlarm_AndTriggersSurgeWaves()
        {
            yield return LoadMap01();

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            LargeMapWorldRuntime largeMap = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(largeMap, Is.Not.Null);

            ExtractionZoneConfig loudCfg = coordinator.Extraction.Config.LoudExtraction;
            Assert.That(loudCfg.CountdownSeconds, Is.EqualTo(20.0).Within(0.001));
            Assert.That(loudCfg.AlarmNoiseRadiusMeters, Is.GreaterThanOrEqualTo(110f));

            ExtractionZoneBehaviour loudZone = null;
            ExtractionZoneBehaviour[] zones = Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] != null && zones[i].ZoneType == ExtractionZoneType.LoudEarly)
                {
                    loudZone = zones[i];
                    break;
                }
            }

            Assert.That(loudZone, Is.Not.Null, "Map01_Lindenstrasse must contain a LoudEarly extraction zone.");
            TeleportPlayer(player, loudZone.transform.position + Vector3.up * 0.5f);

            int initialSurgeWaves = largeMap.SpawnedExfilSurgeWaves;
            RaidTimerUpdateResult r0 = coordinator.TickExtractionAndRaidTimer(0.1);
            Assert.That(r0, Is.EqualTo(RaidTimerUpdateResult.Running));
            Assert.That(coordinator.Extraction.IsExtracting, Is.True);
            Assert.That(coordinator.Extraction.AlarmPulsesEmitted, Is.GreaterThanOrEqualTo(1));
            Assert.That(coordinator.NoiseBus.TryGetLatest(out NoiseEvent alarmEvt), Is.True);
            Assert.That(alarmEvt.SourceType, Is.EqualTo(NoiseSourceType.LoudExtractionAlarm));
            Assert.That(alarmEvt.RadiusMeters, Is.GreaterThanOrEqualTo(110f));

            // Advance past wave 0 (t=2s), wave 1 (t=8s), and wave 2 (t=14s) without completing the 20s countdown.
            coordinator.TickExtractionAndRaidTimer(2.4);
            yield return null;
            Assert.That(largeMap.SpawnedExfilSurgeWaves, Is.GreaterThanOrEqualTo(initialSurgeWaves + 1),
                "Wave 0 siren surge should trigger around t=2s.");

            coordinator.TickExtractionAndRaidTimer(6.0);
            yield return null;
            coordinator.TickExtractionAndRaidTimer(6.0);
            yield return null;

            Assert.That(largeMap.SpawnedExfilSurgeWaves, Is.GreaterThanOrEqualTo(initialSurgeWaves + 3),
                $"Expected all 3 siren surge waves across t=2/8/14s (got {largeMap.SpawnedExfilSurgeWaves}).");
            Assert.That(coordinator.Extraction.IsExtracting, Is.True, "Player should still be inside the 20s loud countdown at t=14.5s.");

            int chasingCount = 0;
            for (int i = 0; i < coordinator.ActiveZombies.Count; i++)
            {
                ZombieEnemyController z = coordinator.ActiveZombies[i];
                if (z != null && z.gameObject.activeInHierarchy && z.IsAlive && z.IsChasingOrAttacking)
                {
                    chasingCount++;
                }
            }

            Assert.That(chasingCount, Is.GreaterThan(0), "Loud exfil surge should pull spawned zombies into Chase toward the exfil.");
        }

        private static ZombieEnemyController FindLivingCalmZombieFarFrom(
            IReadOnlyList<ZombieEnemyController> zombies,
            Vector3 playerPos,
            float minDistMeters,
            Vector3? raiderPos = null,
            float minRaiderDistMeters = 0f)
        {
            float minSq = minDistMeters * minDistMeters;
            float minRaiderSq = minRaiderDistMeters * minRaiderDistMeters;
            for (int i = 0; i < zombies.Count; i++)
            {
                ZombieEnemyController z = zombies[i];
                if (z == null || !z.gameObject.activeInHierarchy || !z.IsAlive || z.NavAgent == null || !z.NavAgent.enabled)
                {
                    continue;
                }

                Vector3 d = z.transform.position - playerPos;
                if (d.x * d.x + d.z * d.z < minSq)
                {
                    continue;
                }

                if (raiderPos.HasValue && minRaiderDistMeters > 0f)
                {
                    Vector3 dr = z.transform.position - raiderPos.Value;
                    if (dr.x * dr.x + dr.z * dr.z < minRaiderSq)
                    {
                        continue;
                    }
                }

                return z;
            }

            return null;
        }

        private static Vector3 PickFarthestMapCorner(Vector3 posA, Vector3 posB, float y)
        {
            Vector3[] corners =
            {
                new Vector3(30f, y, 30f),
                new Vector3(570f, y, 30f),
                new Vector3(30f, y, 570f),
                new Vector3(570f, y, 570f)
            };

            Vector3 best = corners[3];
            float bestMinDistSq = -1f;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 c = corners[i];
                float da = (c.x - posA.x) * (c.x - posA.x) + (c.z - posA.z) * (c.z - posA.z);
                float db = (c.x - posB.x) * (c.x - posB.x) + (c.z - posB.z) * (c.z - posB.z);
                float minD = Mathf.Min(da, db);
                if (minD > bestMinDistSq)
                {
                    bestMinDistSq = minD;
                    best = c;
                }
            }

            return best;
        }

        private static RaiderEnemyController FindLivingRaider(IReadOnlyList<RaiderEnemyController> raiders)
        {
            for (int i = 0; i < raiders.Count; i++)
            {
                RaiderEnemyController r = raiders[i];
                if (r != null && r.gameObject.activeInHierarchy && r.IsAlive && r.NavAgent != null && r.NavAgent.enabled)
                {
                    return r;
                }
            }

            return null;
        }

        private static int CountLivingActiveZombies(IReadOnlyList<ZombieEnemyController> zombies)
        {
            int count = 0;
            for (int i = 0; i < zombies.Count; i++)
            {
                ZombieEnemyController z = zombies[i];
                if (z != null && z.gameObject.activeInHierarchy && z.IsAlive)
                {
                    count++;
                }
            }

            return count;
        }

        private static void TeleportPlayer(ThirdPersonCapsuleController player, Vector3 pos)
        {
            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.transform.position = pos;
            if (cc != null) cc.enabled = true;
        }
    }
}
