using System.Collections.Generic;
using UnityEngine;

namespace Deterrence.UI
{
    /// <summary>
    /// ── PX: PIXEL WIDGETS ───────────────────────────────────────────────
    /// The handful of IMGUI controls every screen is built from — labels, headers,
    /// buttons, selectors, tabs, gauges, cards, scroll areas — drawn with
    /// <see cref="HudPaint"/> and <see cref="PixelText"/>.
    ///
    /// The rule they follow: a box is sized from the text inside it. Every widget
    /// measures its words first and reserves exactly that much GUILayout space, so
    /// nothing is clipped, nothing overflows, and no box is padded with empty space.
    /// Text wraps at <see cref="Width"/>, which containers push and pop.
    /// </summary>
    public static class Px
    {
        // ── Layout context ────────────────────────────────────────────────

        /// <summary>Content width (GUI units) that full-width widgets fill and text wraps at.</summary>
        public static float Width = 300f;
        static readonly Stack<float> _widths = new Stack<float>();

        public static void PushWidth(float w) { _widths.Push(Width); Width = Mathf.Max(8f, w); }
        public static void PopWidth()         { if (_widths.Count > 0) Width = _widths.Pop(); }

        public const float PadX = 7f;
        public const float PadY = 5f;
        public const float Gap  = 4f;

        // GUIStyle.none stretches by default: in a vertical group GUILayout would widen
        // every reserved rect to the full column. Fixed means fixed.
        static readonly GUILayoutOption[] NoStretch = { GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false) };

        public static Rect Reserve(float w, float h) => GUILayoutUtility.GetRect(w, w, h, h, NoStretch);
        public static void Space(float h = Gap) => GUILayout.Space(h);

        static bool Repaint => Event.current.type == EventType.Repaint;

        // ── Skin (pixel scrollbars) ───────────────────────────────────────

        static GUISkin _skin;

        /// <summary>Use the pixel skin for this OnGUI pass. HudLayout.Begin calls it.</summary>
        public static void UseSkin()
        {
            if (_skin == null)
            {
                _skin = Object.Instantiate(GUI.skin);
                _skin.hideFlags = HideFlags.HideAndDontSave;
                _skin.name = "DeterrencePixelSkin";

                var track = new GUIStyle { name = "verticalscrollbar", fixedWidth = 5f, margin = new RectOffset(3, 0, 0, 0) };
                track.normal.background = Solid(HudPaint.Alpha(HudPaint.Void, 0.75f));
                var thumb = new GUIStyle { name = "verticalscrollbarthumb", fixedWidth = 5f, border = new RectOffset(0, 0, 0, 0) };
                thumb.normal.background = Solid(HudPaint.Edge);
                thumb.hover.background  = Solid(HudPaint.Cyan);
                thumb.active.background = Solid(HudPaint.Cyan);
                var none = new GUIStyle { fixedWidth = 0.001f, fixedHeight = 0.001f };
                _skin.verticalScrollbar           = track;
                _skin.verticalScrollbarThumb      = thumb;
                _skin.verticalScrollbarUpButton   = new GUIStyle(none) { name = "verticalscrollbarupbutton" };
                _skin.verticalScrollbarDownButton = new GUIStyle(none) { name = "verticalscrollbardownbutton" };
                _skin.horizontalScrollbar            = new GUIStyle(none) { name = "horizontalscrollbar" };
                _skin.horizontalScrollbarThumb       = new GUIStyle(none) { name = "horizontalscrollbarthumb" };
                _skin.horizontalScrollbarLeftButton  = new GUIStyle(none) { name = "horizontalscrollbarleftbutton" };
                _skin.horizontalScrollbarRightButton = new GUIStyle(none) { name = "horizontalscrollbarrightbutton" };
                _skin.scrollView = new GUIStyle { name = "scrollview" };
            }
            GUI.skin = _skin;
        }

        static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        // ── Text ──────────────────────────────────────────────────────────

        /// <summary>Wrapped text across the current width.</summary>
        public static Rect Label(string text, TextStyle st)
        {
            if (string.IsNullOrEmpty(text)) return new Rect();
            float w = Width;
            var size = PixelText.Measure(text, st, w);
            var r = Reserve(w, size.y);
            if (Repaint) PixelText.Draw(r.position, text, st, w);
            return r;
        }

        /// <summary>Wrapped text at a given width (for columns inside a row).</summary>
        public static Rect LabelW(string text, TextStyle st, float w)
        {
            var size = PixelText.Measure(text ?? "", st, w);
            var r = Reserve(w, Mathf.Max(size.y, 1f));
            if (Repaint && !string.IsNullOrEmpty(text)) PixelText.Draw(r.position, text, st, w);
            return r;
        }

        /// <summary>One line, exactly as wide as its text.</summary>
        public static Rect LabelFit(string text, TextStyle st)
        {
            var size = PixelText.Measure(text ?? "", st);
            var r = Reserve(size.x, Mathf.Max(size.y, PixelText.CapHeight(st)));
            if (Repaint && !string.IsNullOrEmpty(text)) PixelText.Draw(r.position, text, st);
            return r;
        }

        public static void Body(string text)  => Label(text, TextStyle.Body);
        public static void Muted(string text) => Label(text, TextStyle.Muted);

        /// <summary>A section heading: "▸ TITLE" in small caps over a neon rule.</summary>
        public static void Header(string text, Color? accent = null)
        {
            var c = accent ?? HudPaint.Accent;
            Space(3f);
            var st = TextStyle.Header.With(c);
            var size = PixelText.Measure("▸ " + text, st, Width);
            var r = Reserve(Width, size.y + 4f * HudPaint.AP);
            if (Repaint)
            {
                PixelText.Draw(r.position, "▸ " + text, st, Width);
                var line = new Rect(r.x, r.yMax - 2f * HudPaint.AP, r.width, HudPaint.AP);
                HudPaint.Fill(HudPaint.Snap(line), HudPaint.Alpha(c, 0.35f));
                HudPaint.Fill(HudPaint.Snap(new Rect(r.x, line.y, Mathf.Min(r.width, size.x), HudPaint.AP)), HudPaint.Alpha(c, 0.9f));
            }
            Space(3f);
        }

        /// <summary>A one-art-pixel divider.</summary>
        public static void Rule(Color c)
        {
            Space(2f);
            var r = Reserve(Width, HudPaint.AP);
            if (Repaint) HudPaint.Fill(HudPaint.Snap(r), c);
            Space(2f);
        }

        // ── Buttons ───────────────────────────────────────────────────────

        public static HudPaint.ButtonState StateOf(Rect r, bool on)
        {
            if (!GUI.enabled) return HudPaint.ButtonState.Disabled;
            bool hover = r.Contains(Event.current.mousePosition);
            if (hover && Input.GetMouseButton(0)) return HudPaint.ButtonState.Pressed;
            if (on)    return HudPaint.ButtonState.On;
            return hover ? HudPaint.ButtonState.Hover : HudPaint.ButtonState.Normal;
        }

        /// <summary>
        /// A pixel button sized to its text. <paramref name="width"/>: &gt;0 fixed, 0 fit the
        /// text, &lt;0 fill the current width. Multi-line text grows the button downwards.
        /// </summary>
        public static bool Button(string text, float width = -1f, TextStyle? style = null, Color? accent = null,
                                  bool on = false, float minHeight = 0f, PixelFont.Align align = PixelFont.Align.Left, string icon = null)
        {
            var st  = style ?? TextStyle.Body;
            var acc = accent ?? HudPaint.Accent;
            float iconW = icon != null ? HudPaint.IconSize(icon).x + 4f : 0f;

            float w;
            if (width > 0f)      w = width;
            else if (width == 0f) w = PixelText.Measure(text, st).x + iconW + 2f * PadX;
            else                  w = Width;
            float textW = Mathf.Max(8f, w - 2f * PadX - iconW);
            var size = PixelText.Measure(text, st, textW);
            int lines = PixelText.Lines(text, st, textW);
            float textH = lines <= 1 ? PixelText.CapHeight(st) : size.y;
            float h = Mathf.Max(minHeight, textH + 2f * PadY + 2f);

            var r = Reserve(w, h);
            return ButtonAt(r, text, st, acc, on, align, icon, textW);
        }

        /// <summary>The same button at an explicit rect (for hand-placed rows).</summary>
        public static bool ButtonAt(Rect r, string text, TextStyle st, Color accent, bool on = false,
                                    PixelFont.Align align = PixelFont.Align.Left, string icon = null, float textW = -1f)
        {
            bool clicked = GUI.Button(r, GUIContent.none, GUIStyle.none);
            if (!Repaint) return clicked;

            var state = StateOf(r, on);
            HudPaint.ButtonArt(r, state, accent);

            float iconW = icon != null ? HudPaint.IconSize(icon).x + 4f : 0f;
            if (textW < 0f) textW = Mathf.Max(8f, r.width - 2f * PadX - iconW);
            var tst = st;
            if (state == HudPaint.ButtonState.Disabled) tst.color = HudPaint.Dim;
            else if (state == HudPaint.ButtonState.Hover || state == HudPaint.ButtonState.Pressed) tst.color = Color.Lerp(st.color, Color.white, 0.45f);

            int lines = PixelText.Lines(text, tst, textW);
            var size = PixelText.Measure(text, tst, textW);
            float textH = lines <= 1 ? PixelText.CapHeight(tst) : size.y;
            float y = r.y + (r.height - textH) * 0.5f + (state == HudPaint.ButtonState.Pressed ? HudPaint.AP : 0f);
            float x = r.x + PadX + iconW;
            if (lines <= 1 && align == PixelFont.Align.Center) x = r.x + iconW + (r.width - iconW - size.x) * 0.5f;
            else if (lines <= 1 && align == PixelFont.Align.Right) x = r.xMax - PadX - size.x;

            if (icon != null)
            {
                var isz = HudPaint.IconSize(icon);
                HudPaint.Icon(new Vector2(r.x + PadX - 1f, r.y + (r.height - isz.y) * 0.5f), icon,
                              state == HudPaint.ButtonState.Disabled ? HudPaint.Dim : accent);
            }
            PixelText.Draw(new Vector2(x, y), text, tst, lines > 1 ? textW : 0f);
            return clicked;
        }

        /// <summary>A selectable option: lit when on. Returns true when clicked.</summary>
        public static bool Select(bool on, string text, float width = -1f, TextStyle? style = null, Color? accent = null, float minHeight = 0f)
            => Button(text, width, style, accent, on, minHeight);

        /// <summary>A row of tabs sized to their labels. Returns the clicked index, or -1.</summary>
        public static int Tabs(string[] labels, int current, Color accent)
        {
            int clicked = -1;
            var st = TextStyle.Body.Bolded().Upper();
            float total = 0f;
            var widths = new float[labels.Length];
            for (int i = 0; i < labels.Length; i++) { widths[i] = PixelText.Measure(labels[i], st).x + 2f * PadX - 4f; total += widths[i]; }
            float gap = 2f;
            float spare = Width - total - gap * (labels.Length - 1);
            float extra = spare > 0f ? spare / labels.Length : 0f;

            float h = PixelText.CapHeight(st) + 2f * PadY + 2f;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < labels.Length; i++)
            {
                float w = widths[i] + extra;
                var r = Reserve(w, h);
                bool on = i == current;
                var tst = on ? st.With(HudPaint.Void).NoShadow() : st.With(HudPaint.Muted);
                bool hit = GUI.Button(r, GUIContent.none, GUIStyle.none);
                if (Repaint)
                {
                    var state = StateOf(r, on);
                    if (on) HudPaint.PixelBox(r, HudPaint.Void, HudPaint.Lighten(accent, 0.3f), accent, HudPaint.Darken(accent, 0.25f), 2);
                    else    HudPaint.ButtonArt(r, state == HudPaint.ButtonState.On ? HudPaint.ButtonState.Normal : state, accent);
                    if (!on && state == HudPaint.ButtonState.Hover) tst = st.With(HudPaint.Ink);
                    PixelText.DrawIn(r, labels[i], tst.Aligned(PixelFont.Align.Center));
                }
                if (hit && !on) clicked = i;
                if (i < labels.Length - 1) GUILayout.Space(gap);
            }
            GUILayout.EndHorizontal();
            return clicked;
        }

        // ── Gauges ────────────────────────────────────────────────────────

        /// <summary>A full-width gauge bar.</summary>
        public static Rect Bar(float v01, Color tint, string key = null, float height = 7f, float width = -1f)
        {
            float w = width > 0f ? width : Width;
            var r = Reserve(w, height);
            HudPaint.Bar(r, v01, tint, key);
            return r;
        }

        /// <summary>LABEL [██████░░░] VALUE — one labelled gauge on one line.</summary>
        public static void BarRow(string label, float labelW, float v01, Color tint, string value, string key = null, float valueW = 30f)
        {
            var st = TextStyle.Muted.Upper();
            float h = Mathf.Max(PixelText.CapHeight(st), 7f) + 3f;
            var r = Reserve(Width, h);
            if (!Repaint) return;
            float cy = r.y + (h - PixelText.CapHeight(st)) * 0.5f;
            PixelText.Draw(new Vector2(r.x, cy), label, st);
            var vst = TextStyle.Body.With(HudPaint.Lighten(tint, 0.35f)).Aligned(PixelFont.Align.Right);
            float vw = PixelText.Measure(value ?? "", vst).x;
            PixelText.Draw(new Vector2(r.xMax - vw, cy), value, vst);
            float bx = r.x + labelW, bw = r.width - labelW - Mathf.Max(valueW, vw) - 6f;
            HudPaint.Bar(new Rect(bx, r.y + (h - 7f) * 0.5f, bw, 7f), v01, tint, key);
        }

        /// <summary>Level pips: ■■□ as lit and unlit pixel blocks.</summary>
        public static Rect Pips(int level, int max, Color c, float size = 6f)
        {
            float a = HudPaint.AP;
            float w = max * (size + 2f);
            var r = Reserve(w, size);
            if (!Repaint) return r;
            for (int i = 0; i < max; i++)
            {
                var b = new Rect(r.x + i * (size + 2f), r.y, size, size);
                if (i < level) HudPaint.PixelBox(b, HudPaint.Void, HudPaint.Lighten(c, 0.25f), c, HudPaint.Darken(c, 0.25f), 0, HudPaint.Corners.None);
                else           HudPaint.PixelBox(b, HudPaint.Void, HudPaint.Alpha(c, 0.35f), HudPaint.Alpha(HudPaint.Void, 0.6f), HudPaint.Alpha(HudPaint.Void, 0.6f), 0, HudPaint.Corners.None);
            }
            return r;
        }

        // ── Cards ─────────────────────────────────────────────────────────
        // IMGUI lays out before it knows how tall a group will be, so a card draws its
        // frame from the rect its contents occupied last frame. Steady content means a
        // steady frame; a change settles on the very next frame.

        static readonly Dictionary<string, Rect> _cards = new Dictionary<string, Rect>();
        static readonly Stack<string> _cardIds = new Stack<string>();

        public static void BeginCard(string id, Color border, bool lit = false, float pad = 6f, bool clickable = false)
        {
            if (Repaint && _cards.TryGetValue(id, out var r))
            {
                bool hover = clickable && !lit && GUI.enabled && r.Contains(Event.current.mousePosition);
                if (lit)        HudPaint.PixelBox(r, HudPaint.Void, border, Color.Lerp(HudPaint.Plate, border, 0.22f), Color.Lerp(HudPaint.Night2, border, 0.1f), 3);
                else if (hover) HudPaint.PixelBox(r, HudPaint.Void, HudPaint.Lighten(border, 0.35f), Color.Lerp(HudPaint.Plate, border, 0.12f), Color.Lerp(HudPaint.Night2, border, 0.05f), 3);
                else            HudPaint.PixelBox(r, HudPaint.Void, HudPaint.Alpha(border, 0.8f), HudPaint.Alpha(HudPaint.Plate, 0.9f), HudPaint.Alpha(HudPaint.Night2, 0.9f), 3);
            }
            _cardIds.Push(id);
            GUILayout.BeginVertical(GUILayout.Width(Width));
            GUILayout.Space(pad);
            GUILayout.BeginHorizontal();
            GUILayout.Space(pad + 1f);
            GUILayout.BeginVertical(GUILayout.Width(Width - 2f * pad - 2f));
            PushWidth(Width - 2f * pad - 2f);
        }

        public static void EndCard(float pad = 6f)
        {
            PopWidth();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.Space(pad);
            GUILayout.EndVertical();
            string id = _cardIds.Count > 0 ? _cardIds.Pop() : null;
            if (id != null && Repaint) _cards[id] = GUILayoutUtility.GetLastRect();
        }

        // ── Fitted windows ────────────────────────────────────────────────
        // A window's height comes from its content's height last frame, so a modal
        // is exactly as tall as what is in it (up to the screen), and scrolls beyond.

        static readonly Dictionary<string, float> _content = new Dictionary<string, float>();

        /// <summary>Space a window's frame and title strip take beyond its content.</summary>
        public static float WindowChrome(bool titled)
        {
            var probe = new Rect(0f, 0f, 400f, 1000f);
            return probe.height - HudPaint.WindowInner(probe, titled).height;
        }

        /// <summary>
        /// A centred window rect sized to its remembered content height (plus <paramref name="footer"/>),
        /// never taller than <paramref name="maxHeight"/>.
        /// </summary>
        public static Rect FittedWindow(string id, float width, float maxHeight, bool titled, float footer, float firstGuess,
                                        float screenW, float screenH, float yBias = 0.5f)
        {
            float content = _content.TryGetValue(id, out var v) ? v : firstGuess;
            float h = Mathf.Min(maxHeight, content + footer + WindowChrome(titled) + 2f);
            width = Mathf.Min(width, screenW - 16f);
            return new Rect(Mathf.Round((screenW - width) * 0.5f), Mathf.Round((screenH - h) * yBias), width, h);
        }

        /// <summary>Call right after EndVertical of the window's content group.</summary>
        public static void RecordContent(string id)
        {
            if (Repaint) _content[id] = GUILayoutUtility.GetLastRect().height;
        }

        public static bool Overflowing(string id, float available)
            => _content.TryGetValue(id, out var v) && v > available + 1f;

        // ── Scroll areas ──────────────────────────────────────────────────

        public static Vector2 BeginScroll(Vector2 pos, float height = -1f)
        {
            var p = height > 0f ? GUILayout.BeginScrollView(pos, GUILayout.Height(height)) : GUILayout.BeginScrollView(pos);
            PushWidth(Width - 9f);
            return p;
        }

        public static void EndScroll()
        {
            PopWidth();
            GUILayout.EndScrollView();
        }
    }
}
