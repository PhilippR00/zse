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
    public sealed class CoopAuthorityPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator NgoHostAuthority_SpawnsAndReplicatesRaidCombatInfectionAndExfilState()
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

            NetworkManager nm = NetworkManager.Singleton ?? Object.FindAnyObjectByType<NetworkManager>();
            Assert.That(nm, Is.Not.Null);
            if (!nm.IsListening)
            {
                Assert.That(nm.StartHost(), Is.True, "Expected NGO Host to start cleanly on Map01_Lindenstrasse.");
                yield return null;
            }

            Assert.That(nm.IsHost, Is.True, "Expected NGO Host to be active.");
            Assert.That(nm.IsServer, Is.True, "Host must hold Server authority.");
            Assert.That(nm.IsListening, Is.True);

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidAuthorityNetworkState netState = Object.FindAnyObjectByType<RaidAuthorityNetworkState>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(netState, Is.Not.Null, "RaidAuthorityNetworkState missing from scene.");

            NetworkObject netObj = netState.GetComponent<NetworkObject>();
            if (netObj != null && !netObj.IsSpawned)
            {
                netObj.Spawn();
                yield return null;
            }

            Assert.That(netState.IsSpawned, Is.True, "RaidAuthorityNetworkState NetworkObject was not spawned by NGO Host.");
            Assert.That(netState.IsServer, Is.True);
            Assert.That(netState.LoopPhase.CanClientWrite(999UL), Is.False, "Remote clients must not have write permission on LoopPhase.");
            Assert.That(netState.PlayerHp.CanClientWrite(999UL), Is.False, "Remote clients must not have write permission on PlayerHp.");
            Assert.That(netState.PlayerInfected.CanClientWrite(999UL), Is.False, "Remote clients must not have write permission on PlayerInfected.");

            // Direct Raid start -> Combat damage + Infection + Kill -> replicated into NGO NetworkVariables
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));
            coordinator.CombatBridge.RequestApplyDamage(25);
            coordinator.Infection.ForceInfect();
            coordinator.RecordKill();
            netState.PushAuthoritativeState();
            yield return null;

            Assert.That(netState.LoopPhase.Value, Is.EqualTo((int)GameLoopPhase.InRaid));
            Assert.That(netState.PlayerHp.Value, Is.EqualTo(75));
            Assert.That(netState.PlayerInfected.Value, Is.True);
            Assert.That(netState.InfectionRemainingSeconds.Value, Is.GreaterThan(100f));
            Assert.That(netState.RaidKills.Value, Is.EqualTo(1));

            // Complete extraction -> Summary phase replicated
            Assert.That(coordinator.RequestCompleteExtraction(), Is.True);
            netState.PushAuthoritativeState();
            Assert.That(netState.LoopPhase.Value, Is.EqualTo((int)GameLoopPhase.RaidSummary));
        }
    }
}
