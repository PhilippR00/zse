using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// PlayMode verification suite for ZSE Character Pipeline v3 Packet 4:
    /// - All 4 new Animator Controllers (AC_Zombie_Crawler, AC_Zombie_Howler, AC_Zombie_Bruiser, AC_Raider_Rifle)
    ///   plus AC_Raider_Firearm Reload state: 100% Mixamo clips, iKPass, iKOnFeet, Simple1D BlendTrees, UpperBody_Combat AvatarMask.
    /// - Prefab controller and CharacterFacialExpressionController wiring across Zombie and Raider prefabs.
    /// - CharacterFacialExpressionController LOD0-only caching, distance/LOD culling (0 writes), deterministic Viktor/Raider blinks,
    ///   and Howler/Bruiser facial expressions.
    /// - ZombieVisualVariationPresenter dedicated Crawl/Scream hack suppression (with legacy compatibility when false).
    /// - Runtime Howler scream trigger, Bruiser charge state, Raider reload replication (eventKind == 5), and clean hitboxes.
    /// </summary>
    [TestFixture]
    public sealed class MixamoV3AndFacialMimicPlayModeTests
    {
        private const string MixamoFolderPrefix = "Assets/_Project/Art/Animations/Mixamo/";

        private const string CrawlerAcPath = "Assets/_Project/Art/Animations/AC_Zombie_Crawler.controller";
        private const string HowlerAcPath = "Assets/_Project/Art/Animations/AC_Zombie_Howler.controller";
        private const string BruiserAcPath = "Assets/_Project/Art/Animations/AC_Zombie_Bruiser.controller";
        private const string RaiderFirearmAcPath = "Assets/_Project/Art/Animations/AC_Raider_Firearm.controller";
        private const string RaiderRifleAcPath = "Assets/_Project/Art/Animations/AC_Raider_Rifle.controller";

        private const string ZombieCrawlerPrefabPath = "Assets/_Project/Prefabs/Enemies/Zombie_Crawler.prefab";
        private const string ZombieHowlerPrefabPath = "Assets/_Project/Prefabs/Enemies/Zombie_Howler.prefab";
        private const string ZombieBruiserPrefabPath = "Assets/_Project/Prefabs/Enemies/Zombie_Bruiser.prefab";
        private const string RaiderScoutPrefabPath = "Assets/_Project/Prefabs/Enemies/Raider_Scout.prefab";
        private const string RaiderBreacherPrefabPath = "Assets/_Project/Prefabs/Enemies/Raider_Breacher.prefab";
        private const string RaiderMarksmanPrefabPath = "Assets/_Project/Prefabs/Enemies/Raider_Marksman.prefab";
        private const string RaiderLeaderPrefabPath = "Assets/_Project/Prefabs/Enemies/Raider_Leader.prefab";
        private const string RaiderHostilePrefabPath = "Assets/_Project/Prefabs/Enemies/Raider_Hostile.prefab";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();
        private readonly List<Mesh> _cleanupMeshes = new List<Mesh>();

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

            for (int i = _cleanupMeshes.Count - 1; i >= 0; i--)
            {
                if (_cleanupMeshes[i] != null)
                {
                    UnityEngine.Object.Destroy(_cleanupMeshes[i]);
                }
            }

            _cleanupMeshes.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator NewV3AnimatorControllers_AndRaiderReload_Use100PercentMixamoClips_WithIkBlendTreesAndMasks()
        {
#if UNITY_EDITOR
            string[] paths =
            {
                CrawlerAcPath,
                HowlerAcPath,
                BruiserAcPath,
                RaiderFirearmAcPath,
                RaiderRifleAcPath
            };

            var loaded = new Dictionary<string, UnityEditor.Animations.AnimatorController>(StringComparer.Ordinal);
            for (int i = 0; i < paths.Length; i++)
            {
                var ac = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(paths[i]);
                Assert.That(ac, Is.Not.Null, $"Missing AnimatorController at '{paths[i]}'.");
                AssertAllControllerMotionsAreMixamo(ac, paths[i]);
                Assert.That(ac.layers[0].iKPass, Is.True, $"{paths[i]} Base Layer must have iKPass == true.");
                loaded[paths[i]] = ac;
            }

            // AC_Zombie_Crawler
            UnityEditor.Animations.AnimatorController crawlerAc = loaded[CrawlerAcPath];
            AssertHasParameters(crawlerAc, CrawlerAcPath,
                "Speed", "MoveAnimSpeed", "CycleOffset", "MirrorGait", "IsChasing", "Attack", "Hit", "IsDead");
            AssertBlendTreeState(crawlerAc.layers[0].stateMachine, "Locomotion", "Speed", "MoveAnimSpeed", expectIkOnFeet: true, CrawlerAcPath);
            AssertStateIkOnFeet(crawlerAc.layers[0].stateMachine, "Crawler_Attack", CrawlerAcPath);
            AssertStateExists(crawlerAc.layers[0].stateMachine, "Death", CrawlerAcPath);
            AssertUpperBodyLayer(crawlerAc, CrawlerAcPath, "Hit_React");

            // AC_Zombie_Howler
            UnityEditor.Animations.AnimatorController howlerAc = loaded[HowlerAcPath];
            AssertHasParameters(howlerAc, HowlerAcPath,
                "Speed", "MoveAnimSpeed", "CycleOffset", "MirrorGait", "IsChasing", "Attack", "Hit", "IsDead",
                "IsScreaming", "Scream");
            AssertBlendTreeState(howlerAc.layers[0].stateMachine, "Locomotion", "Speed", "MoveAnimSpeed", expectIkOnFeet: true, HowlerAcPath);
            AssertStateIkOnFeet(howlerAc.layers[0].stateMachine, "Scream", HowlerAcPath);
            AssertStateIkOnFeet(howlerAc.layers[0].stateMachine, "Attack_Slash", HowlerAcPath);
            AssertStateExists(howlerAc.layers[0].stateMachine, "Death", HowlerAcPath);
            AssertUpperBodyLayer(howlerAc, HowlerAcPath, "Hit_React");

            // AC_Zombie_Bruiser
            UnityEditor.Animations.AnimatorController bruiserAc = loaded[BruiserAcPath];
            AssertHasParameters(bruiserAc, BruiserAcPath,
                "Speed", "MoveAnimSpeed", "CycleOffset", "MirrorGait", "IsChasing", "Attack", "Hit", "IsDead",
                "IsCharging");
            AssertBlendTreeState(bruiserAc.layers[0].stateMachine, "Locomotion", "Speed", "MoveAnimSpeed", expectIkOnFeet: true, BruiserAcPath);
            AssertStateIkOnFeet(bruiserAc.layers[0].stateMachine, "Bruiser_Charge", BruiserAcPath);
            AssertStateIkOnFeet(bruiserAc.layers[0].stateMachine, "Bruiser_Smash", BruiserAcPath);
            AssertStateExists(bruiserAc.layers[0].stateMachine, "Death", BruiserAcPath);
            AssertUpperBodyLayer(bruiserAc, BruiserAcPath, "Hit_React");

            // AC_Raider_Firearm (Reload state added)
            UnityEditor.Animations.AnimatorController firearmAc = loaded[RaiderFirearmAcPath];
            AssertHasParameters(firearmAc, RaiderFirearmAcPath,
                "Speed", "MoveAnimSpeed", "IsAiming", "Fire", "AttackMelee", "Hit", "IsDead",
                "IsReloading", "Reload", "ReloadSpeed");
            AssertBlendTreeState(firearmAc.layers[0].stateMachine, "Locomotion", "Speed", "MoveAnimSpeed", expectIkOnFeet: true, RaiderFirearmAcPath);
            AssertUpperBodyLayer(firearmAc, RaiderFirearmAcPath, "Aim_Fire_Pistol", "Attack_Melee", "Hit_React", "Reload");
            AssertStateSpeedParam(firearmAc.layers[1].stateMachine, "Reload", "ReloadSpeed", RaiderFirearmAcPath);

            // AC_Raider_Rifle
            UnityEditor.Animations.AnimatorController rifleAc = loaded[RaiderRifleAcPath];
            AssertHasParameters(rifleAc, RaiderRifleAcPath,
                "Speed", "MoveAnimSpeed", "IsAiming", "Fire", "AttackMelee", "Hit", "IsDead",
                "IsReloading", "Reload", "ReloadSpeed");
            AssertBlendTreeState(rifleAc.layers[0].stateMachine, "Locomotion", "Speed", "MoveAnimSpeed", expectIkOnFeet: true, RaiderRifleAcPath);
            AssertStateExists(rifleAc.layers[0].stateMachine, "Death", RaiderRifleAcPath);
            AssertUpperBodyLayer(rifleAc, RaiderRifleAcPath, "Aim_Fire_Rifle", "Attack_Melee", "Hit_React", "Reload");
            AssertStateSpeedParam(rifleAc.layers[1].stateMachine, "Reload", "ReloadSpeed", RaiderRifleAcPath);

            yield break;
#else
            Assert.Ignore("Editor-only AnimatorController inspection.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator EnemyPrefabs_WireExpectedV3Controllers_AndFacialExpressionControllers()
        {
#if UNITY_EDITOR
            var expected = new[]
            {
                (Prefab: ZombieCrawlerPrefabPath, Controller: CrawlerAcPath, Role: FacialExpressionRole.Zombie),
                (Prefab: ZombieHowlerPrefabPath, Controller: HowlerAcPath, Role: FacialExpressionRole.Howler),
                (Prefab: ZombieBruiserPrefabPath, Controller: BruiserAcPath, Role: FacialExpressionRole.Bruiser),
                (Prefab: RaiderScoutPrefabPath, Controller: RaiderFirearmAcPath, Role: FacialExpressionRole.Raider),
                (Prefab: RaiderBreacherPrefabPath, Controller: RaiderRifleAcPath, Role: FacialExpressionRole.Raider),
                (Prefab: RaiderMarksmanPrefabPath, Controller: RaiderRifleAcPath, Role: FacialExpressionRole.Raider),
                (Prefab: RaiderLeaderPrefabPath, Controller: RaiderRifleAcPath, Role: FacialExpressionRole.Raider)
            };

            for (int i = 0; i < expected.Length; i++)
            {
                var spec = expected[i];
                GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(spec.Prefab);
                RuntimeAnimatorController expectedAc = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(spec.Controller);
                Assert.That(prefab, Is.Not.Null, $"Missing prefab at '{spec.Prefab}'.");
                Assert.That(expectedAc, Is.Not.Null, $"Missing controller at '{spec.Controller}'.");

                Animator anim = prefab.GetComponentInChildren<Animator>(includeInactive: true);
                Assert.That(anim, Is.Not.Null, $"Prefab '{spec.Prefab}' missing Animator.");
                Assert.That(anim.runtimeAnimatorController, Is.EqualTo(expectedAc),
                    $"Prefab '{spec.Prefab}' expected controller '{spec.Controller}', got '{(anim.runtimeAnimatorController != null ? anim.runtimeAnimatorController.name : "null")}'.");

                CharacterFacialExpressionController facial = prefab.GetComponent<CharacterFacialExpressionController>();
                Assert.That(facial, Is.Not.Null, $"Prefab '{spec.Prefab}' missing CharacterFacialExpressionController.");
                Assert.That(facial.Role, Is.EqualTo(spec.Role), $"Prefab '{spec.Prefab}' unexpected FacialExpressionRole.");
            }

            yield break;
#else
            Assert.Ignore("Editor-only prefab inspection.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator CharacterFacialExpressionController_CachesLod0Only_CullsBeyond22mOrLod1_AndDrivesAllRoles()
        {
            // Synthetic hierarchy with LOD0, LOD1, LOD2 SkinnedMeshRenderers containing Blink, JawOpen, BrowAngry.
            var root = new GameObject("Test_FacialRig");
            _cleanupObjects.Add(root);

            SkinnedMeshRenderer lod0 = CreateSyntheticBlendShapeRenderer(root.transform, "Head_LOD0");
            SkinnedMeshRenderer lod1 = CreateSyntheticBlendShapeRenderer(root.transform, "Head_LOD1");
            SkinnedMeshRenderer lod2 = CreateSyntheticBlendShapeRenderer(root.transform, "Head_LOD2");

            CharacterFacialExpressionController facial = root.AddComponent<CharacterFacialExpressionController>();

            // 1. Viktor: strict LOD0 cache + deterministic blink within 3-6s + 0 writes when culled (>22m or LOD1/LOD2).
            facial.Configure(FacialExpressionRole.SurvivorViktor, root.transform, animator: null, seed: 42);
            bool hasCache = facial.TryGetCachedBlendShapeCounts(out int rendererCount, out int blinkCount, out int jawCount, out int browCount);
            Assert.That(hasCache, Is.True);
            Assert.That(rendererCount, Is.EqualTo(1), "Facial controller must cache strictly LOD0 (skipping _LOD1 and _LOD2).");
            Assert.That(blinkCount, Is.EqualTo(1));
            Assert.That(jawCount, Is.EqualTo(1));
            Assert.That(browCount, Is.EqualTo(1));
            Assert.That(facial.NextBlinkTimerSeconds, Is.InRange(3.0f, 6.0f));

            float peakBlink = 0f;
            bool returnedOpen = false;
            bool sawPeak = false;
            for (int step = 0; step < 360; step++)
            {
                facial.EvaluateStep(0.02f, distanceSq: 16f, isLod0Active: true);
                if (facial.CurrentBlink01 > peakBlink)
                {
                    peakBlink = facial.CurrentBlink01;
                }

                if (facial.CurrentBlink01 > 0.90f)
                {
                    sawPeak = true;
                }
                else if (sawPeak && facial.CurrentBlink01 < 0.01f)
                {
                    returnedOpen = true;
                    break;
                }
            }

            Assert.That(sawPeak, Is.True, $"Viktor must blink within ~7.2s (peak={peakBlink:F3}).");
            Assert.That(returnedOpen, Is.True, "Viktor blink must smoothly reopen to 0.");
            Assert.That(lod1.GetBlendShapeWeight(0), Is.EqualTo(0f), "LOD1 Blink weight must remain untouched.");
            Assert.That(lod2.GetBlendShapeWeight(0), Is.EqualTo(0f), "LOD2 Blink weight must remain untouched.");

            // Culled by distance (>22m) and by LOD1/LOD2 -> 0 writes!
            facial.SetCombatState(true, true, true, true, true, false);
            int writesBeforeCull = facial.BlendShapeWriteCount;
            facial.EvaluateStep(0.05f, distanceSq: 23f * 23f, isLod0Active: true);
            Assert.That(facial.IsMimicActive, Is.False);
            Assert.That(facial.BlendShapeWriteCount, Is.EqualTo(writesBeforeCull), "Must perform 0 BlendShape writes beyond 22m.");

            facial.EvaluateStep(0.05f, distanceSq: 4f, isLod0Active: false);
            Assert.That(facial.IsMimicActive, Is.False);
            Assert.That(facial.BlendShapeWriteCount, Is.EqualTo(writesBeforeCull), "Must perform 0 BlendShape writes on LOD1/LOD2.");

            // Immediate override & ResetExpressions
            facial.SetExpressionImmediate(0.85f, 0.25f, 0.6f);
            Assert.That(lod0.GetBlendShapeWeight(0), Is.EqualTo(85f).Within(0.1f));
            Assert.That(lod0.GetBlendShapeWeight(1), Is.EqualTo(25f).Within(0.1f));
            Assert.That(lod0.GetBlendShapeWeight(2), Is.EqualTo(60f).Within(0.1f));
            Assert.That(lod1.GetBlendShapeWeight(0), Is.EqualTo(0f));
            facial.ResetExpressions();
            Assert.That(lod0.GetBlendShapeWeight(0), Is.EqualTo(0f).Within(0.01f));
            Assert.That(lod0.GetBlendShapeWeight(1), Is.EqualTo(0f).Within(0.01f));
            Assert.That(lod0.GetBlendShapeWeight(2), Is.EqualTo(0f).Within(0.01f));

            // 2. Howler: Scream -> JawOpen 1.0 & BrowAngry 1.0; Attack -> JawOpen 0.75; Chase -> JawOpen 0.15..0.30.
            facial.Configure(FacialExpressionRole.Howler, root.transform, animator: null, seed: 7);
            facial.SetCombatState(isChasing: true, isAttacking: false, isScreaming: true, isCharging: false, isCombatAngry: true, isDead: false);
            StepMany(facial, 25, 0.05f);
            Assert.That(facial.CurrentJawOpen01, Is.GreaterThan(0.98f), "Howler scream must drive JawOpen to ~1.0.");
            Assert.That(facial.CurrentBrowAngry01, Is.GreaterThan(0.98f), "Howler scream must drive BrowAngry to ~1.0.");
            Assert.That(lod0.GetBlendShapeWeight(1), Is.GreaterThan(98f));

            facial.SetCombatState(isChasing: true, isAttacking: true, isScreaming: false, isCharging: false, isCombatAngry: true, isDead: false);
            StepMany(facial, 30, 0.05f);
            Assert.That(facial.CurrentJawOpen01, Is.InRange(0.72f, 0.78f), "Howler attack must drive JawOpen to ~0.75.");

            facial.SetCombatState(isChasing: true, isAttacking: false, isScreaming: false, isCharging: false, isCombatAngry: true, isDead: false);
            StepMany(facial, 40, 0.05f);
            Assert.That(facial.CurrentJawOpen01, Is.InRange(0.13f, 0.32f), "Howler chase must breathe JawOpen in 0.15..0.30.");
            Assert.That(facial.CurrentBrowAngry01, Is.InRange(0.80f, 0.90f));

            // 3. Bruiser: Charge & Attack -> JawOpen 0.75, BrowAngry 1.0.
            facial.Configure(FacialExpressionRole.Bruiser, root.transform, animator: null, seed: 11);
            facial.SetCombatState(isChasing: true, isAttacking: false, isScreaming: false, isCharging: true, isCombatAngry: true, isDead: false);
            StepMany(facial, 30, 0.05f);
            Assert.That(facial.CurrentJawOpen01, Is.InRange(0.72f, 0.78f), "Bruiser charge must drive JawOpen to ~0.75.");
            Assert.That(facial.CurrentBrowAngry01, Is.GreaterThan(0.98f));

            facial.SetCombatState(isChasing: false, isAttacking: true, isScreaming: false, isCharging: false, isCombatAngry: true, isDead: false);
            StepMany(facial, 30, 0.05f);
            Assert.That(facial.CurrentJawOpen01, Is.InRange(0.72f, 0.78f), "Bruiser attack must drive JawOpen to ~0.75.");

            // 4. Raider: Blink + BrowAngry in combat/aim/reload.
            facial.Configure(FacialExpressionRole.Raider, root.transform, animator: null, seed: 19);
            facial.SetCombatState(isChasing: false, isAttacking: false, isScreaming: false, isCharging: false, isCombatAngry: true, isDead: false);
            bool raiderBlinked = false;
            for (int step = 0; step < 360; step++)
            {
                facial.EvaluateStep(0.02f, distanceSq: 25f, isLod0Active: true);
                if (facial.CurrentBlink01 > 0.85f)
                {
                    raiderBlinked = true;
                }
            }

            Assert.That(raiderBlinked, Is.True, "Raider must blink deterministically within 3-6s.");
            Assert.That(facial.CurrentBrowAngry01, Is.GreaterThan(0.98f), "Raider must frown (BrowAngry 1.0) in combat/aim/reload.");

            facial.SetCombatState(false, false, false, false, false, isDead: false);
            StepMany(facial, 30, 0.05f);
            Assert.That(facial.CurrentBrowAngry01, Is.LessThan(0.02f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ZombieVisualVariationPresenter_SuppressesCrawlerStandHack_AndHowlerTremor_WhenDedicatedClipsExist()
        {
            var visualGo = new GameObject("Test_ZombieVisualRoot");
            _cleanupObjects.Add(visualGo);

            using (var presenter = new ZombieVisualVariationPresenter())
            {
                var basePos = new Vector3(0.1f, 0.05f, -0.2f);

                // Dedicated crawl clip -> NO -0.16m Y hack!
                presenter.ApplySpecialPostureVisual(
                    EnemySpecialPhase.CrawlerAmbushCrouch,
                    1.25f,
                    basePos,
                    visualGo.transform,
                    hasDedicatedCrawlAnimation: true);
                Assert.That(visualGo.transform.localPosition.y, Is.EqualTo(basePos.y).Within(0.0001f));
                Assert.That(visualGo.transform.localPosition.x, Is.EqualTo(basePos.x).Within(0.0001f));
                Assert.That(visualGo.transform.localPosition.z, Is.EqualTo(basePos.z).Within(0.0001f));

                // Fallback (false) -> legacy -0.16m crouch offset preserved!
                presenter.ApplySpecialPostureVisual(
                    EnemySpecialPhase.CrawlerAmbushCrouch,
                    1.25f,
                    basePos,
                    visualGo.transform,
                    hasDedicatedCrawlAnimation: false);
                Assert.That(visualGo.transform.localPosition.y, Is.EqualTo(basePos.y - 0.16f).Within(0.0001f));

                // Dedicated Howler scream clip -> NO sinusoidal position tremor!
                presenter.ApplySpecialPostureVisual(
                    EnemySpecialPhase.HowlerWindup,
                    0.37f,
                    basePos,
                    visualGo.transform,
                    hasDedicatedCrawlAnimation: false,
                    hasDedicatedScreamAnimation: true);
                Assert.That(Vector3.Distance(visualGo.transform.localPosition, basePos), Is.LessThan(0.0001f));

                // Fallback (false) -> tremor still active.
                presenter.ApplySpecialPostureVisual(
                    EnemySpecialPhase.HowlerWindup,
                    0.37f,
                    basePos,
                    visualGo.transform,
                    hasDedicatedCrawlAnimation: false,
                    hasDedicatedScreamAnimation: false);
                Assert.That(Vector3.Distance(visualGo.transform.localPosition, basePos), Is.GreaterThan(0.005f));
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator SpecialZombieAndRaiderStates_DriveScreamChargeReloadTriggers_AndMaintainCleanHitboxes()
        {
#if UNITY_EDITOR
            // 1. Clean hitboxes across Crawler, Howler, Bruiser, Marksman, Leader (NavMesh-free safe spawn!).
            string[] hitboxPrefabs =
            {
                ZombieCrawlerPrefabPath,
                ZombieHowlerPrefabPath,
                ZombieBruiserPrefabPath,
                RaiderMarksmanPrefabPath,
                RaiderLeaderPrefabPath
            };

            for (int i = 0; i < hitboxPrefabs.Length; i++)
            {
                GameObject inst = InstantiateWithoutNavMeshWarning(hitboxPrefabs[i], new Vector3(i * 4f, 0f, 0f));
                yield return null;

                CapsuleCollider torso = inst.GetComponent<CapsuleCollider>();
                Assert.That(torso, Is.Not.Null, $"{hitboxPrefabs[i]} missing torso CapsuleCollider.");

                ZombieEnemyController z = inst.GetComponent<ZombieEnemyController>();
                if (z != null)
                {
                    Assert.That(z.HasDedicatedHeadCollider, Is.True, $"{hitboxPrefabs[i]} missing enabled HeadHitbox.");
                    Assert.That(torso.bounds.max.y, Is.LessThan(z.HeadWorldPosition.y),
                        $"{hitboxPrefabs[i]} torso max.y ({torso.bounds.max.y:F3}) must stay below skull center ({z.HeadWorldPosition.y:F3}).");
                }
                else
                {
                    RaiderEnemyController r = inst.GetComponent<RaiderEnemyController>();
                    Assert.That(r, Is.Not.Null, $"{hitboxPrefabs[i]} missing enemy controller.");
                    Assert.That(r.HasDedicatedHeadCollider, Is.True, $"{hitboxPrefabs[i]} missing enabled HeadHitbox.");
                    Assert.That(torso.bounds.max.y, Is.LessThan(r.HeadWorldPosition.y),
                        $"{hitboxPrefabs[i]} torso max.y ({torso.bounds.max.y:F3}) must stay below skull center ({r.HeadWorldPosition.y:F3}).");
                }

                UnityEngine.Object.Destroy(inst);
                _cleanupObjects.Remove(inst);
            }

            // Create a local close-range test camera so LOD0/22m facial culling is deterministic
            // regardless of where Camera.main was left by a preceding Map01 PlayMode test.
            var testCamGo = new GameObject("Test_Mimic_CloseCam");
            _cleanupObjects.Add(testCamGo);
            testCamGo.transform.position = new Vector3(4f, 1.5f, 4.5f);
            testCamGo.transform.LookAt(new Vector3(4f, 1.2f, 0f));
            Camera testCam = testCamGo.AddComponent<Camera>();
            testCam.fieldOfView = 60f;
            testCam.enabled = false;

            // 2. Howler scream client-replica trigger (eventKind == 5) & JawOpen=1.0
            GameObject howlerGo = InstantiateWithoutNavMeshWarning(ZombieHowlerPrefabPath, Vector3.zero);
            ZombieEnemyController howler = howlerGo.GetComponent<ZombieEnemyController>();
            Assert.That(howler, Is.Not.Null);
            howler.ConfigureAsClientReplica(9401, EnemyArchetype.Howler);
            yield return null;
            Assert.That(howler.FacialController, Is.Not.Null);
            howler.FacialController.SetTestCameraOverride(testCam);

            howler.ApplyClientReplicatedState(Vector3.zero, 0f, 0f, isChasing: false, isDead: false, eventSeq: 0, eventKind: 0);
            howler.ApplyClientReplicatedState(Vector3.zero, 0f, 0f, isChasing: true, isDead: false, eventSeq: 1, eventKind: 5);
            bool howlerEnteredScream = false;
            bool howlerSawIsScreaming = false;
            float howlerDeadline = Time.realtimeSinceStartup + 0.65f;
            while (Time.realtimeSinceStartup < howlerDeadline)
            {
                yield return null;
                if (howler.CharacterAnimator.GetBool("IsScreaming"))
                {
                    howlerSawIsScreaming = true;
                }

                if (howler.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Scream"))
                {
                    howlerEnteredScream = true;
                }
            }

            Assert.That(howlerSawIsScreaming, Is.True, "Howler eventKind==5 must set IsScreaming bool on client replica.");
            Assert.That(howlerEnteredScream, Is.True, "Howler eventKind==5 must trigger Scream state on AC_Zombie_Howler.");
            Assert.That(howler.FacialController, Is.Not.Null);
            Assert.That(howler.FacialController.CurrentJawOpen01, Is.GreaterThan(0.85f), "Howler scream replica must open JawOpen toward 1.0.");
            Assert.That(howler.FacialController.CurrentBrowAngry01, Is.GreaterThan(0.85f));

            // 3. Bruiser charge client-replica (eventKind == 6) & IsCharging + JawOpen=0.75
            GameObject bruiserGo = InstantiateWithoutNavMeshWarning(ZombieBruiserPrefabPath, new Vector3(4f, 0f, 0f));
            ZombieEnemyController bruiser = bruiserGo.GetComponent<ZombieEnemyController>();
            Assert.That(bruiser, Is.Not.Null);
            bruiser.ConfigureAsClientReplica(9402, EnemyArchetype.Bruiser);
            yield return null;
            Assert.That(bruiser.FacialController, Is.Not.Null);
            bruiser.FacialController.SetTestCameraOverride(testCam);

            bruiser.ApplyClientReplicatedState(new Vector3(4f, 0f, 0f), 0f, 3.8f, isChasing: true, isDead: false, eventSeq: 1, eventKind: 6);
            bool bruiserEnteredCharge = false;
            float bruiserDeadline = Time.realtimeSinceStartup + 0.65f;
            while (Time.realtimeSinceStartup < bruiserDeadline)
            {
                yield return null;
                if (bruiser.CharacterAnimator.GetBool("IsCharging") &&
                    bruiser.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Bruiser_Charge"))
                {
                    bruiserEnteredCharge = true;
                }
            }

            Assert.That(bruiserEnteredCharge, Is.True, "Bruiser eventKind==6 must drive IsCharging and enter Bruiser_Charge state.");
            Assert.That(bruiser.FacialController, Is.Not.Null);
            Assert.That(bruiser.FacialController.CurrentJawOpen01, Is.InRange(0.65f, 0.85f), "Bruiser charge must drive JawOpen toward 0.75.");

            // 4. Raider Reload client-replica (eventKind == 5, 0 extra network bandwidth!) on AC_Raider_Rifle (Leader) & AC_Raider_Melee safety
            var clientNmGo = new GameObject("Test_Mimic_ClientNm");
            _cleanupObjects.Add(clientNmGo);
            UnityTransport clientUtp = clientNmGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", 7829);
            NetworkManager clientNm = clientNmGo.AddComponent<NetworkManager>();
            clientNm.SetSingleton();
            clientNm.NetworkConfig = new NetworkConfig { NetworkTransport = clientUtp, EnableSceneManagement = false };
            Assert.That(clientNm.StartClient(), Is.True);
            yield return null;

            GameObject leaderGo = InstantiateWithoutNavMeshWarning(RaiderLeaderPrefabPath, new Vector3(8f, 0f, 0f));
            RaiderEnemyController leader = leaderGo.GetComponent<RaiderEnemyController>();
            Assert.That(leader, Is.Not.Null);
            yield return null;
            Assert.That(leader.IsAuthority, Is.False);
            Assert.That(leader.FacialController, Is.Not.Null);
            leader.FacialController.SetTestCameraOverride(testCam);

            leader.ApplyClientReplicatedState(
                RaiderRole.Leader,
                isFlashlightOn: false,
                new Vector3(8f, 0f, 0f),
                0f,
                moveSpeed: 0f,
                isAiming: false,
                isDead: false,
                eventSeq: 1,
                eventKind: 5);

            Assert.That(leader.ClientReloadRemaining, Is.GreaterThan(2.0f), "Leader reload duration must track ~2.8s on client replica.");
            Assert.That(leader.ActiveAnimator.GetBool("IsReloading"), Is.True);
            Assert.That(leader.ActiveAnimator.GetFloat("ReloadSpeed"), Is.InRange(0.35f, 2.5f));

            bool leaderEnteredReload = false;
            float reloadDeadline = Time.realtimeSinceStartup + 0.65f;
            while (Time.realtimeSinceStartup < reloadDeadline)
            {
                yield return null;
                if (leader.ActiveAnimator.GetCurrentAnimatorStateInfo(1).IsName("Reload"))
                {
                    leaderEnteredReload = true;
                }
            }

            Assert.That(leaderEnteredReload, Is.True, "Raider_Leader eventKind==5 must enter UpperBody_Combat Reload state.");
            Assert.That(leader.FacialController, Is.Not.Null);
            Assert.That(leader.FacialController.CurrentBrowAngry01, Is.GreaterThan(0.85f), "Reloading Raider must show angry brow.");

            // Verify Melee raider controller (no Reload params) handles eventKind == 5 cleanly without throwing.
            GameObject meleeGo = InstantiateWithoutNavMeshWarning(RaiderHostilePrefabPath, new Vector3(12f, 0f, 0f));
            RaiderEnemyController melee = meleeGo.GetComponent<RaiderEnemyController>();
            Assert.That(melee, Is.Not.Null);
            yield return null;

            melee.ApplyClientReplicatedState(
                RaiderCombatStyle.MeleeStealth,
                new Vector3(12f, 0f, 0f),
                0f,
                moveSpeed: 0f,
                isAiming: false,
                isDead: false,
                eventSeq: 1,
                eventKind: 5);
            yield return null;
            Assert.That(melee.IsAlive, Is.True);
#else
            Assert.Ignore("Editor-only prefab loading.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator RaiderRoles_HaveMuzzleReboundToWeapon_ForwardBarrel_AndAnimatorIkRelay()
        {
#if UNITY_EDITOR
            string[] prefabs =
            {
                RaiderScoutPrefabPath,
                RaiderBreacherPrefabPath,
                RaiderMarksmanPrefabPath,
                RaiderLeaderPrefabPath
            };

            for (int i = 0; i < prefabs.Length; i++)
            {
                GameObject inst = InstantiateWithoutNavMeshWarning(prefabs[i], new Vector3(i * 4f, 0f, 0f));
                yield return null;

                RaiderEnemyController raider = inst.GetComponent<RaiderEnemyController>();
                Assert.That(raider, Is.Not.Null, $"{prefabs[i]} missing RaiderEnemyController.");
                Assert.That(raider.ActiveRoleWeaponObject, Is.Not.Null, $"{prefabs[i]} did not attach role weapon.");
                Assert.That(raider.FirearmMuzzleAnchor, Is.Not.Null, $"{prefabs[i]} missing FirearmMuzzleAnchor.");
                Assert.That(raider.FirearmMuzzleAnchor.IsChildOf(raider.ActiveRoleWeaponObject.transform), Is.True,
                    $"{prefabs[i]} _firearmMuzzleAnchor must be rebound onto the spawned weapon's Anchor_Muzzle.");

                Animator anim = raider.ActiveAnimator;
                Assert.That(anim, Is.Not.Null, $"{prefabs[i]} missing ActiveAnimator.");
                Assert.That(anim.GetComponent<RaiderAnimatorIkRelay>(), Is.Not.Null,
                    $"{prefabs[i]} Animator GameObject must host RaiderAnimatorIkRelay.");

                // Evaluate a combat idle/aim frame so RightHand is posed by the AnimatorController.
                anim.SetBool("IsAiming", true);
                if (anim.HasState(0, Animator.StringToHash("Locomotion")))
                {
                    anim.Play("Locomotion", 0, 0.2f);
                }
                if (anim.layerCount > 1 && anim.HasState(1, Animator.StringToHash("Aim_Fire_Rifle")))
                {
                    anim.Play("Aim_Fire_Rifle", 1, 0.35f);
                }
                else if (anim.layerCount > 1 && anim.HasState(1, Animator.StringToHash("Aim_Fire_Pistol")))
                {
                    anim.Play("Aim_Fire_Pistol", 1, 0.35f);
                }
                anim.Update(0.05f);

                Transform gripR = FindDescendantTransformIgnoreCase(raider.ActiveRoleWeaponObject.transform, "Anchor_Grip_R");
                Assert.That(gripR, Is.Not.Null, $"{prefabs[i]} weapon missing Anchor_Grip_R.");
                Vector3 barrelDir = (raider.FirearmMuzzleAnchor.position - gripR.position).normalized;
                float forwardDot = Vector3.Dot(barrelDir, raider.transform.forward);
                Assert.That(forwardDot, Is.GreaterThan(0.30f),
                    $"{prefabs[i]} weapon barrel must aim forward (dot={forwardDot:F3}, dir={barrelDir}).");
                Assert.That(Mathf.Abs(barrelDir.y), Is.LessThan(0.75f),
                    $"{prefabs[i]} weapon barrel must not pitch sharply into sky or floor (dir.y={barrelDir.y:F3}).");

                UnityEngine.Object.Destroy(inst);
                _cleanupObjects.Remove(inst);
            }
#else
            Assert.Ignore("Editor-only prefab loading.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator CoopRemotePlayerAvatar_Initialize_ConfiguresFacialLod0Cache()
        {
#if UNITY_EDITOR
            const string survivorFbxPath = "Assets/_Project/Art/Models/CharactersAndWeapons/Char_Survivor_Hub.fbx";
            const string coopAcPath = "Assets/_Project/Art/Animations/AC_Survivor_Coop.controller";
            GameObject survivorModel = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(survivorFbxPath);
            RuntimeAnimatorController coopAc = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(coopAcPath);
            Assert.That(survivorModel, Is.Not.Null, $"Missing '{survivorFbxPath}'.");

            var avatarGo = new GameObject("Test_CoopAvatar_LodOrder");
            _cleanupObjects.Add(avatarGo);
            CoopRemotePlayerAvatar avatar = avatarGo.AddComponent<CoopRemotePlayerAvatar>();
            avatar.Initialize(7, "TestMate", survivorModel, coopAc);
            yield return null;

            CharacterFacialExpressionController facial = avatarGo.GetComponentInChildren<CharacterFacialExpressionController>(includeInactive: true);
            Assert.That(facial, Is.Not.Null, "CoopRemotePlayerAvatar.Initialize must wire CharacterFacialExpressionController.");

            const System.Reflection.BindingFlags privateInstance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            System.Reflection.FieldInfo lodGroupField = typeof(CharacterFacialExpressionController).GetField("_lodGroup", privateInstance);
            System.Reflection.FieldInfo lod0HeightField = typeof(CharacterFacialExpressionController).GetField("_lod0ScreenHeight", privateInstance);
            Assert.That(lodGroupField, Is.Not.Null);
            Assert.That(lod0HeightField, Is.Not.Null);

            LODGroup cachedLodGroup = lodGroupField.GetValue(facial) as LODGroup;
            float cachedLod0Height = (float)lod0HeightField.GetValue(facial);
            Assert.That(cachedLodGroup, Is.Not.Null, "CharacterFacialExpressionController must cache non-null LODGroup after CoopRemotePlayerAvatar.Initialize.");
            Assert.That(cachedLod0Height, Is.GreaterThan(0f), "CharacterFacialExpressionController must cache positive _lod0ScreenHeight after Initialize.");
#else
            Assert.Ignore("Editor-only asset loading.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator HowlerHostScream_HoldsJawOpenHighForAtLeastHalfSecond()
        {
#if UNITY_EDITOR
            var testCamGo = new GameObject("Test_HowlerHost_Cam");
            _cleanupObjects.Add(testCamGo);
            testCamGo.transform.position = new Vector3(0f, 1.5f, 3.5f);
            testCamGo.transform.LookAt(new Vector3(0f, 1.3f, 0f));
            Camera testCam = testCamGo.AddComponent<Camera>();
            testCam.fieldOfView = 60f;
            testCam.enabled = false;

            GameObject howlerGo = InstantiateWithoutNavMeshWarning(ZombieHowlerPrefabPath, Vector3.zero);
            ZombieEnemyController howler = howlerGo.GetComponent<ZombieEnemyController>();
            Assert.That(howler, Is.Not.Null);
            yield return null;
            Assert.That(howler.IsAuthority, Is.True);
            Assert.That(howler.FacialController, Is.Not.Null);
            howler.FacialController.SetTestCameraOverride(testCam);

            const System.Reflection.BindingFlags privateInstance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            System.Reflection.FieldInfo holdField = typeof(ZombieEnemyController).GetField("_hostScreamHoldTimer", privateInstance);
            Assert.That(holdField, Is.Not.Null, "ZombieEnemyController must track _hostScreamHoldTimer.");
            holdField.SetValue(howler, 1.10f);

            float elapsed = 0f;
            float minJawAfterWarmup = 1.0f;
            while (elapsed < 0.60f)
            {
                yield return null;
                elapsed += Time.deltaTime;
                if (elapsed >= 0.25f)
                {
                    if (howler.FacialController.CurrentJawOpen01 < minJawAfterWarmup)
                    {
                        minJawAfterWarmup = howler.FacialController.CurrentJawOpen01;
                    }
                }
            }

            Assert.That((float)holdField.GetValue(howler), Is.GreaterThan(0.25f),
                "_hostScreamHoldTimer must remain active past 0.60s after scream emit.");
            Assert.That(minJawAfterWarmup, Is.GreaterThanOrEqualTo(0.85f),
                $"Host Howler scream hold must keep JawOpen >= 0.85 over >= 0.5s (minAfterWarmup={minJawAfterWarmup:F3}).");
#else
            Assert.Ignore("Editor-only prefab loading.");
            yield break;
#endif
        }

        private static Transform FindDescendantTransformIgnoreCase(Transform root, string name)
        {
            if (root == null) return null;
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (string.Equals(all[i].name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i];
                }
            }

            return null;
        }

        private SkinnedMeshRenderer CreateSyntheticBlendShapeRenderer(Transform parent, string rendererName)
        {
            var child = new GameObject(rendererName);
            child.transform.SetParent(parent, false);

            var mesh = new Mesh { name = $"{rendererName}_Mesh" };
            var verts = new[]
            {
                new Vector3(-0.1f, 0f, 0f),
                new Vector3(0.1f, 0f, 0f),
                new Vector3(0f, 0.2f, 0f)
            };
            var delta = new[]
            {
                new Vector3(0f, 0.01f, 0f),
                new Vector3(0f, 0.01f, 0f),
                new Vector3(0f, -0.02f, 0f)
            };
            mesh.vertices = verts;
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.AddBlendShapeFrame("Blink", 100f, delta, null, null);
            mesh.AddBlendShapeFrame("JawOpen", 100f, delta, null, null);
            mesh.AddBlendShapeFrame("BrowAngry", 100f, delta, null, null);
            _cleanupMeshes.Add(mesh);

            SkinnedMeshRenderer smr = child.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.updateWhenOffscreen = true;
            return smr;
        }

        private static void StepMany(CharacterFacialExpressionController ctrl, int steps, float dt)
        {
            for (int i = 0; i < steps; i++)
            {
                ctrl.EvaluateStep(dt, distanceSq: 16f, isLod0Active: true);
            }
        }

#if UNITY_EDITOR
        private GameObject InstantiateWithoutNavMeshWarning(string prefabPath, Vector3 position)
        {
            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null, $"Missing prefab at '{prefabPath}'.");

            var inactiveParent = new GameObject("Temp_InactiveSpawnHolder");
            inactiveParent.SetActive(false);

            GameObject inst = UnityEngine.Object.Instantiate(prefab, inactiveParent.transform);
            NavMeshAgent agent = inst.GetComponent<NavMeshAgent>();
            if (agent != null)
            {
                agent.enabled = false;
            }

            inst.transform.SetParent(null, worldPositionStays: false);
            inst.transform.SetPositionAndRotation(position, Quaternion.identity);
            UnityEngine.Object.Destroy(inactiveParent);

            _cleanupObjects.Add(inst);
            return inst;
        }

        private static void AssertAllControllerMotionsAreMixamo(UnityEditor.Animations.AnimatorController ac, string acPath)
        {
            int clipCount = 0;
            for (int l = 0; l < ac.layers.Length; l++)
            {
                AssertStateMachineMotionsAreMixamo(ac.layers[l].stateMachine, acPath, ref clipCount);
            }

            Assert.That(clipCount, Is.GreaterThan(0), $"{acPath}: Expected at least one Mixamo AnimationClip.");
        }

        private static void AssertStateMachineMotionsAreMixamo(UnityEditor.Animations.AnimatorStateMachine sm, string acPath, ref int clipCount)
        {
            foreach (UnityEditor.Animations.ChildAnimatorState child in sm.states)
            {
                if (child.state == null || child.state.motion == null)
                {
                    continue;
                }

                AssertMotionIsMixamo(child.state.motion, $"{acPath} -> {child.state.name}", ref clipCount);
            }

            foreach (UnityEditor.Animations.ChildAnimatorStateMachine sub in sm.stateMachines)
            {
                if (sub.stateMachine != null)
                {
                    AssertStateMachineMotionsAreMixamo(sub.stateMachine, acPath, ref clipCount);
                }
            }
        }

        private static void AssertMotionIsMixamo(Motion motion, string context, ref int clipCount)
        {
            if (motion is UnityEditor.Animations.BlendTree tree)
            {
                UnityEditor.Animations.ChildMotion[] children = tree.children;
                Assert.That(children, Is.Not.Null.And.Length.GreaterThan(0), $"{context}: Empty BlendTree.");
                for (int i = 0; i < children.Length; i++)
                {
                    AssertMotionIsMixamo(children[i].motion, $"{context}[{i}]", ref clipCount);
                }

                return;
            }

            var clip = motion as AnimationClip;
            Assert.That(clip, Is.Not.Null, $"{context}: Unexpected non-clip motion '{motion}'.");
            string path = UnityEditor.AssetDatabase.GetAssetPath(clip);
            Assert.That(
                path.StartsWith(MixamoFolderPrefix, StringComparison.OrdinalIgnoreCase),
                Is.True,
                $"{context}: Clip '{clip.name}' loaded from '{path}' instead of '{MixamoFolderPrefix}'.");
            clipCount++;
        }

        private static UnityEditor.Animations.AnimatorState FindState(UnityEditor.Animations.AnimatorStateMachine sm, string stateName)
        {
            foreach (UnityEditor.Animations.ChildAnimatorState child in sm.states)
            {
                if (child.state != null && string.Equals(child.state.name, stateName, StringComparison.Ordinal))
                {
                    return child.state;
                }
            }

            return null;
        }

        private static void AssertStateExists(UnityEditor.Animations.AnimatorStateMachine sm, string stateName, string acPath)
        {
            Assert.That(FindState(sm, stateName), Is.Not.Null, $"{acPath}: Missing state '{stateName}'.");
        }

        private static void AssertStateIkOnFeet(UnityEditor.Animations.AnimatorStateMachine sm, string stateName, string acPath)
        {
            UnityEditor.Animations.AnimatorState st = FindState(sm, stateName);
            Assert.That(st, Is.Not.Null, $"{acPath}: Missing state '{stateName}'.");
            Assert.That(st.iKOnFeet, Is.True, $"{acPath}: State '{stateName}' must have iKOnFeet == true.");
        }

        private static void AssertStateSpeedParam(UnityEditor.Animations.AnimatorStateMachine sm, string stateName, string speedParam, string acPath)
        {
            UnityEditor.Animations.AnimatorState st = FindState(sm, stateName);
            Assert.That(st, Is.Not.Null, $"{acPath}: Missing state '{stateName}'.");
            Assert.That(st.speedParameterActive, Is.True, $"{acPath}: State '{stateName}' must activate speedParameter.");
            Assert.That(st.speedParameter, Is.EqualTo(speedParam), $"{acPath}: State '{stateName}' speedParameter mismatch.");
        }

        private static void AssertBlendTreeState(
            UnityEditor.Animations.AnimatorStateMachine sm,
            string stateName,
            string blendParam,
            string speedParam,
            bool expectIkOnFeet,
            string acPath)
        {
            UnityEditor.Animations.AnimatorState st = FindState(sm, stateName);
            Assert.That(st, Is.Not.Null, $"{acPath}: Missing BlendTree state '{stateName}'.");
            Assert.That(st.motion, Is.InstanceOf<UnityEditor.Animations.BlendTree>(), $"{acPath}: State '{stateName}' must use a BlendTree.");
            var tree = (UnityEditor.Animations.BlendTree)st.motion;
            Assert.That(tree.blendType, Is.EqualTo(UnityEditor.Animations.BlendTreeType.Simple1D), $"{acPath}: '{stateName}' must be Simple1D.");
            Assert.That(tree.blendParameter, Is.EqualTo(blendParam), $"{acPath}: '{stateName}' must blend on '{blendParam}'.");
            Assert.That(st.speedParameterActive, Is.True, $"{acPath}: '{stateName}' must drive speedParameter.");
            Assert.That(st.speedParameter, Is.EqualTo(speedParam), $"{acPath}: '{stateName}' speedParameter mismatch.");
            if (expectIkOnFeet)
            {
                Assert.That(st.iKOnFeet, Is.True, $"{acPath}: '{stateName}' must have iKOnFeet == true.");
            }
        }

        private static void AssertHasParameters(UnityEditor.Animations.AnimatorController ac, string acPath, params string[] required)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < ac.parameters.Length; i++)
            {
                names.Add(ac.parameters[i].name);
            }

            for (int i = 0; i < required.Length; i++)
            {
                Assert.That(names, Has.Member(required[i]), $"{acPath}: Missing parameter '{required[i]}'.");
            }
        }

        private static void AssertUpperBodyLayer(UnityEditor.Animations.AnimatorController ac, string acPath, params string[] requiredStates)
        {
            Assert.That(ac.layers.Length, Is.GreaterThanOrEqualTo(2), $"{acPath}: Missing Layer 1 UpperBody_Combat.");
            UnityEditor.Animations.AnimatorControllerLayer layer = ac.layers[1];
            Assert.That(layer.name, Is.EqualTo("UpperBody_Combat"), $"{acPath}: Layer 1 must be named 'UpperBody_Combat'.");
            Assert.That(layer.avatarMask, Is.Not.Null, $"{acPath}: UpperBody_Combat must have an AvatarMask assigned.");
            Assert.That(layer.blendingMode, Is.EqualTo(UnityEditor.Animations.AnimatorLayerBlendingMode.Override));
            Assert.That(layer.defaultWeight, Is.EqualTo(1f).Within(0.01f));
            AssertStateExists(layer.stateMachine, "UpperBody_Empty", acPath);

            for (int i = 0; i < requiredStates.Length; i++)
            {
                AssertStateIkOnFeet(layer.stateMachine, requiredStates[i], acPath);
            }
        }
#endif
    }
}
