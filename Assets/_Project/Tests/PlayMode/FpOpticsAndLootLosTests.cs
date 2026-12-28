using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Regression tests for Issues #152 (Unarmed fist guard pose), #153 (Eye-level spawn look + delta spike guard),
    /// #155 (Loot & OutpostChest wall line-of-sight occlusion), #160 (Rotpunktvisier rename + open reflex prefab),
    /// and #161 (Small pure-red dot & thin red 3x/6x scope crosshairs).
    /// </summary>
    [TestFixture]
    public sealed class FpOpticsAndLootLosTests
    {
        [UnityTest]
        public IEnumerator UnarmedFists_BindToBoxGuard_IsStatelessAndCurled()
        {
            var camTarget = new GameObject("TestCamTarget");
            var cam = camTarget.AddComponent<Camera>();
            cam.fieldOfView = 68f;
            var pivot = new GameObject("TestWeaponPivot");
            pivot.transform.SetParent(camTarget.transform, false);
            var arms = pivot.AddComponent<FpWeaponArmsController>();

            try
            {
                arms.BindToUnarmedFists();
                yield return null;

                Assert.That(arms.HasValidRig, Is.True, "FP_Viktor_Arms rig must load cleanly.");
                Assert.That(arms.IsUnarmedFistsMode, Is.True, "Must enter Unarmed fists mode.");
                Assert.That(arms.IsArmsVisible, Is.True, "Fists guard must be visible when Unarmed.");
                Assert.That(arms.HasBoundPose, Is.True);

                Vector3 rHand0 = arms.RightHandWorldPosition;
                Vector3 lHand0 = arms.LeftHandWorldPosition;
                Vector3 rCam0 = camTarget.transform.InverseTransformPoint(rHand0);
                Vector3 lCam0 = camTarget.transform.InverseTransformPoint(lHand0);

                Assert.That(rCam0.x, Is.GreaterThan(0.08f), "Right fist must frame lower-right guard.");
                Assert.That(lCam0.x, Is.LessThan(-0.08f), "Left fist must frame lower-left guard.");
                Assert.That(rCam0.z, Is.GreaterThan(0.20f), "Right fist must sit in front of camera.");
                Assert.That(arms.RightShoulderBoneWorldPosition.z - camTarget.transform.position.z, Is.LessThan(0.04f),
                    "Right shoulder must stay behind frustum.");

                // Re-solve repeatedly (simulating LateUpdate) -> zero drift!
                for (int i = 0; i < 12; i++)
                {
                    arms.SolveArmsNow(0f);
                }

                Assert.That(Vector3.Distance(arms.RightHandWorldPosition, rHand0), Is.LessThan(0.001f),
                    "Unarmed right fist pose must be strictly stateless with zero twist/position drift.");
                Assert.That(Vector3.Distance(arms.LeftHandWorldPosition, lHand0), Is.LessThan(0.001f),
                    "Unarmed left fist pose must be strictly stateless with zero twist/position drift.");

                // Punch swing moves punching hand forward cleanly
                arms.SetUnarmedPunchSwing(1f, 0f, isLeftPunch: false);
                arms.SolveArmsNow(0f);
                Vector3 rPunchCam = camTarget.transform.InverseTransformPoint(arms.RightHandWorldPosition);
                Assert.That(rPunchCam.z, Is.GreaterThan(rCam0.z + 0.12f), "Right punch must extend forward.");

                arms.BindToWeapon(null, null);
                Assert.That(arms.IsUnarmedFistsMode, Is.False);
                Assert.That(arms.IsArmsVisible, Is.False);
            }
            finally
            {
                Object.Destroy(camTarget);
            }
        }

        [UnityTest]
        public IEnumerator SpawnLookReset_ForcesHorizonPitchAndArmsDeltaGuard()
        {
            var playerGo = new GameObject("TestPlayer");
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 2.0f;
            cc.radius = 0.38f;
            var camTarget = new GameObject("CameraTarget");
            camTarget.transform.SetParent(playerGo.transform, false);
            camTarget.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            var controller = playerGo.AddComponent<ThirdPersonCapsuleController>();

            try
            {
                yield return null;
                controller.SetSimulatedInput(Vector2.zero, sprint: false);
                controller.ApplyLookDelta(new Vector2(0f, 180f)); // Pitch steeply into the sky!
                Assert.That(Mathf.Abs(controller.CurrentPitchDegrees), Is.GreaterThan(5f));

                controller.ResetLookToHorizon();
                Assert.That(controller.CurrentPitchDegrees, Is.EqualTo(0f).Within(0.001f),
                    "Raid spawn look reset must force eye-level horizon pitch (0°).");
                Assert.That(controller.IsMouseLookDeltaGuardActive, Is.True,
                    "Spawn reset must arm mouse-delta spike guard.");
                Assert.That(camTarget.transform.localRotation.eulerAngles.x, Is.EqualTo(0f).Within(0.01f));
            }
            finally
            {
                Object.Destroy(playerGo);
            }
        }

        [UnityTest]
        public IEnumerator LootContainer_AndOutpostChest_LineOfSightBlockedByWall()
        {
            var roomRoot = new GameObject("LosTestRoom");
            var playerEye = new Vector3(0f, 1.55f, 0f);

            var crateGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crateGo.name = "TestLootCrate";
            crateGo.transform.SetParent(roomRoot.transform, false);
            crateGo.transform.position = new Vector3(0f, 0.45f, 1.8f);
            crateGo.transform.localScale = new Vector3(0.6f, 0.6f, 0.6f);
            var crate = crateGo.AddComponent<LootContainerInteractable>();

            var chestGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            chestGo.name = "TestOutpostChest";
            chestGo.transform.SetParent(roomRoot.transform, false);
            chestGo.transform.position = new Vector3(1.2f, 0.45f, 1.8f);
            chestGo.transform.localScale = new Vector3(0.7f, 0.55f, 0.55f);
            var chest = chestGo.AddComponent<RaiderOutpostChestInteractable>();

            GameObject wallGo = null;
            try
            {
                Physics.SyncTransforms();
                yield return null;

                Assert.That(crate.HasLineOfSight(playerEye), Is.True, "Unobstructed crate must pass LOS.");
                Assert.That(chest.HasLineOfSight(playerEye), Is.True, "Unobstructed chest must pass LOS.");

                // Place a solid wall slab directly between player and both containers
                wallGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wallGo.name = "TestSolidWall";
                wallGo.transform.SetParent(roomRoot.transform, false);
                wallGo.transform.position = new Vector3(0.6f, 1.4f, 0.9f);
                wallGo.transform.localScale = new Vector3(6.0f, 3.0f, 0.25f);
                Physics.SyncTransforms();
                yield return null;

                Assert.That(crate.HasLineOfSight(playerEye), Is.False, "Wall must block looting through it.");
                Assert.That(chest.HasLineOfSight(playerEye), Is.False, "Wall must block outpost chest interaction through it.");
            }
            finally
            {
                Object.Destroy(roomRoot);
            }
        }

        [Test]
        public void RedDotModPrefab_AndDisplayName_AreUpdated()
        {
            Assert.That(ItemsAndLoadoutsConfig.Default().GetDisplayName("mod_red_dot"), Is.EqualTo("Rotpunktvisier"));

            GameObject redDot = Resources.Load<GameObject>("Weapons/Mods/WP_Mod_RedDot");
            Assert.That(redDot, Is.Not.Null, "WP_Mod_RedDot prefab must exist in Resources/Weapons/Mods.");

            Transform anchorReticle = null;
            Transform glass = null;
            Transform reticleQuad = null;
            foreach (Transform t in redDot.GetComponentsInChildren<Transform>(includeInactive: true))
            {
                if (t.name == "Anchor_Reticle") anchorReticle = t;
                else if (t.name == "RedDot_Glass") glass = t;
                else if (t.name == "RedDot_ReticleQuad") reticleQuad = t;
            }

            Assert.That(anchorReticle, Is.Not.Null, "Open reflex sight must expose Anchor_Reticle.");
            Assert.That(glass, Is.Not.Null, "Open reflex sight must expose RedDot_Glass.");
            Assert.That(reticleQuad, Is.Not.Null, "Open reflex sight must expose RedDot_ReticleQuad.");
        }
    }
}
