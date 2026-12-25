using System;

namespace ZSE.Core.Simulation
{
    public enum HubMusicPlaybackPhase
    {
        Stopped = 0,
        FadingIn = 1,
        Playing = 2,
        LoopTailFadingOut = 3,
        LoopPause = 4,
        FadingOutToStop = 5
    }

    public enum HubMusicTickCommand
    {
        None = 0,
        StartFromBeginning = 1,
        StopPlayback = 2
    }

    /// <summary>
    /// Tuning parameters for the click-free Hub bunker soundtrack loop and scene transitions.
    /// Pure deterministic C# with zero UnityEngine references.
    /// </summary>
    public sealed class HubMusicConfig
    {
        public const string DefaultHubSceneName = "Hub_Bunker";
        public const float DefaultBaseHubMusicVolume = 0.42f;
        public const float DefaultEnterHubFadeInSeconds = 1.20f;
        public const float DefaultLeaveHubFadeOutSeconds = 0.90f;
        public const float DefaultLoopTailFadeOutSeconds = 2.50f;
        public const float DefaultLoopPauseSeconds = 1.50f;
        public const float DefaultLoopRestartFadeInSeconds = 1.00f;

        public float BaseHubMusicVolume { get; set; } = DefaultBaseHubMusicVolume;
        public float EnterHubFadeInSeconds { get; set; } = DefaultEnterHubFadeInSeconds;
        public float LeaveHubFadeOutSeconds { get; set; } = DefaultLeaveHubFadeOutSeconds;
        public float LoopTailFadeOutSeconds { get; set; } = DefaultLoopTailFadeOutSeconds;
        public float LoopPauseSeconds { get; set; } = DefaultLoopPauseSeconds;
        public float LoopRestartFadeInSeconds { get; set; } = DefaultLoopRestartFadeInSeconds;

        public static HubMusicConfig CreateDefault()
        {
            return new HubMusicConfig();
        }

        public HubMusicConfig Clone()
        {
            var copy = new HubMusicConfig
            {
                BaseHubMusicVolume = BaseHubMusicVolume,
                EnterHubFadeInSeconds = EnterHubFadeInSeconds,
                LeaveHubFadeOutSeconds = LeaveHubFadeOutSeconds,
                LoopTailFadeOutSeconds = LoopTailFadeOutSeconds,
                LoopPauseSeconds = LoopPauseSeconds,
                LoopRestartFadeInSeconds = LoopRestartFadeInSeconds
            };
            copy.Normalize();
            return copy;
        }

        public void Normalize()
        {
            BaseHubMusicVolume = SimMath.ClampFinite(BaseHubMusicVolume, 0f, 1f, DefaultBaseHubMusicVolume);
            EnterHubFadeInSeconds = SanitizeNonNegative(EnterHubFadeInSeconds, DefaultEnterHubFadeInSeconds);
            LeaveHubFadeOutSeconds = SanitizeNonNegative(LeaveHubFadeOutSeconds, DefaultLeaveHubFadeOutSeconds);
            LoopTailFadeOutSeconds = SanitizeNonNegative(LoopTailFadeOutSeconds, DefaultLoopTailFadeOutSeconds);
            LoopPauseSeconds = SanitizeNonNegative(LoopPauseSeconds, DefaultLoopPauseSeconds);
            LoopRestartFadeInSeconds = SanitizeNonNegative(LoopRestartFadeInSeconds, DefaultLoopRestartFadeInSeconds);
        }

        internal static float SanitizeNonNegative(float value, float fallback)
        {
            if (!SimMath.IsFinite(value))
            {
                return fallback;
            }

            return value < 0f ? 0f : value;
        }
    }

    /// <summary>
    /// Deterministic state machine managing Hub soundtrack fade-in, click-free tail fade-out,
    /// inter-loop silence pause, restart fade-in, and smooth exit/re-entry transitions.
    /// Zero UnityEngine references and zero mutable/object static fields (UAL0010/UAL0013 safe).
    /// </summary>
    public sealed class HubMusicStateMachine
    {
        private const float CompletionEpsilon = 1e-6f;
        private float _currentFadeInDuration;

        public HubMusicStateMachine(HubMusicConfig config = null)
        {
            Config = config != null ? config.Clone() : HubMusicConfig.CreateDefault();
            _currentFadeInDuration = Config.EnterHubFadeInSeconds;
        }

        public HubMusicConfig Config { get; }
        public HubMusicPlaybackPhase Phase { get; private set; } = HubMusicPlaybackPhase.Stopped;
        public float FadeEnvelope01 { get; private set; }
        public float LoopPauseRemainingSeconds { get; private set; }
        public bool TargetActive { get; private set; }

        public static bool IsHubMusicScene(string sceneName, string configuredHubSceneName = HubMusicConfig.DefaultHubSceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName))
            {
                return false;
            }

            string expected = string.IsNullOrWhiteSpace(configuredHubSceneName)
                ? HubMusicConfig.DefaultHubSceneName
                : configuredHubSceneName.Trim();

            return string.Equals(sceneName.Trim(), expected, StringComparison.OrdinalIgnoreCase);
        }

        public void SetTargetActive(bool shouldPlayInHub)
        {
            TargetActive = shouldPlayInHub;

            if (shouldPlayInHub)
            {
                if (Phase == HubMusicPlaybackPhase.FadingOutToStop)
                {
                    Phase = HubMusicPlaybackPhase.FadingIn;
                    _currentFadeInDuration = HubMusicConfig.SanitizeNonNegative(
                        Config.EnterHubFadeInSeconds,
                        HubMusicConfig.DefaultEnterHubFadeInSeconds);
                }

                return;
            }

            switch (Phase)
            {
                case HubMusicPlaybackPhase.LoopPause:
                    Phase = HubMusicPlaybackPhase.Stopped;
                    FadeEnvelope01 = 0f;
                    LoopPauseRemainingSeconds = 0f;
                    break;
                case HubMusicPlaybackPhase.FadingIn:
                case HubMusicPlaybackPhase.Playing:
                case HubMusicPlaybackPhase.LoopTailFadingOut:
                    Phase = HubMusicPlaybackPhase.FadingOutToStop;
                    break;
            }
        }

        public void ResetToStopped()
        {
            Phase = HubMusicPlaybackPhase.Stopped;
            FadeEnvelope01 = 0f;
            LoopPauseRemainingSeconds = 0f;
            TargetActive = false;
            _currentFadeInDuration = HubMusicConfig.SanitizeNonNegative(
                Config.EnterHubFadeInSeconds,
                HubMusicConfig.DefaultEnterHubFadeInSeconds);
        }

        public HubMusicTickCommand Step(
            float unscaledDeltaSeconds,
            float clipLengthSeconds,
            float playbackTimeSeconds,
            bool isSourcePlaying)
        {
            float dt = SanitizePositiveOrZero(unscaledDeltaSeconds);
            float clipLen = SanitizePositiveOrZero(clipLengthSeconds);
            float playTime = SanitizePositiveOrZero(playbackTimeSeconds);

            switch (Phase)
            {
                case HubMusicPlaybackPhase.Stopped:
                    if (TargetActive && clipLen > 0f)
                    {
                        _currentFadeInDuration = HubMusicConfig.SanitizeNonNegative(
                            Config.EnterHubFadeInSeconds,
                            HubMusicConfig.DefaultEnterHubFadeInSeconds);
                        FadeEnvelope01 = 0f;
                        LoopPauseRemainingSeconds = 0f;
                        Phase = HubMusicPlaybackPhase.FadingIn;
                        AdvanceFadeIn(dt);
                        return HubMusicTickCommand.StartFromBeginning;
                    }

                    return HubMusicTickCommand.None;

                case HubMusicPlaybackPhase.FadingIn:
                    AdvanceFadeIn(dt);
                    if (clipLen <= 0f)
                    {
                        return HubMusicTickCommand.None;
                    }

                    if (Phase == HubMusicPlaybackPhase.Playing)
                    {
                        return EvaluatePlayingEndOrTail(dt, clipLen, playTime, isSourcePlaying);
                    }

                    if (playTime >= clipLen)
                    {
                        return EnterLoopPauseOrRestart(clipLen);
                    }

                    float fadeInTail = ComputeEffectiveTailFade(clipLen);
                    if (clipLen - playTime <= fadeInTail)
                    {
                        Phase = HubMusicPlaybackPhase.LoopTailFadingOut;
                        return StepTailFadeOut(dt, clipLen, playTime, isSourcePlaying, fadeInTail);
                    }

                    return HubMusicTickCommand.None;

                case HubMusicPlaybackPhase.Playing:
                    if (clipLen <= 0f)
                    {
                        return HubMusicTickCommand.None;
                    }

                    return EvaluatePlayingEndOrTail(dt, clipLen, playTime, isSourcePlaying);

                case HubMusicPlaybackPhase.LoopTailFadingOut:
                    return StepTailFadeOut(dt, clipLen, playTime, isSourcePlaying, ComputeEffectiveTailFade(clipLen));

                case HubMusicPlaybackPhase.LoopPause:
                    FadeEnvelope01 = 0f;
                    LoopPauseRemainingSeconds = Math.Max(0f, LoopPauseRemainingSeconds - dt);
                    if (LoopPauseRemainingSeconds <= CompletionEpsilon)
                    {
                        LoopPauseRemainingSeconds = 0f;
                        if (TargetActive && clipLen > 0f)
                        {
                            return StartLoopRestart();
                        }

                        Phase = HubMusicPlaybackPhase.Stopped;
                    }

                    return HubMusicTickCommand.None;

                case HubMusicPlaybackPhase.FadingOutToStop:
                    float fadeOutDuration = HubMusicConfig.SanitizeNonNegative(
                        Config.LeaveHubFadeOutSeconds,
                        HubMusicConfig.DefaultLeaveHubFadeOutSeconds);
                    if (fadeOutDuration <= 0f)
                    {
                        FadeEnvelope01 = 0f;
                    }
                    else
                    {
                        FadeEnvelope01 = Math.Clamp(FadeEnvelope01 - (dt / fadeOutDuration), 0f, 1f);
                    }

                    if (FadeEnvelope01 <= CompletionEpsilon)
                    {
                        FadeEnvelope01 = 0f;
                        LoopPauseRemainingSeconds = 0f;
                        Phase = HubMusicPlaybackPhase.Stopped;
                        return HubMusicTickCommand.StopPlayback;
                    }

                    return HubMusicTickCommand.None;

                default:
                    ResetToStopped();
                    return HubMusicTickCommand.StopPlayback;
            }
        }

        public float ComputeEffectiveSourceVolume(AudioSettingsState audioSettings)
        {
            return ComputeEffectiveSourceVolume(audioSettings, isRoutedToMixer: false);
        }

        public float ComputeEffectiveSourceVolume(AudioSettingsState audioSettings, bool isRoutedToMixer)
        {
            float baseVolume = SimMath.ClampFinite(
                Config.BaseHubMusicVolume,
                0f,
                1f,
                HubMusicConfig.DefaultBaseHubMusicVolume);
            float musicGain = audioSettings != null
                ? SimMath.ClampFinite(audioSettings.EffectiveMusicGain, 0f, 1f, 1f)
                : 1f;
            float envelope = SimMath.ClampFinite(FadeEnvelope01, 0f, 1f, 0f);
            return AudioMixerRoutingRules.ComputeSourceVolume(baseVolume * envelope, musicGain, isRoutedToMixer);
        }

        private void AdvanceFadeIn(float dt)
        {
            float duration = HubMusicConfig.SanitizeNonNegative(
                _currentFadeInDuration,
                HubMusicConfig.DefaultEnterHubFadeInSeconds);
            if (duration <= 0f)
            {
                FadeEnvelope01 = 1f;
                Phase = HubMusicPlaybackPhase.Playing;
                return;
            }

            FadeEnvelope01 = Math.Clamp(FadeEnvelope01 + (dt / duration), 0f, 1f);
            if (FadeEnvelope01 >= 1f - CompletionEpsilon)
            {
                FadeEnvelope01 = 1f;
                Phase = HubMusicPlaybackPhase.Playing;
            }
        }

        private HubMusicTickCommand EvaluatePlayingEndOrTail(
            float dt,
            float clipLen,
            float playTime,
            bool isSourcePlaying)
        {
            if (!isSourcePlaying)
            {
                return EnterLoopPauseOrRestart(clipLen);
            }

            float effectiveTailFade = ComputeEffectiveTailFade(clipLen);
            float remaining = clipLen - playTime;
            if (remaining <= effectiveTailFade)
            {
                Phase = HubMusicPlaybackPhase.LoopTailFadingOut;
                return StepTailFadeOut(dt, clipLen, playTime, isSourcePlaying, effectiveTailFade);
            }

            return HubMusicTickCommand.None;
        }

        private HubMusicTickCommand StepTailFadeOut(
            float dt,
            float clipLen,
            float playTime,
            bool isSourcePlaying,
            float effectiveTailFade)
        {
            if (effectiveTailFade <= 0f)
            {
                FadeEnvelope01 = 0f;
            }
            else
            {
                FadeEnvelope01 = Math.Clamp(FadeEnvelope01 - (dt / effectiveTailFade), 0f, 1f);
            }

            bool clipEnded = !isSourcePlaying || (clipLen > 0f && playTime >= clipLen);
            if (clipEnded || FadeEnvelope01 <= CompletionEpsilon)
            {
                return EnterLoopPauseOrRestart(clipLen);
            }

            return HubMusicTickCommand.None;
        }

        private HubMusicTickCommand EnterLoopPauseOrRestart(float clipLen)
        {
            FadeEnvelope01 = 0f;
            float pauseSeconds = HubMusicConfig.SanitizeNonNegative(
                Config.LoopPauseSeconds,
                HubMusicConfig.DefaultLoopPauseSeconds);
            if (pauseSeconds > 0f)
            {
                LoopPauseRemainingSeconds = pauseSeconds;
                Phase = HubMusicPlaybackPhase.LoopPause;
                return HubMusicTickCommand.StopPlayback;
            }

            LoopPauseRemainingSeconds = 0f;
            if (TargetActive && clipLen > 0f)
            {
                return StartLoopRestart();
            }

            Phase = HubMusicPlaybackPhase.Stopped;
            return HubMusicTickCommand.StopPlayback;
        }

        private HubMusicTickCommand StartLoopRestart()
        {
            _currentFadeInDuration = HubMusicConfig.SanitizeNonNegative(
                Config.LoopRestartFadeInSeconds,
                HubMusicConfig.DefaultLoopRestartFadeInSeconds);
            LoopPauseRemainingSeconds = 0f;

            if (_currentFadeInDuration <= 0f)
            {
                FadeEnvelope01 = 1f;
                Phase = HubMusicPlaybackPhase.Playing;
            }
            else
            {
                FadeEnvelope01 = 0f;
                Phase = HubMusicPlaybackPhase.FadingIn;
            }

            return HubMusicTickCommand.StartFromBeginning;
        }

        private float ComputeEffectiveTailFade(float clipLen)
        {
            if (clipLen <= 0f)
            {
                return 0f;
            }

            float configuredTail = HubMusicConfig.SanitizeNonNegative(
                Config.LoopTailFadeOutSeconds,
                HubMusicConfig.DefaultLoopTailFadeOutSeconds);
            return Math.Min(configuredTail, clipLen * 0.5f);
        }

        private static float SanitizePositiveOrZero(float value)
        {
            if (!SimMath.IsFinite(value) || value <= 0f)
            {
                return 0f;
            }

            return value;
        }
    }
}
