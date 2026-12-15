using System.Collections;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class HubRaidSceneTests
    {
        private const string BootstrapScenePath = "Assets/_Project/Scenes/Greybox_Bootstrap.unity";

        [TearDown]
        public void TearDown()
        {
            NetworkManager nm = Object.FindAnyObjectByType<NetworkManager>();
            if (nm != null && nm.IsListening)
            {
                nm.Shutdown();
            }
        }

        [UnityTest]
        public IEnumerator GreyboxScene_RaidCoordinator_StartsInHubAndTransitionsThroughRaidLifecycle()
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
            HubOverlayController overlay = Object.FindAnyObjectByType<HubOverlayController>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();

            Assert.That(coordinator, Is.Not.Null, "RaidGameCoordinator missing in Greybox_Bootstrap.");
            Assert.That(overlay, Is.Not.Null, "HubOverlayController missing in Greybox_Bootstrap.");
            Assert.That(player, Is.Not.Null, "ThirdPersonCapsuleController missing in Greybox_Bootstrap.");

            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.Hub));
            Assert.That(player.enabled, Is.False, "Player locomotion should be locked while in Hub.");
            Assert.That(overlay.IsHubVisible, Is.True, "Hub overlay should be visible on start.");

            Assert.That(coordinator.RequestStartRaid(coordinator.Session.Config.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(player.enabled, Is.True, "Player locomotion should be active during Raid.");
            Assert.That(overlay.IsHubVisible, Is.False);

            Assert.That(coordinator.RequestCompleteExtraction(isInfected: false), Is.True);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(player.enabled, Is.False);
            Assert.That(overlay.IsSummaryVisible, Is.True);

            Assert.That(coordinator.RequestReturnToHub(), Is.True);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.Hub));
            Assert.That(overlay.IsHubVisible, Is.True);
        }
    }
}
