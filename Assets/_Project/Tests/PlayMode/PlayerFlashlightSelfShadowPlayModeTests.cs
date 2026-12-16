using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// AP-2 / BUG-012 regression gate: ensures no local first-person renderer on PlayerRig
    /// (CapsuleMesh, ForwardVisor, PistolHeroMesh, CrowbarHeroMesh, MuzzleFlash) casts shadows
    /// into the PlayerFlashlight spotlight cone, while PlayerFlashlight retains soft world shadows.
    /// </summary>
    [TestFixture]
    public sealed class PlayerFlashlightSelfShadowPlayModeTests
    {
        private const string PlayerRigPrefabPath = "Assets/_Project/Prefabs/Player/PlayerRig.prefab";
        private const string Map01ScenePath = "Assets/_Project/Scenes/Map01_Lindenstrasse.unity";
        private const string Map02ScenePath = "Assets/_Project/Scenes/Map02_Altstadt.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator PlayerRigPrefabAndRaidScenes_HaveZeroLocalShadowCasters_AndValidSoftShadowFlashlight()
        {
#if UNITY_EDITOR
            GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerRigPrefabPath);
            Assert.That(prefab, Is.Not.Null, $"Missing PlayerRig prefab at {PlayerRigPrefabPath}.");
            AssertPlayerRigShadowCompliance(prefab, "PlayerRig.prefab");
#endif

            yield return VerifyScenePlayerRig(Map01ScenePath, "Map01_Lindenstrasse");
            yield return VerifyScenePlayerRig(Map02ScenePath, "Map02_Altstadt");
        }

        private static IEnumerator VerifyScenePlayerRig(string scenePath, string fallbackName)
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

            PlayerCombatBridge combat = Object.FindAnyObjectByType<PlayerCombatBridge>();
            Assert.That(combat, Is.Not.Null, $"{scenePath}: Missing PlayerCombatBridge on PlayerRig.");
            AssertPlayerRigShadowCompliance(combat.gameObject, scenePath);
        }

        private static void AssertPlayerRigShadowCompliance(GameObject playerRig, string label)
        {
            Renderer[] renderers = playerRig.GetComponentsInChildren<Renderer>(includeInactive: true);
            Assert.That(renderers.Length, Is.GreaterThanOrEqualTo(4),
                $"{label}: Expected at least 4 local PlayerRig renderers (CapsuleMesh, ForwardVisor, PistolHeroMesh, CrowbarHeroMesh).");

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off),
                    $"{label}: Local PlayerRig renderer '{r.name}' must have ShadowCastingMode.Off to prevent flashlight self-shadowing (BUG-012).");
                if (r.name == "CapsuleMesh" || r.name == "ForwardVisor")
                {
                    Assert.That(r.enabled, Is.False,
                        $"{label}: Legacy local body renderer '{r.name}' must be disabled so it never renders in first-person view.");
                }
            }

            Transform flashTf = playerRig.transform.Find("CameraTarget/PlayerFlashlight");
            Assert.That(flashTf, Is.Not.Null, $"{label}: Missing CameraTarget/PlayerFlashlight.");
            Assert.That(flashTf.localPosition.z, Is.GreaterThanOrEqualTo(0.30f),
                $"{label}: PlayerFlashlight should sit cleanly in front of CameraTarget (z >= 0.30m).");

            Light flashLight = flashTf.GetComponent<Light>();
            Assert.That(flashLight, Is.Not.Null, $"{label}: PlayerFlashlight missing Light component.");
            Assert.That(flashLight.type, Is.EqualTo(LightType.Spot), $"{label}: PlayerFlashlight must be LightType.Spot.");
            Assert.That(flashLight.shadows, Is.EqualTo(LightShadows.Soft), $"{label}: PlayerFlashlight must cast soft world shadows.");
            Assert.That(flashLight.shadowNearPlane, Is.LessThanOrEqualTo(0.18f), $"{label}: PlayerFlashlight nearPlane should be <= 0.18m.");
        }
    }
}
