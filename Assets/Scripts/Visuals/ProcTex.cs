using System.Collections.Generic;
using UnityEngine;

namespace Deterrence.Visuals
{
    /// <summary>One physically based surface: albedo, tangent-space normal, and a mask (R metallic, A smoothness).</summary>
    public class TexSet
    {
        public Texture2D albedo;
        public Texture2D normal;
        public Texture2D mask;
        public Texture2D emission;
        /// <summary>Metres covered by one repeat of the texture.</summary>
        public Vector2 tileMetres = new Vector2(4f, 4f);
    }

    /// <summary>
    /// ── PROCEDURAL TEXTURE LIBRARY ──────────────────────────────────────
    /// Every surface in the game is generated here at first use: concrete, curtain
    /// wall, brick, corrugated metal, roofing, rock, ore, grass detail, smoke puffs.
    /// No texture assets, no downloads — the repo still runs from a fresh clone.
    ///
    /// Each generator writes a height field alongside the colour and derives the
    /// normal map from it, so light rakes across seams, mortar and ridges the way
    /// it would on a scanned material. Swap any set for a Poly Haven scan by
    /// assigning the same slots (see ArtOverrides).
    /// </summary>
    public static class ProcTex
    {
        static readonly Dictionary<string, TexSet> _cache = new Dictionary<string, TexSet>();

        public static TexSet Get(string id)
        {
            if (_cache.TryGetValue(id, out var t) && t != null && t.albedo != null) return t;
            t = Build(id);
            _cache[id] = t;
            return t;
        }

        static TexSet Build(string id)
        {
            switch (id)
            {
                case "concrete":     return Concrete(11, new Color(0.62f, 0.61f, 0.58f), 4f);
                case "concrete_dark":return Concrete(23, new Color(0.38f, 0.38f, 0.37f), 4f);
                case "facade":       return Facade(31, false);
                case "facade_lit":   return Facade(37, true);
                case "curtain":      return CurtainWall(41);
                case "brick":        return Brick(53);
                case "metal":        return Corrugated(61, new Color(0.64f, 0.67f, 0.70f));
                case "metal_dark":   return Corrugated(67, new Color(0.30f, 0.32f, 0.35f));
                case "roof":         return Roof(71);
                case "rock":         return Rock(83, new Color(0.47f, 0.45f, 0.42f), 0f);
                case "ore":          return Rock(89, new Color(0.45f, 0.33f, 0.25f), 1f);
                case "grass_detail": return GrassDetail(97);
                case "hazard":       return Hazard();
                case "bark":         return Bark(107);
                case "foliage":      return Foliage(113);
                case "hull":         return Hull(131, new Color(0.70f, 0.72f, 0.75f), false);
                case "hull_dark":    return Hull(137, new Color(0.22f, 0.24f, 0.28f), false);
                case "hull_lit":     return Hull(139, new Color(0.30f, 0.32f, 0.36f), true);
                case "grate":        return Grate(149);
                case "crystal":      return Crystal(151);
                default:             return Concrete(1, Color.grey, 4f);
            }
        }

        // ── Plumbing ──────────────────────────────────────────────────────

        public static Texture2D NewTexture(int size, bool linear, string name)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true, linear)
            {
                name       = name,
                wrapMode   = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
            };
            return t;
        }

        static Texture2D Finish(Texture2D t, Color32[] px)
        {
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>Tangent-space normal map from a wrapped height field.</summary>
        public static Texture2D NormalFromHeight(float[] h, int size, float strength, string name)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int yu = (y + 1) % size, yd = (y - 1 + size) % size;
                for (int x = 0; x < size; x++)
                {
                    int xr = (x + 1) % size, xl = (x - 1 + size) % size;
                    float dx = (h[y * size + xr] - h[y * size + xl]) * strength;
                    float dy = (h[yu * size + x] - h[yd * size + x]) * strength;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    px[y * size + x] = new Color32((byte)((n.x * 0.5f + 0.5f) * 255f), (byte)((n.y * 0.5f + 0.5f) * 255f),
                                                   (byte)((n.z * 0.5f + 0.5f) * 255f), 255);
                }
            }
            return Finish(NewTexture(size, true, name), px);
        }

        static Texture2D MaskTexture(float[] metallic, float[] smooth, int size, string name)
        {
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++)
                px[i] = new Color32((byte)(Mathf.Clamp01(metallic[i]) * 255f), 0, 0, (byte)(Mathf.Clamp01(smooth[i]) * 255f));
            return Finish(NewTexture(size, true, name), px);
        }

        static Color32 C(Color c) => new Color32((byte)(Mathf.Clamp01(c.r) * 255f), (byte)(Mathf.Clamp01(c.g) * 255f), (byte)(Mathf.Clamp01(c.b) * 255f), 255);

        static TexSet Assemble(string name, Color32[] albedo, float[] height, float normalStrength, float[] metal, float[] smooth, int size, Vector2 tile, Color32[] emission = null)
        {
            var set = new TexSet
            {
                albedo     = Finish(NewTexture(size, false, name + "_albedo"), albedo),
                normal     = NormalFromHeight(height, size, normalStrength, name + "_normal"),
                mask       = MaskTexture(metal, smooth, size, name + "_mask"),
                tileMetres = tile,
            };
            if (emission != null) set.emission = Finish(NewTexture(size, false, name + "_emission"), emission);
            return set;
        }

        // ── Surfaces ──────────────────────────────────────────────────────

        /// <summary>Cast-in-place concrete: formwork panel seams, tie holes, rain streaks.</summary>
        static TexSet Concrete(int seed, Color baseCol, float tile)
        {
            const int S = 256;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            float panelW = S / 2f, panelH = S / 3f;            // 2 x 3 panels per 4 m tile
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = x / (float)S, v = y / (float)S;
                float n  = Noise.Fbm(u * 8f, v * 8f, seed, 5, 8);
                float st = Noise.Fbm(u * 3f, v * 24f, seed + 5, 3, 3);          // vertical rain streaks
                float sx = Mathf.Abs((x % panelW) - panelW * 0.5f) / (panelW * 0.5f);
                float sy = Mathf.Abs((y % panelH) - panelH * 0.5f) / (panelH * 0.5f);
                float seam = Mathf.Max(Mathf.SmoothStep(0.96f, 1f, sx), Mathf.SmoothStep(0.97f, 1f, sy));
                float px = x % panelW, py = y % panelH;
                bool tie = (Mathf.Abs(px - panelW * 0.25f) < 2f || Mathf.Abs(px - panelW * 0.75f) < 2f)
                        && (Mathf.Abs(py - panelH * 0.25f) < 2f || Mathf.Abs(py - panelH * 0.75f) < 2f);

                float shade = 0.86f + n * 0.22f - Mathf.Max(0f, st - 0.55f) * 0.5f - seam * 0.18f - (tie ? 0.25f : 0f);
                alb[y * S + x] = C(baseCol * shade);
                h[y * S + x]   = n * 0.6f - seam * 0.8f - (tie ? 0.6f : 0f);
                m[y * S + x]   = 0f;
                sm[y * S + x]  = 0.18f + n * 0.12f;
            }
            return Assemble("concrete" + seed, alb, h, 3f, m, sm, S, new Vector2(tile, tile));
        }

        /// <summary>
        /// Office facade: 4 bays x 4 floors per tile (12 m x 12.8 m), recessed glazing,
        /// spandrel panels and mullions. The lit variant turns some windows on.
        /// </summary>
        static TexSet Facade(int seed, bool lit)
        {
            const int S = 512;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            var em = lit ? new Color32[S * S] : null;
            int bay = S / 4, floor = S / 4;
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int bx = x / bay, by = y / floor;
                float lx = (x % bay) / (float)bay, ly = (y % floor) / (float)floor;
                float n = Noise.Fbm(x / 64f, y / 64f, seed, 4, S / 64);
                bool glass   = lx > 0.10f && lx < 0.90f && ly > 0.28f && ly < 0.92f;
                bool mullion = glass && (Mathf.Abs(lx - 0.5f) < 0.012f || Mathf.Abs(ly - 0.62f) < 0.01f);
                bool frame   = glass && !mullion && (lx < 0.12f || lx > 0.88f || ly < 0.30f || ly > 0.90f);
                float i = y * S + x;

                Color c; float hh, met, smo;
                if (mullion || frame) { c = new Color(0.20f, 0.21f, 0.23f); hh = 0.2f; met = 0.8f; smo = 0.55f; }
                else if (glass)
                {
                    float sky = Mathf.Lerp(0.16f, 0.34f, ly) + n * 0.05f;
                    c = new Color(sky * 0.75f, sky * 0.88f, sky * 1.05f);
                    hh = -0.6f; met = 0.35f; smo = 0.93f;
                }
                else
                {
                    float band = ly < 0.28f ? 0.92f : 1f;                        // spandrel slightly darker
                    c = new Color(0.72f, 0.71f, 0.68f) * (band * (0.9f + n * 0.18f));
                    hh = 0.5f + n * 0.2f; met = 0f; smo = 0.3f;
                }
                int idx = (int)i;
                alb[idx] = C(c); h[idx] = hh; m[idx] = met; sm[idx] = smo;
                if (em != null)
                {
                    bool on = glass && !mullion && !frame && Noise.Rand(bx * 13 + by * 101, seed) > 0.55f;
                    float warm = 0.55f + Noise.Rand(bx * 7 + by * 29, seed + 3) * 0.45f;
                    em[idx] = on ? C(new Color(1f, 0.82f, 0.55f) * warm) : new Color32(0, 0, 0, 255);
                }
            }
            return Assemble(lit ? "facade_lit" : "facade", alb, h, 4f, m, sm, S, new Vector2(12f, 12.8f), em);
        }

        /// <summary>Full-height glazing: reflective blue glass on a 1.5 m x 3.2 m grid.</summary>
        static TexSet CurtainWall(int seed)
        {
            const int S = 512;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            int colW = S / 8, rowH = S / 4;
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                bool mull = (x % colW) < 3 || (y % rowH) < 4;
                float tint = Noise.Value(x / (float)colW, y / (float)rowH, seed, 8) * 0.08f;
                int i = y * S + x;
                if (mull) { alb[i] = C(new Color(0.55f, 0.57f, 0.60f)); h[i] = 0.4f; m[i] = 0.9f; sm[i] = 0.6f; }
                else
                {
                    float g = 0.18f + (y % rowH) / (float)rowH * 0.12f + tint;
                    alb[i] = C(new Color(g * 0.7f, g * 0.92f, g * 1.15f)); h[i] = 0f; m[i] = 0.55f; sm[i] = 0.96f;
                }
            }
            return Assemble("curtain", alb, h, 3f, m, sm, S, new Vector2(12f, 12.8f));
        }

        /// <summary>Running-bond brick, 0.25 x 0.075 m units with recessed mortar.</summary>
        static TexSet Brick(int seed)
        {
            const int S = 256;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            float bw = S / 8f, bh = S / 26.6f;                                     // tile = 2 m
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int row = Mathf.FloorToInt(y / bh);
                float ox = (row % 2 == 0) ? 0f : bw * 0.5f;
                float lx = ((x + ox) % bw), ly = y % bh;
                bool mortar = lx < 2.2f || ly < 1.6f;
                int id = row * 31 + Mathf.FloorToInt((x + ox) / bw);
                float v = Noise.Rand(id, seed);
                float n = Noise.Fbm(x / 16f, y / 16f, seed, 3, S / 16);
                int i = y * S + x;
                if (mortar) { alb[i] = C(new Color(0.62f, 0.60f, 0.56f) * (0.9f + n * 0.2f)); h[i] = -0.8f; sm[i] = 0.1f; }
                else
                {
                    var c = Color.Lerp(new Color(0.50f, 0.24f, 0.17f), new Color(0.66f, 0.36f, 0.25f), v) * (0.85f + n * 0.3f);
                    alb[i] = C(c); h[i] = 0.3f + n * 0.3f; sm[i] = 0.22f;
                }
                m[i] = 0f;
            }
            return Assemble("brick", alb, h, 5f, m, sm, S, new Vector2(2f, 2f));
        }

        /// <summary>Corrugated sheet cladding: vertical ridges every 0.2 m.</summary>
        static TexSet Corrugated(int seed, Color col)
        {
            const int S = 256;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float ridge = Mathf.Sin(x / (float)S * Mathf.PI * 2f * 20f);        // 20 ridges per 4 m
                float n = Noise.Fbm(x / 32f, y / 32f, seed, 4, S / 32);
                float rust = Mathf.SmoothStep(0.62f, 0.8f, Noise.Fbm(x / 48f, y / 20f, seed + 9, 3, S / 48));
                var c = Color.Lerp(col * (0.9f + n * 0.15f + ridge * 0.05f), new Color(0.45f, 0.30f, 0.20f), rust * 0.6f);
                int i = y * S + x;
                alb[i] = C(c); h[i] = ridge * 0.9f; m[i] = 0.7f * (1f - rust); sm[i] = 0.45f - rust * 0.3f + n * 0.1f;
            }
            return Assemble("metal" + seed, alb, h, 2.5f, m, sm, S, new Vector2(4f, 4f));
        }

        /// <summary>Flat roof membrane with gravel speckle and tar seams.</summary>
        static TexSet Roof(int seed)
        {
            const int S = 256;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float n = Noise.Fbm(x / 8f, y / 8f, seed, 3, S / 8);
                float seam = (y % 64) < 2 ? 1f : 0f;
                float g = 0.26f + n * 0.12f - seam * 0.08f;
                int i = y * S + x;
                alb[i] = C(new Color(g, g, g * 1.02f)); h[i] = n; m[i] = 0f; sm[i] = 0.12f + seam * 0.3f;
            }
            return Assemble("roof", alb, h, 2f, m, sm, S, new Vector2(4f, 4f));
        }

        /// <summary>Weathered rock; the ore variant carries rust-coloured mineral veins.</summary>
        static TexSet Rock(int seed, Color col, float ore)
        {
            const int S = 256;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = x / (float)S, v = y / (float)S;
                float r = Noise.Ridged(u * 4f, v * 4f, seed, 5, 4);
                float n = Noise.Fbm(u * 16f, v * 16f, seed + 3, 3, 16);
                float vein = ore > 0f ? Mathf.SmoothStep(0.72f, 0.9f, Noise.Ridged(u * 3f, v * 3f, seed + 17, 3, 3)) : 0f;
                var c = col * (0.7f + r * 0.35f + n * 0.15f);
                c = Color.Lerp(c, new Color(0.72f, 0.42f, 0.22f), vein);
                int i = y * S + x;
                alb[i] = C(c); h[i] = r + n * 0.3f; m[i] = vein * 0.5f; sm[i] = 0.18f + vein * 0.35f;
            }
            return Assemble("rock" + seed, alb, h, 6f, m, sm, S, new Vector2(3f, 3f));
        }

        /// <summary>Neutral-grey detail map (URP "multiply x2") that adds blade-scale variation to the baked ground.</summary>
        static TexSet GrassDetail(int seed)
        {
            const int S = 256;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float blades = Noise.Fbm(x / 3f, y / 9f, seed, 3, S / 3);
                float clumps = Noise.Fbm(x / 24f, y / 24f, seed + 4, 3, S / 24);
                float g = 0.5f + (blades - 0.5f) * 0.35f + (clumps - 0.5f) * 0.25f;
                int i = y * S + x;
                alb[i] = C(new Color(g, g, g)); h[i] = blades * 0.7f + clumps * 0.3f; m[i] = 0f; sm[i] = 0.1f;
            }
            return Assemble("grass_detail", alb, h, 4f, m, sm, S, new Vector2(3f, 3f));
        }

        static TexSet Hazard()
        {
            const int S = 128;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                bool yellow = ((x + y) / (S / 4)) % 2 == 0;
                int i = y * S + x;
                alb[i] = C(yellow ? new Color(0.92f, 0.72f, 0.10f) : new Color(0.08f, 0.08f, 0.08f));
                h[i] = 0f; m[i] = 0.2f; sm[i] = 0.5f;
            }
            return Assemble("hazard", alb, h, 1f, m, sm, S, new Vector2(1f, 1f));
        }

        static TexSet Bark(int seed)
        {
            const int S = 128;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float r = Noise.Ridged(x / 10f, y / 40f, seed, 3, S / 10);
                int i = y * S + x;
                alb[i] = C(new Color(0.30f, 0.23f, 0.17f) * (0.7f + r * 0.5f)); h[i] = r; m[i] = 0f; sm[i] = 0.12f;
            }
            return Assemble("bark", alb, h, 4f, m, sm, S, new Vector2(1f, 2f));
        }

        /// <summary>Leaf-cluster breakup for canopies: white-ish so the material colour sets the species tint.</summary>
        static TexSet Foliage(int seed)
        {
            const int S = 128;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float n = Noise.Fbm(x / 6f, y / 6f, seed, 4, S / 6);
                float g = 0.65f + n * 0.5f;
                int i = y * S + x;
                alb[i] = C(new Color(g, g, g)); h[i] = n; m[i] = 0f; sm[i] = 0.2f + n * 0.15f;
            }
            return Assemble("foliage", alb, h, 6f, m, sm, S, new Vector2(2f, 2f));
        }

        /// <summary>
        /// Sci-fi hull plating: an irregular grid of panels with recessed seams, bolt
        /// rows, grime in the seams and, for the lit variant, glowing service slots in
        /// the emission map (tinted by the material's emission colour).
        /// </summary>
        static TexSet Hull(int seed, Color col, bool lit)
        {
            const int S = 512;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            var em = lit ? new Color32[S * S] : null;
            // Panel layout: columns of varying width, each split into rows of varying height.
            var colEdges = new List<int> { 0 };
            int cx0 = 0; int k = 0;
            while (cx0 < S) { cx0 += 48 + (int)(Noise.Rand(k++, seed) * 4f) * 32; colEdges.Add(Mathf.Min(S, cx0)); }
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int ci = 0; while (ci < colEdges.Count - 2 && x >= colEdges[ci + 1]) ci++;
                int c0 = colEdges[ci], c1 = colEdges[ci + 1];
                int rowH = 64 + (int)(Noise.Rand(ci * 13 + 5, seed) * 3f) * 32;
                int ry = (y + ci * 37) % rowH;
                int panelId = ci * 97 + (y + ci * 37) / rowH;
                float dx = Mathf.Min(x - c0, c1 - 1 - x), dy = Mathf.Min(ry, rowH - 1 - ry);
                float edge = Mathf.Min(dx, dy);
                float seam = edge < 2f ? 1f : 0f;
                float bevel = Mathf.Clamp01(edge / 6f);
                float tone = 0.86f + Noise.Rand(panelId, seed + 3) * 0.22f;
                float n = Noise.Fbm(x / 24f, y / 24f, seed, 4, S / 24);
                float scratch = Noise.Ridged(x / 6f, y / 90f, seed + 7, 2, S / 6);
                bool bolt = edge > 3f && edge < 7f && ((dx < 7f && (y % 24) < 4 && (x - c0 < 7 || c1 - x < 8)) || (dy < 7f && (x % 24) < 4 && (ry < 7 || rowH - ry < 8)));
                float grime = Mathf.Clamp01(1f - edge / 10f) * 0.35f;
                var c = col * (tone * (0.92f + n * 0.12f) - grime - seam * 0.45f + scratch * 0.04f);
                if (bolt) c *= 0.75f;
                int i = y * S + x;
                alb[i] = C(c);
                h[i] = bevel * 0.6f - seam * 0.6f + (bolt ? 0.35f : 0f) + n * 0.08f;
                m[i] = 0.75f - grime;
                sm[i] = 0.55f + n * 0.15f - grime * 0.6f - seam * 0.3f + scratch * 0.1f;
                if (lit)
                {
                    bool slot = (panelId % 5 == 0) && dy > 10f && dy < 14f && dx > 10f;
                    bool window = (panelId % 7 == 3) && dy > 14f && dx > 12f && ((x / 10) % 3 != 2);
                    em[i] = slot || window ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 255);
                    if (slot || window) { alb[i] = C(new Color(0.08f, 0.09f, 0.1f)); h[i] -= 0.3f; sm[i] = 0.9f; }
                }
            }
            return Assemble("hull" + seed, alb, h, 3f, m, sm, S, new Vector2(4f, 4f), em);
        }

        /// <summary>Floor grating: a square mesh of bars over darkness.</summary>
        static TexSet Grate(int seed)
        {
            const int S = 256;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                bool bar = (x % 16) < 4 || (y % 16) < 4;
                float n = Noise.Fbm(x / 16f, y / 16f, seed, 3, S / 16);
                int i = y * S + x;
                alb[i] = C(bar ? new Color(0.45f, 0.46f, 0.48f) * (0.85f + n * 0.3f) : new Color(0.04f, 0.04f, 0.05f));
                h[i] = bar ? 1f : 0f; m[i] = bar ? 0.85f : 0f; sm[i] = bar ? 0.5f : 0.1f;
            }
            return Assemble("grate", alb, h, 4f, m, sm, S, new Vector2(1f, 1f));
        }

        /// <summary>Faceted crystal: sharp internal planes and bright flecks. Tint with the material colour.</summary>
        static TexSet Crystal(int seed)
        {
            const int S = 256;
            var alb = new Color32[S * S]; var h = new float[S * S]; var m = new float[S * S]; var sm = new float[S * S];
            var em = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float r = Noise.Ridged(x / 40f, y / 40f, seed, 4, S / 40);
                float fleck = Noise.Value(x / 2f, y / 2f, seed + 9, S / 2) > 0.93f ? 1f : 0f;
                float g = 0.55f + r * 0.45f;
                int i = y * S + x;
                alb[i] = C(new Color(g, g, g));
                h[i] = r; m[i] = 0.1f; sm[i] = 0.92f;
                byte e = (byte)(Mathf.Clamp01(r * r * 0.9f + fleck) * 255f);
                em[i] = new Color32(e, e, e, 255);
            }
            return Assemble("crystal", alb, h, 3f, m, sm, S, new Vector2(1.5f, 1.5f), em);
        }

        // ── Particles ─────────────────────────────────────────────────────

        static Texture2D _puff;

        /// <summary>Soft round puff with a noisy edge, alpha in the A channel.</summary>
        public static Texture2D Puff
        {
            get
            {
                if (_puff != null) return _puff;
                const int S = 64;
                var px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x - S * 0.5f) / (S * 0.5f), dy = (y - S * 0.5f) / (S * 0.5f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float n = Noise.Fbm(x / 8f, y / 8f, 5, 3);
                    float a = Mathf.Clamp01(1f - d * (0.85f + n * 0.4f));
                    a = a * a;
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
                _puff = NewTexture(S, false, "puff");
                _puff.wrapMode = TextureWrapMode.Clamp;
                _puff.SetPixels32(px);
                _puff.Apply(true, true);
                return _puff;
            }
        }
    }
}
