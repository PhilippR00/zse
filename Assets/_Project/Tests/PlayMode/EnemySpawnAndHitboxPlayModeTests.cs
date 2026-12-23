using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Issue #92 + #109 PlayMode coverage:
    /// - All 6 v2 zombie prefabs: hitscan rays hit Head (dedicated HeadHitbox), chest, upper chest/shoulder line,
    ///   pelvis and arm cores from 4 sides, follow the animated skeleton (attack lean) and never extend into empty air.
    /// - Raider/Zombie spawn clearance rejects a vehicle BoxCollider, a hollow vehicle MeshCollider shell and roof islands,
    ///   finds free ground, relocates embedded enemies and blocks shots fired from inside a closed shell.
    /// Runs in an isolated empty scene region (no NavMesh required).
    /// </summary>
    [TestFixture]
    public sealed class EnemySpawnAndHitboxPlayModeTests
    {
        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private readonly Collider[] _overlap = new Collider[16];
        private readonly RaycastHit[] _probeHits = new RaycastHit[16];
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                {
                    Object.Destroy(_spawned[i]);
                }
            }

            _spawned.Clear();
            yield return null;
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator AllSixZombiePrefabs_RaycastsHitHeadChestShouldersPelvisAndArms_FromFourSides()
        {
            EnemyArchetype[] archetypes =
            {
                EnemyArchetype.Walker, EnemyArchetype.Runner, EnemyArchetype.Howler,
                EnemyArchetype.Riot, EnemyArchetype.Crawler, EnemyArchetype.Bruiser
            };

            for (int i = 0; i < archetypes.Length; i++)
            {
                EnemyArchetype arch = archetypes[i];
                GameObject prefab = Resources.Load<GameObject>($"Enemies/Zombie_{arch}");
                Assert.That(prefab, Is.Not.Null, $"Missing Resources/Enemies/Zombie_{arch}.prefab");

                Vector3 basePos = new Vector3(1000f + (i * 12f), 500f, 1000f);
                GameObject go = SpawnWithoutNavAgent(prefab, basePos, Quaternion.identity);
                ZombieEnemyController zombie = go.GetComponent<ZombieEnemyController>();
                Assert.That(zombie, Is.Not.Null);
                zombie.ConfigureArchetypeAndVariation(arch, 9200 + (i * 31), ZombieSpawnContext.OutdoorStreet);
                yield return null;
                yield return null;
                Physics.SyncTransforms();

                Animator anim = zombie.CharacterAnimator;
                Assert.That(zombie.HasValidHumanoidAnimator, Is.True, $"{arch} needs a Humanoid animator.");
                Assert.That(zombie.HasDedicatedHeadCollider, Is.True, $"{arch} must expose HeadHitbox.");
                Assert.That(zombie.BoneHitboxRig, Is.Not.Null, $"{arch} must build bone-following hitboxes.");
                Assert.That(zombie.BoneHitboxRig.IsBound, Is.True, $"{arch} bone hitbox rig must bind to the Humanoid skeleton.");
                Assert.That(zombie.BoneHitboxRig.ActiveSegmentCount, Is.EqualTo(CharacterBoneHitboxRig.SegmentCount),
                    $"{arch} must activate all torso/shoulder/arm/leg segments.");
                Assert.That(zombie.HeadHitRadiusMeters, Is.InRange(0.11f, 0.15f), $"{arch} head radius must stay anatomical.");

                CapsuleCollider rootCapsule = go.GetComponent<CapsuleCollider>();
                Assert.That(rootCapsule.bounds.max.y, Is.LessThan(zombie.HeadWorldPosition.y), $"{arch} torso capsule must stay below skull center.");

                AssertRigCapsulesInsideSilhouette(zombie, go, arch);

                float[] yaws = { 0f, 90f, 180f, 270f };
                for (int y = 0; y < yaws.Length; y++)
                {
                    go.transform.rotation = Quaternion.Euler(0f, yaws[y], 0f);
                    yield return null;
                    Physics.SyncTransforms();
                    AssertCoreZonesHittable(zombie, anim, arch, $"yaw {yaws[y]}");
                }

                // Fair: no hits in empty air beside or above the skull.
                go.transform.rotation = Quaternion.identity;
                yield return null;
                Physics.SyncTransforms();
                Vector3 head = zombie.HeadWorldPosition;
                Vector3 shotDir = -go.transform.forward;
                Vector3 lateral = go.transform.right;
                Vector3 beside = head + (lateral * 0.45f);
                Assert.That(RayHitsZombie(zombie, beside - (shotDir * 4f), beside, out _, out _), Is.False,
                    $"{arch}: shot 0.45m beside the skull must miss (no giant hitboxes).");
                Vector3 above = head + (Vector3.up * (zombie.HeadHitRadiusMeters + 0.14f));
                Assert.That(RayHitsZombie(zombie, above - (shotDir * 4f), above, out _, out _), Is.False,
                    $"{arch}: shot above the skull must miss.");

                // Hitboxes follow the animated skeleton (attack lunge leans head/torso forward).
                anim.SetTrigger("Attack");
                float until = Time.time + 0.45f;
                while (Time.time < until)
                {
                    yield return null;
                }

                Physics.SyncTransforms();
                Transform headBone = anim.GetBoneTransform(HumanBodyBones.Head);
                Transform neckBone = anim.GetBoneTransform(HumanBodyBones.Neck);
                Vector3 expectedHead = headBone.position + ((headBone.position - neckBone.position).normalized * 0.09f);
                Assert.That(Vector3.Distance(zombie.HeadCollider.bounds.center, expectedHead), Is.LessThan(0.06f),
                    $"{arch}: HeadHitbox must track the animated head bone.");
                AssertCoreZonesHittable(zombie, anim, arch, "attack pose");
            }
        }

        [UnityTest]
        public IEnumerator SpawnClearance_RejectsVehicleBoxHollowShellAndRoof_FindsFreeGround_AndBlocksShotsFromInside()
        {
            Vector3 origin = new Vector3(500f, 200f, 500f);
            CreateGround(origin);
            GameObject box = CreateVehicleBox("Prop_Veh_AmbulanceRTW_V3_TestBox", origin);
            GameObject shell = CreateHollowVehicleShell("VignetteVeh_test_HollowShell", origin + new Vector3(20f, 0f, 0f));
            yield return null;
            Physics.SyncTransforms();

            float r = EnemySpawnClearance.RaiderProbeRadiusMeters;
            float h = EnemySpawnClearance.DefaultProbeHeightMeters;

            // 1) Solid vehicle BoxCollider (WorldCompiler coarse vehicle collider).
            Vector3 insideBox = origin + new Vector3(0f, 0f, 0.8f);
            Assert.That(EnemySpawnClearance.IsPositionObstructed(insideBox, EnemyClearanceMode.SpawnStrict, r, h, null, _overlap, _probeHits), Is.True);
            Assert.That(EnemySpawnClearance.IsPositionObstructed(insideBox, EnemyClearanceMode.EmbeddedOnly, r, h, null, _overlap, _probeHits), Is.True);
            Vector3 freeGround = origin + new Vector3(6f, 0f, 0f);
            Assert.That(EnemySpawnClearance.IsPositionObstructed(freeGround, EnemyClearanceMode.SpawnStrict, r, h, null, _overlap, _probeHits), Is.False);
            Assert.That(EnemySpawnClearance.TryFindClearPosition(insideBox, 10f, false, r, h, null, _overlap, _probeHits, out Vector3 resolved), Is.True);
            Assert.That(EnemySpawnClearance.IsPositionObstructed(resolved, EnemyClearanceMode.SpawnStrict, r, h, null, _overlap, _probeHits), Is.False);
            Assert.That(box.GetComponent<BoxCollider>().bounds.Contains(resolved + (Vector3.up * 1.0f)), Is.False,
                "Resolved spawn must lie outside the vehicle box.");

            // 2) Vehicle roof NavMesh island.
            Vector3 roof = origin + new Vector3(0f, 2.78f, 0f);
            Assert.That(EnemySpawnClearance.IsStandingOnVehicleOrObstacleRoof(roof, null, _probeHits), Is.True);
            Assert.That(EnemySpawnClearance.IsPositionObstructed(roof, EnemyClearanceMode.EmbeddedOnly, r, h, null, _overlap, _probeHits), Is.True);

            // 3) Hollow non-convex MeshCollider shell (outward faces only): overlap misses, enclosure probes catch it.
            Vector3 insideShell = shell.transform.position + new Vector3(0f, 0f, 1.0f);
            Assert.That(EnemySpawnClearance.IsEnclosedByObstacle(insideShell, h, null, _probeHits), Is.True);
            Assert.That(EnemySpawnClearance.IsPositionObstructed(insideShell, EnemyClearanceMode.EmbeddedOnly, r, h, null, _overlap, _probeHits), Is.True);
            Assert.That(EnemySpawnClearance.IsEnclosedByObstacle(freeGround, h, null, _probeHits), Is.False);

            // 4) Root cause demo: forward rays from inside escape both shells, the reverse ray catches the wall.
            Vector3 muzzleInBox = insideBox + (Vector3.up * 1.4f);
            Vector3 targetOutside = muzzleInBox + new Vector3(12f, 0f, 0f);
            Assert.That(Physics.Raycast(muzzleInBox, Vector3.right, out RaycastHit _, 12f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.False,
                "Raycasts starting inside a convex vehicle box never report that box (why raiders could shoot out).");
            Assert.That(EnemySpawnClearance.TryFindReverseShotBlocker(muzzleInBox, targetOutside, null, null, _probeHits, out RaycastHit boxBlocker), Is.True);
            Assert.That(boxBlocker.collider, Is.SameAs(box.GetComponent<BoxCollider>()));

            Vector3 muzzleInShell = insideShell + (Vector3.up * 1.4f);
            Assert.That(EnemySpawnClearance.TryFindReverseShotBlocker(muzzleInShell, muzzleInShell + new Vector3(0f, 0f, -12f), null, null, _probeHits, out RaycastHit shellBlocker), Is.True);
            Assert.That(shellBlocker.collider, Is.SameAs(shell.GetComponent<MeshCollider>()));
            Assert.That(EnemySpawnClearance.TryFindReverseShotBlocker(freeGround + (Vector3.up * 1.4f), freeGround + new Vector3(0f, 1.4f, -12f), null, null, _probeHits, out _), Is.False,
                "Open-air shots must never be blocked.");
        }

        [UnityTest]
        public IEnumerator RaiderAndZombie_SpawnedInsideVehicle_AreRelocatedToFreeGround()
        {
            Vector3 origin = new Vector3(700f, 200f, 500f);
            CreateGround(origin);
            GameObject box = CreateVehicleBox("CurbParkedCar_RTW_Test", origin);
            yield return null;
            Physics.SyncTransforms();
            BoxCollider boxCol = box.GetComponent<BoxCollider>();

            GameObject raiderPrefab = Resources.Load<GameObject>("Enemies/Raider_Hostile");
            Assert.That(raiderPrefab, Is.Not.Null);
            GameObject raiderGo = SpawnWithoutNavAgent(raiderPrefab, origin + new Vector3(0f, 0f, 0.5f), Quaternion.identity);
            RaiderEnemyController raider = raiderGo.GetComponent<RaiderEnemyController>();
            Assert.That(raider, Is.Not.Null);

            GameObject walkerPrefab = Resources.Load<GameObject>("Enemies/Zombie_Walker");
            GameObject walkerGo = SpawnWithoutNavAgent(walkerPrefab, origin + new Vector3(0f, 0f, -0.8f), Quaternion.identity);
            ZombieEnemyController walker = walkerGo.GetComponent<ZombieEnemyController>();
            Assert.That(walker, Is.Not.Null);
            yield return null;
            Physics.SyncTransforms();

            Assert.That(raider.BoneHitboxRig, Is.Not.Null);
            Assert.That(raider.BoneHitboxRig.IsBound, Is.True, "Raider bone hitboxes must bind to the active Humanoid model.");

            Assert.That(raider.TryRelocateOutOfObstacle(EnemyClearanceMode.EmbeddedOnly), Is.True, "Raider inside an ambulance must be relocated.");
            Assert.That(walker.TryRelocateOutOfObstacle(), Is.True, "Zombie inside an ambulance must be relocated.");
            Physics.SyncTransforms();

            Assert.That(raider.ObstacleRelocationCount, Is.EqualTo(1));
            Assert.That(raider.IsEnclosedInObstacle, Is.False);
            Assert.That(boxCol.bounds.Contains(raiderGo.transform.position + (Vector3.up * 1.0f)), Is.False);
            Assert.That(boxCol.bounds.Contains(walkerGo.transform.position + (Vector3.up * 1.0f)), Is.False);
            Assert.That(EnemySpawnClearance.IsPositionObstructed(raiderGo.transform.position, EnemyClearanceMode.SpawnStrict,
                EnemySpawnClearance.RaiderProbeRadiusMeters, EnemySpawnClearance.DefaultProbeHeightMeters, raiderGo.transform, _overlap, _probeHits), Is.False);

            // Once outside, no further relocation (no teleport jitter).
            Assert.That(raider.TryRelocateOutOfObstacle(EnemyClearanceMode.EmbeddedOnly), Is.False);
            Assert.That(walker.TryRelocateOutOfObstacle(), Is.False);
        }

        private void AssertCoreZonesHittable(ZombieEnemyController zombie, Animator anim, EnemyArchetype arch, string label)
        {
            Transform root = zombie.transform;
            Vector3 shotDir = -root.forward;
            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            Transform neck = anim.GetBoneTransform(HumanBodyBones.Neck);
            Transform chest = anim.GetBoneTransform(HumanBodyBones.UpperChest)
                ?? anim.GetBoneTransform(HumanBodyBones.Chest)
                ?? anim.GetBoneTransform(HumanBodyBones.Spine);
            Transform upperArmL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform lowerArmL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);

            Vector3 head = zombie.HeadWorldPosition;
            Assert.That(RayHitsZombie(zombie, head - (shotDir * 4f), head, out CombatHitZone headZone, out _), Is.True, $"{arch} {label}: head shot must hit.");
            Assert.That(headZone, Is.EqualTo(CombatHitZone.Head), $"{arch} {label}: head shot must register Head.");

            Vector3 chestPt = chest.position;
            Assert.That(RayHitsZombie(zombie, chestPt - (shotDir * 4f), chestPt, out CombatHitZone chestZone, out _), Is.True, $"{arch} {label}: chest shot must hit.");
            Assert.That(chestZone, Is.EqualTo(CombatHitZone.Body), $"{arch} {label}: chest shot must register Body.");

            Vector3 upperChest = Vector3.Lerp(chest.position, neck.position, 0.5f);
            Assert.That(RayHitsZombie(zombie, upperChest - (shotDir * 4f), upperChest, out _, out _), Is.True,
                $"{arch} {label}: upper chest/collarbone shot must hit (former capsule-taper gap).");

            Vector3 pelvis = hips.position;
            Assert.That(RayHitsZombie(zombie, pelvis - (shotDir * 4f), pelvis, out CombatHitZone pelvisZone, out _), Is.True, $"{arch} {label}: pelvis shot must hit.");
            Assert.That(pelvisZone, Is.EqualTo(CombatHitZone.Body));

            Vector3 armCore = Vector3.Lerp(upperArmL.position, lowerArmL.position, 0.5f);
            CapsuleCollider upperArmCapsule = zombie.BoneHitboxRig.GetCapsule(2);
            Assert.That(upperArmCapsule, Is.Not.Null);
            Assert.That(Vector3.Distance(upperArmCapsule.ClosestPoint(armCore), armCore), Is.LessThan(0.005f),
                $"{arch} {label}: upper arm core must lie inside its bone hitbox.");
            Assert.That(RayHitsZombie(zombie, armCore - (shotDir * 4f), armCore, out _, out _), Is.True, $"{arch} {label}: arm core shot must hit.");
        }

        private void AssertRigCapsulesInsideSilhouette(ZombieEnemyController zombie, GameObject go, EnemyArchetype arch)
        {
            SkinnedMeshRenderer[] smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>();
            Assert.That(smrs.Length, Is.GreaterThan(0));
            Bounds visual = smrs[0].bounds;
            for (int i = 1; i < smrs.Length; i++)
            {
                visual.Encapsulate(smrs[i].bounds);
            }

            visual.Expand(0.24f);
            for (int s = 0; s < CharacterBoneHitboxRig.SegmentCount; s++)
            {
                CapsuleCollider c = zombie.BoneHitboxRig.GetCapsule(s);
                Assert.That(c, Is.Not.Null, $"{arch} segment {s}");
                Assert.That(visual.Contains(c.bounds.min) && visual.Contains(c.bounds.max), Is.True,
                    $"{arch}: {CharacterBoneHitboxRig.GetSegmentName(s)} must stay within the mesh silhouette (+12cm).");
            }

            Assert.That(visual.Contains(zombie.HeadCollider.bounds.max), Is.True, $"{arch}: HeadHitbox must stay inside the silhouette.");
        }

        private bool RayHitsZombie(ZombieEnemyController zombie, Vector3 from, Vector3 target, out CombatHitZone zone, out Collider hitCollider)
        {
            zone = CombatHitZone.Body;
            hitCollider = null;
            Vector3 delta = target - from;
            float len = delta.magnitude;
            Vector3 dir = delta / len;
            int count = Physics.RaycastNonAlloc(from, dir, _hits, len + 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count <= 0)
            {
                return false;
            }

            float bestDist = float.MaxValue;
            float bestWorldDist = float.MaxValue;
            RaycastHit closest = default;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].collider == null)
                {
                    continue;
                }

                if (_hits[i].collider.GetComponentInParent<ZombieEnemyController>() == null && _hits[i].distance < bestWorldDist)
                {
                    bestWorldDist = _hits[i].distance;
                }

                if (_hits[i].distance < bestDist)
                {
                    bestDist = _hits[i].distance;
                    closest = _hits[i];
                    found = true;
                }
            }

            if (!found)
            {
                return false;
            }

            CombatHitZoneResolver.TryPreferDedicatedHeadHit(_hits, count, bestWorldDist, ref closest, ref bestDist);
            if (closest.collider.GetComponentInParent<ZombieEnemyController>() != zombie)
            {
                return false;
            }

            hitCollider = closest.collider;
            zone = CombatHitZoneResolver.ClassifyTargetHit(zombie, closest.collider, closest.point, from, dir, isMelee: false);
            return true;
        }

        private GameObject SpawnWithoutNavAgent(GameObject prefab, Vector3 pos, Quaternion rot)
        {
            var holder = new GameObject("InactiveSpawnHolder");
            holder.SetActive(false);
            GameObject go = Object.Instantiate(prefab, pos, rot, holder.transform);
            NavMeshAgent agent = go.GetComponent<NavMeshAgent>();
            if (agent != null)
            {
                agent.enabled = false;
            }

            go.transform.SetParent(null, true);
            Object.Destroy(holder);
            _spawned.Add(go);
            return go;
        }

        private void CreateGround(Vector3 center)
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground_ClearanceTestPlane";
            ground.transform.position = center;
            ground.transform.localScale = new Vector3(8f, 1f, 8f);
            _spawned.Add(ground);
        }

        private GameObject CreateVehicleBox(string name, Vector3 groundCenter)
        {
            var go = new GameObject(name);
            go.transform.position = groundCenter;
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 1.39f, 0f);
            bc.size = new Vector3(2.33f, 2.78f, 6.09f);
            _spawned.Add(go);
            return go;
        }

        private GameObject CreateHollowVehicleShell(string name, Vector3 groundCenter)
        {
            var go = new GameObject(name);
            go.transform.position = groundCenter;
            Mesh mesh = BuildOutwardBoxMesh(new Vector3(2.33f, 2.78f, 6.09f));
            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.convex = false;
            mc.sharedMesh = mesh;
            _spawned.Add(go);
            return go;
        }

        private static Mesh BuildOutwardBoxMesh(Vector3 size)
        {
            float hx = size.x * 0.5f;
            float hz = size.z * 0.5f;
            float hy = size.y;
            var v = new Vector3[]
            {
                new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz), new Vector3(hx, hy, -hz), new Vector3(-hx, hy, -hz),
                new Vector3(-hx, 0f, hz), new Vector3(hx, 0f, hz), new Vector3(hx, hy, hz), new Vector3(-hx, hy, hz)
            };
            int[] t =
            {
                0, 2, 1, 0, 3, 2, // -Z
                4, 5, 6, 4, 6, 7, // +Z
                0, 4, 7, 0, 7, 3, // -X
                1, 2, 6, 1, 6, 5, // +X
                3, 7, 6, 3, 6, 2, // +Y
                0, 1, 5, 0, 5, 4  // -Y
            };
            var mesh = new Mesh { name = "HollowVehicleShell_Test" };
            mesh.vertices = v;
            mesh.triangles = t;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
