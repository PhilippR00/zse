using System;
using System.Collections.Generic;

namespace ZSE.Core.Simulation
{
    public enum CombatFaction
    {
        Player = 0,
        Zombie = 1,
        Raider = 2
    }

    public enum NoiseSourceType
    {
        FootstepWalk = 0,
        FootstepSprint = 1,
        MeleeSwing = 2,
        Gunshot = 3,
        LoudExtractionAlarm = 4,
        HowlerScream = 5,
        FootstepJump = 6,
        FootstepLand = 7,
        TripwireAlarm = 8,
        RaiderCallout = 9
    }

    public readonly struct NoiseEvent
    {
        public long Id { get; }
        public SimVector3 Position { get; }
        public float RadiusMeters { get; }
        public float Intensity { get; }
        public NoiseSourceType SourceType { get; }
        public double TimestampSeconds { get; }
        public long Tick { get; }
        public CombatFaction SourceFaction { get; }
        public int SourceEntityId { get; }

        public NoiseEvent(
            long id,
            SimVector3 position,
            float radiusMeters,
            float intensity,
            NoiseSourceType sourceType,
            double timestampSeconds,
            long tick,
            CombatFaction sourceFaction = CombatFaction.Player,
            int sourceEntityId = 0)
        {
            Id = id;
            Position = position;
            RadiusMeters = Math.Max(0f, radiusMeters);
            Intensity = Math.Clamp(intensity, 0f, 1f);
            SourceType = sourceType;
            TimestampSeconds = Math.Max(0.0, timestampSeconds);
            Tick = Math.Max(0L, tick);
            SourceFaction = sourceFaction;
            SourceEntityId = sourceEntityId;
        }
    }

    /// <summary>
    /// Deterministic noise event log serving as the clean perception interface between combat/movement/exfil and AI.
    /// </summary>
    public sealed class NoiseEventBus
    {
        private const int MaxStoredEvents = 128;

        private readonly List<NoiseEvent> _events = new List<NoiseEvent>();
        private long _nextId = 1;

        public int EventCount => _events.Count;
        public long LatestEventId => _events.Count > 0 ? _events[_events.Count - 1].Id : 0;

        public NoiseEvent Emit(
            SimVector3 position,
            float radiusMeters,
            float intensity,
            NoiseSourceType sourceType,
            double timestampSeconds,
            long tick,
            CombatFaction sourceFaction = CombatFaction.Player,
            int sourceEntityId = 0)
        {
            var evt = new NoiseEvent(_nextId++, position, radiusMeters, intensity, sourceType, timestampSeconds, tick, sourceFaction, sourceEntityId);
            _events.Add(evt);
            if (_events.Count > MaxStoredEvents)
            {
                _events.RemoveAt(0);
            }

            return evt;
        }

        public bool TryGetLatest(out NoiseEvent latest)
        {
            if (_events.Count == 0)
            {
                latest = default;
                return false;
            }

            latest = _events[_events.Count - 1];
            return true;
        }

        public bool TryFindStrongestAudibleEvent(
            SimVector3 listenerPosition,
            double currentTimeSeconds,
            double maxAgeSeconds,
            float listenerHearingMultiplier,
            out NoiseEvent bestEvent,
            int ignoreSourceEntityId = -1)
        {
            bestEvent = default;
            if (_events.Count == 0 || listenerHearingMultiplier <= 0f)
            {
                return false;
            }

            bool found = false;
            float bestScore = -1f;

            for (int i = _events.Count - 1; i >= 0; i--)
            {
                NoiseEvent candidate = _events[i];
                if (ignoreSourceEntityId >= 0 && candidate.SourceEntityId == ignoreSourceEntityId)
                {
                    continue;
                }

                double age = currentTimeSeconds - candidate.TimestampSeconds;
                if (age < -1e-6 || age > maxAgeSeconds)
                {
                    continue;
                }

                float effectiveRadius = candidate.RadiusMeters * listenerHearingMultiplier;
                float dx = listenerPosition.X - candidate.Position.X;
                float dy = listenerPosition.Y - candidate.Position.Y;
                float dz = listenerPosition.Z - candidate.Position.Z;
                float dist = (float)Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
                if (dist > effectiveRadius)
                {
                    continue;
                }

                float distanceFactor = effectiveRadius > 0.001f ? 1f - (dist / effectiveRadius) : 1f;
                float score = candidate.Intensity * (0.4f + (0.6f * distanceFactor));

                if (!found || score > bestScore)
                {
                    found = true;
                    bestScore = score;
                    bestEvent = candidate;
                }
            }

            return found;
        }

        public void PruneOlderThan(double cutoffTimeSeconds)
        {
            for (int i = _events.Count - 1; i >= 0; i--)
            {
                if (_events[i].TimestampSeconds < cutoffTimeSeconds)
                {
                    _events.RemoveAt(i);
                }
            }
        }

        public void Clear()
        {
            _events.Clear();
        }
    }
}
