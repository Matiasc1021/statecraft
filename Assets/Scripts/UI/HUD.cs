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
    /// ── HUD ─────────────────────────────────────────────────────────────
    /// The in-match interface, in the 16-bit pixel kit (Px / HudPaint / PixelText).
    ///
    ///   top bar      gold, troops, workers, population, land share, clock, speed
    ///   left panel   the two OpenFront sliders (troops↔workers, attack size),
    ///                active fronts, diplomacy, arsenal, Tesseract
    ///   right panel  leaderboard and the feed
    ///   order menu   right click a tile: build on your land, or attack / launch /
    ///                negotiate on someone else's
    ///
    /// The HUD only reads the World and issues the same orders the AI uses
    /// (CombatSystem.Launch, StructureSystem.Build, MissileSystem.Launch ...).
    /// Buttons never change state mid-pass: they queue with Do(...).
    /// </summary>
    public class HUD : MonoBehaviour
    {
        public static HUD Instance { get; private set; }

        static World W => Match.Instance != null ? Match.Instance.world : null;
        static float Wd => HudLayout.Width;
        static float Ht => HudLayout.Height;
        static bool Repaint => Event.current.type == EventType.Repaint;

        // Toast (one line of feedback for an order that could not be carried out)
        string _toast; float _toastUntil; bool _toastBad;

        // Order menu
        bool    _ctxOpen;
        int     _ctxTile = -1;
        Vector2 _ctxPos;
        Rect    _ctxRect;
        bool    _ctxOverLand;      // cached: the route search is too heavy to run every GUI pass
        float   _ctxRouteAt = -10f;

        Vector2 _leftScroll;

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; HudLayout.MatchHudVisible = false; HudLayout.ModalVisible = false; }

        // ── Deferred actions ──────────────────────────────────────────────
        // IMGUI draws the same layout several times per frame (Layout, input,
        // Repaint). Changing state in the middle makes the passes disagree, so
        // every button records what it wants and it all runs after the pass.

        readonly List<System.Action> _pending = new List<System.Action>();
        void Do(System.Action a) { if (a != null) _pending.Add(a); }

        void RunDeferred()
        {
            if (_pending.Count == 0) return;
            var run = new List<System.Action>(_pending);
            _pending.Clear();
            for (int i = 0; i < run.Count; i++)
            {
                try { run[i](); }
                catch (System.Exception e) { Debug.LogException(e); }
            }
        }

        public void Toast(string text, bool bad = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            _toast = text; _toastBad = bad; _toastUntil = Time.unscaledTime + 2.6f;
            Sfx.Play(bad ? Sfx.Kind.Failure : Sfx.Kind.Click);
        }

        /// <summary>Report an order's result: null means it went through.</summary>
        void Result(string error, string okText = null)
        {
            if (error != null) Toast(error, true);
            else if (okText != null) Toast(okText);
            else Sfx.Play(Sfx.Kind.Click);
        }

        public static string Clock(float seconds)
        {
            seconds = Mathf.Max(0f, seconds);
            return $"{Mathf.FloorToInt(seconds / 60f):00}:{Mathf.FloorToInt(seconds % 60f):00}";
        }

        static Color Col(Rgb c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f);

        // ── Orders from the map ───────────────────────────────────────────

        /// <summary>Left click: attack whoever owns that tile — over land if we touch them, by transport if not.</summary>
        public void OnMapLeftClick(int tile)
        {
            var w = W; var me = w != null ? w.Human : null;
            if (me == null || !me.alive || w.phase != Phase.Playing) return;
            if (_ctxOpen) { _ctxOpen = false; return; }
            if (!w.IsLand(tile)) return;
            int owner = w.owner[tile];
            if (owner == me.id) return;
            if (w.Allied(me.id, owner)) { Toast("Allied with " + w.P(owner).name + ": right click to break it first", true); return; }
            Result(AttackTile(w, me, tile));
        }

        static string AttackTile(World w, Player me, int tile)
        {
            int owner = w.owner[tile];
            return CombatSystem.HasLandRoute(w, me.id, tile)
                ? CombatSystem.Launch(w, me.id, owner)
                : TransportSystem.Launch(w, me.id, tile);
        }

        public void OpenContext(int tile, Vector2 guiPos)
        {
            var w = W;
            if (w == null || w.phase != Phase.Playing || w.Human == null || !w.Human.alive) return;
            _ctxOpen = true; _ctxTile = tile; _ctxPos = guiPos; _ctxRouteAt = -10f;
            Sfx.Play(Sfx.Kind.Click);
        }

        // ── Keys ──────────────────────────────────────────────────────────

        void Update()
        {
            var flow = GameFlow.Instance;
            if (flow == null || flow.state != GameFlow.State.Playing) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_ctxOpen) _ctxOpen = false;
                else flow.TogglePauseMenu();
            }
            if (flow.pauseMenuOpen) return;
            if (Input.GetKeyDown(KeyCode.F1)) { flow.TogglePauseMenu(); flow.helpOpen = true; }
            var clock = SimClock.Instance;
            if (clock != null && Input.GetKeyDown(KeyCode.Space) && !Match.Instance.AwaitingSpawn) clock.paused = !clock.paused;
        }

        // ── Frame ─────────────────────────────────────────────────────────

        void OnGUI()
        {
            var w = W; var flow = GameFlow.Instance;
            var me = w != null ? w.Human : null;
            bool show = me != null && flow != null && flow.state != GameFlow.State.Menu;
            HudLayout.MatchHudVisible = show;
            HudLayout.ModalVisible = show && _ctxOpen;
            if (!show) return;

            GUI.depth = 10;
            HudLayout.Begin();

            // The order menu is drawn last but must see the mouse first.
            if (_ctxOpen && Event.current.type == EventType.MouseDown && !_ctxRect.Contains(Event.current.mousePosition))
            {
                _ctxOpen = false;
                Event.current.Use();
            }

            DrawTopBar(w, me);
            if (w.phase == Phase.Spawn) DrawSpawnPanel(w);
            else DrawLeftPanel(w, me);
            DrawRightPanel(w, me);
            DrawBottom(w, me);
            if (_ctxOpen) DrawContext(w, me);

            RunDeferred();
        }

        // ── Top bar ───────────────────────────────────────────────────────

        void DrawTopBar(World w, Player me)
        {
            var r = HudLayout.TopRect;
            if (Repaint) HudPaint.PixelBox(r, HudPaint.Void, HudPaint.Edge, HudPaint.Alpha(HudPaint.Night2, 0.97f), HudPaint.Alpha(HudPaint.Night, 0.97f), 0, HudPaint.Corners.None);

            float x = 8f;
            if (Repaint)
            {
                var col = Col(me.colour);
                string emblem = me.civ != null ? me.civ.emblem : "land";
                var es = HudPaint.IconSize(emblem, 2);
                HudPaint.Icon(new Vector2(x, (r.height - es.y) * 0.5f), emblem, col, 2);
                x += es.x + 6f;
                var ns = TextStyle.Strong.Upper().With(HudPaint.Lighten(col, 0.4f));
                PixelText.Draw(new Vector2(x, 8f), me.name, ns);
                PixelText.Draw(new Vector2(x, 22f), w.map.displayName, TextStyle.Muted.Upper());
                x += Mathf.Max(PixelText.Measure(me.name, ns).x, PixelText.Measure(w.map.displayName, TextStyle.Muted.Upper()).x) + 18f;

                Stat(ref x, "gold", Fmt.Num(me.gold), "+" + Fmt.Num(me.goldPerSecond) + "/s", HudPaint.Gold);
                Stat(ref x, "troops", Fmt.Num(me.troops), "send " + Mathf.RoundToInt(me.attackRatio * 100f) + "%", HudPaint.Bad);
                Stat(ref x, "workers", Fmt.Num(me.workers), "earn gold", HudPaint.Cyan);

                // Population against its cap.
                float pop = (float)(me.Population / System.Math.Max(1.0, me.maxPop));
                PixelText.Draw(new Vector2(x, 8f), "POP " + Fmt.Num(me.Population) + " / " + Fmt.Num(me.maxPop), TextStyle.Body);
                HudPaint.Bar(new Rect(x, 23f, 110f, 7f), pop, pop > 0.9f ? HudPaint.Warn : HudPaint.Good, "pop");
                x += 124f;

                float share = me.tiles / (float)Mathf.Max(1, w.landTiles);
                Stat(ref x, "land", (share * 100f).ToString("0.0") + "%", "win at " + Mathf.RoundToInt(Rules.WinLandShare * 100f) + "%", HudPaint.Good);
            }

            // Right side: clock, speed, pause, menu.
            var clock = SimClock.Instance;
            var st = TextStyle.Body.Bolded().Upper();
            float bx = Wd - 8f;
            float bh = 20f, by = (r.height - bh) * 0.5f;
            bx -= 48f;
            if (Px.ButtonAt(new Rect(bx, by, 48f, bh), "Menu", st, HudPaint.Magenta, false, PixelFont.Align.Center))
                Do(() => GameFlow.Instance.TogglePauseMenu());
            if (clock != null && w.phase == Phase.Playing)
            {
                bx -= 52f;
                if (Px.ButtonAt(new Rect(bx, by, 48f, bh), clock.paused ? "Play" : "Pause", st, HudPaint.Warn, clock.paused, PixelFont.Align.Center))
                    Do(() => clock.paused = !clock.paused);
                float[] speeds = { 4f, 2f, 1f, 0.5f };
                string[] names = { "4x", "2x", "1x", ".5x" };
                for (int i = 0; i < speeds.Length; i++)
                {
                    bx -= 30f;
                    float s = speeds[i];
                    if (Px.ButtonAt(new Rect(bx, by, 28f, bh), names[i], st, HudPaint.Cyan, Mathf.Approximately(clock.speedMultiplier, s), PixelFont.Align.Center))
                        Do(() => clock.speedMultiplier = s);
                }
                if (Repaint)
                {
                    string time = Clock(w.Seconds);
                    var ts = TextStyle.Number;
                    var size = PixelText.Measure(time, ts);
                    PixelText.Draw(new Vector2(bx - size.x - 12f, (r.height - size.y) * 0.5f), time, ts);
                }
            }
        }

        static void Stat(ref float x, string icon, string value, string sub, Color tint)
        {
            var isz = HudPaint.IconSize(icon, 2);
            HudPaint.Icon(new Vector2(x, 11f), icon, tint, 2);
            float tx = x + isz.x + 5f;
            var vs = TextStyle.Strong.With(HudPaint.Lighten(tint, 0.45f));
            PixelText.Draw(new Vector2(tx, 8f), value, vs);
            PixelText.Draw(new Vector2(tx, 22f), sub, TextStyle.Muted);
            x = tx + Mathf.Max(52f, Mathf.Max(PixelText.Measure(value, vs).x, PixelText.Measure(sub, TextStyle.Muted).x)) + 14f;
        }

        // ── Slider ────────────────────────────────────────────────────────

        /// <summary>A pixel slider: a gauge you can drag. Returns the new value.</summary>
        static float Slider(float value, float min, float max, Color tint)
        {
            var r = Px.Reserve(Px.Width, 12f);
            int id = GUIUtility.GetControlID(FocusType.Passive);
            var e = Event.current;
            float v01 = Mathf.InverseLerp(min, max, value);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (r.Contains(e.mousePosition) && e.button == 0) { GUIUtility.hotControl = id; v01 = Mathf.Clamp01((e.mousePosition.x - r.x) / r.width); e.Use(); }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id) { v01 = Mathf.Clamp01((e.mousePosition.x - r.x) / r.width); e.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                    break;
                case EventType.Repaint:
                    HudPaint.Bar(new Rect(r.x, r.y + 2f, r.width, 8f), v01, tint, null, false);
                    float kx = r.x + r.width * v01;
                    HudPaint.Fill(HudPaint.Snap(new Rect(kx - 2f, r.y, 4f, 12f)), HudPaint.Void);
                    HudPaint.Fill(HudPaint.Snap(new Rect(kx - 1f, r.y + 1f, 2f, 10f)), Color.white);
                    break;
            }
            return Mathf.Lerp(min, max, v01);
        }

        // ── Left panel ────────────────────────────────────────────────────

        Rect BeginPanel(Rect r)
        {
            if (Repaint) HudPaint.Panel(r);
            var inner = new Rect(r.x + 8f, r.y + 6f, r.width - 16f, r.height - 12f);
            GUILayout.BeginArea(inner);
            Px.PushWidth(inner.width);
            return inner;
        }

        static void EndPanel()
        {
            Px.PopWidth();
            GUILayout.EndArea();
        }

        void DrawSpawnPanel(World w)
        {
            BeginPanel(new Rect(0f, HudLayout.TopBar, HudLayout.LeftWidth, 210f));
            Px.Header("Choose your start", HudPaint.Magenta);
            Px.Label("Click any land tile. The rings show how much room each rival needs: you cannot start inside one.", TextStyle.Body);
            Px.Space(4f);
            Px.Label("Rivals marked by name are civilisations. Unnamed dots are small powers: easy early land.", TextStyle.Muted);
            Px.Space(8f);
            if (Px.Button("Random start", -1f, TextStyle.Body.Bolded().Upper(), HudPaint.Cyan, false, 0f, PixelFont.Align.Center))
                Do(() => { Match.Instance.SpawnRandomly(); var h = W.Human; if (h != null && h.spawnTile >= 0 && MapView.Instance != null) MapView.Instance.Focus(h.spawnTile, 7f); });
            Px.Space(6f);
            Px.Label(w.map.modifierName + ": " + w.map.modifierText, TextStyle.Muted.With(HudPaint.Warn));
            EndPanel();
        }

        void DrawLeftPanel(World w, Player me)
        {
            BeginPanel(HudLayout.LeftRect);
            _leftScroll = Px.BeginScroll(_leftScroll);
            GUILayout.BeginVertical();
            var small = TextStyle.Body.Bolded().Upper();

            if (!me.alive)
            {
                Px.Header("Eliminated", HudPaint.Bad);
                Px.Label("Your civilisation has fallen.", TextStyle.Body);
            }
            else
            {
                // The two OpenFront sliders.
                Px.Header("Population");
                Px.Label($"Troops {Mathf.RoundToInt(me.troopRatio * 100f)}%  ·  Workers {Mathf.RoundToInt((1f - me.troopRatio) * 100f)}%", TextStyle.Body);
                me.troopRatio = Slider(me.troopRatio, 0.05f, 0.95f, HudPaint.Bad);
                Px.Label("More troops: stronger attack and defence. More workers: more gold.", TextStyle.Muted);
                Px.Space(6f);
                Px.Label($"Attack with {Mathf.RoundToInt(me.attackRatio * 100f)}%  ·  {Fmt.Num(me.troops * me.attackRatio)} troops", TextStyle.Body);
                me.attackRatio = Slider(me.attackRatio, 0.05f, 1f, HudPaint.Warn);

                // Fronts.
                Px.Header("Fronts", HudPaint.Bad);
                int rows = 0;
                for (int i = 0; i < w.attacks.Count; i++)
                {
                    var a = w.attacks[i];
                    if (a.attacker != me.id) continue;
                    rows++;
                    var target = w.P(a.target);
                    GUILayout.BeginHorizontal();
                    Px.LabelW("▶ " + (target != null ? target.name : "Unclaimed land") + "  " + Fmt.Num(a.troops), TextStyle.Body.With(a.retreating ? HudPaint.Dim : HudPaint.Ink), Px.Width - 62f);
                    int id = a.id;
                    GUI.enabled = !a.retreating;
                    if (Px.Button("Retreat", 58f, TextStyle.Body, HudPaint.Warn)) Do(() => CombatSystem.Retreat(W, id));
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                    Px.Space(2f);
                }
                for (int i = 0; i < w.transports.Count; i++)
                {
                    var t = w.transports[i];
                    if (t.owner != me.id) continue;
                    rows++;
                    var target = w.P(t.target);
                    Px.Label("→ Transport to " + (target != null ? target.name : "unclaimed land") + "  " + Fmt.Num(t.troops), TextStyle.Body.With(HudPaint.Cyan));
                }
                for (int i = 0; i < w.attacks.Count; i++)
                {
                    var a = w.attacks[i];
                    if (a.target != me.id) continue;
                    rows++;
                    Px.Label("◀ " + w.P(a.attacker).name + " attacks  " + Fmt.Num(a.troops), TextStyle.Body.With(HudPaint.Bad));
                }
                if (rows == 0) Px.Label("No active fronts. Left click a neighbour to attack.", TextStyle.Muted);

                // Diplomacy.
                Px.Header("Diplomacy", HudPaint.Cyan);
                rows = 0;
                if (w.IsTraitor(me)) { rows++; Px.Label($"You are a TRAITOR for {(me.traitorUntilTick - w.tick) / World.TicksPerSecond}s: defence halved", TextStyle.Body.With(HudPaint.Bad)); }
                for (int i = 0; i < w.requests.Count; i++)
                {
                    var rq = w.requests[i];
                    if (rq.to != me.id) continue;
                    rows++;
                    int from = rq.from;
                    Px.Label(w.P(from).name + " proposes an alliance", TextStyle.Body.With(HudPaint.Warn));
                    GUILayout.BeginHorizontal();
                    if (Px.Button("Accept", 0f, small, HudPaint.Good)) Do(() => DiplomacySystem.Accept(W, from, W.humanId));
                    Px.Space(6f);
                    if (Px.Button("Decline", 0f, small, HudPaint.Bad)) Do(() => DiplomacySystem.Reject(W, from, W.humanId));
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                    Px.Space(3f);
                }
                for (int i = 1; i < w.players.Count; i++)
                {
                    if (!w.Allied(me.id, i)) continue;
                    rows++;
                    Px.Label("■ " + w.players[i].name + "  ally  " + Clock((w.allyUntil[me.id, i] - w.tick) / (float)World.TicksPerSecond), TextStyle.Body.With(HudPaint.Lighten(Col(w.players[i].colour), 0.4f)));
                }
                if (rows == 0) Px.Label("No alliances. Right click a rival to propose one.", TextStyle.Muted);

                // Arsenal.
                Px.Header("Arsenal", HudPaint.Gold);
                int silos = 0, silosReady = 0, sams = 0, samsReady = 0;
                for (int i = 0; i < w.structures.Count; i++)
                {
                    var s = w.structures[i];
                    if (s.owner != me.id || !s.Active) continue;
                    if (s.kind == StructureKind.MissileSilo) { silos++; if (s.readyTick <= w.tick) silosReady++; }
                    if (s.kind == StructureKind.SamLauncher) { sams++; if (s.readyTick <= w.tick) samsReady++; }
                }
                if (silos == 0) Px.Label("No Missile Silo. Right click your land to build one.", TextStyle.Muted);
                else Px.Label($"Silos ready {silosReady}/{silos}  ·  right click a target to launch", TextStyle.Body.With(silosReady > 0 ? HudPaint.Good : HudPaint.Warn));
                if (sams > 0) Px.Label($"SAM launchers ready {samsReady}/{sams}", TextStyle.Body.With(samsReady > 0 ? HudPaint.Good : HudPaint.Warn));
                if (me.dimensionalCharges > 0)
                    Px.Label("♦ DIMENSIONAL STRIKE READY: right click any target", TextStyle.Strong.With(HudPaint.Cyan));
            }

            // Tesseract: only ever mentioned once it exists, so its absence stays a surprise.
            var ts = w.tesseract;
            if (ts.present || ts.claimed)
            {
                Px.Header("Tesseract", HudPaint.Violet);
                if (ts.present)
                {
                    var holder = w.P(ts.holder);
                    if (holder == null) Px.Label("On the map, unheld. Capture its tile and hold it.", TextStyle.Body);
                    else
                    {
                        Px.Label("Held by " + holder.name, TextStyle.Body.With(HudPaint.Lighten(Col(holder.colour), 0.4f)));
                        Px.Bar(ts.holdTicks / (float)World.Ticks(Rules.TesseractHoldSeconds), Col(holder.colour), "tess");
                    }
                    Px.Space(3f);
                    int tile = ts.tile;
                    if (Px.Button("Show on map", 0f, small, HudPaint.Violet)) Do(() => { if (MapView.Instance != null) MapView.Instance.Focus(tile, 6f); });
                }
                else
                {
                    var by = w.P(ts.claimedBy);
                    Px.Label("Claimed by " + (by != null ? by.name : "nobody") + (by != null && by.dimensionalCharges > 0 ? ": strike not yet used" : ": strike spent"), TextStyle.Body);
                }
            }

            GUILayout.EndVertical();
            Px.EndScroll();
            EndPanel();
        }

        // ── Right panel ───────────────────────────────────────────────────

        readonly List<Player> _board = new List<Player>();

        void DrawRightPanel(World w, Player me)
        {
            BeginPanel(HudLayout.RightRect);
            GUILayout.BeginVertical();

            Px.Header("Leaderboard");
            _board.Clear();
            for (int i = 1; i < w.players.Count; i++) if (w.players[i].alive && w.players[i].tiles > 0) _board.Add(w.players[i]);
            _board.Sort((a, b) => b.tiles.CompareTo(a.tiles));
            int shown = 0;
            for (int i = 0; i < _board.Count; i++)
            {
                var p = _board[i];
                if (shown >= 9 && p != me) continue;       // top nine, and always you
                shown++;
                BoardRow(w, me, p, i + 1);
            }

            Px.Header("Feed", HudPaint.Magenta);
            var log = EventLog.Instance;
            if (log != null)
            {
                var entries = log.For(me.id, 9);
                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    float age = w.Seconds - e.time;
                    var c = age > 25f ? Color.Lerp(e.tint, HudPaint.Dim, 0.6f) : e.tint;
                    Px.Label(Clock(e.time) + " " + e.text, TextStyle.Body.With(c));
                    Px.Space(2f);
                }
                if (entries.Count == 0) Px.Label("Nothing yet.", TextStyle.Muted);
            }

            GUILayout.EndVertical();
            EndPanel();
        }

        void BoardRow(World w, Player me, Player p, int rank)
        {
            var r = Px.Reserve(Px.Width, 14f);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) Do(() => { if (MapView.Instance != null) MapView.Instance.FocusPlayer(p); });
            if (!Repaint) return;
            bool hover = r.Contains(Event.current.mousePosition);
            if (p == me) HudPaint.Fill(HudPaint.Snap(r), HudPaint.Alpha(HudPaint.Cyan, 0.14f));
            else if (hover) HudPaint.Fill(HudPaint.Snap(r), HudPaint.Alpha(Color.white, 0.08f));

            var col = Col(p.colour);
            HudPaint.Fill(HudPaint.Snap(new Rect(r.x + 1f, r.y + 3f, 7f, 7f)), HudPaint.Void);
            HudPaint.Fill(HudPaint.Snap(new Rect(r.x + 2f, r.y + 4f, 5f, 5f)), col);

            string tag = "";
            Color tagCol = HudPaint.Muted;
            if (p == me) { tag = "YOU"; tagCol = HudPaint.Cyan; }
            else if (w.Allied(me.id, p.id)) { tag = "ALLY"; tagCol = HudPaint.Good; }
            else if (DiplomacySystem.AtWar(w, me.id, p.id)) { tag = "WAR"; tagCol = HudPaint.Bad; }
            else if (w.IsTraitor(p)) { tag = "TRAITOR"; tagCol = HudPaint.Warn; }

            var ns = (p.IsBot ? TextStyle.Body.With(HudPaint.Muted) : TextStyle.Strong.With(HudPaint.Lighten(col, 0.45f)));
            string name = rank + " " + p.name;
            PixelText.Draw(new Vector2(r.x + 12f, r.y + 3f), name, ns);
            if (tag.Length > 0)
                PixelText.Draw(new Vector2(r.x + 14f + PixelText.Measure(name, ns).x + 3f, r.y + 3f), tag, TextStyle.Muted.With(tagCol));

            string share = (p.tiles * 100f / Mathf.Max(1, w.landTiles)).ToString("0.0") + "%";
            string troops = Fmt.Num(p.troops);
            var vs = TextStyle.Body;
            PixelText.Draw(new Vector2(r.xMax - PixelText.Measure(share, vs).x - 2f, r.y + 3f), share, vs);
            PixelText.Draw(new Vector2(r.xMax - 40f - PixelText.Measure(troops, vs).x, r.y + 3f), troops, TextStyle.Muted);
        }

        // ── Bottom: hover info, toast, spawn banner ───────────────────────

        void DrawBottom(World w, Player me)
        {
            if (!Repaint) return;
            float mid = (HudLayout.LeftWidth + Wd - HudLayout.RightWidth) * 0.5f;

            if (w.phase == Phase.Spawn)
            {
                var bs = new TextStyle { scale = 2, bold = true, upper = true, tracking = 1, color = Color.white, outline = true, outlineColor = HudPaint.Void, shadow = true, shadowColor = HudPaint.Magenta };
                string text = "Choose your starting tile";
                var size = PixelText.Measure(text, bs);
                if (Mathf.Repeat(Time.unscaledTime * 1.2f, 1f) < 0.75f) PixelText.Draw(new Vector2(mid - size.x * 0.5f, HudLayout.TopBar + 14f), text, bs);
            }
            var clock = SimClock.Instance;
            if (clock != null && clock.paused && w.phase == Phase.Playing)
            {
                var ps = new TextStyle { scale = 2, bold = true, upper = true, tracking = 2, color = HudPaint.Warn, outline = true, outlineColor = HudPaint.Void };
                var size = PixelText.Measure("Paused", ps);
                PixelText.Draw(new Vector2(mid - size.x * 0.5f, HudLayout.TopBar + 14f), "Paused", ps);
            }

            // Toast.
            if (_toast != null && Time.unscaledTime < _toastUntil)
            {
                var st = TextStyle.Strong.With(_toastBad ? HudPaint.Bad : HudPaint.Good);
                var size = PixelText.Measure(_toast, st);
                var box = new Rect(mid - size.x * 0.5f - 10f, Ht - 64f, size.x + 20f, size.y + 12f);
                HudPaint.PixelBox(box, HudPaint.Void, _toastBad ? HudPaint.Bad : HudPaint.Good, HudPaint.Alpha(HudPaint.Night, 0.95f), HudPaint.Alpha(HudPaint.Night2, 0.95f), 2);
                PixelText.Draw(new Vector2(box.x + 10f, box.y + 6f), _toast, st);
            }

            // What is under the cursor.
            var view = MapView.Instance;
            string info = null;
            if (view != null && view.hoverTile >= 0) info = Describe(w, view.hoverTile);
            if (info == null) info = w.phase == Phase.Spawn ? "Drag or WASD: pan  ·  Wheel: zoom"
                                   : "Left click: attack  ·  Right click: orders  ·  Drag / WASD: pan  ·  Wheel: zoom  ·  H: home  ·  Space: pause";
            var ist = TextStyle.Body.Outlined(HudPaint.Void);
            var isz = PixelText.Measure(info, ist);
            var strip = new Rect(mid - isz.x * 0.5f - 8f, Ht - HudLayout.BottomStrip - 4f, isz.x + 16f, HudLayout.BottomStrip);
            HudPaint.Fill(HudPaint.Snap(strip), HudPaint.Alpha(HudPaint.Void, 0.7f));
            PixelText.Draw(new Vector2(strip.x + 8f, strip.y + (strip.height - isz.y) * 0.5f), info, ist);
        }

        static string TerrainName(Terrain t)
        {
            switch (t)
            {
                case Terrain.Plains:   return "Plains";
                case Terrain.Highland: return "Highland (slower, costlier)";
                case Terrain.Mountain: return "Mountain (slowest, costliest)";
                case Terrain.Star:     return "Star (impassable)";
                default:               return "Void (transports only)";
            }
        }

        static string Describe(World w, int tile)
        {
            var owner = w.P(w.owner[tile]);
            string s = w.IsLand(tile) ? (owner != null ? owner.name : "Unclaimed") + "  ·  " + TerrainName(w.terrain[tile]) : TerrainName(w.terrain[tile]);
            if (w.fallout[tile] > 0) s += "  ·  FALLOUT";
            Structure st;
            if (w.structureAt.TryGetValue(tile, out st))
                s += "  ·  " + Content.Structure(st.kind).displayName + (st.level > 1 ? " L" + st.level : "") + (st.buildTicksLeft > 0 ? " (building)" : "");
            if (w.tesseract.present && w.tesseract.tile == tile) s += "  ·  TESSERACT";
            return s;
        }

        // ── Order menu ────────────────────────────────────────────────────

        void DrawContext(World w, Player me)
        {
            int tile = _ctxTile;
            if (tile < 0 || !me.alive) { _ctxOpen = false; return; }
            int ownerId = w.owner[tile];
            var owner = w.P(ownerId);
            bool land = w.IsLand(tile);
            bool mine = ownerId == me.id;

            string title = !land ? "Void" : mine ? "Your land" : owner != null ? owner.name : "Unclaimed land";
            var accent = owner != null ? HudPaint.Lighten(Col(owner.colour), 0.25f) : HudPaint.Cyan;
            var r = Px.FittedWindow("ctx", 256f, Ht - HudLayout.TopBar - 12f, true, 0f, 240f, Wd, Ht);
            r.x = Mathf.Clamp(_ctxPos.x + 14f, 4f, Wd - r.width - 4f);
            r.y = Mathf.Clamp(_ctxPos.y - 24f, HudLayout.TopBar + 4f, Mathf.Max(HudLayout.TopBar + 4f, Ht - r.height - 4f));
            _ctxRect = r;
            var inner = HudPaint.Window(r, title, accent);

            GUILayout.BeginArea(inner);
            Px.PushWidth(inner.width);
            GUILayout.BeginVertical();
            var bst = TextStyle.Body.Bolded();

            Px.Label(Describe(w, tile), TextStyle.Muted);
            Px.Space(4f);

            if (mine)
            {
                Structure here; w.structureAt.TryGetValue(tile, out here);
                Px.Header(here != null ? "Upgrade" : "Build");
                for (int i = 0; i < Content.StructureKinds.Length; i++)
                {
                    var kind = Content.StructureKinds[i];
                    if (here != null && here.kind != kind) continue;
                    var def = Content.Structure(kind);
                    string err = StructureSystem.BuildError(w, me.id, kind, tile);
                    GUI.enabled = err == null;
                    if (Px.Button(def.displayName + "   " + Fmt.Num(StructureSystem.Cost(w, me, kind)), -1f, bst, HudPaint.Gold, false, 0f, PixelFont.Align.Left, def.icon))
                        Do(() => { Result(StructureSystem.Build(W, W.humanId, kind, tile), def.displayName + " ordered"); _ctxOpen = false; });
                    GUI.enabled = true;
                    Px.Label(err ?? def.description, TextStyle.Muted.With(err != null ? HudPaint.Darken(HudPaint.Bad, 0.15f) : HudPaint.Muted));
                    Px.Space(3f);
                }
            }
            else
            {
                // Ground assault.
                if (land)
                {
                    bool allied = w.Allied(me.id, ownerId);
                    if (Time.unscaledTime - _ctxRouteAt > 0.5f) { _ctxOverLand = CombatSystem.HasLandRoute(w, me.id, tile); _ctxRouteAt = Time.unscaledTime; }
                    bool overLand = _ctxOverLand;
                    GUI.enabled = !allied;
                    string label = (overLand ? "Attack" : "Send transport") + "   " + Fmt.Num(me.troops * me.attackRatio) + " troops";
                    if (Px.Button(label, -1f, bst, HudPaint.Bad, false, 0f, PixelFont.Align.Left, "troops"))
                        Do(() => { Result(AttackTile(W, W.Human, tile)); _ctxOpen = false; });
                    GUI.enabled = true;
                    if (allied) Px.Label("Allied: break the alliance first", TextStyle.Muted);
                    else if (!overLand) Px.Label($"No land border: troops cross the void ({TransportSystem.Count(w, me.id)}/{Rules.MaxTransports} in flight)", TextStyle.Muted);
                    Px.Space(3f);
                }

                // Diplomacy.
                if (owner != null && !owner.IsBot)
                {
                    Px.Header("Diplomacy", HudPaint.Cyan);
                    if (w.Allied(me.id, ownerId))
                    {
                        if (Px.Button($"Send {Mathf.RoundToInt(Rules.DonateShare * 100f)}% of your troops", -1f, bst, HudPaint.Good)) Do(() => Result(DiplomacySystem.Donate(W, W.humanId, ownerId, false), "Troops sent"));
                        Px.Space(2f);
                        if (Px.Button($"Send {Mathf.RoundToInt(Rules.DonateShare * 100f)}% of your gold", -1f, bst, HudPaint.Good)) Do(() => Result(DiplomacySystem.Donate(W, W.humanId, ownerId, true), "Gold sent"));
                        Px.Space(2f);
                        if (Px.Button("Break alliance (become a traitor)", -1f, bst, HudPaint.Bad)) Do(() => { DiplomacySystem.Break(W, W.humanId, ownerId); _ctxOpen = false; });
                    }
                    else if (Px.Button("Propose alliance", -1f, bst, HudPaint.Cyan, false, 0f, PixelFont.Align.Left, "ally"))
                        Do(() => { Result(DiplomacySystem.Request(W, W.humanId, ownerId), W.Allied(W.humanId, ownerId) ? "Alliance formed" : "Proposal sent"); _ctxOpen = false; });
                    Px.Space(3f);
                }

                // Missiles.
                Px.Header("Missiles", HudPaint.Gold);
                bool anySilo;
                MissileSystem.FindSilo(w, me.id, tile, out anySilo);
                if (!anySilo) Px.Label("Build a Missile Silo on your land to launch missiles.", TextStyle.Muted);
                else
                    for (int i = 0; i < Content.SiloMissiles.Length; i++)
                    {
                        var kind = Content.SiloMissiles[i];
                        var def = Content.Missile(kind);
                        string err = MissileSystem.LaunchError(w, me.id, kind, tile);
                        GUI.enabled = err == null;
                        if (Px.Button(def.displayName + "   " + Fmt.Num(MissileSystem.Cost(me, kind)), -1f, bst, HudPaint.Warn, false, 0f, PixelFont.Align.Left, "missile"))
                            Do(() => { Result(MissileSystem.Launch(W, W.humanId, kind, tile), def.displayName + " launched"); _ctxOpen = false; });
                        GUI.enabled = true;
                        Px.Label(err ?? def.description, TextStyle.Muted.With(err != null ? HudPaint.Darken(HudPaint.Bad, 0.15f) : HudPaint.Muted));
                        Px.Space(3f);
                    }
                if (me.dimensionalCharges > 0)
                {
                    if (Px.Button("♦ Dimensional Strike   free", -1f, bst, HudPaint.Cyan, false, 0f, PixelFont.Align.Left, "tesseract"))
                        Do(() => { Result(MissileSystem.Launch(W, W.humanId, MissileKind.Dimensional, tile), "Dimensional Strike"); _ctxOpen = false; });
                    Px.Label(Content.Missile(MissileKind.Dimensional).description, TextStyle.Muted);
                    Px.Space(3f);
                }
            }

            Px.Space(2f);
            if (Px.Button("Close  (Esc)", -1f, TextStyle.Body, HudPaint.Dim, false, 0f, PixelFont.Align.Center)) Do(() => _ctxOpen = false);

            GUILayout.EndVertical();
            Px.RecordContent("ctx");
            Px.PopWidth();
            GUILayout.EndArea();
        }
    }
}
