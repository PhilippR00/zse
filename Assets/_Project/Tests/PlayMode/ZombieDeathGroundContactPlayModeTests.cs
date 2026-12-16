using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Regression tests for BUG-017: killed Zombies (Walker &amp; Runner) and Raiders must settle cleanly
    /// onto the real surface beneath them (asphalt, sidewalks, slopes, stairs) rather than floating ~0.8–1.0m in mid-air.
    /// </summary>
    [TestFixture]
    public sealed class ZombieDeathGroundContactPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator KilledZombiesAndRaider_SettleOnGroundWithoutFloating_Bug017()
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

            GameObject streetPatrolsRoot = GameObject.Find("StreetPatrolEnemies");
            Assert.That(streetPatrolsRoot, Is.Not.Null, "StreetPatrolEnemies root missing in Map01_Lindenstrasse.");

            ZombieEnemyController[] zombies = streetPatrolsRoot.GetComponentsInChildren<ZombieEnemyController>(true);
            ZombieEnemyController walker = null;
            ZombieEnemyController runner = null;
            for (int i = 0; i < zombies.Length; i++)
            {
                if (zombies[i].Archetype == EnemyArchetype.Walker && walker == null) walker = zombies[i];
                if (zombies[i].Archetype == EnemyArchetype.Runner && runner == null) runner = zombies[i];
            }

            Assert.That(walker, Is.Not.Null, "Missing Walker zombie.");
            Assert.That(runner, Is.Not.Null, "Missing Runner zombie.");

            // Activate & reset both zombies on valid NavMesh road/sidewalk positions
            walker.gameObject.SetActive(true);
            walker.ResetForNewRaid();
            runner.gameObject.SetActive(true);
            runner.ResetForNewRaid();

            RaiderEnemyController[] raiders = Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
            RaiderEnemyController raider = raiders.Length > 0 ? raiders[0] : null;
            if (raider != null)
            {
                raider.gameObject.SetActive(true);
                raider.ResetForNewRaid(12345);
            }

            yield return null;
            yield return null;

            // Kill Walker, Runner, and Raider
            Assert.That(walker.ApplyHostDamage(999, walker.WorldPosition + Vector3.up, walker.WorldPosition + Vector3.forward), Is.True);
            Assert.That(runner.ApplyHostDamage(999, runner.WorldPosition + Vector3.up, runner.WorldPosition + Vector3.forward), Is.True);
            Assert.That(walker.IsAlive, Is.False);
            Assert.That(runner.IsAlive, Is.False);
            if (raider != null)
            {
                Assert.That(raider.ApplyHostDamage(999, raider.WorldPosition + Vector3.up, raider.WorldPosition + Vector3.forward, CombatFaction.Player, 0), Is.True);
                Assert.That(raider.IsAlive, Is.False);
            }

            // Advance PlayMode time past death animation + corpse grounding settle (~1.35s)
            float deadline = Time.time + 1.45f;
            while (Time.time < deadline)
            {
                yield return null;
            }

            VerifyCorpseGrounded("Walker", walker.transform, walker.CharacterAnimator);
            VerifyCorpseGrounded("Runner", runner.transform, runner.CharacterAnimator);
            if (raider != null)
            {
                VerifyCorpseGrounded("Raider", raider.transform, raider.ActiveAnimator);
            }
        }

        private static void VerifyCorpseGrounded(string label, Transform root, Animator anim)
        {
            Assert.That(anim, Is.Not.Null, $"{label}: Missing Animator.");
            Assert.That(anim.GetBool("IsDead"), Is.True, $"{label}: Animator IsDead must be true.");

            Transform hips = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
            Transform chest = anim.isHuman ? (anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.Spine)) : null;
            Transform head = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : null;
            Assert.That(hips, Is.Not.Null, $"{label}: Missing Humanoid Hips bone.");

            float lowestBodyY = hips.position.y;
            if (chest != null) lowestBodyY = Mathf.Min(lowestBodyY, chest.position.y);
            if (head != null) lowestBodyY = Mathf.Min(lowestBodyY, head.position.y);

            Vector3 rayStart = new Vector3(hips.position.x, root.position.y + 1.5f, hips.position.z);
            RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, 4.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float groundY = root.position.y;
            float bestDist = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null) continue;
                if (hits[i].collider.transform == root || hits[i].collider.transform.IsChildOf(root)) continue;
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    groundY = hits[i].point.y;
                }
            }
            if (bestDist == float.MaxValue && Terrain.activeTerrain != null)
            {
                groundY = Terrain.activeTerrain.SampleHeight(new Vector3(hips.position.x, 0f, hips.position.z)) + Terrain.activeTerrain.transform.position.y;
            }

            float clearanceAboveGround = lowestBodyY - groundY;
            float hipsAboveGround = hips.position.y - groundY;
            Assert.That(
                clearanceAboveGround,
                Is.InRange(-0.12f, 0.28f),
                $"{label}: Dead corpse lowest body bone floats or sinks! lowestY={lowestBodyY:F3}, groundY={groundY:F3}, delta={clearanceAboveGround:F3}m (expected -0.12..+0.28m; BUG-017).");
            Assert.That(
                hipsAboveGround,
                Is.LessThanOrEqualTo(0.38f),
                $"{label}: Dead corpse Hips still floating at +{hipsAboveGround:F3}m above ground (BUG-017)!");
        }
    }
}
