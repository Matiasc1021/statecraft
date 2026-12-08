using System.Collections.Generic;
using UnityEngine;
using Deterrence.Sim;
using Deterrence.Visuals;

namespace Deterrence.UI
{
    /// <summary>
    /// ── HD INTERFACE KIT ────────────────────────────────────────────────
    /// The in-match interface is high resolution, not 16-bit: crisp OS fonts
    /// (Bahnschrift for headings, Segoe UI for text), glassy dark panels with a
    /// thin cyan edge and soft glow, rendered 3D portraits of every unit and
    /// building, and vector-style resource icons. Everything scales with the
    /// screen height (1080p = 1.0). The pixel kit (Px, PixelFont) is kept for the
    /// title and setup screens only.
    /// </summary>
    public static class HdSkin
    {
        public static float Scale => Mathf.Clamp(Screen.height / 1080f, 0.7f, 2.2f);

        public static readonly Color Ink     = new Color(0.92f, 0.96f, 1f);
        public static readonly Color Muted   = new Color(0.62f, 0.68f, 0.78f);
        public static readonly Color Accent  = new Color(0.32f, 0.86f, 1f);
        public static readonly Color Gold    = new Color(1f, 0.82f, 0.36f);
        public static readonly Color Good    = new Color(0.4f, 1f, 0.55f);
        public static readonly Color Bad     = new Color(1f, 0.36f, 0.4f);
        public static readonly Color PanelBg = new Color(0.035f, 0.045f, 0.075f, 0.86f);
        public static readonly Color[] ResColour =
        {
            new Color(0.45f, 1f, 0.5f), new Color(0.72f, 0.82f, 0.95f), new Color(1f, 0.78f, 0.3f), new Color(0.78f, 0.45f, 1f),
        };

        public static Color Grade(float v) => v > 0.6f ? Good : v > 0.3f ? Gold : Bad;

        static Font _head, _body;
        static readonly Dictionary<int, GUIStyle> _styles = new Dictionary<int, GUIStyle>();
        static Texture2D _panel, _panelHi, _button, _buttonHover, _buttonOff, _white, _glow, _bar;
        static readonly Texture2D[] _res = new Texture2D[5];

        public static Font Heading { get { if (_head == null) _head = Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift", "Segoe UI Semibold", "Arial" }, 16); return _head; } }
        public static Font Body    { get { if (_body == null) _body = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial" }, 16); return _body; } }

        public static Texture2D White { get { if (_white == null) { _white = new Texture2D(1, 1); _white.SetPixel(0, 0, Color.white); _white.Apply(); } return _white; } }

        /// <summary>A text style. size is in 1080p pixels.</summary>
        public static GUIStyle Text(float size, Color c, bool heading = false, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false, FontStyle fs = FontStyle.Normal)
        {
            int px = Mathf.RoundToInt(size * Scale);
            int key = px * 7919 + (heading ? 1 : 0) + (int)align * 13 + (wrap ? 997 : 0) + (int)fs * 31;
            if (!_styles.TryGetValue(key, out var st))
            {
                st = new GUIStyle { font = heading ? Heading : Body, fontSize = px, alignment = align, wordWrap = wrap, richText = true, fontStyle = fs, clipping = TextClipping.Overflow };
                _styles[key] = st;
            }
            st.normal.textColor = c;
            return st;
        }

        public static void Label(Rect r, string s, float size, Color c, bool heading = false, TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false, bool shadow = true)
        {
            if (shadow)
            {
                var sh = Text(size, new Color(0f, 0f, 0f, 0.75f * c.a), heading, align, wrap);
                GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), StripColour(s), sh);
            }
            GUI.Label(r, s, Text(size, c, heading, align, wrap));
        }

        static string StripColour(string s) => s.IndexOf('<') < 0 ? s : System.Text.RegularExpressions.Regex.Replace(s, "<.*?>", "");

        public static float Height(string s, float size, float width, bool heading = false)
            => Text(size, Ink, heading, TextAnchor.UpperLeft, true).CalcHeight(new GUIContent(s), width);

        public static float Width(string s, float size, bool heading = false)
            => Text(size, Ink, heading).CalcSize(new GUIContent(s)).x;

        // ── Panels ────────────────────────────────────────────────────────

        /// <summary>A 9-slice rounded rectangle with a 1px edge and an inner top highlight.</summary>
        static Texture2D Rounded(Color fill, Color edge, Color highlight, int radius, float glow)
        {
            int S = radius * 2 + 4;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, radius, S - radius), cy = Mathf.Clamp(y + 0.5f, radius, S - radius);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                float inside = Mathf.Clamp01(radius - d + 0.5f);
                float edgeK = Mathf.Clamp01(1f - Mathf.Abs(d - (radius - 1f)));
                var c = Color.Lerp(fill, highlight, Mathf.Clamp01((y - S * 0.6f) / (S * 0.4f)) * 0.5f);
                c = Color.Lerp(c, edge, edgeK);
                c.a *= inside;
                if (glow > 0f && inside < 1f) { c = edge; c.a = Mathf.Clamp01(1f - (d - radius) / 2f) * glow * 0.3f; }
                t.SetPixel(x, y, c);
            }
            t.Apply();
            return t;
        }

        static GUIStyle _nine;
        static void Nine(Rect r, Texture2D t, int border)
        {
            if (_nine == null) _nine = new GUIStyle();
            _nine.normal.background = t;
            _nine.border = new RectOffset(border, border, border, border);
            if (Event.current.type == EventType.Repaint) _nine.Draw(r, false, false, false, false);
        }

        public static void Panel(Rect r, bool lit = false)
        {
            if (_panel == null)
            {
                _panel   = Rounded(PanelBg, new Color(0.3f, 0.75f, 1f, 0.55f), new Color(0.12f, 0.16f, 0.24f, 0.9f), 8, 1f);
                _panelHi = Rounded(new Color(0.06f, 0.1f, 0.16f, 0.92f), new Color(0.4f, 0.9f, 1f, 0.9f), new Color(0.16f, 0.24f, 0.34f, 0.95f), 8, 1f);
            }
            Nine(r, lit ? _panelHi : _panel, 9);
        }

        public static void Fill(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color; GUI.color = c;
            GUI.DrawTexture(r, White);
            GUI.color = old;
        }

        public static void Frame(Rect r, Color c, float t = 1f)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c); Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c); Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        /// <summary>A rounded progress/health bar with a gloss band.</summary>
        public static void Bar(Rect r, float v, Color c, Color? back = null)
        {
            Fill(r, back ?? new Color(0f, 0f, 0f, 0.6f));
            var f = new Rect(r.x + 1, r.y + 1, Mathf.Max(0f, (r.width - 2) * Mathf.Clamp01(v)), r.height - 2);
            Fill(f, c);
            Fill(new Rect(f.x, f.y, f.width, Mathf.Max(1f, f.height * 0.35f)), new Color(1f, 1f, 1f, 0.22f));
        }

        public enum ButtonState { Normal, Hover, Disabled, On }

        public static void ButtonBg(Rect r, ButtonState s)
        {
            if (_button == null)
            {
                _button      = Rounded(new Color(0.08f, 0.11f, 0.17f, 0.95f), new Color(0.3f, 0.55f, 0.75f, 0.8f), new Color(0.16f, 0.22f, 0.32f, 1f), 6, 0f);
                _buttonHover = Rounded(new Color(0.12f, 0.2f, 0.3f, 0.98f), new Color(0.45f, 0.95f, 1f, 1f), new Color(0.22f, 0.34f, 0.46f, 1f), 6, 0f);
                _buttonOff   = Rounded(new Color(0.06f, 0.06f, 0.08f, 0.9f), new Color(0.25f, 0.27f, 0.32f, 0.7f), new Color(0.1f, 0.1f, 0.12f, 1f), 6, 0f);
            }
            Nine(r, s == ButtonState.Hover || s == ButtonState.On ? _buttonHover : s == ButtonState.Disabled ? _buttonOff : _button, 7);
        }

        /// <summary>A text button. Returns true when clicked.</summary>
        public static bool Button(Rect r, string label, float size = 17f, bool enabled = true, Color? accent = null)
        {
            bool hover = enabled && r.Contains(Event.current.mousePosition);
            ButtonBg(r, !enabled ? ButtonState.Disabled : hover ? ButtonState.Hover : ButtonState.Normal);
            Label(r, label, size, enabled ? (hover ? Color.white : accent ?? Ink) : Muted, true, TextAnchor.MiddleCenter);
            if (enabled && Event.current.type == EventType.MouseDown && Event.current.button == 0 && r.Contains(Event.current.mousePosition))
            {
                Event.current.Use();
                Deterrence.Core.Sfx.Play(Deterrence.Core.Sfx.Kind.Click);
                return true;
            }
            return false;
        }

        // ── Icons ─────────────────────────────────────────────────────────

        /// <summary>Resource glyphs: a leaf-drop (Bio), an ingot (Alloy), a bolt-crystal (Energy), a ringed orb (Exotic); 4 = population.</summary>
        public static Texture2D ResIcon(int r)
        {
            if (_res[r] != null) return _res[r];
            const int S = 64;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var col = r < 4 ? ResColour[r] : new Color(0.85f, 0.9f, 1f);
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S * 2f - 1f, v = (y + 0.5f) / S * 2f - 1f;
                float d;   // signed distance-ish: < 0 inside
                switch (r)
                {
                    case 0: { float ru = (u + v) * 0.707f, rv = (v - u) * 0.707f; d = Mathf.Max(new Vector2(ru - 0.42f, rv).magnitude - 0.82f, new Vector2(ru + 0.42f, rv).magnitude - 0.82f); break; }
                    case 1: d = Mathf.Max(Mathf.Abs(u) - 0.78f + (v + 0.3f) * 0.25f, Mathf.Abs(v) - 0.38f); break;
                    case 2: d = Mathf.Abs(u) * 1.2f + Mathf.Abs(v) * 0.7f - 0.78f; break;
                    case 3: { float rr = new Vector2(u, v).magnitude; d = Mathf.Min(rr - 0.48f, Mathf.Abs(new Vector2(u, v * 3.2f).magnitude - 0.85f) - 0.09f); break; }
                    default: { float head = new Vector2(u, v - 0.38f).magnitude - 0.3f; float body = Mathf.Max(new Vector2(u, v + 0.75f).magnitude - 0.65f, v + 0.05f); d = Mathf.Min(head, body); break; }
                }
                float a = Mathf.Clamp01(0.5f - d * S * 0.5f);
                float shade = 0.75f + 0.35f * Mathf.Clamp01(v * 0.5f + 0.5f) - 0.2f * Mathf.Clamp01(-u);
                var c = col * shade; c.a = a;
                float edge = Mathf.Clamp01(1f - Mathf.Abs(d * S * 0.5f + 1.5f) / 1.5f);
                c = Color.Lerp(c, Color.white, edge * 0.35f * a);
                t.SetPixel(x, y, c);
            }
            t.Apply(true);
            _res[r] = t;
            return t;
        }

        public static void ResAmount(Rect r, int res, string amount, Color? colour = null, float size = 18f)
        {
            float ic = r.height;
            GUI.DrawTexture(new Rect(r.x, r.y, ic, ic), ResIcon(res));
            Label(new Rect(r.x + ic + 4 * Scale, r.y, r.width - ic - 4 * Scale, r.height), amount, size, colour ?? Ink, true);
        }

        /// <summary>A cost line: icons and numbers, red where the player cannot afford it.</summary>
        public static void CostLine(Rect r, Cost c, Player p, float size = 15f)
        {
            float x = r.x;
            for (int i = 0; i < 4; i++)
            {
                float v = c[(Res)i];
                if (v <= 0f) continue;
                bool ok = p == null || p.stock[(Res)i] >= v - 0.01f;
                string s = Fmt.Int(v);
                float w = r.height + 4 * Scale + Width(s, size, true) + 10 * Scale;
                ResAmount(new Rect(x, r.y, w, r.height), i, s, ok ? Ink : Bad, size);
                x += w;
            }
        }
    }
}
