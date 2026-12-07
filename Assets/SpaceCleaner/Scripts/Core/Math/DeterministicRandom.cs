using System;

namespace SpaceCleaner.Core
{
    /// <summary>
    /// SplitMix64-based pseudo random generator. Unlike <see cref="System.Random"/> and
    /// <c>UnityEngine.Random</c>, its sequence is fully specified by integer arithmetic,
    /// so the same seed produces the same world on every machine, runtime and Unity version.
    /// </summary>
    public sealed class DeterministicRandom
    {
        private ulong _state;

        public DeterministicRandom(ulong seed)
        {
            _state = seed;
        }

        /// <summary>Creates an independent stream derived from a seed and a stable salt (e.g. a chunk id).</summary>
        public static DeterministicRandom Derive(ulong seed, ulong salt)
        {
            var mixer = new DeterministicRandom(seed ^ (salt * 0x9E3779B97F4A7C15UL));
            return new DeterministicRandom(mixer.NextULong());
        }

        public ulong NextULong()
        {
            unchecked
            {
                _state += 0x9E3779B97F4A7C15UL;
                ulong z = _state;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }

        /// <summary>Uniform double in [0, 1).</summary>
        public double NextDouble()
        {
            return (NextULong() >> 11) * (1.0 / 9007199254740992.0);
        }

        /// <summary>Uniform float in [min, max).</summary>
        public float Range(float min, float max)
        {
            return (float)(min + (max - min) * NextDouble());
        }

        /// <summary>Uniform int in [minInclusive, maxExclusive).</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), "maxExclusive must be greater than minInclusive.");
            }

            ulong span = (ulong)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)(NextULong() % span));
        }

        /// <summary>Uniformly distributed unit vector.</summary>
        public Float3 OnUnitSphere()
        {
            double z = NextDouble() * 2.0 - 1.0;
            double angle = NextDouble() * Math.PI * 2.0;
            double r = Math.Sqrt(Math.Max(0.0, 1.0 - z * z));
            return new Float3((float)(r * Math.Cos(angle)), (float)(r * Math.Sin(angle)), (float)z);
        }
    }
}
