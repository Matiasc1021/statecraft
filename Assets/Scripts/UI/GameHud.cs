using System.Collections.Generic;
using UnityEngine;
using Deterrence.Core;
using Deterrence.Sim;
using Deterrence.Control;
using Deterrence.Visuals;

namespace Deterrence.UI
{
    /// <summary>
    /// ── MATCH HUD ───────────────────────────────────────────────────────
    /// AoE2's layout in a high-resolution sci-fi skin:
    ///   top bar      — four resources, population, idle drones, Era, clock, speed, menu
    ///   bottom left  — minimap (rotated to the camera like AoE2's diamond)
    ///   bottom centre— what is selected: portrait, health, stats, queue
    ///   bottom right — the command card (hotkeys on every button)
    /// plus the event feed, alert banners, a Tesseract tracker, health bars over
    /// selected units, tooltips with costs, and the pause / help / end screens.
    /// </summary>
    public partial class GameHud : MonoBehaviour
    {
        public static bool MouseOverHud;

        World _w;
        Commander _cmd;
        Camera _cam;
        WorldView _view;
        readonly List<Rect> _hudRects = new List<Rect>();
        Command _hoverCmd;
        Rect _hoverCmdRect;

        // Minimap.
        Texture2D _mini;
        Color32[] _miniPx, _miniBase;
        float _miniNext;
        Rect _miniRect;
        bool _miniDrag;

        // Banner.
        string _banner; float _bannerUntil; Color _bannerColour;
        int _seenEntries;

        static float S => HdSkin.Scale;

        public void Init(World w, Commander cmd, WorldView view)
        {
            _w = w; _cmd = cmd; _view = view; _cam = Camera.main;
            BuildMinimapBase();
        }

        void OnGUI()
        {
            if (_w == null || GameFlow.Instance == null) return;
            var flow = GameFlow.Instance;
            if (flow.loading || flow.state == GameFlow.State.Menu) return;
            GUI.depth = 10;
            _hudRects.Clear();
            _hoverCmd = null;

            float Wd = Screen.width, Ht = Screen.height;
            WorldOverlays();
            TopBar(Wd);
            float bottomH = 238f * S;
            var bottom = new Rect(0f, Ht - bottomH, Wd, bottomH);
            Minimap(new Rect(10f * S, Ht - bottomH + 8f * S, bottomH - 16f * S, bottomH - 16f * S));
            float cardW = 5f * 70f * S + 4f * 6f * S + 24f * S;
            var cardRect = new Rect(Wd - cardW - 10f * S, Ht - bottomH + 8f * S, cardW, bottomH - 16f * S);
            var selRect = new Rect(_miniRect.xMax + 12f * S, Ht - bottomH + 8f * S, cardRect.x - _miniRect.xMax - 24f * S, bottomH - 16f * S);
            SelectionPanel(selRect);
            CommandPanel(cardRect);
            Feed(new Rect(12f * S, Ht - bottomH - 210f * S, 620f * S, 200f * S));
            TesseractTracker(Wd);
            Banner(Wd);
            Toast(Wd, Ht - bottomH);
            Tooltip();
            if (_cmd.Dragging)
            {
                var r = _cmd.DragRect;
                var gr = new Rect(r.x, Ht - r.yMax, r.width, r.height);
                HdSkin.Fill(gr, new Color(0.3f, 1f, 0.5f, 0.08f));
                HdSkin.Frame(gr, new Color(0.4f, 1f, 0.6f, 0.9f));
            }
            ModeHint(Wd, Ht - bottomH);

            if (flow.pauseMenuOpen || flow.state == GameFlow.State.Ended) Menus(flow);

            var mp = Event.current.mousePosition;
            bool over = flow.pauseMenuOpen || flow.state == GameFlow.State.Ended;
            foreach (var r in _hudRects) if (r.Contains(mp)) over = true;
            if (Event.current.type == EventType.Repaint) MouseOverHud = over;
        }

        void Block(Rect r) => _hudRects.Add(r);

        // ── Top bar ───────────────────────────────────────────────────────

        void TopBar(float Wd)
        {
            var p = _w.Human;
            var bar = new Rect(-8f, -8f, Wd + 16f, 56f * S);
            HdSkin.Panel(bar);
            Block(bar);
            float x = 16f * S, y = 9f * S, h = 30f * S;
            int[] gatherers = new int[4];
            foreach (var u in _w.units)
                if (u.owner == p.id && u.kind == UnitKind.Drone && (u.order == OrderKind.Gather || u.order == OrderKind.Return))
                {
                    var t = _w.Get(u.targetId);
                    int r = u.order == OrderKind.Return ? (int)u.carryRes : t is Node n ? (int)n.def.res : 0;
                    gatherers[r]++;
                }
            for (int r = 0; r < 4; r++)
            {
                var cell = new Rect(x, y, 150f * S, h);
                HdSkin.ResAmount(cell, r, Fmt.Int(p.stock[(Res)r]), HdSkin.Ink, 21f);
                HdSkin.Label(new Rect(x + 100f * S, y + 6f * S, 46f * S, h), "·" + gatherers[r], 13f, HdSkin.Muted);
                if (cell.Contains(Event.current.mousePosition)) TipText(cell, Content.ResNames[r], gatherers[r] + " Drones gathering. Total gathered: " + Fmt.Int(p.gathered[(Res)r]) + ".");
                x += 150f * S;
            }
            // Population.
            bool capped = p.pop >= p.popCap;
            var pop = new Rect(x, y, 140f * S, h);
            HdSkin.ResAmount(pop, 4, p.pop + " / " + p.popCap, capped ? (Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f ? HdSkin.Bad : HdSkin.Ink) : HdSkin.Ink, 21f);
            if (pop.Contains(Event.current.mousePosition)) TipText(pop, "Population", capped ? "Housed! Build Habitats (+" + Mathf.RoundToInt(5 * p.HousingMul) + " each) to keep training." : "Units / housing. Maximum " + Rules.MaxPopulation + ".");
            x += 150f * S;
            int idle = _cmd.IdleDrones();
            if (HdSkin.Button(new Rect(x, y - 2f * S, 120f * S, h + 4f * S), idle > 0 ? "Idle Drones " + idle : "No idle", 15f, true, idle > 0 ? HdSkin.Gold : HdSkin.Muted)) _cmd.NextIdle();

            // Era in the middle.
            var era = Content.EraOf(p.era);
            string eraText = era.roman + "  ·  " + era.displayName.ToUpperInvariant();
            float ew = HdSkin.Width(eraText, 20f, true);
            var er = new Rect(Wd * 0.5f - ew * 0.5f, y - 1f * S, ew, h);
            HdSkin.Label(er, eraText, 20f, HdSkin.Accent, true, TextAnchor.MiddleCenter);
            if (p.eraResearching)
            {
                float prog = 0f;
                foreach (var b in _w.buildings) if (b.owner == p.id && b.queue.Count > 0 && b.queue[0].kind == QueueKind.Era) prog = b.queueTime / Content.EraOf((Era)b.queue[0].id).seconds;
                HdSkin.Bar(new Rect(er.x, er.yMax + 1f * S, er.width, 4f * S), prog, HdSkin.Accent);
            }

            // Clock, speed, menu.
            float rx = Wd - 16f * S;
            var menuR = new Rect(rx - 110f * S, y - 2f * S, 110f * S, h + 4f * S);
            if (HdSkin.Button(menuR, "MENU  F10", 15f)) GameFlow.Instance.TogglePauseMenu();
            rx = menuR.x - 10f * S;
            var clock = SimClock.Instance;
            float[] speeds = { 1f, 1.5f, 2f };
            for (int i = speeds.Length - 1; i >= 0; i--)
            {
                var r = new Rect(rx - 46f * S, y - 2f * S, 44f * S, h + 4f * S);
                bool on = clock != null && Mathf.Approximately(clock.speedMultiplier, speeds[i]);
                if (HdSkin.Button(r, speeds[i] + "×", 14f, true, on ? HdSkin.Accent : HdSkin.Muted) && clock != null) clock.speedMultiplier = speeds[i];
                rx = r.x - 4f * S;
            }
            var time = Fmt.Time(_w.Time);
            HdSkin.Label(new Rect(rx - 90f * S, y, 80f * S, h), time, 20f, HdSkin.Ink, true, TextAnchor.MiddleRight);
            if (p.dimensionalCharges > 0)
                HdSkin.Label(new Rect(rx - 330f * S, y, 230f * S, h), "◆ DIMENSIONAL STRIKE READY (X)", 15f, new Color(0.5f, 0.95f, 1f), true, TextAnchor.MiddleRight);
        }

        // ── Minimap ───────────────────────────────────────────────────────

        void BuildMinimapBase()
        {
            int N = _w.W;
            _mini = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _miniPx = new Color32[N * N]; _miniBase = new Color32[N * N];
            var look = GraphicsSetup.Instance != null && GraphicsSetup.Instance.Look != null ? GraphicsSetup.Instance.Look : MapLook.For(_w.map.id);
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                int c = z * N + x;
                Color col = look.ground * 1.3f;
                if (_w.surface[c] == 1) col = look.rough * 1.4f;
                if (_w.surface[c] == 2) col = Color.Lerp(look.ground, look.rim, 0.6f) * 1.2f;
                if (_w.blocked[c] != 0) col = _w.surface[c] == 3 ? Color.Lerp(look.hazard, look.hazardGlow * (1f / Mathf.Max(0.01f, look.hazardGlow.maxColorComponent)), 0.4f) : look.cliff * 0.7f;
                col *= 0.85f + 0.3f * Mathf.Clamp01(_w.HeightAt(x, z) * 0.15f + 0.5f);
                col.a = 1f;
                _miniBase[c] = col;
            }
        }

        static readonly Color32[] NodeCol = { new Color32(120, 140, 170, 255), new Color32(90, 230, 110, 255), new Color32(255, 200, 70, 255), new Color32(200, 110, 255, 255) };

        void RefreshMinimap()
        {
            int N = _w.W;
            var fog = _view.Fog;
            for (int z = 0; z < N; z++)
            for (int x = 0; x < N; x++)
            {
                int c = z * N + x;
                if (!fog.Explored(x + 0.5f, z + 0.5f)) { _miniPx[c] = new Color32(0, 0, 0, 255); continue; }
                var b = _miniBase[c];
                if (!fog.Visible(x + 0.5f, z + 0.5f)) b = new Color32((byte)(b.r * 0.55f), (byte)(b.g * 0.55f), (byte)(b.b * 0.6f), 255);
                _miniPx[c] = b;
            }
            foreach (var n in _w.nodes)
                if (fog.Explored(n.x, n.z)) _miniPx[n.cell] = NodeCol[(int)n.kind];
            foreach (var bd in _w.buildings)
            {
                if (bd.owner != _w.humanId && !fog.AnyExplored(bd)) continue;
                var col = (Color32)ArtKit.Col(_w.P(bd.owner).colour);
                for (int z = bd.cz; z < bd.cz + bd.size; z++) for (int x = bd.cx; x < bd.cx + bd.size; x++) _miniPx[z * N + x] = col;
            }
            foreach (var u in _w.units)
            {
                if (u.owner != _w.humanId && !fog.Visible(u.x, u.z)) continue;
                var col = (Color32)Color.Lerp(ArtKit.Col(_w.P(u.owner).colour), Color.white, 0.25f);
                int cx = (int)u.x, cz = (int)u.z;
                for (int dz = 0; dz <= 1; dz++) for (int dx = 0; dx <= 1; dx++)
                    if (cx + dx < N && cz + dz < N) _miniPx[(cz + dz) * N + cx + dx] = col;
            }
            var t = _w.tesseract;
            if (t.present && !t.claimed && fog.Explored(t.x, t.z))
            {
                var pulse = (Color32)Color.Lerp(new Color(0.4f, 0.9f, 1f), Color.white, Mathf.Repeat(Time.unscaledTime * 2f, 1f));
                for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) _miniPx[Mathf.Clamp((int)t.z + dz, 0, N - 1) * N + Mathf.Clamp((int)t.x + dx, 0, N - 1)] = pulse;
            }
            _mini.SetPixels32(_miniPx);
            _mini.Apply(false);
        }

        Vector2 MiniToScreen(float x, float z)
        {
            float yaw = RTSCamera.Instance != null ? RTSCamera.Instance.yaw * Mathf.Deg2Rad : 0f;
            float lx = x - _w.W * 0.5f, lz = z - _w.H * 0.5f;
            float f = lx * Mathf.Sin(yaw) + lz * Mathf.Cos(yaw), r = lx * Mathf.Cos(yaw) - lz * Mathf.Sin(yaw);
            float k = _miniRect.width / 1.414f / _w.W;
            return _miniRect.center + new Vector2(r, -f) * k;
        }

        Vector2 ScreenToMini(Vector2 sp)
        {
            float yaw = RTSCamera.Instance != null ? RTSCamera.Instance.yaw * Mathf.Deg2Rad : 0f;
            float k = _miniRect.width / 1.414f / _w.W;
            float r = (sp.x - _miniRect.center.x) / k, f = -(sp.y - _miniRect.center.y) / k;
            float lx = r * Mathf.Cos(yaw) + f * Mathf.Sin(yaw), lz = -r * Mathf.Sin(yaw) + f * Mathf.Cos(yaw);
            return new Vector2(lx + _w.W * 0.5f, lz + _w.H * 0.5f);
        }

        void Minimap(Rect r)
        {
            _miniRect = r;
            HdSkin.Panel(new Rect(r.x - 6f * S, r.y - 6f * S, r.width + 12f * S, r.height + 12f * S));
            Block(r);
            if (Time.unscaledTime >= _miniNext) { _miniNext = Time.unscaledTime + 0.25f; RefreshMinimap(); }
            if (Event.current.type == EventType.Repaint)
            {
                float yaw = RTSCamera.Instance != null ? RTSCamera.Instance.yaw : 0f;
                float side = r.width / 1.414f;
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(-yaw, r.center);
                GUI.DrawTexture(new Rect(r.center.x - side * 0.5f, r.center.y - side * 0.5f, side, side), _mini);
                GUI.matrix = m;
                // Camera footprint.
                if (RTSCamera.Instance != null)
                {
                    var c = RTSCamera.Instance.GroundCorners();
                    for (int i = 0; i < 4; i++) Line(MiniToScreen(c[i].x, c[i].z), MiniToScreen(c[(i + 1) % 4].x, c[(i + 1) % 4].z), new Color(1f, 1f, 1f, 0.85f), 1.5f * S);
                }
            }
            var e = Event.current;
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
            {
                var wp = ScreenToMini(e.mousePosition);
                if (e.button == 0) { _miniDrag = true; RTSCamera.Instance?.FocusOn(wp.x, wp.y); }
                else if (e.button == 1)
                {
                    var units = new List<Unit>();
                    foreach (var s in _cmd.Selection) if (s is Unit u && u.owner == _w.humanId) units.Add(u);
                    if (units.Count > 0) { Orders.Move(_w, units, Mathf.Clamp(wp.x, 1, _w.W - 1), Mathf.Clamp(wp.y, 1, _w.H - 1), false); Sfx.Play(Sfx.Kind.Confirm); }
                }
                e.Use();
            }
            if (_miniDrag && e.type == EventType.MouseDrag) { var wp = ScreenToMini(e.mousePosition); RTSCamera.Instance?.FocusOn(wp.x, wp.y); e.Use(); }
            if (e.rawType == EventType.MouseUp) _miniDrag = false;
        }

        static void Line(Vector2 a, Vector2 b, Color c, float width)
        {
            var m = GUI.matrix;
            float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
            GUIUtility.RotateAroundPivot(ang, a);
            HdSkin.Fill(new Rect(a.x, a.y - width * 0.5f, (b - a).magnitude, width), c);
            GUI.matrix = m;
        }

        // ── Selection panel ───────────────────────────────────────────────

        void SelectionPanel(Rect r)
        {
            HdSkin.Panel(r);
            Block(r);
            var sel = _cmd.Selection;
            var inner = new Rect(r.x + 14f * S, r.y + 12f * S, r.width - 28f * S, r.height - 24f * S);
            if (sel.Count == 0)
            {
                HdSkin.Label(new Rect(inner.x, inner.y, inner.width, 30f * S), _w.Human.civ.displayName.ToUpperInvariant() + "  ·  " + _w.map.displayName, 20f, HdSkin.Accent, true);
                HdSkin.Label(new Rect(inner.x, inner.y + 34f * S, inner.width, inner.height - 34f * S),
                    "Left-click or drag to select.  Right-click to move, gather, build or attack.\n" +
                    "H: Command Nexus    .: next idle Drone    Space: last alert    Ctrl+1-9: groups\n" +
                    "Arrows / screen edge: pan    Wheel: zoom    Alt+middle-drag or [ ]: rotate\n\n" +
                    "<color=#8fd8ff>" + _w.Human.civ.bonusName + ":</color> " + _w.Human.civ.bonusText + "     <color=#ffd060>" + _w.map.modifierName + ":</color> " + _w.map.modifierText,
                    15f, HdSkin.Muted, false, TextAnchor.UpperLeft, true);
                return;
            }
            if (sel.Count == 1) { Single(inner, sel[0]); return; }
            // Many: a grid of portraits.
            float cell = 52f * S, gap = 6f * S;
            int cols = Mathf.Max(1, (int)((inner.width + gap) / (cell + gap)));
            for (int i = 0; i < sel.Count && i < cols * 3; i++)
            {
                var e = sel[i];
                var cr = new Rect(inner.x + (i % cols) * (cell + gap), inner.y + (i / cols) * (cell + gap + 4f * S), cell, cell);
                bool hover = cr.Contains(Event.current.mousePosition);
                HdSkin.ButtonBg(cr, hover ? HdSkin.ButtonState.Hover : HdSkin.ButtonState.Normal);
                var icon = e is Unit u ? IconFactory.Unit(u.kind) : e is Building b ? IconFactory.Building(b.kind) : null;
                if (icon != null) GUI.DrawTexture(new Rect(cr.x + 3, cr.y + 3, cr.width - 6, cr.height - 6), icon);
                HdSkin.Bar(new Rect(cr.x + 4f * S, cr.yMax - 7f * S, cr.width - 8f * S, 4f * S), e.hp / e.maxHp, HdSkin.Grade(e.hp / e.maxHp));
                if (hover && Event.current.type == EventType.MouseDown)
                {
                    var keep = e;
                    sel.Clear(); sel.Add(keep);
                    Event.current.Use();
                }
            }
            if (sel.Count > cols * 3) HdSkin.Label(new Rect(inner.x, inner.yMax - 22f * S, inner.width, 22f * S), "+" + (sel.Count - cols * 3) + " more", 14f, HdSkin.Muted, false, TextAnchor.MiddleRight);
        }

        void Single(Rect r, Entity e)
        {
            var me = _w.Human;
            float port = Mathf.Min(r.height - 8f * S, 150f * S);
            var pr = new Rect(r.x, r.y, port, port);
            HdSkin.ButtonBg(pr, HdSkin.ButtonState.Normal);
            Texture2D icon = e is Unit uu ? IconFactory.Unit(uu.kind) : e is Building bb ? IconFactory.Building(bb.kind) : null;
            if (icon != null) GUI.DrawTexture(new Rect(pr.x + 6, pr.y + 6, pr.width - 12, pr.height - 12), icon);
            float x = pr.xMax + 16f * S, w = r.xMax - x;
            var owner = _w.P(e.owner);
            string name = e is Unit u0 ? u0.def.displayName : e is Building b0 ? b0.def.displayName : e is Node n0 ? n0.def.displayName : "?";
            HdSkin.Label(new Rect(x, r.y, w, 30f * S), name.ToUpperInvariant(), 24f, owner != null ? Color.Lerp(ArtKit.Col(owner.colour), Color.white, 0.45f) : HdSkin.Gold, true);
            if (owner != null && owner.id != _w.humanId) HdSkin.Label(new Rect(x, r.y + 28f * S, w, 22f * S), owner.name, 15f, HdSkin.Muted);
            float y = r.y + 54f * S;

            if (e is Node n)
            {
                HdSkin.ResAmount(new Rect(x, y, w, 28f * S), (int)n.def.res, Fmt.Int(n.amount) + " " + Content.ResNames[(int)n.def.res] + " left", HdSkin.Ink, 18f);
                return;
            }
            // Health.
            HdSkin.Bar(new Rect(x, y, Mathf.Min(w, 360f * S), 14f * S), e.hp / e.maxHp, HdSkin.Grade(e.hp / e.maxHp));
            HdSkin.Label(new Rect(x + Mathf.Min(w, 360f * S) + 10f * S, y - 4f * S, 160f * S, 22f * S), Fmt.Int(e.hp) + " / " + Fmt.Int(e.maxHp), 15f, HdSkin.Ink, true);
            y += 26f * S;

            if (e is Unit u)
            {
                HdSkin.Label(new Rect(x, y, w, 44f * S), CommandCard.UnitStats(_w, _w.P(u.owner), u.def), 14f, HdSkin.Muted, false, TextAnchor.UpperLeft, true);
                y += 46f * S;
                if (u.owner == _w.humanId) HdSkin.Label(new Rect(x, y, w, 24f * S), Doing(u), 16f, HdSkin.Accent, true);
                return;
            }
            var b = (Building)e;
            if (!b.complete)
            {
                HdSkin.Label(new Rect(x, y, w, 22f * S), "Under construction  " + Mathf.RoundToInt(b.progress * 100f) + "%" + (b.builders == 0 ? "  —  no builders! Right-click it with Drones." : "  —  " + b.builders + " building"), 16f, b.builders == 0 ? HdSkin.Gold : HdSkin.Accent, true);
                HdSkin.Bar(new Rect(x, y + 26f * S, Mathf.Min(w, 360f * S), 8f * S), b.progress, HdSkin.Accent);
                return;
            }
            string info = b.def.description;
            if (b.kind == BuildingKind.Farm) info = Fmt.Int(b.farmBio) + " Biomass left. " + (b.farmerId >= 0 ? "Worked." : "Idle — right-click with a Drone.");
            if (b.kind == BuildingKind.Silo) info = b.loaded >= 0 ? "<color=#ff6060>" + Content.Missile((MissileKind)b.loaded).displayName + " ARMED — press L to launch.</color>" : "No missile armed.";
            if (b.kind == BuildingKind.Exchange)
            {
                info = "Prices in Exotic per unit (fair value in brackets):";
                foreach (var r in Content.Traded)
                {
                    float dev = MarketSystem.Deviation(_w, r);
                    string col = dev > 0.15f ? "#ff8060" : dev < -0.15f ? "#60d0ff" : "#d8d8d8";
                    info += "   <color=" + col + ">" + Content.ResShort[(int)r] + " " + MarketSystem.Price(_w, r).ToString("0.00") + " (" + Rules.MarketBasePrice[(int)r].ToString("0.0") + ")</color>";
                }
                if (b.owner == _w.humanId) info += "\nNet Exotic from trading this match: " + (_w.Human.exoticFromMarket >= 0f ? "+" : "") + Fmt.Int(_w.Human.exoticFromMarket);
            }
            if (b.kind == BuildingKind.Directorate && b.owner == _w.humanId)
            {
                var me = _w.Human;
                info = "Security " + Fmt.Int(EspionageSystem.Security(_w, me)) + (me.sweepUntil > _w.Time ? " (sweep active)" : "") + "   Agents:";
                if (me.agents.Count == 0) info += " none";
                foreach (var ag in me.agents)
                    info += "   " + ag.Name + " cover " + Fmt.Int(ag.cover) + (ag.busy ? " — " + Content.Operation(ag.op).displayName + " " + Mathf.CeilToInt(ag.secondsLeft) + "s" : "");
                foreach (var rival in _w.players)
                {
                    if (rival == me || !rival.alive) continue;
                    float age = IntelSystem.AgeSeconds(_w, me, rival.id);
                    info += "\n" + rival.name + ": Exotic " + IntelSystem.Exotic(_w, me, rival) + "  Army " + IntelSystem.Army(_w, me, rival)
                          + "  Drones " + IntelSystem.Drones(_w, me, rival) + (float.IsInfinity(age) ? "  (never seen)" : "  (intel " + Mathf.RoundToInt(age) + "s old)");
                }
            }
            if (b.def.attack > 0) info += "\nAttack " + b.def.attack + "  Range " + b.def.range + "  Armor " + b.def.armor;
            if (b.sabotagedUntil > _w.Time) info = "<color=#ff6060>OFFLINE — sabotaged, back in " + Mathf.CeilToInt(b.sabotagedUntil - _w.Time) + "s.</color>\n" + info;
            float infoH = Mathf.Max(42f, info.Split('\n').Length * 18f) * S;   // the Directorate's intel table runs to several lines
            HdSkin.Label(new Rect(x, y, w, infoH), info, 14f, HdSkin.Muted, false, TextAnchor.UpperLeft, true);
            y += infoH + 4f * S;
            if (b.owner != _w.humanId) return;
            // Queue.
            float qs = 46f * S;
            for (int i = 0; i < b.queue.Count; i++)
            {
                var q = b.queue[i];
                var qr = new Rect(x + i * (qs + 6f * S), y, qs, qs);
                bool hover = qr.Contains(Event.current.mousePosition);
                HdSkin.ButtonBg(qr, hover ? HdSkin.ButtonState.Hover : HdSkin.ButtonState.Normal);
                Texture2D qi = q.kind == QueueKind.Unit ? IconFactory.Unit((UnitKind)q.id) : null;
                if (qi != null) GUI.DrawTexture(new Rect(qr.x + 3, qr.y + 3, qr.width - 6, qr.height - 6), qi);
                else HdSkin.Label(qr, q.kind == QueueKind.Era ? Content.EraOf((Era)q.id).roman : q.kind == QueueKind.Missile ? "▲" : q.kind == QueueKind.Agent ? "AG" : "T", 18f, HdSkin.Accent, true, TextAnchor.MiddleCenter);
                if (i == 0) HdSkin.Bar(new Rect(qr.x + 3f * S, qr.yMax - 7f * S, qr.width - 6f * S, 4f * S), b.queueTime / ProductionSystem.Seconds(me, q), HdSkin.Accent);
                if (hover)
                {
                    TipText(qr, "Cancel", "Click to cancel and refund " + q.paid + ".");
                    if (Event.current.type == EventType.MouseDown) { Orders.Cancel(_w, b, i); Sfx.Play(Sfx.Kind.Click); Event.current.Use(); }
                }
            }
            if (b.housed) HdSkin.Label(new Rect(x, y + qs + 4f * S, w, 22f * S), "HOUSED — build Habitats to continue training.", 15f, HdSkin.Bad, true);
            else if (b.queue.Count == 0 && Content.TrainedAt(b.kind).Count > 0) HdSkin.Label(new Rect(x, y, w, 22f * S), "Right-click the ground to set a rally point.", 14f, HdSkin.Muted);
        }

        string Doing(Unit u)
        {
            switch (u.order)
            {
                case OrderKind.Gather:
                    var t = _w.Get(u.targetId);
                    string what = t is Node n ? Content.ResNames[(int)n.def.res] : "Biomass (farm)";
                    return "Gathering " + what + "   " + Fmt.Int(u.carry) + " / " + Fmt.Int(_w.P(u.owner).Carry);
                case OrderKind.Return: return "Carrying " + Fmt.Int(u.carry) + " " + Content.ResNames[(int)u.carryRes] + " to a drop-off";
                case OrderKind.Build: var b = _w.GetBuilding(u.targetId); return b != null ? (b.complete ? "Repairing " : "Building ") + b.def.displayName : "Building";
                case OrderKind.Move: return "Moving";
                case OrderKind.AttackMove: return "Attack-moving";
                case OrderKind.Attack: var a = _w.Get(u.targetId); return "Attacking" + (a is Unit au ? " " + au.def.displayName : a is Building ab ? " " + ab.def.displayName : "");
                default: return u.kind == UnitKind.Drone ? "Idle — right-click a resource to gather" : "Idle";
            }
        }

        // ── Command card ──────────────────────────────────────────────────

        void CommandPanel(Rect r)
        {
            HdSkin.Panel(r);
            Block(r);
            var me = _w.Human;
            float b = 70f * S, gap = 6f * S;
            var card = _cmd.Card;
            for (int i = 0; i < card.Count && i < 15; i++)
            {
                var c = card[i];
                var br = new Rect(r.x + 12f * S + (i % 5) * (b + gap), r.y + 12f * S + (i / 5) * (b + gap), b, b);
                bool hover = br.Contains(Event.current.mousePosition);
                bool enabled = c.error == null;
                HdSkin.ButtonBg(br, c.toggled ? HdSkin.ButtonState.On : !enabled ? HdSkin.ButtonState.Disabled : hover ? HdSkin.ButtonState.Hover : HdSkin.ButtonState.Normal);
                var old = GUI.color;
                if (!enabled) GUI.color = new Color(0.5f, 0.5f, 0.55f, 0.75f);
                if (c.icon != null) GUI.DrawTexture(new Rect(br.x + 4, br.y + 4, br.width - 8, br.height - 8), c.icon);
                else HdSkin.Label(br, c.iconText ?? "?", 24f, enabled ? HdSkin.Accent : HdSkin.Muted, true, TextAnchor.MiddleCenter);
                GUI.color = old;
                if (c.key != KeyCode.None) HdSkin.Label(new Rect(br.x + 5f * S, br.y + 2f * S, 20f * S, 18f * S), c.key.ToString(), 13f, HdSkin.Gold, true);
                if (c.queued > 0) HdSkin.Label(new Rect(br.x, br.yMax - 20f * S, br.width - 5f * S, 18f * S), c.queued.ToString(), 15f, Color.white, true, TextAnchor.MiddleRight);
                if (hover) { _hoverCmd = c; _hoverCmdRect = br; }
                if (hover && Event.current.type == EventType.MouseDown && Event.current.button == 0) { _cmd.Run(c); Event.current.Use(); }
            }
        }

        string _tipTitle, _tipBody; Rect _tipAnchor; bool _tipText;
        void TipText(Rect anchor, string title, string body) { _tipTitle = title; _tipBody = body; _tipAnchor = anchor; _tipText = true; }

        void Tooltip()
        {
            var me = _w.Human;
            if (_hoverCmd != null)
            {
                var c = _hoverCmd;
                float w = 420f * S;
                string body = c.description ?? "";
                float bh = HdSkin.Height(body, 15f, w - 28f * S);
                float h = 40f * S + (c.cost.IsZero ? 0f : 30f * S) + bh + (c.error != null ? HdSkin.Height(c.error, 15f, w - 28f * S) + 8f * S : 0f) + 16f * S;
                var r = new Rect(Mathf.Min(Screen.width - w - 10f * S, _hoverCmdRect.x), _hoverCmdRect.y - h - 14f * S - (_hoverCmdRect.y - (Screen.height - 238f * S)), w, h);
                r.y = Screen.height - 238f * S - h - 8f * S;
                HdSkin.Panel(r, true);
                float y = r.y + 10f * S;
                HdSkin.Label(new Rect(r.x + 14f * S, y, w - 28f * S, 26f * S), c.label + (c.key != KeyCode.None ? "  <color=#ffd060>(" + c.key + ")</color>" : ""), 18f, Color.white, true);
                y += 30f * S;
                if (!c.cost.IsZero)
                {
                    HdSkin.CostLine(new Rect(r.x + 14f * S, y, w - 28f * S, 22f * S), c.cost, me);
                    if (c.seconds > 0f) HdSkin.Label(new Rect(r.x + 14f * S, y, w - 28f * S, 22f * S), "⏱ " + c.seconds.ToString("0") + "s", 14f, HdSkin.Muted, false, TextAnchor.MiddleRight);
                    y += 30f * S;
                }
                HdSkin.Label(new Rect(r.x + 14f * S, y, w - 28f * S, bh), body, 15f, HdSkin.Muted, false, TextAnchor.UpperLeft, true);
                y += bh + 6f * S;
                if (c.error != null) HdSkin.Label(new Rect(r.x + 14f * S, y, w - 28f * S, 40f * S), c.error, 15f, HdSkin.Bad, false, TextAnchor.UpperLeft, true);
            }
            else if (_tipText)
            {
                float w = 320f * S;
                float bh = HdSkin.Height(_tipBody, 14f, w - 24f * S);
                var r = new Rect(Mathf.Clamp(_tipAnchor.x, 4f, Screen.width - w - 4f), _tipAnchor.yMax + 6f * S, w, bh + 44f * S);
                if (r.yMax > Screen.height) r.y = _tipAnchor.y - r.height - 6f * S;
                HdSkin.Panel(r, true);
                HdSkin.Label(new Rect(r.x + 12f * S, r.y + 8f * S, w - 24f * S, 24f * S), _tipTitle, 16f, Color.white, true);
                HdSkin.Label(new Rect(r.x + 12f * S, r.y + 34f * S, w - 24f * S, bh), _tipBody, 14f, HdSkin.Muted, false, TextAnchor.UpperLeft, true);
            }
            _tipText = false;
        }

        // ── Feed, banner, toast ───────────────────────────────────────────

        void Feed(Rect r)
        {
            var log = EventLog.Instance; if (log == null) return;
            var entries = log.For(_w.humanId, 7);
            float y = r.yMax;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var e = entries[i];
                float age = (SimClock.Instance != null ? SimClock.Instance.Elapsed : 0f) - e.time;
                if (age > 25f) continue;
                float a = Mathf.Clamp01(1.3f - age / 20f);
                float h = HdSkin.Height(e.text, 15f, r.width);
                y -= h + 4f * S;
                if (y < r.y) break;
                var c = e.tint; c.a = a;
                HdSkin.Label(new Rect(r.x, y, r.width, h), "<color=#" + ColorUtility.ToHtmlStringRGB(HdSkin.Muted) + ">" + Fmt.Time(e.time) + "</color>  " + e.text, 15f, c, false, TextAnchor.UpperLeft, true);
            }
            // Big events become a banner.
            var all = log.Entries;
            for (; _seenEntries < all.Count; _seenEntries++)
            {
                var e = all[_seenEntries];
                if (e.audienceFactionId != -1 && e.audienceFactionId != _w.humanId) continue;
                if (e.channel == LogChannel.Era || e.channel == LogChannel.Tesseract || (e.channel == LogChannel.Military && e.text.Contains("launched")) || e.channel == LogChannel.System && e.text.Contains("eliminated"))
                { _banner = e.text; _bannerUntil = Time.unscaledTime + 5f; _bannerColour = e.tint; }
            }
            if (_seenEntries > all.Count) _seenEntries = all.Count;
        }

        void Banner(float Wd)
        {
            if (_banner == null || Time.unscaledTime > _bannerUntil) return;
            float a = Mathf.Clamp01((_bannerUntil - Time.unscaledTime) / 0.8f);
            float w = Mathf.Min(Wd - 80f * S, HdSkin.Width(_banner, 22f, true) + 80f * S);
            var r = new Rect(Wd * 0.5f - w * 0.5f, 74f * S, w, 48f * S);
            var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, a);
            HdSkin.Panel(r, true);
            var c = Color.Lerp(_bannerColour, Color.white, 0.3f); c.a = a;
            HdSkin.Label(r, _banner, 22f, c, true, TextAnchor.MiddleCenter);
            GUI.color = old;
        }

        void Toast(float Wd, float bottomY)
        {
            if (_cmd.toast == null || Time.unscaledTime > _cmd.toastUntil) return;
            float w = HdSkin.Width(_cmd.toast, 18f, true) + 40f * S;
            var r = new Rect(Wd * 0.5f - w * 0.5f, bottomY - 54f * S, w, 40f * S);
            HdSkin.Panel(r);
            HdSkin.Label(r, _cmd.toast, 18f, _cmd.toastBad ? HdSkin.Bad : HdSkin.Ink, true, TextAnchor.MiddleCenter);
        }

        void ModeHint(float Wd, float bottomY)
        {
            string hint = null;
            switch (_cmd.mode)
            {
                case Commander.Mode.Place: hint = "Place " + Content.Building(_cmd.placing).displayName + " — left-click to build, Shift to place more, right-click to cancel"; break;
                case Commander.Mode.AttackMove: hint = "Attack-move — click a destination or a target"; break;
                case Commander.Mode.Launch: hint = "LAUNCH — click the target. Everything in the ring is hit, your units too"; break;
                case Commander.Mode.Dimensional: hint = "DIMENSIONAL STRIKE — click anywhere on the map"; break;
            }
            if (hint == null) return;
            float w = HdSkin.Width(hint, 17f, true) + 40f * S;
            var r = new Rect(Wd * 0.5f - w * 0.5f, bottomY - 100f * S, w, 38f * S);
            HdSkin.Panel(r, true);
            HdSkin.Label(r, hint, 17f, _cmd.mode == Commander.Mode.Place ? HdSkin.Accent : HdSkin.Gold, true, TextAnchor.MiddleCenter);
        }

        void TesseractTracker(float Wd)
        {
            var t = _w.tesseract;
            if (!t.inMatch || !t.present || t.claimed) return;
            var r = new Rect(Wd - 350f * S, 66f * S, 336f * S, 64f * S);
            HdSkin.Panel(r, true);
            Block(r);
            HdSkin.Label(new Rect(r.x + 14f * S, r.y + 6f * S, r.width, 24f * S), "◆ TESSERACT ON THE MAP", 17f, new Color(0.5f, 0.95f, 1f), true);
            string status = t.holder >= 0 ? _w.NameOf(t.holder) + " channelling  " + t.hold.ToString("0") + " / " + Rules.TesseractHoldSeconds + "s" : "Unclaimed — hold it " + Rules.TesseractHoldSeconds + "s with no enemy near";
            HdSkin.Label(new Rect(r.x + 14f * S, r.y + 32f * S, r.width - 28f * S, 22f * S), status, 14f, HdSkin.Ink);
            if (t.holder >= 0) HdSkin.Bar(new Rect(r.x + 14f * S, r.yMax - 8f * S, r.width - 28f * S, 4f * S), t.hold / Rules.TesseractHoldSeconds, new Color(0.5f, 0.95f, 1f));
            if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition)) { RTSCamera.Instance?.FocusOn(t.x, t.z); Event.current.Use(); }
        }

        // ── World overlays: health bars ───────────────────────────────────

        void WorldOverlays()
        {
            if (Event.current.type != EventType.Repaint || _cam == null) return;
            var fog = _view.Fog;
            foreach (var e in _cmd.Selection) HealthBar(e, true);
            foreach (var u in _w.units)
            {
                if (u.hp >= u.maxHp || _w.tick - u.lastAttackedTick > 40) continue;
                if (u.owner != _w.humanId && !fog.Visible(u.x, u.z)) continue;
                if (_cmd.Selection.Contains(u)) continue;
                HealthBar(u, false);
            }
            if (_view.hover is Entity h && !_cmd.Selection.Contains(h)) HealthBar(h, false);
        }

        void HealthBar(Entity e, bool selected)
        {
            if (e == null || e.dead || e is Node) return;
            Vector3 top;
            float width;
            if (e is Unit u) { var v = _view.UnitViewOf(u.id); if (v == null) return; top = v.transform.position + Vector3.up * (u.def.radius * 2.2f + 1.0f); width = 36f; }
            else { var b = (Building)e; var v = _view.BuildingViewOf(b.id); if (v == null) return; top = v.Top + Vector3.up * 0.6f; width = 40f + b.size * 14f; }
            var sp = _cam.WorldToScreenPoint(top);
            if (sp.z <= 0f) return;
            float scale = Mathf.Clamp(28f / sp.z, 0.55f, 1.3f) * S;
            var r = new Rect(sp.x - width * scale * 0.5f, Screen.height - sp.y, width * scale, 5f * scale + 1f);
            float f = e.hp / e.maxHp;
            var col = e.owner == _w.humanId ? HdSkin.Good : e.owner < 0 ? HdSkin.Gold : HdSkin.Bad;
            if (e.owner == _w.humanId) col = HdSkin.Grade(f);
            HdSkin.Bar(r, f, col);
            if (e is Building bb && !bb.complete) HdSkin.Bar(new Rect(r.x, r.yMax + 2f, r.width, 3f * scale), bb.progress, HdSkin.Accent);
        }
    }

}
