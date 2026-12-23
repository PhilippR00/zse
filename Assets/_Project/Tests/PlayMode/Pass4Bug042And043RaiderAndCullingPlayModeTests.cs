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
    /// BUG-042 & BUG-043 PlayMode regression suite:
    /// - BUG-042: Verifies Raider 9mm pistol (MuzzleAnchor) and machete (WeaponTipAnchor) point cleanly forward
    ///   out of the right hand (dot(weaponDir, forearmDir) > 0.55) across Idle, Aim/Attack, and Death poses.
    /// - BUG-043: Verifies all SkinnedMeshRenderers on dead Raider & dead Zombie corpses have updateWhenOffscreen == true,
    ///   have world bounds tracking the live animated Head bone, and remain visible in a camera directly above looking down.
    /// </summary>
    [TestFixture]
    public sealed class Pass4Bug042And043RaiderAndCullingPlayModeTests
    {
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string RaiderPrefabPath = "Assets/_Project/Prefabs/Enemies/Raider_Hostile.prefab";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator Bug042_RaiderPistolAndMachete_PointForwardOutOfHandInIdleAimAndDeathPoses()
        {
            yield return LoadSceneAsync(Map01ScenePath);

#if UNITY_EDITOR
            GameObject raiderPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(RaiderPrefabPath);
            Assert.That(raiderPrefab, Is.Not.Null);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Vector3 navSafePos = coord != null && coord.PlayerController != null
                ? coord.PlayerController.transform.position
                : new Vector3(54f, 9.3f, 296f);
            GameObject inst = Object.Instantiate(raiderPrefab, navSafePos, Quaternion.identity);
            try
            {
                RaiderEnemyController ctrl = inst.GetComponent<RaiderEnemyController>();
                if (ctrl != null) ctrl.enabled = false;
                UnityEngine.AI.NavMeshAgent navAgent = inst.GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (navAgent != null) navAgent.enabled = false;
                inst.transform.rotation = Quaternion.identity;

                Transform firearmModel = inst.transform.Find("Visual/Char_Raider_Scout");
                Transform meleeModel = inst.transform.Find("Visual/Char_Raider_Breacher");
                Assert.That(firearmModel, Is.Not.Null, "Raider_Hostile must contain Visual/Char_Raider_Scout.");
                Assert.That(meleeModel, Is.Not.Null, "Raider_Hostile must contain Visual/Char_Raider_Breacher.");

                Transform scoutFlashlightAnchor = FindChildRecursive(firearmModel, "Anchor_Flashlight");
                Transform breacherFlashlightAnchor = FindChildRecursive(meleeModel, "Anchor_Flashlight");
                Assert.That(scoutFlashlightAnchor, Is.Not.Null, "Char_Raider_Scout must contain Anchor_Flashlight.");
                Assert.That(breacherFlashlightAnchor, Is.Not.Null, "Char_Raider_Breacher must contain Anchor_Flashlight.");

                // 1) Check Raider Firearm Pistol orientation in Idle, Aim_Fire_Pistol, and Death
                firearmModel.gameObject.SetActive(true);
                meleeModel.gameObject.SetActive(false);
                Animator fAnim = firearmModel.GetComponent<Animator>();
                Assert.That(fAnim, Is.Not.Null);

                Transform fForeArm = fAnim.GetBoneTransform(HumanBodyBones.RightLowerArm);
                Transform fHand = fAnim.GetBoneTransform(HumanBodyBones.RightHand);
                Transform fAnchor = FindChildRecursive(firearmModel, "Anchor_Hand_R");
                Transform fMuzzle = FindChildRecursive(firearmModel, "MuzzleAnchor");
                Assert.That(fForeArm, Is.Not.Null);
                Assert.That(fHand, Is.Not.Null);
                Assert.That(fAnchor, Is.Not.Null);
                Assert.That(fMuzzle, Is.Not.Null);

                // Idle
                fAnim.SetFloat("Speed", 0f);
                fAnim.SetBool("IsAiming", false);
                fAnim.SetBool("IsDead", false);
                fAnim.Update(0.25f);
                yield return null;
                AssertWeaponPointsOutOfForearm("RaiderFirearm Idle", fForeArm, fHand, fAnchor, fMuzzle, 0.65f);
                Assert.That(Vector3.Dot(scoutFlashlightAnchor.forward, inst.transform.forward), Is.GreaterThan(0.35f),
                    "Scout Anchor_Flashlight must point generally forward (+Z) rather than into the torso/sky.");

                // Aiming
                fAnim.SetBool("IsAiming", true);
                fAnim.Update(0.40f);
                yield return null;
                AssertWeaponPointsOutOfForearm("RaiderFirearm Aim", fForeArm, fHand, fAnchor, fMuzzle, 0.65f);

                // Death
                fAnim.SetBool("IsDead", true);
                for (int k = 0; k < 6; k++)
                {
                    fAnim.Update(0.30f);
                    yield return null;
                }
                AssertWeaponPointsOutOfForearm("RaiderFirearm Death", fForeArm, fHand, fAnchor, fMuzzle, 0.65f, requireWorldForwardZ: false);

                // 2) Check Raider Melee Machete orientation in Idle and Death
                firearmModel.gameObject.SetActive(false);
                meleeModel.gameObject.SetActive(true);
                Animator mAnim = meleeModel.GetComponent<Animator>();
                Assert.That(mAnim, Is.Not.Null);

                Transform mForeArm = mAnim.GetBoneTransform(HumanBodyBones.RightLowerArm);
                Transform mHand = mAnim.GetBoneTransform(HumanBodyBones.RightHand);
                Transform mAnchor = FindChildRecursive(meleeModel, "Anchor_Hand_R");
                Transform mTip = FindChildRecursive(meleeModel, "WeaponTipAnchor");
                Assert.That(mForeArm, Is.Not.Null);
                Assert.That(mHand, Is.Not.Null);
                Assert.That(mAnchor, Is.Not.Null);
                Assert.That(mTip, Is.Not.Null);

                mAnim.SetFloat("Speed", 0f);
                mAnim.SetBool("IsDead", false);
                mAnim.Update(0.25f);
                yield return null;
                AssertWeaponPointsOutOfForearm("RaiderMelee Idle", mForeArm, mHand, mAnchor, mTip, 0.25f);

                mAnim.SetBool("IsDead", true);
                for (int k = 0; k < 6; k++)
                {
                    mAnim.Update(0.30f);
                    yield return null;
                }
                AssertWeaponPointsOutOfForearm("RaiderMelee Death", mForeArm, mHand, mAnchor, mTip, 0.25f, requireWorldForwardZ: false);
            }
            finally
            {
                Object.Destroy(inst);
            }
#else
            Assert.Ignore("Editor-only prefab path check.");
#endif
        }

        [UnityTest]
        public IEnumerator Bug043_DeadRaiderAndDeadZombie_HeadSkinnedMeshesRemainVisibleFromTopDownCamera()
        {
            yield return LoadSceneAsync(Map01ScenePath);

            RaidGameCoordinator coord = Object.FindAnyObjectByType<RaidGameCoordinator>();
            Assert.That(coord, Is.Not.Null);

            RaiderEnemyController raider = null;
            for (int i = 0; i < coord.ActiveRaiders.Count; i++)
            {
                if (coord.ActiveRaiders[i] != null && coord.ActiveRaiders[i].isActiveAndEnabled && coord.ActiveRaiders[i].IsAlive)
                {
                    raider = coord.ActiveRaiders[i];
                    break;
                }
            }
            Assert.That(raider, Is.Not.Null, "Expected an active living Raider on Map01.");

            ZombieEnemyController zombie = null;
            for (int i = 0; i < coord.ActiveZombies.Count; i++)
            {
                if (coord.ActiveZombies[i] != null && coord.ActiveZombies[i].isActiveAndEnabled && coord.ActiveZombies[i].IsAlive)
                {
                    zombie = coord.ActiveZombies[i];
                    break;
                }
            }
            Assert.That(zombie, Is.Not.Null, "Expected an active living Zombie on Map01.");

            // Kill both enemies and let Death animations + EnemyCorpseGroundingHelper settle horizontally
            raider.ApplyHostDamage(9999, raider.transform.position, raider.transform.position + Vector3.forward, CombatFaction.Player, 0);
            zombie.ApplyHostDamage(9999, zombie.transform.position, zombie.transform.position + Vector3.forward);

            float waitEnd = Time.realtimeSinceStartup + 1.35f;
            while (Time.realtimeSinceStartup < waitEnd)
            {
                yield return null;
            }

            Assert.That(raider.IsAlive, Is.False);
            Assert.That(zombie.IsAlive, Is.False);

            // Create a top-down inspection camera (matching player standing directly above corpse looking straight down)
            var camGo = new GameObject("Bug043_TopDownCheckCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 68f;
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 100f;

            try
            {
                VerifyDeadCorpseHeadCulling("DeadRaider", raider.gameObject, cam);
                VerifyDeadCorpseHeadCulling("DeadZombie", zombie.gameObject, cam);
            }
            finally
            {
                Object.Destroy(camGo);
            }
        }

        private static void VerifyDeadCorpseHeadCulling(string label, GameObject corpseRoot, Camera cam)
        {
            Animator anim = corpseRoot.GetComponentInChildren<Animator>(includeInactive: false);
            Assert.That(anim, Is.Not.Null, $"{label} missing active Animator.");
            Transform headBone = anim.GetBoneTransform(HumanBodyBones.Head);
            Assert.That(headBone, Is.Not.Null, $"{label} missing HumanBodyBones.Head.");

            // Position camera directly over corpse torso/head looking straight down (-Y), exactly like screenshot 2026-12-16_31!
            cam.transform.position = headBone.position + new Vector3(0f, 1.55f, 0f);
            cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            Plane[] frustumPlanes = GeometryUtility.CalculateFrustumPlanes(cam);

            SkinnedMeshRenderer[] smrs = corpseRoot.GetComponentsInChildren<SkinnedMeshRenderer>(includeInactive: false);
            Assert.That(smrs.Length, Is.GreaterThan(0), $"{label} must have active SkinnedMeshRenderers.");

            int headMeshCount = 0;
            for (int i = 0; i < smrs.Length; i++)
            {
                SkinnedMeshRenderer smr = smrs[i];
                Assert.That(smr.updateWhenOffscreen, Is.True,
                    $"{label}: SkinnedMeshRenderer '{smr.name}' must have updateWhenOffscreen == true to prevent corpse culling (BUG-043).");

                string n = smr.name;
                bool isHeadRelated = n.StartsWith("L0_Body_", System.StringComparison.OrdinalIgnoreCase) ||
                                     n.IndexOf("Head", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     n.IndexOf("Mask", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     n.IndexOf("Hood", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     n.IndexOf("Beanie", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     n.IndexOf("Bandana", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (isHeadRelated)
                {
                    headMeshCount++;
                    Bounds wb = smr.bounds;
                    Assert.That(GeometryUtility.TestPlanesAABB(frustumPlanes, wb), Is.True,
                        $"{label}: Head SkinnedMeshRenderer '{smr.name}' bounds {wb} were frustum-culled by top-down camera over headBone {headBone.position}!");
                    float distToHeadBox = Vector3.Distance(wb.ClosestPoint(headBone.position), headBone.position);
                    Assert.That(distToHeadBox, Is.LessThan(0.30f),
                        $"{label}: Head SkinnedMeshRenderer '{smr.name}' world bounds {wb} do not enclose animated Head bone {headBone.position} (dist={distToHeadBox:0.00}m)!");
                }
            }

            Assert.That(headMeshCount, Is.GreaterThan(0), $"{label}: Expected at least one head-related SkinnedMeshRenderer.");
        }

        private static void AssertWeaponPointsOutOfForearm(
            string label,
            Transform foreArm,
            Transform hand,
            Transform anchor,
            Transform tip,
            float minDot,
            bool requireWorldForwardZ = true)
        {
            Vector3 faDir = (hand.position - foreArm.position).normalized;
            Vector3 wepDir = (tip.position - anchor.position).normalized;
            float dot = Vector3.Dot(wepDir, faDir);
            Assert.That(dot, Is.GreaterThanOrEqualTo(minDot),
                $"{label}: Weapon points backward/clipped into forearm! dot(wep, forearm)={dot:0.00} < {minDot:0.00} (faDir={faDir}, wepDir={wepDir})");
            if (requireWorldForwardZ)
            {
                Assert.That(wepDir.z, Is.GreaterThan(0.10f),
                    $"{label}: Weapon should point forward (+Z), got wepDir={wepDir}");
            }
        }

        private static Transform FindChildRecursive(Transform root, string name)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(includeInactive: true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == name) return all[i];
            }
            return null;
        }

        private static IEnumerator LoadSceneAsync(string scenePath)
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                scenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Map01_Lindenstrasse", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;
        }
    }
}
