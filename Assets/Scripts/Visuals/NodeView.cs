using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Deterrence.Sim;

namespace Deterrence.Visuals
{
    /// <summary>
    /// ── RESOURCE NODES AND PROPS ────────────────────────────────────────
    /// Thousands of resource nodes (whole forests of Alloy Spires) cannot each be a
    /// GameObject, so they are drawn with GPU instancing: a handful of procedural
    /// meshes per node kind, one matrix per node, rebuilt when nodes are used up or
    /// fog reveals new ground. Veins, blooms and clusters shrink as they are mined.
    ///
    /// Decorative props (shards, boulders, ice) are scattered once at load and
    /// drawn the same way.
    /// </summary>
    public class NodeView : MonoBehaviour
    {
        const int Variants = 4;

        struct Piece { public Mesh mesh; public Material[] mats; }

        World    _w;
        MapLook  _look;
        FogOfWar _fog;
        readonly Piece[][] _pieces = new Piece[4][];
        readonly List<Matrix4x4>[,] _matrices = new List<Matrix4x4>[4, Variants];
        readonly List<Piece> _propPieces = new List<Piece>();
        readonly List<List<Matrix4x4>> _propMatrices = new List<List<Matrix4x4>>();
        readonly Matrix4x4[] _chunk = new Matrix4x4[1023];
        int _lastFogVersion = -1, _lastNodeCount = -1;
        float _nextRebuild;

        public void Build(World w, MapLook look, FogOfWar fog)
        {
            _w = w; _look = look; _fog = fog;
            for (int k = 0; k < 4; k++)
            {
                _pieces[k] = new Piece[Variants];
                for (int v = 0; v < Variants; v++) { _pieces[k][v] = MakeNode((NodeKind)k, v); _matrices[k, v] = new List<Matrix4x4>(); }
            }
            BuildProps();
            Rebuild();
        }

        // ── Meshes ────────────────────────────────────────────────────────

        static Material Inst(Material m)
        {
            m.enableInstancing = true;
            return m;
        }

        static readonly Dictionary<string, Material> _instCache = new Dictionary<string, Material>();
        static Material Paint(Color c, float smooth, float metal, float glow)
        {
            string key = ColorUtility.ToHtmlStringRGBA(c) + smooth + metal + glow;
            if (_instCache.TryGetValue(key, out var m) && m != null) return m;
            m = Inst(new Material(Surfaces.Paint(c, smooth, metal, glow)));
            _instCache[key] = m;
            return m;
        }
        static Material Tex(string id, Color tint, Color glow)
        {
            string key = id + ColorUtility.ToHtmlStringRGBA(tint) + ColorUtility.ToHtmlStringRGBA(glow) + glow.maxColorComponent;
            if (_instCache.TryGetValue(key, out var m) && m != null) return m;
            m = Inst(new Material(glow.maxColorComponent > 0f ? Surfaces.Glowing(id, tint, glow) : Surfaces.Get(id, tint)));
            _instCache[key] = m;
            return m;
        }

        Piece MakeNode(NodeKind k, int v)
        {
            var mb = new MeshBuilder();
            var rng = new System.Random(1000 + (int)k * 17 + v * 101);
            float R() => (float)rng.NextDouble();
            switch (k)
            {
                case NodeKind.AlloySpire:
                {
                    // A crystalline metal "tree": hexagonal shafts of alloy with glowing tips.
                    var metal = Paint(new Color(0.55f, 0.6f, 0.68f), 0.78f, 0.95f, 0f);
                    var dark  = Paint(new Color(0.18f, 0.2f, 0.24f), 0.5f, 0.9f, 0f);
                    var tip   = Paint(new Color(0.35f, 0.85f, 1f), 0.9f, 0f, 1.4f);
                    int shafts = 3 + v % 3;
                    for (int i = 0; i < shafts; i++)
                    {
                        float a = i / (float)shafts * Mathf.PI * 2f + R();
                        float off = i == 0 ? 0f : 0.18f + R() * 0.12f;
                        var basePos = new Vector3(Mathf.Cos(a) * off, -0.1f, Mathf.Sin(a) * off);
                        float hgt = (i == 0 ? 3.4f : 1.8f + R() * 1.3f) * (0.85f + v * 0.08f);
                        float rad = i == 0 ? 0.2f : 0.11f + R() * 0.06f;
                        mb.Lathe(i % 2 == 0 ? metal : dark, basePos, new[] { new Vector2(rad * 1.2f, 0f), new Vector2(rad, hgt * 0.8f), new Vector2(rad * 0.55f, hgt * 0.92f) }, 6, false);
                        mb.Lathe(tip, basePos + Vector3.up * hgt * 0.92f, new[] { new Vector2(rad * 0.55f, 0f), new Vector2(0.001f, hgt * 0.16f) }, 6, false);
                    }
                    mb.Blob(dark, new Vector3(0f, 0f, 0f), 0.42f, v + 3, 0.3f, 0.35f, 5, 8);
                    break;
                }
                case NodeKind.BioBloom:
                {
                    var stalk = Paint(new Color(0.12f, 0.3f, 0.16f), 0.4f, 0f, 0f);
                    var leaf  = Paint(new Color(0.1f, 0.45f, 0.22f), 0.55f, 0f, 0f);
                    var pod   = Paint(new Color(0.25f, 0.9f, 0.35f), 0.8f, 0f, 0.9f);
                    for (int i = 0; i < 5; i++)
                    {
                        float a = i * 1.26f + R();
                        var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        mb.Card(leaf, dir * 0.05f, dir * 0.05f + Vector3.Cross(dir, Vector3.up) * 0.25f, dir * 0.7f + Vector3.up * 0.25f, dir * 0.55f + Vector3.up * 0.32f);
                    }
                    int pods = 3 + v % 2;
                    for (int i = 0; i < pods; i++)
                    {
                        float a = i / (float)pods * Mathf.PI * 2f + R();
                        var top = new Vector3(Mathf.Cos(a) * 0.25f, 0.6f + R() * 0.5f, Mathf.Sin(a) * 0.25f);
                        mb.Beam(stalk, Vector3.zero, top, 0.06f);
                        mb.Blob(pod, top + Vector3.up * 0.12f, 0.16f + R() * 0.06f, v * 7 + i, 0.15f, 1.2f, 6, 8);
                    }
                    break;
                }
                case NodeKind.EnergyVein:
                {
                    var rock = Tex("rock", new Color(0.35f, 0.3f, 0.26f), Color.clear);
                    var crys = Tex("crystal", new Color(1f, 0.82f, 0.35f), new Color(1f, 0.65f, 0.15f) * 1.6f);
                    mb.Blob(rock, Vector3.zero, 0.55f, v + 11, 0.3f, 0.5f, 6, 10);
                    int shards = 4 + v;
                    for (int i = 0; i < shards; i++)
                    {
                        float a = i / (float)shards * Mathf.PI * 2f + R() * 0.6f;
                        var baseP = new Vector3(Mathf.Cos(a) * 0.25f * R(), 0.1f, Mathf.Sin(a) * 0.25f * R());
                        var tipP = baseP + new Vector3(Mathf.Cos(a) * 0.35f, 0.8f + R() * 0.8f, Mathf.Sin(a) * 0.35f);
                        Shard(mb, crys, baseP, tipP, 0.09f + R() * 0.07f);
                    }
                    break;
                }
                default: // ExoticCluster
                {
                    var rock = Tex("rock", new Color(0.18f, 0.16f, 0.22f), Color.clear);
                    var crys = Tex("crystal", new Color(0.75f, 0.45f, 1f), new Color(0.7f, 0.25f, 1f) * 1.8f);
                    mb.Blob(rock, Vector3.zero, 0.5f, v + 21, 0.35f, 0.6f, 6, 10);
                    for (int i = 0; i < 3 + v % 2; i++)
                    {
                        float a = i * 2.1f + R();
                        var c = new Vector3(Mathf.Cos(a) * 0.22f, 0.9f + R() * 0.6f, Mathf.Sin(a) * 0.22f);
                        Shard(mb, crys, c - Vector3.up * 0.3f, c + Vector3.up * 0.35f, 0.14f);     // floating, double-ended
                        Shard(mb, crys, c + Vector3.up * 0.05f, c - Vector3.up * 0.45f, 0.14f);
                    }
                    Shard(mb, crys, Vector3.up * 0.2f, Vector3.up * 0.8f, 0.12f);
                    break;
                }
            }
            return new Piece { mesh = mb.BuildMesh("Node_" + k + v), mats = mb.Materials };
        }

        /// <summary>A hexagonal crystal from base to tip.</summary>
        static void Shard(MeshBuilder mb, Material m, Vector3 from, Vector3 to, float radius)
        {
            var dir = to - from; float len = dir.magnitude;
            var rot = Quaternion.FromToRotation(Vector3.up, dir / len);
            var ring = new Vector3[6];
            for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3f; ring[i] = from + rot * new Vector3(Mathf.Cos(a) * radius, len * 0.75f, Mathf.Sin(a) * radius); }
            var baseRing = new Vector3[6];
            for (int i = 0; i < 6; i++) { float a = i * Mathf.PI / 3f; baseRing[i] = from + rot * new Vector3(Mathf.Cos(a) * radius * 0.8f, 0f, Mathf.Sin(a) * radius * 0.8f); }
            for (int i = 0; i < 6; i++)
            {
                int j = (i + 1) % 6;
                mb.Quad(m, baseRing[j], baseRing[i], ring[i], ring[j], new Vector2(0, 0), new Vector2(radius, 0), new Vector2(radius, len), new Vector2(0, len));
                mb.Quad(m, ring[j], ring[i], to, to, new Vector2(0, 0), new Vector2(radius, 0), new Vector2(radius * 0.5f, len * 0.3f), new Vector2(radius * 0.5f, len * 0.3f));
            }
        }

        // ── Props ─────────────────────────────────────────────────────────

        void BuildProps()
        {
            var kinds = new List<Piece>();
            for (int v = 0; v < 3; v++)
            {
                var mb = new MeshBuilder();
                switch (_look.id)
                {
                    case "black_domain":
                    {
                        var glass = Paint(new Color(0.05f, 0.04f, 0.07f), 0.96f, 0.3f, 0f);
                        var vein  = Paint(new Color(0.6f, 0.2f, 1f), 0.9f, 0f, 2.5f);
                        Shard(mb, glass, Vector3.zero, new Vector3(0.2f * v, 1.2f + v * 0.9f, 0.1f), 0.25f + v * 0.08f);
                        Shard(mb, glass, new Vector3(0.3f, 0f, 0.1f), new Vector3(0.6f, 0.7f + v * 0.3f, 0.3f), 0.15f);
                        if (v == 2) Shard(mb, vein, new Vector3(-0.2f, 0f, 0f), new Vector3(-0.35f, 0.5f, 0f), 0.06f);
                        break;
                    }
                    case "pluto":
                    {
                        var ice = Paint(new Color(0.75f, 0.85f, 0.95f), 0.9f, 0f, 0f);
                        mb.Blob(ice, Vector3.zero, 0.35f + v * 0.25f, v + 40, 0.35f, 0.6f, 6, 9);
                        if (v > 0) Shard(mb, ice, new Vector3(0.2f, 0f, 0f), new Vector3(0.35f, 0.9f + v * 0.4f, 0.1f), 0.18f);
                        break;
                    }
                    default:
                    {
                        var rock = Tex("rock", new Color(0.42f, 0.27f, 0.17f), Color.clear);
                        mb.Blob(rock, Vector3.zero, 0.4f + v * 0.35f, v + 60, 0.35f, 0.55f, 6, 10);
                        break;
                    }
                }
                kinds.Add(new Piece { mesh = mb.BuildMesh("Prop" + v), mats = mb.Materials });
            }
            foreach (var k in kinds) { _propPieces.Add(k); _propMatrices.Add(new List<Matrix4x4>()); }

            var rng = new System.Random(_w.seed + 5);
            int want = _w.W * _w.H / 55;
            for (int i = 0; i < want; i++)
            {
                int x = rng.Next(3, _w.W - 3), z = rng.Next(3, _w.H - 3);
                int c = z * _w.W + x;
                if (_w.occupant[c] != 0) continue;
                bool nearHazard = _w.surface[c] >= 1;
                if (_w.blocked[c] != 0 && rng.NextDouble() > 0.3) continue;
                if (!nearHazard && rng.NextDouble() < 0.6) continue;
                bool nearStart = false;
                foreach (var p in _w.players) if (MathS.Dist(p.startX, p.startZ, x, z) < 12f) nearStart = true;
                if (nearStart) continue;
                float px = x + (float)rng.NextDouble(), pz = z + (float)rng.NextDouble();
                int kind = rng.Next(0, 3);
                float s = 0.6f + (float)rng.NextDouble() * 0.9f;
                var m = Matrix4x4.TRS(new Vector3(px, _w.HeightAt(px, pz) - 0.1f, pz), Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), Vector3.one * s);
                _propMatrices[kind].Add(m);
            }
        }

        // ── Instances ─────────────────────────────────────────────────────

        void Rebuild()
        {
            for (int k = 0; k < 4; k++) for (int v = 0; v < Variants; v++) _matrices[k, v].Clear();
            foreach (var n in _w.nodes)
            {
                if (_fog != null && !_fog.Explored(n.x, n.z)) continue;
                int k = (int)n.kind, v = n.variant % Variants;
                float s = 1f;
                if (n.kind != NodeKind.AlloySpire) s = 0.55f + 0.45f * Mathf.Clamp01(n.amount / Mathf.Max(1f, n.startAmount));
                else s = 0.85f + (n.variant % 7) * 0.05f;
                float yaw = (n.variant * 47) % 360;
                var pos = new Vector3(n.x + ((n.variant % 5) - 2) * 0.05f, _w.HeightAt(n.x, n.z) - 0.05f, n.z + ((n.variant % 3) - 1) * 0.05f);
                _matrices[k, v].Add(Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one * s));
            }
            _lastNodeCount = _w.nodes.Count;
            _lastFogVersion = _fog != null ? _fog.ExploredVersion : 0;
        }

        void Update()
        {
            if (_w == null) return;
            if (Time.unscaledTime >= _nextRebuild && (_w.nodes.Count != _lastNodeCount || (_fog != null && _fog.ExploredVersion != _lastFogVersion) || Time.frameCount % 30 == 0))
            {
                _nextRebuild = Time.unscaledTime + 0.25f;
                Rebuild();
            }
            for (int k = 0; k < 4; k++)
            for (int v = 0; v < Variants; v++)
                Draw(_pieces[k][v], _matrices[k, v], true);
            for (int i = 0; i < _propPieces.Count; i++) Draw(_propPieces[i], _propMatrices[i], false);
        }

        void Draw(Piece p, List<Matrix4x4> list, bool shadows)
        {
            if (list.Count == 0) return;
            for (int s = 0; s < p.mats.Length; s++)
            {
                var rp = new RenderParams(p.mats[s]) { shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true,
                                                       worldBounds = new Bounds(new Vector3(_w.W * 0.5f, 0f, _w.H * 0.5f), new Vector3(_w.W + 20f, 60f, _w.H + 20f)) };
                for (int start = 0; start < list.Count; start += _chunk.Length)
                {
                    int n = Mathf.Min(_chunk.Length, list.Count - start);
                    list.CopyTo(start, _chunk, 0, n);
                    Graphics.RenderMeshInstanced(rp, p.mesh, s, _chunk, n);
                }
            }
        }
    }
}
