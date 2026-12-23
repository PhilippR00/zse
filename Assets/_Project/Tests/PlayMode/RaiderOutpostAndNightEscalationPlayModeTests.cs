using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// End-to-end PlayMode integration tests for ZSE Paket A:
    /// - Seed-rotating Raider Outpost in walkable non-POI houses, suppressing residential zombies
    /// - 4 Raider roles (Scout, Breacher, Marksman, Leader), armor mitigation &amp; guaranteed key_raider_outpost in 3D Prop_Raider_LootBag
    /// - Locked Outpost chest (requires key, consumes key, grants high-tier loot, fires OnOutpostChestOpened)
    /// - Tripwires (silent disarm vs. 45m TripwireAlarm NoiseEvent)
    /// - Night escalation (SpotLight budget &lt;= 5, LightShadows.None, off on death, +25% Night XP on extraction)
    /// - NGO Co-op replication (role/flashlight byte packing, CoopRaiderOutpostNetState serialization, tripwire bitmask sync)
    /// </summary>
    [TestFixture]
    public sealed class RaiderOutpostAndNightEscalationPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Map01_RaiderOutpost_SpawnsInNonPoiWalkableHouse_WithPropsTripwiresAndSuppressedZombies()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coordinator, Is.Not.Null);
            LargeMapWorldRuntime runtime = coordinator.LargeMapRuntime ?? UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null, "Map01_Lindenstrasse must have LargeMapWorldRuntime.");

            yield return null;

            RaiderOutpostRuntime outpost = runtime.OutpostRuntime;
            Assert.That(outpost, Is.Not.Null, "LargeMapWorldRuntime must expose OutpostRuntime.");
            Assert.That(outpost.HasActiveOutpost, Is.True, "OutpostRuntime must activate a Raider outpost on Map01.");
            Assert.That(string.IsNullOrWhiteSpace(outpost.ActiveBuildingId), Is.False);
            Assert.That(outpost.ActiveBuildingId.StartsWith("poi_", StringComparison.OrdinalIgnoreCase), Is.False,
                $"Outpost must NEVER hijack a main POI building (selected: '{outpost.ActiveBuildingId}').");

            Assert.That(outpost.OutpostChest, Is.Not.Null, "Outpost must place a RaiderOutpostChestInteractable.");
            Assert.That(outpost.OutpostChest.IsLocked, Is.True);
            Assert.That(outpost.Tripwires.Count, Is.InRange(2, 3), "Outpost must spawn 2-3 tripwires on approaches.");
            Assert.That(outpost.OutpostRaiders.Count, Is.GreaterThanOrEqualTo(4), "Outpost must spawn at least 4 raiders.");

            // Check that residential zombies were suppressed for the outpost building zone (if zone exists).
            BuildingEnemySpawnZone[] zones = UnityEngine.Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Include);
            for (int i = 0; i < zones.Length; i++)
            {
                BuildingEnemySpawnZone z = zones[i];
                if (z != null && string.Equals(z.BuildingId, outpost.ActiveBuildingId, StringComparison.OrdinalIgnoreCase))
                {
                    int aliveCount = 0;
                    IReadOnlyList<ZombieEnemyController> spawnedZombies = z.SpawnedEnemies;
                    for (int s = 0; s < spawnedZombies.Count; s++)
                    {
                        if (spawnedZombies[s] != null && spawnedZombies[s].gameObject.activeInHierarchy && spawnedZombies[s].IsAlive)
                        {
                            aliveCount++;
                        }
                    }

                    Assert.That(aliveCount, Is.EqualTo(0),
                        $"Residential zombies must be suppressed inside outpost building '{outpost.ActiveBuildingId}'.");
                }
            }

            // Verify BurnBarrel landmark with smoke ParticleSystem & shadowless Point light exists.
            GameObject barrel = FindSceneObjectContaining("OutpostProp_Prop_Raider_BurnBarrel")
                ?? FindSceneObjectContaining("Prop_Raider_BurnBarrel");
            Assert.That(barrel, Is.Not.Null, "Outpost must spawn a Prop_Raider_BurnBarrel landmark.");
            Assert.That(barrel.GetComponentInChildren<ParticleSystem>(includeInactive: true), Is.Not.Null,
                "BurnBarrel must include a smoke/ember ParticleSystem.");
            Light barrelLight = barrel.GetComponentInChildren<Light>(includeInactive: true);
            if (barrelLight != null)
            {
                Assert.That(barrelLight.shadows, Is.EqualTo(LightShadows.None),
                    "BurnBarrel Forward+ PointLight must not cast shadows.");
            }
        }

        [UnityTest]
        public IEnumerator RaiderRoles_LeaderArmorMitigation_AndGuaranteedKeyDropIn3DLootBag()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            ThirdPersonCapsuleController player = UnityEngine.Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(player, Is.Not.Null);
            yield return null;

            Vector3 basePos = player.transform.position + player.transform.forward * 10f;
            if (NavMesh.SamplePosition(basePos, out NavMeshHit hit, 10f, NavMesh.AllAreas))
            {
                basePos = hit.position;
            }

            RaiderRole[] roles = { RaiderRole.Scout, RaiderRole.Breacher, RaiderRole.Marksman, RaiderRole.Leader };
            var spawned = new List<RaiderEnemyController>(4);
            try
            {
                for (int i = 0; i < roles.Length; i++)
                {
                    GameObject rolePrefab = Resources.Load<GameObject>($"Enemies/Raider_{roles[i]}");
                    Assert.That(rolePrefab, Is.Not.Null, $"Resources/Enemies/Raider_{roles[i]}.prefab must exist.");
                    GameObject go = UnityEngine.Object.Instantiate(rolePrefab, basePos + Vector3.right * (i * 2.2f), Quaternion.identity);
                    RaiderEnemyController ctrl = go.GetComponent<RaiderEnemyController>();
                    Assert.That(ctrl, Is.Not.Null);
                    ctrl.ConfigureRaiderRole(7500 + i, roles[i], isDynamicRaider: true, isOutpostRaider: true, squadId: 99);
                    if (ctrl.NavAgent != null && NavMesh.SamplePosition(go.transform.position, out NavMeshHit rh, 4f, NavMesh.AllAreas))
                    {
                        ctrl.NavAgent.Warp(rh.position);
                    }
                    coordinator.RegisterDynamicRaider(ctrl);
                    spawned.Add(ctrl);
                }

                yield return null;

                RaiderEnemyController scout = spawned[0];
                RaiderEnemyController leader = spawned[3];
                Assert.That(leader.ActiveRole, Is.EqualTo(RaiderRole.Leader));
                Assert.That(leader.IsLeader, Is.True);
                Transform leaderVisual = leader.transform.Find("Visual");
                if (leaderVisual != null)
                {
                    Assert.That(leaderVisual.localScale.y, Is.EqualTo(1.0f).Within(0.02f),
                        "Leader must use native 1.88m FBX scale without artificial localScale multiplier.");
                }

                float leaderBoundsHeight = ComputeRendererBoundsHeight(leader.gameObject);
                float scoutBoundsHeight = ComputeRendererBoundsHeight(scout.gameObject);
                Assert.That(leaderBoundsHeight, Is.GreaterThanOrEqualTo(1.80f),
                    $"Leader native rendered height must be ~1.88m (got {leaderBoundsHeight:F3}m).");
                Assert.That(leaderBoundsHeight, Is.GreaterThan(scoutBoundsHeight + 0.04f),
                    $"Leader ({leaderBoundsHeight:F3}m) must be visibly taller than Scout ({scoutBoundsHeight:F3}m).");

                // 9mm torso hit must be mitigated by Leader armor.
                leader.ApplyHostDamage(20, leader.transform.position + Vector3.up * 1.1f, Vector3.forward, 0f, CombatHitZone.Body, "gun_pistol_9mm", isMelee: false, out bool mitigated9mm, 0f);
                Assert.That(mitigated9mm, Is.True, "Leader torso must mitigate 9mm hits.");

                // 7.62 / headshot must penetrate Leader armor.
                ArmorMitigationResult penHead = leader.EvaluateArmorMitigation(40, CombatHitZone.Head, "gun_pistol_9mm", isMelee: false, 0f);
                Assert.That(penHead.WasMitigatedByArmor, Is.False, "Headshot must bypass Leader torso armor.");
                ArmorMitigationResult pen762 = leader.EvaluateArmorMitigation(40, CombatHitZone.Body, "gun_dmr_sks", isMelee: false, 0f);
                Assert.That(pen762.WasMitigatedByArmor, Is.False, "7.62 rifle rounds must penetrate Leader torso armor.");

                // Subscribe to OnRaiderKilled and kill Leader.
                bool eventFired = false;
                RaiderRole killedRole = RaiderRole.Scout;
                bool killedWasLeader = false;
                void Handler(RaiderRole r, bool isL)
                {
                    eventFired = true;
                    killedRole = r;
                    killedWasLeader = isL;
                }

                coordinator.OnRaiderKilled += Handler;
                try
                {
                    leader.ApplyHostDamage(500, leader.transform.position + Vector3.up * 1.6f, Vector3.forward, 0f, CombatHitZone.Head, "gun_dmr_sks", isMelee: false, out _, 0f);
                    yield return null;
                }
                finally
                {
                    coordinator.OnRaiderKilled -= Handler;
                }

                Assert.That(leader.IsAlive, Is.False);
                Assert.That(eventFired, Is.True, "Killing a Raider must fire RaidGameCoordinator.OnRaiderKilled.");
                Assert.That(killedRole, Is.EqualTo(RaiderRole.Leader));
                Assert.That(killedWasLeader, Is.True);

                // Verify genuine 3D Prop_Raider_LootBag dropped carrying key_raider_outpost.
                LootContainerInteractable[] drops = UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include);
                LootContainerInteractable keyBag = null;
                for (int i = 0; i < drops.Length; i++)
                {
                    if (drops[i] != null && string.Equals(drops[i].ItemId, RaiderLootPlanner.OutpostKeyItemId, StringComparison.Ordinal))
                    {
                        keyBag = drops[i];
                        break;
                    }
                }

                Assert.That(keyBag, Is.Not.Null, "Leader death must drop key_raider_outpost.");
                MeshFilter mf = keyBag.GetComponentInChildren<MeshFilter>(includeInactive: true);
                Assert.That(mf, Is.Not.Null, "Raider drop must render a 3D mesh.");
                Assert.That(mf.sharedMesh != null && !string.Equals(mf.sharedMesh.name, "Cube", StringComparison.OrdinalIgnoreCase), Is.True,
                    "Raider LootBag must use Prop_Raider_LootBag 3D mesh instead of PrimitiveType.Cube.");
            }
            finally
            {
                for (int i = 0; i < spawned.Count; i++)
                {
                    if (spawned[i] != null)
                    {
                        coordinator.UnregisterDynamicRaider(spawned[i]);
                        UnityEngine.Object.Destroy(spawned[i].gameObject);
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator OutpostChest_RequiresKey_BlocksSecureTransfer_ConsumesKey_AndFiresEvent()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coordinator, Is.Not.Null);
            LargeMapWorldRuntime runtime = coordinator.LargeMapRuntime ?? UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null);
            yield return null;

            RaiderOutpostChestInteractable chest = runtime.OutpostRuntime != null ? runtime.OutpostRuntime.OutpostChest : null;
            Assert.That(chest, Is.Not.Null, "Active outpost must have a locked chest.");
            Assert.That(FindChildIgnoreCase(chest.transform, "LockStatusBeacon"), Is.Null,
                "Outpost chest must NOT render the legacy PrimitiveType.Sphere LockStatusBeacon.");
            Transform lid = FindChildIgnoreCase(chest.transform, "ChestLid");
            Transform padlock = FindChildIgnoreCase(chest.transform, "ChestPadlock");
            Assert.That(lid, Is.Not.Null, "Outpost chest must contain 'ChestLid'.");
            Assert.That(padlock, Is.Not.Null, "Outpost chest must contain 'ChestPadlock'.");
            Assert.That(padlock.gameObject.activeSelf, Is.True, "Padlock must be visible while chest is locked.");
            Quaternion initialLidRot = lid.localRotation;

            // 1. Attempt to open without key -> rejected with clear German feedback.
            bool openedWithoutKey = chest.TryOpenOnHost(coordinator, out string lockedFeedback);
            Assert.That(openedWithoutKey, Is.False);
            Assert.That(chest.IsLocked, Is.True);
            Assert.That(string.IsNullOrWhiteSpace(lockedFeedback), Is.False);

            // 2. Grant key_raider_outpost and confirm it CANNOT be placed in Secure Container.
            Assert.That(coordinator.RequestAddRaidLoot(RaiderLootPlanner.OutpostKeyItemId, 1, preferSecureContainer: true), Is.True);
            Assert.That(coordinator.Session.CurrentRaid.SecureGrid.GetCount(RaiderLootPlanner.OutpostKeyItemId), Is.EqualTo(0),
                "Raid-only outpost key must never enter Secure Container.");
            Assert.That(coordinator.Session.CurrentRaid.BackpackGrid.GetCount(RaiderLootPlanner.OutpostKeyItemId), Is.EqualTo(1));

            GridItemPlacement keyPlacement = null;
            var bpItems = coordinator.Session.CurrentRaid.BackpackGrid.Placements;
            for (int i = 0; i < bpItems.Count; i++)
            {
                if (string.Equals(bpItems[i].ItemId, RaiderLootPlanner.OutpostKeyItemId, StringComparison.Ordinal))
                {
                    keyPlacement = bpItems[i];
                    break;
                }
            }
            Assert.That(keyPlacement, Is.Not.Null);
            Assert.That(coordinator.RequestTransferRaidItem(keyPlacement.InstanceId, fromSecureContainer: false), Is.False,
                "Transferring key_raider_outpost to Secure Container must be blocked.");

            // 3. Open chest with key -> consumes key, fires event, grants loot.
            bool eventFired = false;
            string evtBuildingId = string.Empty;
            int evtStackCount = 0;
            void ChestHandler(string buildingId, int stackCount, bool isNight)
            {
                eventFired = true;
                evtBuildingId = buildingId;
                evtStackCount = stackCount;
            }

            coordinator.OnOutpostChestOpened += ChestHandler;
            try
            {
                Assert.That(chest.TryOpenOnHost(coordinator, out string openedFeedback), Is.True);
                Assert.That(string.IsNullOrWhiteSpace(openedFeedback), Is.False);
            }
            finally
            {
                coordinator.OnOutpostChestOpened -= ChestHandler;
            }

            Assert.That(chest.IsOpened, Is.True);
            Assert.That(Quaternion.Angle(initialLidRot, lid.localRotation), Is.GreaterThanOrEqualTo(50f),
                "Opening chest must rotate ChestLid backward (~-58 deg).");
            Assert.That(padlock.gameObject.activeSelf, Is.False,
                "Opening chest must deactivate ChestPadlock.");
            Assert.That(coordinator.Session.CurrentRaid.GetTotalCount(RaiderLootPlanner.OutpostKeyItemId), Is.EqualTo(0),
                "Opening the outpost chest must consume key_raider_outpost.");
            Assert.That(eventFired, Is.True, "Opening the outpost chest must fire OnOutpostChestOpened.");
            Assert.That(evtBuildingId, Is.EqualTo(chest.BuildingId));
            Assert.That(evtStackCount, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator Tripwire_DisarmSilently_Vs_TriggerEmits45mNoiseEvent()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coordinator, Is.Not.Null);
            LargeMapWorldRuntime runtime = coordinator.LargeMapRuntime ?? UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null);
            yield return null;

            IReadOnlyList<RaiderTripwireInteractable> tripwires = runtime.OutpostRuntime.Tripwires;
            Assert.That(tripwires.Count, Is.GreaterThanOrEqualTo(2));

            coordinator.NoiseBus.Clear();

            // Silent disarm on Tripwire 0
            RaiderTripwireInteractable tw0 = tripwires[0];
            Assert.That(tw0.IsArmed, Is.True);
            Assert.That(tw0.TryDisarmOnHost(coordinator), Is.True);
            Assert.That(tw0.IsDisarmed, Is.True);
            Assert.That(tw0.IsTriggered, Is.False);
            bool sawAlarmAfterDisarm = coordinator.NoiseBus.TryGetLatest(out NoiseEvent disarmNoise) &&
                                       disarmNoise.SourceType == NoiseSourceType.TripwireAlarm;
            Assert.That(sawAlarmAfterDisarm, Is.False, "Disarming a tripwire must not trigger TripwireAlarm noise.");

            // Trigger Tripwire 1 -> 45m NoiseEvent
            RaiderTripwireInteractable tw1 = tripwires[1];
            Assert.That(tw1.IsArmed, Is.True);
            tw1.TriggerAlarmOnHost(tw1.transform.position, coordinator);
            Assert.That(tw1.IsTriggered, Is.True);
            Assert.That(coordinator.NoiseBus.TryGetLatest(out NoiseEvent alarmNoise), Is.True);
            Assert.That(alarmNoise.SourceType, Is.EqualTo(NoiseSourceType.TripwireAlarm));
            Assert.That(alarmNoise.RadiusMeters, Is.GreaterThanOrEqualTo(44.5f),
                "Triggered tripwire must emit a ~45m TripwireAlarm NoiseEvent.");
        }

        [UnityTest]
        public IEnumerator NightEscalation_SpotLightBudgetMax5_OffOnDeath_AndPlus25PercentNightXp()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            LargeMapWorldRuntime runtime = coordinator.LargeMapRuntime ?? UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(runtime, Is.Not.Null);
            yield return null;

            // Ensure QuarantineNight is active.
            if (!coordinator.Atmosphere.IsNight)
            {
                coordinator.RequestToggleTimeOfDay();
            }

            Assert.That(coordinator.Atmosphere.IsNight, Is.True);
            runtime.TickHost(0.25f, coordinator.PlayerController.transform.position, coordinator);
            yield return null;

            Assert.That(runtime.IsCurrentRaidNight, Is.True);
            Assert.That(runtime.ActiveRaiderSpotLightCount, Is.LessThanOrEqualTo(5),
                "Active Raider SpotLight budget must never exceed 5.");

            // Verify every enabled Raider Spot Light uses LightShadows.None and killing turns off flashlight.
            IReadOnlyList<RaiderEnemyController> raiders = coordinator.ActiveRaiders;
            int enabledSpots = 0;
            RaiderEnemyController litRaider = null;
            for (int i = 0; i < raiders.Count; i++)
            {
                RaiderEnemyController r = raiders[i];
                if (r == null || !r.IsAlive) continue;
                Light[] lights = r.GetComponentsInChildren<Light>(includeInactive: true);
                for (int l = 0; l < lights.Length; l++)
                {
                    if (lights[l] != null && lights[l].type == LightType.Spot && lights[l].enabled)
                    {
                        enabledSpots++;
                        Assert.That(lights[l].shadows, Is.EqualTo(LightShadows.None),
                            "Raider flashlight SpotLights must use LightShadows.None.");
                    }
                }

                if (litRaider == null && r.IsFlashlightLit)
                {
                    litRaider = r;
                }
            }

            Assert.That(enabledSpots, Is.LessThanOrEqualTo(5));
            if (litRaider != null)
            {
                litRaider.ApplyHostDamage(500, litRaider.transform.position + Vector3.up, Vector3.forward, 0f, CombatHitZone.Head, "gun_dmr_sks", isMelee: false, out _, 0f);
                yield return null;
                Assert.That(litRaider.IsFlashlightLit, Is.False, "Killed Raider flashlight must turn off.");
                Assert.That(litRaider.HasActiveSpotLight, Is.False, "Killed Raider must release SpotLight slot.");
            }

            // Night extraction grants +25% XP bonus.
            Assert.That(coordinator.RequestCompleteExtraction(isInfected: false), Is.True);
            RaidSummarySnapshot nightSummary = coordinator.Session.LastSummary;
            Assert.That(nightSummary, Is.Not.Null);
            Assert.That(nightSummary.IsNightRaid, Is.True);
            Assert.That(nightSummary.NightXpMultiplier, Is.EqualTo(1.25f).Within(0.01f));
            Assert.That(nightSummary.NightBonusXp, Is.GreaterThan(0), "Night extraction must grant positive bonus XP.");
        }

        [UnityTest]
        public IEnumerator CoopReplication_RoleFlashlightPacking_AndOutpostNetStateRoundTrip()
        {
            // 1. Verify packing/unpacking of all 4 roles × flashlight off/on.
            RaiderRole[] roles = { RaiderRole.Scout, RaiderRole.Breacher, RaiderRole.Marksman, RaiderRole.Leader };
            for (int i = 0; i < roles.Length; i++)
            {
                for (int fl = 0; fl < 2; fl++)
                {
                    bool on = fl == 1;
                    byte packed = RaiderEnemyController.PackRaiderStyleRoleByte(roles[i], on);
                    RaiderEnemyController.UnpackRaiderStyleRoleByte(packed, out RaiderRole unpackedRole, out bool unpackedFlashlight);
                    Assert.That(unpackedRole, Is.EqualTo(roles[i]));
                    Assert.That(unpackedFlashlight, Is.EqualTo(on));
                }
            }

            // 2. Verify CoopRaiderOutpostNetState NGO binary serialization round-trip.
            var original = new CoopRaiderOutpostNetState
            {
                HasOutpost = true,
                OutpostSeed = 424242,
                BuildingId = "house_linden_07",
                Center = new Vector3(123.5f, 2.25f, -45.75f),
                YawDegrees = 90.0f,
                ChestOpened = true,
                TripwireStateMask = 0b0001_0101
            };

            CoopRaiderOutpostNetState decoded = default;
            using (var writer = new FastBufferWriter(256, Allocator.Temp))
            {
                writer.WriteNetworkSerializable(in original);

                using (var reader = new FastBufferReader(writer, Allocator.Temp))
                {
                    reader.ReadNetworkSerializable(out decoded);
                }
            }

            Assert.That(decoded.Equals(original), Is.True, "CoopRaiderOutpostNetState must round-trip cleanly through NGO serialization.");

            // 3. Verify ApplyClientReplicatedOutpost syncs chest opened & tripwire bitmask states.
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");
            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            LargeMapWorldRuntime runtime = coordinator.LargeMapRuntime ?? UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            yield return null;

            RaiderOutpostRuntime outpost = runtime.OutpostRuntime;
            Assert.That(outpost.Tripwires.Count, Is.GreaterThanOrEqualTo(2));

            outpost.Tripwires[0].TryDisarmOnHost(coordinator);
            outpost.Tripwires[1].TriggerAlarmOnHost(outpost.Tripwires[1].transform.position, coordinator);
            byte mask = outpost.BuildTripwireStateMask();
            Assert.That(mask, Is.Not.EqualTo(0), "Tripwire bitmask must encode disarmed/triggered states.");

            outpost.ApplyClientReplicatedOutpost(
                outpost.ActivePlan.RaidSeed,
                outpost.ActiveBuildingId,
                outpost.ActiveOutpostCenter,
                outpost.ActiveOutpostYawDegrees,
                chestOpened: true,
                tripwireStateMask: mask);
            Assert.That(outpost.OutpostChest.IsOpened, Is.True);
        }

        [UnityTest]
        public IEnumerator OutpostChest_TryOpenForRemoteClient_InsertsGrantedLootIntoHostParticipantLoadout_AndConsumesKey()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coordinator, Is.Not.Null);
            LargeMapWorldRuntime runtime = coordinator.LargeMapRuntime ?? UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null);
            yield return null;

            RaiderOutpostChestInteractable chest = runtime.OutpostRuntime != null ? runtime.OutpostRuntime.OutpostChest : null;
            Assert.That(chest, Is.Not.Null, "Active outpost must have a locked chest.");

            ItemsAndLoadoutsConfig cfg = coordinator.Session.Config;
            const ulong remoteClientId = 42UL;
            var remoteLoadout = new ActiveRaidLoadout(
                meleeWeaponId: "melee_crowbar",
                firearmWeaponId: "gun_carbine_556",
                secureContainerCapacity: cfg.SecureContainerCapacity,
                config: cfg,
                ammoItemId: "ammo_556");
            Assert.That(remoteLoadout.TryAddInitialBackpackItem(RaiderLootPlanner.OutpostKeyItemId, 1), Is.True);

            CoopRaidParticipantState participant = coordinator.ParticipantSystem.RegisterOrUpdateParticipant(
                remoteClientId,
                "CoopTester",
                remoteLoadout,
                maxHealth: 100f,
                maxLegStamina: 100f,
                maxArmStamina: 100f,
                ammoInMag: 10,
                ammoReserve: 0,
                initialPosition: new SimVector3(chest.transform.position.x, chest.transform.position.y, chest.transform.position.z));
            Assert.That(participant, Is.Not.Null);

            bool opened = chest.TryOpenForRemoteClient(
                participant,
                coordinator,
                out List<OutpostLootStackSpec> grantedLoot,
                out string feedbackMessage);

            Assert.That(opened, Is.True, "Remote client with key_raider_outpost must be able to open the chest on Host.");
            Assert.That(chest.IsOpened, Is.True);
            Assert.That(participant.Loadout.GetTotalCount(RaiderLootPlanner.OutpostKeyItemId), Is.EqualTo(0),
                "Host must consume key_raider_outpost from remote participant loadout.");
            Assert.That(grantedLoot, Is.Not.Null);
            Assert.That(grantedLoot.Count, Is.GreaterThan(0), "Opening outpost chest must grant at least one loot stack.");
            Assert.That(string.IsNullOrWhiteSpace(feedbackMessage), Is.False);

            var expectedCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < grantedLoot.Count; i++)
            {
                OutpostLootStackSpec spec = grantedLoot[i];
                if (expectedCounts.TryGetValue(spec.ItemId, out int existing))
                {
                    expectedCounts[spec.ItemId] = existing + spec.Quantity;
                }
                else
                {
                    expectedCounts[spec.ItemId] = spec.Quantity;
                }
            }

            foreach (KeyValuePair<string, int> kvp in expectedCounts)
            {
                Assert.That(participant.Loadout.GetTotalCount(kvp.Key), Is.GreaterThanOrEqualTo(kvp.Value),
                    $"Host-authoritative participant loadout must contain granted item '{kvp.Key}' x{kvp.Value} (no Host/Client desync).");
            }

            // Full-backpack overflow check: un-inserted items must drop as 3D LootBag instead of vanishing silently.
            GameObject tempChestGo = new GameObject("TempFullBackpackOutpostChest");
            tempChestGo.transform.position = chest.transform.position + Vector3.right * 3.0f;
            RaiderOutpostChestInteractable fullTestChest = tempChestGo.AddComponent<RaiderOutpostChestInteractable>();
            fullTestChest.Configure("test_overflow_house", sectorRiskTier: 6, isNightRaid: true, raidSeed: 7777);
            int containersBefore = UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include).Length;
            try
            {
                var fullLoadout = new ActiveRaidLoadout(
                    meleeWeaponId: "melee_crowbar",
                    firearmWeaponId: "gun_pistol_9mm",
                    secureContainerCapacity: cfg.SecureContainerCapacity,
                    config: cfg,
                    backpackWidth: 2,
                    backpackHeight: 2,
                    secureWidth: 1,
                    secureHeight: 1);
                Assert.That(fullLoadout.TryAddInitialBackpackItem(RaiderLootPlanner.OutpostKeyItemId, 1), Is.True);
                Assert.That(fullLoadout.TryAddInitialBackpackItem("mod_extended_mag", 1), Is.True);
                Assert.That(fullLoadout.TryAddInitialBackpackItem("mod_tactical_light", 1), Is.True);
                Assert.That(fullLoadout.TryAddInitialBackpackItem("mod_bipod", 1), Is.True);
                Assert.That(fullLoadout.BackpackGrid.UsedCells, Is.EqualTo(fullLoadout.BackpackGrid.TotalCells),
                    "Overflow test backpack must be completely full before opening chest.");

                CoopRaidParticipantState fullParticipant = coordinator.ParticipantSystem.RegisterOrUpdateParticipant(
                    43UL,
                    "FullBagTester",
                    fullLoadout,
                    maxHealth: 100f);
                // Fill secure container too (maxStack=2) so chest loot can only use the 1 freed key cell or overflow as 3D LootBag.
                Assert.That(fullParticipant.Loadout.TryAddInitialSecureItem("med_antidote", 2), Is.True);

                bool fullOpened = fullTestChest.TryOpenForRemoteClient(
                    fullParticipant,
                    coordinator,
                    out List<OutpostLootStackSpec> fullGranted,
                    out string fullMsg);

                Assert.That(fullOpened, Is.True);
                Assert.That(fullParticipant.Loadout.GetTotalCount(RaiderLootPlanner.OutpostKeyItemId), Is.EqualTo(0));
                Assert.That(string.IsNullOrWhiteSpace(fullMsg), Is.False);
                for (int i = 0; i < fullGranted.Count; i++)
                {
                    Assert.That(fullParticipant.Loadout.GetTotalCount(fullGranted[i].ItemId), Is.GreaterThanOrEqualTo(fullGranted[i].Quantity),
                        $"Only actually inserted items may be reported in grantedLoot ('{fullGranted[i].ItemId}').");
                }

                int containersAfter = UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Include).Length;
                Assert.That(containersAfter, Is.GreaterThan(containersBefore),
                    "Full-backpack overflow from TryOpenForRemoteClient must drop 3D LootBag container(s) on Host.");
            }
            finally
            {
                UnityEngine.Object.Destroy(tempChestGo);
            }
        }

        [UnityTest]
        public IEnumerator LiveShowcase_CaptureOutpostDayNight_FourRolesAndFlashlights()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            LargeMapWorldRuntime runtime = coordinator.LargeMapRuntime ?? UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            SuburbAtmosphereController atmoCtrl = UnityEngine.Object.FindAnyObjectByType<SuburbAtmosphereController>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(runtime, Is.Not.Null);
            Assert.That(runtime.OutpostRuntime, Is.Not.Null);
            Assert.That(runtime.OutpostRuntime.HasActiveOutpost, Is.True);

            // Let smoke plume particles rise for ~1.5s so the landmark smoke is clearly visible.
            for (int f = 0; f < 30; f++)
            {
                yield return null;
            }

            string outDir = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "PaketAShowcase_Live");
            System.IO.Directory.CreateDirectory(outDir);

            GameObject camGo = new GameObject("PaketA_ShowcaseCamera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 300f;
            cam.enabled = false;

            var extraSpawned = new List<GameObject>();
            try
            {
                // 1) Outpost Day view (house + burn barrel smoke plume + barricades + banner + tripwire)
                GameObject barrel = FindSceneObjectContaining("OutpostProp_Prop_Raider_BurnBarrel");
                Vector3 outpostFocus = barrel != null
                    ? barrel.transform.position + Vector3.up * 2.2f
                    : runtime.OutpostRuntime.ActiveOutpostCenter + Vector3.up * 2.0f;
                Vector3 outpostDir = barrel != null
                    ? (barrel.transform.position - runtime.OutpostRuntime.ActiveOutpostCenter)
                    : Vector3.forward;
                outpostDir.y = 0f;
                if (outpostDir.sqrMagnitude < 0.01f) outpostDir = Vector3.forward;
                outpostDir.Normalize();
                Vector3 sideVec = Vector3.Cross(Vector3.up, outpostDir).normalized;

                if (coordinator.Atmosphere != null)
                {
                    coordinator.Atmosphere.SetTimeOfDay(RaidTimeOfDayPreset.LateAutumnDay);
                    atmoCtrl?.ApplyPresetImmediate(RaidTimeOfDayPreset.LateAutumnDay);
                }
                yield return null;

                cam.transform.position = outpostFocus + outpostDir * 15f + sideVec * 6f + Vector3.up * 4.5f;
                cam.transform.LookAt(outpostFocus + Vector3.up * 1.2f);
                RenderCameraToPng(cam, System.IO.Path.Combine(outDir, "live_01_outpost_day.png"), 1280, 720);

                // 2) Outpost Night view (burn barrel glow + smoke + night lighting)
                if (coordinator.Atmosphere != null)
                {
                    coordinator.Atmosphere.SetTimeOfDay(RaidTimeOfDayPreset.QuarantineNight);
                    atmoCtrl?.ApplyPresetImmediate(RaidTimeOfDayPreset.QuarantineNight);
                }
                yield return null;
                yield return null;

                RenderCameraToPng(cam, System.IO.Path.Combine(outDir, "live_02_outpost_night.png"), 1280, 720);

                // 3) All 4 Raider roles side-by-side + 3D Prop_Raider_LootBag grounded at Day
                if (coordinator.Atmosphere != null)
                {
                    coordinator.Atmosphere.SetTimeOfDay(RaidTimeOfDayPreset.LateAutumnDay);
                    atmoCtrl?.ApplyPresetImmediate(RaidTimeOfDayPreset.LateAutumnDay);
                }

                GameObject raiderPrefab = Resources.Load<GameObject>("Enemies/Raider_Hostile");
                GameObject lootBagPrefab = Resources.Load<GameObject>("Props/Prop_Raider_LootBag");
                Vector3 stageCenter = coordinator.PlayerController != null
                    ? coordinator.PlayerController.transform.position + Vector3.forward * 14f
                    : new Vector3(300f, 5f, 300f);
                if (NavMesh.SamplePosition(stageCenter, out NavMeshHit stageHit, 15f, NavMesh.AllAreas))
                {
                    stageCenter = stageHit.position;
                }

                RaiderRole[] roles = { RaiderRole.Scout, RaiderRole.Breacher, RaiderRole.Marksman, RaiderRole.Leader };
                var roleRaiders = new List<RaiderEnemyController>(4);
                for (int i = 0; i < roles.Length; i++)
                {
                    GameObject rolePrefab = Resources.Load<GameObject>($"Enemies/Raider_{roles[i]}") ?? raiderPrefab;
                    Vector3 pos = stageCenter + Vector3.right * ((i - 1.5f) * 1.55f);
                    if (NavMesh.SamplePosition(pos, out NavMeshHit rh, 4f, NavMesh.AllAreas)) pos = rh.position;
                    GameObject go = UnityEngine.Object.Instantiate(rolePrefab, pos, Quaternion.Euler(0f, 180f, 0f));
                    extraSpawned.Add(go);
                    RaiderEnemyController ctrl = go.GetComponent<RaiderEnemyController>();
                    ctrl.ConfigureRaiderRole(8800 + i, roles[i], isDynamicRaider: true, isOutpostRaider: true, squadId: 88);
                    if (ctrl.NavAgent != null) ctrl.NavAgent.enabled = false;
                    roleRaiders.Add(ctrl);
                }

                if (lootBagPrefab != null)
                {
                    Vector3 bagPos = stageCenter + Vector3.forward * -1.4f;
                    if (Physics.Raycast(bagPos + Vector3.up * 4f, Vector3.down, out RaycastHit bh, 12f))
                    {
                        bagPos = bh.point;
                    }
                    GameObject bag = UnityEngine.Object.Instantiate(lootBagPrefab, bagPos, Quaternion.Euler(0f, 25f, 0f));
                    extraSpawned.Add(bag);
                }

                yield return null;
                yield return null;

                cam.transform.position = stageCenter + new Vector3(0f, 1.85f, -5.2f);
                cam.transform.LookAt(stageCenter + Vector3.up * 1.0f);
                RenderCameraToPng(cam, System.IO.Path.Combine(outDir, "live_03_four_raider_roles_lootbag.png"), 1280, 720);

                // 4) Raider Night Flashlights (SpotLight + volumetric cone!)
                if (coordinator.Atmosphere != null)
                {
                    coordinator.Atmosphere.SetTimeOfDay(RaidTimeOfDayPreset.QuarantineNight);
                    atmoCtrl?.ApplyPresetImmediate(RaidTimeOfDayPreset.QuarantineNight);
                }
                for (int i = 0; i < roleRaiders.Count; i++)
                {
                    roleRaiders[i].SetFlashlightSpotLightGranted(true);
                }
                yield return null;
                yield return null;

                cam.transform.position = stageCenter + new Vector3(2.8f, 2.3f, -6.4f);
                cam.transform.LookAt(stageCenter + Vector3.up * 0.9f + Vector3.forward * -1.0f);
                RenderCameraToPng(cam, System.IO.Path.Combine(outDir, "live_04_raider_night_flashlights.png"), 1280, 720);

                Assert.That(System.IO.File.Exists(System.IO.Path.Combine(outDir, "live_01_outpost_day.png")), Is.True);
                Assert.That(System.IO.File.Exists(System.IO.Path.Combine(outDir, "live_04_raider_night_flashlights.png")), Is.True);
            }
            finally
            {
                for (int i = 0; i < extraSpawned.Count; i++)
                {
                    if (extraSpawned[i] != null) UnityEngine.Object.Destroy(extraSpawned[i]);
                }
                if (camGo != null) UnityEngine.Object.Destroy(camGo);
            }
        }

        [UnityTest]
        public IEnumerator Map01_OutpostAllFourRolesPropsChestAndDroppedKey_RenderZeroUnityPrimitives()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            LargeMapWorldRuntime runtime = coordinator.LargeMapRuntime ?? UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(runtime, Is.Not.Null);
            yield return null;

            RaiderOutpostRuntime outpost = runtime.OutpostRuntime;
            Assert.That(outpost, Is.Not.Null);
            Assert.That(outpost.HasActiveOutpost, Is.True);
            Assert.That(outpost.OutpostChest, Is.Not.Null);

            var failures = new List<string>();
            var extraSpawned = new List<GameObject>();
            var spawnedRaiders = new List<RaiderEnemyController>(4);
            try
            {
                Vector3 basePos = coordinator.PlayerController != null
                    ? coordinator.PlayerController.transform.position + coordinator.PlayerController.transform.forward * 8f
                    : new Vector3(120f, 10f, 120f);
                if (NavMesh.SamplePosition(basePos, out NavMeshHit baseHit, 10f, NavMesh.AllAreas))
                {
                    basePos = baseHit.position;
                }

                // 1) All 4 Raider role prefabs
                RaiderRole[] roles = { RaiderRole.Scout, RaiderRole.Breacher, RaiderRole.Marksman, RaiderRole.Leader };
                for (int i = 0; i < roles.Length; i++)
                {
                    GameObject prefab = Resources.Load<GameObject>($"Enemies/Raider_{roles[i]}");
                    Assert.That(prefab, Is.Not.Null, $"Missing Resources/Enemies/Raider_{roles[i]}.prefab.");
                    GameObject inst = UnityEngine.Object.Instantiate(prefab, basePos + Vector3.right * (i * 2.0f), Quaternion.identity);
                    extraSpawned.Add(inst);
                    RaiderEnemyController ctrl = inst.GetComponent<RaiderEnemyController>();
                    Assert.That(ctrl, Is.Not.Null);
                    ctrl.ConfigureRaiderRole(9100 + i, roles[i], isDynamicRaider: true, isOutpostRaider: true, squadId: 77);
                    coordinator.RegisterDynamicRaider(ctrl);
                    spawnedRaiders.Add(ctrl);
                }

                // 2) Dropped Prop_Raider_LootBag
                GameObject lootBagPrefab = Resources.Load<GameObject>("Props/Prop_Raider_LootBag");
                Assert.That(lootBagPrefab, Is.Not.Null, "Missing Resources/Props/Prop_Raider_LootBag.prefab.");
                GameObject bagGo = UnityEngine.Object.Instantiate(lootBagPrefab, basePos + Vector3.forward * 2.0f, Quaternion.identity);
                extraSpawned.Add(bagGo);

                // 3) Dropped key_raider_outpost world item via RaidGameCoordinator.RequestDropRaidItem
                Assert.That(coordinator.RequestAddRaidLoot(RaiderLootPlanner.OutpostKeyItemId, 1, preferSecureContainer: false), Is.True);
                GridItemPlacement keyPlacement = null;
                var bp = coordinator.Session.CurrentRaid.BackpackGrid.Placements;
                for (int i = 0; i < bp.Count; i++)
                {
                    if (string.Equals(bp[i].ItemId, RaiderLootPlanner.OutpostKeyItemId, StringComparison.Ordinal))
                    {
                        keyPlacement = bp[i];
                        break;
                    }
                }

                Assert.That(keyPlacement, Is.Not.Null);
                Assert.That(coordinator.RequestDropRaidItem(keyPlacement.InstanceId, fromSecureContainer: false), Is.True,
                    "Dropping key_raider_outpost must succeed.");
                yield return null;

                LootContainerInteractable droppedKey = null;
                LootContainerInteractable[] allDrops = UnityEngine.Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Exclude);
                for (int i = 0; i < allDrops.Length; i++)
                {
                    if (allDrops[i] != null && string.Equals(allDrops[i].ItemId, RaiderLootPlanner.OutpostKeyItemId, StringComparison.Ordinal))
                    {
                        droppedKey = allDrops[i];
                        break;
                    }
                }

                Assert.That(droppedKey, Is.Not.Null, "Dropped key_raider_outpost world pickup must exist in scene.");

                // 4) Audit all 4 role raiders, LootBag, dropped key, closed chest & all active outpost dressing props
                for (int i = 0; i < spawnedRaiders.Count; i++)
                {
                    AssertZeroUnityPrimitives($"RoleRaider_{roles[i]}", spawnedRaiders[i].gameObject, failures);
                }

                AssertZeroUnityPrimitives("Prop_Raider_LootBag", bagGo, failures);
                AssertZeroUnityPrimitives("DroppedWorldKey", droppedKey.gameObject, failures);
                AssertZeroUnityPrimitives("OutpostChest_Closed", outpost.OutpostChest.gameObject, failures);

                Transform dressing = outpost.transform.Find("OutpostDressing");
                Assert.That(dressing, Is.Not.Null, "OutpostDressing container must exist.");
                for (int i = 0; i < dressing.childCount; i++)
                {
                    GameObject child = dressing.GetChild(i).gameObject;
                    AssertZeroUnityPrimitives($"OutpostDressing/{child.name}", child, failures);
                }

                // 5) Open the chest with a key and re-audit the open state (lid rotated, padlock hidden, still 0 primitives)
                Assert.That(coordinator.RequestAddRaidLoot(RaiderLootPlanner.OutpostKeyItemId, 1, preferSecureContainer: false), Is.True);
                Transform lid = FindChildIgnoreCase(outpost.OutpostChest.transform, "ChestLid");
                Transform padlock = FindChildIgnoreCase(outpost.OutpostChest.transform, "ChestPadlock");
                Quaternion closedRot = lid != null ? lid.localRotation : Quaternion.identity;
                Assert.That(outpost.OutpostChest.TryOpenOnHost(coordinator, out _), Is.True);
                yield return null;

                Assert.That(lid, Is.Not.Null);
                Assert.That(padlock, Is.Not.Null);
                Assert.That(Quaternion.Angle(closedRot, lid.localRotation), Is.GreaterThanOrEqualTo(50f));
                Assert.That(padlock.gameObject.activeSelf, Is.False);
                AssertZeroUnityPrimitives("OutpostChest_Open", outpost.OutpostChest.gameObject, failures);

                Assert.That(failures, Is.Empty, "Found forbidden Unity primitives / legacy visuals:\n- " + string.Join("\n- ", failures));
            }
            finally
            {
                for (int i = 0; i < spawnedRaiders.Count; i++)
                {
                    if (spawnedRaiders[i] != null) coordinator.UnregisterDynamicRaider(spawnedRaiders[i]);
                }

                for (int i = 0; i < extraSpawned.Count; i++)
                {
                    if (extraSpawned[i] != null) UnityEngine.Object.Destroy(extraSpawned[i]);
                }
            }
        }

        private static void AssertZeroUnityPrimitives(string label, GameObject root, List<string> failures)
        {
            string[] primitiveNames = { "Cube", "Sphere", "Capsule", "Cylinder", "Quad", "Plane" };
            string[] forbiddenNames = { "LeaderHelmetShell", "LeaderPauldron_L", "LeaderPauldron_R", "LockStatusBeacon", "DropPouchBody" };

            Transform[] transforms = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < transforms.Length; i++)
            {
                string n = transforms[i].name;
                for (int f = 0; f < forbiddenNames.Length; f++)
                {
                    if (string.Equals(n, forbiddenNames[f], StringComparison.OrdinalIgnoreCase))
                    {
                        failures.Add($"{label}: forbidden legacy object '{n}' present.");
                    }
                }
            }

            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(includeInactive: false);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null) continue;
                if (mf.gameObject.name.IndexOf("FlashlightCone", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (mf.GetComponent<ParticleSystemRenderer>() != null) continue;

                Mesh m = mf.sharedMesh;
                if (m == null)
                {
                    failures.Add($"{label}: null sharedMesh on active MeshFilter '{mf.name}'.");
                    continue;
                }

                string meshName = m.name.EndsWith(" (Instance)", StringComparison.Ordinal)
                    ? m.name.Substring(0, m.name.Length - " (Instance)".Length).Trim()
                    : m.name.Trim();
                for (int p = 0; p < primitiveNames.Length; p++)
                {
                    if (string.Equals(meshName, primitiveNames[p], StringComparison.OrdinalIgnoreCase))
                    {
                        failures.Add($"{label}: active MeshFilter '{mf.name}' renders Unity primitive '{meshName}'.");
                    }
                }
            }
        }

        private static float ComputeRendererBoundsHeight(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(includeInactive: false);
            bool any = false;
            Bounds combined = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null || r is ParticleSystemRenderer) continue;
                if (r.name.IndexOf("FlashlightCone", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!any)
                {
                    combined = r.bounds;
                    any = true;
                }
                else
                {
                    combined.Encapsulate(r.bounds);
                }
            }

            return any ? combined.size.y : 0f;
        }

        private static Transform FindChildIgnoreCase(Transform root, string targetName)
        {
            if (root == null) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }

            return null;
        }

        private static void RenderCameraToPng(Camera cam, string filePath, int width, int height)
        {
            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture prevTarget = cam.targetTexture;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                System.IO.File.WriteAllBytes(filePath, tex.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                rt.Release();
                UnityEngine.Object.Destroy(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }

        private static GameObject FindSceneObjectContaining(string nameSubstring)
        {
            GameObject[] all = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name.IndexOf(nameSubstring, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return all[i];
                }
            }

            return null;
        }

        private static IEnumerator LoadSceneAsync(string scenePath, string fallbackName)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene(fallbackName, LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }
    }
}
