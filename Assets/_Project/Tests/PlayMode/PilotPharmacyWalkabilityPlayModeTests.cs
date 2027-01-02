using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    public sealed class PilotPharmacyWalkabilityPlayModeTests
    {
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator CompiledPharmacy_NavMeshReachesBothEntrancesAllRoomsAndUpperFloor()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map01_Lindenstrasse", LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;

            GameObject pharmacy = GameObject.Find("Environment/Compiled_building_linden_apotheke");
            Assert.That(pharmacy, Is.Not.Null, "Compiled walkable pharmacy must exist in Map01_Lindenstrasse.");

            // Coordinates relative to pharmacy root (works identically on 70m pilot & 600m large map!)
            Vector3 c = pharmacy.transform.position;
            Vector3 streetWestOutside = SampleOnNavMesh(c + new Vector3(-8.0f, 0f, 1.0f), "Street West outside main entrance");
            Vector3 northAlleyOutside = SampleOnNavMesh(c + new Vector3(3.0f, 0f, 7.5f), "North Alley outside delivery door");
            Vector3 egSales = SampleOnNavMesh(c + new Vector3(-3.0f, 0f, 1.0f), "EG Verkaufsraum");
            Vector3 egBackroom = SampleOnNavMesh(c + new Vector3(3.0f, 0f, -1.0f), "EG Rezeptur");
            Vector3 egStorage = SampleOnNavMesh(c + new Vector3(3.0f, 0f, 4.0f), "EG Lager");
            Vector3 ogClinic = SampleOnNavMesh(c + new Vector3(-3.0f, 3.5f, 3.0f), "1.OG Praxis");
            Vector3 ogOffice = SampleOnNavMesh(c + new Vector3(3.0f, 3.5f, 3.0f), "1.OG Büro");
            Vector3 ogBreak = SampleOnNavMesh(c + new Vector3(-4.0f, 3.5f, -3.0f), "1.OG Pausenraum");

            AssertCompletePath(streetWestOutside, egSales, "Street West -> EG Verkaufsraum");
            AssertCompletePath(egSales, egBackroom, "EG Verkaufsraum -> EG Rezeptur");
            AssertCompletePath(egBackroom, egStorage, "EG Rezeptur -> EG Lager");
            AssertCompletePath(egStorage, northAlleyOutside, "EG Lager -> North Delivery Exit");
            AssertCompletePath(streetWestOutside, ogClinic, "Street West -> Stair -> 1.OG Praxis");
            AssertCompletePath(streetWestOutside, ogOffice, "Street West -> Stair -> 1.OG Büro");
            AssertCompletePath(streetWestOutside, ogBreak, "Street West -> Stair -> 1.OG Pausenraum");
        }

        [UnityTest]
        public IEnumerator CompiledPharmacy_DynamicSpawnZoneVariesAcrossSeedsAndLandsOnNavMesh()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map01_Lindenstrasse", LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;

            GameObject pharmacy = GameObject.Find("Environment/Compiled_building_linden_apotheke");
            Assert.That(pharmacy, Is.Not.Null, "Compiled pharmacy missing.");
            BuildingEnemySpawnZone spawner = pharmacy.GetComponent<BuildingEnemySpawnZone>();
            Assert.That(spawner, Is.Not.Null, "BuildingEnemySpawnZone must be attached to compiled pharmacy.");

            var distinctSignatures = new HashSet<string>();
            for (int seed = 101; seed <= 108; seed++)
            {
                int count = spawner.RespawnForNewRaid(seed);
                yield return null;

                Assert.That(count, Is.InRange(1, 4), $"Seed {seed} enemy count out of range.");
                string sig = $"{count}:";
                foreach (ZombieEnemyController z in spawner.SpawnedEnemies)
                {
                    Assert.That(z, Is.Not.Null);
                    Assert.That(z.NavAgent != null && z.NavAgent.isOnNavMesh, Is.True, $"Spawned {z.name} must stand on NavMesh.");
                    sig += $"{z.Archetype}@{(int)z.transform.position.x},{(int)z.transform.position.y},{(int)z.transform.position.z};";
                }

                distinctSignatures.Add(sig);
            }

            Assert.That(distinctSignatures.Count, Is.GreaterThanOrEqualTo(4), "Dynamic room spawns should vary unpredictably across seeds.");

            // Verify multi-story loot vertical isolation (player on EG cannot loot candidate slot on 1.OG directly above)
            float groundY = pharmacy.transform.position.y;
            LargeMapWorldRuntime worldRt = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(worldRt, Is.Not.Null, "LargeMapWorldRuntime must exist in Map01_Lindenstrasse.");
            Assert.That(worldRt.CandidateLootSlots.Count, Is.GreaterThanOrEqualTo(60), "Expected >= 60 CandidateLootSlots.");

            MapLootCandidateSlot? upperSlot = null;
            for (int i = 0; i < worldRt.CandidateLootSlots.Count; i++)
            {
                MapLootCandidateSlot cs = worldRt.CandidateLootSlots[i];
                if (cs.IsOutdoorCurated) continue;
                if (cs.BuildingId != null &&
                    cs.BuildingId.IndexOf("linden_apotheke", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                    cs.WorldPosition.y > groundY + 2.5f)
                {
                    upperSlot = cs;
                    break;
                }
            }

            // Fallback: check any static compiled crate if present on legacy scene.
            LootContainerInteractable[] pharmacyCrates = pharmacy.GetComponentsInChildren<LootContainerInteractable>(false);
            LootContainerInteractable upperCrate = null;
            GameObject tempUpperCrateGo = null;
            try
            {
                foreach (LootContainerInteractable c in pharmacyCrates)
                {
                    if (c.transform.position.y > groundY + 2.5f)
                    {
                        upperCrate = c;
                        break;
                    }
                }

                if (upperCrate == null && upperSlot.HasValue)
                {
                    tempUpperCrateGo = new GameObject("TempUpperFloorCandidateTest");
                    tempUpperCrateGo.transform.position = upperSlot.Value.WorldPosition;
                    upperCrate = tempUpperCrateGo.AddComponent<LootContainerInteractable>();
                }

                Assert.That(upperCrate, Is.Not.Null, "Upper floor loot candidate slot must exist in compiled pharmacy.");
                Vector3 directlyBelowOnGround = new Vector3(upperCrate.transform.position.x, groundY + 0.2f, upperCrate.transform.position.z);
                Assert.That(upperCrate.IsPlayerInRange(directlyBelowOnGround), Is.False, "Player on ground floor must not loot crate on upper floor through ceiling.");
                Assert.That(upperCrate.IsPlayerInRange(upperCrate.transform.position + new Vector3(0.8f, 0f, 0f)), Is.True, "Player on upper floor should loot crate normally.");
            }
            finally
            {
                if (tempUpperCrateGo != null)
                {
                    Object.DestroyImmediate(tempUpperCrateGo);
                }
            }

            // Verify ZERO bounding-box clipping between interior loot candidate slots (or legacy crates) and interior furniture props across ALL buildings in scene
            BuildingEnemySpawnZone[] allBuildings = Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            Assert.That(allBuildings.Length, Is.GreaterThanOrEqualTo(10), "Map01_Lindenstrasse (600m) must contain >= 10 walkable compiled buildings.");
            foreach (BuildingEnemySpawnZone b in allBuildings)
            {
                Transform propsRoot = b.transform.Find("InteriorProps");
                if (propsRoot == null) continue;
                Collider[] propCols = propsRoot.GetComponentsInChildren<Collider>(false);

                Transform lootRoot = b.transform.Find("InteriorLoot");
                if (lootRoot != null)
                {
                    foreach (LootContainerInteractable crate in lootRoot.GetComponentsInChildren<LootContainerInteractable>(false))
                    {
                        Bounds crateBounds = new Bounds(crate.transform.position, new Vector3(0.75f, 0.65f, 0.55f));
                        foreach (Collider propCol in propCols)
                        {
                            Assert.That(crateBounds.Intersects(propCol.bounds), Is.False,
                                $"Loot crate '{crate.name}' in '{b.name}' clips into interior prop '{propCol.name}'!");
                        }
                    }
                }

                string bId = b.name.StartsWith("Compiled_", System.StringComparison.Ordinal) ? b.name.Substring("Compiled_".Length) : b.name;
                for (int ci = 0; ci < worldRt.CandidateLootSlots.Count; ci++)
                {
                    MapLootCandidateSlot cs = worldRt.CandidateLootSlots[ci];
                    if (cs.IsOutdoorCurated) continue;
                    if (!string.Equals(cs.BuildingId, bId, System.StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(cs.BuildingId, b.name, System.StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Bounds slotBounds = new Bounds(cs.WorldPosition + Vector3.up * 0.35f, new Vector3(0.45f, 0.55f, 0.40f));
                    foreach (Collider propCol in propCols)
                    {
                        Assert.That(slotBounds.Intersects(propCol.bounds), Is.False,
                            $"CandidateLootSlot #{cs.SlotId} in '{b.name}' clips into interior prop '{propCol.name}'!");
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator Map01LargeWorld_TerrainStreamingExfilsAndMultiPoiNavMeshAreVerified()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map01_Lindenstrasse", LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;

            Terrain terrain = Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, "600x600m Terrain must exist in Map01_Lindenstrasse.");
            Assert.That(terrain.terrainData.size.x, Is.EqualTo(600f).Within(0.5f));
            Assert.That(terrain.terrainData.size.z, Is.EqualTo(600f).Within(0.5f));
            Assert.That(terrain.materialTemplate, Is.Not.Null);
            Assert.That(terrain.materialTemplate.name, Does.Not.Contain("Default-Material"));

            LargeMapWorldRuntime runtime = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null, "LargeMapWorldRuntime must exist in Map01_Lindenstrasse.");
            Assert.That(runtime.PlayerSpawns.Count, Is.EqualTo(4));
            Assert.That(runtime.SectorRaidDurationSeconds, Is.EqualTo(1500));

            ExtractionZoneBehaviour[] exfils = Object.FindObjectsByType<ExtractionZoneBehaviour>(FindObjectsInactive.Exclude);
            Assert.That(exfils.Length, Is.EqualTo(4), "Map01 must have 2 quiet + 2 loud exfils.");

            // Test distance-based POI streaming: at West spawn only nearby western POIs activate; moving to East activates eastern POIs
            runtime.InitializeForNewRaid(new Vector3(54f, 4f, 296f), explicitSeed: 777111);
            yield return null;
            Assert.That(runtime.TotalPoiZoneCount, Is.GreaterThanOrEqualTo(10));
            Assert.That(runtime.ActivePoiZoneCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(runtime.ActivePoiZoneCount, Is.LessThan(runtime.TotalPoiZoneCount), "Distant POIs must remain streamed off for 8 GB VRAM/CPU efficiency.");

            runtime.EvaluateStreamingNow(new Vector3(504f, 5.6f, 336f)); // Move to KFZ-Werkstatt East
            yield return null;
            Assert.That(runtime.ActivePoiZoneCount, Is.GreaterThanOrEqualTo(1));

            // Verify NavMesh path from player spawn to Linden-Apotheke across the 600m map
            Vector3 spawnNav = SampleOnNavMesh(runtime.PlayerSpawns[0].Position, "West Player Spawn");
            GameObject pharmacy = GameObject.Find("Environment/Compiled_building_linden_apotheke");
            Vector3 pharmacyOutside = SampleOnNavMesh(pharmacy.transform.position + new Vector3(-8.0f, 0f, 1.0f), "Linden-Apotheke West Entrance");
            AssertCompletePath(spawnNav, pharmacyOutside, "West Player Spawn -> Linden-Apotheke across 600m map");
        }

        [UnityTest]
        public IEnumerator Map02Altstadt_PlazaCobbleAndMultiPoiNavMeshAreVerified()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map02_Altstadt", LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;

            GameObject plaza = GameObject.Find("Environment/SetDressing/StreetsAndVehicles/PavedZone_pz_altstadt_marktplatz_3D")
                ?? GameObject.Find("Environment/SetDressing/StreetsAndVehicles/Plazas_Cobble_3D");
            Assert.That(plaza, Is.Not.Null, "Map02_Altstadt must have 3D Marktplatz surface mesh (PavedZone_pz_altstadt_marktplatz_3D or Plazas_Cobble_3D).");
            Assert.That(plaza.GetComponent<MeshCollider>(), Is.Not.Null, "Marktplatz surface mesh must have MeshCollider for NavMesh walkability.");

            LargeMapWorldRuntime runtime = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null, "LargeMapWorldRuntime missing in Map02_Altstadt.");
            Assert.That(runtime.PlayerSpawns.Count, Is.EqualTo(4));

            Vector3 spawnNav = SampleOnNavMesh(runtime.PlayerSpawns[0].Position, "Map02 South Spawn");
            Vector3 plazaNav = SampleOnNavMesh(new Vector3(304f, 10f, 305f), "Map02 Marktplatz Plazas_Cobble_3D");
            GameObject rathaus = GameObject.Find("Environment/Buildings/Compiled_building_altstadt_rathaus");
            GameObject apotheke = GameObject.Find("Environment/Buildings/Compiled_building_markt_apotheke");
            GameObject schule = GameObject.Find("Environment/Buildings/Compiled_building_grundschule");
            Assert.That(rathaus, Is.Not.Null);
            Assert.That(apotheke, Is.Not.Null);
            Assert.That(schule, Is.Not.Null);

            Vector3 rathausNav = SampleOnNavMesh(rathaus.transform.position + new Vector3(-10.0f, 0f, -1.0f), "Altes Rathaus Entrance");
            Vector3 apoNav = SampleOnNavMesh(apotheke.transform.position + new Vector3(9.0f, 0f, 1.0f), "Markt-Apotheke Entrance");
            Vector3 schuleNav = SampleOnNavMesh(schule.transform.position + new Vector3(-12.0f, 0f, -2.0f), "Grundschule Entrance");

            AssertCompletePath(spawnNav, plazaNav, "Map02 Spawn -> Marktplatz");
            AssertCompletePath(plazaNav, rathausNav, "Map02 Marktplatz -> Altes Rathaus");
            AssertCompletePath(plazaNav, apoNav, "Map02 Marktplatz -> Markt-Apotheke");
            AssertCompletePath(plazaNav, schuleNav, "Map02 Marktplatz -> Grundschule");
        }

        [UnityTest]
        public IEnumerator Map03Klaerwerk_ClarifiersBridgesAndMultiPoiNavMeshAreVerified()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map03_Klaerwerk", LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;

            LargeMapWorldRuntime runtime = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null, "LargeMapWorldRuntime missing in Map03_Klaerwerk.");
            Assert.That(runtime.PlayerSpawns.Count, Is.EqualTo(4), "Map03_Klaerwerk must expose 4 player spawns.");

            GameObject sectorFeatures = GameObject.Find("Environment/SetDressing/SectorFeatures");
            Assert.That(sectorFeatures, Is.Not.Null, "Environment/SetDressing/SectorFeatures missing in Map03_Klaerwerk.");

            Transform river = FindDescendantByToken(sectorFeatures.transform, "ww_quarantaene_fluss");
            Assert.That(river, Is.Not.Null, "Quarantäne-Fluss waterway (ww_quarantaene_fluss) missing under SectorFeatures.");

            Transform bridgeSchleuse = FindDescendantByToken(sectorFeatures.transform, "br_schleusenbruecke");
            Transform bridgeNordSteg = FindDescendantByToken(sectorFeatures.transform, "br_nord_rohrsteg");
            Assert.That(bridgeSchleuse, Is.Not.Null, "Schleusenbrücke (br_schleusenbruecke) missing under SectorFeatures.");
            Assert.That(bridgeNordSteg, Is.Not.Null, "Nord-Rohrsteg bridge (br_nord_rohrsteg) missing under SectorFeatures.");

            string[] clarifierIds =
            {
                "cb_round_nw",
                "cb_round_ne",
                "cb_round_sw",
                "cb_round_se",
                "cb_rect_w",
                "cb_rect_e",
            };
            foreach (string clarifierId in clarifierIds)
            {
                Assert.That(FindDescendantByToken(sectorFeatures.transform, clarifierId), Is.Not.Null,
                    $"Clarifier basin '{clarifierId}' missing under SectorFeatures.");
            }

            BuildingEnemySpawnZone[] allBuildings = Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            Assert.That(allBuildings.Length, Is.GreaterThanOrEqualTo(10),
                "Map03_Klaerwerk must contain >= 10 walkable compiled buildings (BuildingEnemySpawnZone).");

            GameObject labor = GameObject.Find("Environment/Buildings/Compiled_building_klaerwerk_labor");
            GameObject vereinsheim = GameObject.Find("Environment/Buildings/Compiled_building_vereinsheim_triage");
            GameObject schleuse = GameObject.Find("Environment/Buildings/Compiled_building_schleusenhaus");
            GameObject ostuferBunker = GameObject.Find("Environment/Buildings/Compiled_building_ostufer_bunker");
            Assert.That(labor, Is.Not.Null, "Compiled_building_klaerwerk_labor missing.");
            Assert.That(vereinsheim, Is.Not.Null, "Compiled_building_vereinsheim_triage missing.");
            Assert.That(schleuse, Is.Not.Null, "Compiled_building_schleusenhaus missing.");
            Assert.That(ostuferBunker, Is.Not.Null, "Compiled_building_ostufer_bunker missing.");

            Vector3 spawnNav = SampleOnNavMesh(runtime.PlayerSpawns[0].Position, "Map03 NW Spawn");
            Vector3 laborNav = SampleOnNavMesh(labor.transform.position + new Vector3(-11.0f, 0f, 0f), "Klärwerk Labor West Entrance");
            Vector3 vereinsheimNav = SampleOnNavMesh(vereinsheim.transform.position + new Vector3(-3.0f, 0f, -7.5f), "Vereinsheim Triage South Veranda");
            Vector3 schleuseNav = SampleOnNavMesh(schleuse.transform.position + new Vector3(1.0f, 0f, -8.0f), "Schleusenhaus South Forecourt");
            Vector3 ostuferNav = SampleOnNavMesh(ostuferBunker.transform.position + new Vector3(1.0f, 0f, -7.0f), "Ostufer Bunker South Entrance");

            Vector3 bridgeMidNav = SampleOnNavMesh(new Vector3(469.0f, bridgeSchleuse.position.y, 226.0f), "Schleusenbrücke Mid-Span");

            AssertCompletePath(spawnNav, laborNav, "Map03 Spawn -> poi_klaerwerk_labor");
            AssertCompletePath(spawnNav, vereinsheimNav, "Map03 Spawn -> poi_vereinsheim_triage");
            AssertCompletePath(spawnNav, schleuseNav, "Map03 Spawn -> poi_schleusenhaus");
            AssertCompletePath(schleuseNav, bridgeMidNav, "Map03 poi_schleusenhaus -> Schleusenbrücke");
            AssertCompletePath(bridgeMidNav, ostuferNav, "Map03 Schleusenbrücke -> poi_ostufer_bunker");
            // Cross-map 475m path may hit Detour's 2048-node A* cap in one direction; verify bidirectional reachability
            var directPath = new NavMeshPath();
            var reversePath = new NavMeshPath();
            bool fwdOk = NavMesh.CalculatePath(spawnNav, ostuferNav, NavMesh.AllAreas, directPath) && directPath.status == NavMeshPathStatus.PathComplete;
            bool revOk = NavMesh.CalculatePath(ostuferNav, spawnNav, NavMesh.AllAreas, reversePath) && reversePath.status == NavMeshPathStatus.PathComplete;
            Assert.That(fwdOk || revOk, Is.True, $"NavMesh path incomplete for Map03 Spawn <-> Ostufer (poi_ostufer_bunker): fwd={directPath.status}, rev={reversePath.status}");
        }

        [UnityTest]
        public IEnumerator Map04Klinik_ThreeStoryNavMeshHelipadAndSkybridgeAreVerified()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map04_Klinik", LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;

            LargeMapWorldRuntime runtime = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null, "LargeMapWorldRuntime missing in Map04_Klinik.");
            Assert.That(runtime.PlayerSpawns.Count, Is.EqualTo(4), "Map04_Klinik must expose 4 player spawns.");

            GameObject sectorFeatures = GameObject.Find("Environment/SetDressing/SectorFeatures");
            Assert.That(sectorFeatures, Is.Not.Null, "Environment/SetDressing/SectorFeatures missing in Map04_Klinik.");
            Transform helipad = FindDescendantByToken(sectorFeatures.transform, "Helipad_hp_st_elisabeth");
            Assert.That(helipad, Is.Not.Null, "Helipad_hp_st_elisabeth missing under SectorFeatures.");

            BuildingEnemySpawnZone[] allBuildings = Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            Assert.That(allBuildings.Length, Is.GreaterThanOrEqualTo(10),
                "Map04_Klinik must contain >= 10 walkable compiled buildings (BuildingEnemySpawnZone).");

            GameObject hauptbau = GameObject.Find("Environment/Buildings/Compiled_building_klinik_hauptbau");
            GameObject nordfluegel = GameObject.Find("Environment/Buildings/Compiled_building_klinik_nordfluegel");
            Assert.That(hauptbau, Is.Not.Null, "Compiled_building_klinik_hauptbau missing.");
            Assert.That(nordfluegel, Is.Not.Null, "Compiled_building_klinik_nordfluegel missing.");

            Transform skybridge = FindDescendantByToken(nordfluegel.transform, "V6_Floor_Skybridge_Col")
                ?? FindDescendantByToken(nordfluegel.transform, "V6_Detail_Skybridge")
                ?? FindDescendantByToken(nordfluegel.transform, "Skybridge")
                ?? FindDescendantByToken(GameObject.Find("Environment")?.transform, "Landmark_Klinik_SkybridgeNorth");
            Assert.That(skybridge, Is.Not.Null, "Skybridge missing on Compiled_building_klinik_nordfluegel in Map04_Klinik.");

            Transform skybridgeFloor = FindDescendantByToken(nordfluegel.transform, "V6_Floor_Skybridge_Col");
            Assert.That(skybridgeFloor, Is.Not.Null, "V6_Floor_Skybridge_Col missing on Compiled_building_klinik_nordfluegel.");
            MeshCollider skybridgeFloorCol = skybridgeFloor.GetComponent<MeshCollider>();
            Assert.That(skybridgeFloorCol, Is.Not.Null, "V6_Floor_Skybridge_Col must carry a MeshCollider.");
            Assert.That(skybridgeFloorCol.enabled, Is.True, "V6_Floor_Skybridge_Col MeshCollider must be enabled.");
            Assert.That(skybridgeFloorCol.convex, Is.False, "V6_Floor_Skybridge_Col MeshCollider must be non-convex.");

            Vector3 spawnNav = SampleOnNavMesh(runtime.PlayerSpawns[0].Position, "Map04 West Spawn");

            // Hauptbau (3G V6: F0 / F1 +4.0m / F2 +8.0m — center corridor cells completely clear of stair voids)
            Vector3 hbPos = hauptbau.transform.position;
            Vector3 hbF0 = SampleOnNavMesh(hbPos + new Vector3(0.0f, 0.0f, 1.0f), "Hauptbau F0 Corridor");
            Vector3 hbF1 = SampleOnNavMesh(hbPos + new Vector3(0.0f, 4.0f, 3.0f), "Hauptbau F1 Corridor");
            Vector3 hbF2 = SampleOnNavMesh(hbPos + new Vector3(0.0f, 8.0f, 5.0f), "Hauptbau F2 Corridor");
            Assert.That(hbF0.y, Is.EqualTo(hbPos.y).Within(0.8f), "Hauptbau F0 height mismatch.");
            Assert.That(hbF1.y, Is.EqualTo(hbPos.y + 4.0f).Within(0.8f), "Hauptbau F1 height mismatch.");
            Assert.That(hbF2.y, Is.EqualTo(hbPos.y + 8.0f).Within(0.8f), "Hauptbau F2 height mismatch.");

            AssertCompletePath(spawnNav, hbF0, "Map04 Spawn -> poi_klinik_hauptbau (F0)");
            AssertCompletePath(hbF0, hbF1, "Map04 poi_klinik_hauptbau F0 -> F1");
            AssertCompletePath(hbF1, hbF2, "Map04 poi_klinik_hauptbau F1 -> F2");

            // Nordflügel (3G V6: F0 / F1 +4.0m / F2 +8.0m — center corridor cells completely clear of stair voids)
            Vector3 nfPos = nordfluegel.transform.position;
            Vector3 nfF0 = SampleOnNavMesh(nfPos + new Vector3(1.0f, 0.0f, 1.0f), "Nordflügel F0 Corridor");
            Vector3 nfF1 = SampleOnNavMesh(nfPos + new Vector3(1.0f, 4.0f, 3.0f), "Nordflügel F1 Corridor");
            Vector3 nfF2 = SampleOnNavMesh(nfPos + new Vector3(1.0f, 8.0f, 5.0f), "Nordflügel F2 Corridor");
            Assert.That(nfF0.y, Is.EqualTo(nfPos.y).Within(0.8f), "Nordflügel F0 height mismatch.");
            Assert.That(nfF1.y, Is.EqualTo(nfPos.y + 4.0f).Within(0.8f), "Nordflügel F1 height mismatch.");
            Assert.That(nfF2.y, Is.EqualTo(nfPos.y + 8.0f).Within(0.8f), "Nordflügel F2 height mismatch.");

            AssertCompletePath(spawnNav, nfF0, "Map04 Spawn -> poi_klinik_nordfluegel (F0)");
            AssertCompletePath(nfF0, nfF1, "Map04 poi_klinik_nordfluegel F0 -> F1");
            AssertCompletePath(nfF1, nfF2, "Map04 poi_klinik_nordfluegel F1 -> F2");

            // Walkable F1 Skybridge (Nordflügel recovery_ward <-> Skybridge mid <-> Hauptbau landing <-> Hauptbau reception)
            Vector3 nfRecoveryF1 = SampleOnNavMesh(nfPos + new Vector3(-3.0f, 4.0f, -4.0f), "Nordflügel F1 recovery_ward");
            Vector3 sbMidNav = SampleOnNavMesh(nfPos + new Vector3(-3.0f, 4.0f, -32.0f), "Skybridge F1 mid-span");
            Assert.That(sbMidNav.y, Is.EqualTo(nfPos.y + 4.0f).Within(0.45f), "Skybridge mid-span NavMesh must sit on F1 deck.");
            Vector3 hbLandingF1 = SampleOnNavMesh(hbPos + new Vector3(8.0f, 4.0f, 9.0f), "Hauptbau F1 Skybridge landing");
            Vector3 hbReceptionF1 = SampleOnNavMesh(hbPos + new Vector3(6.0f, 4.0f, 8.0f), "Hauptbau F1 reception");

            AssertCompletePath(nfRecoveryF1, sbMidNav, "Nordflügel F1 recovery_ward -> Skybridge mid");
            AssertCompletePath(sbMidNav, hbLandingF1, "Skybridge mid -> Hauptbau F1 landing");
            AssertCompletePath(hbLandingF1, hbReceptionF1, "Hauptbau F1 landing -> Hauptbau F1 reception");
            AssertCompletePath(hbReceptionF1, nfRecoveryF1, "Hauptbau F1 reception -> Nordflügel F1 recovery_ward (reverse)");

            // CapsuleCast clearance across Nordflügel portal, full Skybridge deck, and Hauptbau portal
            Physics.SyncTransforms();
            AssertCapsuleSweepClear(
                new Vector3(262.2f, nfPos.y + 4.0f, 370.5f),
                new Vector3(262.2f, nfPos.y + 4.0f, 367.0f),
                "Nordflügel F1 Skybridge portal");
            AssertCapsuleSweepClear(
                new Vector3(262.2f, nfPos.y + 4.0f, 367.0f),
                new Vector3(262.2f, nfPos.y + 4.0f, 326.0f),
                "Skybridge F1 corridor");
            AssertCapsuleSweepClear(
                new Vector3(262.0f, hbPos.y + 4.0f, 326.0f),
                new Vector3(262.0f, hbPos.y + 4.0f, 322.5f),
                "Hauptbau F1 Skybridge portal");

            // Loud Helipad Exfil at (364, 224) on raised Helipad deck
            Terrain terrain = Object.FindAnyObjectByType<Terrain>();
            Assert.That(terrain, Is.Not.Null, "Terrain missing in Map04_Klinik.");
            float helipadGroundY = terrain.SampleHeight(new Vector3(364.0f, 0.0f, 224.0f)) + terrain.transform.position.y;
            Vector3 helipadDeckTarget = new Vector3(364.0f, helipadGroundY + 0.28f, 224.0f);
            Vector3 helipadNav = SampleOnNavMesh(helipadDeckTarget, "ex_loud_helipad platform");
            Assert.That(helipadNav.y, Is.EqualTo(helipadGroundY + 0.28f).Within(0.45f), "ex_loud_helipad NavMesh must sit on Helipad platform deck.");
            AssertCompletePath(spawnNav, helipadNav, "Map04 Spawn -> ex_loud_helipad (364, 224)");
        }

        [UnityTest]
        public IEnumerator Map05Bahnhof_ThreeStoryStellwerkRailyardAndOverpassAreVerified()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map05_Bahnhof", LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;

            LargeMapWorldRuntime runtime = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null, "LargeMapWorldRuntime missing in Map05_Bahnhof.");
            Assert.That(runtime.PlayerSpawns.Count, Is.EqualTo(4), "Map05_Bahnhof must expose 4 player spawns.");

            GameObject sectorFeatures = GameObject.Find("Environment/SetDressing/SectorFeatures");
            Assert.That(sectorFeatures, Is.Not.Null, "Environment/SetDressing/SectorFeatures missing in Map05_Bahnhof.");

            int railTrackCount = 0;
            int railCarCount = 0;
            foreach (Transform child in sectorFeatures.transform)
            {
                if (child.name.StartsWith("RailTrack_", System.StringComparison.Ordinal))
                {
                    railTrackCount++;
                }
                else if (child.name.StartsWith("RailCar_", System.StringComparison.Ordinal))
                {
                    railCarCount++;
                }
            }

            Assert.That(railTrackCount, Is.GreaterThanOrEqualTo(6), "Map05_Bahnhof must contain >= 6 RailTrack_* groups under SectorFeatures.");
            Assert.That(railCarCount, Is.EqualTo(22), "Map05_Bahnhof must contain exactly 22 RailCar_* objects under SectorFeatures.");

            Transform overpass = FindDescendantByToken(sectorFeatures.transform, "Bridge_br_gleis_ueberfuehrung");
            Assert.That(overpass, Is.Not.Null, "Bridge_br_gleis_ueberfuehrung missing under SectorFeatures.");

            BuildingEnemySpawnZone[] allBuildings = Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            Assert.That(allBuildings.Length, Is.GreaterThanOrEqualTo(10),
                "Map05_Bahnhof must contain >= 10 walkable compiled buildings (BuildingEnemySpawnZone).");

            GameObject stellwerk = GameObject.Find("Environment/Buildings/Compiled_building_stellwerk");
            GameObject checkpoint = GameObject.Find("Environment/Buildings/Compiled_building_checkpoint_kommando");
            GameObject rangierhalle = GameObject.Find("Environment/Buildings/Compiled_building_rangierhalle");
            Assert.That(stellwerk, Is.Not.Null, "Compiled_building_stellwerk missing.");
            Assert.That(checkpoint, Is.Not.Null, "Compiled_building_checkpoint_kommando missing.");
            Assert.That(rangierhalle, Is.Not.Null, "Compiled_building_rangierhalle missing.");

            Vector3 spawnNav = SampleOnNavMesh(runtime.PlayerSpawns[0].Position, "Map05 NW B54 Spawn");

            // Stellwerk (3G V6: F0 / F1 +4.0m / F2 +8.0m — tile (2,3) = (-2, +1) is clear across all 3 floors)
            Vector3 swPos = stellwerk.transform.position;
            Vector3 swF0 = SampleOnNavMesh(swPos + new Vector3(-2.0f, 0.0f, 1.0f), "Stellwerk F0 Relay Room");
            Vector3 swF1 = SampleOnNavMesh(swPos + new Vector3(-2.0f, 4.0f, 1.0f), "Stellwerk F1 Corridor");
            Vector3 swF2 = SampleOnNavMesh(swPos + new Vector3(-2.0f, 8.0f, 1.0f), "Stellwerk F2 Signal Deck");
            Assert.That(swF0.y, Is.EqualTo(swPos.y).Within(0.8f), "Stellwerk F0 height mismatch.");
            Assert.That(swF1.y, Is.EqualTo(swPos.y + 4.0f).Within(0.8f), "Stellwerk F1 height mismatch.");
            Assert.That(swF2.y, Is.EqualTo(swPos.y + 8.0f).Within(0.8f), "Stellwerk F2 height mismatch.");

            AssertCompletePath(spawnNav, swF0, "Map05 Spawn -> poi_stellwerk (F0)");
            AssertCompletePath(swF0, swF1, "Map05 poi_stellwerk F0 -> F1");
            AssertCompletePath(swF1, swF2, "Map05 poi_stellwerk F1 -> F2");

            // Checkpoint Kommando -> B54 Overpass deck (+4.8m) -> Rangierhalle
            Vector3 chkPos = checkpoint.transform.position;
            Vector3 chkNav = SampleOnNavMesh(chkPos + new Vector3(-1.0f, 0.0f, -7.5f), "Checkpoint Kommando South Airlock");
            Vector3 rngPos = rangierhalle.transform.position;
            Vector3 rngNav = SampleOnNavMesh(rngPos + new Vector3(-14.5f, 0.0f, -1.0f), "Rangierhalle West Rail Gate");

            AssertCompletePath(spawnNav, chkNav, "Map05 Spawn -> poi_checkpoint_kommando");
            AssertCompletePath(chkNav, rngNav, "Map05 poi_checkpoint_kommando -> poi_rangierhalle");

            Vector3 overpassTarget = new Vector3(355.0f, overpass.position.y + 4.8f, 300.0f);
            bool overpassFound = NavMesh.SamplePosition(overpassTarget, out NavMeshHit overpassHit, 2.5f, NavMesh.AllAreas);
            if (overpassFound && overpassHit.position.y >= overpass.position.y + 3.5f)
            {
                AssertCompletePath(chkNav, overpassHit.position, "Map05 poi_checkpoint_kommando -> Bridge_br_gleis_ueberfuehrung deck");
                AssertCompletePath(overpassHit.position, rngNav, "Map05 Bridge_br_gleis_ueberfuehrung deck -> poi_rangierhalle");
            }
            else
            {
                Assert.Fail($"NavMesh missing on elevated B54 overpass deck near {overpassTarget} (found={overpassFound}, y={(overpassFound ? overpassHit.position.y : -999f):F2}, baseY={overpass.position.y:F2}).");
            }
        }

        [UnityTest]
        public IEnumerator Map06Chemiepark_ThreeStoryLeitstandSilosAndPipeBridgesAreVerified()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map06_Chemiepark", LoadSceneMode.Single);
            while (loadOp != null && !loadOp.isDone)
            {
                yield return null;
            }

            yield return null;

            LargeMapWorldRuntime runtime = Object.FindAnyObjectByType<LargeMapWorldRuntime>();
            Assert.That(runtime, Is.Not.Null, "LargeMapWorldRuntime missing in Map06_Chemiepark.");
            Assert.That(runtime.PlayerSpawns.Count, Is.EqualTo(4), "Map06_Chemiepark must expose 4 player spawns.");

            GameObject sectorFeatures = GameObject.Find("Environment/SetDressing/SectorFeatures");
            Assert.That(sectorFeatures, Is.Not.Null, "Environment/SetDressing/SectorFeatures missing in Map06_Chemiepark.");

            int siloCount = 0;
            int pipeBridgeCount = 0;
            foreach (Transform child in sectorFeatures.transform)
            {
                if (child.name.StartsWith("Silo_", System.StringComparison.Ordinal))
                {
                    siloCount++;
                }
                else if (child.name.StartsWith("PipeBridge_", System.StringComparison.Ordinal))
                {
                    pipeBridgeCount++;
                }
            }

            Assert.That(siloCount, Is.GreaterThanOrEqualTo(14), "Map06_Chemiepark must contain >= 14 Silo_* objects under SectorFeatures.");
            Assert.That(pipeBridgeCount, Is.GreaterThanOrEqualTo(3), "Map06_Chemiepark must contain >= 3 PipeBridge_* groups under SectorFeatures.");

            BuildingEnemySpawnZone[] allBuildings = Object.FindObjectsByType<BuildingEnemySpawnZone>(FindObjectsInactive.Exclude);
            Assert.That(allBuildings.Length, Is.GreaterThanOrEqualTo(10),
                "Map06_Chemiepark must contain >= 10 walkable compiled buildings (BuildingEnemySpawnZone).");

            GameObject leitstand = GameObject.Find("Environment/Buildings/Compiled_building_leitstand");
            GameObject reaktorhalle = GameObject.Find("Environment/Buildings/Compiled_building_reaktorhalle");
            GameObject serumLabor = GameObject.Find("Environment/Buildings/Compiled_building_serum_labor");
            GameObject werksfeuerwehr = GameObject.Find("Environment/Buildings/Compiled_building_werksfeuerwehr");
            Assert.That(leitstand, Is.Not.Null, "Compiled_building_leitstand missing.");
            Assert.That(reaktorhalle, Is.Not.Null, "Compiled_building_reaktorhalle missing.");
            Assert.That(serumLabor, Is.Not.Null, "Compiled_building_serum_labor missing.");
            Assert.That(werksfeuerwehr, Is.Not.Null, "Compiled_building_werksfeuerwehr missing.");

            Vector3 spawnNav = SampleOnNavMesh(runtime.PlayerSpawns[0].Position, "Map06 NW Spawn");

            // 1. Leitstand (3G V6: F0 / F1 +4.0m / F2 +8.0m — tile (5,6) = (+2.0, +6.0) is corridor across all 3 floors, (6,6) = (+4.0, +6.0) is F0 Nord-Zugang)
            Vector3 lsPos = leitstand.transform.position;
            Vector3 lsF0 = SampleOnNavMesh(lsPos + new Vector3(4.0f, 0.0f, 6.0f), "Leitstand F0 Nord-Zugang");
            Vector3 lsF1 = SampleOnNavMesh(lsPos + new Vector3(2.0f, 4.0f, 6.0f), "Leitstand F1 Corridor");
            Vector3 lsF2 = SampleOnNavMesh(lsPos + new Vector3(2.0f, 8.0f, 6.0f), "Leitstand F2 Corridor");
            Assert.That(lsF0.y, Is.EqualTo(lsPos.y).Within(0.8f), "Leitstand F0 height mismatch.");
            Assert.That(lsF1.y, Is.EqualTo(lsPos.y + 4.0f).Within(0.8f), "Leitstand F1 height mismatch.");
            Assert.That(lsF2.y, Is.EqualTo(lsPos.y + 8.0f).Within(0.8f), "Leitstand F2 height mismatch.");

            AssertCompletePath(spawnNav, lsF0, "Map06 Spawn -> poi_leitstand (F0)");
            AssertCompletePath(lsF0, lsF1, "Map06 poi_leitstand F0 -> F1");
            AssertCompletePath(lsF1, lsF2, "Map06 poi_leitstand F1 -> F2");

            // 2. Spawn -> Reaktorhalle (under PipeBridge) -> Serum-Labor -> Werksfeuerwehr
            Vector3 reaktorNav = SampleOnNavMesh(reaktorhalle.transform.position + new Vector3(-14.5f, 0.0f, -1.0f), "Reaktorhalle West Rohrbrücken-Tor");
            Vector3 laborNav = SampleOnNavMesh(serumLabor.transform.position + new Vector3(13.5f, 0.0f, -3.0f), "Serum-Labor East Haupteingang");
            Vector3 feuerwehrNav = SampleOnNavMesh(werksfeuerwehr.transform.position + new Vector3(-12.5f, 0.0f, -2.0f), "Werksfeuerwehr West Löschtor");

            AssertCompletePath(spawnNav, reaktorNav, "Map06 Spawn -> poi_reaktorhalle (under PipeBridge)");
            AssertCompletePath(reaktorNav, laborNav, "Map06 poi_reaktorhalle -> poi_serum_labor");
            AssertCompletePath(laborNav, feuerwehrNav, "Map06 poi_serum_labor -> poi_werksfeuerwehr");
        }

        private static Transform FindDescendantByToken(Transform root, string token)
        {
            if (root == null || string.IsNullOrEmpty(token))
            {
                return null;
            }

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != root && t.name.IndexOf(token, System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return t;
                }
            }

            return null;
        }

        private static Vector3 SampleOnNavMesh(Vector3 target, string label)
        {
            bool found = NavMesh.SamplePosition(target, out NavMeshHit hit, 2.5f, NavMesh.AllAreas);
            Assert.That(found, Is.True, $"NavMesh missing at {label} ({target})");
            return hit.position;
        }

        private static void AssertCompletePath(Vector3 from, Vector3 to, string label)
        {
            var path = new NavMeshPath();
            bool ok = NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path);
            Assert.That(ok && path.status == NavMeshPathStatus.PathComplete, Is.True, $"NavMesh path incomplete for {label}: status={path.status}");
        }

        private static void AssertCapsuleSweepClear(Vector3 fromFloor, Vector3 toFloor, string label)
        {
            const float radius = 0.32f;
            Vector3 p1 = fromFloor + Vector3.up * 0.45f;
            Vector3 p2 = fromFloor + Vector3.up * 1.55f;
            Vector3 delta = toFloor - fromFloor;
            float dist = delta.magnitude;
            if (dist < 1e-4f)
            {
                return;
            }

            bool blocked = Physics.CapsuleCast(
                p1,
                p2,
                radius,
                delta / dist,
                out RaycastHit hit,
                dist,
                ~0,
                QueryTriggerInteraction.Ignore);
            Assert.That(
                blocked,
                Is.False,
                blocked
                    ? $"CapsuleCast blocked along {label} ({fromFloor} -> {toFloor}) by '{hit.collider?.name}' at {hit.point} (dist={hit.distance:F2}m)."
                    : string.Empty);
        }
    }
}
