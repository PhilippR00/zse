using System;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Deterministic state machine for context-smart [Q]/[E] leaning with [E] interact-key consumption guard,
    /// Hold/Toggle support, smooth interpolation, wall clamping, and network quantization.
    /// Pure C# with zero UnityEngine dependencies and zero static fields.
    /// </summary>
    public sealed class PlayerLeanState
    {
        public const float MaxLateralOffsetMeters = 0.36f;
        public const float MaxRollDegrees = 8.5f;
        public const float CollisionProbeRadiusMeters = 0.14f;
        public const float WallSafetyMarginMeters = 0.04f;
        public const float InterpolationSpeed = 8.5f;
        public const float LeaningMoveSpeedMultiplier = 0.78f;

        private const float LeaningThreshold = 0.05f;
        private const float SnapEpsilon = 0.001f;

        private int _toggleTarget;

        public int LeanTarget { get; private set; }
        public float CurrentLean { get; private set; }
        public float EffectiveLean { get; private set; }
        public bool IsLeaning => Math.Abs(EffectiveLean) > LeaningThreshold || LeanTarget != 0;
        public float MoveSpeedMultiplier => IsLeaning ? LeaningMoveSpeedMultiplier : 1.0f;
        public bool IsInteractKeyConsumed { get; private set; }

        public float LateralOffsetMeters => EffectiveLean * MaxLateralOffsetMeters;

        /// <summary>
        /// Roll in Unity left-handed Z degrees: leaning right (+EffectiveLean) tilts head right (negative Z roll).
        /// </summary>
        public float RollDegrees => -EffectiveLean * MaxRollDegrees;

        public sbyte QuantizedNetworkValue => (sbyte)Math.Clamp((int)Math.Round(EffectiveLean * 100f), -100, 100);

        public static float DequantizeNetworkValue(sbyte value)
        {
            return Math.Clamp(value / 100f, -1f, 1f);
        }

        public void Reset()
        {
            _toggleTarget = 0;
            LeanTarget = 0;
            CurrentLean = 0f;
            EffectiveLean = 0f;
            IsInteractKeyConsumed = false;
        }

        public void Step(
            float dt,
            InputHoldToggleMode leanMode,
            bool qHeld,
            bool qPressedThisFrame,
            bool eHeld,
            bool ePressedThisFrame,
            bool eReleasedThisFrame,
            bool isAimingDownSights,
            bool hasInteractableTargetInRange,
            bool interactionTriggeredByEThisFrame,
            bool forceReset,
            float maxAllowedLeft01 = 1f,
            float maxAllowedRight01 = 1f)
        {
            // [E] consumption guard: once an interaction fires on [E], right-lean stays locked out
            // in both Hold and Toggle modes until [E] is physically released.
            if (interactionTriggeredByEThisFrame)
            {
                IsInteractKeyConsumed = true;
            }
            else if (eReleasedThisFrame || !eHeld)
            {
                IsInteractKeyConsumed = false;
            }

            bool eLeanAllowed = !IsInteractKeyConsumed && (isAimingDownSights || !hasInteractableTargetInRange);

            if (forceReset)
            {
                _toggleTarget = 0;
                LeanTarget = 0;
            }
            else if (leanMode == InputHoldToggleMode.Toggle)
            {
                bool toggleLeft = qPressedThisFrame;
                bool toggleRight = ePressedThisFrame && eLeanAllowed;

                if (toggleLeft && toggleRight)
                {
                    _toggleTarget = 0;
                }
                else if (toggleLeft)
                {
                    _toggleTarget = _toggleTarget == -1 ? 0 : -1;
                }
                else if (toggleRight)
                {
                    _toggleTarget = _toggleTarget == 1 ? 0 : 1;
                }

                LeanTarget = _toggleTarget;
            }
            else
            {
                _toggleTarget = 0;
                bool wantLeft = qHeld;
                bool wantRight = eHeld && eLeanAllowed;

                if (wantLeft && wantRight)
                {
                    LeanTarget = 0;
                }
                else if (wantLeft)
                {
                    LeanTarget = -1;
                }
                else if (wantRight)
                {
                    LeanTarget = 1;
                }
                else
                {
                    LeanTarget = 0;
                }
            }

            float safeDt = (float)SimMath.SanitizeDelta(dt);
            if (safeDt > 0f)
            {
                float alpha = 1f - (float)Math.Exp(-InterpolationSpeed * safeDt);
                CurrentLean += (LeanTarget - CurrentLean) * alpha;
                if (Math.Abs(LeanTarget - CurrentLean) < SnapEpsilon)
                {
                    CurrentLean = LeanTarget;
                }
            }

            float allowedLeft = SimMath.ClampFinite(maxAllowedLeft01, 0f, 1f, 1f);
            float allowedRight = SimMath.ClampFinite(maxAllowedRight01, 0f, 1f, 1f);
            EffectiveLean = Math.Clamp(CurrentLean, -allowedLeft, allowedRight);
        }
    }
}
