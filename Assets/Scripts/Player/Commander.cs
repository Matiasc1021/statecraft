using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Deterrence.Core;
using Deterrence.Sim;
using Deterrence.UI;
using Deterrence.Visuals;

namespace Deterrence.Control
{
    /// <summary>
    /// ── COMMANDER ───────────────────────────────────────────────────────
    /// The player's hands: selection (click, box, Shift to add, double-click for
    /// every unit of that type on screen, Ctrl+1..9 control groups), right-click
    /// orders, building placement with a live ghost, and the targeting modes for
    /// attack-move, missile launches and the Dimensional Strike. Every order goes
    /// through <see cref="Orders"/> — the same API the AI uses.
    ///
    /// Hotkeys: the command card's letters; H = Command Nexus; . = next idle
    /// Drone; Space = jump to the last alert; Delete = destroy selected;
    /// Ctrl+digit = set group, digit = recall (twice = jump); Esc = cancel / menu.
    /// </summary>
    public class Commander : MonoBehaviour
    {
        public static Commander Instance { get; private set; }

        public enum Mode { Normal, Place, AttackMove, Launch, Dimensional }

        public Mode mode = Mode.Normal;
        public BuildingKind placing;
        int _modeArg;
        World _w;
        Camera _cam;
        WorldView _view;

        public List<Entity> Selection => _view.selected;
        public List<Command> Card { get; private set; } = new List<Command>();

        // Box select.
        public bool Dragging { get; private set; }
        public Rect DragRect { get; private set; }
        Vector2 _dragStart;
        bool _pressInWorld;

        // Groups and timing.
        readonly List<int>[] _groups = new List<int>[10];
        float _lastClickTime, _lastGroupTime; int _lastGroup = -1;
        Entity _lastClicked;
        int _idleCursor;

        // Placement ghost.
        GameObject _ghost;
        Material _ghostOk, _ghostBad, _previewMat;
        int _ghostCx, _ghostCz; bool _ghostValid;
        Mesh _previewRing;

        public string toast; public float toastUntil; public bool toastBad;

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Init(World w, WorldView view)
        {
            _w = w; _view = view; _cam = Camera.main;
            for (int i = 0; i < 10; i++) _groups[i] = new List<int>();
            _ghostOk = Translucent(new Color(0.3f, 1f, 0.5f, 0.35f));
            _ghostBad = Translucent(new Color(1f, 0.25f, 0.25f, 0.35f));
            _previewMat = Translucent(new Color(1f, 0.35f, 0.25f, 0.5f));
            _markerMat = Translucent(Color.white);
            _mpb = new MaterialPropertyBlock();
            var mb = new MeshBuilder();
            mb.Ring(_previewMat, Vector3.zero, 0.94f, 1f, 64);
            _previewRing = mb.BuildMesh("PreviewRing");
            // Start with the Nexus selected.
            foreach (var b in w.buildings) if (b.owner == w.humanId && b.kind == BuildingKind.Nexus) { Selection.Add(b); break; }
        }

        static Material Translucent(Color c)
        {
            var m = MaterialFactory.NewUnlit();
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha); m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent + 20;
            return m;
        }

        public void Toast(string s, bool bad = true)
        {
            toast = s; toastUntil = Time.unscaledTime + 3f; toastBad = bad;
            if (bad) Sfx.Play(Sfx.Kind.Failure);
        }

        // ── Modes ─────────────────────────────────────────────────────────

        public void BeginPlacement(BuildingKind k)
        {
            CancelMode();
            mode = Mode.Place; placing = k;
            var m = BuildingArt.Get(k);
            _ghost = new GameObject("Ghost");
            var mats = new Material[m.body.slots.Length];
            var go = new GameObject("Body");
            go.transform.SetParent(_ghost.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m.body.mesh;
            var r = go.AddComponent<MeshRenderer>();
            for (int i = 0; i < mats.Length; i++) mats[i] = _ghostOk;
            r.sharedMaterials = mats; r.shadowCastingMode = ShadowCastingMode.Off;
        }

        public void BeginTarget(Mode m, int arg = 0)
        {
            CancelMode();
            mode = m; _modeArg = arg;
        }

        public void CancelMode()
        {
            if (_ghost != null) Destroy(_ghost);
            _ghost = null;
            mode = Mode.Normal;
        }

        // ── Frame ─────────────────────────────────────────────────────────

        void Update()
        {
            if (_w == null || _cam == null) return;
            Card = CommandCard.For(_w, Selection, this);
            if (GameFlow.WorldInputBlocked) { Dragging = false; return; }

            var mouse = Input.mousePosition;
            bool overHud = GameHud.MouseOverHud;
            bool hasGround = Ground(mouse, out Vector3 ground);
            var hovered = overHud ? null : Pick(mouse);
            _view.hover = hovered;

            Keys();

            if (mode == Mode.Place) { UpdatePlacement(hasGround, ground, overHud); return; }
            if (mode != Mode.Normal) { UpdateTarget(hasGround, ground, hovered, overHud); return; }

            // Left button: click or box.
            if (Input.GetMouseButtonDown(0) && !overHud) { _dragStart = mouse; _pressInWorld = true; }
            if (_pressInWorld && Input.GetMouseButton(0))
            {
                var d = (Vector2)mouse - _dragStart;
                Dragging = d.magnitude > 6f;
                if (Dragging) DragRect = ScreenRect(_dragStart, mouse);
            }
            if (_pressInWorld && Input.GetMouseButtonUp(0))
            {
                _pressInWorld = false;
                bool add = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (Dragging) BoxSelect(DragRect, add);
                else ClickSelect(hovered, add);
                Dragging = false;
            }

            // Right button: orders.
            if (Input.GetMouseButtonDown(1) && !overHud && hasGround) RightClick(ground, hovered);
        }

        static Rect ScreenRect(Vector2 a, Vector2 b) => Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));

        public bool Ground(Vector3 screen, out Vector3 p)
        {
            var ray = _cam.ScreenPointToRay(screen);
            if (Physics.Raycast(ray, out var hit, 3000f)) { p = hit.point; return p.x >= 0f && p.z >= 0f && p.x < _w.W && p.z < _w.H; }
            var plane = new Plane(Vector3.up, Vector3.zero);
            if (plane.Raycast(ray, out float d)) { p = ray.GetPoint(d); return p.x >= 0f && p.z >= 0f && p.x < _w.W && p.z < _w.H; }
            p = Vector3.zero; return false;
        }

        /// <summary>What is under the mouse: units first (generous screen radius), then buildings, then resource nodes.</summary>
        public Entity Pick(Vector3 screen)
        {
            var fog = _view.Fog;
            Entity best = null; float bestD = 22f * HdSkin.Scale;
            foreach (var u in _w.units)
            {
                if (u.owner != _w.humanId && !fog.Visible(u.x, u.z)) continue;
                var v = _view.UnitViewOf(u.id); if (v == null) continue;
                var sp = _cam.WorldToScreenPoint(v.Centre);
                if (sp.z < 0f) continue;
                float d = Vector2.Distance(sp, screen);
                if (d < bestD) { bestD = d; best = u; }
            }
            if (best != null) return best;
            var ray = _cam.ScreenPointToRay(screen);
            float bestT = float.MaxValue;
            foreach (var b in _w.buildings)
            {
                if (b.owner != _w.humanId && !fog.AnyExplored(b)) continue;
                var bv = _view.BuildingViewOf(b.id); if (bv == null) continue;
                float y0 = bv.transform.position.y - 0.3f;
                var box = new Bounds(new Vector3(b.x, y0 + bv.Height * 0.5f, b.z), new Vector3(b.size, Mathf.Max(0.6f, bv.Height), b.size));
                if (box.IntersectRay(ray, out float t) && t < bestT) { bestT = t; best = b; }
            }
            if (best != null) return best;
            if (Ground(screen, out var g))
            {
                Node bn = null; float bd = 0.9f;
                int cx = (int)g.x, cz = (int)g.z;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!_w.InBounds(cx + dx, cz + dz)) continue;
                    var n = _w.Get(_w.occupant[_w.Cell(cx + dx, cz + dz)]) as Node;
                    if (n == null || !fog.Explored(n.x, n.z)) continue;
                    float d = MathS.Dist(n.x, n.z, g.x, g.z);
                    if (d < bd) { bd = d; bn = n; }
                }
                if (bn != null) return bn;
                var tes = _w.tesseract;
                if (tes.present && !tes.claimed && MathS.Dist(tes.x, tes.z, g.x, g.z) < 2.5f) return null;
            }
            return null;
        }

        // ── Selection ─────────────────────────────────────────────────────

        void ClickSelect(Entity e, bool add)
        {
            bool dbl = e != null && e == _lastClicked && Time.unscaledTime - _lastClickTime < 0.35f;
            _lastClicked = e; _lastClickTime = Time.unscaledTime;
            if (!add) Selection.Clear();
            if (e == null) return;
            if (dbl && e.owner == _w.humanId)
            {
                // Everything of the same kind on screen.
                Selection.Clear();
                if (e is Unit u)
                {
                    foreach (var o in _w.units)
                        if (o.owner == _w.humanId && o.kind == u.kind && OnScreen(o.x, o.z)) Selection.Add(o);
                }
                else if (e is Building b)
                {
                    foreach (var o in _w.buildings)
                        if (o.owner == _w.humanId && o.kind == b.kind && OnScreen(o.x, o.z)) Selection.Add(o);
                }
                Sfx.Play(Sfx.Kind.Click);
                return;
            }
            if (add && Selection.Contains(e)) { Selection.Remove(e); return; }
            if (add && Selection.Count > 0 && (Selection[0].owner != _w.humanId || e.owner != _w.humanId)) Selection.Clear();
            Selection.Add(e);
            Sfx.Play(Sfx.Kind.Click);
        }

        bool OnScreen(float x, float z)
        {
            var sp = _cam.WorldToViewportPoint(new Vector3(x, _w.HeightAt(x, z), z));
            return sp.z > 0f && sp.x >= 0f && sp.x <= 1f && sp.y >= 0f && sp.y <= 1f;
        }

        void BoxSelect(Rect r, bool add)
        {
            if (!add) Selection.Clear();
            int before = Selection.Count;
            foreach (var u in _w.units)
            {
                if (u.owner != _w.humanId) continue;
                var v = _view.UnitViewOf(u.id); if (v == null) continue;
                var sp = _cam.WorldToScreenPoint(v.Centre);
                if (sp.z > 0f && r.Contains(sp) && !Selection.Contains(u)) Selection.Add(u);
            }
            if (Selection.Count == before)
                foreach (var b in _w.buildings)
                {
                    if (b.owner != _w.humanId) continue;
                    var sp = _cam.WorldToScreenPoint(new Vector3(b.x, _w.HeightAt(b.x, b.z) + 1f, b.z));
                    if (sp.z > 0f && r.Contains(sp) && !Selection.Contains(b)) Selection.Add(b);
                }
            // Mixed boxes keep the army: AoE2 selects soldiers over drones when both are dragged.
            bool hasArmy = false, hasDrone = false;
            foreach (var e in Selection) if (e is Unit u) { if (u.kind == UnitKind.Drone) hasDrone = true; else hasArmy = true; }
            if (hasArmy && hasDrone && !add) Selection.RemoveAll(e => e is Unit u && u.kind == UnitKind.Drone);
            if (Selection.Count > 0) Sfx.Play(Sfx.Kind.Click);
        }

        List<Unit> MyUnits()
        {
            var list = new List<Unit>();
            foreach (var e in Selection) if (e is Unit u && u.owner == _w.humanId && !u.dead) list.Add(u);
            return list;
        }

        // ── Orders ────────────────────────────────────────────────────────

        void RightClick(Vector3 ground, Entity target)
        {
            var units = MyUnits();
            if (units.Count > 0)
            {
                if (target is Node n && !_view.Fog.Explored(n.x, n.z)) target = null;
                Orders.Smart(_w, units, ground.x, ground.z, target);
                bool attack = target != null && target.owner >= 0 && target.owner != _w.humanId;
                Marker(target != null ? new Vector3(target.x, 0f, target.z) : ground, attack ? new Color(1f, 0.3f, 0.3f) : target is Node || target is Building ? new Color(1f, 0.9f, 0.4f) : new Color(0.4f, 1f, 0.5f));
                Sfx.Play(Sfx.Kind.Confirm);
                return;
            }
            bool any = false;
            foreach (var e in Selection)
                if (e is Building b && b.owner == _w.humanId && b.complete) { Orders.SetRally(_w, b, ground.x, ground.z, target); any = true; }
            if (any) { Marker(ground, new Color(0.4f, 0.8f, 1f)); Sfx.Play(Sfx.Kind.Confirm); }
        }

        readonly List<(Vector3 p, Color c, float t)> _markers = new List<(Vector3, Color, float)>();
        MaterialPropertyBlock _mpb;
        Material _markerMat;
        void Marker(Vector3 p, Color c) => _markers.Add((new Vector3(p.x, _w.HeightAt(p.x, p.z) + 0.15f, p.z), c, Time.unscaledTime));

        void LateUpdate()
        {
            if (_w == null) return;
            for (int i = _markers.Count - 1; i >= 0; i--)
            {
                float age = Time.unscaledTime - _markers[i].t;
                if (age > 0.6f) { _markers.RemoveAt(i); continue; }
                float r = Mathf.Lerp(1.2f, 0.3f, age / 0.6f);
                var c = _markers[i].c; c.a = 1f - age / 0.6f;
                _mpb.SetColor("_BaseColor", c * 2f);
                Graphics.RenderMesh(new RenderParams(_markerMat) { matProps = _mpb }, _previewRing, 0, Matrix4x4.TRS(_markers[i].p, Quaternion.identity, new Vector3(r, 1f, r)));
            }
        }

        void UpdatePlacement(bool hasGround, Vector3 g, bool overHud)
        {
            if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape)) { CancelMode(); return; }
            var d = Content.Building(placing);
            if (hasGround)
            {
                _ghostCx = Mathf.RoundToInt(g.x - d.size * 0.5f); _ghostCz = Mathf.RoundToInt(g.z - d.size * 0.5f);
                bool explored = true;
                for (int z = _ghostCz; z < _ghostCz + d.size; z++) for (int x = _ghostCx; x < _ghostCx + d.size; x++) if (!_view.Fog.Explored(x + 0.5f, z + 0.5f)) explored = false;
                _ghostValid = explored && _w.CanPlace(placing, _ghostCx, _ghostCz) && Orders.BuildError(_w, _w.Human, placing) == null;
                float h = 0f;
                for (int z = 0; z <= 1; z++) for (int x = 0; x <= 1; x++) h = Mathf.Max(h, _w.HeightAt(_ghostCx + x * d.size, _ghostCz + z * d.size));
                _ghost.transform.position = new Vector3(_ghostCx + d.size * 0.5f, h + 0.02f, _ghostCz + d.size * 0.5f);
                var r = _ghost.GetComponentInChildren<MeshRenderer>();
                var mats = r.sharedMaterials;
                var want = _ghostValid ? _ghostOk : _ghostBad;
                if (mats[0] != want) { for (int i = 0; i < mats.Length; i++) mats[i] = want; r.sharedMaterials = mats; }
                _ghost.SetActive(!overHud);
            }
            if (Input.GetMouseButtonDown(0) && !overHud && hasGround)
            {
                if (!_ghostValid) { Toast(Orders.BuildError(_w, _w.Human, placing) ?? "Cannot build there."); return; }
                var builders = MyUnits().FindAll(u => u.kind == UnitKind.Drone);
                var err = Orders.Place(_w, _w.humanId, builders, placing, _ghostCx, _ghostCz, out var placed);
                if (err != null) { Toast(err); return; }
                Sfx.Play(Sfx.Kind.Confirm);
                if (!(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))) CancelMode();
            }
        }

        void UpdateTarget(bool hasGround, Vector3 g, Entity hovered, bool overHud)
        {
            if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape)) { CancelMode(); return; }
            float radius = mode == Mode.Launch ? LaunchRadius() : mode == Mode.Dimensional ? Content.Missile(MissileKind.Dimensional).radius : 0f;
            if (radius > 0f && hasGround && !overHud)
            {
                _previewMat.SetColor("_BaseColor", mode == Mode.Dimensional ? new Color(0.4f, 0.9f, 1f, 0.7f) : new Color(1f, 0.35f, 0.25f, 0.7f));
                var p = new Vector3(g.x, _w.HeightAt(g.x, g.z) + 0.3f, g.z);
                Graphics.RenderMesh(new RenderParams(_previewMat), _previewRing, 0, Matrix4x4.TRS(p, Quaternion.identity, new Vector3(radius, 1f, radius)));
                Graphics.RenderMesh(new RenderParams(_previewMat), _previewRing, 0, Matrix4x4.TRS(p, Quaternion.identity, new Vector3(radius * 0.4f, 1f, radius * 0.4f)));
            }
            if (!Input.GetMouseButtonDown(0) || overHud || !hasGround) return;
            switch (mode)
            {
                case Mode.AttackMove:
                {
                    var units = MyUnits();
                    if (hovered != null && hovered.owner >= 0 && hovered.owner != _w.humanId) Orders.Attack(_w, units, hovered);
                    else Orders.Move(_w, units, g.x, g.z, true);
                    Marker(g, new Color(1f, 0.35f, 0.3f));
                    Sfx.Play(Sfx.Kind.Confirm);
                    break;
                }
                case Mode.Launch:
                {
                    var err = MissileSystem.Launch(_w, _w.GetBuilding(_modeArg), g.x, g.z);
                    if (err != null) Toast(err);
                    break;
                }
                case Mode.Dimensional:
                {
                    var err = MissileSystem.Dimensional(_w, _w.humanId, g.x, g.z);
                    if (err != null) Toast(err);
                    break;
                }
            }
            if (!(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) || mode != Mode.AttackMove) CancelMode();
        }

        float LaunchRadius()
        {
            var silo = _w.GetBuilding(_modeArg);
            if (silo == null || silo.loaded < 0) return 0f;
            var d = Content.Missile((MissileKind)silo.loaded);
            return d.warheads > 1 ? d.scatter + d.radius : d.radius;
        }

        // ── Keyboard ──────────────────────────────────────────────────────

        void Keys()
        {
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (mode != Mode.Normal) { CancelMode(); return; }
                if (Selection.Count > 0) { Selection.Clear(); return; }
                GameFlow.Instance.TogglePauseMenu();
                return;
            }
            if (Input.GetKeyDown(KeyCode.F10)) { GameFlow.Instance.TogglePauseMenu(); return; }

            for (int i = 0; i <= 9; i++)
            {
                if (!Input.GetKeyDown(KeyCode.Alpha0 + i)) continue;
                if (ctrl)
                {
                    _groups[i].Clear();
                    foreach (var e in Selection) if (e.owner == _w.humanId) _groups[i].Add(e.id);
                    Toast("Group " + i + " set (" + _groups[i].Count + ").", false);
                }
                else
                {
                    if (!shift) Selection.Clear();
                    foreach (var id in _groups[i]) { var e = _w.Get(id); if (e != null && !Selection.Contains(e)) Selection.Add(e); }
                    if (_lastGroup == i && Time.unscaledTime - _lastGroupTime < 0.4f) JumpToSelection();
                    _lastGroup = i; _lastGroupTime = Time.unscaledTime;
                }
                return;
            }

            if (ctrl) return;
            if (Input.GetKeyDown(KeyCode.H)) { SelectNexus(); return; }
            if (Input.GetKeyDown(KeyCode.Period)) { NextIdle(); return; }
            if (Input.GetKeyDown(KeyCode.Space)) { var log = EventLog.Instance; if (log != null && log.hasLast) RTSCamera.Instance?.FocusOn(log.lastX, log.lastZ); return; }
            if (Input.GetKeyDown(KeyCode.Delete))
            {
                foreach (var e in Selection.ToArray()) Orders.Delete(_w, e, _w.humanId);
                Selection.Clear();
                return;
            }
            if (mode != Mode.Normal) return;
            foreach (var c in Card)
            {
                if (c.key == KeyCode.None || !Input.GetKeyDown(c.key)) continue;
                Run(c);
                return;
            }
        }

        public void Run(Command c)
        {
            if (c.error != null) { Toast(c.error); return; }
            var err = c.run();
            if (err != null) Toast(err);
            else Sfx.Play(Sfx.Kind.Click);
        }

        public void SelectNexus()
        {
            var nexi = _w.buildings.FindAll(b => b.owner == _w.humanId && b.kind == BuildingKind.Nexus);
            if (nexi.Count == 0) return;
            int idx = 0;
            if (Selection.Count == 1 && Selection[0] is Building cur && cur.kind == BuildingKind.Nexus) idx = (nexi.IndexOf(cur) + 1) % nexi.Count;
            Selection.Clear(); Selection.Add(nexi[idx]);
            RTSCamera.Instance?.FocusOn(nexi[idx].x, nexi[idx].z);
        }

        public void NextIdle()
        {
            var idle = _w.units.FindAll(u => u.owner == _w.humanId && u.kind == UnitKind.Drone && u.order == OrderKind.Idle);
            if (idle.Count == 0) { Toast("No idle Drones.", false); return; }
            _idleCursor = (_idleCursor + 1) % idle.Count;
            var d = idle[_idleCursor];
            Selection.Clear(); Selection.Add(d);
            RTSCamera.Instance?.FocusOn(d.x, d.z);
        }

        public int IdleDrones()
        {
            int n = 0;
            foreach (var u in _w.units) if (u.owner == _w.humanId && u.kind == UnitKind.Drone && u.order == OrderKind.Idle) n++;
            return n;
        }

        void JumpToSelection()
        {
            if (Selection.Count == 0) return;
            float x = 0f, z = 0f;
            foreach (var e in Selection) { x += e.x; z += e.z; }
            RTSCamera.Instance?.FocusOn(x / Selection.Count, z / Selection.Count);
        }
    }
}
