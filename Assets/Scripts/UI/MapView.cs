using System.Collections.Generic;
using UnityEngine;
using Deterrence.Core;
using Deterrence.Sim;
// UnityEngine.Terrain and Deterrence.Sim.Terrain collide once UnityEngine is
// imported; the sim's tile terrain is always what this file means.
using Terrain = Deterrence.Sim.Terrain;

namespace Deterrence.UI
{
    /// <summary>
    /// ── MAP VIEW ────────────────────────────────────────────────────────
    /// Draws the world and turns mouse input into orders. The whole map is ONE
    /// point-filtered texture, a pixel per tile, repainted only where the sim
    /// marked tiles dirty — which is why a 36,000-tile territory war costs almost
    /// nothing to draw. Everything that moves (missiles, transports, trade ships,
    /// blasts, names) is drawn on top each frame from the sim's lists.
    ///
    /// Controls live here: left click attacks, right click opens the order menu,
    /// drag or WASD pans, the wheel zooms on the cursor. Movement and input are the
    /// only things allowed in Update/OnGUI; rules stay in the sim.
    /// </summary>
    public class MapView : MonoBehaviour
    {
        public static MapView Instance { get; private set; }

        World     _w;
        Texture2D _tex;
        Color32[] _px;
        Color32[] _playerCol;
        bool      _texDirty;

        /// <summary>View centre in tile coordinates and virtual GUI units per tile.</summary>
        public float cx, cy, zoom = 4f;
        public int   hoverTile = -1;

        struct Fx { public float x, y, radius, start; public MissileKind kind; }
        readonly List<Fx> _fx = new List<Fx>();

        bool    _down, _moved;
        int     _button;
        Vector2 _downPos, _lastPos;

        readonly Dictionary<int, string> _troopLabel = new Dictionary<int, string>();
        float _labelsAt = -1f;

        void Awake() { Instance = this; }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_tex != null) Destroy(_tex);
        }

        // ── Setup ─────────────────────────────────────────────────────────

        public void Build(World w)
        {
            _w = w;
            _tex = new Texture2D(w.W, w.H, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave, name = "DeterrenceMap" };
            _px = new Color32[w.W * w.H];
            _playerCol = new Color32[w.players.Count];
            for (int i = 1; i < w.players.Count; i++)
                _playerCol[i] = new Color32(w.players[i].colour.r, w.players[i].colour.g, w.players[i].colour.b, 255);
            for (int t = 0; t < _px.Length; t++) Paint(t);
            _tex.SetPixels32(_px);
            _tex.Apply(false);
            w.ClearDirty();
            FitToScreen();
        }

        public void FitToScreen()
        {
            cx = _w.W * 0.5f; cy = _w.H * 0.5f;
            zoom = MinZoom * 1.02f;
        }

        float MinZoom => Mathf.Min((HudLayout.Width - HudLayout.LeftWidth - HudLayout.RightWidth) / _w.W, (HudLayout.Height - HudLayout.TopBar) / _w.H);
        const float MaxZoom = 18f;

        public void Focus(int tile, float atZoom = 0f)
        {
            if (_w == null || tile < 0) return;
            cx = _w.X(tile) + 0.5f; cy = _w.Y(tile) + 0.5f;
            if (atZoom > 0f) zoom = Mathf.Clamp(atZoom, MinZoom, MaxZoom);
        }

        public void FocusPlayer(Player p)
        {
            if (p == null || p.tiles <= 0) return;
            cx = p.sumX / (float)p.tiles + 0.5f; cy = p.sumY / (float)p.tiles + 0.5f;
        }

        // ── Tile colours ──────────────────────────────────────────────────

        static uint Hash(int t)
        {
            uint h = (uint)t * 2654435761u;
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            return h;
        }

        static Color32 Mix(Color32 a, Color32 b, float t)
            => new Color32((byte)(a.r + (b.r - a.r) * t), (byte)(a.g + (b.g - a.g) * t), (byte)(a.b + (b.b - a.b) * t), 255);

        static Color32 C(Rgb c, int add = 0)
            => new Color32((byte)Mathf.Clamp(c.r + add, 0, 255), (byte)Mathf.Clamp(c.g + add, 0, 255), (byte)Mathf.Clamp(c.b + add, 0, 255), 255);

        static readonly Color32 White  = new Color32(255, 255, 255, 255);
        static readonly Color32 Black  = new Color32(0, 0, 0, 255);
        static readonly Color32 Toxic  = new Color32(110, 255, 70, 255);

        /// <summary>Tile → pixel. Row 0 of a Unity texture is the bottom, so the map is stored flipped.</summary>
        void Paint(int t)
        {
            var map = _w.map;
            uint h = Hash(t);
            Color32 c;
            switch (_w.terrain[t])
            {
                case Terrain.Void:
                    c = C(map.voidColour);
                    if (h % 83 == 0) { int s = 50 + (int)(h >> 8 & 127); c = new Color32((byte)Mathf.Min(255, c.r + s), (byte)Mathf.Min(255, c.g + s), (byte)Mathf.Min(255, c.b + s + 20), 255); }
                    break;
                case Terrain.Star:
                    c = Mix(C(map.starColour), new Color32(255, 140, 40, 255), (h & 255) / 255f * 0.45f);
                    break;
                default:
                    Rgb b = _w.terrain[t] == Terrain.Plains ? map.plainsColour : _w.terrain[t] == Terrain.Highland ? map.highlandColour : map.mountainColour;
                    c = C(b, (int)(h & 7) * 2 - 7);
                    int o = _w.owner[t];
                    if (o > 0)
                    {
                        c = Mix(c, _playerCol[o], 0.78f);
                        if (_w.isBorder[t]) c = o == _w.humanId ? Mix(c, White, 0.55f) : Mix(c, Black, 0.38f);
                    }
                    if (_w.fallout[t] > 0) c = Mix(c, Toxic, _w.fallout[t] / 255f * 0.55f);
                    break;
            }
            int x = t % _w.W, y = t / _w.W;
            _px[(_w.H - 1 - y) * _w.W + x] = c;
        }

        // ── Frame ─────────────────────────────────────────────────────────

        void Update()
        {
            if (_w == null) return;

            // Repaint what the sim touched.
            if (_w.dirtyTiles.Count > 0)
            {
                for (int i = 0; i < _w.dirtyTiles.Count; i++) Paint(_w.dirtyTiles[i]);
                _w.ClearDirty();
                _texDirty = true;
            }
            if (_texDirty) { _tex.SetPixels32(_px); _tex.Apply(false); _texDirty = false; }

            for (int i = 0; i < _w.blasts.Count; i++)
            {
                var b = _w.blasts[i];
                _fx.Add(new Fx { x = _w.X(b.tile) + 0.5f, y = _w.Y(b.tile) + 0.5f, radius = b.radius, kind = b.kind, start = Time.unscaledTime });
                if (b.kind != MissileKind.MirvWarhead) Sfx.Play(Sfx.Kind.Failure);
            }
            _w.blasts.Clear();
            for (int i = _fx.Count - 1; i >= 0; i--) if (Time.unscaledTime - _fx[i].start > 1.4f) _fx.RemoveAt(i);

            if (GameFlow.WorldInputBlocked) return;

            // Keyboard pan, in screen terms: the same key press moves the same distance at any zoom.
            float dx = 0f, dy = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow))  dx -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) dx += 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow))    dy -= 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow))  dy += 1f;
            if (dx != 0f || dy != 0f)
            {
                float speed = 520f / zoom * Time.unscaledDeltaTime;
                cx += dx * speed; cy += dy * speed;
            }
            if (Input.GetKeyDown(KeyCode.H) && _w.Human != null) { FocusPlayer(_w.Human); }
            ClampView();
        }

        void ClampView()
        {
            zoom = Mathf.Clamp(zoom, MinZoom * 0.9f, MaxZoom);
            cx = Mathf.Clamp(cx, 0f, _w.W); cy = Mathf.Clamp(cy, 0f, _w.H);
        }

        // ── Coordinates ───────────────────────────────────────────────────

        /// <summary>Centre of the part of the screen the side panels leave free.</summary>
        static Vector2 ViewCentre => new Vector2((HudLayout.LeftWidth + HudLayout.Width - HudLayout.RightWidth) * 0.5f, (HudLayout.TopBar + HudLayout.Height) * 0.5f);

        public Vector2 TileToGui(float tx, float ty)
        {
            var c = ViewCentre;
            return new Vector2(c.x + (tx - cx) * zoom, c.y + (ty - cy) * zoom);
        }

        public int TileAt(Vector2 gui)
        {
            var c = ViewCentre;
            int x = Mathf.FloorToInt((gui.x - c.x) / zoom + cx), y = Mathf.FloorToInt((gui.y - c.y) / zoom + cy);
            return _w.InBounds(x, y) ? _w.Idx(x, y) : -1;
        }

        void ZoomAt(Vector2 gui, float factor)
        {
            var c = ViewCentre;
            float tx = (gui.x - c.x) / zoom + cx, ty = (gui.y - c.y) / zoom + cy;
            zoom = Mathf.Clamp(zoom * factor, MinZoom * 0.9f, MaxZoom);
            cx = tx - (gui.x - c.x) / zoom; cy = ty - (gui.y - c.y) / zoom;
            ClampView();
        }

        // ── Draw + input ──────────────────────────────────────────────────

        void OnGUI()
        {
            var flow = GameFlow.Instance;
            if (_w == null || flow == null || flow.state == GameFlow.State.Menu) return;
            GUI.depth = 20;
            HudLayout.Begin();

            if (Event.current.type == EventType.Repaint)
            {
                var origin = TileToGui(0f, 0f);
                var old = GUI.color; GUI.color = Color.white;
                GUI.DrawTexture(new Rect(origin.x, origin.y, _w.W * zoom, _w.H * zoom), _tex, ScaleMode.StretchToFill, false);
                GUI.color = old;
                DrawOverlays();
            }
            HandleInput();
        }

        void HandleInput()
        {
            var e = Event.current;
            Vector2 m = e.mousePosition;
            bool blocked = GameFlow.WorldInputBlocked || HudLayout.IsOverHud(Input.mousePosition);
            if (e.type == EventType.Repaint) hoverTile = blocked ? -1 : TileAt(m);

            switch (e.type)
            {
                case EventType.ScrollWheel:
                    if (blocked) break;
                    ZoomAt(m, e.delta.y < 0f ? 1.18f : 1f / 1.18f);
                    e.Use();
                    break;
                case EventType.MouseDown:
                    if (blocked) break;
                    _down = true; _moved = false; _button = e.button; _downPos = m; _lastPos = m;
                    e.Use();
                    break;
                case EventType.MouseDrag:
                    if (!_down) break;
                    if ((m - _downPos).sqrMagnitude > 25f) _moved = true;
                    if (_moved) { cx -= (m.x - _lastPos.x) / zoom; cy -= (m.y - _lastPos.y) / zoom; ClampView(); }
                    _lastPos = m;
                    e.Use();
                    break;
                case EventType.MouseUp:
                    if (!_down) break;
                    _down = false;
                    if (!_moved && !blocked) Click(TileAt(m), _button, m);
                    e.Use();
                    break;
            }
        }

        void Click(int tile, int button, Vector2 gui)
        {
            if (tile < 0) return;
            var match = Match.Instance;
            var hud = HUD.Instance;
            if (match == null || hud == null) return;
            if (match.AwaitingSpawn)
            {
                if (button != 0) return;
                if (match.TrySpawn(tile)) Focus(tile, 7f);
                else hud.Toast(_w.IsLand(tile) ? "Too close to another civilisation" : "Pick a land tile", true);
                return;
            }
            if (button == 0) hud.OnMapLeftClick(tile);
            else if (button == 1) hud.OpenContext(tile, gui);
        }

        // ── Overlays ──────────────────────────────────────────────────────

        static Color Col(Rgb c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f);

        bool OnScreen(Vector2 p, float margin = 40f)
            => p.x > -margin && p.y > -margin && p.x < HudLayout.Width + margin && p.y < HudLayout.Height + margin;

        static void Dot(Vector2 p, float size, Color c)
            => HudPaint.Fill(HudPaint.Snap(new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size)), c);

        void Ring(Vector2 centre, float radius, Color c, float dot = 2f)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(radius * 0.9f), 12, 96);
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                Dot(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, dot, c);
            }
        }

        void DrawOverlays()
        {
            float t = Time.unscaledTime;
            var human = _w.Human;

            // Spawn pick: show where everyone else starts.
            if (_w.phase == Phase.Spawn)
            {
                for (int i = 1; i < _w.players.Count; i++)
                {
                    var p = _w.players[i];
                    if (p.spawnTile < 0) continue;
                    var g = TileToGui(_w.X(p.spawnTile) + 0.5f, _w.Y(p.spawnTile) + 0.5f);
                    Ring(g, Rules.SpawnMinDistance * zoom, HudPaint.Alpha(Col(p.colour), p.IsBot ? 0.25f : 0.55f), 1.5f);
                    Dot(g, p.IsBot ? 5f : 8f, Col(p.colour));
                    if (!p.IsBot) Label(g + new Vector2(0f, 8f), p.name, Col(p.colour), 1);
                }
                if (hoverTile >= 0)
                {
                    bool ok = _w.CanSpawnAt(hoverTile, _w.humanId);
                    var g = TileToGui(_w.X(hoverTile) + 0.5f, _w.Y(hoverTile) + 0.5f);
                    Ring(g, Rules.SpawnRadius * zoom, ok ? HudPaint.Good : HudPaint.Bad, 2f);
                }
                return;
            }

            // Names and troop counts over each territory.
            if (t - _labelsAt > 0.5f)
            {
                _labelsAt = t;
                for (int i = 1; i < _w.players.Count; i++) _troopLabel[i] = Fmt.Num(_w.players[i].troops);
            }
            for (int i = 1; i < _w.players.Count; i++)
            {
                var p = _w.players[i];
                if (!p.alive || p.tiles < 20) continue;
                var g = TileToGui(p.sumX / (float)p.tiles + 0.5f, p.sumY / (float)p.tiles + 0.5f);
                if (!OnScreen(g, 120f)) continue;
                float span = Mathf.Sqrt(p.tiles) * zoom;
                if (span < 34f) continue;
                int scale = span > 260f ? 2 : 1;
                var col = HudPaint.Lighten(Col(p.colour), 0.55f);
                string name = p.name + (_w.IsTraitor(p) ? " (TRAITOR)" : "");
                float h = Label(g + new Vector2(0f, -8f * scale), name, col, scale, true);
                string troops; _troopLabel.TryGetValue(i, out troops);
                if (span > 60f && troops != null) Label(g + new Vector2(0f, -8f * scale + h + 3f), troops, Color.white, 1);
            }

            // Structures.
            int iconZoom = zoom >= 9f ? 2 : 1;
            if (zoom >= 2.2f)
                for (int i = 0; i < _w.structures.Count; i++)
                {
                    var s = _w.structures[i];
                    var g = TileToGui(_w.X(s.tile) + 0.5f, _w.Y(s.tile) + 0.5f);
                    if (!OnScreen(g)) continue;
                    string icon = Content.Structure(s.kind).icon;
                    var size = HudPaint.IconSize(icon, iconZoom);
                    var owner = _w.P(s.owner);
                    var tint = owner != null ? HudPaint.Lighten(Col(owner.colour), 0.7f) : Color.white;
                    bool building = s.buildTicksLeft > 0;
                    if (building && Mathf.Repeat(t * 3f, 1f) < 0.5f) tint = HudPaint.Alpha(tint, 0.45f);
                    bool reloading = !building && (s.kind == StructureKind.MissileSilo || s.kind == StructureKind.SamLauncher) && s.readyTick > _w.tick;
                    if (reloading) tint = HudPaint.Darken(tint, 0.45f);
                    HudPaint.Fill(HudPaint.Snap(new Rect(g.x - size.x * 0.5f - 1f, g.y - size.y * 0.5f - 1f, size.x + 2f, size.y + 2f)), HudPaint.Alpha(HudPaint.Void, 0.75f));
                    HudPaint.Icon(g - size * 0.5f, icon, tint, iconZoom);
                    if (s.level > 1 && zoom >= 4f) Label(g + new Vector2(size.x * 0.5f + 5f, -3f), s.level.ToString(), Color.white, 1);
                }

            // SAM umbrella and defense post reach for the tile under the cursor.
            Structure hs;
            if (hoverTile >= 0 && _w.structureAt.TryGetValue(hoverTile, out hs))
            {
                var g = TileToGui(_w.X(hs.tile) + 0.5f, _w.Y(hs.tile) + 0.5f);
                if (hs.kind == StructureKind.SamLauncher) Ring(g, Rules.SamRange * zoom, HudPaint.Alpha(HudPaint.Cyan, 0.7f));
                if (hs.kind == StructureKind.DefensePost) Ring(g, Rules.DefensePostRadius * zoom, HudPaint.Alpha(HudPaint.Gold, 0.7f));
            }

            // Tesseract.
            var ts = _w.tesseract;
            if (ts.present)
            {
                var g = TileToGui(_w.X(ts.tile) + 0.5f, _w.Y(ts.tile) + 0.5f);
                float pulse = 0.5f + 0.5f * Mathf.Sin(t * 5f);
                var c = Color.Lerp(HudPaint.Cyan, Color.white, pulse);
                Ring(g, (5f + pulse * 3f) * Mathf.Max(1.5f, zoom * 0.5f), HudPaint.Alpha(c, 0.8f));
                var size = HudPaint.IconSize("tesseract", 2);
                HudPaint.Icon(g - size * 0.5f, "tesseract", c, 2);
                Label(g + new Vector2(0f, size.y * 0.5f + 3f), "TESSERACT", c, 1);
                if (ts.holder > 0)
                {
                    float f = ts.holdTicks / (float)World.Ticks(Rules.TesseractHoldSeconds);
                    HudPaint.Bar(new Rect(g.x - 20f, g.y - size.y * 0.5f - 8f, 40f, 5f), f, Col(_w.P(ts.holder).colour));
                }
            }

            // Trade ships: gold specks between ports.
            if (zoom >= 2.5f)
                for (int i = 0; i < _w.tradeShips.Count; i++)
                {
                    var s = _w.tradeShips[i];
                    float u = Mathf.InverseLerp(s.startTick, s.arriveTick, _w.tick);
                    var g = Vector2.Lerp(TileToGui(_w.X(s.fromTile) + 0.5f, _w.Y(s.fromTile) + 0.5f), TileToGui(_w.X(s.toTile) + 0.5f, _w.Y(s.toTile) + 0.5f), u);
                    if (OnScreen(g)) Dot(g, 3f, HudPaint.Gold);
                }

            // Transports.
            for (int i = 0; i < _w.transports.Count; i++)
            {
                var tr = _w.transports[i];
                int at = TransportSystem.Position(tr);
                var g = TileToGui(_w.X(at) + 0.5f, _w.Y(at) + 0.5f);
                var owner = _w.P(tr.owner);
                var c = owner != null ? Col(owner.colour) : Color.white;
                var d = TileToGui(_w.X(tr.destTile) + 0.5f, _w.Y(tr.destTile) + 0.5f);
                if (tr.owner == _w.humanId) Ring(d, 6f, HudPaint.Alpha(c, 0.9f), 2f);
                if (!OnScreen(g)) continue;
                Dot(g, 8f, HudPaint.Void); Dot(g, 6f, HudPaint.Lighten(c, 0.4f));
                Label(g + new Vector2(0f, 6f), Fmt.Num(tr.troops), Color.white, 1);
            }

            // Missiles: a head, a short tail and a marker where it will land.
            for (int i = 0; i < _w.missiles.Count; i++)
            {
                var m = _w.missiles[i];
                float x, y, u;
                MissileSystem.Position(_w, m, out x, out y, out u);
                var from = TileToGui(_w.X(m.fromTile) + 0.5f, _w.Y(m.fromTile) + 0.5f);
                var to   = TileToGui(_w.X(m.targetTile) + 0.5f, _w.Y(m.targetTile) + 0.5f);
                bool warhead = m.kind == MissileKind.MirvWarhead;
                // A little arc so flights read as ballistic rather than as a ruler line.
                float lift = warhead ? 0f : Mathf.Min(60f, Vector2.Distance(from, to) * 0.18f);
                var head = Vector2.Lerp(from, to, u) + new Vector2(0f, -Mathf.Sin(u * Mathf.PI) * lift);
                var owner = _w.P(m.owner);
                var c = owner != null ? HudPaint.Lighten(Col(owner.colour), 0.5f) : Color.white;
                bool hostile = human != null && m.owner != human.id && (m.targetPlayer == human.id || _w.owner[m.targetTile] == human.id);
                if (!warhead)
                {
                    var def = Content.Missile(m.kind);
                    float r = (m.kind == MissileKind.Mirv ? 6f : def.outerRadius) * zoom;
                    Ring(to, r, HudPaint.Alpha(hostile ? HudPaint.Bad : c, 0.35f + 0.3f * Mathf.Repeat(t * 2f, 1f)), 2f);
                    for (int k = 1; k <= 4; k++)
                    {
                        float uk = Mathf.Max(0f, u - k * 0.02f);
                        Dot(Vector2.Lerp(from, to, uk) + new Vector2(0f, -Mathf.Sin(uk * Mathf.PI) * lift), 3f, HudPaint.Alpha(c, 0.7f - k * 0.14f));
                    }
                }
                Dot(head, warhead ? 3f : 7f, HudPaint.Void);
                Dot(head, warhead ? 2f : 5f, hostile ? HudPaint.Bad : Color.white);
            }

            // Blasts.
            for (int i = 0; i < _fx.Count; i++)
            {
                var f = _fx[i];
                float age = (t - f.start) / 1.4f;
                var g = TileToGui(f.x, f.y);
                if (!OnScreen(g, f.radius * zoom + 20f)) continue;
                var c = f.kind == MissileKind.Dimensional ? HudPaint.Cyan : new Color(1f, 0.85f, 0.4f);
                float r = f.radius * zoom * Mathf.Sqrt(Mathf.Clamp01(age * 1.6f));
                if (age < 0.25f) Dot(g, f.radius * zoom * 0.9f * (1f - age * 4f) + 4f, HudPaint.Alpha(Color.white, 0.85f * (1f - age * 4f)));
                Ring(g, r, HudPaint.Alpha(c, 1f - age), 3f);
                Ring(g, r * 0.7f, HudPaint.Alpha(Color.white, (1f - age) * 0.6f), 2f);
            }

            // Tile under the cursor.
            if (hoverTile >= 0 && zoom >= 3f)
            {
                var g = TileToGui(_w.X(hoverTile), _w.Y(hoverTile));
                HudPaint.Frame(HudPaint.Snap(new Rect(g.x, g.y, zoom, zoom)), HudPaint.Alpha(Color.white, 0.8f));
            }
        }

        /// <summary>Centred, outlined map label. Returns its height.</summary>
        static float Label(Vector2 topCentre, string text, Color c, int scale, bool bold = false)
        {
            var st = new TextStyle { scale = scale, bold = bold, color = c, outline = true, outlineColor = HudPaint.Void };
            var size = PixelText.Measure(text, st);
            PixelText.Draw(new Vector2(Mathf.Round(topCentre.x - size.x * 0.5f), Mathf.Round(topCentre.y)), text, st);
            return size.y;
        }
    }
}
