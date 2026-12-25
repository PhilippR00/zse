using UnityEngine;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    /// <summary>
    /// Zero-GC per-actor ground surface sampler with time (0.35 s) and position (1.25 m) caching.
    /// Delegates material/name classification to <see cref="CombatSurfaceClassifier"/> and falls back to ConcreteAsphalt.
    /// Zero static mutable/reference state (Unity 6.7 LTS UAL0010/UAL0013 safe).
    /// </summary>
    public sealed class GroundSurfaceProbe
    {
        public const float CacheTtlSeconds = 0.35f;
        public const float CachePositionDeltaMeters = 1.25f;
        private const float CachePositionDeltaSq = CachePositionDeltaMeters * CachePositionDeltaMeters;
        private const float RayOriginUpOffset = 0.6f;
        private const float RayDistance = 2.2f;
        private const int MaxImmediateSkipSteps = 4;

        private readonly RaycastHit[] _hitBuffer = new RaycastHit[8];
        private CombatSurfaceType _lastSurface = CombatSurfaceType.ConcreteAsphalt;
        private double _lastSampleTime = double.NegativeInfinity;
        private Vector3 _lastSamplePos;
        private bool _hasSample;

        public CombatSurfaceType LastSurface => _lastSurface;
        public double LastSampleTime => _lastSampleTime;
        public Vector3 LastSamplePosition => _lastSamplePos;

        public void Reset()
        {
            _lastSurface = CombatSurfaceType.ConcreteAsphalt;
            _lastSampleTime = double.NegativeInfinity;
            _lastSamplePos = Vector3.zero;
            _hasSample = false;
        }

        public CombatSurfaceType SampleSurface(Vector3 worldPos, Transform ignoredRoot, double nowSec)
        {
            if (_hasSample && nowSec >= _lastSampleTime && (nowSec - _lastSampleTime) < CacheTtlSeconds)
            {
                Vector3 delta = worldPos - _lastSamplePos;
                if (delta.sqrMagnitude <= CachePositionDeltaSq)
                {
                    return _lastSurface;
                }
            }

            CombatSurfaceType sampled = SampleSurfaceNonAlloc(worldPos, ignoredRoot, _hitBuffer);
            _lastSurface = sampled;
            _lastSampleTime = nowSec;
            _lastSamplePos = worldPos;
            _hasSample = true;
            return sampled;
        }

        public static CombatSurfaceType SampleSurfaceImmediate(Vector3 worldPos, Transform ignoredRoot)
        {
            Vector3 origin = worldPos + (Vector3.up * RayOriginUpOffset);
            float remainingDistance = RayDistance;

            for (int step = 0; step < MaxImmediateSkipSteps && remainingDistance > 0.05f; step++)
            {
                if (!Physics.Raycast(
                        origin,
                        Vector3.down,
                        out RaycastHit hit,
                        remainingDistance,
                        Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore))
                {
                    return CombatSurfaceType.ConcreteAsphalt;
                }

                Collider col = hit.collider;
                if (col == null)
                {
                    return CombatSurfaceType.ConcreteAsphalt;
                }

                if (ignoredRoot != null && (col.transform == ignoredRoot || col.transform.IsChildOf(ignoredRoot)))
                {
                    float advance = hit.distance + 0.02f;
                    origin += Vector3.down * advance;
                    remainingDistance -= advance;
                    continue;
                }

                return NormalizeFootstepSurface(CombatSurfaceClassifier.Classify(col, hit.point));
            }

            return CombatSurfaceType.ConcreteAsphalt;
        }

        private static CombatSurfaceType SampleSurfaceNonAlloc(Vector3 worldPos, Transform ignoredRoot, RaycastHit[] hitBuffer)
        {
            Vector3 origin = worldPos + (Vector3.up * RayOriginUpOffset);
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                hitBuffer,
                RayDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestDistance = float.MaxValue;
            int bestIndex = -1;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = hitBuffer[i].collider;
                if (col == null || col.isTrigger)
                {
                    continue;
                }

                Transform ht = col.transform;
                if (ignoredRoot != null && (ht == ignoredRoot || ht.IsChildOf(ignoredRoot)))
                {
                    continue;
                }

                float d = hitBuffer[i].distance;
                if (d < bestDistance)
                {
                    bestDistance = d;
                    bestIndex = i;
                }
            }

            if (bestIndex < 0)
            {
                return CombatSurfaceType.ConcreteAsphalt;
            }

            RaycastHit bestHit = hitBuffer[bestIndex];
            return NormalizeFootstepSurface(CombatSurfaceClassifier.Classify(bestHit.collider, bestHit.point));
        }

        private static CombatSurfaceType NormalizeFootstepSurface(CombatSurfaceType classified)
        {
            if (classified == CombatSurfaceType.None || classified == CombatSurfaceType.Flesh)
            {
                return CombatSurfaceType.ConcreteAsphalt;
            }

            return classified;
        }
    }
}
