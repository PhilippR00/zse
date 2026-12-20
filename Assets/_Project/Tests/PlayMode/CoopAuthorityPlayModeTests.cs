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

        [UnityTest]
        public IEnumerator Issue37_CoopFriendlyFire_HostAndClientDamageEachOther_NoSelfDamage_DownsTeammate()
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

            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            RaidAuthorityNetworkState netState = Object.FindAnyObjectByType<RaidAuthorityNetworkState>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(netState, Is.Not.Null);
            Assert.That(coordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            ulong hostId = coordinator.LocalClientId;
            const ulong clientId = 77UL;
            Vector3 hostPos = coordinator.PlayerController != null
                ? coordinator.PlayerController.FootWorldPosition
                : coordinator.transform.position;
            Vector3 clientPos = hostPos + new Vector3(0f, 0f, 4f);

            coordinator.RegisterOrUpdateClientParticipantOnHost(
                clientId, "John", "melee_crowbar", "gun_pistol_9mm", "ammo_9mm",
                WeaponAttachmentFlags.None, 24, true, true, clientPos);
            coordinator.ParticipantSystem.UpdateValidatedPosition(hostId, hostPos.x, hostPos.y, hostPos.z);
            coordinator.ParticipantSystem.UpdateValidatedPosition(clientId, clientPos.x, clientPos.y, clientPos.z);
            yield return null;

            CoopRaidParticipantState hostState = coordinator.ParticipantSystem.GetParticipant(hostId);
            CoopRaidParticipantState clientState = coordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(hostState, Is.Not.Null);
            Assert.That(clientState, Is.Not.Null);
            Assert.That(coordinator.ParticipantSystem.Config.FriendlyFireEnabled, Is.True);

            // 1. Host ray hits John at 4m, never hits Host itself
            Vector3 hostMuzzle = hostPos + new Vector3(0f, 1.4f, 0.2f);
            Assert.That(coordinator.TryResolveFriendlyFireRay(hostId, hostMuzzle, Vector3.forward, 40f, out ulong rayTarget, out _), Is.True);
            Assert.That(rayTarget, Is.EqualTo(clientId));

            // 2. Self-damage rejected
            CoopDamageResult selfHit = coordinator.ApplyFriendlyFireOnHost(clientId, clientId, 50, isFirearm: true);
            Assert.That(selfHit.Applied, Is.False);
            Assert.That(clientState.Health, Is.EqualTo(100f).Within(0.01f));

            // 3. Client shoots Host -> Host HP decreases
            float hostHpBefore = hostState.Health;
            Vector3 clientMuzzle = clientPos + new Vector3(0f, 1.4f, -0.2f);
            coordinator.ApplyClientAttackOnHost(clientId, clientMuzzle, Vector3.back, weaponIndex: 1);
            yield return null;
            Assert.That(hostState.Health, Is.LessThan(hostHpBefore),
                "Issue #37: Client shot at Host must deal real Host-authoritative friendly-fire damage.");

            // 4. Host shoots Client until Downed
            CoopDamageResult ff1 = coordinator.ApplyFriendlyFireOnHost(hostId, clientId, 55, isFirearm: true);
            Assert.That(ff1.Applied, Is.True);
            Assert.That(clientState.Health, Is.EqualTo(45f).Within(0.01f));
            CoopDamageResult ff2 = coordinator.ApplyFriendlyFireOnHost(hostId, clientId, 55, isFirearm: true);
            Assert.That(ff2.TransitionedToDowned, Is.True);
            Assert.That(clientState.LifeState, Is.EqualTo(PlayerLifeState.Downed));
        }
    }
}
