using System;

namespace ZSE.Core.Simulation
{
    /// <summary>
    /// Shared stateless deterministic xorshift32 PRNG utilities for Core.Simulation.
    /// Zero static fields (Unity 6.7 Roslyn UAL0010/UAL0013 safe).
    /// </summary>
    public static class DeterministicRng
    {
        public const uint DefaultFallbackSeed = 0x5A5E1337u;

        public static uint NormalizeSeed(int seed, uint fallback = DefaultFallbackSeed)
        {
            uint raw = unchecked((uint)seed);
            return raw == 0u ? fallback : raw;
        }

        public static uint MixSeed(int seed, uint salt = 0x9E3779B9u)
        {
            uint x = unchecked((uint)seed) ^ salt;
            x = unchecked(x * 2654435761u);
            x ^= x >> 16;
            return x == 0u ? DefaultFallbackSeed : x;
        }

        public static uint NextUInt(ref uint state)
        {
            uint x = state == 0u ? DefaultFallbackSeed : state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            state = x == 0u ? DefaultFallbackSeed : x;
            return state;
        }

        public static double NextUnitDouble(ref uint state)
        {
            return (NextUInt(ref state) & 0x00FFFFFFu) / (double)0x01000000u;
        }
    }
}
