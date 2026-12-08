using System;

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

    /// <summary>Binary min-heap of (priority, int). Used by the pathfinder.</summary>
    public sealed class MinHeap
    {
        float[] _p = new float[256];
        int[]   _v = new int[256];
        public int Count { get; private set; }

        public void Clear() { Count = 0; }

        public void Push(float priority, int value)
        {
            if (Count == _p.Length) { Array.Resize(ref _p, Count * 2); Array.Resize(ref _v, Count * 2); }
            int i = Count++;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (_p[parent] <= priority) break;
                _p[i] = _p[parent]; _v[i] = _v[parent];
                i = parent;
            }
            _p[i] = priority; _v[i] = value;
        }

        public int Pop()
        {
            int top = _v[0];
            Count--;
            if (Count > 0)
            {
                float p = _p[Count]; int v = _v[Count];
                int i = 0;
                while (true)
                {
                    int c = i * 2 + 1;
                    if (c >= Count) break;
                    if (c + 1 < Count && _p[c + 1] < _p[c]) c++;
                    if (_p[c] >= p) break;
                    _p[i] = _p[c]; _v[i] = _v[c];
                    i = c;
                }
                _p[i] = p; _v[i] = v;
            }
            return top;
        }
    }

    /// <summary>Seeded value noise for map generation (the view has its own for textures).</summary>
    public sealed class Noise2
    {
        readonly float[] _g;
        const int N = 128;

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

        /// <summary>Four octaves, result roughly 0..1.</summary>
        public float Fbm(float x, float y)
        {
            return Sample(x, y) * 0.5f + Sample(x * 2.03f + 17f, y * 2.03f + 5f) * 0.27f
                 + Sample(x * 4.1f + 3f, y * 4.1f + 29f) * 0.15f + Sample(x * 8.3f + 41f, y * 8.3f + 7f) * 0.08f;
        }

        /// <summary>Ridged: 1 on the creases, 0 far from them. Good for crevasses and ridgelines.</summary>
        public float Ridge(float x, float y)
        {
            float n = Sample(x, y) * 0.65f + Sample(x * 2.1f + 9f, y * 2.1f + 31f) * 0.35f;
            return 1f - Math.Abs(n * 2f - 1f);
        }
    }

    public static class Fmt
    {
        public static string Int(float v) => ((int)Math.Round(v)).ToString();

        public static string Time(float seconds)
        {
            int s = (int)seconds;
            return (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
        }
    }

    public static class MathS
    {
        public static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        public static float Dist(float ax, float az, float bx, float bz) { float dx = ax - bx, dz = az - bz; return (float)Math.Sqrt(dx * dx + dz * dz); }
        public static float Dist2(float ax, float az, float bx, float bz) { float dx = ax - bx, dz = az - bz; return dx * dx + dz * dz; }
        public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
