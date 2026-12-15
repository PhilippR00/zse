using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Milestone 3.7 PlayMode verification for Character-Overhaul Phase 2B:
    /// - Rigged Humanoid Walker & Runner Zombies (valid Avatars, AnimatorControllers, 0x plaster normal, 0x 180-deg hack)
    /// - Upgraded Humanoid Firearm & Melee Raiders (valid Avatars, AnimatorControllers, Hand/Muzzle weapon anchors)
    /// - Live Animator parameter & state driving on Map01_Lindenstrasse & Map02_Altstadt
    /// </summary>
    [TestFixture]
    public sealed class Milestone37CharacterRigAndAnimatorPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Map01_RiggedZombiesAndRaiders_HaveValidHumanoidAnimatorsAnchorsAndZeroPlasterNormal()
        {
            yield return LoadSceneAsync(Map01ScenePath, "Map01_Lindenstrasse");

            ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);
            RaiderEnemyController[] raiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);

            Assert.That(zombies.Length, Is.GreaterThanOrEqualTo(6), "Map01 must have rigged Zombie instances.");
            Assert.That(raiders.Length, Is.GreaterThanOrEqualTo(4), "Map01 must have rigged Raider instances.");

            ZombieEnemyController walker = null;
            ZombieEnemyController runner = null;
            for (int i = 0; i < zombies.Length; i++)
            {
                ZombieEnemyController z = zombies[i];
                Assert.That(z.HasValidHumanoidAnimator, Is.True, $"Zombie '{z.name}' must have a valid Unity Humanoid Avatar + Animator.");
                Assert.That(z.HasActiveAnimator, Is.True, $"Zombie '{z.name}' must have an active AnimatorController.");
                Assert.That(z.CharacterAnimator.transform.localRotation.eulerAngles.y, Is.LessThan(1f).Or.GreaterThan(359f),
                    $"Zombie '{z.name}' model must face native +Z without a 180-deg rotation hack.");
                AssertZeroPlasterNormal(z.gameObject);

                if (z.Archetype == EnemyArchetype.Walker && walker == null) walker = z;
                if (z.Archetype == EnemyArchetype.Runner && runner == null) runner = z;
            }

            Assert.That(walker, Is.Not.Null, "Expected at least one Walker on Map01.");
            Assert.That(runner, Is.Not.Null, "Expected at least one Runner on Map01.");

            // Trigger hit & death via Host damage -> Animator must drive IsDead without flipping visualRoot 85 degrees!
            RaidGameCoordinator coordinator = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(coordinator.RequestStartRaid(coordinator.Session.Config.CreateDefaultLoadoutSelection()), Is.True);
            yield return null;

            walker.gameObject.SetActive(true);
            walker.ResetForNewRaid();
            yield return null;
            Assert.That(walker.CharacterAnimator.GetBool("IsDead"), Is.False);

            walker.ApplyHostDamage(10, walker.transform.position + Vector3.up);
            yield return null;
            Assert.That(walker.IsAlive, Is.True);

            walker.ApplyHostDamage(300, walker.transform.position + Vector3.up);
            yield return null;
            Assert.That(walker.IsAlive, Is.False);
            Assert.That(walker.CharacterAnimator.GetBool("IsDead"), Is.True, "Killing a rigged Zombie must set Animator IsDead=true.");

            // Verify both Raider styles have valid Humanoid Animators, zero plaster normals, and hand/muzzle anchors
            RaiderEnemyController raider = raiders[0];
            raider.gameObject.SetActive(true);
            raider.ConfigureRaider(2951, useRandomStyle: false, explicitStyle: RaiderCombatStyle.FirearmLoud);
            raider.ResetForNewRaid(1111);
            yield return null;

            Assert.That(raider.HasValidHumanoidAnimator, Is.True, "Firearm Raider must have a valid Humanoid Avatar + Animator.");
            Assert.That(raider.HasActiveAnimator, Is.True, "Firearm Raider must have AC_Raider_Firearm assigned.");
            Assert.That(raider.ActiveWeaponOriginAnchor, Is.Not.Null, "Firearm Raider must expose MuzzleAnchor / Anchor_Hand_R.");
            AssertZeroPlasterNormal(raider.gameObject);

            raider.ConfigureRaider(2952, useRandomStyle: false, explicitStyle: RaiderCombatStyle.MeleeStealth);
            raider.ResetForNewRaid(2222);
            yield return null;

            Assert.That(raider.HasValidHumanoidAnimator, Is.True, "Melee Raider must have a valid Humanoid Avatar + Animator.");
            Assert.That(raider.HasActiveAnimator, Is.True, "Melee Raider must have AC_Raider_Melee assigned.");
            Assert.That(raider.ActiveWeaponOriginAnchor, Is.Not.Null, "Melee Raider must expose WeaponTipAnchor / Anchor_Hand_R.");

            raider.ApplyHostDamage(300, raider.transform.position + Vector3.up);
            yield return null;
            Assert.That(raider.IsAlive, Is.False);
            Assert.That(raider.ActiveAnimator.GetBool("IsDead"), Is.True, "Killing a rigged Raider must set Animator IsDead=true.");
        }

        [UnityTest]
        public IEnumerator Map02Altstadt_HasRiggedHumanoidZombiesAndRaiders()
        {
            yield return LoadSceneAsync(Map02ScenePath, "Map02_Altstadt");

            ZombieEnemyController[] zombies = UnityEngine.Object.FindObjectsByType<ZombieEnemyController>(FindObjectsInactive.Include);
            RaiderEnemyController[] raiders = UnityEngine.Object.FindObjectsByType<RaiderEnemyController>(FindObjectsInactive.Include);
            Assert.That(zombies.Length, Is.GreaterThanOrEqualTo(6));
            Assert.That(raiders.Length, Is.GreaterThanOrEqualTo(4));

            for (int i = 0; i < zombies.Length; i++)
            {
                Assert.That(zombies[i].HasValidHumanoidAnimator, Is.True, $"Map02 Zombie '{zombies[i].name}' missing valid Humanoid Animator.");
            }

            for (int i = 0; i < raiders.Length; i++)
            {
                Assert.That(raiders[i].HasValidHumanoidAnimator, Is.True, $"Map02 Raider '{raiders[i].name}' missing valid Humanoid Animator.");
            }
        }

        private static void AssertZeroPlasterNormal(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null || !mat.HasProperty("_BumpMap")) continue;
                    Texture bump = mat.GetTexture("_BumpMap");
                    if (bump != null)
                    {
                        Assert.That(bump.name.IndexOf("Plaster", StringComparison.OrdinalIgnoreCase), Is.LessThan(0),
                            $"Plaster normal map '{bump.name}' found on '{root.name}' material '{mat.name}'!");
                    }
                }
            }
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
