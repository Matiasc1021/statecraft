using UnityEngine;

namespace Deterrence.Visuals
{
    /// <summary>
    /// ── SKY ─────────────────────────────────────────────────────────────
    /// Paints each battlefield's sky into one HDR latitude/longitude texture for
    /// Unity's Panoramic skybox: a gradient, nebula clouds, a star field and the
    /// map's landmark — the black hole over the Black Domain, three suns over the
    /// Three-Sun System, Charon hanging over Pluto. HDR values above 1 make the suns
    /// and the photon ring bloom.
    ///
    /// The suns are drawn where the directional lights actually come from, so the
    /// shadows on the ground agree with the sky.
    /// </summary>
    public static class SkyBuilder
    {
        const int Wd = 2048, Ht = 1024;

        public static Material Build(MapLook look)
        {
            var tex = new Texture2D(Wd, Ht, TextureFormat.RGBAHalf, false, true)
            {
                name = "DE_Sky_" + look.id, wrapModeU = TextureWrapMode.Repeat, wrapModeV = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear, anisoLevel = 1,
            };
            var px = new Color[Wd * Ht];
            int seed = look.id.GetHashCode() & 0xFFFF;

            Vector3 sun1 = SunDir(look.sunEuler), sun2 = SunDir(look.sun2Euler), sun3 = SunDir(look.sun3Euler);
            Vector3 landmark = Dir(look.id == "black_domain" ? 300f : 230f, look.id == "black_domain" ? 16f : 28f);
            Vector3 bandAxis = new Vector3(0.35f, 0.82f, 0.45f).normalized;

            System.Threading.Tasks.Parallel.For(0, Ht, y =>
            {
                float v = (y + 0.5f) / Ht;
                float lat = (1f - v) * Mathf.PI;
                float sinLat = Mathf.Sin(lat), cosLat = Mathf.Cos(lat);
                for (int x = 0; x < Wd; x++)
                {
                    float u = (x + 0.5f) / Wd;
                    float lon = (0.5f - u) * 2f * Mathf.PI;
                    var d = new Vector3(sinLat * Mathf.Cos(lon), cosLat, sinLat * Mathf.Sin(lon));
                    px[y * Wd + x] = Shade(look, d, u, v, x, y, seed, sun1, sun2, sun3, landmark, bandAxis);
                }
            });
            tex.SetPixels(px);
            tex.Apply(false, true);

            var sh = Shader.Find("Skybox/Panoramic");
            if (sh == null) return null;
            var m = new Material(sh) { name = "DE_Sky" };
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_Exposure", 1f);
            m.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 1f));   // 0.5 grey is the shader's neutral
            m.SetFloat("_Rotation", 0f);
            return m;
        }

        static Vector3 SunDir(Vector3 euler) => -(Quaternion.Euler(euler) * Vector3.forward);

        static Vector3 Dir(float azimuthDeg, float elevationDeg)
        {
            float a = azimuthDeg * Mathf.Deg2Rad, e = elevationDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
        }

        static Color Shade(MapLook L, Vector3 d, float u, float v, int x, int y, int seed,
                           Vector3 sun1, Vector3 sun2, Vector3 sun3, Vector3 landmark, Vector3 bandAxis)
        {
            float elev = d.y;
            // Base gradient: horizon glow fading to the zenith; below the horizon, deep space.
            float t = Mathf.Pow(Mathf.Clamp01(elev), 0.45f);
            Color c = Color.Lerp(L.skyHorizon, L.skyTop, t);
            if (elev < 0f) c = Color.Lerp(L.skyHorizon * 0.6f, L.skyTop * 0.5f, Mathf.Pow(Mathf.Clamp01(-elev * 2.5f), 0.5f));

            // Nebula: two layers of tileable cloud, concentrated along a galactic band.
            float band = 1f - Mathf.Abs(Vector3.Dot(d, bandAxis));
            band = Mathf.Pow(Mathf.Clamp01(band), 3f);
            float n1 = Noise.Fbm(u * 10f, v * 5f, seed, 5, 10);
            float n2 = Noise.Fbm(u * 22f + 3f, v * 11f, seed + 11, 4, 22);
            float neb = Mathf.Clamp01((n1 - 0.42f) * 2.2f) * (0.25f + band * 1.2f);
            c += Color.Lerp(L.nebulaA, L.nebulaB, n2) * neb * (L.id == "three_suns" ? 0.35f : 0.55f);

            // Stars: sparse hashed points, a few bright ones, fewer near a bright horizon.
            float starMask = Mathf.Clamp01(1f - t * 0.2f) * (L.id == "three_suns" ? Mathf.Clamp01(elev * 3f) : 1f);
            float h = Noise.Rand(x * 7919 + y * 104729, seed);
            float thresh = 1f - 0.0042f * L.starDensity * (1f + band * 2.5f);
            if (h > thresh)
            {
                float b = (h - thresh) / (1f - thresh);
                float bright = 0.6f + b * b * 9f;
                float tint = Noise.Rand(x * 31 + y * 17, seed + 5);
                var sc = tint < 0.3f ? new Color(0.75f, 0.85f, 1f) : tint > 0.85f ? new Color(1f, 0.8f, 0.6f) : Color.white;
                c += sc * bright * starMask;
            }

            // Suns where the lights come from.
            c += Sun(d, sun1, L.sunColour, L.id == "pluto" ? 0.006f : 0.035f, L.sunIntensity * (L.id == "pluto" ? 40f : 14f), L.id == "pluto" ? 0.06f : 0.25f);
            if (L.id == "three_suns")
            {
                c += Sun(d, sun2, L.sun2Colour, 0.05f, 9f, 0.3f);
                c += Sun(d, sun3, L.sun3Colour, 0.022f, 12f, 0.18f);
            }

            if (L.id == "black_domain") c = BlackHole(d, landmark, c, seed);
            if (L.id == "pluto") c = Moon(d, landmark, sun1, c, seed);
            return c;
        }

        static Color Sun(Vector3 d, Vector3 sun, Color col, float radius, float intensity, float halo)
        {
            float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, sun), -1f, 1f));
            float disc = ang < radius ? 1f : 0f;
            float glow = Mathf.Exp(-ang / Mathf.Max(0.001f, halo)) * 0.5f + Mathf.Exp(-ang / (radius * 3f)) * 1.5f;
            return col * (disc * intensity + glow * intensity * 0.12f);
        }

        /// <summary>Black disc, thin HDR photon ring, and a tilted accretion disk that wraps over the top (lensed).</summary>
        static Color BlackHole(Vector3 d, Vector3 centre, Color behind, int seed)
        {
            float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, centre), -1f, 1f));
            const float R = 0.085f;
            // Local frame on the sky around the hole.
            var right = Vector3.Cross(Vector3.up, centre).normalized;
            var up = Vector3.Cross(centre, right).normalized;
            float lx = Vector3.Dot(d, right), ly = Vector3.Dot(d, up);
            float tilt = 0.18f;
            // Accretion disk: an ellipse band, brighter on the approaching side.
            float ex = lx / (R * 3.4f), ey = (ly - lx * 0.08f) / (R * 3.4f * tilt);
            float er = Mathf.Sqrt(ex * ex + ey * ey);
            float diskBand = Mathf.Clamp01(1f - Mathf.Abs(er - 0.62f) / 0.36f);
            float doppler = 0.6f + 0.8f * Mathf.Clamp01(0.5f - lx / (R * 6f));
            float streak = 0.75f + 0.25f * Noise.Fbm(Mathf.Atan2(ey, ex) * 6f, er * 20f, seed + 21, 3);
            Color disk = Color.Lerp(new Color(1f, 0.45f, 0.15f), new Color(1f, 0.9f, 0.75f), diskBand) * diskBand * diskBand * 7f * doppler * streak;
            // Lensed arc over the top and bottom of the shadow.
            float arc = Mathf.Clamp01(1f - Mathf.Abs(ang - R * 1.45f) / (R * 0.35f)) * Mathf.Clamp01(Mathf.Abs(ly) / R);
            Color lensed = new Color(1f, 0.7f, 0.45f) * arc * arc * 3.5f;
            float ring = Mathf.Exp(-Mathf.Abs(ang - R * 1.04f) / (R * 0.03f));
            Color photon = new Color(1f, 0.92f, 1f) * ring * 9f;

            Color c = behind;
            if (ang < R) c = Color.black;                       // the shadow
            bool front = ly < 0f || er > 1f || ang > R;           // disk passes in front of the lower half
            if (front) c += disk;
            c += lensed + photon;
            c += new Color(0.55f, 0.25f, 0.9f) * Mathf.Exp(-ang / (R * 4f)) * 0.25f;
            return c;
        }

        /// <summary>Charon: a big grey moon with craters, lit from the sun's side.</summary>
        static Color Moon(Vector3 d, Vector3 centre, Vector3 sun, Color behind, int seed)
        {
            float ang = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, centre), -1f, 1f));
            const float R = 0.11f;
            if (ang > R * 1.02f) return behind + new Color(0.3f, 0.4f, 0.6f) * Mathf.Exp(-(ang - R) / 0.02f) * 0.08f;
            var right = Vector3.Cross(Vector3.up, centre).normalized;
            var up = Vector3.Cross(centre, right).normalized;
            float lx = Vector3.Dot(d, right) / R, ly = Vector3.Dot(d, up) / R;
            float lz = Mathf.Sqrt(Mathf.Max(0f, 1f - lx * lx - ly * ly));
            float shade = Mathf.Clamp01(Vector3.Dot(new Vector3(lx, ly, lz), new Vector3(-0.6f, 0.35f, 0.7f).normalized));
            float crater = Noise.Ridged(lx * 3f + 5f, ly * 3f + 9f, seed + 3, 4);
            float mare = Noise.Fbm(lx * 1.6f + 2f, ly * 1.6f, seed + 7, 4);
            float g = 0.32f + mare * 0.25f - crater * crater * 0.12f;
            float edge = Mathf.SmoothStep(0f, 0.08f, 1f - Mathf.Sqrt(lx * lx + ly * ly));
            var col = new Color(g, g * 0.98f, g * 1.02f) * (0.04f + shade * 1.6f);
            return Color.Lerp(behind, col, edge);
        }
    }
}
