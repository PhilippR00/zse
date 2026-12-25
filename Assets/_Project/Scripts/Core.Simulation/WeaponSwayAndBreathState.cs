using System;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Output snapshot for a single simulation step of <see cref="WeaponSwayAndBreathState"/>.
    /// Zero UnityEngine references and zero static mutable/reference fields.
    /// </summary>
    public readonly struct WeaponSwayStepResult
    {
        public float YawOffsetDegrees { get; }
        public float PitchOffsetDegrees { get; }
        public float EffectiveAmplitudeDegrees { get; }
        public float BreathRatio01 { get; }
        public bool IsHoldingBreath { get; }
        public bool IsExhaustedRecovering { get; }
        public bool ShouldShowBreathHud { get; }
        public bool BreathHoldStartedThisStep { get; }
        public bool BreathHoldEndedThisStep { get; }

        public WeaponSwayStepResult(
            float yawOffsetDegrees,
            float pitchOffsetDegrees,
            float effectiveAmplitudeDegrees,
            float breathRatio01,
            bool isHoldingBreath,
            bool isExhaustedRecovering,
            bool shouldShowBreathHud,
            bool breathHoldStartedThisStep,
            bool breathHoldEndedThisStep)
        {
            YawOffsetDegrees = SimMath.SanitizeFinite(yawOffsetDegrees, 0f);
            PitchOffsetDegrees = SimMath.SanitizeFinite(pitchOffsetDegrees, 0f);
            EffectiveAmplitudeDegrees = Math.Max(0f, SimMath.SanitizeFinite(effectiveAmplitudeDegrees, 0f));
            BreathRatio01 = SimMath.ClampFinite(breathRatio01, 0f, 1f, 1f);
            IsHoldingBreath = isHoldingBreath;
            IsExhaustedRecovering = isExhaustedRecovering;
            ShouldShowBreathHud = shouldShowBreathHud;
            BreathHoldStartedThisStep = breathHoldStartedThisStep;
            BreathHoldEndedThisStep = breathHoldEndedThisStep;
        }
    }

    /// <summary>
    /// Deterministic ADS Lissajous weapon sway and breath-hold ([Left Shift]) state machine.
    /// Zero UnityEngine references and zero static mutable/reference fields.
    /// </summary>
    public sealed class WeaponSwayAndBreathState
    {
        public const float IronSightBaseAmplitudeDeg = 0.15f;
        public const float RedDotBaseAmplitudeDeg = 0.12f;
        public const float Scope3xBaseAmplitudeDeg = 0.42f;
        public const float Scope6xBaseAmplitudeDeg = 0.68f;

        public const float CrouchMultiplier = 0.65f;
        public const float BipodCrouchMultiplier = 0.30f;
        public const float TacticalStockMultiplier = 0.82f;
        public const float LowArmStaminaThreshold01 = 0.30f;
        public const float ZeroArmStaminaMaxMultiplier = 1.55f;
        public const float BleedOrLowHpThreshold01 = 0.35f;
        public const float BleedOrLowHpMultiplier = 1.25f;
        public const float BreathHoldSwayMultiplier = 0.20f;
        public const float ExhaustedSwayMultiplier = 1.35f;

        public const float MaxBreathSeconds = 5.5f;
        public const float RegenDurationSeconds = 2.5f;
        public const float BreathRegenPerSecond = MaxBreathSeconds / RegenDurationSeconds;
        public const float ExhaustionRecoverySeconds = 2.2f;
        public const float HudAdsThreshold01 = 0.1f;

        public float BreathRemainingSeconds { get; private set; } = MaxBreathSeconds;
        public float BreathRatio01 => Math.Clamp(BreathRemainingSeconds / MaxBreathSeconds, 0f, 1f);
        public bool IsHoldingBreath { get; private set; }
        public bool IsExhaustedRecovering { get; private set; }
        public float ExhaustionRemainingSeconds { get; private set; }
        public double PhaseTimeSeconds { get; private set; }

        public static float GetBaseAmplitudeDegrees(WeaponAttachmentFlags attachments)
        {
            if ((attachments & WeaponAttachmentFlags.Scope6x) != 0)
            {
                return Scope6xBaseAmplitudeDeg;
            }

            if ((attachments & WeaponAttachmentFlags.Scope3x) != 0)
            {
                return Scope3xBaseAmplitudeDeg;
            }

            if ((attachments & WeaponAttachmentFlags.Optic) != 0)
            {
                return RedDotBaseAmplitudeDeg;
            }

            return IronSightBaseAmplitudeDeg;
        }

        public static float ComputeAmplitudeDegrees(
            WeaponAttachmentFlags attachments,
            bool isCrouching,
            float armStaminaRatio01,
            bool isBleedingOrLowHp,
            bool isHoldingBreath,
            bool isExhaustedRecovering)
        {
            float amp = GetBaseAmplitudeDegrees(attachments);

            if (isCrouching)
            {
                amp *= (attachments & WeaponAttachmentFlags.Bipod) != 0
                    ? BipodCrouchMultiplier
                    : CrouchMultiplier;
            }

            if ((attachments & WeaponAttachmentFlags.TacticalStock) != 0)
            {
                amp *= TacticalStockMultiplier;
            }

            float clampedStam = SimMath.ClampFinite(armStaminaRatio01, 0f, 1f, 1f);
            if (clampedStam < LowArmStaminaThreshold01)
            {
                float deficit01 = (LowArmStaminaThreshold01 - clampedStam) / LowArmStaminaThreshold01;
                amp *= 1.0f + ((ZeroArmStaminaMaxMultiplier - 1.0f) * deficit01);
            }

            if (isBleedingOrLowHp)
            {
                amp *= BleedOrLowHpMultiplier;
            }

            if (isExhaustedRecovering)
            {
                amp *= ExhaustedSwayMultiplier;
            }
            else if (isHoldingBreath)
            {
                amp *= BreathHoldSwayMultiplier;
            }

            return Math.Max(0f, amp);
        }

        public WeaponSwayStepResult Step(
            float deltaSeconds,
            float adsBlend01,
            WeaponAttachmentFlags attachments,
            bool isFirearmActive,
            bool isCrouching,
            bool breathHoldRequested,
            float armStaminaRatio01,
            bool isBleeding,
            float healthRatio01)
        {
            float dt = SimMath.IsFinite(deltaSeconds) && deltaSeconds > 0f ? deltaSeconds : 0f;
            float ads = SimMath.ClampFinite(adsBlend01, 0f, 1f, 0f);
            float hp = SimMath.ClampFinite(healthRatio01, 0f, 1f, 1f);
            bool wasHolding = IsHoldingBreath;

            if (dt > 0f)
            {
                PhaseTimeSeconds += dt;
            }

            if (IsExhaustedRecovering)
            {
                IsHoldingBreath = false;
                if (dt > 0f)
                {
                    ExhaustionRemainingSeconds = Math.Max(0f, ExhaustionRemainingSeconds - dt);
                    BreathRemainingSeconds = Math.Min(MaxBreathSeconds, BreathRemainingSeconds + (BreathRegenPerSecond * dt));
                    if (ExhaustionRemainingSeconds <= 1e-5f)
                    {
                        ExhaustionRemainingSeconds = 0f;
                        IsExhaustedRecovering = false;
                    }
                }
            }
            else
            {
                bool canHold = isFirearmActive &&
                               ads > HudAdsThreshold01 &&
                               breathHoldRequested &&
                               BreathRemainingSeconds > 1e-5f;

                if (canHold)
                {
                    IsHoldingBreath = true;
                    if (dt > 0f)
                    {
                        BreathRemainingSeconds = Math.Max(0f, BreathRemainingSeconds - dt);
                        if (BreathRemainingSeconds <= 1e-5f)
                        {
                            BreathRemainingSeconds = 0f;
                            IsHoldingBreath = false;
                            IsExhaustedRecovering = true;
                            ExhaustionRemainingSeconds = ExhaustionRecoverySeconds;
                        }
                    }
                }
                else
                {
                    IsHoldingBreath = false;
                    if (dt > 0f)
                    {
                        BreathRemainingSeconds = Math.Min(MaxBreathSeconds, BreathRemainingSeconds + (BreathRegenPerSecond * dt));
                    }
                }
            }

            bool startedThisStep = !wasHolding && IsHoldingBreath;
            bool endedThisStep = wasHolding && !IsHoldingBreath;

            bool isBleedingOrLowHp = isBleeding || hp <= BleedOrLowHpThreshold01;
            float unscaledAmp = ComputeAmplitudeDegrees(
                attachments,
                isCrouching,
                armStaminaRatio01,
                isBleedingOrLowHp,
                IsHoldingBreath,
                IsExhaustedRecovering);
            float effectiveAmp = isFirearmActive ? (unscaledAmp * ads) : 0f;

            float yawOffset = 0f;
            float pitchOffset = 0f;
            if (effectiveAmp > 0f)
            {
                double p = PhaseTimeSeconds;
                yawOffset = effectiveAmp * (float)((Math.Sin(p * 1.17) * 0.72) + (Math.Sin((p * 2.41) + 0.8) * 0.28));
                pitchOffset = effectiveAmp * (float)((Math.Sin((p * 1.83) + 1.1) * 0.78) + (Math.Sin(p * 0.79) * 0.22));
            }

            bool hasMagnifiedScope = (attachments & (WeaponAttachmentFlags.Scope3x | WeaponAttachmentFlags.Scope6x)) != 0;
            bool showHud = isFirearmActive &&
                           ads > HudAdsThreshold01 &&
                           (hasMagnifiedScope || IsHoldingBreath || IsExhaustedRecovering || BreathRatio01 < 0.999f);

            return new WeaponSwayStepResult(
                yawOffset,
                pitchOffset,
                effectiveAmp,
                BreathRatio01,
                IsHoldingBreath,
                IsExhaustedRecovering,
                showHud,
                startedThisStep,
                endedThisStep);
        }

        public void Reset()
        {
            BreathRemainingSeconds = MaxBreathSeconds;
            IsHoldingBreath = false;
            IsExhaustedRecovering = false;
            ExhaustionRemainingSeconds = 0f;
            PhaseTimeSeconds = 0.0;
        }
    }
}
