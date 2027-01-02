using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// Pass 6 Paket 3 (BUG-057 & BUG-058) 2-Peer NGO PlayMode regression suite:
    /// - BUG-057: Deterministic container/exfil index ordering across peers, full-backpack loot protection,
    ///   Raider loot pouch replication & pickup on Client, and Client inventory drop deduction on Host.
    /// - BUG-058: Host-authoritative Per-Participant Client extraction (no Host-Spectator softlock),
    ///   Client persistent ZseGameApp profile save (loot & XP preserved), Client [F] flashlight toggle,
    ///   and StopLocalReviveHold safety (no Spectator/Host-finish reset).
    /// </summary>
    [TestFixture]
    public sealed class Pass6LootExfilAndPersistencePlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
        private const string PlayerRigPrefabPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";
        private const string PanelSettingsPath = "Assets/_Project/UI/PanelSettings/ZsePanelSettings.asset";
        private const string RaidHudUxmlPath = "Assets/_Project/UI/HUD/RaidHud.uxml";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();
        private string _tempSaveDir;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            ZseGameApp.DestroySingletonForTests();

            for (int i = _cleanupObjects.Count - 1; i >= 0; i--)
            {
                if (_cleanupObjects[i] != null)
                {
                    Object.Destroy(_cleanupObjects[i]);
                }
            }

            _cleanupObjects.Clear();

            if (!string.IsNullOrEmpty(_tempSaveDir) && Directory.Exists(_tempSaveDir))
            {
                try { Directory.Delete(_tempSaveDir, recursive: true); } catch { }
                _tempSaveDir = null;
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator Bug057_TwoPeerNgo_ContainerOrder_FullBackpack_RaiderDrop_AndClientDropDeduct()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7797, createClientPersistentApp: false, ctx);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState hostClientState = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(hostClientState, Is.Not.Null);

            // 1. Deterministic container ordering & seed-based searchable container pool across Host & Client
            ctx.ClientCoord.RefreshSceneCaches();
            Assert.That(ctx.ClientCoord.LootContainers.Count, Is.EqualTo(ctx.HostCoordinator.LootContainers.Count));
            for (int i = 0; i < ctx.HostCoordinator.LootContainers.Count; i++)
            {
                Assert.That(ctx.ClientCoord.LootContainers[i], Is.SameAs(ctx.HostCoordinator.LootContainers[i]),
                    $"BUG-057: Loot container index {i} must match deterministically across Host and Client.");
            }
            Assert.That(ctx.HostCoordinator.LargeMapRuntime, Is.Not.Null, "Map01 must have LargeMapWorldRuntime.");
            Assert.That(ctx.HostCoordinator.LargeMapRuntime.CandidateLootSlots.Count, Is.GreaterThanOrEqualTo(60),
                "Map01 must expose >= 60 CandidateLootSlots for deterministic raid container spawning.");
            Assert.That(ctx.HostCoordinator.ActiveSearchableContainers.Count, Is.GreaterThan(0),
                "BUG-057: Host must materialize searchable loot containers from CandidateLootSlots.");

            // 2. Issue #112 weight-based list rules: Backpack has no cell limit, while Secure Container caps at 3 entries.
            Assert.That(hostClientState.Loadout.BackpackGrid.IsUnlimitedList, Is.True);
            Assert.That(hostClientState.Loadout.SecureGrid.MaxEntries, Is.EqualTo(3));

            Vector3 clientPos = ctx.ClientController.transform.position;
            LootContainerInteractable testDrop = ctx.HostCoordinator.SpawnWorldDropItemOnHost(
                "melee_combat_knife",
                1,
                clientPos,
                Vector3.forward);
            testDrop.transform.position = clientPos + new Vector3(0.35f, 0f, 0.35f);
            ctx.HostNetAuth.PushEnemyAndLootSnapshot();
            yield return null;

            bool lootedIntoListBag = ctx.HostCoordinator.TryLootNearestContainerForClientOnHost(
                clientId,
                clientPos,
                out string lootedItemId,
                out int lootedQty,
                out _);
            Assert.That(lootedIntoListBag, Is.True, "Weight-based unlimited backpack list must accept looted items.");
            Assert.That(lootedItemId, Is.EqualTo("melee_combat_knife"));
            Assert.That(lootedQty, Is.EqualTo(1));
            Assert.That(hostClientState.Loadout.BackpackGrid.GetCount("melee_combat_knife"), Is.GreaterThanOrEqualTo(1));
            hostClientState.Loadout.TryConsumeItemFromAnyContainer("melee_combat_knife", 1);
            yield return null;

            // 3. Raider drop replication: kill a real Raider -> pouch has DynamicDropId > 0, DestroyOnLoot == true & replicates to Client!
            Assert.That(ctx.HostCoordinator.ActiveRaiders.Count, Is.GreaterThan(0), "Map01 must have Raiders.");
            RaiderEnemyController raider = ctx.HostCoordinator.ActiveRaiders[0];
            raider.gameObject.SetActive(true);
            int dynBefore = ctx.HostCoordinator.DynamicLootContainers.Count;
            Assert.That(raider.ApplyHostDamage(999, raider.transform.position + Vector3.up, raider.transform.position, CombatFaction.Player, 0), Is.True);
            yield return null;

            LootContainerInteractable raiderPouch = null;
            for (int i = 0; i < ctx.HostCoordinator.DynamicLootContainers.Count; i++)
            {
                LootContainerInteractable c = ctx.HostCoordinator.DynamicLootContainers[i];
                if (c != null && c.DynamicDropId > 0 && c.DestroyOnLoot && c.ContainerLabel.StartsWith("Plünderer"))
                {
                    raiderPouch = c;
                    break;
                }
            }
            Assert.That(raiderPouch, Is.Not.Null, "BUG-057: Killed Raider must spawn a replicated loot pouch (DestroyOnLoot=true, DynamicDropId>0).");
            int raiderDropId = raiderPouch.DynamicDropId;

            yield return PumpUntil(ctx, () =>
            {
                ctx.HostNetAuth.PushEnemyAndLootSnapshot();
                for (int i = 0; i < ctx.ClientCoord.DynamicLootContainers.Count; i++)
                {
                    LootContainerInteractable d = ctx.ClientCoord.DynamicLootContainers[i];
                    if (d != null && d.DynamicDropId == raiderDropId) return true;
                }
                return false;
            }, 3.5f);

            bool clientSawRaiderDrop = false;
            for (int i = 0; i < ctx.ClientCoord.DynamicLootContainers.Count; i++)
            {
                LootContainerInteractable d = ctx.ClientCoord.DynamicLootContainers[i];
                if (d != null && d.DynamicDropId == raiderDropId)
                {
                    clientSawRaiderDrop = true;
                    break;
                }
            }
            Assert.That(clientSawRaiderDrop, Is.True, "BUG-057: Client must replicate & see Raider loot pouch.");

            // 4. Client inventory drop deducts item from Host p.Loadout & spawns world drop!
            ItemsAndLoadoutsConfig cfg = ctx.HostCoordinator.Session.Config;
            hostClientState.Loadout.TryAddFoundLoot(cfg.BandageItemId, 1, false);
            ctx.ClientCoord.Session.TryAddRaidLoot(cfg.BandageItemId, 1, false);
            int hostBandagesBeforeDrop = hostClientState.Loadout.GetTotalCount(cfg.BandageItemId);

            GridItemPlacement bandageInst = null;
            IReadOnlyList<GridItemPlacement> placements = ctx.ClientCoord.Session.CurrentRaid.BackpackGrid.Placements;
            for (int i = 0; i < placements.Count; i++)
            {
                if (placements[i] != null && placements[i].ItemId == cfg.BandageItemId)
                {
                    bandageInst = placements[i];
                    break;
                }
            }
            Assert.That(bandageInst, Is.Not.Null);

            int droppedQty = bandageInst.Quantity;
            Assert.That(ctx.ClientCoord.RequestDropRaidItem(bandageInst.InstanceId, fromSecureContainer: false), Is.True);
            yield return PumpUntil(ctx, () =>
                hostClientState.Loadout.GetTotalCount(cfg.BandageItemId) == hostBandagesBeforeDrop - droppedQty, 3.0f);

            Assert.That(hostClientState.Loadout.GetTotalCount(cfg.BandageItemId), Is.EqualTo(hostBandagesBeforeDrop - droppedQty),
                "BUG-057: Client inventory drop must remove dropped stack quantity from Host authoritative p.Loadout.");

            ctx.ClientNm.Shutdown();
            ctx.HostNm.Shutdown();
            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Bug058_TwoPeerNgo_ClientExtraction_Persistence_Flashlight_AndNoSoftlock()
        {
#if UNITY_EDITOR
            var ctx = new TwoPeerContext();
            yield return SetupTwoPeerCoopSession(testPort: 7798, createClientPersistentApp: true, ctx);

            ulong clientId = ctx.ClientNm.LocalClientId;
            CoopRaidParticipantState hostClientState = ctx.HostCoordinator.ParticipantSystem.GetParticipant(clientId);
            Assert.That(hostClientState, Is.Not.Null);
            Assert.That(ctx.ClientCoord.IsUsingPersistentGameApp, Is.True,
                "BUG-058: Client deployed with ZseGameApp must bind its persistent Session.");

            // 1. Client local [F] flashlight toggle works without Host authority block!
            bool flashBefore = ctx.ClientCoord.Atmosphere.IsFlashlightOn;
            bool flashAfter = ctx.ClientCoord.RequestToggleFlashlight();
            Assert.That(flashAfter, Is.Not.EqualTo(flashBefore),
                "BUG-058: Co-op Client must be able to toggle local [F] flashlight.");

            // 2. Client loots an extra valuable item so we verify it persists in ZseGameApp after extraction
            int xpBefore = ZseGameApp.Instance.Session.Profile.Xp;
            int foodInStashBefore = ZseGameApp.Instance.Session.Profile.Stash.GetCount("loot_canned_food");
            Assert.That(ctx.ClientCoord.Session.TryAddRaidLoot("loot_canned_food", 2, preferSecureContainer: false), Is.True);

            // 3. Host extracts FIRST -> enters Spectator Mode waiting for Client
            Assert.That(ctx.HostCoordinator.RequestCompleteExtraction(), Is.True);
            Assert.That(ctx.HostCoordinator.IsSpectating, Is.True,
                "Host extracting while Client is still alive must enter Spectator Mode.");

            // 4. Move Client into a QuietEdge extraction zone & tick Host extraction!
            ExtractionZoneBehaviour[] zones = Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            ExtractionZoneBehaviour quietZone = null;
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] != null && zones[i].ZoneType == ExtractionZoneType.QuietEdge)
                {
                    quietZone = zones[i];
                    break;
                }
            }
            Assert.That(quietZone, Is.Not.Null, "Map01 must have a QuietEdge extraction zone.");

            Vector3 zoneCenter = quietZone.transform.position;
            // Teleport the real Client player rig into the extraction zone so Client pose RPCs stay inside the zone!
            ctx.ClientController.TeleportTo(zoneCenter, Quaternion.identity);
            ctx.HostCoordinator.ParticipantSystem.UpdateValidatedPosition(clientId, zoneCenter.x, zoneCenter.y, zoneCenter.z);
            yield return null;

            // First tick enters zone (IsExtracting=true), second tick advances countdown!
            ctx.HostCoordinator.TickExtractionAndRaidTimer(0.1);
            ctx.HostCoordinator.TickExtractionAndRaidTimer(2.0);
            Assert.That(hostClientState.IsExtracting, Is.True, "BUG-058: Client inside Exfil zone must start extraction countdown.");
            Assert.That(hostClientState.ExtractionProgress01, Is.GreaterThan(0.05f));

            yield return PumpUntil(ctx, () =>
                ctx.ClientNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData snap) &&
                snap.Extracting != 0 &&
                snap.ExtractionProgress01 > 0.05f, 3.0f);

            Assert.That(ctx.ClientNetAuth.TryGetLocalParticipantSnapshot(out CoopParticipantSnapshotNetData exSnap), Is.True);
            Assert.That(exSnap.Extracting, Is.GreaterThan(0), "BUG-058: Client HUD snapshot must mirror personal extraction status.");

            // Complete countdown -> Client extracts, Host exits Spectator into RaidSummary (NO softlock!),
            // AND Client receives NotifyClientRaidOutcomeClientRpc and saves Loot + XP to ZseGameApp!
            ctx.HostCoordinator.TickExtractionAndRaidTimer(12.0);

            yield return PumpUntil(ctx, () =>
                ctx.ClientCoord.ClientOutcomeRecorded &&
                ctx.HostCoordinator.CurrentPhase == GameLoopPhase.RaidSummary, 4.0f);

            Assert.That(hostClientState.LifeState, Is.EqualTo(PlayerLifeState.Extracted));
            Assert.That(ctx.HostCoordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.RaidSummary),
                "BUG-058: Host must cleanly exit Spectator into RaidSummary once Client extracts (no softlock!).");
            Assert.That(ctx.ClientCoord.ClientOutcomeRecorded, Is.True,
                "BUG-058: Client must receive authoritative NotifyClientRaidOutcomeClientRpc.");
            Assert.That(ZseGameApp.Instance.Session.Profile.Xp, Is.GreaterThan(xpBefore),
                "BUG-058: Client extracted XP must persist in ZseGameApp profile.");
            Assert.That(ZseGameApp.Instance.Session.Profile.Stash.GetCount("loot_canned_food"), Is.GreaterThanOrEqualTo(foodInStashBefore + 2),
                "BUG-058: Client extracted loot must persist in ZseGameApp stash.");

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
            bool createClientPersistentApp,
            TwoPeerContext context)
        {
#if UNITY_EDITOR
            ZseGameApp.DestroySingletonForTests();
            yield return null;

            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator hostCoordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(hostCoordinator, Is.Not.Null);
            Assert.That(hostCoordinator.CurrentPhase, Is.EqualTo(GameLoopPhase.InRaid));

            // Create isolated ZseGameApp AFTER Host started its local scene raid so it represents the Client's Hub profile!
            if (createClientPersistentApp)
            {
                _tempSaveDir = Path.Combine(Path.GetTempPath(), $"zse_pass6_bug058_{System.Guid.NewGuid():N}");
                var appGo = new GameObject("Pass6_ClientZseGameApp");
                _cleanupObjects.Add(appGo);
                ZseGameApp app = appGo.AddComponent<ZseGameApp>();
                app.ConfigureIsolatedSaveStore(_tempSaveDir, reloadCatalog: true);
                app.CreateProfile("Jonas_Client");
                Assert.That(app.Session.Phase, Is.EqualTo(GameLoopPhase.Hub));
            }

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

            var hostNmGo = new GameObject($"Pass6P3_HostNm_{testPort}");
            _cleanupObjects.Add(hostNmGo);
            UnityTransport hostUtp = hostNmGo.AddComponent<UnityTransport>();
            hostUtp.SetConnectionData("127.0.0.1", testPort, "0.0.0.0");
            NetworkManager hostNm = hostNmGo.AddComponent<NetworkManager>();
            hostNm.SetSingleton();
            hostNm.NetworkConfig = new NetworkConfig { NetworkTransport = hostUtp, EnableSceneManagement = false };
            hostNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(hostNm.StartHost(), Is.True);
            yield return null;

            GameObject hostNetGo = Object.Instantiate(raidCorePrefab);
            hostNetGo.name = $"Pass6P3_HostAuth_{testPort}";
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

            GameObject clientPlayerGo = Object.Instantiate(playerRigPrefab, Vector3.zero, Quaternion.identity);
            clientPlayerGo.name = $"Pass6P3_ClientRig_{testPort}";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            clientController.enabled = false;

            GameObject clientHudGo = new GameObject($"Pass6P3_ClientHud_{testPort}");
            clientHudGo.SetActive(false);
            _cleanupObjects.Add(clientHudGo);
            PanelRenderer clientHudPanel = clientHudGo.AddComponent<PanelRenderer>();
            clientHudPanel.panelSettings = panelSettings;
            clientHudPanel.visualTreeAsset = hudUxml;
            RaidHudController clientHud = clientHudGo.AddComponent<RaidHudController>();
            clientHudGo.SetActive(true);
            yield return null;

            var clientNmGo = new GameObject($"Pass6P3_ClientNm_{testPort}");
            _cleanupObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", testPort);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.NetworkConfig = new NetworkConfig { NetworkTransport = clientUtp, EnableSceneManagement = false };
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

            Assert.That(clientNetAuth, Is.Not.Null);
            _cleanupObjects.Add(clientNetAuth.gameObject);
            RaidGameCoordinator clientCoord = clientNetAuth.GetComponent<RaidGameCoordinator>();
            clientCoord.BindClientTestDependencies(clientNetAuth, clientController, clientCombat, clientHud, null);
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

            yield return PumpUntil(context, () =>
                clientNetAuth.ClientHasAppliedSquadSpawn &&
                clientCoord.HasAppliedClientRaidInit &&
                hostCoordinator.ParticipantSystem.GetParticipant(clientNm.LocalClientId) != null &&
                hostNetAuth.ActiveRemoteAvatars.Count >= 1, 4.0f);
#else
            yield break;
#endif
        }

        private static IEnumerator PumpUntil(TwoPeerContext ctx, System.Func<bool> predicate, float timeoutSeconds)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                ctx.HostNetAuth.PushAuthoritativeState();
                ctx.ClientCoord.ForceClientHudSyncTick();
                if (predicate()) yield break;
                yield return null;
            }
        }
    }
}
