using UnityEngine;
using UnityEngine.Audio;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Snapshot of applied global audio gains and AudioMixer dB levels from <see cref="AudioSettingsApplier"/>.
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
            : this(
                masterVolume,
                effectsVolume,
                ambientVolume,
                musicVolume,
                uiVolume,
                muted,
                muteInBackground,
                isApplicationFocused,
                AudioMixerRoutingRules.LinearGainToDecibels((muted || (muteInBackground && !isApplicationFocused)) ? 0f : effectsVolume),
                AudioMixerRoutingRules.LinearGainToDecibels((muted || (muteInBackground && !isApplicationFocused)) ? 0f : ambientVolume),
                AudioMixerRoutingRules.LinearGainToDecibels((muted || (muteInBackground && !isApplicationFocused)) ? 0f : musicVolume),
                AudioMixerRoutingRules.LinearGainToDecibels((muted || (muteInBackground && !isApplicationFocused)) ? 0f : uiVolume),
                mixerApplied: false)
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
            bool isApplicationFocused,
            float effectsVolumeDb,
            float ambientVolumeDb,
            float musicVolumeDb,
            float uiVolumeDb,
            bool mixerApplied)
        {
            MasterVolume = masterVolume;
            EffectsVolume = effectsVolume;
            AmbientVolume = ambientVolume;
            MusicVolume = musicVolume;
            UiVolume = uiVolume;
            Muted = muted;
            MuteInBackground = muteInBackground;
            IsApplicationFocused = isApplicationFocused;
            EffectsVolumeDb = effectsVolumeDb;
            AmbientVolumeDb = ambientVolumeDb;
            MusicVolumeDb = musicVolumeDb;
            UiVolumeDb = uiVolumeDb;
            MixerApplied = mixerApplied;
        }

        public float MasterVolume { get; }
        public float EffectsVolume { get; }
        public float AmbientVolume { get; }
        public float MusicVolume { get; }
        public float UiVolume { get; }
        public bool Muted { get; }
        public bool MuteInBackground { get; }
        public bool IsApplicationFocused { get; }
        public float EffectsVolumeDb { get; }
        public float AmbientVolumeDb { get; }
        public float MusicVolumeDb { get; }
        public float UiVolumeDb { get; }
        public bool MixerApplied { get; }
        public bool EffectivelySilenced => Muted || (MuteInBackground && !IsApplicationFocused);
        public float EffectiveMasterGain => EffectivelySilenced ? 0f : MasterVolume;
        public float EffectiveEffectsGain => EffectivelySilenced ? 0f : EffectsVolume;
        public float EffectiveAmbientGain => EffectivelySilenced ? 0f : AmbientVolume;
        public float EffectiveMusicGain => EffectivelySilenced ? 0f : MusicVolume;
        public float EffectiveUiGain => EffectivelySilenced ? 0f : UiVolume;
    }

    /// <summary>
    /// Stateless Unity audio settings applier (BUG-055 + Issue #35 + AudioMixer Single Source of Truth).
    /// Applies Master volume immediately to <see cref="AudioListener.volume"/> (respecting Mute &amp; MuteInBackground)
    /// and applies the 4 sub-channel attenuation parameters directly to <c>ZSE_MasterMixer</c>.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public static class AudioSettingsApplier
    {
        public static AudioMixer LoadMasterMixer()
        {
            ZseGameApp app = ZseGameApp.Instance;
            if (app != null && app.MasterMixer != null)
            {
                return app.MasterMixer;
            }

            return Resources.Load<AudioMixer>(AudioMixerRoutingRules.MasterMixerResourcePath);
        }

        public static AudioMixerGroup FindMixerGroup(AudioMixer mixer, string groupName)
        {
            if (mixer == null || string.IsNullOrWhiteSpace(groupName))
            {
                return null;
            }

            AudioMixerGroup[] matches = mixer.FindMatchingGroups(groupName);
            if (matches == null || matches.Length == 0)
            {
                return null;
            }

            for (int i = 0; i < matches.Length; i++)
            {
                if (matches[i] != null && string.Equals(matches[i].name, groupName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return matches[i];
                }
            }

            return matches[0];
        }

        public static AudioMixerGroup ResolveMixerGroup(string groupName, AudioMixer mixerOverride = null)
        {
            AudioMixer mixer = mixerOverride != null ? mixerOverride : LoadMasterMixer();
            return FindMixerGroup(mixer, groupName);
        }

        public static AudioApplyOutcome Apply(GameSettingsState settings)
        {
            return Apply(settings, Application.isFocused, mixerOverride: null);
        }

        public static AudioApplyOutcome Apply(GameSettingsState settings, bool isApplicationFocused)
        {
            return Apply(settings, isApplicationFocused, mixerOverride: null);
        }

        public static AudioApplyOutcome Apply(GameSettingsState settings, bool isApplicationFocused, AudioMixer mixerOverride)
        {
            GameSettingsState normalized = settings != null ? settings.Clone() : GameSettingsState.CreateDefault();
            normalized.Normalize();

            AudioSettingsState audio = normalized.Audio ?? AudioSettingsState.CreateDefault();
            bool silenced = audio.Muted || (audio.MuteInBackground && !isApplicationFocused);
            float effectiveMaster = silenced ? 0f : audio.MasterVolume;
            float effectiveEffects = silenced ? 0f : audio.EffectsVolume;
            float effectiveAmbient = silenced ? 0f : audio.AmbientVolume;
            float effectiveMusic = silenced ? 0f : audio.MusicVolume;
            float effectiveUi = silenced ? 0f : audio.UiVolume;

            float effectsDb = AudioMixerRoutingRules.LinearGainToDecibels(effectiveEffects);
            float ambientDb = AudioMixerRoutingRules.LinearGainToDecibels(effectiveAmbient);
            float musicDb = AudioMixerRoutingRules.LinearGainToDecibels(effectiveMusic);
            float uiDb = AudioMixerRoutingRules.LinearGainToDecibels(effectiveUi);

            AudioListener.volume = effectiveMaster;

            AudioMixer mixer = mixerOverride != null ? mixerOverride : LoadMasterMixer();
            bool mixerApplied = false;
            if (mixer != null)
            {
                bool okEffects = mixer.SetFloat(AudioMixerRoutingRules.EffectsVolumeParam, effectsDb);
                bool okAmbient = mixer.SetFloat(AudioMixerRoutingRules.AmbientVolumeParam, ambientDb);
                bool okMusic = mixer.SetFloat(AudioMixerRoutingRules.MusicVolumeParam, musicDb);
                bool okUi = mixer.SetFloat(AudioMixerRoutingRules.UiVolumeParam, uiDb);
                mixerApplied = okEffects && okAmbient && okMusic && okUi;
            }

            return new AudioApplyOutcome(
                audio.MasterVolume,
                audio.EffectsVolume,
                audio.AmbientVolume,
                audio.MusicVolume,
                audio.UiVolume,
                audio.Muted,
                audio.MuteInBackground,
                isApplicationFocused,
                effectsDb,
                ambientDb,
                musicDb,
                uiDb,
                mixerApplied);
        }
    }
}
