using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Regression tests for Issue #137: the continuous procedural white-noise wind ambience loop
    /// ("ZSE_AutumnWind") must not exist or play during gameplay, while gameplay SFX and audio
    /// settings tracking remain intact.
    /// </summary>
    [TestFixture]
    public sealed class ProceduralAmbientAudioTests
    {
        private readonly List<GameObject> _tempObjects = new List<GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (int i = _tempObjects.Count - 1; i >= 0; i--)
            {
                if (_tempObjects[i] != null)
                {
                    Object.Destroy(_tempObjects[i]);
                }
            }

            _tempObjects.Clear();
            AudioListener.volume = 1f;
            yield return null;
        }

        [UnityTest]
        public IEnumerator ProceduralAudio_HasNoLoopingAmbientNoiseSource_AndPreservesSfxAndSettings()
        {
            var go = new GameObject("Test_ProceduralAmbientAudio");
            _tempObjects.Add(go);
            ZseProceduralAudio audio = go.AddComponent<ZseProceduralAudio>();
            yield return null;

            AudioSource[] sources = audio.GetComponentsInChildren<AudioSource>(true);
            Assert.That(sources.Length, Is.EqualTo(6), "ZseProceduralAudio should allocate only the 6 one-shot SFX pool sources (no ambience loop source).");
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource src = sources[i];
                Assert.That(src, Is.Not.Null);
                Assert.That(src.loop, Is.False, $"AudioSource[{i}] must not loop.");
                Assert.That(src.playOnAwake, Is.False, $"AudioSource[{i}] must not play on awake.");
                Assert.That(src.isPlaying, Is.False, $"AudioSource[{i}] must not continuously play on enable.");
                Assert.That(src.clip, Is.Null, $"AudioSource[{i}] must not hold a persistent looping clip.");
            }

            AudioClip[] loadedClips = Resources.FindObjectsOfTypeAll<AudioClip>();
            for (int i = 0; i < loadedClips.Length; i++)
            {
                if (loadedClips[i] != null)
                {
                    Assert.That(loadedClips[i].name, Is.Not.EqualTo("ZSE_AutumnWind"), "Legacy continuous wind noise clip must not be synthesized.");
                }
            }

            GameSettingsState settings = GameSettingsState.CreateDefault();
            settings.Audio.MasterVolume = 0.90f;
            settings.Audio.EffectsVolume = 0.80f;
            settings.Audio.AmbientVolume = 0.35f;
            settings.Audio.UiVolume = 0.55f;
            Assert.DoesNotThrow(() => audio.ApplyAudioSettings(settings));
            Assert.That(audio.CurrentMasterGain, Is.EqualTo(0.90f).Within(0.001f));
            Assert.That(audio.CurrentEffectsGain, Is.EqualTo(0.80f).Within(0.001f));
            Assert.That(audio.CurrentAmbientGain, Is.EqualTo(0.35f).Within(0.001f));
            Assert.That(audio.CurrentUiGain, Is.EqualTo(0.55f).Within(0.001f));

            Assert.DoesNotThrow(() => audio.PlayFlashlightClick());
            Assert.That(audio.LastPlayedClipName, Is.EqualTo("ZSE_FlashlightClick"));
            Assert.That(audio.LastPlayedVolume, Is.GreaterThan(0f));

            Assert.DoesNotThrow(() => audio.PlayFireModeClick());
            Assert.That(audio.LastPlayedClipName, Is.EqualTo("ZSE_FireModeClick"));

            Assert.DoesNotThrow(() => audio.PlayLootPickup());
            Assert.That(audio.LastPlayedClipName, Is.EqualTo("ZSE_LootLatch"));

            Assert.DoesNotThrow(() => audio.PlayReloadClick());
            Assert.That(audio.LastPlayedClipName, Is.EqualTo("ZSE_ReloadSlide"));

            Assert.DoesNotThrow(() => audio.PlayEmptyClick());
            Assert.That(audio.LastPlayedClipName, Is.EqualTo("ZSE_DryFireClick"));

            Assert.DoesNotThrow(() => audio.PlayExtractionAlarmPulse());
            Assert.That(audio.LastPlayedClipName, Is.EqualTo("ZSE_ExfilSiren"));

            for (int i = 0; i < sources.Length; i++)
            {
                Assert.That(sources[i].loop, Is.False, $"AudioSource[{i}] must remain non-looping after SFX playback.");
            }
        }

        [UnityTest]
        public IEnumerator Map01_Lindenstrasse_HasNoLoopingNoiseAudioSourceDuringRaid()
        {
            ZseGameApp.DestroySingletonForTests();
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Map01_Lindenstrasse", LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone)
            {
                yield return null;
            }

            yield return null;
            yield return null;

            ZseProceduralAudio audio = Object.FindAnyObjectByType<ZseProceduralAudio>();
            Assert.That(audio, Is.Not.Null, "Map01_Lindenstrasse must provide ZseProceduralAudio for gameplay SFX.");

            AudioSource[] allSources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include);
            for (int i = 0; i < allSources.Length; i++)
            {
                AudioSource src = allSources[i];
                if (src == null)
                {
                    continue;
                }

                Assert.That(src.loop, Is.False, $"Unexpected looping AudioSource '{src.gameObject.name}' in Map01_Lindenstrasse.");
                Assert.That(src.isPlaying, Is.False, $"Unexpected continuously playing AudioSource '{src.gameObject.name}' on idle raid load.");
                if (src.clip != null)
                {
                    Assert.That(src.clip.name, Is.Not.EqualTo("ZSE_AutumnWind"), $"AudioSource '{src.gameObject.name}' must not reference ZSE_AutumnWind.");
                }
            }

            AudioClip[] loadedClips = Resources.FindObjectsOfTypeAll<AudioClip>();
            for (int i = 0; i < loadedClips.Length; i++)
            {
                if (loadedClips[i] != null)
                {
                    Assert.That(loadedClips[i].name, Is.Not.EqualTo("ZSE_AutumnWind"), "Legacy continuous wind noise clip must not exist in Map01_Lindenstrasse.");
                }
            }
        }
    }
}
