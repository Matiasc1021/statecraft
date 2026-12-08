using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Deterrence.Sim;

namespace Deterrence.Visuals
{
    /// <summary>
    /// ── TERRAIN ─────────────────────────────────────────────────────────
    /// The battlefield as one mesh: the sim's height field at one vertex per
    /// metre, plus a skirt that drops off every edge into space (each map is a
    /// plate adrift under its own sky).
    ///
    /// Its look comes from a texture set BAKED for this exact map at load time —
    /// albedo, normal, smoothness and emission at ~8 px per metre — painted from
    /// the sim's surface types: open ground, rough ground, hazard rims and the
    /// hazards themselves (the event horizon, plasma wells, crevasses). A tiling
    /// detail map adds grain up close. Hazards also get their own set pieces:
    /// an accretion disk, lava, glowing ice.
    /// </summary>
    public class TerrainView : MonoBehaviour
    {
        public const int BakeSize = 1536;

        World   _w;
        MapLook _look;
        public Mesh mesh;
        readonly List<Transform> _spinners = new List<Transform>();
        readonly List<float> _spinRates = new List<float>();
        Material _lava;

        public void Build(World w, MapLook look)
        {
            _w = w; _look = look;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            mesh = BuildMesh(w);
            var mat = BakeMaterial(w, look);

            var go = new GameObject("Terrain");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.TwoSided;
            r.receiveShadows = true;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.layer = 0;

            BuildSkirt(w, look);
            BuildSetPieces(w, look);
            Debug.Log($"[Deterrence] Terrain baked in {watch.ElapsedMilliseconds} ms.");
        }

        void Update()
        {
            for (int i = 0; i < _spinners.Count; i++)
                if (_spinners[i] != null) _spinners[i].Rotate(0f, _spinRates[i] * Time.deltaTime, 0f, Space.Self);
            if (_lava != null)
            {
                var o = _lava.GetTextureOffset("_BaseMap");
                o += new Vector2(0.004f, 0.0025f) * Time.deltaTime;
                _lava.SetTextureOffset("_BaseMap", o);
                _lava.SetTextureOffset("_EmissionMap", o);
            }
        }

        // ── Mesh ──────────────────────────────────────────────────────────

        static Mesh BuildMesh(World w)
        {
            int S = w.W + 1;
            var v = new Vector3[S * S];
            var uv = new Vector2[S * S];
            for (int z = 0; z < S; z++)
            for (int x = 0; x < S; x++)
            {
                int i = z * S + x;
                v[i] = new Vector3(x, w.height[i], z);
                uv[i] = new Vector2(x / (float)w.W, z / (float)w.H);
            }
            var tris = new int[w.W * w.H * 6];
            int t = 0;
            for (int z = 0; z < w.H; z++)
            for (int x = 0; x < w.W; x++)
            {
                int a = z * S + x, b = a + 1, c = a + S, d = c + 1;
                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = b; tris[t++] = c; tris[t++] = d;
            }
            var m = new Mesh { name = "DE_Terrain", indexFormat = IndexFormat.UInt32 };
            m.vertices = v; m.uv = uv; m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Cliffs from the map edge down into the void, so the plate has thickness.</summary>
        void BuildSkirt(World w, MapLook look)
        {
            var mb = new MeshBuilder();
            var rock = Surfaces.Get("rock", look.cliff * 1.4f);
            int S = w.W + 1;
            const float depth = 46f;
            for (int side = 0; side < 4; side++)
            for (int k = 0; k < w.W; k++)
            {
                int x0, z0, x1, z1;
                switch (side)
                {
                    case 0: x0 = k; z0 = 0; x1 = k + 1; z1 = 0; break;
                    case 1: x0 = w.W; z0 = k; x1 = w.W; z1 = k + 1; break;
                    case 2: x0 = k + 1; z0 = w.H; x1 = k; z1 = w.H; break;
                    default: x0 = 0; z0 = k + 1; x1 = 0; z1 = k; break;
                }
                float h0 = w.height[z0 * S + x0], h1 = w.height[z1 * S + x1];
                float j0 = Noise.Fbm(x0 * 0.3f, z0 * 0.3f, 3, 3) * 10f, j1 = Noise.Fbm(x1 * 0.3f, z1 * 0.3f, 3, 3) * 10f;
                var a = new Vector3(x0, h0, z0); var b = new Vector3(x1, h1, z1);
                var c = new Vector3(x1, h1 - depth - j1, z1); var d = new Vector3(x0, h0 - depth - j0, z0);
                float u0 = k, u1 = k + 1;
                mb.Quad(rock, b, a, d, c, new Vector2(u1, h1), new Vector2(u0, h0), new Vector2(u0, h0 - depth), new Vector2(u1, h1 - depth));
            }
            // Bottom of the plate: a lumpy underside.
            var under = Surfaces.Get("rock", look.cliff * 0.6f);
            mb.Blob(under, new Vector3(w.W * 0.5f, -46f, w.H * 0.5f), w.W * 0.62f, 77, 0.12f, 0.12f, 10, 24);
            mb.ToObject("Plate Edge", transform, false);
        }

        // ── Bake ──────────────────────────────────────────────────────────

        Material BakeMaterial(World w, MapLook L)
        {
            int N = BakeSize;
            float scale = N / (float)w.W;
            var alb = new Color32[N * N];
            var nrm = new Color32[N * N];
            var mask = new Color32[N * N];
            var emi = new Color32[N * N];
            var h = new float[N * N];
            int seed = L.id.GetHashCode() & 0x7FFF;
            int S = w.W + 1;

            // Height of the mesh at each texel (for slopes) plus fine relief for the normal map.
            System.Threading.Tasks.Parallel.For(0, N, y =>
            {
            for (int x = 0; x < N; x++)
            {
                float mx = x / scale, mz = y / scale;
                float fine = Noise.Fbm(mx * 0.9f, mz * 0.9f, seed + 1, 4) * 0.35f + Noise.Ridged(mx * 0.35f, mz * 0.35f, seed + 2, 3) * 0.25f;
                h[y * N + x] = w.HeightAt(mx, mz) + fine;
            }
            });

            System.Threading.Tasks.Parallel.For(0, N, y =>
            {
            for (int x = 0; x < N; x++)
            {
                int i = y * N + x;
                float mx = x / scale, mz = y / scale;
                int cx = Mathf.Clamp((int)mx, 0, w.W - 1), cz = Mathf.Clamp((int)mz, 0, w.H - 1);
                byte surf = w.surface[cz * w.W + cx];
                bool blk = w.blocked[cz * w.W + cx] != 0;
                // Soften cell edges: blend with a noisy neighbour lookup so borders are not square.
                float jx = (Noise.Value(mx * 1.7f, mz * 1.7f, seed + 9) - 0.5f) * 1.6f, jz = (Noise.Value(mx * 1.7f + 31f, mz * 1.7f, seed + 9) - 0.5f) * 1.6f;
                int sx = Mathf.Clamp((int)(mx + jx), 0, w.W - 1), sz = Mathf.Clamp((int)(mz + jz), 0, w.H - 1);
                byte surfJ = w.surface[sz * w.W + sx];
                bool blkJ = w.blocked[sz * w.W + sx] != 0;

                float n1 = Noise.Fbm(mx * 0.07f, mz * 0.07f, seed + 3, 4);
                float n2 = Noise.Fbm(mx * 0.4f, mz * 0.4f, seed + 4, 3);
                float n3 = Noise.Value(mx * 3.1f, mz * 3.1f, seed + 5);

                // Slope from the height field.
                int xr = Mathf.Min(N - 1, x + 2), xl = Mathf.Max(0, x - 2), yu = Mathf.Min(N - 1, y + 2), yd = Mathf.Max(0, y - 2);
                float dhx = (h[y * N + xr] - h[y * N + xl]) * scale / 4f, dhz = (h[yu * N + x] - h[yd * N + x]) * scale / 4f;
                float slope = Mathf.Sqrt(dhx * dhx + dhz * dhz);

                Color c = Color.Lerp(L.ground, L.groundAlt, Mathf.SmoothStep(0.35f, 0.75f, n1));
                c *= 0.88f + n2 * 0.24f;
                float smooth = L.groundSmooth * (0.8f + n3 * 0.4f);
                Color glow = Color.black;

                if (surfJ == 1) { c = Color.Lerp(c, L.rough * (0.85f + n2 * 0.3f), 0.75f); smooth = L.roughSmooth; }
                if (surfJ == 2) { float rimT = 0.55f + n2 * 0.45f; c = Color.Lerp(c, L.rim, rimT); smooth = Mathf.Lerp(smooth, L.hazardSmooth, 0.4f);
                                  float crack = Mathf.SmoothStep(0.78f, 0.95f, Noise.Ridged(mx * 0.5f, mz * 0.5f, seed + 6, 3));
                                  glow = L.rimGlow * crack * (0.5f + n3 * 0.5f); }
                if (slope > 0.9f) { float k = Mathf.SmoothStep(0.9f, 2.2f, slope); c = Color.Lerp(c, L.cliff * (0.8f + n3 * 0.3f), k); smooth = Mathf.Lerp(smooth, 0.25f, k); }
                if (blk && surf == 3 || blkJ && surfJ == 3)
                {
                    // The hazard itself.
                    float depth = Mathf.Clamp01(-w.HeightAt(mx, mz) / 5f);
                    c = Color.Lerp(c, L.hazard, 0.6f + depth * 0.4f);
                    smooth = L.hazardSmooth;
                    float vein = Noise.Ridged(mx * 0.25f, mz * 0.25f, seed + 8, 4);
                    glow = L.hazardGlow * (0.35f + vein * vein * 1.4f) * (0.4f + depth);
                }
                else if (!blk && surf == 3)
                {
                    // Pluto's frozen lakes / Black Domain's polished glass: glossy, faintly lit.
                    c = Color.Lerp(c, L.rim * 1.1f, 0.5f);
                    smooth = 0.92f;
                    glow += L.hazardGlow * 0.04f;
                }
                // Map-specific grit.
                if (L.id == "pluto" && n2 > 0.62f) c = Color.Lerp(c, new Color(0.55f, 0.36f, 0.27f), (n2 - 0.62f) * 1.8f);   // tholin stains
                if (L.id == "three_suns") c *= 0.92f + Noise.Ridged(mx * 0.15f, mz * 0.6f, seed + 12, 3) * 0.16f;              // wind streaks
                if (L.id == "black_domain" && n3 > 0.985f) glow += L.rimGlow * 0.6f;                                              // flecks

                alb[i] = C(c);
                mask[i] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01(smooth) * 255f));
                emi[i] = C(glow * 0.25f);   // stored at quarter scale, the material multiplies back
            }
            });

            // Normal map from the fine relief only (the mesh carries the big shapes).
            System.Threading.Tasks.Parallel.For(0, N, y =>
            {
            for (int x = 0; x < N; x++)
            {
                int xr = Mathf.Min(N - 1, x + 1), xl = Mathf.Max(0, x - 1), yu = Mathf.Min(N - 1, y + 1), yd = Mathf.Max(0, y - 1);
                float mx = x / scale, mz = y / scale;
                float coarse = w.HeightAt(mx, mz);
                float hx = (h[y * N + xr] - h[y * N + xl]) - (w.HeightAt(xr / scale, mz) - w.HeightAt(xl / scale, mz));
                float hz = (h[yu * N + x] - h[yd * N + x]) - (w.HeightAt(mx, yu / scale) - w.HeightAt(mx, yd / scale));
                var n = new Vector3(-hx * scale * 0.6f, -hz * scale * 0.6f, 1f).normalized;
                nrm[y * N + x] = new Color32((byte)((n.x * 0.5f + 0.5f) * 255f), (byte)((n.y * 0.5f + 0.5f) * 255f), (byte)((n.z * 0.5f + 0.5f) * 255f), 255);
                if (coarse < -100f) nrm[y * N + x] = new Color32(128, 128, 255, 255);
            }
            });

            var albedo = Tex(alb, N, false, "DE_ground_albedo");
            var normal = Tex(nrm, N, true, "DE_ground_normal");
            var maskT  = Tex(mask, N, true, "DE_ground_mask");
            var emiT   = Tex(emi, N, false, "DE_ground_emission");

            var m = MaterialFactory.NewLit();
            m.name = "DE_Ground";
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", albedo);
            m.SetTexture("_BumpMap", normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", maskT);
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_Metallic", 0f);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetTexture("_EmissionMap", emiT);
            m.SetColor("_EmissionColor", Color.white * 4f);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            var detail = ProcTex.Get("rock");
            if (m.HasProperty("_DetailAlbedoMap"))
            {
                m.SetTexture("_DetailAlbedoMap", ProcTex.Get("grass_detail").albedo);
                m.SetTexture("_DetailNormalMap", detail.normal);
                m.SetFloat("_DetailAlbedoMapScale", 0.8f);
                m.SetFloat("_DetailNormalMapScale", 0.6f);
                m.SetTextureScale("_DetailAlbedoMap", new Vector2(w.W / 2.5f, w.H / 2.5f));
                m.EnableKeyword("_DETAIL_MULX2");
            }
            return m;
        }

        static Texture2D Tex(Color32[] px, int n, bool linear, string name)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, linear) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        static Color32 C(Color c) => new Color32((byte)(Mathf.Clamp01(c.r) * 255f), (byte)(Mathf.Clamp01(c.g) * 255f), (byte)(Mathf.Clamp01(c.b) * 255f), 255);

        // ── Set pieces ────────────────────────────────────────────────────

        void BuildSetPieces(World w, MapLook L)
        {
            switch (L.id)
            {
                case "black_domain": EventHorizon(w, L); break;
                case "three_suns":   PlasmaWells(w, L);  break;
                default:             IceGlow(w, L);      break;
            }
        }

        /// <summary>A black pit with a spinning accretion disk and a violet glow.</summary>
        void EventHorizon(World w, MapLook L)
        {
            var c = new Vector3(w.W * 0.5f, -2.5f, w.H * 0.5f);
            float r = w.W * 0.085f;
            var black = MaterialFactory.NewUnlit(); black.SetColor("_BaseColor", Color.black); black.color = Color.black;
            var mb = new MeshBuilder();
            mb.Disc(black, c + Vector3.down * 3.5f, r * 0.8f, 48, true);
            mb.ToObject("Event Horizon", transform, false);

            for (int k = 0; k < 3; k++)
            {
                var disk = new MeshBuilder();
                var glow = Surfaces.Paint(Color.Lerp(new Color(1f, 0.55f, 0.2f), new Color(0.7f, 0.3f, 1f), k / 2f), 0.9f, 0f, 3.5f - k);
                disk.Ring(glow, Vector3.zero, r * (0.55f + k * 0.16f), r * (0.62f + k * 0.16f), 96);
                var go = disk.ToObject("Accretion " + k, transform, false);
                go.transform.localPosition = c + Vector3.up * (0.6f + k * 0.35f);
                go.transform.localRotation = Quaternion.Euler(4f - k * 3f, k * 40f, 2f + k * 2f);
                _spinners.Add(go.transform); _spinRates.Add(22f - k * 6f);
            }
            AddLight(c + Vector3.up * 6f, new Color(0.6f, 0.3f, 1f), r * 3.2f, 3.5f);
        }

        /// <summary>Molten pools at the bottom of each well, scrolling, with heat haze and embers.</summary>
        void PlasmaWells(World w, MapLook L)
        {
            _lava = Surfaces.Get("rock", new Color(1f, 0.5f, 0.15f));
            _lava = new Material(_lava) { name = "DE_Plasma" };
            var set = ProcTex.Get("crystal");
            _lava.SetTexture("_EmissionMap", set.emission);
            _lava.SetColor("_EmissionColor", L.hazardGlow * 1.2f);
            _lava.EnableKeyword("_EMISSION");
            _lava.SetTextureScale("_BaseMap", new Vector2(0.05f, 0.05f));
            _lava.SetTextureScale("_EmissionMap", new Vector2(0.05f, 0.05f));

            // Find each well as a blob of blocked "special" cells.
            var seen = new bool[w.W * w.H];
            for (int c = 0; c < seen.Length; c++)
            {
                if (seen[c] || w.blocked[c] == 0 || w.surface[c] != 3) continue;
                long sx = 0, sz = 0; int n = 0;
                var q = new Queue<int>(); q.Enqueue(c); seen[c] = true;
                while (q.Count > 0)
                {
                    int k = q.Dequeue(); int kx = k % w.W, kz = k / w.W;
                    sx += kx; sz += kz; n++;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = kx + (d == 0 ? 1 : d == 1 ? -1 : 0), nz = kz + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx < 0 || nz < 0 || nx >= w.W || nz >= w.H) continue;
                        int ni = nz * w.W + nx;
                        if (seen[ni] || w.blocked[ni] == 0 || w.surface[ni] != 3) continue;
                        seen[ni] = true; q.Enqueue(ni);
                    }
                }
                if (n < 30) continue;
                float rad = Mathf.Sqrt(n / Mathf.PI);
                var centre = new Vector3(sx / (float)n + 0.5f, -3.4f, sz / (float)n + 0.5f);
                var mb = new MeshBuilder();
                mb.Disc(_lava, centre, rad * 1.05f, 48, true);
                mb.ToObject("Plasma Pool", transform, false);
                AddLight(centre + Vector3.up * 5f, new Color(1f, 0.5f, 0.15f), rad * 3.5f, 4f);
                var plume = Fx.Plume(transform, centre, new Color(1f, 0.55f, 0.25f, 0.5f), 6f, 2.2f, 2.5f, 3.5f);
                plume.GetComponent<ParticleSystemRenderer>().sharedMaterial = Surfaces.Particles(Color.white, true);
                var shape = plume.shape; shape.radius = rad * 0.8f; shape.angle = 3f;
            }
        }

        /// <summary>Faint blue light pooled in the larger crevasses.</summary>
        void IceGlow(World w, MapLook L)
        {
            var rng = new System.Random(w.seed);
            int lights = 0;
            for (int tries = 0; tries < 4000 && lights < 10; tries++)
            {
                int x = rng.Next(4, w.W - 4), z = rng.Next(4, w.H - 4);
                int c = z * w.W + x;
                if (w.blocked[c] == 0 || w.surface[c] != 3) continue;
                AddLight(new Vector3(x, -1f, z), new Color(0.3f, 0.6f, 1f), 18f, 1.6f);
                lights++;
                x += 30; // spread them out
            }
        }

        void AddLight(Vector3 pos, Color c, float range, float intensity)
        {
            var go = new GameObject("Hazard Light");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity;
            l.shadows = LightShadows.None;
        }
    }
}
