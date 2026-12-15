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
        public IEnumerator GreyboxBootstrapScene_StartsHost_TicksSimulation_AndWiresCoreComponents()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                BootstrapScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null, $"Could not load {BootstrapScenePath}");
            while (!loadOp.isDone)
            {
                yield return null;
            }
#else
            SceneManager.LoadScene("Greybox_Bootstrap", LoadSceneMode.Single);
            yield return null;
#endif

            yield return null;

            BootstrapSessionRunner runner = Object.FindAnyObjectByType<BootstrapSessionRunner>();
            BootstrapHudController hud = Object.FindAnyObjectByType<BootstrapHudController>();
            ThirdPersonCapsuleController capsule = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            CinemachineCamera cmCamera = Object.FindAnyObjectByType<CinemachineCamera>();
            CinemachineBrain cmBrain = Object.FindAnyObjectByType<CinemachineBrain>();
            NetworkManager networkManager = Object.FindAnyObjectByType<NetworkManager>();

            Assert.That(runner, Is.Not.Null, "BootstrapSessionRunner missing from scene.");
            Assert.That(hud, Is.Not.Null, "BootstrapHudController missing from scene.");
            Assert.That(capsule, Is.Not.Null, "ThirdPersonCapsuleController missing from scene.");
            Assert.That(cmCamera, Is.Not.Null, "CinemachineCamera missing from scene.");
            Assert.That(cmBrain, Is.Not.Null, "CinemachineBrain missing on Main Camera.");
            Assert.That(networkManager, Is.Not.Null, "NGO NetworkManager missing from scene.");
            Assert.That(networkManager.GetComponent<UnityTransport>(), Is.Not.Null, "UnityTransport missing on NetworkManager.");

            Assert.That(runner.SessionState, Is.Not.Null);
            Assert.That(runner.SessionState.Phase, Is.EqualTo(BootstrapSessionPhase.Running));
            Assert.That(runner.IsNgoHostListening, Is.True, "NGO NetworkManager should be listening as Host.");

            // Wait briefly so Core.Simulation advances at least one deterministic tick (20 Hz -> 50 ms).
            float deadline = Time.realtimeSinceStartup + 2.0f;
            while (runner.SessionState.TickCount < 2 && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(runner.SessionState.TickCount, Is.GreaterThanOrEqualTo(2), "Simulation ticks did not advance.");
            Assert.That(hud.CurrentPhaseText, Is.EqualTo("RUNNING"));
            Assert.That(hud.CurrentNgoText, Is.EqualTo("LISTENING"));

            // Verify pause/resume bridge works cleanly end-to-end.
            Assert.That(runner.TogglePause(), Is.True);
            Assert.That(runner.SessionState.Phase, Is.EqualTo(BootstrapSessionPhase.Paused));
            Assert.That(hud.CurrentPhaseText, Is.EqualTo("PAUSED"));

            Assert.That(runner.TogglePause(), Is.True);
            Assert.That(runner.SessionState.Phase, Is.EqualTo(BootstrapSessionPhase.Running));
            Assert.That(hud.CurrentPhaseText, Is.EqualTo("RUNNING"));
        }
    }
}
