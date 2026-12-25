using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// PlayMode verification suite for Zombies v3 variant plumbing:
    /// 1. Lossless (archetype, variantIndex) byte packing in CoopEnemyNetEntry.StyleOrArchetype.
    /// 2. 2-Peer NGO client replica variant spawn & live variant switch.
    /// 3. ZombieVisualVariationPresenter ZSE/CharacterPBR MPB properties (_BaseColor, _SecondaryTint, _DirtAmount, _BloodAmount).
    /// 4. LargeMapWorldRuntime 9-slot variant-scoped pooling with zero cross-pooling.
    /// </summary>
    [TestFixture]
    public sealed class ZombieV3VariantReplicationPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string RaidCorePrefabPath = "Assets/_Project/Prefabs/Core/RaidCoreSystems.prefab";
        private const string PlayerRigPrefabPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            for (int i = _cleanupObjects.Count - 1; i >= 0; i--)
            {
                if (_cleanupObjects[i] != null)
                {
                    UnityEngine.Object.Destroy(_cleanupObjects[i]);
                }
            }

            _cleanupObjects.Clear();
            yield return null;
        }

        [Test]
        public void PackAndUnpackZombieArchetypeVariantByte_LosslessRoundTripAcrossAllVariantsAndSpecials()
        {
            // Explicit roster check: 3 Walkers + 2 Runners + 4 Specials.
            EnemyArchetype[] rosterArch =
            {
                EnemyArchetype.Walker, EnemyArchetype.Walker, EnemyArchetype.Walker,
                EnemyArchetype.Runner, EnemyArchetype.Runner,
                EnemyArchetype.Howler, EnemyArchetype.Riot, EnemyArchetype.Crawler, EnemyArchetype.Bruiser
            };
            int[] rosterVar = { 0, 1, 2, 0, 1, 0, 0, 0, 0 };

            for (int i = 0; i < rosterArch.Length; i++)
            {
                byte packed = ZombieEnemyController.PackZombieArchetypeVariantByte(rosterArch[i], rosterVar[i]);
                var entry = new CoopEnemyNetEntry { Kind = 0, StyleOrArchetype = packed };
                ZombieEnemyController.UnpackZombieArchetypeVariantByte(entry.StyleOrArchetype, out EnemyArchetype unpackedArch, out int unpackedVar);

                Assert.That(unpackedArch, Is.EqualTo(rosterArch[i]), $"Roster slot {i} archetype mismatch.");
                Assert.That(unpackedVar, Is.EqualTo(rosterVar[i]), $"Roster slot {i} variant mismatch.");
            }

            // Exhaustive bit-domain check (archetype 0..5, variant 0..3).
            for (int a = 0; a <= 5; a++)
            {
                for (int v = 0; v <= 3; v++)
                {
                    byte packed = ZombieEnemyController.PackZombieArchetypeVariantByte((EnemyArchetype)a, v);
                    ZombieEnemyController.UnpackZombieArchetypeVariantByte(packed, out EnemyArchetype outA, out int outV);
                    Assert.That(outA, Is.EqualTo((EnemyArchetype)a), $"a={a}, v={v}");
                    Assert.That(outV, Is.EqualTo(v), $"a={a}, v={v}");
                }
            }
        }

        [UnityTest]
        public IEnumerator TwoPeerNgo_ClientSpawnsExactMatchingZombieVariantReplica_AndSwitchesCleanlyOnVariantChange()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone) yield return null;
            yield return null;

            RaidGameCoordinator hostCoordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            LargeMapWorldRuntime largeMap = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(hostCoordinator, Is.Not.Null);
            Assert.That(largeMap, Is.Not.Null);

            NetworkManager[] existingNms = UnityEngine.Object.FindObjectsByType<NetworkManager>(FindObjectsInactive.Include);
            for (int i = 0; i < existingNms.Length; i++)
            {
                if (existingNms[i] != null)
                {
                    if (existingNms[i].IsListening) existingNms[i].Shutdown();
                    existingNms[i].gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(existingNms[i].gameObject);
                }
            }

            RaidAuthorityNetworkState sceneNetAuth = hostCoordinator.GetComponent<RaidAuthorityNetworkState>();
            NetworkObject sceneNetObj = hostCoordinator.GetComponent<NetworkObject>();
            if (sceneNetAuth != null) UnityEngine.Object.Destroy(sceneNetAuth);
            if (sceneNetObj != null) UnityEngine.Object.Destroy(sceneNetObj);
            yield return null;
            yield return null;

            GameObject raidCorePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(RaidCorePrefabPath);
            GameObject playerRigPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigPrefabPath);
            const ushort testPort = 7798;

            var hostNmGo = new GameObject("ZombiesV3_HostNm");
            _cleanupObjects.Add(hostNmGo);
            UnityTransport hostUtp = hostNmGo.AddComponent<UnityTransport>();
            hostUtp.SetConnectionData("127.0.0.1", testPort, "0.0.0.0");
            NetworkManager hostNm = hostNmGo.AddComponent<NetworkManager>();
            hostNm.SetSingleton();
            hostNm.NetworkConfig = new NetworkConfig { NetworkTransport = hostUtp, EnableSceneManagement = false };
            hostNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(hostNm.StartHost(), Is.True);
            yield return null;

            GameObject hostNetGo = UnityEngine.Object.Instantiate(raidCorePrefab);
            hostNetGo.name = "ZombiesV3_HostAuth";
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

            GameObject clientPlayerGo = UnityEngine.Object.Instantiate(playerRigPrefab, Vector3.zero, Quaternion.identity);
            clientPlayerGo.name = "ZombiesV3_ClientRig";
            _cleanupObjects.Add(clientPlayerGo);
            ThirdPersonCapsuleController clientController = clientPlayerGo.GetComponent<ThirdPersonCapsuleController>();
            PlayerCombatBridge clientCombat = clientPlayerGo.GetComponent<PlayerCombatBridge>();
            clientController.enabled = false;

            var clientNmGo = new GameObject("ZombiesV3_ClientNm");
            _cleanupObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", testPort);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.NetworkConfig = new NetworkConfig { NetworkTransport = clientUtp, EnableSceneManagement = false };
            clientNm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = raidCorePrefab });
            Assert.That(clientNm.StartClient(), Is.True);

            RaidAuthorityNetworkState clientNetAuth = null;
            float connectDeadline = Time.realtimeSinceStartup + 5.0f;
            while (Time.realtimeSinceStartup < connectDeadline)
            {
                if (clientNm.IsConnectedClient)
                {
                    RaidAuthorityNetworkState[] allAuths = UnityEngine.Object.FindObjectsByType<RaidAuthorityNetworkState>(FindObjectsInactive.Exclude);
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
            clientCoord.BindClientTestDependencies(clientNetAuth, clientController, clientCombat, null, null);
            clientNetAuth.BindRuntimeReferences(clientCoord, clientController);

            float spawnDeadline = Time.realtimeSinceStartup + 3.5f;
            while (Time.realtimeSinceStartup < spawnDeadline && !clientNetAuth.ClientHasAppliedSquadSpawn)
            {
                hostNetAuth.PushAuthoritativeState();
                clientCoord.ForceClientHudSyncTick();
                yield return null;
            }

            Assert.That(clientNetAuth.ClientHasAppliedSquadSpawn, Is.True);

            EnemyArchetype[] archs =
            {
                EnemyArchetype.Walker, EnemyArchetype.Walker, EnemyArchetype.Walker,
                EnemyArchetype.Runner, EnemyArchetype.Runner
            };
            int[] variants = { 0, 1, 2, 0, 1 };
            string[] expectedModels =
            {
                "Char_Zombie_Walker_MaleA",
                "Char_Zombie_Walker_FemaleA",
                "Char_Zombie_Walker_MaleB",
                "Char_Zombie_Runner_Male",
                "Char_Zombie_Runner_Female"
            };
            int[] ids = { 9600, 9601, 9602, 9603, 9604 };
            var spawnedHost = new ZombieEnemyController[archs.Length];
            Vector3 hostPos = hostCoordinator.PlayerController.transform.position;

            try
            {
                for (int i = 0; i < archs.Length; i++)
                {
                    GameObject prefab = largeMap.ResolvePrefabForArchetype(archs[i], variants[i]);
                    Assert.That(prefab, Is.Not.Null, $"Missing prefab for {archs[i]} variant {variants[i]}.");

                    Vector3 p = hostPos + new Vector3((i - 2) * 2.5f, 0f, 5.0f);
                    GameObject go = UnityEngine.Object.Instantiate(prefab, p, Quaternion.identity);
                    _cleanupObjects.Add(go);
                    ZombieEnemyController ctrl = go.GetComponent<ZombieEnemyController>();
                    Assert.That(ctrl, Is.Not.Null);
                    if (ctrl.NavAgent != null) ctrl.NavAgent.enabled = false;
                    ctrl.ConfigureDynamicEnemyId(ids[i]);
                    ctrl.ConfigureArchetypeAndVariation(archs[i], ids[i], ZombieSpawnContext.OutdoorStreet, overrideVariantIndex: variants[i]);
                    hostCoordinator.RegisterDynamicZombie(ctrl);
                    spawnedHost[i] = ctrl;
                }

                float repDeadline = Time.realtimeSinceStartup + 4.0f;
                while (Time.realtimeSinceStartup < repDeadline)
                {
                    hostNetAuth.PushEnemyAndLootSnapshot();
                    bool allPresent = true;
                    for (int i = 0; i < ids.Length; i++)
                    {
                        if (!clientNetAuth.ClientDynamicZombies.ContainsKey(ids[i]))
                        {
                            allPresent = false;
                            break;
                        }
                    }

                    if (allPresent) break;
                    yield return null;
                }

                for (int i = 0; i < ids.Length; i++)
                {
                    Assert.That(clientNetAuth.ClientDynamicZombies.TryGetValue(ids[i], out ZombieEnemyController replica), Is.True,
                        $"Client missing replica for {expectedModels[i]} (id={ids[i]}).");
                    Assert.That(replica.IsClientReplicaOnly, Is.True);
                    Assert.That(replica.NavAgent == null || !replica.NavAgent.enabled, Is.True);
                    Assert.That(replica.Archetype, Is.EqualTo(archs[i]));
                    Assert.That(replica.VariantIndex, Is.EqualTo(variants[i]), $"Replica id={ids[i]} variant mismatch.");
                    Transform vRoot = replica.transform.Find("VisualRoot");
                    Assert.That(vRoot, Is.Not.Null);
                    Assert.That(vRoot.Find(expectedModels[i]), Is.Not.Null,
                        $"Replica id={ids[i]} must instantiate model '{expectedModels[i]}'.");
                }

                // Switch Host Walker 9600 from MaleA (0) -> FemaleA (1) and confirm Client replaces replica cleanly.
                spawnedHost[0].ConfigureArchetypeAndVariation(EnemyArchetype.Walker, 9600, ZombieSpawnContext.OutdoorStreet, overrideVariantIndex: 1);
                float switchDeadline = Time.realtimeSinceStartup + 4.0f;
                while (Time.realtimeSinceStartup < switchDeadline)
                {
                    hostNetAuth.PushEnemyAndLootSnapshot();
                    if (clientNetAuth.ClientDynamicZombies.TryGetValue(9600, out ZombieEnemyController updated) &&
                        updated != null &&
                        updated.VariantIndex == 1)
                    {
                        break;
                    }

                    yield return null;
                }

                Assert.That(clientNetAuth.ClientDynamicZombies.TryGetValue(9600, out ZombieEnemyController switchedReplica), Is.True);
                Assert.That(switchedReplica.VariantIndex, Is.EqualTo(1), "Client replica must switch cleanly to VariantIndex 1.");
                Assert.That(switchedReplica.transform.Find("VisualRoot/Char_Zombie_Walker_FemaleA"), Is.Not.Null,
                    "Client replica must swap visual model to Char_Zombie_Walker_FemaleA.");
            }
            finally
            {
                for (int i = 0; i < spawnedHost.Length; i++)
                {
                    if (spawnedHost[i] != null) hostCoordinator.UnregisterDynamicZombie(spawnedHost[i]);
                }

                clientNm.Shutdown();
                hostNm.Shutdown();
            }

            yield return null;
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator ZombieVisualVariationPresenter_AppliesCharacterPbrMpbProperties()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
            yield return null;

            LargeMapWorldRuntime largeMap = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(largeMap, Is.Not.Null);
            GameObject prefab = largeMap.ResolvePrefabForArchetype(EnemyArchetype.Walker, 0);
            Assert.That(prefab, Is.Not.Null);

            GameObject go = UnityEngine.Object.Instantiate(prefab, new Vector3(110f, 5f, 110f), Quaternion.identity);
            _cleanupObjects.Add(go);
            ZombieEnemyController ctrl = go.GetComponent<ZombieEnemyController>();
            if (ctrl != null && ctrl.NavAgent != null) ctrl.NavAgent.enabled = false;

            Transform vRoot = go.transform.Find("VisualRoot");
            Assert.That(vRoot, Is.Not.Null);
            Renderer[] renderers = vRoot.GetComponentsInChildren<Renderer>(true);
            Animator anim = vRoot.GetComponentInChildren<Animator>(true);

            var baseProfile = ZombieVisualVariantPlanner.BuildProfile(EnemyArchetype.Walker, 1001, ZombieSpawnContext.OutdoorStreet, overrideVariantIndex: 0);
            var cleanProfile = new ZombieVisualProfile(
                EnemyArchetype.Walker, ZombieOutfitTheme.MedicalCoat, ZombieAmbientTrait.Standard,
                1f, 1f, 1f, baseProfile.ColliderHeightMeters, baseProfile.ColliderRadiusMeters, baseProfile.EyeHeightMeters,
                new SimColorRgb(0.62f, 0.63f, 0.60f), new SimColorRgb(0.52f, 0.49f, 0.43f),
                grimeAmount01: 0.12f, bloodAmount01: 0.08f,
                false, false, false, false, false, variantIndex: 0);
            var bloodyProfile = new ZombieVisualProfile(
                EnemyArchetype.Walker, ZombieOutfitTheme.MechanicBlue, ZombieAmbientTrait.Feeder,
                1f, 1f, 1f, baseProfile.ColliderHeightMeters, baseProfile.ColliderRadiusMeters, baseProfile.EyeHeightMeters,
                new SimColorRgb(0.20f, 0.28f, 0.42f), new SimColorRgb(0.42f, 0.46f, 0.40f),
                grimeAmount01: 0.90f, bloodAmount01: 0.88f,
                false, false, false, false, false, variantIndex: 0);

            var presenter = new ZombieVisualVariationPresenter();
            var mpb = new MaterialPropertyBlock();
            int baseColorId = Shader.PropertyToID("_BaseColor");
            int secondaryTintId = Shader.PropertyToID("_SecondaryTint");
            int dirtId = Shader.PropertyToID("_DirtAmount");
            int bloodId = Shader.PropertyToID("_BloodAmount");

            try
            {
                presenter.ApplyProfile(cleanProfile, vRoot, vRoot.localScale, vRoot.localPosition, anim, renderers);
                Assert.That(presenter.LastAppliedRendererCount, Is.GreaterThan(0));
                Assert.That(FindCharacterPbrSlot(renderers, "_Outfit", out Renderer outfitR, out int outfitM), Is.True, "Missing ZSE/CharacterPBR _Outfit slot.");
                Assert.That(FindCharacterPbrSlot(renderers, "_Head", out Renderer headR, out int headM), Is.True, "Missing ZSE/CharacterPBR _Head slot.");

                outfitR.GetPropertyBlock(mpb, outfitM);
                Color cleanBase = mpb.GetColor(baseColorId);
                Color cleanSec = mpb.GetColor(secondaryTintId);
                float cleanDirt = mpb.GetFloat(dirtId);
                float cleanBlood = mpb.GetFloat(bloodId);

                headR.GetPropertyBlock(mpb, headM);
                float cleanHeadDirt = mpb.GetFloat(dirtId);
                float cleanHeadBlood = mpb.GetFloat(bloodId);

                presenter.ApplyProfile(bloodyProfile, vRoot, vRoot.localScale, vRoot.localPosition, anim, renderers);

                outfitR.GetPropertyBlock(mpb, outfitM);
                Color bloodyBase = mpb.GetColor(baseColorId);
                Color bloodySec = mpb.GetColor(secondaryTintId);
                float bloodyDirt = mpb.GetFloat(dirtId);
                float bloodyBlood = mpb.GetFloat(bloodId);

                headR.GetPropertyBlock(mpb, headM);
                float bloodyHeadDirt = mpb.GetFloat(dirtId);
                float bloodyHeadBlood = mpb.GetFloat(bloodId);

                Assert.That(bloodyDirt, Is.GreaterThan(cleanDirt + 0.35f), "Outfit _DirtAmount must increase with grime.");
                Assert.That(bloodyBlood, Is.GreaterThan(cleanBlood + 0.35f), "Outfit _BloodAmount must increase with blood.");
                Assert.That(bloodyHeadDirt, Is.GreaterThan(cleanHeadDirt + 0.30f), "Head _DirtAmount must increase with grime.");
                Assert.That(bloodyHeadBlood, Is.GreaterThan(cleanHeadBlood + 0.35f), "Head _BloodAmount must increase with blood.");
                Assert.That(Vector4.Distance(bloodyBase, cleanBase), Is.GreaterThan(0.08f), "Outfit _BaseColor must vary across profiles.");
                Assert.That(Vector4.Distance(bloodySec, cleanSec), Is.GreaterThan(0.02f), "Outfit _SecondaryTint must be applied and vary across profiles.");
                Assert.That(presenter.LastDirtAmount, Is.GreaterThan(0.50f));
                Assert.That(presenter.LastBloodAmount, Is.GreaterThan(0.50f));
                Assert.That(presenter.LastSecondaryTint, Is.EqualTo(bloodySec));
            }
            finally
            {
                presenter.Dispose();
            }
#else
            Assert.Ignore("Editor-only AssetDatabase scene load.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator LargeMapWorldRuntime_PoolsWalkerAndRunnerVariantsSeparately_WithoutCrossPooling()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                Map01ScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
            yield return null;

            LargeMapWorldRuntime largeMap = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            Assert.That(largeMap, Is.Not.Null);
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);

            const int testSeed = 7777;
            largeMap.InitializeForNewRaid(player.transform.position, explicitSeed: testSeed);
            yield return null;

            // Distinct prefabs resolved for all 3 Walkers and 2 Runners.
            GameObject w0 = largeMap.ResolvePrefabForArchetype(EnemyArchetype.Walker, 0);
            GameObject w1 = largeMap.ResolvePrefabForArchetype(EnemyArchetype.Walker, 1);
            GameObject w2 = largeMap.ResolvePrefabForArchetype(EnemyArchetype.Walker, 2);
            GameObject r0 = largeMap.ResolvePrefabForArchetype(EnemyArchetype.Runner, 0);
            GameObject r1 = largeMap.ResolvePrefabForArchetype(EnemyArchetype.Runner, 1);
            Assert.That(w0, Is.Not.Null.And.Not.SameAs(w1).And.Not.SameAs(w2));
            Assert.That(w1, Is.Not.SameAs(w2));
            Assert.That(r0, Is.Not.Null.And.Not.SameAs(r1));

            FieldInfo poolsField = typeof(LargeMapWorldRuntime).GetField("_variantPools", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo rentMethod = typeof(LargeMapWorldRuntime).GetMethod("RentPooledZombie", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo returnMethod = typeof(LargeMapWorldRuntime).GetMethod("ReturnPooledZombie", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(poolsField, Is.Not.Null, "Missing _variantPools on LargeMapWorldRuntime.");
            Assert.That(rentMethod, Is.Not.Null, "Missing RentPooledZombie on LargeMapWorldRuntime.");
            Assert.That(returnMethod, Is.Not.Null, "Missing ReturnPooledZombie on LargeMapWorldRuntime.");

            var pools = (Stack<ZombieEnemyController>[])poolsField.GetValue(largeMap);
            Assert.That(pools.Length, Is.EqualTo(9), "Expected 9 variant pool stacks.");
            for (int i = 0; i < pools.Length; i++)
            {
                pools[i].Clear();
            }

            EnemyArchetype[] archs =
            {
                EnemyArchetype.Walker, EnemyArchetype.Walker, EnemyArchetype.Walker,
                EnemyArchetype.Runner, EnemyArchetype.Runner
            };
            int[] targetVars = { 0, 1, 2, 0, 1 };
            string[] expectedModels =
            {
                "Char_Zombie_Walker_MaleA",
                "Char_Zombie_Walker_FemaleA",
                "Char_Zombie_Walker_MaleB",
                "Char_Zombie_Runner_Male",
                "Char_Zombie_Runner_Female"
            };
            var rented = new ZombieEnemyController[archs.Length];
            Vector3 basePos = largeMap.PlayerSpawns != null && largeMap.PlayerSpawns.Count > 0
                ? largeMap.PlayerSpawns[0].Position + new Vector3(0f, 0f, 8.0f)
                : player.transform.position + new Vector3(0f, 0f, 8.0f);
            RoamBehaviorConfig roam = RoamBehaviorConfig.DefaultOutdoor;

            for (int i = 0; i < archs.Length; i++)
            {
                int idA = FindEnemyIdForVariant(archs[i], targetVars[i], testSeed, startId: 41000 + (i * 500));
                Vector3 spawnPos = basePos + new Vector3((i - 2) * 2.2f, 0f, 0f);
                var z = (ZombieEnemyController)rentMethod.Invoke(
                    largeMap,
                    new object[] { archs[i], spawnPos, Quaternion.identity, idA, roam, coordinator, false, -1, -1, ZombieSpawnContext.OutdoorStreet });
                Assert.That(z, Is.Not.Null, $"RentPooledZombie failed for {archs[i]} variant {targetVars[i]} (id={idA}).");
                Assert.That(z.Archetype, Is.EqualTo(archs[i]));
                Assert.That(z.VariantIndex, Is.EqualTo(targetVars[i]));
                Assert.That(z.transform.Find($"VisualRoot/{expectedModels[i]}"), Is.Not.Null,
                    $"Pooled {archs[i]} variant {targetVars[i]} must use '{expectedModels[i]}'.");
                rented[i] = z;
            }

            // Return all 5 and confirm each landed in its exact variant pool slot.
            for (int i = 0; i < rented.Length; i++)
            {
                returnMethod.Invoke(largeMap, new object[] { rented[i], coordinator });
            }

            for (int slot = 0; slot < 5; slot++)
            {
                Assert.That(pools[slot].Count, Is.EqualTo(1), $"Variant pool slot {slot} must hold exactly 1 zombie.");
            }

            for (int slot = 5; slot < 9; slot++)
            {
                Assert.That(pools[slot].Count, Is.EqualTo(0), $"Special pool slot {slot} must remain empty.");
            }

            // Re-rent with fresh IDs matching the same variants -> must reuse exact same instance (zero cross-pooling).
            for (int i = 0; i < archs.Length; i++)
            {
                int idB = FindEnemyIdForVariant(archs[i], targetVars[i], testSeed, startId: 45000 + (i * 500));
                Vector3 spawnPos = basePos + new Vector3((i - 2) * 2.2f, 0f, 0f);
                var reused = (ZombieEnemyController)rentMethod.Invoke(
                    largeMap,
                    new object[] { archs[i], spawnPos, Quaternion.identity, idB, roam, coordinator, false, -1, -1, ZombieSpawnContext.OutdoorStreet });
                Assert.That(reused, Is.SameAs(rented[i]),
                    $"Variant pool slot {i} must return its exact original instance without cross-pooling.");
                Assert.That(reused.VariantIndex, Is.EqualTo(targetVars[i]));
                returnMethod.Invoke(largeMap, new object[] { reused, coordinator });
            }
#else
            Assert.Ignore("Editor-only AssetDatabase scene load.");
            yield break;
#endif
        }

        private static bool FindCharacterPbrSlot(Renderer[] renderers, string suffix, out Renderer foundRenderer, out int foundMatIndex)
        {
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer rend = renderers[r];
                if (rend == null) continue;
                Material[] mats = rend.sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat != null &&
                        mat.shader != null &&
                        string.Equals(mat.shader.name, "ZSE/CharacterPBR", StringComparison.Ordinal) &&
                        mat.name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    {
                        foundRenderer = rend;
                        foundMatIndex = m;
                        return true;
                    }
                }
            }

            foundRenderer = null;
            foundMatIndex = -1;
            return false;
        }

        private static int FindEnemyIdForVariant(EnemyArchetype archetype, int targetVariant, int seed, int startId)
        {
            for (int id = startId; id < startId + 500; id++)
            {
                if (ZombieVisualVariantPlanner.SelectVariantIndex(archetype, unchecked(id ^ seed)) == targetVariant)
                {
                    return id;
                }
            }

            Assert.Fail($"Could not locate enemyId producing {archetype} variant {targetVariant} within 500 tries.");
            return startId;
        }
    }
}
