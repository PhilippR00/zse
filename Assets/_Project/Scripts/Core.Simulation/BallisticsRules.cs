using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Stateless deterministic exterior-ballistics math for firearm drop, zeroing, linear damage falloff,
    /// and segmented trajectory sampling. Zero UnityEngine references and zero static object fields
    /// (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class BallisticsRules
    {
        public const float StandardGravityMps2 = 9.81f;

        /// <summary>
        /// Evaluates vertical bullet displacement in meters relative to the line of sight at <paramref name="distanceMeters"/>.
        /// With <paramref name="zeroingRangeMeters"/> &gt; 0, returns 0 at distance 0 and at zeroing range,
        /// a slight positive arc in between, and negative drop beyond the zeroing range.
        /// </summary>
        public static float EvaluateDropMeters(
            float distanceMeters,
            float muzzleVelocityMps,
            float gravityScale = 1.0f,
            float zeroingRangeMeters = 0f)
        {
            if (!SimMath.IsFinite(distanceMeters) || distanceMeters <= 0f ||
                !SimMath.IsFinite(muzzleVelocityMps) || muzzleVelocityMps <= 1f ||
                !SimMath.IsFinite(gravityScale) || gravityScale <= 0f)
            {
                return 0f;
            }

            float g = StandardGravityMps2 * gravityScale;
            float invV2 = 1f / (muzzleVelocityMps * muzzleVelocityMps);
            float safeZero = SimMath.IsFinite(zeroingRangeMeters) ? zeroingRangeMeters : 0f;

            if (safeZero > 0f)
            {
                return 0.5f * g * invV2 * distanceMeters * (safeZero - distanceMeters);
            }

            return -0.5f * g * invV2 * distanceMeters * distanceMeters;
        }

        /// <summary>
        /// Evaluates integer damage after linear falloff between <paramref name="effectiveRangeMeters"/>
        /// and <paramref name="maxBallisticRangeMeters"/>, floored at <paramref name="minFalloffMultiplier"/> and at least 1.
        /// </summary>
        public static int EvaluateDamageAtDistance(
            int baseDamage,
            float distanceMeters,
            float effectiveRangeMeters,
            float maxBallisticRangeMeters,
            float minFalloffMultiplier)
        {
            int safeBase = Math.Max(1, baseDamage);
            float minFalloff = SimMath.ClampFinite(minFalloffMultiplier, 0.05f, 1.0f, 0.5f);
            float d = Math.Max(0f, SimMath.SanitizeFinite(distanceMeters, 0f));
            float eff = Math.Max(0f, SimMath.SanitizeFinite(effectiveRangeMeters, 0f));
            float maxR = Math.Max(0f, SimMath.SanitizeFinite(maxBallisticRangeMeters, eff));

            if (d <= eff || maxR <= eff)
            {
                return safeBase;
            }

            float t = Math.Clamp((d - eff) / (maxR - eff), 0f, 1f);
            float mul = 1f + ((minFalloff - 1f) * t);
            return Math.Max(1, (int)Math.Round(safeBase * mul, MidpointRounding.AwayFromZero));
        }

        /// <summary>
        /// Returns a recommended ray-march segment length in meters balanced for curve accuracy and raycast budget.
        /// </summary>
        public static float GetRecommendedSegmentLengthMeters(float maxBallisticRangeMeters, float muzzleVelocityMps)
        {
            float maxR = Math.Max(0f, SimMath.SanitizeFinite(maxBallisticRangeMeters, 0f));
            float v0 = Math.Max(0f, SimMath.SanitizeFinite(muzzleVelocityMps, 400f));

            if (maxR <= 150f || v0 < 500f)
            {
                return 8f;
            }

            if (maxR <= 320f)
            {
                return 10f;
            }

            return 12f;
        }

        /// <summary>
        /// Returns the number of ballistic segments (&gt;= 1) covering <paramref name="maxBallisticRangeMeters"/>.
        /// </summary>
        public static int GetSegmentCount(float maxBallisticRangeMeters, float segmentLengthMeters)
        {
            float maxR = Math.Max(0f, SimMath.SanitizeFinite(maxBallisticRangeMeters, 0f));
            float seg = Math.Max(0.5f, SimMath.SanitizeFinite(segmentLengthMeters, 8f));
            if (maxR <= 0f)
            {
                return 1;
            }

            return Math.Max(1, (int)Math.Ceiling(maxR / seg));
        }

        /// <summary>
        /// Evaluates a world-space point along the ballistic arc at <paramref name="distanceMeters"/> along <paramref name="normalizedForward"/>.
        /// </summary>
        public static SimVector3 EvaluatePointAtDistance(
            SimVector3 origin,
            SimVector3 normalizedForward,
            float distanceMeters,
            float muzzleVelocityMps,
            float gravityScale,
            float zeroingRangeMeters)
        {
            float d = Math.Max(0f, SimMath.SanitizeFinite(distanceMeters, 0f));
            float drop = EvaluateDropMeters(d, muzzleVelocityMps, gravityScale, zeroingRangeMeters);
            return new SimVector3(
                origin.X + (normalizedForward.X * d),
                origin.Y + (normalizedForward.Y * d) + drop,
                origin.Z + (normalizedForward.Z * d));
        }

        /// <summary>
        /// Samples start and end points of a single ballistic ray-march segment.
        /// </summary>
        public static void SampleBallisticSegment(
            SimVector3 origin,
            SimVector3 normalizedForward,
            float segmentStartDist,
            float segmentEndDist,
            float muzzleVelocityMps,
            float gravityScale,
            float zeroingRangeMeters,
            out SimVector3 startPoint,
            out SimVector3 endPoint)
        {
            startPoint = EvaluatePointAtDistance(origin, normalizedForward, segmentStartDist, muzzleVelocityMps, gravityScale, zeroingRangeMeters);
            endPoint = EvaluatePointAtDistance(origin, normalizedForward, segmentEndDist, muzzleVelocityMps, gravityScale, zeroingRangeMeters);
        }

        /// <summary>
        /// Zero-GC trajectory sampler writing polyline vertices into <paramref name="destinationBuffer"/>.
        /// Returns the number of points written.
        /// </summary>
        public static int BuildTrajectoryPoints(
            SimVector3 origin,
            SimVector3 normalizedForward,
            float maxDistanceMeters,
            float muzzleVelocityMps,
            float gravityScale,
            float zeroingRangeMeters,
            float segmentLengthMeters,
            SimVector3[] destinationBuffer)
        {
            if (destinationBuffer == null || destinationBuffer.Length == 0)
            {
                return 0;
            }

            float maxR = Math.Max(0f, SimMath.SanitizeFinite(maxDistanceMeters, 0f));
            if (destinationBuffer.Length == 1 || maxR <= 0f)
            {
                destinationBuffer[0] = origin;
                return 1;
            }

            float seg = SimMath.IsFinite(segmentLengthMeters) && segmentLengthMeters > 0.01f
                ? segmentLengthMeters
                : GetRecommendedSegmentLengthMeters(maxR, muzzleVelocityMps);

            int segmentCount = GetSegmentCount(maxR, seg);
            int maxSegmentsAllowed = destinationBuffer.Length - 1;

            if (segmentCount <= maxSegmentsAllowed)
            {
                for (int i = 0; i <= segmentCount; i++)
                {
                    float d = i == segmentCount ? maxR : Math.Min(maxR, i * seg);
                    destinationBuffer[i] = EvaluatePointAtDistance(origin, normalizedForward, d, muzzleVelocityMps, gravityScale, zeroingRangeMeters);
                }

                return segmentCount + 1;
            }

            for (int i = 0; i <= maxSegmentsAllowed; i++)
            {
                float d = i == maxSegmentsAllowed ? maxR : (maxR * i) / maxSegmentsAllowed;
                destinationBuffer[i] = EvaluatePointAtDistance(origin, normalizedForward, d, muzzleVelocityMps, gravityScale, zeroingRangeMeters);
            }

            return destinationBuffer.Length;
        }

        /// <summary>
        /// Convenience overload populating a <see cref="List{SimVector3}"/> for headless tests and tooling.
        /// </summary>
        public static int BuildTrajectoryPoints(
            SimVector3 origin,
            SimVector3 normalizedForward,
            float maxDistanceMeters,
            float muzzleVelocityMps,
            float gravityScale,
            float zeroingRangeMeters,
            float segmentLengthMeters,
            List<SimVector3> destination)
        {
            if (destination == null)
            {
                return 0;
            }

            destination.Clear();
            float maxR = Math.Max(0f, SimMath.SanitizeFinite(maxDistanceMeters, 0f));
            if (maxR <= 0f)
            {
                destination.Add(origin);
                return 1;
            }

            float seg = SimMath.IsFinite(segmentLengthMeters) && segmentLengthMeters > 0.01f
                ? segmentLengthMeters
                : GetRecommendedSegmentLengthMeters(maxR, muzzleVelocityMps);

            int segmentCount = GetSegmentCount(maxR, seg);
            for (int i = 0; i <= segmentCount; i++)
            {
                float d = i == segmentCount ? maxR : Math.Min(maxR, i * seg);
                destination.Add(EvaluatePointAtDistance(origin, normalizedForward, d, muzzleVelocityMps, gravityScale, zeroingRangeMeters));
            }

            return destination.Count;
        }
    }
}
