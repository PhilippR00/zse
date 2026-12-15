using System.Collections;
using NUnit.Framework;
using Unity.Cinemachine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    public sealed class BootstrapRuntimeSmokeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Map01Lindenstrasse_StartsDirectRaid_WiresCoreComponents_AndStartsNgoHost()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null, $"Could not load {Map01ScenePath}");
            while (!loadOp.isDone)
            {
                yield return null;
            }
#else
            SceneManager.LoadScene("Map01_Lindenstrasse", LoadSceneMode.Single);
            yield return null;
#endif

            yield return null;
            yield return null;

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            LargeMapWorldRuntime largeMap = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            ThirdPersonCapsuleController capsule = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            CinemachineCamera cmCamera = Object.FindAnyObjectByType<CinemachineCamera>();
            CinemachineBrain cmBrain = Object.FindAnyObjectByType<CinemachineBrain>();
            NetworkManager networkManager = Object.FindAnyObjectByType<NetworkManager>();

            Assert.That(coordinator, Is.Not.Null, "RaidGameCoordinator missing from Map01_Lindenstrasse.");
            Assert.That(largeMap, Is.Not.Null, "LargeMapWorldRuntime missing from Map01_Lindenstrasse.");
            Assert.That(capsule, Is.Not.Null, "ThirdPersonCapsuleController missing from scene.");
            Assert.That(cmCamera, Is.Not.Null, "CinemachineCamera missing from scene.");
            Assert.That(cmBrain, Is.Not.Null, "CinemachineBrain missing on Main Camera.");
            Assert.That(networkManager, Is.Not.Null, "NGO NetworkManager missing from scene.");
            Assert.That(networkManager.GetComponent<UnityTransport>(), Is.Not.Null, "UnityTransport missing on NetworkManager.");

            // Direct scene start must enter active Raid immediately without legacy Hub popup (BUG-009)
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            Assert.That(capsule.enabled, Is.True);

            if (!networkManager.IsListening)
            {
                Assert.That(networkManager.StartHost(), Is.True, "NGO NetworkManager failed to start Host.");
                yield return null;
            }

            Assert.That(networkManager.IsHost, Is.True);
            Assert.That(networkManager.IsListening, Is.True);

            // Deterministic Core.Simulation bootstrap tick/pause sanity check
            var sessionState = new BootstrapSessionState(BootstrapSessionConfig.Default());
            Assert.That(sessionState.Config.ZoneName, Is.EqualTo("Map01_Lindenstrasse"));
            Assert.That(sessionState.StartHost(), Is.True);
            sessionState.AdvanceTime(0.25);
            Assert.That(sessionState.TickCount, Is.GreaterThanOrEqualTo(4));
            Assert.That(sessionState.SetPaused(true), Is.True);
            Assert.That(sessionState.Phase, Is.EqualTo(BootstrapSessionPhase.Paused));
            Assert.That(sessionState.SetPaused(false), Is.True);
            Assert.That(sessionState.Phase, Is.EqualTo(BootstrapSessionPhase.Running));
        }
    }
}
