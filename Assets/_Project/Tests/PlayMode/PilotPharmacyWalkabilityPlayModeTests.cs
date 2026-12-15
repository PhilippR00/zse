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

            // Building center is (19, 0, 6), 12x12m -> X: 13..25, Z: 0..12
            Vector3 streetWestOutside = SampleOnNavMesh(new Vector3(11.0f, 0f, 7.0f), "Street West outside main entrance");
            Vector3 northAlleyOutside = SampleOnNavMesh(new Vector3(22.0f, 0f, 13.5f), "North Alley outside delivery door");
            Vector3 egSales = SampleOnNavMesh(new Vector3(16.0f, 0f, 7.0f), "EG Verkaufsraum");
            Vector3 egBackroom = SampleOnNavMesh(new Vector3(22.0f, 0f, 5.0f), "EG Rezeptur");
            Vector3 egStorage = SampleOnNavMesh(new Vector3(22.0f, 0f, 10.0f), "EG Lager");
            Vector3 ogClinic = SampleOnNavMesh(new Vector3(16.0f, 3.5f, 9.0f), "1.OG Praxis");
            Vector3 ogOffice = SampleOnNavMesh(new Vector3(22.0f, 3.5f, 9.0f), "1.OG Büro");
            Vector3 ogBreak = SampleOnNavMesh(new Vector3(15.0f, 3.5f, 3.0f), "1.OG Pausenraum");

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

            BuildingEnemySpawnZone spawner = Object.FindAnyObjectByType<BuildingEnemySpawnZone>();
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

            // Verify multi-story loot vertical isolation (player on EG cannot loot crate on 1.OG directly above)
            LootContainerInteractable[] crates = Object.FindObjectsByType<LootContainerInteractable>(FindObjectsInactive.Exclude);
            LootContainerInteractable upperCrate = null;
            foreach (LootContainerInteractable c in crates)
            {
                if (c.transform.position.y > 2.5f)
                {
                    upperCrate = c;
                    break;
                }
            }

            Assert.That(upperCrate, Is.Not.Null, "Upper floor loot crate must exist in compiled pharmacy.");
            Vector3 directlyBelowOnGround = new Vector3(upperCrate.transform.position.x, 0.2f, upperCrate.transform.position.z);
            Assert.That(upperCrate.IsPlayerInRange(directlyBelowOnGround), Is.False, "Player on ground floor must not loot crate on upper floor through ceiling.");
            Assert.That(upperCrate.IsPlayerInRange(upperCrate.transform.position + new Vector3(0.8f, 0f, 0f)), Is.True, "Player on upper floor should loot crate normally.");

            // Verify ZERO bounding-box clipping between interior loot crates and interior furniture props
            GameObject propsRoot = GameObject.Find("Environment/Compiled_building_linden_apotheke/InteriorProps");
            GameObject lootRoot = GameObject.Find("Environment/Compiled_building_linden_apotheke/InteriorLoot");
            Assert.That(propsRoot, Is.Not.Null);
            Assert.That(lootRoot, Is.Not.Null);
            Collider[] propCols = propsRoot.GetComponentsInChildren<Collider>(false);
            foreach (LootContainerInteractable crate in lootRoot.GetComponentsInChildren<LootContainerInteractable>(false))
            {
                Bounds crateBounds = new Bounds(crate.transform.position, new Vector3(0.75f, 0.65f, 0.55f));
                foreach (Collider propCol in propCols)
                {
                    Assert.That(crateBounds.Intersects(propCol.bounds), Is.False,
                        $"Loot crate '{crate.name}' clips into interior prop '{propCol.name}'!");
                }
            }
        }

        private static Vector3 SampleOnNavMesh(Vector3 target, string label)
        {
            bool found = NavMesh.SamplePosition(target, out NavMeshHit hit, 1.5f, NavMesh.AllAreas);
            Assert.That(found, Is.True, $"NavMesh missing at {label} ({target})");
            return hit.position;
        }

        private static void AssertCompletePath(Vector3 from, Vector3 to, string label)
        {
            var path = new NavMeshPath();
            bool ok = NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path);
            Assert.That(ok && path.status == NavMeshPathStatus.PathComplete, Is.True, $"NavMesh path incomplete for {label}: status={path.status}");
        }
    }
}
