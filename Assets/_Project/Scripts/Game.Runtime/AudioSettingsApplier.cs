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
        {
            MasterVolume = masterVolume;
            EffectsVolume = effectsVolume;
            MusicVolume = musicVolume;
            Muted = muted;
        }

        public float MasterVolume { get; }
        public float EffectsVolume { get; }
        public float MusicVolume { get; }
        public bool Muted { get; }
        public float EffectiveMasterGain => Muted ? 0f : MasterVolume;
        public float EffectiveEffectsGain => Muted ? 0f : EffectsVolume;
        public float EffectiveMusicGain => Muted ? 0f : MusicVolume;
    }

    /// <summary>
    /// Stateless Unity audio settings applier (BUG-055).
    /// Applies Master volume immediately to <see cref="AudioListener.volume"/> and exposes
    /// normalized channel gains for <see cref="ZseProceduralAudio"/> and future music tracks.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public static class AudioSettingsApplier
    {
        public static AudioApplyOutcome Apply(GameSettingsState settings)
        {
            GameSettingsState normalized = settings != null ? settings.Clone() : GameSettingsState.CreateDefault();
            normalized.Normalize();

            AudioSettingsState audio = normalized.Audio ?? AudioSettingsState.CreateDefault();
            var outcome = new AudioApplyOutcome(
                audio.MasterVolume,
                audio.EffectsVolume,
                audio.MusicVolume,
                audio.Muted);

            AudioListener.volume = outcome.EffectiveMasterGain;
            return outcome;
        }
    }
}
