using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using ZSE.Core.Simulation;
using ZSE.Game.Runtime;

namespace ZSE.Tests.PlayMode
{
    /// <summary>
    /// PlayMode verification suite for ZSE PR 1:
    /// - Single-source-of-truth AudioMixer routing across all runtime audio controllers
    ///   (preserving Issue #137's 6 direct child AudioSources on ZseProceduralAudio).
    /// - Zero Master or sub-channel double-scaling across Effects, Ambient, Music, and UI,
    ///   plus unrouted software-gain fallback verification.
    /// - Raid ambient stinger grace delay, non-looping playback, day/night pools, and indoor LPF/attenuation.
    /// - Survival foley (low-HP heartbeat, sprint exhaustion breath, item-use Start/Mid/Complete/Cancel,
    ///   and PR-2-ready weapon/breath-hold hooks).
    /// - UI audio feedback bus routing and throttled Options UI-volume slider preview click.
    /// </summary>
    [TestFixture]
    public sealed class AudioMixerAndSurvivalFoleyPlayModeTests
    {
        private const string HubSceneName = "Hub_Bunker";
        private const float BaseSfxSourceVolume = 0.72f;
        private const float DbTolerance = 0.15f;

        private readonly List<GameObject> _tempObjects = new List<GameObject>();
        private readonly List<GameObject> _suppressedPreExistingAudio = new List<GameObject>();
        private string _tempDir;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            for (int i = _tempObjects.Count - 1; i >= 0; i--)
            {
                if (_tempObjects[i] != null)
                {
                    UnityEngine.Object.Destroy(_tempObjects[i]);
                }
            }

            _tempObjects.Clear();
            for (int i = _suppressedPreExistingAudio.Count - 1; i >= 0; i--)
            {
                if (_suppressedPreExistingAudio[i] != null)
                {
                    _suppressedPreExistingAudio[i].SetActive(true);
                }
            }

            _suppressedPreExistingAudio.Clear();
            ZseGameApp.DestroySingletonForTests();
            yield return PlayModeSceneTestHelper.ShutdownNetworkManagers();

            AudioListener.volume = 1f;
            AudioSettingsApplier.Apply(GameSettingsState.CreateDefault(), isApplicationFocused: true);

            if (!string.IsNullOrWhiteSpace(_tempDir) && Directory.Exists(_tempDir))
            {
                try
                {
                    Directory.Delete(_tempDir, recursive: true);
                }
                catch
                {
                    // Best-effort temp cleanup.
                }
            }

            _tempDir = null;
            yield return null;
        }

        private ZseProceduralAudio CreateTestAudioRig(out GameObject listenerGo)
        {
            ZseProceduralAudio[] preExisting = UnityEngine.Object.FindObjectsByType<ZseProceduralAudio>(FindObjectsInactive.Exclude);
            for (int i = 0; i < preExisting.Length; i++)
            {
                ZseProceduralAudio existing = preExisting[i];
                if (existing != null &&
                    existing.gameObject != null &&
                    existing.gameObject.activeInHierarchy &&
                    !_tempObjects.Contains(existing.gameObject))
                {
                    existing.gameObject.SetActive(false);
                    _suppressedPreExistingAudio.Add(existing.gameObject);
                }
            }

            listenerGo = new GameObject("Test_MixerAudioListenerOverride");
            listenerGo.transform.position = new Vector3(0f, 1.5f, 0f);
            _tempObjects.Add(listenerGo);

            var audioGo = new GameObject("Test_MixerZseProceduralAudio");
            _tempObjects.Add(audioGo);
            ZseProceduralAudio audio = audioGo.AddComponent<ZseProceduralAudio>();
            audio.SpatialAudioPool.SetListenerOverride(listenerGo.transform);
            audio.AmbientAndFoleyController.SetListenerOverrideForTests(listenerGo.transform);
            return audio;
        }

        private GameObject CreateSolidBox(string name, Vector3 position, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            BoxCollider col = go.AddComponent<BoxCollider>();
            col.size = size;
            _tempObjects.Add(go);
            return go;
        }

        private string EnsureTempDir()
        {
            if (string.IsNullOrWhiteSpace(_tempDir))
            {
                _tempDir = Path.Combine(Path.GetTempPath(), "zse_audio_mixer_test_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(_tempDir);
            }

            return _tempDir;
        }

        private IEnumerator LoadHubWithIsolatedStores()
        {
            AsyncOperation op = SceneManager.LoadSceneAsync(HubSceneName, LoadSceneMode.Single);
            Assert.That(op, Is.Not.Null, $"Failed to load '{HubSceneName}'.");
            while (!op.isDone)
            {
                yield return null;
            }

            yield return null;

            ZseGameApp app = ZseGameApp.Instance;
            Assert.That(app, Is.Not.Null, $"Expected ZseGameApp.Instance in '{HubSceneName}'.");

            string root = EnsureTempDir();
            app.ConfigureIsolatedSaveStore(Path.Combine(root, "Profiles"), reloadCatalog: true);
            app.ConfigureIsolatedSettingsStore(Path.Combine(root, "Settings"), reloadSettings: true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AllRuntimeAudioControllers_RouteToExpectedMixerGroups_AndPreserveIssue137SixSources()
        {
            AudioMixer masterMixer = AudioSettingsApplier.LoadMasterMixer();
            Assert.That(masterMixer, Is.Not.Null, "ZSE_MasterMixer must load via AudioSettingsApplier.LoadMasterMixer().");

            ZseProceduralAudio audio = CreateTestAudioRig(out _);
            var hubMusicGo = new GameObject("Test_HubMusicController_Routing");
            _tempObjects.Add(hubMusicGo);
            HubMusicController hubMusic = hubMusicGo.AddComponent<HubMusicController>();
            yield return null;

            // Issue #137 compatibility: exactly 6 direct child AudioSources on ZseProceduralAudio.
            AudioSource[] directSources = audio.GetComponentsInChildren<AudioSource>(true);
            Assert.That(directSources.Length, Is.EqualTo(6),
                "ZseProceduralAudio must preserve exactly 6 direct child AudioSources (Issue #137).");

            for (int i = 0; i < 6; i++)
            {
                AudioSource sfx = audio.GetSfxPoolSource(i);
                Assert.That(sfx, Is.Not.Null, $"Direct SFX pool source {i} missing.");
                Assert.That(sfx.outputAudioMixerGroup, Is.Not.Null, $"Direct SFX pool source {i} must route to a mixer group.");
                Assert.That(sfx.outputAudioMixerGroup.name, Is.EqualTo(AudioMixerRoutingRules.EffectsGroupName));
            }

            ZseSpatialAudioPool pool = audio.SpatialAudioPool;
            Assert.That(pool, Is.Not.Null);
            Assert.That(pool.PoolSize, Is.EqualTo(16));
            for (int i = 0; i < pool.PoolSize; i++)
            {
                AudioSource voice = pool.GetVoiceSource(i);
                Assert.That(voice, Is.Not.Null, $"Spatial voice {i} missing.");
                Assert.That(voice.outputAudioMixerGroup, Is.Not.Null, $"Spatial voice {i} must route to a mixer group.");
                Assert.That(voice.outputAudioMixerGroup.name, Is.EqualTo(AudioMixerRoutingRules.EffectsGroupName));
            }

            ZseAmbientAndFoleyController ambient = audio.AmbientAndFoleyController;
            Assert.That(ambient, Is.Not.Null);
            Assert.That(ambient.transform.parent, Is.Not.EqualTo(audio.transform),
                "ZseAmbientAndFoleyController must live on a managed sibling GameObject.");

            AssertRoutedNonLoopingSource(ambient.AmbienceAudioSource, AudioMixerRoutingRules.AmbientGroupName, "AmbienceAudioSource");
            Assert.That(ambient.AmbienceLowPassFilter, Is.Not.Null, "AmbienceLowPassFilter must exist on AmbienceAudioSource.");
            AssertRoutedNonLoopingSource(ambient.SurvivalFoleyAudioSource, AudioMixerRoutingRules.EffectsGroupName, "SurvivalFoleyAudioSource");
            AssertRoutedNonLoopingSource(ambient.ItemUseFoleyAudioSource, AudioMixerRoutingRules.EffectsGroupName, "ItemUseFoleyAudioSource");
            AssertRoutedNonLoopingSource(ambient.WeaponFoleyAudioSource, AudioMixerRoutingRules.EffectsGroupName, "WeaponFoleyAudioSource");
            AssertRoutedNonLoopingSource(ambient.UiAudioSource, AudioMixerRoutingRules.UiGroupName, "UiAudioSource");

            hubMusic.RefreshMixerRouting(masterMixer);
            Assert.That(hubMusic.MusicAudioSource, Is.Not.Null, "HubMusicController.MusicAudioSource missing.");
            Assert.That(hubMusic.MusicAudioSource.outputAudioMixerGroup, Is.Not.Null,
                "HubMusicController must route to Music mixer group.");
            Assert.That(hubMusic.MusicAudioSource.outputAudioMixerGroup.name, Is.EqualTo(AudioMixerRoutingRules.MusicGroupName));

            GameObject ambientGo = ambient.gameObject;
            UnityEngine.Object.Destroy(audio.gameObject);
            yield return null;
            Assert.That(ambientGo == null, Is.True,
                "ZseAmbientAndFoleyController sibling must be destroyed alongside ZseProceduralAudio.");
        }

        [UnityTest]
        public IEnumerator LiveAudioSettings_UpdatesAllFourMixerDbParameters_WithZeroMasterOrSubchannelDoubleScaling()
        {
            yield return LoadHubWithIsolatedStores();

            ZseGameApp app = ZseGameApp.Instance;
            AudioMixer mixer = app.MasterMixer ?? AudioSettingsApplier.LoadMasterMixer();
            Assert.That(mixer, Is.Not.Null, "Master AudioMixer must be available.");

            HubMusicController hubMusic = app.HubMusicController;
            Assert.That(hubMusic, Is.Not.Null, "HubMusicController must exist in Hub_Bunker.");
            yield return WaitUntil(() => hubMusic.CurrentFadeEnvelope01 > 0.1f, 2.5f);
            Assert.That(hubMusic.CurrentFadeEnvelope01, Is.GreaterThan(0.1f));

            ZseProceduralAudio audio = CreateTestAudioRig(out GameObject listenerGo);
            yield return null;

            ZseSpatialAudioPool pool = audio.SpatialAudioPool;
            ZseAmbientAndFoleyController ambient = audio.AmbientAndFoleyController;
            ambient.SetIndoorOverrideForTests(false);
            ambient.RefreshMixerRouting(mixer);
            audio.RefreshMixerRouting(mixer);
            hubMusic.RefreshMixerRouting(mixer);

            // Capture baseline UI volume at full gain (1.0) so we can verify zero double-scaling and fallback scaling.
            GameSettingsState fullSettings = GameSettingsState.CreateDefault();
            app.ApplyAndSaveGameSettings(fullSettings);
            audio.ApplyAudioSettings(fullSettings);
            Assert.That(ambient.PlayUiClick(), Is.True);
            float uiBaseVolume = ambient.UiAudioSource.volume;
            Assert.That(uiBaseVolume, Is.GreaterThan(0f), "UI AudioSource base volume must be > 0.");

            // Apply distinct non-1.0 gains across Master + all 4 sub-channels.
            GameSettingsState scaled = GameSettingsState.CreateDefault();
            scaled.Audio.MasterVolume = 0.5f;
            scaled.Audio.EffectsVolume = 0.4f;
            scaled.Audio.AmbientVolume = 0.3f;
            scaled.Audio.MusicVolume = 0.25f;
            scaled.Audio.UiVolume = 0.6f;
            scaled.Audio.Muted = false;

            AudioApplyOutcome outcome = AudioSettingsApplier.Apply(scaled, isApplicationFocused: true, mixerOverride: mixer);
            app.ApplyAndSaveGameSettings(scaled);
            audio.ApplyAudioSettings(scaled);

            Assert.That(outcome.MixerApplied, Is.True);
            Assert.That(AudioListener.volume, Is.EqualTo(0.5f).Within(0.001f));

            AssertMixerDb(mixer, AudioMixerRoutingRules.EffectsVolumeParam, 0.4f);
            AssertMixerDb(mixer, AudioMixerRoutingRules.AmbientVolumeParam, 0.3f);
            AssertMixerDb(mixer, AudioMixerRoutingRules.MusicVolumeParam, 0.25f);
            AssertMixerDb(mixer, AudioMixerRoutingRules.UiVolumeParam, 0.6f);

            // 1. Direct SFX pool sources keep pure base volume.
            for (int i = 0; i < 6; i++)
            {
                Assert.That(audio.GetSfxPoolSource(i).volume, Is.EqualTo(BaseSfxSourceVolume).Within(0.005f),
                    $"Direct SFX source {i} must not double-scale with Master or Effects gain.");
            }

            // 2. Active 3D spatial voice keeps pure Base * Occlusion volume (0.36f outdoor clear LOS).
            bool vocalPlayed = audio.PlayWorldZombieVocal(
                entityId: 801,
                archetype: EnemyArchetype.Walker,
                kind: ZombieVocalKind.Idle,
                worldPos: listenerGo.transform.position + (Vector3.forward * 4f),
                isNight: false);
            Assert.That(vocalPlayed, Is.True);
            Assert.That(pool.GetVoiceSource(0).volume, Is.EqualTo(0.36f).Within(0.005f),
                "Routed spatial voice must keep pure Base * Occlusion volume (no Effects/Master double-scaling).");

            // 3. Hub music source keeps pure Base * FadeEnvelope volume.
            float expectedMusicSourceVol = hubMusic.Config.BaseHubMusicVolume * hubMusic.CurrentFadeEnvelope01;
            Assert.That(hubMusic.MusicAudioSource.volume, Is.EqualTo(expectedMusicSourceVol).Within(0.01f),
                "Routed HubMusic AudioSource must not double-scale with Music or Master gain.");

            // 4. Ambience stinger keeps pure outdoor base volume (0.34f).
            ambient.AmbientDirector.Reset();
            ambient.StepDirectorsForTests(
                deltaSeconds: 8.5f,
                inRaid: true,
                isNight: false,
                isAlive: true,
                hpRatio01: 1f,
                moveStaminaRatio01: 1f,
                isSprinting: false,
                isUsingItem: false,
                usingItemId: null,
                useDurationSeconds: 0f,
                useProgress01: 0f);
            Assert.That(ambient.AmbientStingerPlayCount, Is.EqualTo(1));
            Assert.That(ambient.AmbienceAudioSource.volume,
                Is.EqualTo(AmbientSoundscapeConfig.DefaultBaseVolume).Within(0.005f),
                "Routed AmbienceAudioSource must not double-scale with Ambient or Master gain.");

            // 5. Survival foley heartbeat at hp=0.25 (severity 0.5 -> Lerp(0.34, 0.70, 0.5) = 0.52f).
            // Tick 1 fires both initial heartbeat and low-HP heavy breath; tick 2 (dt=0.80s > 0.75s pulse interval,
            // < 1.65s breath interval) isolates a pure heartbeat pulse on SurvivalFoleyAudioSource.
            ambient.SurvivalDirector.Reset();
            ambient.StepDirectorsForTests(
                deltaSeconds: 0.1f,
                inRaid: true,
                isNight: false,
                isAlive: true,
                hpRatio01: 0.25f,
                moveStaminaRatio01: 1f,
                isSprinting: false,
                isUsingItem: false,
                usingItemId: null,
                useDurationSeconds: 0f,
                useProgress01: 0f);
            int hbAfterFirst = ambient.HeartbeatPlayCount;
            int breathAfterFirst = ambient.HeavyBreathPlayCount;
            Assert.That(hbAfterFirst, Is.GreaterThanOrEqualTo(1));

            ambient.StepDirectorsForTests(
                deltaSeconds: 0.80f,
                inRaid: true,
                isNight: false,
                isAlive: true,
                hpRatio01: 0.25f,
                moveStaminaRatio01: 1f,
                isSprinting: false,
                isUsingItem: false,
                usingItemId: null,
                useDurationSeconds: 0f,
                useProgress01: 0f);
            Assert.That(ambient.HeartbeatPlayCount, Is.EqualTo(hbAfterFirst + 1));
            Assert.That(ambient.HeavyBreathPlayCount, Is.EqualTo(breathAfterFirst));
            Assert.That(ambient.SurvivalFoleyAudioSource.volume, Is.EqualTo(0.52f).Within(0.005f),
                "Routed SurvivalFoleyAudioSource must not double-scale with Effects or Master gain.");

            // 6. UI source keeps pure base volume (identical to uiBaseVolume at full gain).
            Assert.That(ambient.PlayUiClick(), Is.True);
            Assert.That(ambient.UiAudioSource.volume, Is.EqualTo(uiBaseVolume).Within(0.005f),
                "Routed UiAudioSource must not double-scale with UI or Master gain.");

            // Muted = true -> Master = 0 and all 4 mixer parameters = -80 dB.
            GameSettingsState muted = scaled.Clone();
            muted.Audio.Muted = true;
            AudioSettingsApplier.Apply(muted, isApplicationFocused: true, mixerOverride: mixer);
            audio.ApplyAudioSettings(muted);

            Assert.That(AudioListener.volume, Is.EqualTo(0f).Within(0.001f));
            AssertMixerDb(mixer, AudioMixerRoutingRules.EffectsVolumeParam, 0f);
            AssertMixerDb(mixer, AudioMixerRoutingRules.AmbientVolumeParam, 0f);
            AssertMixerDb(mixer, AudioMixerRoutingRules.MusicVolumeParam, 0f);
            AssertMixerDb(mixer, AudioMixerRoutingRules.UiVolumeParam, 0f);

            // Fallback WITHOUT mixer -> software gain scaling must re-engage cleanly.
            AudioSettingsApplier.Apply(scaled, isApplicationFocused: true, mixerOverride: mixer);
            audio.ApplyAudioSettings(scaled);
            ambient.SetMixerOverrideForTests(null);

            Assert.That(ambient.AmbienceAudioSource.outputAudioMixerGroup, Is.Null);
            Assert.That(ambient.SurvivalFoleyAudioSource.outputAudioMixerGroup, Is.Null);
            Assert.That(ambient.UiAudioSource.outputAudioMixerGroup, Is.Null);

            Assert.That(ambient.PlayUiClick(), Is.True);
            Assert.That(ambient.UiAudioSource.volume, Is.EqualTo(uiBaseVolume * 0.6f).Within(0.01f),
                "Unrouted UiAudioSource fallback must scale by UI channel gain.");

            ambient.AmbientDirector.Reset();
            ambient.StepDirectorsForTests(8.5f, true, false, true, 1f, 1f, false, false, null, 0f, 0f);
            Assert.That(ambient.AmbienceAudioSource.volume,
                Is.EqualTo(AmbientSoundscapeConfig.DefaultBaseVolume * 0.3f).Within(0.01f),
                "Unrouted AmbienceAudioSource fallback must scale by Ambient channel gain.");

            ambient.SurvivalDirector.Reset();
            ambient.StepDirectorsForTests(0.1f, true, false, true, 0.25f, 1f, false, false, null, 0f, 0f);
            ambient.StepDirectorsForTests(0.80f, true, false, true, 0.25f, 1f, false, false, null, 0f, 0f);
            Assert.That(ambient.SurvivalFoleyAudioSource.volume, Is.EqualTo(0.52f * 0.4f).Within(0.01f),
                "Unrouted SurvivalFoleyAudioSource fallback must scale by Effects channel gain.");

            ambient.SetMixerOverrideForTests(mixer);
        }

        [UnityTest]
        public IEnumerator AmbientSoundscape_RespectsGraceDelay_PlaysNonLoopStingers_AndAppliesIndoorLowPass()
        {
            ZseProceduralAudio audio = CreateTestAudioRig(out GameObject listenerGo);
            yield return null;

            GameSettingsState defaults = GameSettingsState.CreateDefault();
            AudioSettingsApplier.Apply(defaults, isApplicationFocused: true);
            audio.ApplyAudioSettings(defaults);

            ZseAmbientAndFoleyController ambient = audio.AmbientAndFoleyController;
            ambient.StopAll();
            ambient.AmbientDirector.Reset();
            ambient.SetIndoorOverrideForTests(false);

            // First 5.9 s must remain completely silent (grace delay >= 6.0 s).
            for (int i = 0; i < 10; i++)
            {
                ambient.StepDirectorsForTests(0.59f, inRaid: true, isNight: false, isAlive: true, 1f, 1f, false, false, null, 0f, 0f);
            }

            Assert.That(ambient.AmbientStingerPlayCount, Is.EqualTo(0),
                "No ambient stinger may fire before the 6.0 s grace delay elapses.");
            Assert.That(ambient.AmbienceAudioSource.loop, Is.False);
            Assert.That(ambient.AmbienceAudioSource.isPlaying, Is.False);

            // Cross grace delay (total >= 8.5 s) -> daytime non-looping stinger plays.
            ambient.StepDirectorsForTests(3.0f, inRaid: true, isNight: false, isAlive: true, 1f, 1f, false, false, null, 0f, 0f);
            Assert.That(ambient.AmbientStingerPlayCount, Is.EqualTo(1));
            Assert.That(ambient.AmbienceAudioSource.loop, Is.False);
            Assert.That(ambient.LastPlayedAmbientClipName, Does.StartWith("amb_day_"));
            float outdoorVolume = ambient.LastPlayedAmbientVolume;
            Assert.That(outdoorVolume, Is.EqualTo(AmbientSoundscapeConfig.DefaultBaseVolume).Within(0.005f));

            // Night mode selects amb_night_* stingers.
            ambient.StopAll();
            ambient.AmbientDirector.Reset();
            ambient.StepDirectorsForTests(8.5f, inRaid: true, isNight: true, isAlive: true, 1f, 1f, false, false, null, 0f, 0f);
            Assert.That(ambient.LastPlayedAmbientClipName, Does.StartWith("amb_night_"));

            // Clear override and probe outdoor vs solid ceiling indoor raycast.
            ambient.SetIndoorOverrideForTests(null);
            Physics.SyncTransforms();
            ambient.ProbeIndoorStateNow(listenerGo.transform.position, ignoredRoot: null);
            Assert.That(ambient.IsIndoor, Is.False, "Open sky above listener must report outdoor.");
            Assert.That(ambient.CurrentAmbienceCutoffHz, Is.EqualTo(22000f).Within(1f));
            Assert.That(ambient.AmbienceLowPassFilter.cutoffFrequency, Is.EqualTo(22000f).Within(1f));

            CreateSolidBox("Test_Ceiling", new Vector3(0f, 5.0f, 0f), new Vector3(12f, 0.5f, 12f));
            Physics.SyncTransforms();
            ambient.ProbeIndoorStateNow(listenerGo.transform.position, ignoredRoot: null);
            Assert.That(ambient.IsIndoor, Is.True, "Solid ceiling overhead must report indoor.");
            Assert.That(ambient.CurrentAmbienceCutoffHz, Is.EqualTo(1600f).Within(1f));
            Assert.That(ambient.AmbienceLowPassFilter.cutoffFrequency, Is.EqualTo(1600f).Within(1f));

            ambient.StopAll();
            ambient.AmbientDirector.Reset();
            ambient.StepDirectorsForTests(8.5f, inRaid: true, isNight: false, isAlive: true, 1f, 1f, false, false, null, 0f, 0f);
            Assert.That(ambient.LastPlayedAmbientVolume, Is.EqualTo(outdoorVolume * 0.45f).Within(0.005f),
                "Indoor ambience stinger must attenuate by 0.45x.");
        }

        [UnityTest]
        public IEnumerator SurvivalFoley_LowHpHeartbeat_ExhaustionBreath_AndItemUseStartMidEndCancel()
        {
            ZseProceduralAudio audio = CreateTestAudioRig(out _);
            yield return null;

            GameSettingsState defaults = GameSettingsState.CreateDefault();
            AudioSettingsApplier.Apply(defaults, isApplicationFocused: true);
            audio.ApplyAudioSettings(defaults);

            ZseAmbientAndFoleyController ambient = audio.AmbientAndFoleyController;
            ambient.StopAll();
            ambient.SurvivalDirector.Reset();

            // 1. Low HP (0.25) triggers heartbeat (and low-HP heavy breath on first tick; tick 2 at dt=0.80s
            // isolates the pure heartbeat pulse clip), healing to 0.80 silences immediately.
            ambient.StepDirectorsForTests(0.1f, true, false, true, hpRatio01: 0.25f, moveStaminaRatio01: 1f, isSprinting: false, false, null, 0f, 0f);
            Assert.That(ambient.HeartbeatPlayCount, Is.GreaterThanOrEqualTo(1));
            ambient.StepDirectorsForTests(0.80f, true, false, true, hpRatio01: 0.25f, moveStaminaRatio01: 1f, isSprinting: false, false, null, 0f, 0f);
            Assert.That(ambient.HeartbeatPlayCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(ambient.LastPlayedSurvivalClipName, Does.StartWith("heartbeat_pulse_"));

            int hbAfterHeal = ambient.HeartbeatPlayCount;
            for (int i = 0; i < 5; i++)
            {
                ambient.StepDirectorsForTests(1.0f, true, false, true, hpRatio01: 0.80f, moveStaminaRatio01: 1f, isSprinting: false, false, null, 0f, 0f);
            }

            Assert.That(ambient.HeartbeatPlayCount, Is.EqualTo(hbAfterHeal),
                "Heartbeat must stop immediately after healing above low-HP threshold.");

            // 2. Sprint exhaustion (stamina 0.08 while sprinting) triggers heavy breath; recovery (0.40) silences.
            ambient.SurvivalDirector.Reset();
            ambient.StepDirectorsForTests(0.1f, true, false, true, hpRatio01: 1f, moveStaminaRatio01: 0.08f, isSprinting: true, false, null, 0f, 0f);
            Assert.That(ambient.HeavyBreathPlayCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(ambient.LastPlayedSurvivalClipName, Does.StartWith("breath_heavy_"));

            int breathAfterRecovery = ambient.HeavyBreathPlayCount;
            for (int i = 0; i < 5; i++)
            {
                ambient.StepDirectorsForTests(1.0f, true, false, true, hpRatio01: 1f, moveStaminaRatio01: 0.40f, isSprinting: false, false, null, 0f, 0f);
            }

            Assert.That(ambient.HeavyBreathPlayCount, Is.EqualTo(breathAfterRecovery),
                "Heavy breathing must stop once stamina recovers above hysteresis threshold.");

            // 3. Item-use Start -> Mid -> Complete for loot_med_kit (3.0 s).
            ambient.SurvivalDirector.Reset();
            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, isUsingItem: true, usingItemId: "loot_med_kit", useDurationSeconds: 3.0f, useProgress01: 0.0f);
            Assert.That(ambient.LastPlayedItemUseStage, Is.EqualTo(ItemUseFoleyStage.Start));
            Assert.That(ambient.IsItemUseAudioActive, Is.True);
            Assert.That(ambient.LastPlayedItemUseClipName, Does.StartWith("use_medkit_"));

            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, isUsingItem: true, usingItemId: "loot_med_kit", useDurationSeconds: 3.0f, useProgress01: 0.55f);
            Assert.That(ambient.LastPlayedItemUseStage, Is.EqualTo(ItemUseFoleyStage.Mid));
            Assert.That(ambient.IsItemUseAudioActive, Is.True);
            Assert.That(ambient.LastPlayedItemUseClipName, Does.StartWith("use_medkit_"));

            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, isUsingItem: false, usingItemId: string.Empty, useDurationSeconds: 0f, useProgress01: 1.0f, itemUseCompletedThisFrame: true);
            Assert.That(ambient.LastPlayedItemUseStage, Is.EqualTo(ItemUseFoleyStage.Complete));
            Assert.That(ambient.LastPlayedItemUseClipName, Does.StartWith("use_medkit_"));

            // 4. Item-use Cancel for med_bandage at progress 0.30.
            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, isUsingItem: true, usingItemId: "med_bandage", useDurationSeconds: 1.5f, useProgress01: 0.0f);
            Assert.That(ambient.LastPlayedItemUseStage, Is.EqualTo(ItemUseFoleyStage.Start));
            Assert.That(ambient.IsItemUseAudioActive, Is.True);
            Assert.That(ambient.LastPlayedItemUseClipName, Does.StartWith("use_bandage_"));

            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, isUsingItem: true, usingItemId: "med_bandage", useDurationSeconds: 1.5f, useProgress01: 0.30f);
            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, isUsingItem: false, usingItemId: string.Empty, useDurationSeconds: 0f, useProgress01: 0.30f, itemUseCompletedThisFrame: false);
            Assert.That(ambient.LastPlayedItemUseStage, Is.EqualTo(ItemUseFoleyStage.Cancel));
            Assert.That(ambient.IsItemUseAudioActive, Is.False);
            Assert.That(ambient.ItemUseFoleyAudioSource.isPlaying, Is.False);

            // 5. PR-2-ready weapon foley and breath-hold APIs.
            Assert.That(ambient.PlayWeaponEquip(false), Is.True);
            Assert.That(ambient.LastPlayedWeaponFoleyClipName, Is.EqualTo("weapon_equip_light"));
            Assert.That(ambient.PlayWeaponEquip(true), Is.True);
            Assert.That(ambient.LastPlayedWeaponFoleyClipName, Is.EqualTo("weapon_equip_heavy"));

            Assert.That(ambient.PlayReloadStage(WeaponReloadFoleyStage.MagOut), Is.True);
            Assert.That(ambient.LastPlayedWeaponFoleyClipName, Is.EqualTo("reload_mag_out"));
            Assert.That(ambient.PlayReloadStage(WeaponReloadFoleyStage.MagIn), Is.True);
            Assert.That(ambient.LastPlayedWeaponFoleyClipName, Is.EqualTo("reload_mag_in"));
            Assert.That(ambient.PlayReloadStage(WeaponReloadFoleyStage.BoltRack), Is.True);
            Assert.That(ambient.LastPlayedWeaponFoleyClipName, Is.EqualTo("reload_bolt_rack"));
            Assert.That(ambient.PlayReloadStage(WeaponReloadFoleyStage.ShotgunShell, 0), Is.True);
            Assert.That(ambient.LastPlayedWeaponFoleyClipName, Is.EqualTo("reload_shotgun_shell_01"));
            Assert.That(ambient.PlayReloadStage(WeaponReloadFoleyStage.ShotgunShell, 1), Is.True);
            Assert.That(ambient.LastPlayedWeaponFoleyClipName, Is.EqualTo("reload_shotgun_shell_02"));
            Assert.That(ambient.PlayReloadStage(WeaponReloadFoleyStage.ShotgunPump), Is.True);
            Assert.That(ambient.LastPlayedWeaponFoleyClipName, Is.EqualTo("reload_shotgun_pump"));

            Assert.That(ambient.PlayBreathHold(true), Is.True);
            Assert.That(ambient.LastPlayedSurvivalClipName, Is.EqualTo("breath_hold_in"));
            Assert.That(ambient.PlayBreathHold(false), Is.True);
            Assert.That(ambient.LastPlayedSurvivalClipName, Is.EqualTo("breath_hold_out"));
        }

        [UnityTest]
        public IEnumerator SurvivalFoley_LateCancelDoesNotPlayComplete_AndRecoveryOrDeathSilencesContinuousCues()
        {
            ZseProceduralAudio audio = CreateTestAudioRig(out _);
            yield return null;

            GameSettingsState defaults = GameSettingsState.CreateDefault();
            AudioSettingsApplier.Apply(defaults, isApplicationFocused: true);
            audio.ApplyAudioSettings(defaults);

            ZseAmbientAndFoleyController ambient = audio.AmbientAndFoleyController;
            ambient.StopAll();
            ambient.SurvivalDirector.Reset();

            // (a) Late StopItemUseFoley() at progress=0.96 must cancel director state and block bogus Complete.
            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, true, "loot_med_kit", 3.0f, 0.10f);
            Assert.That(ambient.LastPlayedItemUseStage, Is.EqualTo(ItemUseFoleyStage.Start));
            Assert.That(ambient.IsItemUseAudioActive, Is.True);
            Assert.That(ambient.SurvivalDirector.IsItemUseActive, Is.True);

            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, true, "loot_med_kit", 3.0f, 0.96f);
            ambient.StopItemUseFoley();
            Assert.That(ambient.IsItemUseAudioActive, Is.False);
            Assert.That(ambient.SurvivalDirector.IsItemUseActive, Is.False);
            Assert.That(ambient.ItemUseFoleyAudioSource.isPlaying, Is.False);

            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, false, string.Empty, 0f, 0.96f, itemUseCompletedThisFrame: false);
            Assert.That(ambient.LastPlayedItemUseStage, Is.Not.EqualTo(ItemUseFoleyStage.Complete),
                "Late cancel at progress=0.96 must not emit a bogus Complete cue on the next step.");
            Assert.That(ambient.IsItemUseAudioActive, Is.False);

            // (a2) Direct item switch while isUsingItem==true stops previous audio without clearing new director state.
            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, true, "med_bandage", 1.8f, 0.25f);
            ambient.StepDirectorsForTests(0.05f, true, false, true, 1f, 1f, false, true, "loot_med_kit", 3.0f, 0.05f);
            Assert.That(ambient.LastPlayedItemUseStage, Is.EqualTo(ItemUseFoleyStage.Start));
            Assert.That(ambient.IsItemUseAudioActive, Is.True);
            Assert.That(ambient.SurvivalDirector.IsItemUseActive, Is.True);
            Assert.That(ambient.SurvivalDirector.ActiveItemUseKind, Is.EqualTo(ItemUseFoleyKind.Medkit));
            ambient.StopItemUseFoley();

            // (b) Heal/recovery & death immediately clear IsContinuousSurvivalFoleyActive without disrupting breath_hold_in.
            ambient.SurvivalDirector.Reset();
            ambient.StepDirectorsForTests(0.05f, true, false, true, hpRatio01: 0.25f, moveStaminaRatio01: 1f, isSprinting: false, false, null, 0f, 0f);
            Assert.That(ambient.IsContinuousSurvivalFoleyActive, Is.True);

            ambient.StepDirectorsForTests(0.05f, true, false, true, hpRatio01: 0.80f, moveStaminaRatio01: 1f, isSprinting: false, false, null, 0f, 0f);
            Assert.That(ambient.IsContinuousSurvivalFoleyActive, Is.False);
            Assert.That(ambient.SurvivalFoleyAudioSource.isPlaying, Is.False);

            ambient.StepDirectorsForTests(0.05f, true, false, true, hpRatio01: 1f, moveStaminaRatio01: 0.08f, isSprinting: true, false, null, 0f, 0f);
            Assert.That(ambient.IsContinuousSurvivalFoleyActive, Is.True);

            ambient.StepDirectorsForTests(0.05f, true, false, true, hpRatio01: 1f, moveStaminaRatio01: 0.40f, isSprinting: false, false, null, 0f, 0f);
            Assert.That(ambient.IsContinuousSurvivalFoleyActive, Is.False);
            Assert.That(ambient.SurvivalFoleyAudioSource.isPlaying, Is.False);

            Assert.That(ambient.PlayBreathHold(true), Is.True);
            Assert.That(ambient.IsContinuousSurvivalFoleyActive, Is.False);
            Assert.That(ambient.SurvivalFoleyAudioSource.clip, Is.Not.Null);
            Assert.That(ambient.SurvivalFoleyAudioSource.clip.name, Is.EqualTo("breath_hold_in"));

            ambient.StepDirectorsForTests(0.05f, true, false, true, hpRatio01: 1f, moveStaminaRatio01: 1f, isSprinting: false, false, null, 0f, 0f);
            Assert.That(ambient.IsContinuousSurvivalFoleyActive, Is.False);
            Assert.That(ambient.LastPlayedSurvivalClipName, Is.EqualTo("breath_hold_in"));
            Assert.That(ambient.SurvivalFoleyAudioSource.clip.name, Is.EqualTo("breath_hold_in"));

            // Low HP followed by death immediately stops continuous foley.
            ambient.StepDirectorsForTests(0.05f, true, false, true, hpRatio01: 0.20f, moveStaminaRatio01: 1f, isSprinting: false, false, null, 0f, 0f);
            Assert.That(ambient.IsContinuousSurvivalFoleyActive, Is.True);

            ambient.StepDirectorsForTests(0.05f, true, false, isAlive: false, hpRatio01: 0f, moveStaminaRatio01: 0f, isSprinting: false, false, null, 0f, 0f);
            Assert.That(ambient.IsContinuousSurvivalFoleyActive, Is.False);
            Assert.That(ambient.SurvivalFoleyAudioSource.isPlaying, Is.False);
        }

        [UnityTest]
        public IEnumerator UiAudioFeedback_RoutesToUiMixerBus_AndOptionsUiSliderTriggersThrottledTestClick()
        {
            // Part A: Direct UI clip playback & UI mixer bus routing.
            ZseProceduralAudio audio = CreateTestAudioRig(out _);
            yield return null;

            ZseAmbientAndFoleyController ambient = audio.AmbientAndFoleyController;
            AssertRoutedNonLoopingSource(ambient.UiAudioSource, AudioMixerRoutingRules.UiGroupName, "UiAudioSource");

            int countBefore = ambient.UiPlayCount;
            Assert.That(ambient.PlayUiClick(), Is.True);
            Assert.That(ambient.LastPlayedUiClipName, Is.EqualTo("ui_click"));
            Assert.That(ambient.PlayUiConfirm(), Is.True);
            Assert.That(ambient.LastPlayedUiClipName, Is.EqualTo("ui_confirm"));
            Assert.That(ambient.PlayUiError(), Is.True);
            Assert.That(ambient.LastPlayedUiClipName, Is.EqualTo("ui_error"));
            Assert.That(ambient.UiPlayCount, Is.EqualTo(countBefore + 3));

            UnityEngine.Object.Destroy(audio.gameObject);
            yield return null;

            // Part B: Hub_Bunker OptionsModal UI volume slider -> live UiVolumeDb + throttled preview click.
            yield return LoadHubWithIsolatedStores();

            ZseGameApp app = ZseGameApp.Instance;
            AudioMixer masterMixer = app.MasterMixer ?? AudioSettingsApplier.LoadMasterMixer();
            Assert.That(masterMixer, Is.Not.Null);

            HubBunkerUiController hubUi = UnityEngine.Object.FindAnyObjectByType<HubBunkerUiController>();
            HubBunkerSceneController sceneCtrl = UnityEngine.Object.FindAnyObjectByType<HubBunkerSceneController>();
            OptionsModalController optionsModal = UnityEngine.Object.FindAnyObjectByType<OptionsModalController>();
            Assert.That(hubUi, Is.Not.Null);
            Assert.That(sceneCtrl, Is.Not.Null);
            Assert.That(optionsModal, Is.Not.Null);

            ZseAmbientAndFoleyController hubUiAudio = sceneCtrl.HubUiAudioController;
            Assert.That(hubUiAudio, Is.Not.Null, "HubBunkerSceneController.HubUiAudioController must be initialized.");
            AssertRoutedNonLoopingSource(hubUiAudio.UiAudioSource, AudioMixerRoutingRules.UiGroupName, "HubUiAudioController.UiAudioSource");

            ClickButton(hubUi.Root.Q<Button>("menu-options-button"));
            yield return null;
            ClickButton(optionsModal.Root.Q<Button>("options-tab-audio"));
            yield return null;

            Slider uiSlider = optionsModal.Root.Q<Slider>("options-audio-ui-slider");
            Assert.That(uiSlider, Is.Not.Null, "options-audio-ui-slider missing in OptionsModal.");

            // Wait past the >= 0.12 s preview-click throttle window (using Time.unscaledTime to match OptionsModalController).
            float waitUntil = Time.unscaledTime + 0.16f;
            while (Time.unscaledTime < waitUntil)
            {
                yield return null;
            }

            int uiClicksBefore = hubUiAudio.UiPlayCount;
            uiSlider.value = 35f;
            yield return null;

            AssertMixerDb(masterMixer, AudioMixerRoutingRules.UiVolumeParam, 0.35f);
            Assert.That(hubUiAudio.UiPlayCount, Is.EqualTo(uiClicksBefore + 1),
                "Adjusting options-audio-ui-slider must trigger a UI test click.");
            Assert.That(hubUiAudio.LastPlayedUiClipName, Is.EqualTo("ui_click"));

            // Rapid consecutive change inside the throttle window must not spam extra test clicks.
            uiSlider.value = 45f;
            uiSlider.value = 55f;
            yield return null;

            AssertMixerDb(masterMixer, AudioMixerRoutingRules.UiVolumeParam, 0.55f);
            Assert.That(hubUiAudio.UiPlayCount, Is.EqualTo(uiClicksBefore + 1),
                "UI volume slider test click must be throttled (>= 0.12 s).");

            // After the throttle window elapses, the next change triggers another preview click.
            waitUntil = Time.unscaledTime + 0.16f;
            while (Time.unscaledTime < waitUntil)
            {
                yield return null;
            }

            uiSlider.value = 60f;
            yield return null;

            AssertMixerDb(masterMixer, AudioMixerRoutingRules.UiVolumeParam, 0.60f);
            Assert.That(hubUiAudio.UiPlayCount, Is.EqualTo(uiClicksBefore + 2));
            Assert.That(hubUiAudio.LastPlayedUiClipName, Is.EqualTo("ui_click"));
        }

        [UnityTest]
        public IEnumerator AudioPipelineV2_LoadsAll45CombatWavs_AndPlaysNonLoopingSectorBedAfterGraceDelay()
        {
            ZseProceduralAudio audio = CreateTestAudioRig(out _);
            yield return null;

            Assert.That(audio.LoadedCombatWavClipCount, Is.EqualTo(ZseProceduralAudio.ExpectedCombatWavClipCount),
                "All 45 combat/world SFX clips must load from real WAV assets under Resources/Audio/Combat/.");
            Assert.That(audio.AllCombatClipsLoadedFromWav, Is.True);

            string[] combatClipNames =
            {
                "ZSE_Gunshot9mm", "ZSE_GunshotSuppressed", "ZSE_GunshotSmg9mm", "ZSE_GunshotShotgun12g",
                "ZSE_GunshotCarbine556", "ZSE_GunshotDmrSks", "ZSE_GunshotSniper308", "ZSE_RaiderGunshot",
                "ZSE_CrowbarSwing", "ZSE_CrowbarHit", "ZSE_KnifeSwing", "ZSE_KnifeHit",
                "ZSE_FireAxeSwing", "ZSE_FireAxeHit", "ZSE_WoodBatSwing", "ZSE_WoodBatHit",
                "ZSE_SledgeSwing", "ZSE_SledgeHit", "ZSE_KillThud", "ZSE_JumpTakeoff",
                "ZSE_Land_01", "ZSE_Land_02", "ZSE_Land_03", "ZSE_FlashlightClick",
                "ZSE_FireModeClick", "ZSE_LootLatch", "ZSE_ZombieBite", "ZSE_ExfilSiren",
                "ZSE_ReloadSlide", "ZSE_DryFireClick", "ZSE_ImpactFlesh", "ZSE_ImpactHeadshotCrunch",
                "ZSE_ImpactConcrete", "ZSE_ImpactMetal", "ZSE_ImpactWood", "ZSE_ImpactDirt",
                "ZSE_MeleeImpactHard", "ZSE_MeleeImpactMetal", "ZSE_HowlerScream", "ZSE_BruiserRoar",
                "ZSE_DoorKnock", "ZSE_RaiderReload", "ZSE_RaiderCallout", "ZSE_TripwireRattle",
                "ZSE_ChestUnlock"
            };
            Assert.That(combatClipNames.Length, Is.EqualTo(ZseProceduralAudio.ExpectedCombatWavClipCount));
            for (int i = 0; i < combatClipNames.Length; i++)
            {
                AudioClip clip = Resources.Load<AudioClip>("Audio/Combat/" + combatClipNames[i]);
                Assert.That(clip, Is.Not.Null, $"Combat clip '{combatClipNames[i]}' failed to load.");
                Assert.That(clip.frequency, Is.EqualTo(44100), $"Combat clip '{combatClipNames[i]}' must be 44.1 kHz.");
            }

            GameSettingsState defaults = GameSettingsState.CreateDefault();
            AudioSettingsApplier.Apply(defaults, isApplicationFocused: true);
            audio.ApplyAudioSettings(defaults);

            ZseAmbientAndFoleyController ambient = audio.AmbientAndFoleyController;
            ambient.StopAll();
            ambient.AmbientDirector.Reset();
            ambient.SetSectorOverrideForTests(AmbientSectorProfile.Lindenstrasse);
            ambient.SetIndoorOverrideForTests(false);

            AssertRoutedNonLoopingSource(ambient.AmbienceBedAudioSource, AudioMixerRoutingRules.AmbientGroupName, "AmbienceBedAudioSource");
            Assert.That(ambient.AmbienceBedLowPassFilter, Is.Not.Null, "AmbienceBedLowPassFilter must exist.");
            Assert.That(ambient.AmbienceBedAudioSource.clip, Is.Null, "AmbienceBedAudioSource must stay clip-less (PlayOneShot).");

            // First 5.9 s must remain silent (grace delay >= 6.0 s).
            for (int i = 0; i < 10; i++)
            {
                ambient.StepDirectorsForTests(0.59f, inRaid: true, isNight: false, isAlive: true, 1f, 1f, false, false, null, 0f, 0f);
            }

            Assert.That(ambient.AmbientBedPlayCount, Is.EqualTo(0), "Sector bed must not trigger before 6.0 s grace delay.");
            Assert.That(ambient.AmbienceBedAudioSource.isPlaying, Is.False);
            Assert.That(ambient.AmbienceBedAudioSource.loop, Is.False);

            // Cross default 7.5 s grace delay -> triggers bed_sector_01 via PlayOneShot without looping.
            ambient.StepDirectorsForTests(2.0f, inRaid: true, isNight: false, isAlive: true, 1f, 1f, false, false, null, 0f, 0f);
            Assert.That(ambient.AmbientBedPlayCount, Is.EqualTo(1));
            Assert.That(ambient.LastPlayedAmbientBedClipName, Is.EqualTo("bed_sector_01"));
            Assert.That(ambient.AmbienceBedAudioSource.loop, Is.False);
            Assert.That(ambient.AmbienceBedAudioSource.clip, Is.Null);
            Assert.That(ambient.LastPlayedAmbientBedVolume, Is.EqualTo(AmbientSoundscapeConfig.DefaultBedBaseVolume).Within(0.005f));

            // Leaving raid stops the bed source and resets the bed timer.
            ambient.StepDirectorsForTests(0.1f, inRaid: false, isNight: false, isAlive: true, 1f, 1f, false, false, null, 0f, 0f);
            Assert.That(ambient.AmbientBedPlayCount, Is.EqualTo(1));
            Assert.That(ambient.AmbienceBedAudioSource.isPlaying, Is.False);
            Assert.That(ambient.AmbientDirector.BedElapsedRaidSeconds, Is.EqualTo(0f).Within(0.001f));
        }

        private static void AssertRoutedNonLoopingSource(AudioSource source, string expectedGroupName, string label)
        {
            Assert.That(source, Is.Not.Null, $"{label} must not be null.");
            Assert.That(source.loop, Is.False, $"{label} must not loop.");
            Assert.That(source.playOnAwake, Is.False, $"{label} must not playOnAwake.");
            Assert.That(source.outputAudioMixerGroup, Is.Not.Null, $"{label} must be routed to an AudioMixerGroup.");
            Assert.That(source.outputAudioMixerGroup.name, Is.EqualTo(expectedGroupName),
                $"{label} must route to mixer group '{expectedGroupName}'.");
        }

        private static void AssertMixerDb(AudioMixer mixer, string paramName, float linearGain01)
        {
            bool ok = mixer.GetFloat(paramName, out float actualDb);
            Assert.That(ok, Is.True, $"AudioMixer parameter '{paramName}' missing or unreadable.");
            float expectedDb = AudioMixerRoutingRules.LinearGainToDecibels(linearGain01);
            Assert.That(actualDb, Is.EqualTo(expectedDb).Within(DbTolerance),
                $"Mixer param '{paramName}' expected {expectedDb:F2} dB for gain {linearGain01:F2}, got {actualDb:F2} dB.");
        }

        private static void ClickButton(Button btn)
        {
            Assert.That(btn, Is.Not.Null);
            using var evt = NavigationSubmitEvent.GetPooled();
            evt.target = btn;
            btn.SendEvent(evt);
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
