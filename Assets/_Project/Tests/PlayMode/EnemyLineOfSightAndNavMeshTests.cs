using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class EnemyLineOfSightAndNavMeshTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();
        private NavMeshSurface _builtSurface;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_builtSurface != null)
            {
                _builtSurface.RemoveData();
                _builtSurface = null;
            }

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                {
                    Object.Destroy(_createdObjects[i]);
                }
            }

            _createdObjects.Clear();
            yield return null;
        }

        private GameObject Track(GameObject go)
        {
            _createdObjects.Add(go);
            return go;
        }

        private GameObject CreateBox(string name, Vector3 position, Vector3 scale, bool isTrigger = false)
        {
            GameObject go = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            go.name = name;
            go.transform.position = position;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.isTrigger = isTrigger;
            }

            return go;
        }

        private GameObject CreateTargetDummy(string name, Vector3 footPosition)
        {
            GameObject go = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
            go.name = name;
            // Primitive Capsule is 2m tall centered at transform.position -> offset +1m so feet rest on footPosition.
            go.transform.position = footPosition + Vector3.up;
            return go;
        }

        private ZombieEnemyController CreateZombieWithSelfColliders(Vector3 position)
        {
            GameObject go = Track(new GameObject("TestZombie_Issue73"));
            go.transform.position = position;
            NavMeshAgent agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.32f;
            agent.height = 1.8f;
            CapsuleCollider body = go.AddComponent<CapsuleCollider>();
            body.radius = 0.30f;
            body.height = 1.36f;
            body.center = new Vector3(0f, 0.68f, 0f);
            ZombieEnemyController zombie = go.AddComponent<ZombieEnemyController>();
            return zombie;
        }

        private RaiderEnemyController CreateRaiderWithSelfColliders(Vector3 position)
        {
            GameObject go = Track(new GameObject("TestRaider_Issue73"));
            go.transform.position = position;
            NavMeshAgent agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.32f;
            agent.height = 1.8f;
            CapsuleCollider body = go.AddComponent<CapsuleCollider>();
            body.radius = 0.30f;
            body.height = 1.46f;
            body.center = new Vector3(0f, 0.73f, 0f);
            RaiderEnemyController raider = go.AddComponent<RaiderEnemyController>();
            return raider;
        }

        [UnityTest]
        public IEnumerator ZombieCheckLineOfSight_IgnoresSelfCollidersAndTriggers_BlocksSolidWallAndFloorSlab()
        {
            Vector3 zombiePos = new Vector3(0f, 0f, 0f);
            Vector3 targetPos = new Vector3(0f, 0f, 6f);
            ZombieEnemyController zombie = CreateZombieWithSelfColliders(zombiePos);
            GameObject target = CreateTargetDummy("Target", targetPos);

            // Add an extra forward self-collider overlapping eye origin (reproduces X-ray self-hit bug)
            GameObject selfShield = new GameObject("SelfNoseCollider");
            selfShield.transform.SetParent(zombie.transform, false);
            selfShield.transform.localPosition = new Vector3(0f, 1.45f, 0.35f);
            selfShield.AddComponent<SphereCollider>().radius = 0.25f;

            // Add a non-solid trigger volume between zombie and target
            GameObject triggerBox = CreateBox("TriggerVolume", new Vector3(0f, 1.3f, 3f), new Vector3(3f, 3f, 0.5f), isTrigger: true);
            Physics.SyncTransforms();
            yield return null;

            Assert.That(zombie.CheckLineOfSight(zombiePos, targetPos, target.transform), Is.True,
                "Self-colliders and triggers must NOT block clear line of sight.");

            // Place a solid wall between zombie and target -> MUST return false even with self-collider in front
            GameObject wall = CreateBox("SolidWall", new Vector3(0f, 1.5f, 3f), new Vector3(5f, 4f, 0.3f));
            Physics.SyncTransforms();
            yield return null;

            Assert.That(zombie.CheckLineOfSight(zombiePos, targetPos, target.transform), Is.False,
                "Zombie must NOT X-ray through a solid wall when hitting its own collider first.");
            Assert.That(zombie.HasUnobstructedMeleePath(zombiePos, new Vector3(0f, 0f, 3.6f), target.transform), Is.False,
                "Zombie melee path must be blocked by an intervening solid wall.");

            // Remove wall & trigger; test floor/ceiling slab between floors
            Object.Destroy(wall);
            Object.Destroy(triggerBox);
            Vector3 upperTargetPos = new Vector3(0f, 3.5f, 0.8f);
            target.transform.position = upperTargetPos + Vector3.up;
            CreateBox("CeilingSlab", new Vector3(0f, 3.3f, 0f), new Vector3(6f, 0.3f, 6f));
            Physics.SyncTransforms();
            yield return null;

            Assert.That(zombie.CheckLineOfSight(zombiePos, upperTargetPos, target.transform), Is.False,
                "Zombie must NOT see or attack through a floor/ceiling slab.");
        }

        [UnityTest]
        public IEnumerator RaiderCheckLineOfSight_IgnoresSelfCollidersAndTriggers_BlocksSolidWallAndFloorSlab()
        {
            Vector3 raiderPos = new Vector3(20f, 0f, 0f);
            Vector3 targetPos = new Vector3(20f, 0f, 10f);
            RaiderEnemyController raider = CreateRaiderWithSelfColliders(raiderPos);
            GameObject target = CreateTargetDummy("Target", targetPos);

            // Add an extra forward self-collider overlapping eye origin (reproduces X-ray self-hit bug)
            GameObject selfShield = new GameObject("SelfHelmetCollider");
            selfShield.transform.SetParent(raider.transform, false);
            selfShield.transform.localPosition = new Vector3(0f, 1.52f, 0.35f);
            selfShield.AddComponent<SphereCollider>().radius = 0.25f;

            // Add a trigger between raider and target
            GameObject triggerBox = CreateBox("RaiderTriggerVolume", new Vector3(20f, 1.4f, 5f), new Vector3(3f, 3f, 0.5f), isTrigger: true);
            Physics.SyncTransforms();
            yield return null;

            Assert.That(raider.CheckLineOfSight(raiderPos, targetPos, target.transform), Is.True,
                "Self-colliders and triggers must NOT block clear raider line of sight.");

            // Solid wall must block LOS even with self-collider directly in front of ray origin
            GameObject wall = CreateBox("RaiderSolidWall", new Vector3(20f, 1.5f, 5f), new Vector3(5f, 4f, 0.3f));
            Physics.SyncTransforms();
            yield return null;

            Assert.That(raider.CheckLineOfSight(raiderPos, targetPos, target.transform), Is.False,
                "Raider must NOT X-ray through a solid wall when hitting its own collider first.");

            // Ceiling slab must block cross-floor LOS
            Object.Destroy(wall);
            Object.Destroy(triggerBox);
            Vector3 upperTargetPos = new Vector3(20f, 3.5f, 1.0f);
            target.transform.position = upperTargetPos + Vector3.up;
            CreateBox("RaiderCeilingSlab", new Vector3(20f, 3.3f, 0f), new Vector3(6f, 0.3f, 6f));
            Physics.SyncTransforms();
            yield return null;

            Assert.That(raider.CheckLineOfSight(raiderPos, upperTargetPos, target.transform), Is.False,
                "Raider must NOT see or fire through a floor/ceiling slab.");
        }

        [UnityTest]
        public IEnumerator ZombieDeactivateToPool_DisablesNavMeshAgentBeforeDeactivating()
        {
            ZombieEnemyController zombie = CreateZombieWithSelfColliders(new Vector3(40f, 0f, 0f));
            yield return null;

            Assert.That(zombie.NavAgent, Is.Not.Null);
            zombie.NavAgent.enabled = true;
            zombie.DeactivateToPool();

            Assert.That(zombie.NavAgent.enabled, Is.False,
                "DeactivateToPool must disable NavMeshAgent before SetActive(false) so pool recycling never wakes it at stale coordinates.");
            Assert.That(zombie.gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator EnsureAgentBoundToNavMesh_RebindsSlightlyOffNavMeshEnemies()
        {
            GameObject navRoot = Track(new GameObject("Issue73NavRoot"));
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Issue73NavFloor";
            floor.transform.SetParent(navRoot.transform, false);
            floor.transform.position = new Vector3(60f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(18f, 1f, 18f);
            _builtSurface = navRoot.AddComponent<NavMeshSurface>();
            _builtSurface.collectObjects = CollectObjects.Children;
            _builtSurface.BuildNavMesh();
            Physics.SyncTransforms();
            yield return null;

            // Place zombie and raider 1.6m above NavMesh so they start off-NavMesh and must snap down cleanly
            ZombieEnemyController zombie = CreateZombieWithSelfColliders(new Vector3(60f, 1.6f, 0f));
            RaiderEnemyController raider = CreateRaiderWithSelfColliders(new Vector3(62f, 1.6f, 0f));
            yield return null;

            Assert.That(zombie.EnsureAgentBoundToNavMesh(), Is.True, "Zombie should snap and rebind cleanly onto NavMesh within 4.0m.");
            Assert.That(zombie.NavAgent.isOnNavMesh, Is.True);
            Assert.That(Mathf.Abs(zombie.transform.position.y), Is.LessThan(0.5f));

            Assert.That(raider.EnsureAgentBoundToNavMesh(), Is.True, "Raider should snap and rebind cleanly onto NavMesh within 4.0m.");
            Assert.That(raider.NavAgent.isOnNavMesh, Is.True);
            Assert.That(Mathf.Abs(raider.transform.position.y), Is.LessThan(0.5f));
        }
    }
}
