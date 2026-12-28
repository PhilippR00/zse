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

    /// <summary>
    /// Pure-C# combat gunshot-vs-impact volume hierarchy and leading-silence onset detection rules.
    /// Zero UnityEngine references and zero static mutable or reference fields (UAL0010-UAL0013 safe).
    /// </summary>
    public static class CombatAudioMixingRules
    {
        public const float KillConfirmVolume = 0.24f;
        public const float DefaultOnsetPeakRatioThreshold = 0.10f;
        public const float DefaultOnsetPreRollSeconds = 0.004f;
        public const float DefaultMaxOnsetTrimSeconds = 0.160f;
        public const float MinClipPeakForOnsetTrim = 0.05f;
        public const float MinRemainingClipDurationSeconds = 0.05f;

        /// <summary>
        /// Returns the local 2D playback gain [0..1] for player firearm shots.
        /// Suppressed shots remain noticeably quieter than their unsuppressed counterpart
        /// while staying strictly louder than every firearm impact and kill-confirm cue.
        /// </summary>
        public static float ResolveFirearmShotVolume(string weaponId, bool isSuppressed)
        {
            if (isSuppressed)
            {
                switch (weaponId)
                {
                    case "gun_smg_9mm": return 0.60f;
                    case "gun_carbine_556": return 0.64f;
                    case "gun_dmr_sks": return 0.66f;
                    case "gun_shotgun_12g": return 0.66f;
                    case "gun_sniper_308": return 0.68f;
                    default: return 0.58f;
                }
            }

            switch (weaponId)
            {
                case "gun_smg_9mm": return 0.78f;
                case "gun_carbine_556": return 0.88f;
                case "gun_dmr_sks": return 0.92f;
                case "gun_shotgun_12g": return 0.96f;
                case "gun_sniper_308": return 1.00f;
                default: return 0.82f;
            }
        }

        /// <summary>
        /// Subtle per-weapon pitch differentiation for suppressed shots so SMG/Rifle/Sniper
        /// suppressed reports retain distinct weapon character even on a shared baffled clip.
        /// </summary>
        public static void ResolveFirearmSuppressedPitchRange(string weaponId, out float minPitch, out float maxPitch)
        {
            switch (weaponId)
            {
                case "gun_smg_9mm":
                    minPitch = 1.03f;
                    maxPitch = 1.11f;
                    break;
                case "gun_carbine_556":
                    minPitch = 0.90f;
                    maxPitch = 0.96f;
                    break;
                case "gun_dmr_sks":
                    minPitch = 0.84f;
                    maxPitch = 0.90f;
                    break;
                case "gun_sniper_308":
                    minPitch = 0.76f;
                    maxPitch = 0.84f;
                    break;
                default:
                    minPitch = 0.96f;
                    maxPitch = 1.04f;
                    break;
            }
        }

        /// <summary>
        /// Returns the local 2D playback gain [0..1] for combat impact cues.
        /// Firearm impacts are ducked cleanly beneath even suppressed gunfire so impacts never
        /// mask the shot itself; melee impacts retain their full tactile weight.
        /// </summary>
        public static float ResolveCombatImpactVolume(
            CombatSurfaceType surface,
            CombatHitZone hitZone,
            bool isMelee,
            bool isKill)
        {
            if (surface == CombatSurfaceType.Flesh || surface == CombatSurfaceType.None)
            {
                if (hitZone == CombatHitZone.Head)
                {
                    if (isMelee)
                    {
                        return isKill ? 0.88f : 0.78f;
                    }

                    return isKill ? 0.46f : 0.40f;
                }

                return isMelee ? 0.58f : 0.28f;
            }

            if (isMelee)
            {
                switch (surface)
                {
                    case CombatSurfaceType.Metal: return 0.62f;
                    case CombatSurfaceType.Wood: return 0.58f;
                    case CombatSurfaceType.DirtFoliage: return 0.48f;
                    default: return 0.60f;
                }
            }

            switch (surface)
            {
                case CombatSurfaceType.Metal: return 0.30f;
                case CombatSurfaceType.Wood: return 0.26f;
                case CombatSurfaceType.DirtFoliage: return 0.22f;
                default: return 0.26f;
            }
        }

        /// <summary>
        /// Detects dead leading silence at the start of an interleaved PCM sample buffer and returns
        /// a safe AudioSource.time seek offset (in seconds) with a short pre-roll before the first transient.
        /// Returns 0 for silent, invalid, or already-tight buffers.
        /// </summary>
        public static float ComputeLeadingSilenceOffsetSeconds(
            float[] samples,
            int channels,
            int sampleRate,
            float peakRatioThreshold = DefaultOnsetPeakRatioThreshold,
            float preRollSeconds = DefaultOnsetPreRollSeconds,
            float maxTrimSeconds = DefaultMaxOnsetTrimSeconds)
        {
            if (samples == null || samples.Length == 0 || channels <= 0 || sampleRate <= 0)
            {
                return 0f;
            }

            int frameCount = samples.Length / channels;
            if (frameCount <= 0)
            {
                return 0f;
            }

            float durationSec = (float)frameCount / sampleRate;
            if (durationSec <= MinRemainingClipDurationSeconds)
            {
                return 0f;
            }

            float peak = 0f;
            for (int i = 0; i < frameCount * channels; i++)
            {
                float s = samples[i];
                if (!SimMath.IsFinite(s))
                {
                    continue;
                }

                float abs = Math.Abs(s);
                if (abs > peak)
                {
                    peak = abs;
                }
            }

            if (peak < MinClipPeakForOnsetTrim)
            {
                return 0f;
            }

            float clampedRatio = SimMath.ClampFinite(peakRatioThreshold, 0.01f, 0.90f, DefaultOnsetPeakRatioThreshold);
            float threshold = peak * clampedRatio;

            int onsetFrame = 0;
            for (int f = 0; f < frameCount; f++)
            {
                int baseIdx = f * channels;
                bool exceeded = false;
                for (int c = 0; c < channels; c++)
                {
                    float s = samples[baseIdx + c];
                    if (SimMath.IsFinite(s) && Math.Abs(s) >= threshold)
                    {
                        exceeded = true;
                        break;
                    }
                }

                if (exceeded)
                {
                    onsetFrame = f;
                    break;
                }
            }

            float safePreRoll = SimMath.ClampFinite(preRollSeconds, 0f, 0.05f, DefaultOnsetPreRollSeconds);
            float safeMaxTrim = SimMath.ClampFinite(maxTrimSeconds, 0f, durationSec - MinRemainingClipDurationSeconds, DefaultMaxOnsetTrimSeconds);
            int preRollFrames = (int)Math.Floor(safePreRoll * sampleRate);
            int trimFrames = Math.Max(0, onsetFrame - preRollFrames);
            float offsetSec = (float)trimFrames / sampleRate;
            return Math.Clamp(offsetSec, 0f, Math.Min(safeMaxTrim, durationSec - MinRemainingClipDurationSeconds));
        }
    }
}
