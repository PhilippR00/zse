using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    [TestFixture]
    public sealed class HubMusicPlayModeTests
    {
        private const string HubSceneName = "Hub_Bunker";
        private const string RaidSceneName = "Map01_Lindenstrasse";

        private string _tempSaveRoot;

        [SetUp]
        public void SetUp()
        {
            ZseGameApp.DestroySingletonForTests();
            _tempSaveRoot = Path.Combine(Path.GetTempPath(), "zse_hub_music_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveRoot);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();
            AudioListener.volume = 1f;
            AudioSettingsApplier.Apply(GameSettingsState.CreateDefault(), isApplicationFocused: true);

            if (!string.IsNullOrWhiteSpace(_tempSaveRoot) && Directory.Exists(_tempSaveRoot))
            {
                try
                {
                    Directory.Delete(_tempSaveRoot, recursive: true);
                }
                catch
                {
                    // Best-effort temp cleanup.
                }
            }
        }

        [UnityTest]
        public IEnumerator HubBunker_StartsHubMusic_WithLoadedSoundtrackClip_AndSingleAudioListener()
        {
            yield return LoadSceneAndConfigureIsolatedApp(HubSceneName);

            ZseGameApp app = ZseGameApp.Instance;
            Assert.That(app, Is.Not.Null, "ZseGameApp.Instance must exist in Hub_Bunker.");

            HubMusicController ctrl = app.HubMusicController;
            Assert.That(ctrl, Is.Not.Null, "HubMusicController must be attached to ZseGameApp.");

            yield return WaitUntil(() => ctrl.CurrentSourceVolume > 0f, 2.5f);

            Assert.That(ctrl.SoundtrackClip, Is.Not.Null, "Hub soundtrack AudioClip must load from Resources.");
            Assert.That(ctrl.MusicAudioSource, Is.Not.Null, "Dedicated MusicAudioSource must exist.");
            Assert.That(ctrl.MusicAudioSource.loop, Is.False, "MusicAudioSource must not use native looping.");
            Assert.That(ctrl.MusicAudioSource.spatialBlend, Is.EqualTo(0f).Within(0.0001f), "MusicAudioSource must be 2D.");
            Assert.That(ctrl.IsHubMusicDesired, Is.True, "Hub music must be desired inside Hub_Bunker.");
            Assert.That(
                ctrl.CurrentPhase == HubMusicPlaybackPhase.FadingIn || ctrl.CurrentPhase == HubMusicPlaybackPhase.Playing,
                Is.True,
                $"Expected FadingIn or Playing in Hub_Bunker, got {ctrl.CurrentPhase}.");
            Assert.That(ctrl.CurrentSourceVolume, Is.GreaterThan(0f), "Hub music volume must fade above zero.");

            AudioListener[] listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude);
            int enabledListenerCount = 0;
            for (int i = 0; i < listeners.Length; i++)
            {
                if (listeners[i] != null && listeners[i].enabled)
                {
                    enabledListenerCount++;
                }
            }

            Assert.That(enabledListenerCount, Is.EqualTo(1), "Hub_Bunker must have exactly one enabled AudioListener.");
        }

        [UnityTest]
        public IEnumerator LiveAudioSettings_UpdatesHubMusicVolumeImmediately_WithoutMasterDoubleScaling()
        {
            yield return LoadSceneAndConfigureIsolatedApp(HubSceneName);

            ZseGameApp app = ZseGameApp.Instance;
            HubMusicController ctrl = app.HubMusicController;
            Assert.That(ctrl, Is.Not.Null);

            yield return WaitUntil(() => ctrl.CurrentFadeEnvelope01 > 0.1f, 2.5f);
            Assert.That(ctrl.CurrentFadeEnvelope01, Is.GreaterThan(0.1f), "Fade envelope must advance above 0.1.");

            float baseVolume = ctrl.Config.BaseHubMusicVolume;
            AudioMixer masterMixer = app.MasterMixer ?? AudioSettingsApplier.LoadMasterMixer();
            Assert.That(masterMixer, Is.Not.Null, "Master AudioMixer must be available in Hub_Bunker.");
            Assert.That(ctrl.MusicAudioSource.outputAudioMixerGroup, Is.Not.Null,
                "HubMusicController.MusicAudioSource must route to the Music AudioMixerGroup.");
            Assert.That(ctrl.MusicAudioSource.outputAudioMixerGroup.name, Is.EqualTo(AudioMixerRoutingRules.MusicGroupName));

            app.SetAudioSettings(1.0f, 1.0f, 1.0f);
            float expectedBase = baseVolume * ctrl.CurrentFadeEnvelope01;
            Assert.That(ctrl.CurrentSourceVolume, Is.EqualTo(expectedBase).Within(0.01f));
            Assert.That(ctrl.MusicAudioSource.volume, Is.EqualTo(expectedBase).Within(0.01f));
            Assert.That(masterMixer.GetFloat(AudioMixerRoutingRules.MusicVolumeParam, out float dbFull), Is.True);
            Assert.That(dbFull, Is.EqualTo(0f).Within(0.15f));

            app.SetAudioSettings(1.0f, 1.0f, 0.25f);
            expectedBase = baseVolume * ctrl.CurrentFadeEnvelope01;
            Assert.That(ctrl.CurrentSourceVolume, Is.EqualTo(expectedBase).Within(0.01f),
                "Routed HubMusic source volume must carry pure Base * FadeEnvelope (no MusicVolume double-scaling).");
            Assert.That(ctrl.MusicAudioSource.volume, Is.EqualTo(expectedBase).Within(0.01f),
                "Routed HubMusic AudioSource.volume must carry pure Base * FadeEnvelope (no MusicVolume double-scaling).");
            Assert.That(masterMixer.GetFloat(AudioMixerRoutingRules.MusicVolumeParam, out float dbQuarter), Is.True);
            Assert.That(dbQuarter, Is.EqualTo(AudioMixerRoutingRules.LinearGainToDecibels(0.25f)).Within(0.15f));

            app.SetAudioSettings(1.0f, 1.0f, 0.0f);
            expectedBase = baseVolume * ctrl.CurrentFadeEnvelope01;
            Assert.That(ctrl.CurrentSourceVolume, Is.EqualTo(expectedBase).Within(0.01f),
                "Routed HubMusic source volume must remain unscaled while MusicVolumeDb mutes the Music bus.");
            Assert.That(ctrl.MusicAudioSource.volume, Is.EqualTo(expectedBase).Within(0.01f));
            Assert.That(masterMixer.GetFloat(AudioMixerRoutingRules.MusicVolumeParam, out float dbZero), Is.True);
            Assert.That(dbZero, Is.EqualTo(AudioMixerRoutingRules.MinDecibels).Within(0.15f));

            GameSettingsState mutedSettings = app.GameSettings.Clone();
            mutedSettings.Audio.MusicVolume = 1.0f;
            mutedSettings.Audio.Muted = true;
            app.ApplyAndSaveGameSettings(mutedSettings);
            expectedBase = baseVolume * ctrl.CurrentFadeEnvelope01;
            Assert.That(AudioListener.volume, Is.EqualTo(0f).Within(0.001f));
            Assert.That(ctrl.CurrentSourceVolume, Is.EqualTo(expectedBase).Within(0.01f));
            Assert.That(ctrl.MusicAudioSource.volume, Is.EqualTo(expectedBase).Within(0.01f));
            Assert.That(masterMixer.GetFloat(AudioMixerRoutingRules.MusicVolumeParam, out float dbMuted), Is.True);
            Assert.That(dbMuted, Is.EqualTo(AudioMixerRoutingRules.MinDecibels).Within(0.15f));

            app.SetAudioSettings(0.5f, 1.0f, 1.0f);
            float expectedNoDoubleScale = baseVolume * ctrl.CurrentFadeEnvelope01;
            Assert.That(AudioListener.volume, Is.EqualTo(0.5f).Within(0.01f), "Master volume must apply via AudioListener.volume.");
            Assert.That(ctrl.CurrentSourceVolume, Is.EqualTo(expectedNoDoubleScale).Within(0.01f),
                "Hub music source volume must not double-scale with MasterVolume.");
            Assert.That(ctrl.MusicAudioSource.volume, Is.EqualTo(expectedNoDoubleScale).Within(0.01f),
                "AudioSource.volume must not double-scale with MasterVolume.");
            Assert.That(masterMixer.GetFloat(AudioMixerRoutingRules.MusicVolumeParam, out float dbMasterHalf), Is.True);
            Assert.That(dbMasterHalf, Is.EqualTo(0f).Within(0.15f));
        }

        [UnityTest]
        public IEnumerator SceneTransition_HubToRaid_FadesOutAndStops_AndReturnToHubRestartsMusic()
        {
            yield return LoadSceneAndConfigureIsolatedApp(HubSceneName);

            ZseGameApp app = ZseGameApp.Instance;
            HubMusicController ctrl = app.HubMusicController;
            Assert.That(ctrl, Is.Not.Null);

            yield return WaitUntil(() => ctrl.CurrentSourceVolume > 0f && ctrl.IsHubMusicDesired, 2.5f);
            Assert.That(ctrl.IsHubMusicDesired, Is.True);
            Assert.That(ctrl.CurrentSourceVolume, Is.GreaterThan(0f));

            // Map01_Lindenstrasse is enabled in EditorBuildSettings (Greybox_Bootstrap is not).
            yield return LoadScene(RaidSceneName);

            yield return WaitUntil(() => ctrl.CurrentPhase == HubMusicPlaybackPhase.Stopped, 3.5f);
            Assert.That(ctrl.IsHubMusicDesired, Is.False, "Hub music must not be desired inside a Raid scene.");
            Assert.That(ctrl.CurrentPhase, Is.EqualTo(HubMusicPlaybackPhase.Stopped), "Hub music must stop after fade-out in Raid.");
            Assert.That(ctrl.CurrentSourceVolume, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(ctrl.MusicAudioSource.volume, Is.EqualTo(0f).Within(0.0001f));

            yield return LoadScene(HubSceneName);
            yield return WaitUntil(() => ctrl.CurrentSourceVolume > 0f, 2.5f);

            Assert.That(ctrl.IsHubMusicDesired, Is.True, "Hub music must re-enable upon returning to Hub_Bunker.");
            Assert.That(
                ctrl.CurrentPhase == HubMusicPlaybackPhase.FadingIn || ctrl.CurrentPhase == HubMusicPlaybackPhase.Playing,
                Is.True,
                $"Expected FadingIn or Playing after returning to Hub_Bunker, got {ctrl.CurrentPhase}.");
            Assert.That(ctrl.CurrentSourceVolume, Is.GreaterThan(0f));
        }

        private IEnumerator LoadSceneAndConfigureIsolatedApp(string sceneName)
        {
            yield return LoadScene(sceneName);

            ZseGameApp app = ZseGameApp.Instance;
            Assert.That(app, Is.Not.Null, $"Expected ZseGameApp.Instance after loading '{sceneName}'.");
            app.ConfigureIsolatedSaveStore(_tempSaveRoot, reloadCatalog: true);
            app.SetAudioSettings(1.0f, 1.0f, 1.0f);
            yield return null;
        }

        private static IEnumerator LoadScene(string sceneName)
        {
            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            Assert.That(op, Is.Not.Null, $"Failed to start loading scene '{sceneName}'.");
            while (!op.isDone)
            {
                yield return null;
            }

            yield return null;
        }

        private static IEnumerator WaitUntil(Func<bool> predicate, float timeoutSeconds)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (predicate())
                {
                    yield break;
                }

                yield return null;
            }
        }
    }
}
