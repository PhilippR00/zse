using System;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Stateless finite-number and delta-time sanitization helpers for deterministic pure-C# simulations.
    /// Zero static fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class SimMath
    {
        public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public static double SanitizeDelta(double deltaSeconds)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
            {
                return 0.0;
            }

            return deltaSeconds;
        }

        public static float SanitizeFinite(float value, float fallback = 0f)
        {
            return IsFinite(value) ? value : fallback;
        }

        public static float ClampFinite(float value, float min, float max, float fallback)
        {
            if (!IsFinite(value))
            {
                return Math.Clamp(fallback, min, max);
            }

            return Math.Clamp(value, min, max);
        }
    }
}
