using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class HubRaidSceneTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Map01Scene_DirectStart_EntersRaidDirectly_AndTransitionsThroughSummaryLifecycle()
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

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            HubOverlayController overlay = Object.FindAnyObjectByType<HubOverlayController>();
            ThirdPersonCapsuleController player = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();

            Assert.That(coordinator, Is.Not.Null, "RaidGameCoordinator missing in Map01_Lindenstrasse.");
            Assert.That(overlay, Is.Not.Null, "HubOverlayController (Raid Summary overlay) missing in Map01_Lindenstrasse.");
            Assert.That(player, Is.Not.Null, "ThirdPersonCapsuleController missing in Map01_Lindenstrasse.");

            // Direct start enters active Raid immediately (BUG-009: zero legacy Hub popup!)
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(player.enabled, Is.True, "Player locomotion should be active immediately on direct Raid start.");
            Assert.That(overlay.IsSummaryVisible, Is.False, "Summary overlay must be hidden during active Raid.");
            if (overlay.Root != null)
            {
                Assert.That(overlay.Root.Q("hub-screen"), Is.Null, "Legacy hub-screen popup must be completely removed.");
            }

            // Extraction -> Summary screen visible & player locked
            Assert.That(coordinator.RequestCompleteExtraction(isInfected: false), Is.True);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary));
            Assert.That(player.enabled, Is.False);
            Assert.That(overlay.IsSummaryVisible, Is.True);

            // Return to Hub state -> Summary hides cleanly, next Raid can start
            Assert.That(coordinator.RequestReturnToHub(), Is.True);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.Hub));
            Assert.That(overlay.IsSummaryVisible, Is.False);

            Assert.That(coordinator.RequestStartRaid(coordinator.Session.Config.CreateDefaultLoadoutSelection()), Is.True);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(player.enabled, Is.True);
        }
    }
}
