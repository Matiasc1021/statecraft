using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── MAP GENERATION ──────────────────────────────────────────────────
    /// The three battlefields, built from code and a seed. Each returns a terrain
    /// grid: Void is the "sea" (troops cannot cross, transports can), Star is
    /// solid light nobody crosses, everything else is land of rising cost.
    ///
    ///   black_domain  one sealed disc of slow space, pocked with dark lakes
    ///   three_suns    three stars with debris rings, joined by thin bridges
    ///   pluto         Pluto, Charon and a scatter of Kuiper bodies
    /// </summary>
    public static class MapGen
    {
        public static Terrain[] Generate(MapDef map, int seed)
        {
            var rng = new Rng(seed);
            int w = map.width, h = map.height;
            var t = new Terrain[w * h];
            switch (map.id)
            {
                case "black_domain": BlackDomain(t, w, h, rng); break;
                case "three_suns":   ThreeSuns(t, w, h, rng);   break;
                default:             Pluto(t, w, h, rng);       break;
            }
            // Nothing owns the outermost ring: keeps every neighbour lookup in bounds cheap to reason about.
            for (int x = 0; x < w; x++) { t[x] = Terrain.Void; t[(h - 1) * w + x] = Terrain.Void; }
            for (int y = 0; y < h; y++) { t[y * w] = Terrain.Void; t[y * w + w - 1] = Terrain.Void; }
            RemoveSpecks(t, w, h);
            return t;
        }

        static Terrain Relief(float n, float plainsBelow, float highlandBelow)
            => n < plainsBelow ? Terrain.Plains : n < highlandBelow ? Terrain.Highland : Terrain.Mountain;

        // ── Black Domain ──────────────────────────────────────────────────

        static void BlackDomain(Terrain[] t, int w, int h, Rng rng)
        {
            var coast = new Noise2(rng); var relief = new Noise2(rng); var lakes = new Noise2(rng);
            float cx = w * 0.5f, cy = h * 0.5f, rx = w * 0.46f, ry = h * 0.46f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float dx = (x - cx) / rx, dy = (y - cy) / ry;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    float edge = 0.86f + (coast.Fbm(x * 0.045f, y * 0.045f) - 0.5f) * 0.34f;
                    if (d > edge) continue;
                    // Dark lakes: holes in the domain that split the fronts.
                    float lake = lakes.Fbm(x * 0.035f + 40f, y * 0.035f);
                    if (lake > 0.70f && d < edge - 0.08f) continue;
                    // Slow space: mostly highland, plains only in pockets.
                    t[y * w + x] = Relief(relief.Fbm(x * 0.06f, y * 0.06f), 0.40f, 0.66f);
                }
        }

        // ── Three-Sun System ──────────────────────────────────────────────

        static void ThreeSuns(Terrain[] t, int w, int h, Rng rng)
        {
            var coast = new Noise2(rng); var relief = new Noise2(rng);
            float[] sx = { w * 0.24f, w * 0.76f, w * 0.50f };
            float[] sy = { h * 0.30f, h * 0.30f, h * 0.74f };
            float sunR = h * 0.065f, ringOuter = h * 0.33f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float n = (coast.Fbm(x * 0.05f, y * 0.05f) - 0.5f);
                    float best = 1e9f;
                    for (int s = 0; s < 3; s++)
                    {
                        float dx = x - sx[s], dy = y - sy[s];
                        float d = (float)Math.Sqrt(dx * dx + dy * dy);
                        if (d < best) best = d;
                    }
                    int i = y * w + x;
                    if (best < sunR) { t[i] = Terrain.Star; continue; }
                    bool land = best < ringOuter + n * 22f && best > sunR + 3f;
                    // Bridges between the three systems.
                    if (!land) land = NearSegment(x, y, sx[0], sy[0], sx[1], sy[1], 5f + n * 8f)
                                   || NearSegment(x, y, sx[1], sy[1], sx[2], sy[2], 5f + n * 8f)
                                   || NearSegment(x, y, sx[2], sy[2], sx[0], sy[0], 5f + n * 8f);
                    if (!land) continue;
                    // Scorched mountains hug each sun, plains in the temperate band, rubble outside.
                    float heat = best / ringOuter;
                    float r = relief.Fbm(x * 0.07f, y * 0.07f);
                    if (heat < 0.34f)      t[i] = r > 0.35f ? Terrain.Mountain : Terrain.Highland;
                    else if (heat < 0.80f) t[i] = Relief(r, 0.58f, 0.80f);
                    else                   t[i] = Relief(r, 0.35f, 0.72f);
                }
        }

        static bool NearSegment(float px, float py, float ax, float ay, float bx, float by, float width)
        {
            float vx = bx - ax, vy = by - ay;
            float len2 = vx * vx + vy * vy;
            float u = len2 <= 0f ? 0f : ((px - ax) * vx + (py - ay) * vy) / len2;
            if (u < 0f) u = 0f; else if (u > 1f) u = 1f;
            float dx = px - (ax + vx * u), dy = py - (ay + vy * u);
            return dx * dx + dy * dy < width * width;
        }

        // ── Pluto surroundings ────────────────────────────────────────────

        static void Pluto(Terrain[] t, int w, int h, Rng rng)
        {
            var coast = new Noise2(rng); var relief = new Noise2(rng);
            var bx = new List<float>(); var by = new List<float>(); var br = new List<float>();
            bx.Add(w * 0.36f); by.Add(h * 0.52f); br.Add(h * 0.36f);     // Pluto
            bx.Add(w * 0.74f); by.Add(h * 0.36f); br.Add(h * 0.19f);     // Charon
            int tries = 0;
            while (bx.Count < 16 && tries++ < 600)                       // Kuiper bodies
            {
                float x = rng.Range(w * 0.05f, w * 0.95f), y = rng.Range(h * 0.07f, h * 0.93f), r = rng.Range(h * 0.035f, h * 0.085f);
                bool ok = true;
                for (int i = 0; i < bx.Count && ok; i++)
                {
                    float dx = x - bx[i], dy = y - by[i];
                    if (Math.Sqrt(dx * dx + dy * dy) < r + br[i] + 5f) ok = false;
                }
                if (ok) { bx.Add(x); by.Add(y); br.Add(r); }
            }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float n = coast.Fbm(x * 0.06f, y * 0.06f) - 0.5f;
                    bool land = false;
                    for (int i = 0; i < bx.Count && !land; i++)
                    {
                        float dx = x - bx[i], dy = y - by[i];
                        float d = (float)Math.Sqrt(dx * dx + dy * dy);
                        land = d < br[i] * (1f + n * (i < 2 ? 0.22f : 0.5f));
                    }
                    if (!land) continue;
                    // Ice plains broken by ridges.
                    t[y * w + x] = Relief(relief.Fbm(x * 0.05f + 9f, y * 0.05f), 0.56f, 0.74f);
                }
        }

        // ── Clean-up ──────────────────────────────────────────────────────

        /// <summary>Drop land specks of under 6 tiles: nobody can spawn or build on them and they read as noise.</summary>
        static void RemoveSpecks(Terrain[] t, int w, int h)
        {
            var seen = new bool[t.Length];
            var stack = new List<int>();
            var comp = new List<int>();
            for (int s = 0; s < t.Length; s++)
            {
                if (seen[s] || !IsLand(t[s])) continue;
                stack.Clear(); comp.Clear();
                stack.Add(s); seen[s] = true;
                while (stack.Count > 0)
                {
                    int c = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1);
                    comp.Add(c);
                    int x = c % w, y = c / w;
                    if (x > 0)     Visit(c - 1, t, seen, stack);
                    if (x < w - 1) Visit(c + 1, t, seen, stack);
                    if (y > 0)     Visit(c - w, t, seen, stack);
                    if (y < h - 1) Visit(c + w, t, seen, stack);
                }
                if (comp.Count < 6) for (int i = 0; i < comp.Count; i++) t[comp[i]] = Terrain.Void;
            }
        }

        static void Visit(int n, Terrain[] t, bool[] seen, List<int> stack)
        {
            if (seen[n] || !IsLand(t[n])) return;
            seen[n] = true; stack.Add(n);
        }

        public static bool IsLand(Terrain t) => t == Terrain.Plains || t == Terrain.Highland || t == Terrain.Mountain;
    }
}
