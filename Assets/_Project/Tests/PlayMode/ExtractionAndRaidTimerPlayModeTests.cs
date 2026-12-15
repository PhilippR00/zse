using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class ExtractionAndRaidTimerPlayModeTests
    {
        private const string BootstrapScenePath = "Assets/_Project/Scenes/Greybox_Bootstrap.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator EndToEnd_QuietAndLoudExtraction_Abort_ZombieAttraction_AndMiaTimer()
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

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            RaidHudController raidHud = Object.FindAnyObjectByType<RaidHudController>();
            ExtractionZoneBehaviour[] zones = Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsSortMode.None);

            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            Assert.That(raidHud, Is.Not.Null);
            Assert.That(zones.Length, Is.EqualTo(2), "Expected both Quiet and Loud extraction zones in arena.");

            ExtractionZoneBehaviour quietZone = null;
            ExtractionZoneBehaviour loudZone = null;
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i].ZoneType == ExtractionZoneType.QuietEdge) quietZone = zones[i];
                if (zones[i].ZoneType == ExtractionZoneType.LoudEarly) loudZone = zones[i];
            }

            Assert.That(quietZone, Is.Not.Null);
            Assert.That(loudZone, Is.Not.Null);

            // Start Raid 1
            Assert.That(coordinator.RequestStartRaid(new LoadoutSelection(true, true, 24, putAntidoteInSecureContainer: false)), Is.True);
            yield return null;

            // 1) Enter Quiet Edge Exfil -> progress advances with 0 alarm pulses, then leaving aborts
            TeleportPlayer(player, quietZone.transform.position + Vector3.up);
            coordinator.TickExtractionAndRaidTimer(0.1);
            coordinator.TickExtractionAndRaidTimer(3.0);
            yield return null;

            Assert.That(coordinator.Extraction.IsExtracting, Is.True);
            Assert.That(coordinator.Extraction.AlarmPulsesEmitted, Is.EqualTo(0));
            Assert.That(raidHud.IsExtractionVisible, Is.True);

            // Leave zone -> aborted
            TeleportPlayer(player, new Vector3(0f, 1f, -22f));
            coordinator.TickExtractionAndRaidTimer(0.1);
            yield return null;
            Assert.That(coordinator.Extraction.IsExtracting, Is.False);
            Assert.That(raidHud.IsExtractionVisible, Is.False);

            // 2) Enter Loud Early Exfil -> emits LoudExtractionAlarm & attracts nearby NavMesh zombie!
            ZombieEnemyController nearestZombie = FindNearestZombie(loudZone.transform.position);
            Assert.That(nearestZombie, Is.Not.Null);
            Vector3 zombieStart = nearestZombie.transform.position;

            TeleportPlayer(player, loudZone.transform.position + Vector3.up);
            coordinator.TickExtractionAndRaidTimer(0.1);
            yield return null;

            Assert.That(coordinator.Extraction.IsExtracting, Is.True);
            Assert.That(coordinator.Extraction.AlarmPulsesEmitted, Is.GreaterThanOrEqualTo(1));
            Assert.That(coordinator.NoiseBus.TryGetLatest(out NoiseEvent alarmEvt), Is.True);
            Assert.That(alarmEvt.SourceType, Is.EqualTo(NoiseSourceType.LoudExtractionAlarm));

            // Wait briefly for NavMesh zombie to physically move toward the loud exfil alarm
            float deadline = Time.realtimeSinceStartup + 2.0f;
            while (Time.realtimeSinceStartup < deadline &&
                   Vector3.Distance(zombieStart, nearestZombie.transform.position) < 0.4f)
            {
                yield return null;
            }

            Assert.That(
                Vector3.Distance(zombieStart, nearestZombie.transform.position),
                Is.GreaterThan(0.35f),
                "Loud extraction alarm did not pull nearby NavMesh zombie toward the zone.");

            // Infect player and complete loud extraction -> ExtractedInfected -> Hub Treatment
            coordinator.Infection.ForceInfect();
            RaidTimerUpdateResult exfilDone = coordinator.TickExtractionAndRaidTimer(coordinator.Extraction.Config.LoudExtraction.CountdownSeconds + 0.5);
            yield return null;

            Assert.That(exfilDone, Is.EqualTo(RaidTimerUpdateResult.Extracted));
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(coordinator.Session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.ExtractedInfected));
            Assert.That(coordinator.RequestReturnToHub(), Is.True);
            Assert.That(coordinator.RequestHubTreatment(), Is.True);

            // 3) Start Raid 2 -> expire Raid Timer -> MIA death
            Assert.That(coordinator.RequestStartRaid(new LoadoutSelection(true, false, 0, false)), Is.True);
            yield return null;

            RaidTimerUpdateResult miaRes = coordinator.TickExtractionAndRaidTimer(coordinator.Extraction.Config.RaidDurationSeconds + 1.0);
            yield return null;

            Assert.That(miaRes, Is.EqualTo(RaidTimerUpdateResult.ExpiredMia));
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(coordinator.Session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.DiedMia));
        }

        private static void TeleportPlayer(ThirdPersonCapsuleController player, Vector3 pos)
        {
            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.transform.position = pos;
            if (cc != null) cc.enabled = true;
        }

        private static ZombieEnemyController FindNearestZombie(Vector3 targetPos)
        {
            ZombieEnemyController[] all = Object.FindObjectsByType<ZombieEnemyController>(FindObjectsSortMode.None);
            ZombieEnemyController best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == null || !all[i].IsAlive) continue;
                float d = Vector3.Distance(targetPos, all[i].transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = all[i];
                }
            }

            return best;
        }
    }
}
