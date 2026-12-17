using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// AP 1.4 &amp; AP 4 PlayMode regression suite for the Adobe Mixamo Motion-Capture Overhaul:
    /// - All 6 Animator Controllers load 100% Mixamo clips from Assets/_Project/Art/Animations/Mixamo/ (0 embedded fallbacks).
    /// - Base Layer iKPass == true, 1D Locomotion BlendTrees with MoveAnimSpeed, iKOnFeet == true, and UpperBody_Combat AvatarMask layers.
    /// - CoopRemotePlayerAvatar SurvivorAnimatorIkRelay, WeaponStance (0/1/2), IsAiming, action triggers, and real Mixamo Downed/Death grounding without 82/90-deg mesh-tipping.
    /// </summary>
    [TestFixture]
    public sealed class MixamoAnimationOverhaulPlayModeTests
    {
        private const string MixamoFolderPrefix = "Assets/_Project/Art/Animations/Mixamo/";
        private const string SurvivorFbxPath = "Assets/_Project/Art/Models/CharactersAndWeapons/Char_Survivor_Hub.fbx";
        private const string SurvivorHubAcPath = "Assets/_Project/Art/Animations/AC_Survivor_Hub.controller";
        private const string SurvivorCoopAcPath = "Assets/_Project/Art/Animations/AC_Survivor_Coop.controller";
        private const string ZombieWalkerAcPath = "Assets/_Project/Art/Animations/AC_Zombie_Walker.controller";
        private const string ZombieRunnerAcPath = "Assets/_Project/Art/Animations/AC_Zombie_Runner.controller";
        private const string RaiderFirearmAcPath = "Assets/_Project/Art/Animations/AC_Raider_Firearm.controller";
        private const string RaiderMeleeAcPath = "Assets/_Project/Art/Animations/AC_Raider_Melee.controller";
        private const string RaiderPrefabPath = "Assets/_Project/Prefabs/Enemies/Raider_Hostile.prefab";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();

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
            yield return null;
        }

        [UnityTest]
        public IEnumerator AllSixAnimatorControllers_Load100PercentMixamoClips_WithIkOnFeetBlendTreesAndUpperBodyMasks()
        {
#if UNITY_EDITOR
            string[] controllerPaths =
            {
                SurvivorHubAcPath,
                SurvivorCoopAcPath,
                ZombieWalkerAcPath,
                ZombieRunnerAcPath,
                RaiderFirearmAcPath,
                RaiderMeleeAcPath
            };

            var loaded = new Dictionary<string, UnityEditor.Animations.AnimatorController>(StringComparer.Ordinal);
            for (int i = 0; i < controllerPaths.Length; i++)
            {
                string path = controllerPaths[i];
                var ac = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(path);
                Assert.That(ac, Is.Not.Null, $"Missing AnimatorController at {path}");
                loaded[path] = ac;
                AssertAllControllerMotionsAreMixamo(ac, path);
            }

            // 1. AC_Survivor_Hub
            UnityEditor.Animations.AnimatorController hubAc = loaded[SurvivorHubAcPath];
            Assert.That(hubAc.layers[0].iKPass, Is.True, "AC_Survivor_Hub Base Layer must have iKPass == true.");
            AssertStateIkOnFeet(hubAc.layers[0].stateMachine, "Idle_Alert", SurvivorHubAcPath);

            // 2. AC_Survivor_Coop
            UnityEditor.Animations.AnimatorController coopAc = loaded[SurvivorCoopAcPath];
            AssertHasParameters(coopAc, SurvivorCoopAcPath,
                "Speed", "MoveAnimSpeed", "WeaponStance", "IsAiming", "Fire", "AttackMelee", "Hit", "IsDowned", "IsDead");
            Assert.That(coopAc.layers[0].iKPass, Is.True, "AC_Survivor_Coop Base Layer must have iKPass == true.");
            AssertBlendTreeState(coopAc.layers[0].stateMachine, "Locomotion", "Speed", "MoveAnimSpeed", expectIkOnFeet: true, SurvivorCoopAcPath);
            AssertBlendTreeState(coopAc.layers[0].stateMachine, "Locomotion_Rifle", "Speed", "MoveAnimSpeed", expectIkOnFeet: true, SurvivorCoopAcPath);
            AssertStateExists(coopAc.layers[0].stateMachine, "Downed_Idle", SurvivorCoopAcPath);
            AssertStateExists(coopAc.layers[0].stateMachine, "Death", SurvivorCoopAcPath);
            AssertUpperBodyLayer(coopAc, SurvivorCoopAcPath, "Aim_Pistol", "Aim_Rifle", "Fire_Pistol", "Fire_Rifle", "Melee_Swing", "Hit_React");

            // 3. AC_Zombie_Walker & AC_Zombie_Runner
            UnityEditor.Animations.AnimatorController walkerAc = loaded[ZombieWalkerAcPath];
            Assert.That(walkerAc.layers[0].iKPass, Is.True, "AC_Zombie_Walker Base Layer must have iKPass == true.");
            AssertBlendTreeState(walkerAc.layers[0].stateMachine, "Locomotion", "Speed", "MoveAnimSpeed", expectIkOnFeet: true, ZombieWalkerAcPath);
            AssertStateIkOnFeet(walkerAc.layers[0].stateMachine, "Attack_Bite", ZombieWalkerAcPath);
            AssertUpperBodyLayer(walkerAc, ZombieWalkerAcPath, "Hit_React");

            UnityEditor.Animations.AnimatorController runnerAc = loaded[ZombieRunnerAcPath];
            Assert.That(runnerAc.layers[0].iKPass, Is.True, "AC_Zombie_Runner Base Layer must have iKPass == true.");
            AssertBlendTreeState(runnerAc.layers[0].stateMachine, "Locomotion", "Speed", "MoveAnimSpeed", expectIkOnFeet: true, ZombieRunnerAcPath);
            AssertStateIkOnFeet(runnerAc.layers[0].stateMachine, "Attack_Slash", ZombieRunnerAcPath);
            AssertUpperBodyLayer(runnerAc, ZombieRunnerAcPath, "Hit_React");

            // 4. AC_Raider_Firearm & AC_Raider_Melee
            string[] raiderPaths = { RaiderFirearmAcPath, RaiderMeleeAcPath };
            for (int r = 0; r < raiderPaths.Length; r++)
            {
                string rPath = raiderPaths[r];
                UnityEditor.Animations.AnimatorController rAc = loaded[rPath];
                AssertHasParameters(rAc, rPath, "Speed", "MoveAnimSpeed", "IsAiming", "Fire", "AttackMelee", "Hit", "IsDead");
                Assert.That(rAc.layers[0].iKPass, Is.True, $"{rPath} Base Layer must have iKPass == true.");
                AssertBlendTreeState(rAc.layers[0].stateMachine, "Locomotion", "Speed", "MoveAnimSpeed", expectIkOnFeet: true, rPath);
                AssertStateExists(rAc.layers[0].stateMachine, "Death", rPath);
                AssertUpperBodyLayer(rAc, rPath, "Aim_Fire_Pistol", "Attack_Melee", "Hit_React");
            }

            yield break;
#else
            Assert.Ignore("Editor-only AnimatorController inspection.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator CoopRemotePlayerAvatar_DrivesStancesAimingIk_AndRealMixamoDownedDeathGrounding()
        {
#if UNITY_EDITOR
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "MixamoTestGround";
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = new Vector3(5f, 1f, 5f);
            _cleanupObjects.Add(ground);

            GameObject survivorFbx = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
            RuntimeAnimatorController coopAc = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SurvivorCoopAcPath);
            Assert.That(survivorFbx, Is.Not.Null);
            Assert.That(coopAc, Is.Not.Null);

            var root = new GameObject("MixamoTest_RemoteSurvivor");
            _cleanupObjects.Add(root);
            CoopRemotePlayerAvatar avatar = root.AddComponent<CoopRemotePlayerAvatar>();
            avatar.Initialize(77UL, "ViktorTest", survivorFbx, coopAc);

            Assert.That(avatar.HasValidHumanoidAvatar, Is.True);
            Assert.That(avatar.CharacterAnimator, Is.Not.Null);
            Assert.That(avatar.CharacterAnimator.GetComponent<SurvivorAnimatorIkRelay>(), Is.Not.Null,
                "CoopRemotePlayerAvatar must attach SurvivorAnimatorIkRelay onto Animator GameObject.");

            // 1. Melee stance (WeaponStance == 0, Base Layer Locomotion)
            Vector3 pos = Vector3.zero;
            avatar.ApplyReplicatedState(
                pos, 0f, hasMelee: true, hasFirearm: true,
                PlayerLifeState.Alive, 0, 0, weaponIndex: 0,
                WeaponAttachmentFlags.None, "melee_crowbar", "gun_pistol_9mm",
                isAiming: false, actionEventSeq: 0, actionEventKind: 0, "ViktorTest");
            yield return null;
            yield return null;

            Assert.That(avatar.CharacterAnimator.GetInteger("WeaponStance"), Is.EqualTo(0));
            Assert.That(avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), Is.True);

            // 2. 1H Pistol stance + Aiming (WeaponStance == 1, IsAiming == true -> UpperBody_Combat Aim_Pistol)
            float aimStart = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - aimStart < 0.6f)
            {
                avatar.ApplyReplicatedState(
                    pos, 0f, hasMelee: true, hasFirearm: true,
                    PlayerLifeState.Alive, 0, 0, weaponIndex: 1,
                    WeaponAttachmentFlags.None, "melee_crowbar", "gun_pistol_9mm",
                    isAiming: true, actionEventSeq: 0, actionEventKind: 0, "ViktorTest");
                yield return null;
                if (avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(1).IsName("Aim_Pistol"))
                {
                    break;
                }
            }

            Assert.That(avatar.CharacterAnimator.GetInteger("WeaponStance"), Is.EqualTo(1));
            Assert.That(avatar.CharacterAnimator.GetBool("IsAiming"), Is.True);
            Assert.That(avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(1).IsName("Aim_Pistol"), Is.True,
                "Pistol aiming must drive UpperBody_Combat into Aim_Pistol.");

            // 3. 2H Carbine stance + movement -> Base Layer transitions to Locomotion_Rifle
            float moveStart = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - moveStart < 0.8f)
            {
                pos += Vector3.forward * (4.2f * Time.deltaTime);
                avatar.ApplyReplicatedState(
                    pos, 0f, hasMelee: true, hasFirearm: true,
                    PlayerLifeState.Alive, 0, 0, weaponIndex: 1,
                    WeaponAttachmentFlags.Optic, "melee_crowbar", "gun_carbine_556",
                    isAiming: true, actionEventSeq: 1, actionEventKind: 1, "ViktorTest");
                yield return null;
                if (avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion_Rifle"))
                {
                    break;
                }
            }

            Assert.That(avatar.CharacterAnimator.GetInteger("WeaponStance"), Is.EqualTo(2));
            Assert.That(avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion_Rifle"), Is.True,
                "2H rifle/carbine equipped must drive Base Layer into Locomotion_Rifle.");
            Assert.That(avatar.CharacterAnimator.GetFloat("Speed"), Is.GreaterThan(1.0f));

            // 4. Downed state -> Animator stays ENABLED, plays real Mixamo Downed_Idle, NO 82-degree tilt!
            avatar.ApplyReplicatedState(
                pos, 0f, hasMelee: true, hasFirearm: true,
                PlayerLifeState.Downed, 255, 0, weaponIndex: 1,
                WeaponAttachmentFlags.Optic, "melee_crowbar", "gun_carbine_556",
                isAiming: false, actionEventSeq: 1, actionEventKind: 0, "ViktorTest");
            float downedDeadline = Time.realtimeSinceStartup + 0.6f;
            while (Time.realtimeSinceStartup < downedDeadline)
            {
                yield return null;
            }

            Transform visualChild = avatar.CharacterAnimator.transform;
            Assert.That(avatar.CharacterAnimator.enabled, Is.True, "Downed avatar must keep Animator enabled for Mixamo Downed_Idle.");
            Assert.That(avatar.CharacterAnimator.GetBool("IsDowned"), Is.True);
            Assert.That(avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Downed_Idle"), Is.True);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(visualChild.localRotation.eulerAngles.x, 0f)), Is.LessThan(20f),
                "Downed avatar must NOT use static 82-deg mesh tipping.");
            Assert.That(avatar.TryComputeWorldRendererBounds(out Bounds downedBounds), Is.True);
            Assert.That(downedBounds.min.y, Is.InRange(-0.18f, 0.22f),
                $"Downed avatar must stay grounded near y=0 (min.y={downedBounds.min.y:F3}).");

            // 5. Dead state -> Animator stays ENABLED, plays Mixamo Survivor_Death, NO 90-degree tilt!
            avatar.ApplyReplicatedState(
                pos, 0f, hasMelee: true, hasFirearm: true,
                PlayerLifeState.Dead, 0, 0, weaponIndex: 1,
                WeaponAttachmentFlags.Optic, "melee_crowbar", "gun_carbine_556",
                isAiming: false, actionEventSeq: 1, actionEventKind: 0, "ViktorTest");
            float deathDeadline = Time.realtimeSinceStartup + 1.25f;
            while (Time.realtimeSinceStartup < deathDeadline)
            {
                yield return null;
            }

            Assert.That(avatar.CharacterAnimator.enabled, Is.True, "Dead avatar must keep Animator enabled for Mixamo Survivor_Death.");
            Assert.That(avatar.CharacterAnimator.GetBool("IsDead"), Is.True);
            Assert.That(avatar.CharacterAnimator.GetCurrentAnimatorStateInfo(0).IsName("Death"), Is.True);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(visualChild.localRotation.eulerAngles.x, 0f)), Is.LessThan(28f),
                "Dead avatar must NOT use static 90-deg mesh tipping.");
            Transform hips = avatar.CharacterAnimator.GetBoneTransform(HumanBodyBones.Hips);
            Assert.That(hips, Is.Not.Null);
            Assert.That(hips.position.y, Is.InRange(-0.12f, 0.42f),
                $"Dead avatar Hips must settle cleanly onto ground (hips.y={hips.position.y:F3}).");
#else
            Assert.Ignore("Editor-only AssetDatabase asset lookup.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator RaiderHostilePrefab_UpperBodyCombatAndBlendTreeParameters_AreActive()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_Project/Scenes/Map01_Lindenstrasse.unity",
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            GameObject raiderPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(RaiderPrefabPath);
            Assert.That(raiderPrefab, Is.Not.Null, $"Missing Raider prefab at {RaiderPrefabPath}");

            RaidGameCoordinator coord = UnityEngine.Object.FindAnyObjectByType<RaidGameCoordinator>();
            Vector3 spawnPos = coord != null && coord.PlayerController != null
                ? coord.PlayerController.transform.position
                : new Vector3(54f, 9.3f, 296f);

            GameObject inst = UnityEngine.Object.Instantiate(raiderPrefab, spawnPos, Quaternion.identity);
            _cleanupObjects.Add(inst);
            RaiderEnemyController ctrl = inst.GetComponent<RaiderEnemyController>();
            Assert.That(ctrl, Is.Not.Null);

            ctrl.ConfigureRaider(2991, useRandomStyle: false, explicitStyle: RaiderCombatStyle.FirearmLoud);
            ctrl.ResetForNewRaid(4444);
            yield return null;
            yield return null;

            Animator firearmAnim = ctrl.ActiveAnimator;
            Assert.That(firearmAnim, Is.Not.Null);
            Assert.That(firearmAnim.layerCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(firearmAnim.GetLayerName(1), Is.EqualTo("UpperBody_Combat"));
            Assert.That(firearmAnim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), Is.True);

            ctrl.ConfigureRaider(2992, useRandomStyle: false, explicitStyle: RaiderCombatStyle.MeleeStealth);
            ctrl.ResetForNewRaid(5555);
            yield return null;
            yield return null;

            Animator meleeAnim = ctrl.ActiveAnimator;
            Assert.That(meleeAnim, Is.Not.Null);
            Assert.That(meleeAnim.layerCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(meleeAnim.GetLayerName(1), Is.EqualTo("UpperBody_Combat"));
            Assert.That(meleeAnim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), Is.True);
#else
            Assert.Ignore("Editor-only AssetDatabase prefab lookup.");
            yield break;
#endif
        }

#if UNITY_EDITOR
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
                $"{context}: Clip '{clip.name}' loaded from '{path}' instead of '{MixamoFolderPrefix}' (embedded FBX fallback forbidden!).");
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
            var set = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < ac.parameters.Length; i++)
            {
                set.Add(ac.parameters[i].name);
            }

            for (int i = 0; i < required.Length; i++)
            {
                Assert.That(set.Contains(required[i]), Is.True, $"{acPath}: Missing parameter '{required[i]}'.");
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
