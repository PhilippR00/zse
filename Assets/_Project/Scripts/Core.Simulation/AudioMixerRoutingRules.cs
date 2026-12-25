using System;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Shared AudioMixer asset/parameter contract and pure linear-to-dB / source-volume routing rules.
    /// Zero UnityEngine references and zero static mutable or reference fields (UAL0010-UAL0013 safe).
    /// </summary>
    public static class AudioMixerRoutingRules
    {
        public const string MasterMixerResourcePath = "Audio/ZSE_MasterMixer";
        public const string MasterMixerAssetPath = "Assets/_Project/Resources/Audio/ZSE_MasterMixer.mixer";

        public const string MasterGroupName = "Master";
        public const string EffectsGroupName = "Effects";
        public const string AmbientGroupName = "Ambient";
        public const string MusicGroupName = "Music";
        public const string UiGroupName = "UI";

        public const string EffectsVolumeParam = "EffectsVolumeDb";
        public const string AmbientVolumeParam = "AmbientVolumeDb";
        public const string MusicVolumeParam = "MusicVolumeDb";
        public const string UiVolumeParam = "UiVolumeDb";

        public const float MinDecibels = -80f;
        public const float MaxDecibels = 0f;
        public const float SilenceLinearThreshold = 0.0001f;

        /// <summary>
        /// Converts a normalized linear gain [0..1] to AudioMixer attenuation decibels [-80..0].
        /// Non-finite values and gains at or below <see cref="SilenceLinearThreshold"/> map to -80 dB.
        /// </summary>
        public static float LinearGainToDecibels(float gain01)
        {
            if (!SimMath.IsFinite(gain01) || gain01 <= SilenceLinearThreshold)
            {
                return MinDecibels;
            }

            if (gain01 >= 1.0f)
            {
                return MaxDecibels;
            }

            return Math.Clamp((float)(20.0 * Math.Log10(gain01)), MinDecibels, MaxDecibels);
        }

        /// <summary>
        /// Converts AudioMixer attenuation decibels [-80..0] back to linear gain [0..1].
        /// Non-finite values and values at or below <see cref="MinDecibels"/> map to 0.
        /// </summary>
        public static float DecibelsToLinearGain(float db)
        {
            if (!SimMath.IsFinite(db) || db <= MinDecibels)
            {
                return 0f;
            }

            if (db >= MaxDecibels)
            {
                return 1f;
            }

            return Math.Clamp((float)Math.Pow(10.0, db / 20.0), 0f, 1f);
        }

        /// <summary>
        /// Computes the final AudioSource.volume value while enforcing Single Source of Truth:
        /// when routed through an AudioMixer group, channel gain is applied solely in the mixer
        /// and never multiplied onto the AudioSource a second time.
        /// </summary>
        public static float ComputeSourceVolume(float baseVolume, float channelGain01, bool isRoutedToMixer)
        {
            float clampedBase = SimMath.IsFinite(baseVolume)
                ? Math.Clamp(baseVolume, 0f, 1f)
                : 0f;

            if (isRoutedToMixer)
            {
                return clampedBase;
            }

            float clampedGain = SimMath.IsFinite(channelGain01)
                ? Math.Clamp(channelGain01, 0f, 1f)
                : 1f;

            return Math.Clamp(clampedBase * clampedGain, 0f, 1f);
        }
    }
}
