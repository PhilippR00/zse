using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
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
    /// Issue #267 regressions:
    /// - Dead zombies must continue advancing DeadCorpseElapsed past 1.42s so LargeMapWorldRuntime recycles them at 15s.
    /// - Dead zombies must switch Animator cullingMode to AlwaysAnimate while settling and restore the original mode afterwards.
    /// - Upright zombies must never be shoved waist-deep into the floor during death settling, and stuck-upright Animators tip flat on timeout.
    /// </summary>
    [TestFixture]
    public sealed class ZombieCorpseLifecyclePlayModeTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();
        private Scene _isolatedScene;
        private int _sceneCounter;

        [UnitySetUp]
        public IEnumerator SetUpIsolatedScene()
        {
            _sceneCounter++;
            _isolatedScene = SceneManager.CreateScene($"ZombieCorpseLifecycle_Isolated_{_sceneCounter}");
            SceneManager.SetActiveScene(_isolatedScene);

            var toUnload = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene s = SceneManager.GetSceneAt(i);
                if (s.IsValid() && s.isLoaded && s != _isolatedScene &&
                    (string.IsNullOrEmpty(s.name) || !s.name.StartsWith("InitTestScene")))
                {
                    toUnload.Add(s);
                }
            }

            for (int i = 0; i < toUnload.Count; i++)
            {
                AsyncOperation op = SceneManager.UnloadSceneAsync(toUnload[i]);
                if (op != null)
                {
                    yield return op;
                }
            }

            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }

            _created.Clear();
        }

        [UnityTest]
        public IEnumerator DeadZombie_AdvancesCorpseElapsedPastSettling_AndRestoresCullingMode_Issue267()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "GroundSlab_267";
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(20f, 1f, 20f);
            _created.Add(ground);

            ZombieEnemyController zombie = CreateTestZombie("TestZombie_CorpseElapsed267", new Vector3(0f, 0f, 0f), out Transform visualRoot, out Animator animator);
            yield return null;

            int navWarnings = 0;
            void OnLog(string msg, string _, LogType type)
            {
                if ((type == LogType.Warning || type == LogType.Error) &&
                    !string.IsNullOrEmpty(msg) &&
                    msg.IndexOf("Failed to create agent", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    navWarnings++;
                }
            }

            Application.logMessageReceived += OnLog;
            try
            {
                bool killed = zombie.ApplyHostDamage(999, zombie.WorldPosition + Vector3.up, zombie.WorldPosition + Vector3.forward);
                Assert.That(killed, Is.True);
                Assert.That(zombie.IsAlive, Is.False);
                Assert.That(zombie.IsDeadCorpseSettling, Is.False,
                    "Zombie without an active AnimatorController should finish procedural tip immediately.");
                Assert.That(animator.cullingMode, Is.EqualTo(AnimatorCullingMode.CullUpdateTransforms),
                    "Original Animator cullingMode must be restored once settling completes.");
                Assert.That(Mathf.Abs(Mathf.DeltaAngle(85f, visualRoot.localEulerAngles.x)), Is.LessThan(2.0f),
                    "Procedural corpse tip must lay VisualRoot flat onto the ground.");

                float beforeElapsed = zombie.DeadCorpseElapsed;
                float targetTime = Time.time + 0.35f;
                while (Time.time < targetTime)
                {
                    yield return null;
                }

                Assert.That(zombie.DeadCorpseElapsed, Is.GreaterThan(beforeElapsed + 0.20f),
                    "DeadCorpseElapsed must continue advancing after _isDeadCorpseSettling becomes false (regression from 126647bd).");

                // Simulate pool reuse via ResetForNewRaid(): corpse timers & transform must reset cleanly.
                zombie.ResetForNewRaid();
                Assert.That(zombie.IsAlive, Is.True);
                Assert.That(zombie.DeadCorpseElapsed, Is.EqualTo(0f).Within(0.0001f));
                Assert.That(zombie.IsDeadCorpseSettling, Is.False);
                Assert.That(visualRoot.localPosition.y, Is.EqualTo(0f).Within(0.001f));
                Assert.That(Quaternion.Angle(visualRoot.localRotation, Quaternion.identity), Is.LessThan(0.5f));
                Assert.That(navWarnings, Is.EqualTo(0));
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }

        [UnityTest]
        public IEnumerator DeadZombie_EnterDeadPresentation_ForcesAlwaysAnimateBeforeSettle_Issue267()
        {
            ZombieEnemyController zombie = CreateTestZombie("TestZombie_AlwaysAnimate267", Vector3.zero, out _, out Animator animator);
            yield return null;

            MethodInfo setAlways = typeof(ZombieEnemyController).GetMethod(
                "SetAnimatorAlwaysAnimateForDeath",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo restore = typeof(ZombieEnemyController).GetMethod(
                "RestoreAnimatorCullingMode",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(setAlways, Is.Not.Null);
            Assert.That(restore, Is.Not.Null);

            Assert.That(animator.cullingMode, Is.EqualTo(AnimatorCullingMode.CullUpdateTransforms));
            setAlways.Invoke(zombie, null);
            Assert.That(animator.cullingMode, Is.EqualTo(AnimatorCullingMode.AlwaysAnimate),
                "Dead enemies must switch Animator cullingMode to AlwaysAnimate so off-screen deaths advance instead of freezing upright.");

            restore.Invoke(zombie, null);
            Assert.That(animator.cullingMode, Is.EqualTo(AnimatorCullingMode.CullUpdateTransforms),
                "Restoring culling mode must recover the prefab's original CullUpdateTransforms setting.");
        }

        [UnityTest]
        public IEnumerator PrefabWalker_OffscreenDeath_NeverFreezesStandingInGround_AndAdvancesCorpseElapsed_Issue267()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "GroundSlab_Prefab267";
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(30f, 1f, 30f);
            _created.Add(ground);

            GameObject walkerPrefab = Resources.Load<GameObject>("Enemies/Zombie_Walker_MaleA");
            Assert.That(walkerPrefab, Is.Not.Null, "Expected Resources/Enemies/Zombie_Walker_MaleA prefab.");

            Transform staging = null;
            GameObject inst = EnemySpawnClearance.InstantiateWithDisabledNavAgent(
                walkerPrefab,
                new Vector3(0f, 0f, 0f),
                Quaternion.identity,
                null,
                ref staging,
                null);
            if (staging != null)
            {
                _created.Add(staging.gameObject);
            }
            _created.Add(inst);

            inst.SetActive(true);
            ZombieEnemyController zombie = inst.GetComponent<ZombieEnemyController>();
            Assert.That(zombie, Is.Not.Null);
            Assert.That(zombie.CharacterAnimator, Is.Not.Null);
            yield return null;

            bool killed = zombie.ApplyHostDamage(999, zombie.WorldPosition + Vector3.up, zombie.WorldPosition + Vector3.forward);
            Assert.That(killed, Is.True);
            Assert.That(zombie.IsAlive, Is.False);
            Assert.That(zombie.CharacterAnimator.cullingMode, Is.EqualTo(AnimatorCullingMode.AlwaysAnimate),
                "Killed prefab zombie must temporarily animate offscreen so Death completes.");

            // Wait past DefaultMinCompleteSeconds (2.15s) to verify both flat grounding and continued DeadCorpseElapsed advance.
            float settleDeadline = Time.time + 2.35f;
            while (Time.time < settleDeadline)
            {
                yield return null;
            }

            Assert.That(zombie.IsDeadCorpseSettling, Is.False,
                "Prefab zombie death settling must finish cleanly once Death clip settles flat.");
            Assert.That(zombie.CharacterAnimator.cullingMode, Is.EqualTo(AnimatorCullingMode.CullUpdateTransforms),
                "Culling mode must restore to CullUpdateTransforms after death settling completes.");

            Transform hips = zombie.CharacterAnimator.GetBoneTransform(HumanBodyBones.Hips);
            Assert.That(hips, Is.Not.Null);
            Assert.That(hips.position.y, Is.InRange(-0.10f, 0.35f),
                $"Killed prefab zombie Hips must rest flush on ground, not buried or standing (hipsY={hips.position.y:F3}).");

            float elapsedAtSettle = zombie.DeadCorpseElapsed;
            float postSettleDeadline = Time.time + 0.35f;
            while (Time.time < postSettleDeadline)
            {
                yield return null;
            }

            Assert.That(zombie.DeadCorpseElapsed, Is.GreaterThan(elapsedAtSettle + 0.20f),
                "DeadCorpseElapsed must keep advancing past 2.35s so stale corpses recycle at 15s.");
        }

        private ZombieEnemyController CreateTestZombie(
            string name,
            Vector3 worldPos,
            out Transform visualRoot,
            out Animator animator)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.position = worldPos;

            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.radius = 0.30f;
            capsule.height = 1.36f;
            capsule.center = new Vector3(0f, 0.68f, 0f);

            var agent = go.AddComponent<NavMeshAgent>();
            agent.enabled = false;

            var vis = new GameObject("VisualRoot");
            vis.transform.SetParent(go.transform, false);
            vis.transform.localPosition = Vector3.zero;
            vis.transform.localRotation = Quaternion.identity;
            vis.transform.localScale = Vector3.one;
            visualRoot = vis.transform;

            animator = vis.AddComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            var ctrl = go.AddComponent<ZombieEnemyController>();
            FieldInfo visField = typeof(ZombieEnemyController).GetField("_visualRoot", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo animField = typeof(ZombieEnemyController).GetField("_animator", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(visField, Is.Not.Null);
            Assert.That(animField, Is.Not.Null);
            visField.SetValue(ctrl, vis.transform);
            animField.SetValue(ctrl, animator);

            go.SetActive(true);
            _created.Add(go);
            return ctrl;
        }
    }
}
