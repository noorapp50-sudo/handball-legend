using System;

namespace Handball.Core
{
    /// <summary>Deterministic xorshift RNG so a match can be replayed exactly from a seed.</summary>
    public sealed class Rng
    {
        private uint _state;

        public Rng(int seed)
        {
            _state = seed == 0 ? 0x9E3779B9u : (uint)seed;
            if (_state == 0) _state = 0x9E3779B9;
        }

        public uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>Uniform float in [0,1).</summary>
        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);

        public float Range(float min, float max) => min + (max - min) * NextFloat();

        public int RangeInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return minInclusive + (int)(NextUInt() % (uint)(maxExclusive - minInclusive));
        }

        public bool Chance(float p)
        {
            if (p <= 0f) return false;
            if (p >= 1f) return true;
            return NextFloat() < p;
        }

        /// <summary>Approximate standard normal sample (sum of uniforms), used for skill noise.</summary>
        public float Gaussian()
        {
            float s = 0f;
            for (int i = 0; i < 6; i++) s += NextFloat();
            return (s - 3f) * 0.7071f;
        }

        public Vec3 DirectionXZ()
        {
            float a = NextFloat() * 6.2831853f;
            return new Vec3((float)Math.Cos(a), 0f, (float)Math.Sin(a));
        }
    }
}
