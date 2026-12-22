using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// Regression tests for Issue #90: procedural footstep audio bank must provide subtle,
    /// low-pass-filtered, varied, non-repeating boot footsteps without harsh hiss or clipping.
    /// </summary>
    [TestFixture]
    public sealed class FootstepAudioPlayModeTests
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
            yield return null;
        }

        private ZseProceduralAudio CreateAudioHost(bool withMainCamera = false)
        {
            if (withMainCamera && Camera.main == null)
            {
                var camGo = new GameObject("Test_FootstepListenerCam");
                camGo.tag = "MainCamera";
                camGo.transform.position = Vector3.zero;
                camGo.AddComponent<Camera>();
                _tempObjects.Add(camGo);
            }

            var go = new GameObject("Test_FootstepAudio");
            _tempObjects.Add(go);
            return go.AddComponent<ZseProceduralAudio>();
        }

        [UnityTest]
        public IEnumerator FootstepBank_HasSixDistinctFilteredGentleClips()
        {
            ZseProceduralAudio audio = CreateAudioHost();
            yield return null;

            int count = audio.FootstepClipCount;
            Assert.That(count, Is.GreaterThanOrEqualTo(4), "Footstep variation bank must contain at least 4 clips.");
            Assert.That(count, Is.EqualTo(6), "Footstep variation bank should synthesize 6 distinct variations.");

            var clipSamples = new List<float[]>(count);
            for (int i = 0; i < count; i++)
            {
                AudioClip clip = audio.GetFootstepClip(i);
                Assert.That(clip, Is.Not.Null, $"Footstep clip {i} must not be null.");
                Assert.That(clip.samples, Is.GreaterThan(0), $"Footstep clip {i} must contain audio samples.");
                Assert.That(clip.length, Is.InRange(0.085f, 0.130f), $"Footstep clip {i} duration should stay compact.");

                float[] data = new float[clip.samples * clip.channels];
                Assert.That(clip.GetData(data, 0), Is.True, $"Failed to read samples from {clip.name}.");

                float peak = 0f;
                double sumAbs = 0.0;
                double sumDiff = 0.0;
                for (int s = 0; s < data.Length; s++)
                {
                    float v = data[s];
                    Assert.That(float.IsNaN(v) || float.IsInfinity(v), Is.False, $"Non-finite sample in {clip.name} at {s}.");
                    float abs = Mathf.Abs(v);
                    if (abs > peak)
                    {
                        peak = abs;
                    }

                    sumAbs += abs;
                    if (s > 0)
                    {
                        sumDiff += Mathf.Abs(v - data[s - 1]);
                    }
                }

                float meanAbs = (float)(sumAbs / data.Length);
                float meanDiff = (float)(sumDiff / (data.Length - 1));
                Assert.That(meanAbs, Is.GreaterThan(0.01f), $"{clip.name} must remain audible (non-silent).");
                Assert.That(peak, Is.LessThanOrEqualTo(0.55f), $"{clip.name} peak must remain gentle and unclipped.");
                Assert.That(Mathf.Abs(data[0]), Is.LessThan(0.01f), $"{clip.name} must have a soft click-free start.");
                Assert.That(Mathf.Abs(data[data.Length - 1]), Is.LessThan(0.01f), $"{clip.name} must have a soft click-free tail.");

                // Raw white noise at 22050 Hz scores ~1.33; the old unfiltered clip scored ~0.84.
                // A 2-pole low-pass filtered boot step should stay well below 0.45.
                float hfRatio = meanDiff / meanAbs;
                Assert.That(
                    hfRatio,
                    Is.LessThan(0.45f),
                    $"{clip.name} high-frequency diff ratio {hfRatio:F3} is too harsh/hissy (expected < 0.45).");

                clipSamples.Add(data);
            }

            // Confirm every pair of variations is genuinely distinct (not bit-identical).
            for (int i = 0; i < clipSamples.Count; i++)
            {
                for (int j = i + 1; j < clipSamples.Count; j++)
                {
                    float[] a = clipSamples[i];
                    float[] b = clipSamples[j];
                    bool differs = a.Length != b.Length;
                    if (!differs)
                    {
                        float maxDelta = 0f;
                        for (int s = 0; s < a.Length; s++)
                        {
                            float delta = Mathf.Abs(a[s] - b[s]);
                            if (delta > maxDelta)
                            {
                                maxDelta = delta;
                            }
                        }

                        differs = maxDelta > 0.02f;
                    }

                    Assert.That(differs, Is.True, $"Footstep variations {i} and {j} must not be identical.");
                }
            }
        }

        [UnityTest]
        public IEnumerator PlayWorldFootstep_RotatesWithoutBackToBackRepeatsAndStaysSubtle()
        {
            ZseProceduralAudio audio = CreateAudioHost(withMainCamera: true);
            yield return null;

            string previousClip = string.Empty;
            Vector3 listenerOrigin = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            Vector3 nearPos = listenerOrigin + new Vector3(1.5f, 0f, 0f);
            for (int step = 0; step < 12; step++)
            {
                bool sprinting = (step % 2) == 1;
                Assert.DoesNotThrow(() => audio.PlayWorldFootstep(nearPos, sprinting));
                Assert.That(audio.LastPlayedClipName, Does.StartWith("ZSE_Footstep_"));
                if (!string.IsNullOrEmpty(previousClip))
                {
                    Assert.That(
                        audio.LastPlayedClipName,
                        Is.Not.EqualTo(previousClip),
                        $"World footstep repeated {previousClip} back-to-back on step {step}.");
                }

                float maxExpectedVol = sprinting ? 0.17f : 0.10f;
                Assert.That(audio.LastPlayedVolume, Is.GreaterThan(0f));
                Assert.That(audio.LastPlayedVolume, Is.LessThanOrEqualTo(maxExpectedVol));
                previousClip = audio.LastPlayedClipName;
            }

            // Beyond max attenuation distance, no new footstep clip should be triggered.
            string clipBeforeFar = audio.LastPlayedClipName;
            float volBeforeFar = audio.LastPlayedVolume;
            Assert.DoesNotThrow(() => audio.PlayWorldFootstep(listenerOrigin + new Vector3(40f, 0f, 0f), isSprinting: false));
            Assert.That(audio.LastPlayedClipName, Is.EqualTo(clipBeforeFar));
            Assert.That(audio.LastPlayedVolume, Is.EqualTo(volBeforeFar));
        }
    }
}
