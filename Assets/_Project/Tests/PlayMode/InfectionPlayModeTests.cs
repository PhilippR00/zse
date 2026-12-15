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
    public sealed class InfectionPlayModeTests
    {
        private const string BootstrapScenePath = "Assets/_Project/Scenes/Greybox_Bootstrap.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator InfectionLoop_RaidAntidoteCure_ZombificationDeath_AndHubTreatment_WorkEndToEnd()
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
            RaidHudController raidHud = Object.FindAnyObjectByType<RaidHudController>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(raidHud, Is.Not.Null);

            // 1) Raid 1: Bite -> Infected -> Antidote cures in raid -> Clean extraction
            Assert.That(coordinator.RequestStartRaid(new LoadoutSelection(true, true, 24, putAntidoteInSecureContainer: true)), Is.True);
            yield return null;

            coordinator.NotifyPlayerBitten(infectionChance: 1.0f, EnemyArchetype.Runner);
            yield return null;

            Assert.That(coordinator.Infection.IsInfected, Is.True);
            Assert.That(raidHud.IsInfectionAlertVisible, Is.True);

            Assert.That(coordinator.RequestUseAntidote(), Is.True);
            yield return null;

            Assert.That(coordinator.Infection.IsInfected, Is.False);
            Assert.That(raidHud.IsInfectionAlertVisible, Is.False);

            Assert.That(coordinator.RequestCompleteExtraction(), Is.True);
            Assert.That(coordinator.Session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.Extracted));
            Assert.That(coordinator.RequestReturnToHub(), Is.True);

            // 2) Raid 2: Bite without antidote -> Timer hits 0 -> Zombification Death
            Assert.That(coordinator.RequestStartRaid(new LoadoutSelection(true, true, 12, putAntidoteInSecureContainer: false)), Is.True);
            yield return null;

            coordinator.NotifyPlayerBitten(infectionChance: 1.0f, EnemyArchetype.Walker);
            Assert.That(coordinator.Infection.IsInfected, Is.True);

            bool zombified = coordinator.TickInfection(coordinator.Infection.Config.InfectionTimerSeconds + 2.0);
            yield return null;

            Assert.That(zombified, Is.True);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(coordinator.Session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.DiedZombified));
            Assert.That(coordinator.RequestReturnToHub(), Is.True);

            // 3) Raid 3: Bite -> Infected extraction -> Hub treatment clears quarantine
            Assert.That(coordinator.RequestStartRaid(new LoadoutSelection(true, false, 0, putAntidoteInSecureContainer: false)), Is.True);
            yield return null;

            coordinator.NotifyPlayerBitten(infectionChance: 1.0f, EnemyArchetype.Runner);
            Assert.That(coordinator.RequestCompleteExtraction(), Is.True);
            Assert.That(coordinator.Session.LastSummary.Outcome, Is.EqualTo(RaidOutcome.ExtractedInfected));
            Assert.That(coordinator.RequestReturnToHub(), Is.True);
            Assert.That(coordinator.Session.Profile.IsInfectedInHub, Is.True);

            // Blocked until treated
            Assert.That(coordinator.RequestStartRaid(new LoadoutSelection(false, false, 0, false)), Is.False);
            Assert.That(coordinator.RequestHubTreatment(), Is.True);
            Assert.That(coordinator.Session.Profile.IsInfectedInHub, Is.False);
            Assert.That(coordinator.RequestStartRaid(new LoadoutSelection(false, false, 0, false)), Is.True);
        }
    }
}
