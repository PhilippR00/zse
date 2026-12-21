using System.Collections;
using NUnit.Framework;
using Unity.Cinemachine;
using Unity.Cinemachine.TargetTracking;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Issues #51 &amp; #53 regression gate: verifies CM_ThirdPersonCamera stays locked onto
    /// PlayerRig/CameraTarget with zero offset and zero damping in both Raid scenes, and that
    /// First-Person weapons and FP_Viktor_Arms_Instance stay directly in front of Main Camera
    /// at spawn, facing South (Yaw 164), facing Northwest (Yaw 313), after moving 5 meters,
    /// and while Downed with Dutch roll.
    /// </summary>
    [TestFixture]
    public sealed class Pass12FpCameraAlignmentPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string Map01SceneName = "Map01_Lindenstrasse";
        private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";
        private const string Map02SceneName = "Map02_Altstadt";

        private const float MaxCameraOffsetMeters = 0.05f;
        private const float MaxCameraAngleDegrees = 1.5f;
        private const float MinViewmodelForwardMeters = 0.05f;
        private const float MaxViewmodelDistanceMeters = 1.3f;
        private const float RequiredWalkDistanceMeters = 5.0f;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ThirdPersonCapsuleController capsule = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            if (capsule != null)
            {
                capsule.ClearSimulatedInput();
            }

            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Map01Lindenstrasse_FirstPersonCameraAndViewmodels_StayAlignedAcrossOrientationsAndMovement()
        {
            yield return VerifyRaidSceneFirstPersonAlignment(Map01ScenePath, Map01SceneName);
        }

        [UnityTest]
        public IEnumerator Map02Altstadt_FirstPersonCameraAndViewmodels_StayAlignedAcrossOrientationsAndMovement()
        {
            yield return VerifyRaidSceneFirstPersonAlignment(Map02ScenePath, Map02SceneName);
        }

        private static IEnumerator VerifyRaidSceneFirstPersonAlignment(string scenePath, string fallbackSceneName)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            Assert.That(loadOp, Is.Not.Null, $"{scenePath}: Failed to start async scene load.");
            while (!loadOp.isDone)
            {
                yield return null;
            }
#else
            SceneManager.LoadScene(fallbackSceneName, LoadSceneMode.Single);
            yield return null;
#endif

            yield return null;
            yield return null;

            ThirdPersonCapsuleController capsule = Object.FindAnyObjectByType<ThirdPersonCapsuleController>();
            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            CinemachineCamera cmCam = Object.FindAnyObjectByType<CinemachineCamera>();
            CinemachineBrain cmBrain = Object.FindAnyObjectByType<CinemachineBrain>();
            Camera mainCam = Camera.main;

            Assert.That(capsule, Is.Not.Null, $"{scenePath}: Missing ThirdPersonCapsuleController.");
            Assert.That(combat, Is.Not.Null, $"{scenePath}: Missing PlayerCombatBridge.");
            Assert.That(cmCam, Is.Not.Null, $"{scenePath}: Missing CinemachineCamera.");
            Assert.That(cmBrain, Is.Not.Null, $"{scenePath}: Missing CinemachineBrain.");
            Assert.That(mainCam, Is.Not.Null, $"{scenePath}: Missing Main Camera.");

            Transform cameraTarget = capsule.transform.Find("CameraTarget");
            Assert.That(cameraTarget, Is.Not.Null, $"{scenePath}: Missing PlayerRig/CameraTarget.");
            Assert.That(cmCam.Target.TrackingTarget, Is.EqualTo(cameraTarget),
                $"{scenePath}: CinemachineCamera must track PlayerRig/CameraTarget.");

            CinemachineFollow cmFollow = cmCam.GetComponent<CinemachineFollow>();
            Assert.That(cmFollow, Is.Not.Null, $"{scenePath}: Missing CinemachineFollow on CM_ThirdPersonCamera.");
            Assert.That(cmFollow.FollowOffset, Is.EqualTo(Vector3.zero),
                $"{scenePath}: CinemachineFollow.FollowOffset must be (0,0,0) for First-Person view (Issues #51/#53).");
            Assert.That(cmFollow.TrackerSettings.BindingMode, Is.EqualTo(BindingMode.LockToTarget),
                $"{scenePath}: CinemachineFollow BindingMode must be LockToTarget to preserve Dutch roll.");
            Assert.That(cmFollow.TrackerSettings.PositionDamping, Is.EqualTo(Vector3.zero),
                $"{scenePath}: CinemachineFollow PositionDamping must be (0,0,0).");
            Assert.That(cmFollow.TrackerSettings.RotationDamping, Is.EqualTo(Vector3.zero),
                $"{scenePath}: CinemachineFollow RotationDamping must be (0,0,0).");
            Assert.That(cmFollow.TrackerSettings.QuaternionDamping, Is.EqualTo(0f),
                $"{scenePath}: CinemachineFollow QuaternionDamping must be 0.");

            CinemachineRotationComposer cmComposer = cmCam.GetComponent<CinemachineRotationComposer>();
            if (cmComposer != null)
            {
                Assert.That(cmComposer.Damping, Is.EqualTo(Vector2.zero),
                    $"{scenePath}: CinemachineRotationComposer Damping must be (0,0).");
                Assert.That(cmComposer.Composition.DeadZone.Enabled, Is.False,
                    $"{scenePath}: CinemachineRotationComposer DeadZone must be disabled.");
                Assert.That(cmComposer.Composition.HardLimits.Enabled, Is.False,
                    $"{scenePath}: CinemachineRotationComposer HardLimits must be disabled.");
            }

            Assert.That(cmCam.Lens.NearClipPlane, Is.GreaterThan(0f).And.LessThanOrEqualTo(0.08f),
                $"{scenePath}: CinemachineCamera NearClipPlane must be <= 0.08m so FP weapons never near-clip.");
            Assert.That(cmCam.Lens.FieldOfView, Is.EqualTo(68f).Within(1.0f),
                $"{scenePath}: CinemachineCamera FieldOfView should be 68 deg at spawn.");

            // Ensure firearm viewmodel is active if player carries one so rifle/pistol + FP_Viktor_Arms are checked.
            if (combat.CombatState != null && combat.CombatState.HasFirearm &&
                combat.CombatState.ActiveSlot != ActiveWeaponSlot.Firearm)
            {
                combat.RequestSwitchWeapon(ActiveWeaponSlot.Firearm);
                yield return null;
                yield return null;
            }

            // 1. Spawn alignment
            AssertCameraAndViewmodelAlignment($"{scenePath} [Spawn]", cameraTarget, mainCam, combat, expectFirearm: true);

            // 2. Facing South (Yaw 164 deg — Issue #51 repro), check instant snap on next frame!
            Vector3 basePos = capsule.transform.position;
            capsule.TeleportTo(basePos, Quaternion.Euler(0f, 164f, 0f));
            yield return null;
            AssertCameraAndViewmodelAlignment($"{scenePath} [South Yaw 164 snap]", cameraTarget, mainCam, combat, expectFirearm: true);
            yield return null;
            AssertCameraAndViewmodelAlignment($"{scenePath} [South Yaw 164 settled]", cameraTarget, mainCam, combat, expectFirearm: true);

            // 3. Facing Northwest (Yaw 313 deg — Issue #53 repro)
            capsule.TeleportTo(basePos, Quaternion.Euler(0f, 313f, 0f));
            yield return null;
            AssertCameraAndViewmodelAlignment($"{scenePath} [Northwest Yaw 313 snap]", cameraTarget, mainCam, combat, expectFirearm: true);

            // 4. Live mouse look delta (no teleport) verifies zero rotational damping lag
            capsule.ApplyLookDelta(new Vector2(200f, -40f));
            yield return null;
            AssertCameraAndViewmodelAlignment($"{scenePath} [Post ApplyLookDelta]", cameraTarget, mainCam, combat, expectFirearm: true);

            // 5. Walk/sprint 5 meters via simulated input (no teleport) verifies zero positional lag
            Vector3 moveStart = capsule.transform.position;
            Vector2[] candidateDirs = { Vector2.up, Vector2.down, Vector2.right, Vector2.left };
            float movedMeters = 0f;
            for (int d = 0; d < candidateDirs.Length && movedMeters < RequiredWalkDistanceMeters; d++)
            {
                capsule.SetSimulatedInput(candidateDirs[d], sprint: true);
                float dirElapsed = 0f;
                int dirFrames = 0;
                while (dirElapsed < 2.5f && dirFrames < 400)
                {
                    yield return null;
                    dirElapsed += Mathf.Max(Time.deltaTime, 0.001f);
                    dirFrames++;
                    movedMeters = Vector3.Distance(
                        new Vector3(moveStart.x, 0f, moveStart.z),
                        new Vector3(capsule.transform.position.x, 0f, capsule.transform.position.z));
                    if (movedMeters >= RequiredWalkDistanceMeters)
                    {
                        break;
                    }
                }
            }

            capsule.ClearSimulatedInput();
            yield return null;
            Assert.That(movedMeters, Is.GreaterThanOrEqualTo(RequiredWalkDistanceMeters),
                $"{scenePath}: Failed to move player at least {RequiredWalkDistanceMeters:F1}m to verify live camera tracking.");
            AssertCameraAndViewmodelAlignment($"{scenePath} [After Moving {movedMeters:F2}m]", cameraTarget, mainCam, combat, expectFirearm: true);

            // 6. Downed state Dutch roll (24 deg) must be preserved by BindingMode.LockToTarget
            // Pause RaidGameCoordinator for this 1-frame pose check so its Alive-state Update() does not lerp CameraTarget back up.
            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            bool coordWasEnabled = coord != null && coord.enabled;
            if (coord != null) coord.enabled = false;
            try
            {
                capsule.ApplyLifeStateCameraPose(PlayerLifeState.Downed, 0f, immediate: true);
                yield return null;
                float downedDist = Vector3.Distance(mainCam.transform.position, cameraTarget.position);
                float downedUpAngle = Vector3.Angle(mainCam.transform.up, cameraTarget.up);
                Vector3 levelUp = Vector3.ProjectOnPlane(Vector3.up, mainCam.transform.forward);
                float actualRollAbs = levelUp.sqrMagnitude > 0.0001f
                    ? Mathf.Abs(Vector3.SignedAngle(levelUp.normalized, mainCam.transform.up, mainCam.transform.forward))
                    : 0f;
                Assert.That(downedDist, Is.LessThanOrEqualTo(MaxCameraOffsetMeters),
                    $"{scenePath} [Downed]: Main Camera drifted {downedDist:F3}m from CameraTarget.");
                Assert.That(downedUpAngle, Is.LessThanOrEqualTo(MaxCameraAngleDegrees),
                    $"{scenePath} [Downed]: Main Camera up diverged {downedUpAngle:F2} deg from CameraTarget.up (Dutch roll lost).");
                Assert.That(actualRollAbs, Is.EqualTo(24f).Within(2.5f),
                    $"{scenePath} [Downed]: Expected ~24 deg Dutch roll on Main Camera, got {actualRollAbs:F2} deg.");
            }
            finally
            {
                capsule.ApplyLifeStateCameraPose(PlayerLifeState.Alive, 0f, immediate: true);
                if (coord != null) coord.enabled = coordWasEnabled;
            }
            yield return null;
        }

        private static void AssertCameraAndViewmodelAlignment(
            string label,
            Transform cameraTarget,
            Camera mainCam,
            PlayerCombatBridge combat,
            bool expectFirearm)
        {
            float camDist = Vector3.Distance(mainCam.transform.position, cameraTarget.position);
            Assert.That(camDist, Is.LessThanOrEqualTo(MaxCameraOffsetMeters),
                $"{label}: Main Camera position drifted {camDist:F4}m from CameraTarget.");

            float fwdAngle = Vector3.Angle(mainCam.transform.forward, cameraTarget.forward);
            Assert.That(fwdAngle, Is.LessThanOrEqualTo(MaxCameraAngleDegrees),
                $"{label}: Main Camera forward diverged {fwdAngle:F2} deg from CameraTarget.forward.");

            float upAngle = Vector3.Angle(mainCam.transform.up, cameraTarget.up);
            Assert.That(upAngle, Is.LessThanOrEqualTo(MaxCameraAngleDegrees),
                $"{label}: Main Camera up diverged {upAngle:F2} deg from CameraTarget.up.");

            Transform weaponPivot = combat.ActiveWeaponPivot;
            Assert.That(weaponPivot, Is.Not.Null, $"{label}: ActiveWeaponPivot is null.");
            AssertPointInFrontOfCamera($"{label}: ActiveWeaponPivot", mainCam, weaponPivot.position, MinViewmodelForwardMeters, MaxViewmodelDistanceMeters);

            GameObject activeWeapon = combat.CombatState != null && combat.CombatState.ActiveSlot == ActiveWeaponSlot.Firearm
                ? combat.ActiveFirearmViewModel
                : combat.ActiveMeleeViewModel;
            if (expectFirearm && combat.CombatState != null && combat.CombatState.HasFirearm)
            {
                activeWeapon = combat.ActiveFirearmViewModel;
                Assert.That(activeWeapon, Is.Not.Null, $"{label}: ActiveFirearmViewModel is null.");
            }

            if (activeWeapon != null && activeWeapon.activeInHierarchy)
            {
                AssertPointInFrontOfCamera($"{label}: {activeWeapon.name}", mainCam, activeWeapon.transform.position, MinViewmodelForwardMeters, MaxViewmodelDistanceMeters);
                Renderer[] weaponRenderers = activeWeapon.GetComponentsInChildren<Renderer>(includeInactive: false);
                for (int i = 0; i < weaponRenderers.Length; i++)
                {
                    Renderer r = weaponRenderers[i];
                    if (r != null && r.enabled)
                    {
                        AssertPointInFrontOfCamera($"{label}: WeaponRenderer '{r.name}'", mainCam, r.bounds.center, MinViewmodelForwardMeters, MaxViewmodelDistanceMeters);
                    }
                }
            }

            FpWeaponArmsController armsController = combat.FpArmsController;
            GameObject armsInstance = armsController != null ? armsController.ArmsInstance : null;
            if (armsInstance != null && armsInstance.activeInHierarchy)
            {
                // Root of FP_Viktor_Arms_Instance shifts dynamically behind the weapon grip (stanceBack ~0.25-0.32m),
                // so check proximity around the camera plus active grip hands/renderers in front.
                float armsRootDist = Vector3.Distance(mainCam.transform.position, armsInstance.transform.position);
                Vector3 armsRootLocal = mainCam.transform.InverseTransformPoint(armsInstance.transform.position);
                Assert.That(armsRootDist, Is.LessThan(MaxViewmodelDistanceMeters),
                    $"{label}: FP_Viktor_Arms_Instance drifted {armsRootDist:F3}m from Main Camera.");
                Assert.That(armsRootLocal.z, Is.InRange(-0.35f, MaxViewmodelDistanceMeters),
                    $"{label}: FP_Viktor_Arms_Instance root localPos.z={armsRootLocal.z:F3}m is out of expected range.");

                if (armsController.HasValidRig)
                {
                    AssertPointInFrontOfCamera($"{label}: FP RightHand", mainCam, armsController.RightHandWorldPosition, MinViewmodelForwardMeters, MaxViewmodelDistanceMeters);
                    if (armsController.HasLeftGripAnchor)
                    {
                        AssertPointInFrontOfCamera($"{label}: FP LeftHand", mainCam, armsController.LeftHandWorldPosition, MinViewmodelForwardMeters, MaxViewmodelDistanceMeters);
                    }
                    else
                    {
                        AssertPointInFrontOfCamera($"{label}: FP LeftHand (relaxed)", mainCam, armsController.LeftHandWorldPosition, -0.25f, MaxViewmodelDistanceMeters);
                    }
                }

                Renderer[] armRenderers = armsInstance.GetComponentsInChildren<Renderer>(includeInactive: false);
                for (int i = 0; i < armRenderers.Length; i++)
                {
                    Renderer r = armRenderers[i];
                    if (r != null && r.enabled)
                    {
                        AssertPointInFrontOfCamera($"{label}: ArmsRenderer '{r.name}'", mainCam, r.bounds.center, -0.15f, MaxViewmodelDistanceMeters);
                    }
                }
            }
        }

        private static void AssertPointInFrontOfCamera(
            string label,
            Camera mainCam,
            Vector3 worldPoint,
            float minZ,
            float maxDist)
        {
            float dist = Vector3.Distance(mainCam.transform.position, worldPoint);
            Vector3 localPos = mainCam.transform.InverseTransformPoint(worldPoint);
            Assert.That(localPos.z, Is.InRange(minZ, maxDist),
                $"{label}: localPos.z={localPos.z:F3}m must be in [{minZ:F2}, {maxDist:F2}]m relative to Main Camera (full localPos={localPos}).");
            Assert.That(dist, Is.LessThan(maxDist),
                $"{label}: distance={dist:F3}m from Main Camera must be < {maxDist:F2}m.");
        }
    }
}
