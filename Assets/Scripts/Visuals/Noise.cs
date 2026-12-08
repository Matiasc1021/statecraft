using UnityEngine;

namespace Deterrence.Visuals
{
    /// <summary>
    /// Tileable value noise and fractal sums, for generating textures and terrain at
    /// load time. Deterministic (seeded hash, no UnityEngine.Random), allocation-free,
    /// and fast enough to bake a 1024² ground map in well under a second.
    ///
    /// "Tileable": pass a <c>period</c> and the lattice wraps, so a texture made from
    /// it repeats without a seam.
    /// </summary>
    public static class Noise
    {
        static int Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = seed * 374761393 + x * 668265263 + y * 1274126177;
                h = (h ^ (h >> 13)) * 1274126177;
                return h ^ (h >> 16);
            }
        }

        static float Lattice(int x, int y, int seed) => (Hash(x, y, seed) & 0xFFFF) / 65535f;

        static int Wrap(int v, int p) { if (p <= 0) return v; v %= p; return v < 0 ? v + p : v; }

        static float Smooth(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        /// <summary>Value noise in [0,1]. period &lt;= 0 means non-repeating.</summary>
        public static float Value(float x, float y, int seed, int period = 0)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = Smooth(x - x0), fy = Smooth(y - y0);
            int xa = Wrap(x0, period), xb = Wrap(x0 + 1, period);
            int ya = Wrap(y0, period), yb = Wrap(y0 + 1, period);
            float a = Lattice(xa, ya, seed), b = Lattice(xb, ya, seed);
            float c = Lattice(xa, yb, seed), d = Lattice(xb, yb, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Fractal sum of octaves, in [0,1]. Period doubles with each octave so tiling survives.</summary>
        public static float Fbm(float x, float y, int seed, int octaves, int period = 0, float gain = 0.5f)
        {
            float sum = 0f, amp = 1f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum  += Value(x, y, seed + o * 1013, period) * amp;
                norm += amp;
                amp  *= gain;
                x *= 2f; y *= 2f;
                if (period > 0) period *= 2;
            }
            return sum / norm;
        }

        /// <summary>Ridged fractal: sharp creases. Good for rock, cracks, mountain ridges.</summary>
        public static float Ridged(float x, float y, int seed, int octaves, int period = 0)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                float n = 1f - Mathf.Abs(Value(x, y, seed + o * 733, period) * 2f - 1f);
                sum  += n * n * amp;
                norm += amp;
                amp  *= 0.5f;
                x *= 2f; y *= 2f;
                if (period > 0) period *= 2;
            }
            return sum / norm;
        }

        /// <summary>Cheap deterministic random in [0,1) for scatter decisions.</summary>
        public static float Rand(int i, int seed) => (Hash(i, i * 7 + 3, seed) & 0xFFFFFF) / 16777216f;
    }
}
