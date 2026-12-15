using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class Sprint2VisualAndAtmospherePlayModeTests
    {
        private const string BootstrapScenePath = "Assets/_Project/Scenes/Greybox_Bootstrap.unity";

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
        }

        [UnityTest]
        public IEnumerator VerticalSlice_ArtPalette_UrpPostFx_Flashlight_AndDayNight_AreVerified()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                BootstrapScenePath,
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone) yield return null;
#else
            SceneManager.LoadScene("Greybox_Bootstrap", LoadSceneMode.Single);
            yield return null;
#endif
            yield return null;
            yield return null;

            // 1. URP HDR + Camera Post-Processing + Global Volume Overrides
            UniversalRenderPipelineAsset urp = UniversalRenderPipeline.asset;
            Assert.That(urp, Is.Not.Null);
            Assert.That(urp.supportsHDR, Is.True, "URP HDR must be enabled for ACES & Bloom.");

            Camera cam = Camera.main;
            Assert.That(cam, Is.Not.Null);
            Assert.That(cam.TryGetComponent(out UniversalAdditionalCameraData camData), Is.True);
            Assert.That(camData.renderPostProcessing, Is.True, "Main Camera must render URP post-processing.");

            Volume vol = Object.FindAnyObjectByType<Volume>();
            Assert.That(vol, Is.Not.Null);
            Assert.That(vol.sharedProfile, Is.Not.Null);
            Assert.That(vol.sharedProfile.TryGet(out Tonemapping tm) && tm.active, Is.True, "ACES Tonemapping override missing.");
            Assert.That(vol.sharedProfile.TryGet(out Bloom bloom) && bloom.active, Is.True, "Bloom override missing.");
            Assert.That(vol.sharedProfile.TryGet(out Vignette vig) && vig.active, Is.True, "Vignette override missing.");
            Assert.That(vol.sharedProfile.TryGet(out SplitToning split) && split.active, Is.True, "SplitToning override missing.");

            // 2. Skybox & Zero Default-Material Check (craft-game-floors Axis 1 gate)
            Assert.That(RenderSettings.skybox, Is.Not.Null, "Custom late-autumn skybox must be assigned.");
            Assert.That(RenderSettings.skybox.name, Does.Contain("LateAutumn"), "Unexpected skybox material.");

            MeshRenderer[] renderers = Object.FindObjectsByType<MeshRenderer>();
            Assert.That(renderers.Length, Is.GreaterThan(30), "Expected rich Blender architectural & prop scene.");
            foreach (MeshRenderer mr in renderers)
            {
                if (!mr.enabled) continue;
                Material[] shared = mr.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    Assert.That(shared[i].name, Does.Not.Contain("Default-Material"), $"Default-Material detected on {mr.name}");
                }
            }

            // 3. Hub Diorama visible in Hub, hidden in Raid
            RaidGameCoordinator coordinator = Object.FindAnyObjectByType<RaidGameCoordinator>();
            SuburbAtmosphereController atmo = Object.FindAnyObjectByType<SuburbAtmosphereController>();
            ZseProceduralAudio audio = Object.FindAnyObjectByType<ZseProceduralAudio>();
            Assert.That(coordinator, Is.Not.Null);
            Assert.That(atmo, Is.Not.Null);
            Assert.That(audio, Is.Not.Null);
            Assert.That(atmo.PlayerFlashlight, Is.Not.Null);

            GameObject hubDiorama = GameObject.Find("HubDioramaRoot");
            Assert.That(hubDiorama, Is.Not.Null, "Hub 3D Survivor Diorama should be active in Hub phase.");
            Assert.That(hubDiorama.activeInHierarchy, Is.True);

            // Start Raid -> Hub Diorama hides, Day mode flashlight off by default -> toggle ON -> toggle Night
            Assert.That(coordinator.RequestStartRaid(coordinator.Session.Config.CreateDefaultLoadoutSelection()), Is.True);
            yield return null;

            Assert.That(hubDiorama.activeInHierarchy, Is.False, "Hub diorama must hide during active Raid.");
            Assert.That(coordinator.Atmosphere.TimeOfDay, Is.EqualTo(RaidTimeOfDayPreset.LateAutumnDay));
            Assert.That(coordinator.Atmosphere.IsFlashlightOn, Is.False);

            Assert.That(coordinator.RequestToggleFlashlight(), Is.True);
            yield return null;
            Assert.That(atmo.PlayerFlashlight.enabled, Is.True, "Tactical flashlight SpotLight must turn on.");

            // Switch to Quarantine Night
            RaidTimeOfDayPreset night = coordinator.RequestToggleTimeOfDay();
            yield return null;
            Assert.That(night, Is.EqualTo(RaidTimeOfDayPreset.QuarantineNight));
            Assert.That(RenderSettings.fogDensity, Is.GreaterThan(0.018f), "Night mode should deepen atmospheric fog.");

            // Restore Day cleanly
            coordinator.RequestToggleTimeOfDay();
            yield return null;
        }
    }
}
