using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// Small deterministic generator (xorshift). The simulation never touches
    /// UnityEngine.Random, so a seed reproduces a match and the whole Sim folder
    /// runs under plain Mono for tests.
    /// </summary>
    public sealed class Rng
    {
        uint _s;
        public Rng(int seed) { _s = (uint)seed * 2654435761u + 0x9E3779B9u; if (_s == 0) _s = 1; }

        public uint NextUInt()
        {
            _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5;
            return _s;
        }

        /// <summary>0 ≤ x &lt; 1</summary>
        public float Next() => (NextUInt() & 0xFFFFFF) / 16777216f;
        public float Range(float a, float b) => a + (b - a) * Next();
        public int   Range(int a, int bExclusive) => bExclusive <= a ? a : a + (int)(NextUInt() % (uint)(bExclusive - a));
        public bool  Chance(float p) => Next() < p;
    }

    /// <summary>Min-heap of (priority, tile). The attack front pops the cheapest tile next.</summary>
    public sealed class TileHeap
    {
        float[] _p = new float[64];
        int[]   _t = new int[64];
        public int Count { get; private set; }

        public void Clear() { Count = 0; }

        public void Push(float priority, int tile)
        {
            if (Count == _p.Length) { Array.Resize(ref _p, Count * 2); Array.Resize(ref _t, Count * 2); }
            int i = Count++;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (_p[parent] <= priority) break;
                _p[i] = _p[parent]; _t[i] = _t[parent];
                i = parent;
            }
            _p[i] = priority; _t[i] = tile;
        }

        public int Pop(out float priority)
        {
            int top = _t[0]; priority = _p[0];
            Count--;
            if (Count > 0)
            {
                float p = _p[Count]; int t = _t[Count];
                int i = 0;
                while (true)
                {
                    int c = i * 2 + 1;
                    if (c >= Count) break;
                    if (c + 1 < Count && _p[c + 1] < _p[c]) c++;
                    if (_p[c] >= p) break;
                    _p[i] = _p[c]; _t[i] = _t[c];
                    i = c;
                }
                _p[i] = p; _t[i] = t;
            }
            return top;
        }
    }

    /// <summary>Value noise, enough for coastlines and mountain ranges.</summary>
    public sealed class Noise2
    {
        readonly float[] _g;
        const int N = 64;

        public Noise2(Rng rng)
        {
            _g = new float[N * N];
            for (int i = 0; i < _g.Length; i++) _g[i] = rng.Next();
        }

        float At(int x, int y) => _g[((y % N + N) % N) * N + ((x % N + N) % N)];

        public float Sample(float x, float y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = At(xi, yi), b = At(xi + 1, yi), c = At(xi, yi + 1), d = At(xi + 1, yi + 1);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        /// <summary>Three octaves, result roughly 0..1.</summary>
        public float Fbm(float x, float y)
        {
            return Sample(x, y) * 0.55f + Sample(x * 2.1f + 17f, y * 2.1f + 5f) * 0.30f + Sample(x * 4.3f + 3f, y * 4.3f + 29f) * 0.15f;
        }
    }
}
