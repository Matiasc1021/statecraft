using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Deterrence.Sim;
using Deterrence.Core;

namespace Deterrence.Visuals
{
    /// <summary>
    /// ── WORLD VIEW ──────────────────────────────────────────────────────
    /// Keeps the 3D scene in step with the simulation: creates a view for every
    /// new unit and building, removes views of the dead, hands each one the
    /// interpolation alpha, hides what the fog of war hides, drains the sim's
    /// effect events into <see cref="FxView"/>, and draws selection rings.
    /// The simulation never knows any of this exists.
    /// </summary>
    public class WorldView : MonoBehaviour
    {
        public static WorldView Instance { get; private set; }

        World _w;
        FogOfWar _fog;
        FxView _fx;
        TesseractView _tesseract;
        readonly Dictionary<int, UnitView> _units = new Dictionary<int, UnitView>();
        readonly Dictionary<int, BuildingView> _buildings = new Dictionary<int, BuildingView>();
        readonly List<int> _dead = new List<int>();
        readonly HashSet<int> _alive = new HashSet<int>();
        int _lastTick = -1;
        Transform _unitRoot, _buildingRoot;

        // Selection rings.
        Mesh _ring, _square;
        Material _ringOwn, _ringEnemy, _ringNeutral, _ringHover;
        public readonly List<Entity> selected = new List<Entity>();
        public Entity hover;

        public FogOfWar Fog => _fog;
        public World World => _w;

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Build(World w, FogOfWar fog, FxView fx)
        {
            _w = w; _fog = fog; _fx = fx;
            _unitRoot = new GameObject("Units").transform; _unitRoot.SetParent(transform, false);
            _buildingRoot = new GameObject("Buildings").transform; _buildingRoot.SetParent(transform, false);
            var tgo = new GameObject("Tesseract");
            tgo.transform.SetParent(transform, false);
            _tesseract = tgo.AddComponent<TesseractView>();
            _tesseract.Init(w);

            var mb = new MeshBuilder();
            var dummy = MaterialFactory.NewUnlit();
            mb.Ring(dummy, Vector3.zero, 0.86f, 1f, 40);
            _ring = mb.BuildMesh("SelRing");
            var sb = new MeshBuilder();
            sb.Ring(dummy, Vector3.zero, 0.93f, 1f, 4);
            _square = sb.BuildMesh("SelSquare");
            _ringOwn = RingMat(new Color(0.3f, 1f, 0.45f) * 2f);
            _ringEnemy = RingMat(new Color(1f, 0.25f, 0.25f) * 2f);
            _ringNeutral = RingMat(new Color(1f, 0.9f, 0.4f) * 2f);
            _ringHover = RingMat(new Color(1f, 1f, 1f) * 0.9f);
            Sync();
        }

        static Material RingMat(Color c)
        {
            var m = MaterialFactory.NewUnlit();
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha); m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent + 10;
            return m;
        }

        public UnitView UnitViewOf(int id) => _units.TryGetValue(id, out var v) ? v : null;
        public BuildingView BuildingViewOf(int id) => _buildings.TryGetValue(id, out var v) ? v : null;

        Material[] TeamOf(int owner) => ArtKit.Team(ArtKit.Col(_w.P(owner).colour));

        void Sync()
        {
            _alive.Clear();
            foreach (var u in _w.units)
            {
                _alive.Add(u.id);
                if (!_units.ContainsKey(u.id))
                {
                    var go = new GameObject(u.kind + " " + u.id);
                    go.transform.SetParent(_unitRoot, false);
                    var v = go.AddComponent<UnitView>();
                    v.Init(_w, u, TeamOf(u.owner));
                    _units[u.id] = v;
                }
            }
            foreach (var b in _w.buildings)
            {
                _alive.Add(b.id);
                if (!_buildings.ContainsKey(b.id))
                {
                    var go = new GameObject(b.kind + " " + b.id);
                    go.transform.SetParent(_buildingRoot, false);
                    var v = go.AddComponent<BuildingView>();
                    v.Init(_w, b, TeamOf(b.owner));
                    _buildings[b.id] = v;
                }
            }
            _dead.Clear();
            foreach (var kv in _units) if (!_alive.Contains(kv.Key)) _dead.Add(kv.Key);
            foreach (var id in _dead) { Destroy(_units[id].gameObject); _units.Remove(id); }
            _dead.Clear();
            foreach (var kv in _buildings) if (!_alive.Contains(kv.Key)) _dead.Add(kv.Key);
            foreach (var id in _dead) { Destroy(_buildings[id].gameObject); _buildings.Remove(id); }
            selected.RemoveAll(e => e == null || e.dead);
        }

        void LateUpdate()
        {
            if (_w == null) return;
            if (_w.tick != _lastTick)
            {
                _lastTick = _w.tick;
                Sync();
                foreach (var v in _units.Values) v.OnTick();
            }
            // Effects first, so a shot this frame sees the shooter where it stood.
            if (_w.fx.Count > 0)
            {
                foreach (var e in _w.fx) { try { _fx.Handle(e); } catch (System.Exception ex) { Debug.LogException(ex); } }
                _w.fx.Clear();
            }

            float alpha = Match.Instance != null ? Match.Instance.TickAlpha : 1f;
            float dt = Time.deltaTime, t = Time.time;
            int me = _w.humanId;
            foreach (var v in _units.Values)
            {
                var u = v.unit;
                v.SetShown(u.owner == me || _fog.Visible(u.x, u.z));
                v.Frame(alpha, dt, t);
            }
            foreach (var v in _buildings.Values)
            {
                var b = v.building;
                v.SetShown(b.owner == me || _fog.AnyExplored(b));
                v.Frame(dt, t);
            }
            _tesseract.Tick();
            DrawRings();
        }

        void DrawRings()
        {
            foreach (var e in selected) DrawRing(e, RingFor(e), 1f);
            if (hover != null && !hover.dead && !selected.Contains(hover)) DrawRing(hover, _ringHover, 1f);
        }

        Material RingFor(Entity e) => e.owner == _w.humanId ? _ringOwn : e.owner < 0 ? _ringNeutral : _ringEnemy;

        void DrawRing(Entity e, Material m, float alpha)
        {
            if (e == null || e.dead) return;
            Vector3 pos; float r; Mesh mesh = _ring;
            if (e is Unit u)
            {
                var v = UnitViewOf(u.id); if (v == null) return;
                pos = new Vector3(v.transform.position.x, _w.HeightAt(u.x, u.z) + 0.08f, v.transform.position.z);
                r = u.Radius + 0.22f;
            }
            else if (e is Building b)
            {
                pos = new Vector3(b.x, _w.HeightAt(b.x, b.z) + 0.25f, b.z);
                r = b.size * 0.5f * 1.41f + 0.1f; mesh = _square;
                var rp = new RenderParams(m) { shadowCastingMode = ShadowCastingMode.Off };
                Graphics.RenderMesh(rp, mesh, 0, Matrix4x4.TRS(pos, Quaternion.Euler(0f, 45f, 0f), new Vector3(r, 1f, r)));
                return;
            }
            else
            {
                pos = new Vector3(e.x, _w.HeightAt(e.x, e.z) + 0.1f, e.z);
                r = e.Radius + 0.4f;
            }
            var rparams = new RenderParams(m) { shadowCastingMode = ShadowCastingMode.Off };
            Graphics.RenderMesh(rparams, mesh, 0, Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(r, 1f, r)));
        }
    }

    /// <summary>
    /// The Tesseract: a four-dimensional hypercube turning in two planes at once,
    /// projected into 3D and drawn as glowing edges, with a ground ring that fills
    /// as someone channels it.
    /// </summary>
    public class TesseractView : MonoBehaviour
    {
        World _w;
        readonly LineRenderer[] _edges = new LineRenderer[32];
        readonly Vector4[] _verts = new Vector4[16];
        readonly int[,] _pairs = new int[32, 2];
        Light _light;
        LineRenderer _progress;
        float _a, _b;

        public void Init(World w)
        {
            _w = w;
            for (int i = 0; i < 16; i++)
                _verts[i] = new Vector4((i & 1) != 0 ? 1 : -1, (i & 2) != 0 ? 1 : -1, (i & 4) != 0 ? 1 : -1, (i & 8) != 0 ? 1 : -1);
            int e = 0;
            for (int i = 0; i < 16; i++)
            for (int k = 0; k < 4; k++)
            {
                int j = i ^ (1 << k);
                if (j > i) { _pairs[e, 0] = i; _pairs[e, 1] = j; e++; }
            }
            var mat = Surfaces.Particles(Color.white, true);
            for (int i = 0; i < 32; i++)
            {
                var go = new GameObject("Edge");
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = mat; lr.positionCount = 2; lr.useWorldSpace = false; lr.widthMultiplier = 0.07f;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                _edges[i] = lr;
            }
            var pgo = new GameObject("Progress");
            pgo.transform.SetParent(transform, false);
            _progress = pgo.AddComponent<LineRenderer>();
            _progress.sharedMaterial = mat; _progress.useWorldSpace = false; _progress.widthMultiplier = 0.18f;
            _light = gameObject.AddComponent<Light>();
            _light.type = LightType.Point; _light.color = new Color(0.5f, 0.9f, 1f); _light.range = 14f; _light.intensity = 4f; _light.shadows = LightShadows.None;
            gameObject.SetActive(false);
        }

        public void Tick()
        {
            var t = _w.tesseract;
            bool on = t.present && !t.claimed;
            var fog = WorldView.Instance != null ? WorldView.Instance.Fog : null;
            if (on && fog != null && !fog.Explored(t.x, t.z)) on = false;
            if (gameObject.activeSelf != on) gameObject.SetActive(on);
        }

        void LateUpdate()
        {
            var t = _w.tesseract;
            transform.position = new Vector3(t.x, _w.HeightAt(t.x, t.z) + 2.6f + Mathf.Sin(Time.time * 1.3f) * 0.25f, t.z);
            _a += Time.deltaTime * 0.7f; _b += Time.deltaTime * 0.45f;
            float ca = Mathf.Cos(_a), sa = Mathf.Sin(_a), cb = Mathf.Cos(_b), sb = Mathf.Sin(_b);
            var p3 = new Vector3[16];
            for (int i = 0; i < 16; i++)
            {
                var v = _verts[i];
                // Rotate in the XW and YZ planes, then perspective-project from 4D.
                float x = v.x * ca - v.w * sa, w = v.x * sa + v.w * ca;
                float y = v.y * cb - v.z * sb, z = v.y * sb + v.z * cb;
                float k = 1.6f / (3f - w);
                p3[i] = new Vector3(x, y, z) * k * 1.1f;
            }
            var c = t.holder >= 0 && _w.P(t.holder) != null ? Color.Lerp(new Color(0.5f, 0.9f, 1f), ArtKit.Col(_w.P(t.holder).colour), 0.6f) : new Color(0.5f, 0.9f, 1f);
            for (int i = 0; i < 32; i++)
            {
                _edges[i].SetPosition(0, p3[_pairs[i, 0]]);
                _edges[i].SetPosition(1, p3[_pairs[i, 1]]);
                _edges[i].startColor = _edges[i].endColor = c * 4f;
            }
            _light.color = c;
            float f = Mathf.Clamp01(t.hold / Rules.TesseractHoldSeconds);
            int n = Mathf.Max(2, (int)(64 * f) + 1);
            _progress.positionCount = f > 0.01f ? n : 0;
            for (int i = 0; i < n && f > 0.01f; i++)
            {
                float a = i / 64f * Mathf.PI * 2f;
                _progress.SetPosition(i, new Vector3(Mathf.Cos(a) * Rules.TesseractRadius, -2.4f, Mathf.Sin(a) * Rules.TesseractRadius));
            }
            _progress.startColor = _progress.endColor = c * 3f;
        }
    }
}
