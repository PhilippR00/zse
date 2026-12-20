using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Pass 6 Paket 1 (BUG-052 & BUG-053) 2-Peer NGO PlayMode regression suite:
    /// - BUG-052: Pre-registered Co-op client (0/0 ammo) receives real loadout/ammo on Join RPC,
    ///   fires pistol, reloads via [R], loots 9mm ammo crate onto Host AmmoReserve, and reloads again.
    /// - BUG-053: Co-op client uses looted Bandage (stops bleed + heals), Medkit, Food, Water, and
    ///   Antidote via RequestUseRaidItem / RequestUseAntidote with Host confirmation RPC (no silent loss on reject).
    /// </summary>
    [TestFixture]
    public sealed class Pass6CoopCombatAndItemsPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
        private const string PlayerRigPrefabPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            for (int i = _cleanupObjects.Count - 1; i >= 0; i--)
            {
                if (_cleanupObjects[i] != null)
                {
                    Object.Destroy(_cleanupObjects[i]);
                }
            }

            _cleanupObjects.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Bug052_TwoPeerNgo_PreRegisteredClient_FiresPistolReloadsAndLootsAmmo()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(
                testPort: 7794,
                preRegisterClientWithZeroAmmo: true,
                ctx);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState hostClientState = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(hostClientState, Is.Not.Null, "Host must have participant entry for connected client.");
            Assert.That(hostClientState.AmmoInMag, Is.GreaterThan(0),
                "BUG-052: Pre-registered client must NOT stay at 0/0 ammo after Join RPC.");
            Assert.That(hostClientState.AmmoReserve, Is.GreaterThan(0),
                "BUG-052: Client starting reserve ammo must be preserved on Host.");

            int initialMag = hostClientState.AmmoInMag;
            int initialReserve = hostClientState.AmmoReserve;

            // Wait for Client CombatBridge HUD mirror to reflect real ammo
            yield return PumpUntil(ctx, () =>
                ctx.ClientCombat.CombatState != null &&
                ctx.ClientCombat.CombatState.AmmoInMagazine == initialMag &&
                ctx.ClientCombat.CombatState.AmmoInReserve == initialReserve, 3.0f);

            Assert.That(ctx.ClientCombat.CombatState.AmmoInMagazine, Is.EqualTo(initialMag));
            Assert.That(ctx.ClientCombat.CombatState.AmmoInReserve, Is.EqualTo(initialReserve));

            // Switch to Firearm & fire 2 shots on Client
            ctx.ClientCombat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm);
            int clientAttackEvents = 0;
            ctx.ClientCombat.AttackResolved += (_, _, _) => clientAttackEvents++;

            ctx.ClientCombat.RequestAttack(ctx.ClientController.transform.forward);
            // Wait for 1st shot confirmation and pistol cooldown (0.26s) before 2nd shot under Host cooldown gate
            yield return PumpUntil(ctx, () =>
                hostClientState.AmmoInMag == initialMag - 1 &&
                clientAttackEvents >= 1, 2.0f);
            float waitUntil = Time.realtimeSinceStartup + 0.30f;
            while (Time.realtimeSinceStartup < waitUntil)
            {
                yield return null;
            }

            ctx.ClientCombat.RequestAttack(ctx.ClientController.transform.forward);

            yield return PumpUntil(ctx, () =>
                hostClientState.AmmoInMag == initialMag - 2 &&
                ctx.ClientCombat.CombatState.AmmoInMagazine == initialMag - 2 &&
                clientAttackEvents >= 2, 3.0f);

            Assert.That(hostClientState.AmmoInMag, Is.EqualTo(initialMag - 2), "Host must decrement client AmmoInMag on shot.");
            Assert.That(ctx.ClientCombat.CombatState.AmmoInMagazine, Is.EqualTo(initialMag - 2), "Client mirror must reflect fired rounds.");
            Assert.That(clientAttackEvents, Is.GreaterThanOrEqualTo(2), "Client must receive Host combat feedback RPC for each shot.");

            // Reload on Client -> mag refills, reserve decreases by 2
            ctx.ClientCombat.RequestReload();
            yield return PumpUntil(ctx, () =>
                hostClientState.AmmoInMag == initialMag &&
                hostClientState.AmmoReserve == initialReserve - 2 &&
                ctx.ClientCombat.CombatState.AmmoInMagazine == initialMag &&
                ctx.ClientCombat.CombatState.AmmoInReserve == initialReserve - 2, 3.0f);

            Assert.That(hostClientState.AmmoInMag, Is.EqualTo(initialMag), "Reload must refill magazine.");
            Assert.That(hostClientState.AmmoReserve, Is.EqualTo(initialReserve - 2), "Reload must subtract from reserve.");

            // Spawn a 9mm ammo crate right next to Client and loot it
            Vector3 clientPos = ctx.ClientController.transform.position;
            LootContainerInteractable ammoDrop = ctx.HostCoordinator.SpawnWorldDropItemOnHost(
                "ammo_9mm",
                12,
                clientPos,
                ctx.ClientController.transform.forward);
            Assert.That(ammoDrop, Is.Not.Null);
            ammoDrop.transform.position = clientPos + new Vector3(0.4f, 0f, 0.4f);
            ctx.HostNetAuth.PushEnemyAndLootSnapshot();
            yield return null;

            int reserveBeforeLoot = hostClientState.AmmoReserve;
            ctx.ClientCoord.TryLootNearestContainer();

            yield return PumpUntil(ctx, () =>
                hostClientState.AmmoReserve == reserveBeforeLoot + 12 &&
                ctx.ClientCombat.CombatState.AmmoInReserve == reserveBeforeLoot + 12, 3.0f);

            Assert.That(hostClientState.AmmoReserve, Is.EqualTo(reserveBeforeLoot + 12),
                "BUG-052: Looted ammo must be booked onto Host AmmoReserve immediately.");
            Assert.That(ctx.ClientCombat.CombatState.AmmoInReserve, Is.EqualTo(reserveBeforeLoot + 12),
                "Client HUD mirror must receive the newly looted reserve ammo.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Bug053_TwoPeerNgo_ClientUsesLootedBandage_Medkit_Food_Water_AndAntidote()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(
                testPort: 7795,
                preRegisterClientWithZeroAmmo: true,
                ctx);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState hostClientState = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(hostClientState, Is.Not.Null);
            ItemsAndLoadoutsConfig cfg = ctx.HostCoordinator.Session.Config;

            // Spawn a Bandage drop right beside Client and let Client loot it
            Vector3 clientPos = ctx.ClientController.transform.position;
            LootContainerInteractable bandageDrop = ctx.HostCoordinator.SpawnWorldDropItemOnHost(
                cfg.BandageItemId,
                1,
                clientPos,
                Vector3.forward);
            bandageDrop.transform.position = clientPos + new Vector3(0.35f, 0f, 0.35f);
            ctx.HostNetAuth.PushEnemyAndLootSnapshot();
            yield return null;

            int clientBandagesBeforeLoot = ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.BandageItemId);
            ctx.ClientCoord.TryLootNearestContainer();

            yield return PumpUntil(ctx, () =>
                ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.BandageItemId) == clientBandagesBeforeLoot + 1, 3.0f);

            int bandagesAfterLoot = ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.BandageItemId);
            Assert.That(bandagesAfterLoot, Is.EqualTo(clientBandagesBeforeLoot + 1));

            // 1. Try using Bandage while healthy & NOT bleeding -> Host rejects, Client MUST NOT lose the bandage!
            ctx.ClientCoord.RequestUseRaidItem(cfg.BandageItemId);
            for (int f = 0; f < 10; f++)
            {
                ctx.HostNetAuth.PushAuthoritativeState();
                ctx.ClientCoord.ForceClientHudSyncTick();
                yield return null;
            }

            Assert.That(ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.BandageItemId), Is.EqualTo(bandagesAfterLoot),
                "BUG-053: Rejected item use must NOT silently delete the item from Client inventory.");

            // 2. Inflict damage, bleeding, infection, hunger & thirst on Host
            ctx.HostCoordinator.ParticipantSystem.ApplyDamage(clientId, 45f, causesBleed: true, causesInfection: true, bleedRoll01: 0.0, infectionRoll01: 0.0);
            hostClientState.Survival.SetVitalsForTesting(hunger: 50f, thirst: 45f, bleedStacks: 1);

            // Grant Medkit, Food, Water & Antidote to both Host authoritative loadout and Client inventory mirror
            hostClientState.Loadout.TryAddFoundLoot(cfg.MedkitItemId, 1, false);
            hostClientState.Loadout.TryAddFoundLoot(cfg.FoodItemId, 1, false);
            hostClientState.Loadout.TryAddFoundLoot(cfg.WaterItemId, 1, false);
            hostClientState.Loadout.TryAddFoundLoot(cfg.AntidoteItemId, 1, true);
            ctx.ClientCoord.Session.TryAddRaidLoot(cfg.MedkitItemId, 1, false);
            ctx.ClientCoord.Session.TryAddRaidLoot(cfg.FoodItemId, 1, false);
            ctx.ClientCoord.Session.TryAddRaidLoot(cfg.WaterItemId, 1, false);
            ctx.ClientCoord.Session.TryAddRaidLoot(cfg.AntidoteItemId, 1, true);
            ctx.HostNetAuth.PushAuthoritativeState();
            yield return null;

            // 3. Use Bandage -> bleeding stops, HP increases, Client consumes 1 bandage after Host confirmation
            float hpBeforeBandage = hostClientState.Health;
            ctx.ClientCoord.RequestUseRaidItem(cfg.BandageItemId);
            yield return PumpUntil(ctx, () =>
                !hostClientState.Survival.IsBleeding &&
                ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.BandageItemId) == bandagesAfterLoot - 1, 3.0f);

            Assert.That(hostClientState.Survival.IsBleeding, Is.False, "Bandage must stop bleeding on Host.");
            Assert.That(hostClientState.Health, Is.GreaterThan(hpBeforeBandage), "Bandage must heal on Host.");
            Assert.That(ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.BandageItemId), Is.EqualTo(bandagesAfterLoot - 1));

            // 4. Use Medkit, Food, Water, and RequestUseAntidote()
            float hpBeforeMed = hostClientState.Health;
            int medBefore = ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.MedkitItemId);
            ctx.ClientCoord.RequestUseRaidItem(cfg.MedkitItemId);
            yield return PumpUntil(ctx, () =>
                hostClientState.Health > hpBeforeMed &&
                ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.MedkitItemId) == medBefore - 1, 3.0f);
            Assert.That(hostClientState.Health, Is.GreaterThan(hpBeforeMed));

            int foodBefore = ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.FoodItemId);
            ctx.ClientCoord.RequestUseRaidItem(cfg.FoodItemId);
            yield return PumpUntil(ctx, () =>
                hostClientState.Survival.Hunger > 55f &&
                ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.FoodItemId) == foodBefore - 1, 3.0f);
            Assert.That(hostClientState.Survival.Hunger, Is.GreaterThan(55f));

            int waterBefore = ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.WaterItemId);
            ctx.ClientCoord.RequestUseRaidItem(cfg.WaterItemId);
            yield return PumpUntil(ctx, () =>
                hostClientState.Survival.Thirst > 50f &&
                ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.WaterItemId) == waterBefore - 1, 3.0f);
            Assert.That(hostClientState.Survival.Thirst, Is.GreaterThan(50f));

            int antiBefore = ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.AntidoteItemId);
            Assert.That(ctx.ClientCoord.RequestUseAntidote(), Is.True, "BUG-053: RequestUseAntidote must work on Co-op clients.");
            yield return PumpUntil(ctx, () =>
                !hostClientState.Infection.IsInfected &&
                ctx.ClientCoord.Session.CurrentRaid.GetTotalCount(cfg.AntidoteItemId) == antiBefore - 1, 3.0f);
            Assert.That(hostClientState.Infection.IsInfected, Is.False, "Antidote must cure Client infection on Host.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        private sealed class TwoPeerContext
        {
            public RaidGameCoordinator HostCoordinator;
            public RaidAuthorityNetworkState HostNetAuth;
            public NetworkManager HostNm;
            public RaidGameCoordinator ClientCoord;
            public RaidAuthorityNetworkState ClientNetAuth;
            public NetworkManager ClientNm;
            public ThirdPersonCapsuleController ClientController;
            public PlayerCombatBridge ClientCombat;
            public RaidHudController ClientHud;
        }

        private IEnumerator SetupTwoPeerCoopSession(
            ushort testPort,
            bool preRegisterClientWithZeroAmmo,
            TwoPeerContext context)
        {
#if UNITY_EDITOR
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator hostCoordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(hostCoordinator, Is.Not.Null);
            Assert.That(hostCoordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            NetworkManager[] existingNms = Object.FindObjectsByType<NetworkManager>(FindObjectsInactive.Include);
            for (int i = 0; i < existingNms.Length; i++)
            {
                if (existingNms[i] != null)
                {
                    if (existingNms[i].IsListening) existingNms[i].Shutdown();
                    existingNms[i].gameObject.SetActive(false);
                    Object.Destroy(existingNms[i].gameObject);
                }
            }

            RaidAuthorityNetworkState sceneNetAuth = hostCoordinator.GetComponent<RaidAuthorityNetworkState>();
            NetworkObject sceneNetObj = hostCoordinator.GetComponent<NetworkObject>();
            if (sceneNetAuth != null) Object.Destroy(sceneNetAuth);
            if (sceneNetObj != null) Object.Destroy(sceneNetObj);
            yield return null;
            yield return null;

            GameObject raidCorePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(RaidCorePrefabPath);
            GameObject playerRigPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigPrefabPath);
            PanelSettings panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            VisualTreeAsset hudUxml = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(RaidHudUxmlPath);

            var hostNmGo = new GameObject($"Pass6_HostNm_{testPort}");
            _cleanupObjects.Add(hostNmGo);
            UnityTransport hostUtp = hostNmGo.AddComponent<UnityTransport>();
            hostUtp.SetConnectionData("127.0.0.1", testPort, "0.0.0.0");
            NetworkManager hostNm = hostNmGo.AddComponent<NetworkManager>();
            hostNm.SetSingleton();
            hostNm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = hostUtp,
                EnableSceneManagement = false
            };
            hostNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(hostNm.StartHost(), Is.True);
            yield return null;

            GameObject hostNetGo = Object.Instantiate(raidCorePrefab);
            hostNetGo.name = $"Pass6_HostAuth_{testPort}";
            _cleanupObjects.Add(hostNetGo);
            RaidGameCoordinator dummyCoord = hostNetGo.GetComponent<RaidGameCoordinator>();
            if (dummyCoord != null) dummyCoord.enabled = false;
            RaidAuthorityNetworkState hostNetAuth = hostNetGo.GetComponent<RaidAuthorityNetworkState>();
            hostNetAuth.BindRuntimeReferences(hostCoordinator, hostCoordinator.PlayerController);
            hostCoordinator.BindClientTestDependencies(hostNetAuth, hostCoordinator.PlayerController, hostCoordinator.CombatBridge, null, null);
            hostNetGo.GetComponent<NetworkObject>().Spawn();
            hostNetAuth.SetSquadSpawnAsHost(hostCoordinator.HostSquadSpawnPosition, hostCoordinator.HostSquadSpawnYawDegrees);
            hostNetAuth.PushAuthoritativeState();
            yield return null;

            // Pre-register ClientId 1 (NGO's first connected client) with 0/0 ammo to reproduce exact Lobby pre-registration bug!
            if (preRegisterClientWithZeroAmmo)
            {
                hostCoordinator.ParticipantSystem.RegisterParticipant(1UL, "Jonas");
                Assert.That(hostCoordinator.ParticipantSystem.GetParticipant(1UL).AmmoInMag, Is.EqualTo(0));
            }

            GameObject clientPlayerGo = Object.Instantiate(playerRigPrefab, Vector3.zero, Quaternion.identity);
            clientPlayerGo.name = $"Pass6_ClientRig_{testPort}";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            clientController.enabled = false;

            GameObject clientCamGo = new GameObject($"Pass6_ClientCam_{testPort}");
            clientCamGo.SetActive(false);
            _cleanupObjects.Add(clientCamGo);

            GameObject clientHudGo = new GameObject($"Pass6_ClientHud_{testPort}");
            clientHudGo.SetActive(false);
            _cleanupObjects.Add(clientHudGo);
            PanelRenderer clientHudPanel = clientHudGo.AddComponent<PanelRenderer>();
            clientHudPanel.panelSettings = panelSettings;
            clientHudPanel.visualTreeAsset = hudUxml;
            RaidHudController clientHud = clientHudGo.AddComponent<RaidHudController>();
            clientHudGo.SetActive(true);
            yield return null;

            var clientNmGo = new GameObject($"Pass6_ClientNm_{testPort}");
            _cleanupObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", testPort);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = clientUtp,
                EnableSceneManagement = false
            };
            clientNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(clientNm.StartClient(), Is.True);

            RaidAuthorityNetworkState clientNetAuth = null;
            float deadline = Time.realtimeSinceStartup + 5.0f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (clientNm.IsConnectedClient)
                {
                    RaidAuthorityNetworkState[] allAuths = Object.FindObjectsByType<RaidAuthorityNetworkState>(FindObjectsInactive.Exclude);
                    for (int i = 0; i < allAuths.Length; i++)
                    {
                        if (allAuths[i] != null && allAuths[i] != hostNetAuth && allAuths[i].IsSpawned && !allAuths[i].IsServer)
                        {
                            clientNetAuth = allAuths[i];
                            break;
                        }
                    }
                    if (clientNetAuth != null) break;
                }
                yield return null;
            }

            Assert.That(clientNetAuth, Is.Not.Null, "Client RaidAuthorityNetworkState must spawn.");
            _cleanupObjects.Add(clientNetAuth.gameObject);

            RaidGameCoordinator clientCoord = clientNetAuth.GetComponent<RaidGameCoordinator>();
            clientCoord.BindClientTestDependencies(clientNetAuth, clientController, clientCombat, clientHud, clientCamGo);
            clientNetAuth.BindRuntimeReferences(clientCoord, clientController);

            context.HostCoordinator = hostCoordinator;
            context.HostNetAuth = hostNetAuth;
            context.HostNm = hostNm;
            context.ClientCoord = clientCoord;
            context.ClientNetAuth = clientNetAuth;
            context.ClientNm = clientNm;
            context.ClientController = clientController;
            context.ClientCombat = clientCombat;
            context.ClientHud = clientHud;

            // Pump until Client spawns beside Host, joins participant, and receives first pose & ammo sync
            yield return PumpUntil(context, () =>
                clientNetAuth.ClientHasAppliedSquadSpawn &&
                clientCoord.HasAppliedClientRaidInit &&
                hostNetAuth.ActiveRemoteAvatars.Count >= 1 &&
                hostCoordinator.ParticipantSystem.GetParticipant(clientNm.LocalClientId) != null &&
                hostCoordinator.ParticipantSystem.GetParticipant(clientNm.LocalClientId).AmmoInMag > 0, 4.0f);
#else
            yield break;
#endif
        }

        private static IEnumerator LoadSceneAsync(string scenePath, string sceneName)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
#endif
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone)
            {
                yield return null;
            }
            yield return null;
        }

        private static IEnumerator PumpUntil(TwoPeerContext ctx, System.Func<bool> predicate, float timeoutSeconds)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                ctx.HostNetAuth.PushAuthoritativeState();
                ctx.ClientCoord.ForceClientHudSyncTick();
                if (predicate())
                {
                    yield break;
                }
                yield return null;
            }
        }
    }
}
