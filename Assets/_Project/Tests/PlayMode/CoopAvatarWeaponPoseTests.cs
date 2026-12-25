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
    /// Regression tests for GitHub Issue #134 (third-person Co-op teammate arm/IK pose):
    /// Ensures Left-Hand grip IK never pulls the off-hand backward/across the torso into hip-stowed melee
    /// (melee_fire_axe, melee_baseball_bat, melee_sledgehammer) or unaimed pistol grips, suppresses IK during
    /// Melee_Swing/Hit_React, validates anatomical torso-clearance &amp; reach envelopes, and keeps the left
    /// elbow hint outward, downward, and forward of the shoulder across all weapon categories.
    /// </summary>
    [TestFixture]
    public sealed class CoopAvatarWeaponPoseTests
    {
        private const string SurvivorFbxPath = "Assets/_Project/Art/Models/CharactersAndWeapons/Char_Survivor_Hub.fbx";
        private const string SurvivorCoopAcPath = "Assets/_Project/Art/Animations/AC_Survivor_Coop.controller";

        private readonly List<GameObject> _cleanupObjects = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            for (int i = _cleanupObjects.Count - 1; i >= 0; i--)
            {
                if (_cleanupObjects[i] != null)
                {
                    Object.Destroy(_cleanupObjects[i]);
                }
            }

            _cleanupObjects.Clear();
            yield return null;
        }

        [Test]
        public void LeftHandGripIkStanceGate_BlocksMeleeAndUnaimedPistol_AllowsRifleAndAimedPistol()
        {
            // Stance 0 (all melee 1H & 2H, e.g. melee_fire_axe, melee_baseball_bat, melee_sledgehammer):
            // AC_Survivor_Coop has no 2H melee idle clip, so Left-Hand IK must always stay off.
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripIkAllowedForStance(
                    weaponStance: 0, isAiming: false, hasUpperBodyLayer: true,
                    baseIsRifle: false, upperIsAimOrFirePistol: false, upperIsAimOrFireRifle: false,
                    upperIsCombatDisruptive: false),
                Is.False,
                "Issue #134: melee stance must never activate Left-Hand grip IK.");
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripIkAllowedForStance(
                    weaponStance: 0, isAiming: true, hasUpperBodyLayer: false,
                    baseIsRifle: false, upperIsAimOrFirePistol: false, upperIsAimOrFireRifle: false,
                    upperIsCombatDisruptive: false),
                Is.False,
                "Issue #134: melee stance must remain blocked even without an UpperBody layer.");

            // Stance 1 (pistol): blocked when lowered/unaimed, allowed only when raised to aim/fire.
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripIkAllowedForStance(
                    weaponStance: 1, isAiming: false, hasUpperBodyLayer: true,
                    baseIsRifle: false, upperIsAimOrFirePistol: false, upperIsAimOrFireRifle: false,
                    upperIsCombatDisruptive: false),
                Is.False,
                "Unaimed pistol in Locomotion must not yank the left hand across the pelvis.");
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripIkAllowedForStance(
                    weaponStance: 1, isAiming: true, hasUpperBodyLayer: true,
                    baseIsRifle: false, upperIsAimOrFirePistol: false, upperIsAimOrFireRifle: false,
                    upperIsCombatDisruptive: false),
                Is.False,
                "Pistol IK must wait until UpperBody_Combat actually transitions to Aim_Pistol/Fire_Pistol.");
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripIkAllowedForStance(
                    weaponStance: 1, isAiming: true, hasUpperBodyLayer: true,
                    baseIsRifle: false, upperIsAimOrFirePistol: true, upperIsAimOrFireRifle: false,
                    upperIsCombatDisruptive: false),
                Is.True);
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripIkAllowedForStance(
                    weaponStance: 1, isAiming: false, hasUpperBodyLayer: true,
                    baseIsRifle: false, upperIsAimOrFirePistol: true, upperIsAimOrFireRifle: false,
                    upperIsCombatDisruptive: false),
                Is.True,
                "Fire_Pistol raises both hands forward and may engage Left-Hand IK.");
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripIkAllowedForStance(
                    weaponStance: 1, isAiming: true, hasUpperBodyLayer: true,
                    baseIsRifle: false, upperIsAimOrFirePistol: true, upperIsAimOrFireRifle: false,
                    upperIsCombatDisruptive: true),
                Is.False,
                "Hit_React / Melee_Swing must suppress pistol Left-Hand IK.");

            // Stance 2 (2H SMG/Shotgun/Carbine/DMR/Sniper): allowed in Locomotion_Rifle or Aim_Rifle/Fire_Rifle only.
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripIkAllowedForStance(
                    weaponStance: 2, isAiming: false, hasUpperBodyLayer: true,
                    baseIsRifle: true, upperIsAimOrFirePistol: false, upperIsAimOrFireRifle: false,
                    upperIsCombatDisruptive: false),
                Is.True);
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripIkAllowedForStance(
                    weaponStance: 2, isAiming: false, hasUpperBodyLayer: true,
                    baseIsRifle: false, upperIsAimOrFirePistol: false, upperIsAimOrFireRifle: false,
                    upperIsCombatDisruptive: false),
                Is.False,
                "Do not pull left hand onto a 2H firearm while Base Layer is still in unarmed Locomotion.");
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripIkAllowedForStance(
                    weaponStance: 2, isAiming: true, hasUpperBodyLayer: true,
                    baseIsRifle: true, upperIsAimOrFirePistol: false, upperIsAimOrFireRifle: true,
                    upperIsCombatDisruptive: true),
                Is.False,
                "Hit_React / Melee_Swing must suppress 2H firearm Left-Hand IK.");
        }

        [Test]
        public void LeftHandGripTargetAndElbowHint_EnforceTorsoClearanceAndNaturalBend()
        {
            Vector3 shoulder = new Vector3(-0.15f, 1.40f, -0.05f);
            const float armLen = 0.56f;

            // Invalid targets (matching Issue #134 hip/rear axe grip, behind-back, cross-body & hyperextension).
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripTargetAnatomicallyValid(new Vector3(0.28f, 0.89f, 0.11f), shoulder, armLen),
                Is.False, "Must reject low right-hip melee/pistol grip target from Issue #134.");
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripTargetAnatomicallyValid(new Vector3(-0.05f, 1.00f, -0.18f), shoulder, armLen),
                Is.False, "Must reject behind-torso grip target.");
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripTargetAnatomicallyValid(new Vector3(0.32f, 1.15f, 0.30f), shoulder, armLen),
                Is.False, "Must reject excessively crossed right-side grip target.");
            Assert.That(
                CoopRemotePlayerAvatar.IsLeftHandGripTargetAnatomicallyValid(new Vector3(0.10f, 1.20f, 0.72f), shoulder, armLen),
                Is.False, "Must reject out-of-reach forward grip target.");

            // Valid Mixamo firearm & aimed-pistol targets.
            Vector3[] validTargets =
            {
                new Vector3(0.10f, 1.07f, 0.37f), // Rifle_Idle
                new Vector3(0.12f, 1.11f, 0.41f), // Rifle_Walk
                new Vector3(0.08f, 1.40f, 0.48f), // Rifle_Aim
                new Vector3(0.00f, 1.40f, 0.47f), // Pistol_Aim
            };

            for (int i = 0; i < validTargets.Length; i++)
            {
                Vector3 target = validTargets[i];
                Assert.That(
                    CoopRemotePlayerAvatar.IsLeftHandGripTargetAnatomicallyValid(target, shoulder, armLen),
                    Is.True, $"Valid 2H/aimed grip target[{i}]={target} should be accepted.");

                for (int vg = 0; vg < 2; vg++)
                {
                    Vector3 hint = CoopRemotePlayerAvatar.ComputeLeftElbowHintLocal(shoulder, target, vg == 1);
                    Assert.That(hint.x, Is.LessThan(shoulder.x - 0.08f),
                        $"Elbow hint[{i}, vg={vg}] must sit outward-left of shoulder.");
                    Assert.That(hint.y, Is.LessThan(shoulder.y - 0.09f),
                        $"Elbow hint[{i}, vg={vg}] must sit below shoulder.");
                    Assert.That(hint.z, Is.GreaterThan(shoulder.z),
                        $"Elbow hint[{i}, vg={vg}] must sit forward of shoulder plane (never behind hip).");
                }
            }
        }

        [UnityTest]
        public IEnumerator CoopAvatar_MeleeTwoHandAndUnaimedPistol_KeepLeftArmNaturalOnLeftSide()
        {
#if UNITY_EDITOR
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "CoopPoseTestGround";
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = new Vector3(4f, 1f, 4f);
            _cleanupObjects.Add(ground);

            GameObject survivorFbx = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorFbxPath);
            RuntimeAnimatorController coopAc = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(SurvivorCoopAcPath);
            Assert.That(survivorFbx, Is.Not.Null, $"Missing {SurvivorFbxPath}");
            Assert.That(coopAc, Is.Not.Null, $"Missing {SurvivorCoopAcPath}");

            var root = new GameObject("CoopPoseTest_RemoteAvatar");
            _cleanupObjects.Add(root);
            CoopRemotePlayerAvatar avatar = root.AddComponent<CoopRemotePlayerAvatar>();
            avatar.Initialize(134UL, "RummlerTest", survivorFbx, coopAc);

            Animator anim = avatar.CharacterAnimator;
            Assert.That(anim, Is.Not.Null);
            Assert.That(anim.isHuman, Is.True);
            Transform leftHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            Assert.That(leftHand, Is.Not.Null);

            // 1. All 2H melee weapons (Issue #134: Fire Axe, plus Bat & Sledgehammer)
            string[] twoHandMeleeIds = { "melee_fire_axe", "melee_baseball_bat", "melee_sledgehammer" };
            for (int i = 0; i < twoHandMeleeIds.Length; i++)
            {
                string meleeId = twoHandMeleeIds[i];
                avatar.ApplyReplicatedState(
                    Vector3.zero, 0f, hasMelee: true, hasFirearm: true,
                    PlayerLifeState.Alive, 0, 0, weaponIndex: 0,
                    WeaponAttachmentFlags.None, meleeId, "gun_pistol_9mm",
                    isAiming: false, actionEventSeq: 0, actionEventKind: 0, "RummlerTest");

                for (int f = 0; f < 6; f++)
                {
                    yield return null;
                }

                Vector3 leftHandLocal = root.transform.InverseTransformPoint(leftHand.position);
                Assert.That(avatar.LeftHandIkWeight, Is.EqualTo(0f).Within(0.001f),
                    $"Issue #134: {meleeId} must keep LeftHandIkWeight == 0.");
                Assert.That(leftHandLocal.x, Is.LessThan(-0.05f),
                    $"Issue #134: {meleeId} pulled LeftHand across torso (localPos={leftHandLocal}).");
            }

            // 2. Unaimed pistol (slot 1, isAiming == false)
            avatar.ApplyReplicatedState(
                Vector3.zero, 0f, hasMelee: true, hasFirearm: true,
                PlayerLifeState.Alive, 0, 0, weaponIndex: 1,
                WeaponAttachmentFlags.None, "melee_fire_axe", "gun_pistol_9mm",
                isAiming: false, actionEventSeq: 0, actionEventKind: 0, "RummlerTest");
            for (int f = 0; f < 6; f++)
            {
                yield return null;
            }

            Vector3 pistolIdleLeftLocal = root.transform.InverseTransformPoint(leftHand.position);
            Assert.That(avatar.LeftHandIkWeight, Is.EqualTo(0f).Within(0.001f),
                "Unaimed gun_pistol_9mm must keep LeftHandIkWeight == 0.");
            Assert.That(pistolIdleLeftLocal.x, Is.LessThan(-0.05f),
                $"Unaimed gun_pistol_9mm pulled LeftHand across torso (localPos={pistolIdleLeftLocal}).");

            // 3. Switch to 2H firearm (gun_carbine_556) and ensure arm remains forward (never behind torso).
            float deadline = Time.realtimeSinceStartup + 0.6f;
            while (Time.realtimeSinceStartup < deadline)
            {
                avatar.ApplyReplicatedState(
                    Vector3.zero, 0f, hasMelee: true, hasFirearm: true,
                    PlayerLifeState.Alive, 0, 0, weaponIndex: 1,
                    WeaponAttachmentFlags.VerticalGrip, "melee_fire_axe", "gun_carbine_556",
                    isAiming: false, actionEventSeq: 0, actionEventKind: 0, "RummlerTest");
                yield return null;
                if (anim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion_Rifle"))
                {
                    break;
                }
            }

            for (int f = 0; f < 4; f++)
            {
                yield return null;
            }

            Vector3 carbineLeftLocal = root.transform.InverseTransformPoint(leftHand.position);
            Assert.That(anim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion_Rifle"), Is.True);
            Assert.That(carbineLeftLocal.z, Is.GreaterThan(0.10f),
                $"gun_carbine_556 LeftHand must stay forward of torso (localPos={carbineLeftLocal}).");
            Assert.That(carbineLeftLocal.x, Is.LessThan(0.28f),
                $"gun_carbine_556 LeftHand drifted excessively right (localPos={carbineLeftLocal}).");

            // 4. Switching back from 2H rifle straight to melee_fire_axe immediately clears LeftHand IK.
            avatar.ApplyReplicatedState(
                Vector3.zero, 0f, hasMelee: true, hasFirearm: true,
                PlayerLifeState.Alive, 0, 0, weaponIndex: 0,
                WeaponAttachmentFlags.VerticalGrip, "melee_fire_axe", "gun_carbine_556",
                isAiming: false, actionEventSeq: 0, actionEventKind: 0, "RummlerTest");
            yield return null;
            yield return null;

            Assert.That(avatar.LeftHandIkWeight, Is.EqualTo(0f).Within(0.001f),
                "Switching from rifle back to melee_fire_axe must immediately drop LeftHandIkWeight to 0.");
#else
            Assert.Ignore("Editor-only AssetDatabase asset lookup.");
            yield break;
#endif
        }
    }
}
