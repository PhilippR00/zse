using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class Milestone43Bug029SpawnNavMeshPlayModeTests
    {
        private GameObject _syntheticNavRoot;
        private NavMeshSurface _syntheticSurface;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_syntheticSurface != null)
            {
                _syntheticSurface.RemoveData();
                _syntheticSurface = null;
            }

            if (_syntheticNavRoot != null)
            {
                UnityEngine.Object.Destroy(_syntheticNavRoot);
                _syntheticNavRoot = null;
            }

            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator BuildingEnemySpawnZone_RejectsElevatedFurnitureTopAndIsolatedIsland_SpawnsOnlyOnConnectedFloor()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map01_Lindenstrasse", LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone) yield return null;
            yield return null;

            GameObject pharmacy = GameObject.Find("Environment/Compiled_building_linden_apotheke");
            Assert.That(pharmacy, Is.Not.Null, "Compiled_building_linden_apotheke missing.");

            BuildingEnemySpawnZone spawner = pharmacy.GetComponent<BuildingEnemySpawnZone>();
            Assert.That(spawner, Is.Not.Null, "BuildingEnemySpawnZone missing on pharmacy.");
            Assert.That(spawner.Zones.Count, Is.GreaterThan(0), "Expected configured room spawn zones.");

            float groundFloorY = pharmacy.transform.position.y;
            SerializedRoomSpawnZone firstZone = spawner.Zones[0];
            Assert.That(firstZone.CandidateWorldPositions.Count, Is.GreaterThan(0));

            // Resolve a valid open floor point in zone 0 on the ground floor
            Vector3 floorAnchor = firstZone.CandidateWorldPositions[0];
            bool foundValidFloor = false;
            for (int i = 0; i < firstZone.CandidateWorldPositions.Count; i++)
            {
                Vector3 c = firstZone.CandidateWorldPositions[i];
                if (spawner.TryValidateSpawnCandidate(c, groundFloorY, c, requirePathToAnchor: false, out Vector3 validated))
                {
                    floorAnchor = validated;
                    foundValidFloor = true;
                    break;
                }
            }

            Assert.That(foundValidFloor, Is.True, "Expected at least one valid open-floor candidate in pharmacy zone 0.");

            // Build a synthetic elevated furniture collider + baked walkable NavMesh island on top of it (simulating unpatched BUG-029!)
            _syntheticNavRoot = new GameObject("SyntheticBug029BedIsland");
            _syntheticNavRoot.transform.position = floorAnchor + new Vector3(1.5f, 0f, 0f);
            _syntheticSurface = _syntheticNavRoot.AddComponent<NavMeshSurface>();
            _syntheticSurface.collectObjects = CollectObjects.Children;
            _syntheticSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            _syntheticSurface.overrideVoxelSize = true;
            _syntheticSurface.voxelSize = 0.08f;

            GameObject fakeBed = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fakeBed.name = "Prop_DoubleBed_V3_SyntheticTest";
            fakeBed.transform.SetParent(_syntheticNavRoot.transform, false);
            fakeBed.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            fakeBed.transform.localScale = new Vector3(2.0f, 0.70f, 2.2f);
            Physics.SyncTransforms();

            _syntheticSurface.BuildNavMesh();
            yield return null;

            Vector3 bedTopProbe = fakeBed.transform.position + new Vector3(0f, 0.40f, 0f);
            bool islandSampled = NavMesh.SamplePosition(bedTopProbe, out NavMeshHit islandHit, 0.50f, NavMesh.AllAreas);
            Assert.That(islandSampled, Is.True, "Expected synthetic elevated bed top NavMesh island to exist for regression test.");
            Assert.That(islandHit.position.y, Is.GreaterThan(groundFloorY + 0.45f), "Synthetic island should be elevated above room floor.");

            // 1. Direct validation MUST reject the elevated bed-top NavMesh island
            bool acceptedElevated = spawner.TryValidateSpawnCandidate(
                bedTopProbe, groundFloorY, floorAnchor, requirePathToAnchor: true, out _);
            Assert.That(acceptedElevated, Is.False,
                "BuildingEnemySpawnZone must reject elevated furniture-top NavMesh islands (BUG-029).");

            // 2. Direct validation MUST reject a floor-height candidate overlapping the synthetic bed collider
            Vector3 underBedFloor = new Vector3(fakeBed.transform.position.x, groundFloorY + 0.05f, fakeBed.transform.position.z);
            bool acceptedFurnitureOverlap = spawner.TryValidateSpawnCandidate(
                underBedFloor, groundFloorY, floorAnchor, requirePathToAnchor: true, out _);
            Assert.That(acceptedFurnitureOverlap, Is.False,
                "BuildingEnemySpawnZone must reject candidates overlapping solid furniture colliders (BUG-029).");

            // 3. Direct validation MUST accept the clean open floor point connected to the room anchor
            bool acceptedCleanFloor = spawner.TryValidateSpawnCandidate(
                floorAnchor, groundFloorY, floorAnchor, requirePathToAnchor: true, out Vector3 cleanPos);
            Assert.That(acceptedCleanFloor, Is.True, "Expected clean floor candidate to pass validation.");
            Assert.That(Mathf.Abs(cleanPos.y - groundFloorY), Is.LessThanOrEqualTo(0.25f));

            // 4. Even if the elevated island point is injected into zone candidates, RespawnForNewRaid must never spawn on it
            for (int k = 0; k < 6; k++)
            {
                firstZone.CandidateWorldPositions.Add(bedTopProbe);
            }

            for (int seed = 700; seed <= 704; seed++)
            {
                int spawned = spawner.RespawnForNewRaid(seed);
                yield return null;
                Assert.That(spawned, Is.GreaterThanOrEqualTo(1));

                foreach (ZombieEnemyController z in spawner.SpawnedEnemies)
                {
                    Assert.That(z, Is.Not.Null);
                    Assert.That(z.NavAgent != null && z.NavAgent.isOnNavMesh, Is.True);
                    if (Mathf.Abs(z.transform.position.y - fakeBed.transform.position.y) > 2.0f)
                    {
                        continue; // Ignore zombies legitimately spawned on a different floor directly above/below the F0 bed
                    }
                    Assert.That(
                        Vector3.Distance(new Vector3(z.transform.position.x, 0f, z.transform.position.z),
                            new Vector3(fakeBed.transform.position.x, 0f, fakeBed.transform.position.z)),
                        Is.GreaterThan(0.95f),
                        $"Zombie {z.name} spawned on/inside synthetic bed at {z.transform.position}!");
                }
            }
        }

        [UnityTest]
        public IEnumerator Map01Lindenstrasse_AllBuildingSpawnZones_SpawnOnConnectedFloorNeverOnFurniture()
        {
            yield return VerifyAllBuildingSpawnZonesInScene("Map01_Lindenstrasse");
        }

        [UnityTest]
        public IEnumerator Map02Altstadt_AllBuildingSpawnZones_SpawnOnConnectedFloorNeverOnFurniture()
        {
            yield return VerifyAllBuildingSpawnZonesInScene("Map02_Altstadt");
        }

        [UnityTest]
        public IEnumerator Map01Lindenstrasse_LootPoolIncludesSprint4WeaponsAmmoModsAndSurvivalItems()
        {
            yield return VerifyFullSprint4LootPoolInScene("Map01_Lindenstrasse");
        }

        [UnityTest]
        public IEnumerator Map02Altstadt_LootPoolIncludesSprint4WeaponsAmmoModsAndSurvivalItems()
        {
            yield return VerifyFullSprint4LootPoolInScene("Map02_Altstadt");
        }

        private static IEnumerator VerifyAllBuildingSpawnZonesInScene(string sceneName)
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone) yield return null;
            yield return null;

            BuildingEnemySpawnZone[] spawners = UnityEngine.Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Include);
            Assert.That(spawners.Length, Is.GreaterThanOrEqualTo(10), $"{sceneName}: Expected >= 10 BuildingEnemySpawnZones.");

            var path = new NavMeshPath();
            int totalZombiesVerified = 0;

            for (int si = 0; si < spawners.Length; si++)
            {
                BuildingEnemySpawnZone spawner = spawners[si];
                if (!spawner.gameObject.activeSelf)
                {
                    spawner.gameObject.SetActive(true);
                    Physics.SyncTransforms();
                }

                int count = spawner.RespawnForNewRaid(43029 + si);
                yield return null;

                Transform structRoot = spawner.transform.Find("Structure");
                Transform propsRoot = spawner.transform.Find("InteriorProps");
                Transform lootRoot = spawner.transform.Find("InteriorLoot");

                var floorTops = new List<Bounds>();
                var combinedFloorCols = new List<Collider>();
                if (structRoot != null)
                {
                    foreach (Transform t in structRoot.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name.StartsWith("CombinedShell_Floor", StringComparison.Ordinal) ||
                            t.name.StartsWith("V6_Floor", StringComparison.Ordinal))
                        {
                            Collider col = t.GetComponent<Collider>();
                            if (col != null) combinedFloorCols.Add(col);
                            continue;
                        }
                        if (!t.name.StartsWith("Floor_", StringComparison.Ordinal)) continue;
                        MeshRenderer mr = t.GetComponent<MeshRenderer>();
                        if (mr != null) floorTops.Add(mr.bounds);
                    }
                }

                var obstacleBounds = new List<Bounds>();
                if (propsRoot != null)
                {
                    foreach (Collider c in propsRoot.GetComponentsInChildren<Collider>(false))
                    {
                        obstacleBounds.Add(c.bounds);
                    }
                }
                if (lootRoot != null)
                {
                    foreach (Collider c in lootRoot.GetComponentsInChildren<Collider>(false))
                    {
                        obstacleBounds.Add(c.bounds);
                    }
                }

                Assert.That(count, Is.GreaterThanOrEqualTo(1), $"{sceneName}/{spawner.BuildingId}: Expected >= 1 dynamic zombie.");

                foreach (ZombieEnemyController z in spawner.SpawnedEnemies)
                {
                    totalZombiesVerified++;
                    Assert.That(z, Is.Not.Null);
                    Assert.That(z.NavAgent != null && z.NavAgent.isOnNavMesh, Is.True,
                        $"{sceneName}/{spawner.BuildingId}/{z.name} not on NavMesh.");

                    Vector3 zp = z.transform.position;

                    // Verify zombie sits on a real Floor_* elevation (within <= 0.25m), never elevated on a bed/table
                    bool matchedFloor = false;
                    float closestFloorDelta = float.MaxValue;
                    for (int fi = 0; fi < floorTops.Count; fi++)
                    {
                        Bounds fb = floorTops[fi];
                        if (zp.x >= fb.min.x - 0.5f && zp.x <= fb.max.x + 0.5f &&
                            zp.z >= fb.min.z - 0.5f && zp.z <= fb.max.z + 0.5f)
                        {
                            float delta = Mathf.Abs(zp.y - fb.max.y);
                            if (delta < closestFloorDelta) closestFloorDelta = delta;
                            if (delta <= 0.25f) matchedFloor = true;
                        }
                    }
                    if (!matchedFloor && combinedFloorCols.Count > 0)
                    {
                        Ray downRay = new Ray(zp + Vector3.up * 0.30f, Vector3.down);
                        for (int ci = 0; ci < combinedFloorCols.Count; ci++)
                        {
                            if (combinedFloorCols[ci].Raycast(downRay, out RaycastHit fHit, 1.20f))
                            {
                                float delta = Mathf.Abs(zp.y - fHit.point.y);
                                if (delta < closestFloorDelta) closestFloorDelta = delta;
                                if (delta <= 0.25f) matchedFloor = true;
                            }
                        }
                    }

                    Assert.That(matchedFloor, Is.True,
                        $"{sceneName}/{spawner.BuildingId}/{z.name} at {zp} not within 0.25m of any Floor_* slab (closest delta={closestFloorDelta:F2}m).");

                    // Verify zombie does not overlap any solid furniture/loot collider at floor level
                    for (int oi = 0; oi < obstacleBounds.Count; oi++)
                    {
                        Bounds ob = obstacleBounds[oi];
                        if (ob.max.y < zp.y - 0.1f || ob.min.y > zp.y + 1.8f) continue;
                        bool insideXz = zp.x >= ob.min.x - 0.10f && zp.x <= ob.max.x + 0.10f &&
                                        zp.z >= ob.min.z - 0.10f && zp.z <= ob.max.z + 0.10f;
                        Assert.That(insideXz, Is.False,
                            $"{sceneName}/{spawner.BuildingId}/{z.name} spawned inside/on obstacle bounds {ob} at {zp}.");
                    }

                    // Verify complete NavMesh path to at least one candidate floor point in the same building
                    bool hasCompletePath = false;
                    for (int zi = 0; zi < spawner.Zones.Count && !hasCompletePath; zi++)
                    {
                        var pts = spawner.Zones[zi].CandidateWorldPositions;
                        for (int pi = 0; pi < pts.Count; pi++)
                        {
                            if ((pts[pi] - zp).sqrMagnitude < 0.25f) continue;
                            if (NavMesh.SamplePosition(pts[pi], out NavMeshHit destHit, 0.9f, NavMesh.AllAreas) &&
                                Mathf.Abs(destHit.position.y - zp.y) <= 0.30f &&
                                NavMesh.CalculatePath(zp, destHit.position, NavMesh.AllAreas, path) &&
                                path.status == NavMeshPathStatus.PathComplete)
                            {
                                hasCompletePath = true;
                                break;
                            }
                        }
                    }

                    Assert.That(hasCompletePath, Is.True,
                        $"{sceneName}/{spawner.BuildingId}/{z.name} at {zp} appears trapped on an isolated NavMesh island.");
                }
            }

            Assert.That(totalZombiesVerified, Is.GreaterThanOrEqualTo(10));
        }

        private static IEnumerator VerifyFullSprint4LootPoolInScene(string sceneName)
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone) yield return null;
            yield return null;

            LargeMapWorldRuntime runtime = UnityEngine.Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null, $"{sceneName}: Missing LargeMapWorldRuntime.");
            Assert.That(runtime.CandidateLootSlots.Count, Is.GreaterThanOrEqualTo(60),
                $"{sceneName}: Expected >= 60 CandidateLootSlots.");

            var candidateSpecs = new List<LootCandidateSlotSpec>(runtime.CandidateLootSlots.Count);
            for (int i = 0; i < runtime.CandidateLootSlots.Count; i++)
            {
                MapLootCandidateSlot s = runtime.CandidateLootSlots[i];
                if (s.SlotId <= 0) continue;
                candidateSpecs.Add(new LootCandidateSlotSpec(
                    s.SlotId,
                    s.BuildingId ?? string.Empty,
                    (LootBuildingClass)s.BuildingClass,
                    (LootRoomType)s.RoomType,
                    new SimVector3(s.WorldPosition.x, s.WorldPosition.y, s.WorldPosition.z),
                    s.YawDegrees,
                    s.MaxFootprintWidth > 0f ? s.MaxFootprintWidth : 1.5f,
                    s.MaxFootprintDepth > 0f ? s.MaxFootprintDepth : 1.0f,
                    s.AllowedVisualKindsMask,
                    s.IsOutdoorCurated,
                    s.DisplayContextLabel ?? string.Empty,
                    s.AllowPrivateSafe));
            }

            LootSystemConfig lootCfg = runtime.LoadLootSystemConfig();
            int sectorNum = lootCfg.ResolveSectorIndex(runtime.SectorId);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int antidoteSeeds = 0;
            const int SeedCount = 250;

            for (int s = 0; s < SeedCount; s++)
            {
                int seed = 7000 + (s * 29);
                bool hasAntidote = false;
                List<PlannedContainerSpawn> planned = RaidLootContainerPlanner.PlanContainers(
                    seed, runtime.SectorId, isNight: (s % 2) == 1, candidateSpecs, lootCfg);
                for (int i = 0; i < planned.Count; i++)
                {
                    if (planned[i].Items == null) continue;
                    for (int j = 0; j < planned[i].Items.Count; j++)
                    {
                        string id = planned[i].Items[j].ItemId;
                        if (!string.IsNullOrWhiteSpace(id))
                        {
                            ids.Add(id);
                            if (string.Equals(id, "med_antidote", StringComparison.Ordinal))
                            {
                                hasAntidote = true;
                            }
                        }
                    }
                }

                if (hasAntidote) antidoteSeeds++;
            }

            // Sector-tier-gated survival, medical, economy, melee, firearms, ammo & mods
            var requiredIds = new List<string>
            {
                "med_antidote",
                "med_bandage",
                "loot_med_kit",
                "loot_med_supplies",
                "loot_vehicle_parts",
                "loot_electronics",
                "loot_scrap_metal",
                "loot_water_bottle",
                "loot_canned_food",
                "ammo_9mm",
                "melee_combat_knife",
                "melee_fire_axe",
                "gun_shotgun_12g",
                "ammo_12g",
                "mod_red_dot",
                "mod_tactical_light"
            };
            if (sectorNum >= 2)
            {
                requiredIds.Add("gun_smg_9mm");
                requiredIds.Add("mod_extended_mag");
            }

            for (int i = 0; i < requiredIds.Count; i++)
            {
                Assert.That(ids.Contains(requiredIds[i]), Is.True,
                    $"{sceneName} (sector #{sectorNum}): Missing expected sector-allowed loot item '{requiredIds[i]}' across {SeedCount} seeds.");
            }

            Assert.That(antidoteSeeds, Is.LessThan(SeedCount),
                $"{sceneName}: med_antidote must never be 100% guaranteed every raid ({antidoteSeeds}/{SeedCount}).");

            // Foot-sector high-tier gating must strictly exclude late-game items in Map01/Map02.
            string[] lockedInFootSectors = { "gun_sniper_308", "gun_dmr_sks", "mod_scope_6x", "ammo_308", "gun_carbine_556", "ammo_556", "mod_suppressor" };
            if (sectorNum <= 2)
            {
                for (int i = 0; i < lockedInFootSectors.Length; i++)
                {
                    Assert.That(ids.Contains(lockedInFootSectors[i]), Is.False,
                        $"{sceneName} (sector #{sectorNum}): Tier-gated item '{lockedInFootSectors[i]}' must not spawn here.");
                }
            }
        }
    }
}
