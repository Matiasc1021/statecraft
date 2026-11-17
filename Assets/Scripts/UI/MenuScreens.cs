using System.Collections.Generic;
using UnityEngine;
using Deterrence.Core;
using Deterrence.Sim;

namespace Deterrence.UI
{
    /// <summary>
    /// Title screen, match setup (civilisation, battlefield, era), How to Play,
    /// pause menu and the end-of-match report — in the 16-bit pixel kit. Lives on
    /// the persistent bootstrap object, draws on top of everything (GUI.depth -10)
    /// and swallows input while open.
    ///
    /// Every number shown here is read from Rules / Content, so the help screen
    /// cannot drift from the game.
    /// </summary>
    public class MenuScreens : MonoBehaviour
    {
        enum Stage { Title, Setup }

        Stage            _stage = Stage.Title;
        float            _stageSince;
        GameFlow.State   _lastState = GameFlow.State.Menu;
        Vector2          _helpScroll, _setupScroll, _endScroll;
        readonly StarBackdrop _backdrop = new StarBackdrop();
        readonly List<System.Action> _pending = new List<System.Action>();
        void Do(System.Action a) { if (a != null) _pending.Add(a); }

        static float W => HudLayout.Width;
        static float H => HudLayout.Height;
        static Color Col(Rgb c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, 1f);

        void OnDestroy() => _backdrop.Dispose();

        void OnGUI()
        {
            var flow = GameFlow.Instance;
            if (flow == null) return;
            GUI.depth = -10;

            // Back to the title screen whenever a match hands control back to the menu.
            if (flow.state == GameFlow.State.Menu && _lastState != GameFlow.State.Menu && !flow.loading) GoTo(Stage.Title);
            _lastState = flow.state;

            bool open = true;
            HudLayout.Begin();
            if (flow.loading)
            {
                _backdrop.Draw(0.3f);
                DrawLoading();
                Crt(0.10f);
            }
            else if (flow.state == GameFlow.State.Menu)
            {
                bool title = _stage == Stage.Title && !flow.helpOpen;
                _backdrop.Draw(title ? 0f : 0.55f);
                if (flow.helpOpen)              DrawHelp(flow);
                else if (_stage == Stage.Title) DrawTitle();
                else                            DrawSetup(flow);
                Crt(0.10f);
            }
            else if (flow.state == GameFlow.State.Ended)
            {
                HudPaint.Fill(new Rect(0f, 0f, W, H), new Color(0.02f, 0f, 0.06f, 0.72f));
                if (flow.helpOpen) DrawHelp(flow); else DrawEnd(flow);
                Crt(0.08f);
            }
            else if (flow.pauseMenuOpen)
            {
                HudPaint.Fill(new Rect(0f, 0f, W, H), new Color(0.02f, 0f, 0.06f, 0.6f));
                if (flow.helpOpen) DrawHelp(flow); else DrawPause(flow);
                Crt(0.08f);
            }
            else open = false;

            if (open) HandleKeys(flow);
            if (open && (Event.current.isMouse || Event.current.type == EventType.ScrollWheel)) Event.current.Use();

            if (_pending.Count > 0)
            {
                var run = new List<System.Action>(_pending);
                _pending.Clear();
                foreach (var a in run) { try { a(); } catch (System.Exception e) { Debug.LogException(e); } }
            }
        }

        static void Crt(float strength)
        {
            var full = new Rect(0f, 0f, W, H);
            HudPaint.Scanlines(full, strength);
            HudPaint.Vignette(full, 0.55f);
        }

        void GoTo(Stage s) { _stage = s; _stageSince = Time.unscaledTime; }

        /// <summary>Alt-Tab, Shift and friends are not "any key".</summary>
        static bool IsModifier(KeyCode k)
            => k == KeyCode.None || k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.AltGr
            || k == KeyCode.LeftControl || k == KeyCode.RightControl || k == KeyCode.LeftShift || k == KeyCode.RightShift
            || k == KeyCode.LeftCommand || k == KeyCode.RightCommand || k == KeyCode.LeftWindows || k == KeyCode.RightWindows
            || k == KeyCode.CapsLock || k == KeyCode.Numlock || k == KeyCode.ScrollLock || k == KeyCode.Print;

        void HandleKeys(GameFlow flow)
        {
            var e = Event.current;
            if (flow.loading || flow.state != GameFlow.State.Menu || flow.helpOpen) return;
            // A short guard so the key that opened a screen cannot also press its buttons.
            if (Time.unscaledTime - _stageSince < 0.35f) return;

            if (_stage == Stage.Title)
            {
                bool key = e.type == EventType.KeyDown && !IsModifier(e.keyCode);
                bool click = e.type == EventType.MouseDown;
                if (key || click) { e.Use(); Do(() => { GoTo(Stage.Setup); Sfx.Play(Sfx.Kind.Confirm); }); }
            }
            else if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { e.Use(); Do(flow.StartMatch); }
                else if (e.keyCode == KeyCode.Escape) { e.Use(); Do(() => GoTo(Stage.Title)); }
            }
        }

        bool Button(string label, float width = 0f, TextStyle? st = null, Color? accent = null, float minHeight = 0f)
        {
            bool clicked = Px.Button(label, width, st ?? TextStyle.Body.Bolded().Upper(), accent, false, minHeight);
            if (clicked) Sfx.Play(Sfx.Kind.Click);
            return clicked;
        }

        // ── Logo ──────────────────────────────────────────────────────────

        const string Logo = "DETERRENCE ERA";

        static TextStyle LogoStyle(int scale) => new TextStyle
        {
            scale = scale, bold = true, tracking = 1, outline = true, outlineColor = HudPaint.Void,
            gradient = true, gradTop = HudPaint.Hex6(0xFFF6D8), gradBottom = HudPaint.Hex6(0xFF7A2F),
        };

        static TextStyle LogoWhite(int scale) => new TextStyle
        {
            scale = scale, bold = true, tracking = 1, outline = true, outlineColor = HudPaint.Void,
            gradient = true, gradTop = Color.white, gradBottom = HudPaint.Hex6(0xFFF2C8),
        };

        static int LogoScale(float widthShare)
        {
            int one = PixelFont.MeasureLine(Logo, true, false, 1);
            return Mathf.Clamp(Mathf.FloorToInt(W * widthShare / Mathf.Max(1, one)), 2, 11);
        }

        static Vector2 LogoSize(int scale) => PixelText.Measure(Logo, LogoStyle(scale));

        /// <summary>Gradient logo with a 3D extrusion and a periodic shine sweep.</summary>
        static void DrawLogo(Vector2 topLeft, int scale, float t, bool effects)
        {
            var main = LogoStyle(scale);
            var pos = new Vector2(Mathf.Round(topLeft.x), Mathf.Round(topLeft.y));

            Color[] depth = { HudPaint.Hex6(0x8A2A10), HudPaint.Hex6(0x3A0E08) };
            for (int k = 2; k >= 1; k--)
            {
                var es = new TextStyle { scale = scale, bold = true, tracking = 1, color = depth[k - 1] };
                PixelText.Draw(pos + new Vector2(k, k) * scale, Logo, es);
            }
            PixelText.Draw(pos, Logo, main);
            if (!effects) return;

            float cyc = Mathf.Repeat(t, 5f);
            if (cyc < 0.8f)
            {
                float u = Mathf.Lerp(-0.08f, 1.04f, cyc / 0.8f);
                var white = LogoWhite(scale);
                Band(pos, white, u, 0.035f, new Color(1f, 1f, 1f, 0.9f));
                Band(pos, white, u - 0.05f, 0.012f, new Color(1f, 1f, 1f, 0.55f));
            }
        }

        static void Band(Vector2 pos, TextStyle st, float u, float width, Color tint)
        {
            float u0 = Mathf.Clamp01(u), u1 = Mathf.Clamp01(u + width);
            if (u1 - u0 <= 0.001f) return;
            PixelText.DrawRegion(pos, Logo, st, new Rect(u0, 0f, u1 - u0, 1f), Vector2.zero, tint);
        }

        static void Centered(float y, string text, TextStyle st)
        {
            var size = PixelText.Measure(text, st);
            PixelText.Draw(new Vector2(Mathf.Round((W - size.x) * 0.5f), Mathf.Round(y)), text, st);
        }

        // ── Title screen ──────────────────────────────────────────────────

        void DrawTitle()
        {
            if (Event.current.type != EventType.Repaint) return;
            float t = Time.unscaledTime;
            int scale = LogoScale(0.66f);
            var logo = LogoSize(scale);
            float y = Mathf.Round(H * 0.20f);
            DrawLogo(new Vector2((W - logo.x) * 0.5f, y), scale, t, true);
            y += logo.y + scale * 2f + 14f;

            var sub = new TextStyle { scale = 2, upper = true, tracking = 3, shadow = true, shadowColor = HudPaint.Void, color = HudPaint.Cyan, shade = true,
                                      outline = true, outlineColor = HudPaint.Void };
            Centered(y, "— Five civilisations · one dark forest —", sub);
            y += PixelText.CapHeight(sub) + 12f;
            Centered(y, "A territory war of troops, gold and missiles", TextStyle.Body.With(HudPaint.Lighten(HudPaint.Muted, 0.25f)).Upper().Spaced(1).Outlined(HudPaint.Void));

            if (Mathf.Repeat(t * 1.3f, 1f) < 0.62f)
            {
                var ps = new TextStyle { scale = 2, bold = true, upper = true, tracking = 2, shadow = true, shadowColor = HudPaint.Magenta, color = Color.white,
                                         outline = true, outlineColor = HudPaint.Void };
                Centered(H * 0.72f, "Press Start", ps);
            }
            Centered(H * 0.72f + 30f, "Click or press any key", TextStyle.Body.With(HudPaint.Lighten(HudPaint.Muted, 0.35f)).Upper().Outlined(HudPaint.Void));

            var ver = TextStyle.Muted.Upper().With(HudPaint.Muted).Outlined(HudPaint.Void);
            var vs = PixelText.Measure("Build 1.0", ver);
            PixelText.Draw(new Vector2(W - vs.x - 14f, H - 22f), "Build 1.0", ver);
        }

        // ── Setup ─────────────────────────────────────────────────────────

        void DrawSetup(GameFlow flow)
        {
            float t = Time.unscaledTime;

            int ms = Mathf.Clamp(LogoScale(0.24f), 2, 4);
            var ml = LogoSize(ms);
            if (Event.current.type == EventType.Repaint)
            {
                DrawLogo(new Vector2(20f, 12f), ms, t, false);
                var crumb = TextStyle.Header.With(HudPaint.Magenta);
                PixelText.Draw(new Vector2(20f + ml.x + 16f, 12f + ml.y - PixelText.CapHeight(crumb) - 2f), "// New match", crumb);
            }

            float top = 12f + ml.y + ms * 2f + 10f;
            float avail = H - top - 10f;
            var r = Px.FittedWindow("setup", 1220f, avail, true, 0f, 520f, W, H);
            r.y = Mathf.Round(top + Mathf.Max(0f, (avail - r.height) * 0.4f));
            var inner = HudPaint.Window(r, "Prepare for deterrence", HudPaint.Cyan);

            GUILayout.BeginArea(inner);
            Px.PushWidth(inner.width);
            bool scroll = Px.Overflowing("setup", inner.height);
            if (scroll) _setupScroll = Px.BeginScroll(_setupScroll);
            GUILayout.BeginVertical();

            Px.Header("Civilisation");
            DrawCivCards(t);
            Px.Space(6f);
            Px.Header("Battlefield", HudPaint.Gold);
            DrawMapCards();
            Px.Space(6f);
            DrawDifficulty();
            Px.Space(6f);
            var map = Content.Map(MatchSettings.mapId) ?? Content.Maps[0];
            Px.Label($"You vs {Content.Civs.Count - 1} rival civilisations and {map.bots} small powers  ·  win by holding {Rules.WinLandShare * 100f:0}% of all land  ·  a Tesseract appears in {Rules.TesseractSpawnChance * 100f:0}% of matches",
                     TextStyle.Muted.Upper());
            Px.Space(8f);

            var big = new TextStyle { scale = 2, bold = true, upper = true, tracking = 1, shadow = true, shadowColor = HudPaint.Void, color = Color.white };
            float bh = PixelText.CapHeight(big) + 2f * Px.PadY + 6f;
            GUILayout.BeginHorizontal();
            if (Px.Button("▶ Start match", 0f, big, HudPaint.Magenta, false, bh)) { Sfx.Play(Sfx.Kind.Confirm); Do(flow.StartMatch); }
            Px.Space(8f);
            if (Button("How to play", 0f, null, HudPaint.Cyan, bh)) Do(() => flow.helpOpen = true);
            Px.Space(8f);
            if (Button("◀ Title", 0f, null, HudPaint.Cyan, bh)) Do(() => GoTo(Stage.Title));
            Px.Space(8f);
            if (Button("Quit", 0f, null, HudPaint.Bad, bh)) Do(GameFlow.Quit);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            Px.Space(2f);
            Px.Label("Enter: start  ·  Esc: back to title", TextStyle.Muted.Upper().With(HudPaint.Dim));

            GUILayout.EndVertical();
            Px.RecordContent("setup");
            if (scroll) Px.EndScroll();
            Px.PopWidth();
            GUILayout.EndArea();
        }

        static TextStyle CardNameStyle(Color c) => new TextStyle
        {
            scale = 2, bold = true, upper = true, shadow = true, shadowColor = HudPaint.Void, shade = true,
            color = HudPaint.Lighten(c, 0.35f),
        };

        void DrawCivCards(float t)
        {
            var civs = Content.Civs;
            int n = civs.Count;
            const float gap = 8f, pad = 8f;
            float cw = Mathf.Floor((Px.Width - gap * (n - 1)) / n);
            float inner = cw - 2f * pad - 2f;

            // Equal-height cards: measure every card's words first, pad the shorter ones.
            var heights = new float[n];
            float tallest = 0f;
            for (int i = 0; i < n; i++)
            {
                var c = civs[i];
                var isz = HudPaint.IconSize(c.emblem, 3);
                float h = Mathf.Max(isz.y, PixelText.Measure(c.displayName, CardNameStyle(Col(c.colour)), inner - isz.x - 8f).y);
                h += 5f + PixelText.Measure(c.tagline, TextStyle.Body, inner).y;
                h += 4f + HudPaint.AP;
                h += PixelText.Measure(c.bonusName, TextStyle.Strong, inner).y + PixelText.Measure("▲ " + c.bonusText, TextStyle.Body, inner).y;
                heights[i] = h; tallest = Mathf.Max(tallest, h);
            }

            GUILayout.BeginHorizontal();
            for (int i = 0; i < n; i++)
            {
                var c = civs[i];
                var col = Col(c.colour);
                bool on = MatchSettings.playerCivId == c.id;
                Px.PushWidth(cw);
                Px.BeginCard("civ:" + c.id, col, on, pad, true);

                // Emblem and name.
                var isz = HudPaint.IconSize(c.emblem, 3);
                var nameSt = CardNameStyle(col);
                float textW = Px.Width - isz.x - 8f;
                var ns = PixelText.Measure(c.displayName, nameSt, textW);
                var hr = Px.Reserve(Px.Width, Mathf.Max(isz.y, ns.y));
                if (Event.current.type == EventType.Repaint)
                {
                    HudPaint.Icon(new Vector2(hr.x, hr.y), c.emblem, col, 3);
                    PixelText.Draw(new Vector2(hr.x + isz.x + 8f, hr.y + Mathf.Max(0f, (isz.y - ns.y) * 0.5f)), c.displayName, nameSt, textW);
                    if (on && Mathf.Repeat(t * 2f, 1f) < 0.6f) PixelText.Draw(new Vector2(hr.x - 1f, hr.y - 2f), "▶", TextStyle.Body.With(Color.white));
                }
                Px.Space(5f);
                Px.Label(c.tagline, TextStyle.Body);
                Px.Rule(HudPaint.Alpha(col, 0.35f));
                Px.Label(c.bonusName, TextStyle.Strong.With(HudPaint.Lighten(col, 0.4f)));
                Px.Label("▲ " + c.bonusText, TextStyle.Body.With(HudPaint.Good));
                if (tallest > heights[i]) GUILayout.Space(tallest - heights[i]);
                Px.Space(6f);
                Px.Label(on ? "■ Selected" : "Click to select", TextStyle.Body.Upper().With(on ? HudPaint.Lighten(col, 0.3f) : HudPaint.Dim));
                Px.EndCard(pad);
                Px.PopWidth();

                var cardRect = GUILayoutUtility.GetLastRect();
                string id = c.id;
                if (GUI.Button(cardRect, GUIContent.none, GUIStyle.none) && !on)
                    Do(() => { MatchSettings.playerCivId = id; Sfx.Play(Sfx.Kind.Click); });
                if (i < n - 1) GUILayout.Space(gap);
            }
            GUILayout.EndHorizontal();
        }

        void DrawMapCards()
        {
            var maps = Content.Maps;
            int n = maps.Count;
            const float gap = 8f, pad = 8f;
            float cw = Mathf.Floor((Px.Width - gap * (n - 1)) / n);
            float inner = cw - 2f * pad - 2f;

            var heights = new float[n];
            float tallest = 0f;
            for (int i = 0; i < n; i++)
            {
                var m = maps[i];
                float h = PixelText.Measure(m.displayName, CardNameStyle(HudPaint.Gold), inner).y + 5f
                        + PixelText.Measure(m.description, TextStyle.Body, inner).y + 4f + HudPaint.AP
                        + PixelText.Measure(m.modifierName, TextStyle.Strong, inner).y + PixelText.Measure(m.modifierText, TextStyle.Body, inner).y;
                heights[i] = h; tallest = Mathf.Max(tallest, h);
            }

            GUILayout.BeginHorizontal();
            for (int i = 0; i < n; i++)
            {
                var m = maps[i];
                bool on = MatchSettings.mapId == m.id;
                Px.PushWidth(cw);
                Px.BeginCard("map:" + m.id, HudPaint.Gold, on, pad, true);
                Px.Label(m.displayName, CardNameStyle(HudPaint.Gold));
                Px.Space(5f);
                Px.Label(m.description, TextStyle.Body);
                Px.Rule(HudPaint.Alpha(HudPaint.Gold, 0.35f));
                Px.Label(m.modifierName, TextStyle.Strong.With(HudPaint.Warn));
                Px.Label(m.modifierText, TextStyle.Body.With(HudPaint.Lighten(HudPaint.Warn, 0.3f)));
                if (tallest > heights[i]) GUILayout.Space(tallest - heights[i]);
                Px.Space(6f);
                Px.Label(on ? "■ Selected" : "Click to select", TextStyle.Body.Upper().With(on ? HudPaint.Lighten(HudPaint.Gold, 0.3f) : HudPaint.Dim));
                Px.EndCard(pad);
                Px.PopWidth();

                var cardRect = GUILayoutUtility.GetLastRect();
                string id = m.id;
                if (GUI.Button(cardRect, GUIContent.none, GUIStyle.none) && !on)
                    Do(() => { MatchSettings.mapId = id; Sfx.Play(Sfx.Kind.Click); });
                if (i < n - 1) GUILayout.Space(gap);
            }
            GUILayout.EndHorizontal();
        }

        void DrawDifficulty()
        {
            Px.Header("Era", HudPaint.Magenta);
            var st = TextStyle.Body.Bolded().Upper();
            GUILayout.BeginHorizontal();
            DifficultyDef chosen = null;
            foreach (var d in Content.Difficulties)
            {
                bool on = MatchSettings.difficulty == d.level;
                if (on) chosen = d;
                var level = d.level;
                if (Px.Select(on, d.displayName, 0f, st, HudPaint.Magenta) && !on)
                    Do(() => { MatchSettings.difficulty = level; Sfx.Play(Sfx.Kind.Click); });
                Px.Space(6f);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (chosen != null)
            {
                Px.Space(4f);
                Px.Label("▸ " + chosen.description, TextStyle.Body.With(HudPaint.Lighten(HudPaint.Magenta, 0.45f)));
            }
        }

        // ── Loading ───────────────────────────────────────────────────────

        static void DrawLoading()
        {
            if (Event.current.type != EventType.Repaint) return;
            float t = Time.unscaledTime;
            int scale = LogoScale(0.5f);
            var logo = LogoSize(scale);
            float y = Mathf.Round(H * 0.3f);
            DrawLogo(new Vector2((W - logo.x) * 0.5f, y), scale, t, false);
            y += logo.y + scale * 2f + 26f;

            var st = new TextStyle { scale = 2, bold = true, upper = true, tracking = 2, shadow = true, shadowColor = HudPaint.Magenta, color = Color.white };
            Centered(y, "Charting the battlefield…", st);
            y += 30f;
            float bw = Mathf.Min(420f, W - 80f);
            HudPaint.Bar(new Rect((W - bw) * 0.5f, y, bw, 10f), 0.72f, HudPaint.Cyan);
        }

        // ── How to play ───────────────────────────────────────────────────

        void DrawHelp(GameFlow flow)
        {
            float footer = PixelText.CapHeight(TextStyle.Body) + 2f * Px.PadY + 2f + 8f;
            var r = Px.FittedWindow("help", 960f, H - 30f, true, footer, 500f, W, H);
            var inner = HudPaint.Window(r, "How to play", HudPaint.Cyan);
            float bodyH = inner.height - footer;

            GUILayout.BeginArea(inner);
            Px.PushWidth(inner.width);
            bool scroll = Px.Overflowing("help", bodyH);
            if (scroll) _helpScroll = Px.BeginScroll(_helpScroll, bodyH);
            GUILayout.BeginVertical();

            var city = Content.Structure(StructureKind.City); var port = Content.Structure(StructureKind.Port);
            var post = Content.Structure(StructureKind.DefensePost); var silo = Content.Structure(StructureKind.MissileSilo);
            var sam = Content.Structure(StructureKind.SamLauncher);

            Section("Goal",
                $"Own {Rules.WinLandShare * 100f:0}% of all land, or be the last civilisation standing. Lose every tile and you are out.");
            Section("Population: troops and workers",
                "You have one population that grows toward a cap set by your land and your cities. The first slider splits it: " +
                "TROOPS attack and defend, WORKERS earn gold. Growth is fastest around half the cap, so troops you send away grow back.");
            Section("Attacking",
                "LEFT CLICK a neighbour (or unclaimed land) to attack with the share of troops on the second slider. The attack eats their border tile by tile " +
                "until the troops run out. It advances faster on a long front and with better odds, and costs more on highland and mountain and against dense defenders. " +
                $"Clicking land you do not touch sends a transport across the void (up to {Rules.MaxTransports} at once). Opposing attacks cancel troop for troop. " +
                $"Retreating gives back {(1f - Rules.RetreatLoss) * 100f:0}% of the troops still fighting.");
            Section("Structures (right click your land)",
                $"{city.displayName} {Fmt.Num(city.baseCost)}: {city.description}.  {port.displayName} {Fmt.Num(port.baseCost)}: {port.description}.  " +
                $"{post.displayName} {Fmt.Num(post.baseCost)}: {post.description}.  {silo.displayName} {Fmt.Num(silo.baseCost)}: {silo.description}.  " +
                $"{sam.displayName} {Fmt.Num(sam.baseCost)}: {sam.description}.  Each extra one of a kind costs more. Capture a tile and its structure is yours.");
            string missiles = "";
            foreach (var k in Content.SiloMissiles)
            {
                var m = Content.Missile(k);
                missiles += $"{m.displayName} {Fmt.Num(m.cost)}: {m.description}.  ";
            }
            Section("Missiles (right click a target)",
                missiles + $"A blast returns land to nobody, kills the people on it and leaves fallout that doubles the cost of taking that ground for about a minute. " +
                $"SAM launchers fire at missiles aimed within {Rules.SamRange:0} tiles of them.");
            Section("The Tesseract",
                $"It is not in every match: each one has a {Rules.TesseractSpawnChance * 100f:0}% chance. If it surfaces, everyone is told where. " +
                $"Hold its tile for {Rules.TesseractHoldSeconds:0} seconds to claim one Dimensional Strike: no silo, no flight time, no interception.");
            Section("Diplomacy (right click a rival)",
                $"Alliances last {Rules.AllianceSeconds / 60f:0} minutes and stop you attacking each other. You can send allies troops or gold. " +
                $"Breaking one early, or nuking an ally, makes you a TRAITOR for {Rules.TraitorSeconds:0} seconds: your defence is halved and nobody forgets.");
            Section("Controls",
                "Left click: attack  ·  Right click: order menu  ·  Drag or WASD / arrows: pan  ·  Wheel: zoom  ·  H: home  ·  Space: pause  ·  Esc: close / menu  ·  F1: this help.");

            GUILayout.EndVertical();
            Px.RecordContent("help");
            if (scroll) Px.EndScroll();
            Px.Space(8f);
            if (Button("◀ Back", 0f, null, HudPaint.Cyan)) Do(() => flow.helpOpen = false);
            Px.PopWidth();
            GUILayout.EndArea();
        }

        static void Section(string title, string body)
        {
            Px.Header(title);
            Px.Label(body, TextStyle.Body);
            Px.Space(6f);
        }

        // ── Pause ─────────────────────────────────────────────────────────

        void DrawPause(GameFlow flow)
        {
            var r = Px.FittedWindow("pause", 300f, H - 40f, true, 0f, 220f, W, H);
            var inner = HudPaint.Window(r, "Paused", HudPaint.Magenta);
            GUILayout.BeginArea(inner);
            Px.PushWidth(inner.width);
            GUILayout.BeginVertical();
            if (Button("▶ Resume", -1f, null, HudPaint.Magenta)) Do(flow.TogglePauseMenu);
            Px.Space();
            if (Button("How to play", -1f))        Do(() => flow.helpOpen = true);
            Px.Space();
            if (Button("Restart match", -1f))      Do(flow.Restart);
            Px.Space();
            if (Button("Main menu", -1f))          Do(flow.ToMainMenu);
            Px.Space();
            if (Px.Button(Sfx.muted ? "Sound: off" : "Sound: on", -1f, TextStyle.Body.Bolded().Upper(), HudPaint.Cyan, !Sfx.muted))
                Do(() => { Sfx.muted = !Sfx.muted; Sfx.Play(Sfx.Kind.Click); });
            Px.Space(10f);
            if (Button("Quit game", -1f, null, HudPaint.Bad)) Do(GameFlow.Quit);
            GUILayout.EndVertical();
            Px.RecordContent("pause");
            Px.PopWidth();
            GUILayout.EndArea();
        }

        // ── End of match ──────────────────────────────────────────────────

        void DrawEnd(GameFlow flow)
        {
            var r = Px.FittedWindow("end", 860f, H - 30f, true, 0f, 460f, W, H);
            var inner = HudPaint.Window(r, flow.playerWon ? "Victory" : "Defeat", flow.playerWon ? HudPaint.Good : HudPaint.Bad);
            GUILayout.BeginArea(inner);
            Px.PushWidth(inner.width);
            bool scroll = Px.Overflowing("end", inner.height);
            if (scroll) _endScroll = Px.BeginScroll(_endScroll);
            GUILayout.BeginVertical();

            var big = new TextStyle { scale = 4, bold = true, upper = true, tracking = 1, outline = true, outlineColor = HudPaint.Void, shade = true,
                                      shadow = true, shadowColor = flow.playerWon ? HudPaint.Darken(HudPaint.Good, 0.6f) : HudPaint.Darken(HudPaint.Bad, 0.6f),
                                      color = flow.playerWon ? HudPaint.Good : HudPaint.Bad, align = PixelFont.Align.Center };
            Px.Label(flow.endHeadline, big);
            Px.Space(6f);
            Px.Label(flow.endDetail, TextStyle.Big.With(Color.white).Aligned(PixelFont.Align.Center));
            Px.Label($"Match time {HUD.Clock(flow.endTime)}", TextStyle.Muted.Upper().Aligned(PixelFont.Align.Center));
            Px.Space(8f);

            var w = Match.Instance != null ? Match.Instance.world : null;
            if (w != null)
            {
                Px.Header("Civilisations");
                float[] cols = { 0f, 0.34f, 0.48f, 0.62f, 0.76f, 0.90f };
                Row(cols, TextStyle.Muted.Upper(), HudPaint.Muted, "", "Land", "Peak", "Conquered", "Missiles", "Shot down");
                var list = new List<Player>();
                for (int i = 1; i < w.players.Count; i++) if (!w.players[i].IsBot) list.Add(w.players[i]);
                list.Sort((a, b) => a.alive != b.alive ? (a.alive ? -1 : 1) : b.tiles != a.tiles ? b.tiles.CompareTo(a.tiles) : b.peakTiles.CompareTo(a.peakTiles));
                foreach (var p in list)
                {
                    var c = HudPaint.Lighten(Col(p.colour), 0.4f);
                    string name = (p.IsHuman ? "YOU — " : "") + p.name + (p.alive ? "" : "  (fallen)");
                    Row(cols, p.IsHuman ? TextStyle.Strong : TextStyle.Body, p.alive ? c : HudPaint.Dim, name,
                        (p.tiles * 100f / Mathf.Max(1, w.landTiles)).ToString("0.0") + "%",
                        (p.peakTiles * 100f / Mathf.Max(1, w.landTiles)).ToString("0.0") + "%",
                        p.tilesConquered.ToString(), p.missilesLaunched.ToString(), p.missilesIntercepted.ToString());
                }
                var ts = w.tesseract;
                Px.Space(6f);
                Px.Label(!ts.inMatch ? "No Tesseract surfaced in this match."
                         : ts.claimed ? "The Tesseract was claimed by " + (w.P(ts.claimedBy) != null ? w.P(ts.claimedBy).name : "nobody") + "."
                         : ts.present ? "The Tesseract was on the map, unclaimed." : "A Tesseract was still on its way when the match ended.",
                         TextStyle.Body.With(HudPaint.Violet));
            }

            Px.Space(12f);
            GUILayout.BeginHorizontal();
            if (Button("▶ Play again", 0f, null, HudPaint.Magenta)) Do(flow.Restart);
            Px.Space(8f);
            if (Button("Main menu", 0f))   Do(flow.ToMainMenu);
            Px.Space(8f);
            if (Button("Quit", 0f, null, HudPaint.Bad)) Do(GameFlow.Quit);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            Px.RecordContent("end");
            if (scroll) Px.EndScroll();
            Px.PopWidth();
            GUILayout.EndArea();
        }

        static void Row(float[] cols, TextStyle st, Color c, params string[] cells)
        {
            var r = Px.Reserve(Px.Width, PixelText.CapHeight(st) + 6f);
            if (Event.current.type != EventType.Repaint) return;
            for (int i = 0; i < cells.Length && i < cols.Length; i++)
                PixelText.Draw(new Vector2(r.x + r.width * cols[i], r.y + 2f), cells[i], st.With(c));
        }
    }
}
