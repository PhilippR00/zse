using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Snapshot of applied global audio gains from <see cref="AudioSettingsApplier"/>.
    /// </summary>
    public readonly struct AudioApplyOutcome
    {
        public AudioApplyOutcome(float masterVolume, float effectsVolume, float musicVolume, bool muted)
            : this(masterVolume, effectsVolume, effectsVolume, musicVolume, 1.0f, muted, muteInBackground: false, isApplicationFocused: true)
        {
        }

        public AudioApplyOutcome(
            float masterVolume,
            float effectsVolume,
            float ambientVolume,
            float musicVolume,
            float uiVolume,
            bool muted,
            bool muteInBackground,
            bool isApplicationFocused)
        {
            MasterVolume = masterVolume;
            EffectsVolume = effectsVolume;
            AmbientVolume = ambientVolume;
            MusicVolume = musicVolume;
            UiVolume = uiVolume;
            Muted = muted;
            MuteInBackground = muteInBackground;
            IsApplicationFocused = isApplicationFocused;
        }

        public float MasterVolume { get; }
        public float EffectsVolume { get; }
        public float AmbientVolume { get; }
        public float MusicVolume { get; }
        public float UiVolume { get; }
        public bool Muted { get; }
        public bool MuteInBackground { get; }
        public bool IsApplicationFocused { get; }
        public bool EffectivelySilenced => Muted || (MuteInBackground && !IsApplicationFocused);
        public float EffectiveMasterGain => EffectivelySilenced ? 0f : MasterVolume;
        public float EffectiveEffectsGain => EffectivelySilenced ? 0f : EffectsVolume;
        public float EffectiveAmbientGain => EffectivelySilenced ? 0f : AmbientVolume;
        public float EffectiveMusicGain => EffectivelySilenced ? 0f : MusicVolume;
        public float EffectiveUiGain => EffectivelySilenced ? 0f : UiVolume;
    }

    /// <summary>
    /// Stateless Unity audio settings applier (BUG-055 + Issue #35).
    /// Applies Master volume immediately to <see cref="AudioListener.volume"/> (respecting Mute &amp; MuteInBackground)
    /// and exposes normalized channel gains for <see cref="ZseProceduralAudio"/> and UI feedback.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public static class AudioSettingsApplier
    {
        public static AudioApplyOutcome Apply(GameSettingsState settings)
        {
            return Apply(settings, Application.isFocused);
        }

        public static AudioApplyOutcome Apply(GameSettingsState settings, bool isApplicationFocused)
        {
            GameSettingsState normalized = settings != null ? settings.Clone() : GameSettingsState.CreateDefault();
            normalized.Normalize();

            AudioSettingsState audio = normalized.Audio ?? AudioSettingsState.CreateDefault();
            var outcome = new AudioApplyOutcome(
                audio.MasterVolume,
                audio.EffectsVolume,
                audio.AmbientVolume,
                audio.MusicVolume,
                audio.UiVolume,
                audio.Muted,
                audio.MuteInBackground,
                isApplicationFocused);

            AudioListener.volume = outcome.EffectiveMasterGain;
            return outcome;
        }
    }
}
