using NUnit.Framework;
using ZSE.Core.Simulation;

namespace ZSE.Tests.Headless
{
    [TestFixture]
    public sealed class HubMusicSystemTests
    {
        [Test]
        public void IsHubMusicScene_MatchesOnlyConfiguredHubScene_CaseInsensitiveAndTrimmed()
        {
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Hub_Bunker"), Is.True);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("hub_bunker"), Is.True);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("  HUB_BUNKER \t"), Is.True);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Custom_Hub", "  custom_hub "), Is.True);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Hub_Bunker", "   "), Is.True);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Hub_Bunker", null), Is.True);

            Assert.That(HubMusicStateMachine.IsHubMusicScene(null), Is.False);
            Assert.That(HubMusicStateMachine.IsHubMusicScene(string.Empty), Is.False);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("   "), Is.False);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Greybox_Bootstrap"), Is.False);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Map01_Lindenstrasse"), Is.False);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Map02_Industriehafen"), Is.False);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Map03_Klinik"), Is.False);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Map04_Bahnhof"), Is.False);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Map05_Waldgrenze"), Is.False);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Map06_Chemiepark"), Is.False);
            Assert.That(HubMusicStateMachine.IsHubMusicScene("Hub_Bunker_Backup"), Is.False);
        }

        [Test]
        public void HubMusicConfig_CreateDefaultCloneAndNormalize_SanitizeInvalidValues()
        {
            HubMusicConfig def = HubMusicConfig.CreateDefault();
            Assert.That(def.BaseHubMusicVolume, Is.EqualTo(HubMusicConfig.DefaultBaseHubMusicVolume).Within(0.0001f));
            Assert.That(def.EnterHubFadeInSeconds, Is.EqualTo(HubMusicConfig.DefaultEnterHubFadeInSeconds).Within(0.0001f));
            Assert.That(def.LeaveHubFadeOutSeconds, Is.EqualTo(HubMusicConfig.DefaultLeaveHubFadeOutSeconds).Within(0.0001f));
            Assert.That(def.LoopTailFadeOutSeconds, Is.EqualTo(HubMusicConfig.DefaultLoopTailFadeOutSeconds).Within(0.0001f));
            Assert.That(def.LoopPauseSeconds, Is.EqualTo(HubMusicConfig.DefaultLoopPauseSeconds).Within(0.0001f));
            Assert.That(def.LoopRestartFadeInSeconds, Is.EqualTo(HubMusicConfig.DefaultLoopRestartFadeInSeconds).Within(0.0001f));

            var invalid = new HubMusicConfig
            {
                BaseHubMusicVolume = 2.5f,
                EnterHubFadeInSeconds = float.NaN,
                LeaveHubFadeOutSeconds = float.PositiveInfinity,
                LoopTailFadeOutSeconds = -1.2f,
                LoopPauseSeconds = float.NegativeInfinity,
                LoopRestartFadeInSeconds = -0.5f
            };

            HubMusicConfig cloned = invalid.Clone();
            Assert.That(cloned.BaseHubMusicVolume, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(cloned.EnterHubFadeInSeconds, Is.EqualTo(HubMusicConfig.DefaultEnterHubFadeInSeconds).Within(0.0001f));
            Assert.That(cloned.LeaveHubFadeOutSeconds, Is.EqualTo(HubMusicConfig.DefaultLeaveHubFadeOutSeconds).Within(0.0001f));
            Assert.That(cloned.LoopTailFadeOutSeconds, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(cloned.LoopPauseSeconds, Is.EqualTo(HubMusicConfig.DefaultLoopPauseSeconds).Within(0.0001f));
            Assert.That(cloned.LoopRestartFadeInSeconds, Is.EqualTo(0f).Within(0.0001f));

            invalid.BaseHubMusicVolume = float.NaN;
            invalid.Normalize();
            Assert.That(invalid.BaseHubMusicVolume, Is.EqualTo(HubMusicConfig.DefaultBaseHubMusicVolume).Within(0.0001f));

            invalid.BaseHubMusicVolume = -0.3f;
            invalid.Normalize();
            Assert.That(invalid.BaseHubMusicVolume, Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void FadeIn_ProgressesLinearlyToOne_AndRepeatedSetTargetActiveDoesNotRestart()
        {
            var machine = new HubMusicStateMachine();
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Stopped));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(machine.TargetActive, Is.False);

            // Without valid clip length, stays Stopped waiting for clip
            machine.SetTargetActive(true);
            Assert.That(machine.Step(0.5f, 0f, 0f, false), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Stopped));

            // Starts on first Step with valid clip length
            HubMusicTickCommand startCmd = machine.Step(0.30f, 180f, 0f, false);
            Assert.That(startCmd, Is.EqualTo(HubMusicTickCommand.StartFromBeginning));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingIn));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.25f).Within(0.0001f));

            // Repeated SetTargetActive(true) during FadingIn does not restart
            machine.SetTargetActive(true);
            Assert.That(machine.Step(0.30f, 180f, 0.30f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingIn));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.50f).Within(0.0001f));

            // Complete fade-in at 1.20s total
            Assert.That(machine.Step(0.60f, 180f, 0.60f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Playing));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(1f).Within(0.0001f));

            // Repeated SetTargetActive(true) while Playing leaves state intact
            machine.SetTargetActive(true);
            Assert.That(machine.Step(0.25f, 180f, 10f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Playing));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void FullClickFreeLoopCycle_FadesTail_PausesWithStop_RestartsWithLoopRestartFadeIn()
        {
            var cfg = HubMusicConfig.CreateDefault();
            cfg.EnterHubFadeInSeconds = 1.20f;
            cfg.LoopTailFadeOutSeconds = 2.50f;
            cfg.LoopPauseSeconds = 1.50f;
            cfg.LoopRestartFadeInSeconds = 1.00f;

            var machine = new HubMusicStateMachine(cfg);
            const float clipLength = 10.0f;

            machine.SetTargetActive(true);
            Assert.That(machine.Step(1.20f, clipLength, 0f, false), Is.EqualTo(HubMusicTickCommand.StartFromBeginning));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Playing));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(1f).Within(0.0001f));

            // Before tail window (remaining = 3.0 > 2.5)
            Assert.That(machine.Step(0.50f, clipLength, 7.0f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Playing));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(1f).Within(0.0001f));

            // Enter tail fade-out (remaining = 2.5 <= 2.5), applies dt = 1.0 -> envelope = 1 - 1/2.5 = 0.6
            Assert.That(machine.Step(1.00f, clipLength, 7.5f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.LoopTailFadingOut));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.60f).Within(0.0001f));

            // Repeated SetTargetActive(true) during tail fade must not interrupt loop
            machine.SetTargetActive(true);
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.LoopTailFadingOut));

            // Mid tail fade (dt = 1.0 -> envelope = 0.2)
            Assert.That(machine.Step(1.00f, clipLength, 8.5f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.LoopTailFadingOut));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.20f).Within(0.0001f));

            // Tail reaches zero -> enters LoopPause and commands StopPlayback
            Assert.That(machine.Step(0.50f, clipLength, 9.5f, true), Is.EqualTo(HubMusicTickCommand.StopPlayback));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.LoopPause));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(machine.LoopPauseRemainingSeconds, Is.EqualTo(1.50f).Within(0.0001f));

            // Repeated SetTargetActive(true) during LoopPause must not skip pause
            machine.SetTargetActive(true);
            Assert.That(machine.Step(0.75f, clipLength, 0f, false), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.LoopPause));
            Assert.That(machine.LoopPauseRemainingSeconds, Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));

            // Pause finishes -> restarts from beginning using LoopRestartFadeInSeconds (1.0s)
            Assert.That(machine.Step(0.75f, clipLength, 0f, false), Is.EqualTo(HubMusicTickCommand.StartFromBeginning));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingIn));
            Assert.That(machine.LoopPauseRemainingSeconds, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));

            // Halfway through restart fade-in (0.5 / 1.0 = 0.5, NOT 0.5 / 1.2)
            Assert.That(machine.Step(0.50f, clipLength, 0.50f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingIn));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.50f).Within(0.0001f));

            // Completes restart fade-in
            Assert.That(machine.Step(0.50f, clipLength, 1.00f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Playing));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void SetTargetActiveFalse_FadesOutToStop_AndStopsImmediatelyDuringLoopPause()
        {
            var machine = new HubMusicStateMachine();
            machine.SetTargetActive(true);
            machine.Step(1.20f, 120f, 0f, false);
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Playing));

            // Leaving Hub fades out over LeaveHubFadeOutSeconds (0.90s)
            machine.SetTargetActive(false);
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingOutToStop));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(1f).Within(0.0001f));

            Assert.That(machine.Step(0.45f, 120f, 10f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingOutToStop));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.50f).Within(0.0001f));

            Assert.That(machine.Step(0.45f, 120f, 10.45f, true), Is.EqualTo(HubMusicTickCommand.StopPlayback));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Stopped));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));

            // Deactivating during LoopPause stops immediately with zero envelope/remaining
            machine.SetTargetActive(true);
            machine.Step(1.20f, 10f, 0f, false);
            Assert.That(machine.Step(0.10f, 10f, 10f, false), Is.EqualTo(HubMusicTickCommand.StopPlayback));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.LoopPause));

            machine.SetTargetActive(false);
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Stopped));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(machine.LoopPauseRemainingSeconds, Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void SeamlessReEnterDuringFadeOutToStop_ResumesFadingInFromCurrentEnvelopeWithoutRestart()
        {
            var machine = new HubMusicStateMachine();
            machine.SetTargetActive(true);
            machine.Step(1.20f, 120f, 0f, false);

            // Fade down halfway (0.45 / 0.90 -> 0.5)
            machine.SetTargetActive(false);
            Assert.That(machine.Step(0.45f, 120f, 20f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.50f).Within(0.0001f));

            // Re-enter Hub: switches back to FadingIn keeping envelope 0.5, no StartFromBeginning
            machine.SetTargetActive(true);
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingIn));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.50f).Within(0.0001f));

            // Advances using EnterHubFadeInSeconds (1.20s): 0.5 + 0.3 / 1.2 = 0.75
            Assert.That(machine.Step(0.30f, 120f, 20.30f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingIn));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.75f).Within(0.0001f));

            // Reaches 1.0 -> Playing without ever re-triggering StartFromBeginning
            Assert.That(machine.Step(0.30f, 120f, 20.60f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Playing));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void NaNInfinityAndNegativeInputs_AreSafelySanitized()
        {
            var machine = new HubMusicStateMachine();
            machine.SetTargetActive(true);

            // Non-finite or negative clip lengths must not start playback
            Assert.That(machine.Step(0.5f, float.NaN, 0f, false), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Step(0.5f, float.PositiveInfinity, 0f, false), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Step(0.5f, -10f, 0f, false), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Stopped));

            // Start with invalid dt/playTime -> treated as 0f, envelope stays finite at 0
            Assert.That(machine.Step(float.NaN, 120f, float.NegativeInfinity, false), Is.EqualTo(HubMusicTickCommand.StartFromBeginning));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingIn));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));

            // Step with Infinity / negative dt must not produce NaN or jump backwards
            Assert.That(machine.Step(float.PositiveInfinity, 120f, float.NaN, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Step(-5f, 120f, -2f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(SimMath.IsFinite(machine.FadeEnvelope01), Is.True);
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));

            // Direct mutation of Config with invalid values still stays safe in Step & Volume
            machine.Config.BaseHubMusicVolume = float.NaN;
            machine.Config.EnterHubFadeInSeconds = float.NegativeInfinity;
            machine.Config.LeaveHubFadeOutSeconds = float.NaN;
            // Advance envelope to 0.5 (using original 1.2s fade-in duration), then leave Hub;
            // NaN LeaveHubFadeOutSeconds falls back to DefaultLeaveHubFadeOutSeconds (0.90s).
            Assert.That(machine.Step(0.60f, 120f, 1f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.50f).Within(0.0001f));
            machine.SetTargetActive(false);
            Assert.That(machine.Step(0.225f, 120f, 1.225f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingOutToStop));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(SimMath.IsFinite(machine.FadeEnvelope01), Is.True);
            Assert.That(SimMath.IsFinite(machine.ComputeEffectiveSourceVolume(AudioSettingsState.CreateDefault())), Is.True);
        }

        [Test]
        public void ComputeEffectiveSourceVolume_AppliesMusicGainAndMute_WithoutDoubleScalingMasterVolume()
        {
            var machine = new HubMusicStateMachine();
            machine.SetTargetActive(true);
            machine.Step(1.20f, 120f, 0f, false);
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(1f).Within(0.0001f));

            const float baseVol = HubMusicConfig.DefaultBaseHubMusicVolume;

            // Null settings defaults to musicGain = 1.0
            Assert.That(machine.ComputeEffectiveSourceVolume(null), Is.EqualTo(baseVol).Within(0.0001f));

            // MusicVolume 0 / 0.5 / 1.0
            var settings = AudioSettingsState.CreateDefault();
            settings.MusicVolume = 0f;
            Assert.That(machine.ComputeEffectiveSourceVolume(settings), Is.EqualTo(0f).Within(0.0001f));

            settings.MusicVolume = 0.5f;
            Assert.That(machine.ComputeEffectiveSourceVolume(settings), Is.EqualTo(baseVol * 0.5f).Within(0.0001f));

            settings.MusicVolume = 1.0f;
            Assert.That(machine.ComputeEffectiveSourceVolume(settings), Is.EqualTo(baseVol).Within(0.0001f));

            // Muted == true yields strictly 0f regardless of MusicVolume
            settings.Muted = true;
            Assert.That(machine.ComputeEffectiveSourceVolume(settings), Is.EqualTo(0f).Within(0.0001f));

            // MasterVolume = 0.25f and MuteInBackground = true must NOT double-scale source volume
            settings.Muted = false;
            settings.MasterVolume = 0.25f;
            settings.MuteInBackground = true;
            settings.MusicVolume = 1.0f;
            Assert.That(machine.ComputeEffectiveSourceVolume(settings), Is.EqualTo(baseVol).Within(0.0001f));

            // Envelope scaling during fade
            machine.SetTargetActive(false);
            machine.Step(0.45f, 120f, 5f, true); // envelope = 0.5
            settings.MusicVolume = 0.5f;
            Assert.That(machine.ComputeEffectiveSourceVolume(settings), Is.EqualTo(baseVol * 0.5f * 0.5f).Within(0.0001f));
        }

        [Test]
        public void ShortClipAndZeroPauseOrZeroFadeDurations_TransitionCleanly()
        {
            // Very short clip clamps effective tail fade to half the clip length
            var cfg = new HubMusicConfig
            {
                EnterHubFadeInSeconds = 0f,
                LoopTailFadeOutSeconds = 5.0f,
                LoopPauseSeconds = 0f,
                LoopRestartFadeInSeconds = 0f
            };
            var machine = new HubMusicStateMachine(cfg);
            machine.SetTargetActive(true);

            // Instant fade-in when EnterHubFadeInSeconds == 0
            Assert.That(machine.Step(0f, 1.0f, 0f, false), Is.EqualTo(HubMusicTickCommand.StartFromBeginning));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Playing));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(1f).Within(0.0001f));

            // effectiveTailFade = min(5.0, 0.5) = 0.5 -> at playTime 0.5 enters tail fade and applies dt 0.25 -> 0.5
            Assert.That(machine.Step(0.25f, 1.0f, 0.5f, true), Is.EqualTo(HubMusicTickCommand.None));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.LoopTailFadingOut));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0.50f).Within(0.0001f));

            // Finishing tail with LoopPauseSeconds == 0 immediately restarts (instant fade-in)
            Assert.That(machine.Step(0.25f, 1.0f, 0.75f, true), Is.EqualTo(HubMusicTickCommand.StartFromBeginning));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Playing));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(1f).Within(0.0001f));

            // ResetToStopped clears everything
            machine.ResetToStopped();
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Stopped));
            Assert.That(machine.TargetActive, Is.False);
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(machine.LoopPauseRemainingSeconds, Is.EqualTo(0f).Within(0.0001f));

            // Very short clip fading in with non-zero EnterHubFadeInSeconds still transitions cleanly to tail fade
            var shortCfg = new HubMusicConfig
            {
                EnterHubFadeInSeconds = 2.0f,
                LoopTailFadeOutSeconds = 5.0f,
                LoopPauseSeconds = 1.0f
            };
            var shortMachine = new HubMusicStateMachine(shortCfg);
            shortMachine.SetTargetActive(true);
            Assert.That(shortMachine.Step(0.2f, 0.6f, 0f, false), Is.EqualTo(HubMusicTickCommand.StartFromBeginning));
            Assert.That(shortMachine.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingIn));
            Assert.That(shortMachine.Step(0.1f, 0.6f, 0.35f, true), Is.EqualTo(HubMusicTickCommand.StopPlayback));
            Assert.That(shortMachine.Phase, Is.EqualTo(HubMusicPlaybackPhase.LoopPause));
            Assert.That(shortMachine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void UnexpectedStopWhilePlaying_EntersLoopPauseOrRestartsImmediately()
        {
            var machine = new HubMusicStateMachine();
            machine.SetTargetActive(true);
            machine.Step(1.20f, 120f, 0f, false);
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.Playing));

            // Source unexpectedly reports not playing -> LoopPause with StopPlayback
            Assert.That(machine.Step(0.1f, 120f, 50f, false), Is.EqualTo(HubMusicTickCommand.StopPlayback));
            Assert.That(machine.Phase, Is.EqualTo(HubMusicPlaybackPhase.LoopPause));
            Assert.That(machine.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(machine.LoopPauseRemainingSeconds, Is.EqualTo(HubMusicConfig.DefaultLoopPauseSeconds).Within(0.0001f));

            // With LoopPauseSeconds == 0, unexpected stop immediately restarts
            var zeroPause = new HubMusicConfig { LoopPauseSeconds = 0f, EnterHubFadeInSeconds = 0f, LoopRestartFadeInSeconds = 1.0f };
            var instantRestart = new HubMusicStateMachine(zeroPause);
            instantRestart.SetTargetActive(true);
            instantRestart.Step(0f, 120f, 0f, false);
            Assert.That(instantRestart.Step(0.1f, 120f, 120f, false), Is.EqualTo(HubMusicTickCommand.StartFromBeginning));
            Assert.That(instantRestart.Phase, Is.EqualTo(HubMusicPlaybackPhase.FadingIn));
            Assert.That(instantRestart.FadeEnvelope01, Is.EqualTo(0f).Within(0.0001f));
        }
    }
}
