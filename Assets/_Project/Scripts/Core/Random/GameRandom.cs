using System;
using System.Collections.Generic;

namespace Vaultbreakers.Core.Random
{
    /// <summary>Serializable snapshot of a <see cref="GameRandom"/> so runs can be saved and replayed.</summary>
    [Serializable]
    public struct RngState
    {
        public ulong State;
        public ulong Increment;
    }

    /// <summary>
    /// Deterministic PCG32 generator. The whole simulation uses this instead of UnityEngine.Random or
    /// System.Random so that a seed + command log reproduces a match bit-for-bit on every platform
    /// (replays, bug reports, and future online lockstep all depend on this).
    /// </summary>
    public sealed class GameRandom
    {
        private ulong _state;
        private ulong _inc;

        public GameRandom(ulong seed, ulong stream = 0xDA3E39CB94B95BDBUL)
        {
            _state = 0UL;
            _inc = (stream << 1) | 1UL;
            NextUInt();
            _state += seed;
            NextUInt();
        }

        public GameRandom(RngState state)
        {
            _state = state.State;
            _inc = state.Increment;
        }

        public RngState GetState() => new RngState { State = _state, Increment = _inc };

        public void SetState(RngState state)
        {
            _state = state.State;
            _inc = state.Increment;
        }

        public uint NextUInt()
        {
            ulong old = _state;
            _state = unchecked(old * 6364136223846793005UL + _inc);
            uint xorShifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorShifted >> rot) | (xorShifted << ((-rot) & 31));
        }

        /// <summary>Unbiased integer in [minInclusive, maxExclusive).</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            uint range = (uint)(maxExclusive - minInclusive);
            uint threshold = unchecked(0u - range) % range;
            while (true)
            {
                uint r = NextUInt();
                if (r >= threshold) return minInclusive + (int)(r % range);
            }
        }

        /// <summary>Float in [0, 1). Uses 24 bits so results are identical across platforms.</summary>
        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

        public bool Chance(float probability) => NextFloat() < probability;

        /// <summary>Fisher–Yates shuffle in place.</summary>
        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Range(0, i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        /// <summary>
        /// Derives an independent child stream (e.g. one per player deck, one for loot, one for AI).
        /// Isolating streams means adding a loot roll does not change every later enemy decision.
        /// </summary>
        public GameRandom Fork(ulong salt)
        {
            ulong seed = ((ulong)NextUInt() << 32) | NextUInt();
            return new GameRandom(seed ^ salt, salt * 2654435761UL + 1UL);
        }

        public int WeightedIndex(IReadOnlyList<int> weights)
        {
            int total = 0;
            for (int i = 0; i < weights.Count; i++) total += Math.Max(0, weights[i]);
            if (total <= 0) return -1;
            int roll = Range(0, total);
            for (int i = 0; i < weights.Count; i++)
            {
                int w = Math.Max(0, weights[i]);
                if (roll < w) return i;
                roll -= w;
            }
            return weights.Count - 1;
        }
    }
}
