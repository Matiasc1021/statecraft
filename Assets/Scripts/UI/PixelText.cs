using System;
using System.Collections.Generic;
using UnityEngine;

namespace Deterrence.UI
{
    /// <summary>
    /// How a run of pixel text is dressed. Sizes are whole multiples of the font's
    /// pixel grid (1× body text, 2× numbers and headings, 3-5× titles), so text
    /// never mixes pixel sizes inside one line.
    /// </summary>
    public struct TextStyle
    {
        public int             scale;
        public bool            bold;
        public bool            upper;
        public bool            shadow;
        public bool            outline;
        public bool            shade;        // 16-bit vertical gradient on the ink
        public int             tracking;     // extra pixels between letters
        public PixelFont.Align align;
        public Color           color;
        public Color           shadowColor;
        public Color           outlineColor;
        public bool            gradient;     // ink coloured top-to-bottom gradTop → gradBottom
        public Color           gradTop, gradBottom;

        // ── Presets ───────────────────────────────────────────────────────
        public static TextStyle Body   => Make(1, HudPaint.Ink);
        public static TextStyle Muted  => Make(1, HudPaint.Muted);
        public static TextStyle Strong => Make(1, HudPaint.Ink).Bolded();
        public static TextStyle Header => new TextStyle { scale = 1, bold = true, upper = true, tracking = 1, shadow = true, shade = true,
                                                          color = HudPaint.Accent, shadowColor = HudPaint.ShadowInk };
        public static TextStyle Big    => new TextStyle { scale = 2, shadow = true, shade = true, color = HudPaint.Ink, shadowColor = HudPaint.ShadowInk };
        public static TextStyle Number => new TextStyle { scale = 2, shadow = true, color = HudPaint.Ink, shadowColor = HudPaint.ShadowInk };
        public static TextStyle Title  => new TextStyle { scale = 3, bold = true, upper = true, tracking = 1, shadow = true, outline = true, shade = true,
                                                          color = HudPaint.Ink, shadowColor = HudPaint.Magenta, outlineColor = HudPaint.Void };

        public static TextStyle Make(int scale, Color c)
            => new TextStyle { scale = scale, shadow = true, color = c, shadowColor = HudPaint.ShadowInk };

        public TextStyle With(Color c)                 { var s = this; s.color = c; return s; }
        public TextStyle Bolded()                      { var s = this; s.bold = true; return s; }
        public TextStyle Upper()                       { var s = this; s.upper = true; return s; }
        public TextStyle Scaled(int k)                 { var s = this; s.scale = Mathf.Max(1, k); return s; }
        public TextStyle Aligned(PixelFont.Align a)    { var s = this; s.align = a; return s; }
        public TextStyle Spaced(int t)                 { var s = this; s.tracking = t; return s; }
        public TextStyle Shaded(bool on = true)        { var s = this; s.shade = on; return s; }
        public TextStyle Outlined(Color c)             { var s = this; s.outline = true; s.outlineColor = c; return s; }
        public TextStyle Shadowed(Color c)             { var s = this; s.shadow = true; s.shadowColor = c; return s; }
        public TextStyle NoShadow()                    { var s = this; s.shadow = false; return s; }

        internal int Flags()
            => (bold ? 1 : 0) | (upper ? 2 : 0) | (shadow ? 4 : 0) | (outline ? 8 : 0) | (shade ? 16 : 0) | (gradient ? 1 << 16 : 0)
             | ((int)align << 5) | (Mathf.Clamp(tracking, 0, 15) << 8) | (Mathf.Clamp(scale, 1, 15) << 12);
    }

    /// <summary>
    /// ── PIXEL TEXT ──────────────────────────────────────────────────────
    /// Draws <see cref="PixelFont"/> text in IMGUI. Each distinct string is laid out
    /// once, rasterised once at the screen's real pixel size, and cached as a small
    /// texture — so the ink lands on whole screen pixels at any resolution and a
    /// frame costs one DrawTexture per label, no matter how long the text.
    ///
    /// Measuring is exact (the same layout the pixels come from), which is what lets
    /// every box in the interface be sized to the words and numbers inside it.
    /// </summary>
    public static class PixelText
    {
        struct Key : IEquatable<Key>
        {
            public string text;
            public uint   color, shadow, outline, grad;
            public int    flags, wrap;

            public bool Equals(Key o) => flags == o.flags && wrap == o.wrap && color == o.color && shadow == o.shadow
                                      && outline == o.outline && grad == o.grad && string.Equals(text, o.text);
            public override bool Equals(object obj) => obj is Key k && Equals(k);
            public override int GetHashCode()
            {
                unchecked
                {
                    int h = text != null ? text.GetHashCode() : 0;
                    h = h * 31 + (int)color; h = h * 31 + (int)shadow; h = h * 31 + (int)outline; h = h * 31 + (int)grad;
                    h = h * 31 + flags; h = h * 31 + wrap;
                    return h;
                }
            }
        }

        sealed class Entry
        {
            public PixelFont.Layout layout;
            public Texture2D tex;
            public float     texScale;
            public int       lastFrame;
            public int       padL, padT;
        }

        static readonly Dictionary<Key, Entry> _cache = new Dictionary<Key, Entry>();
        static readonly List<Key> _evict = new List<Key>();
        static int _lastSweep;
        const int KeepFrames = 90;
        const int MaxEntries = 1600;

        static PixelText()
        {
            // Textures are HideAndDontSave: free them when play mode or the player ends.
            Application.quitting += Clear;
        }

        // ── Measuring ─────────────────────────────────────────────────────

        /// <summary>Ink-box size in GUI units. <paramref name="maxWidth"/> wraps (0 = one line).</summary>
        public static Vector2 Measure(string text, TextStyle st, float maxWidth = 0f)
        {
            if (string.IsNullOrEmpty(text)) return Vector2.zero;
            var e = Get(text, st, maxWidth);
            int k = Mathf.Max(1, st.scale);
            return new Vector2(e.layout.width * k, e.layout.height * k);
        }

        public static float Width(string text, TextStyle st)  => Measure(text, st).x;
        public static float LineHeight(TextStyle st)          => PixelFont.LineHeight * Mathf.Max(1, st.scale);
        public static float CapHeight(TextStyle st)           => PixelFont.CapHeight * Mathf.Max(1, st.scale);
        public static int   Lines(string text, TextStyle st, float maxWidth) => string.IsNullOrEmpty(text) ? 0 : Get(text, st, maxWidth).layout.Lines;

        // ── Drawing ───────────────────────────────────────────────────────

        /// <summary>
        /// Draw text with its ink box's top-left at <paramref name="pos"/>. Wrapping and
        /// centre/right alignment use <paramref name="maxWidth"/> (0 = one line).
        /// </summary>
        public static void Draw(Vector2 pos, string text, TextStyle st, float maxWidth = 0f)
        {
            if (string.IsNullOrEmpty(text) || Event.current == null || Event.current.type != EventType.Repaint) return;
            var e = Get(text, st, maxWidth);
            int k = Mathf.Max(1, st.scale);
            float guiScale = HudLayout.Scale;
            float texScale = k * guiScale;

            if (e.tex == null || Mathf.Abs(e.texScale - texScale) > 0.001f) Bake(e, st, texScale);
            if (e.tex == null) return;

            var origin = new Vector2(pos.x - e.padL * k, pos.y - e.padT * k);
            origin = HudPaint.SnapPoint(origin);
            var r = new Rect(origin.x, origin.y, e.tex.width / guiScale, e.tex.height / guiScale);

            var oldColor = GUI.color; bool oldEnabled = GUI.enabled;
            GUI.color = Color.white; GUI.enabled = true;
            GUI.DrawTexture(r, e.tex, ScaleMode.StretchToFill, true);
            GUI.color = oldColor; GUI.enabled = oldEnabled;
        }

        /// <summary>
        /// Draw a horizontal or vertical slice of the text's pixels (0-1 across the ink box
        /// plus effects), shifted and tinted — the logo's glitch bands and shine sweep.
        /// </summary>
        public static void DrawRegion(Vector2 pos, string text, TextStyle st, Rect region01, Vector2 shift, Color tint)
        {
            if (string.IsNullOrEmpty(text) || Event.current == null || Event.current.type != EventType.Repaint) return;
            var e = Get(text, st, 0f);
            int k = Mathf.Max(1, st.scale);
            float guiScale = HudLayout.Scale;
            float texScale = k * guiScale;
            if (e.tex == null || Mathf.Abs(e.texScale - texScale) > 0.001f) Bake(e, st, texScale);
            if (e.tex == null) return;

            var origin = HudPaint.SnapPoint(new Vector2(pos.x - e.padL * k, pos.y - e.padT * k) + shift);
            float w = e.tex.width / guiScale, h = e.tex.height / guiScale;
            var dest = new Rect(origin.x + region01.x * w, origin.y + region01.y * h, region01.width * w, region01.height * h);
            var uv = new Rect(region01.x, 1f - region01.y - region01.height, region01.width, region01.height);
            var oldColor = GUI.color; bool oldEnabled = GUI.enabled;
            GUI.color = tint; GUI.enabled = true;
            GUI.DrawTextureWithTexCoords(dest, e.tex, uv, true);
            GUI.color = oldColor; GUI.enabled = oldEnabled;
        }

        /// <summary>Draw inside a rect: horizontal alignment from the style, vertically centred on the cap height.</summary>
        public static void DrawIn(Rect r, string text, TextStyle st, bool wrap = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            float wrapW = wrap ? r.width : 0f;
            var size = Measure(text, st, wrapW);
            float x = r.x;
            if (!wrap)
            {
                if (st.align == PixelFont.Align.Center) x = r.x + (r.width - size.x) * 0.5f;
                else if (st.align == PixelFont.Align.Right) x = r.xMax - size.x;
            }
            int k = Mathf.Max(1, st.scale);
            int lines = Lines(text, st, wrapW);
            // Optical centring: one line centres its capitals, not its descenders.
            float h = lines <= 1 ? PixelFont.CapHeight * k : size.y;
            float y = r.y + (r.height - h) * 0.5f;
            Draw(new Vector2(x, y), text, st, wrapW);
        }

        // ── Cache ─────────────────────────────────────────────────────────

        static Entry Get(string text, TextStyle st, float maxWidth)
        {
            int k = Mathf.Max(1, st.scale);
            int wrap = maxWidth > 0f ? Mathf.Max(1, Mathf.FloorToInt(maxWidth / k + 0.001f)) : 0;
            var key = new Key
            {
                text = text, flags = st.Flags(), wrap = wrap,
                color = st.gradient ? Pack(st.gradTop) : Pack(st.color),
                shadow = st.shadow ? Pack(st.shadowColor) : 0u, outline = st.outline ? Pack(st.outlineColor) : 0u,
                grad = st.gradient ? Pack(st.gradBottom) : 0u,
            };

            Sweep();
            if (!_cache.TryGetValue(key, out var e))
            {
                e = new Entry();
                e.layout = PixelFont.LayoutText(text, key.color, st.bold, st.upper, st.tracking, wrap, st.align);
                _cache[key] = e;
            }
            e.lastFrame = Time.frameCount;
            return e;
        }

        static void Bake(Entry e, TextStyle st, float texScale)
        {
            if (e.tex != null) { UnityEngine.Object.Destroy(e.tex); e.tex = null; }

            var fx = new PixelFont.Effects
            {
                shadow = st.shadow, shadowColor = Pack(st.shadowColor), shadowDx = 1, shadowDy = 1,
                outline = st.outline, outlineColor = Pack(st.outlineColor),
                shadeTop = st.shade ? 1.18f : 1f, shadeBottom = st.shade ? 0.78f : 1f,
                sharpen = 1.35f,
                gradient = st.gradient, gradTop = Pack(st.gradTop), gradBottom = Pack(st.gradBottom),
            };
            PixelFont.Padding(fx, out e.padL, out e.padT, out _, out _);

            var bytes = PixelFont.Rasterize(e.layout, texScale, fx, true, out int w, out int h);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false)
            {
                filterMode = FilterMode.Point,
                wrapMode   = TextureWrapMode.Clamp,
                hideFlags  = HideFlags.HideAndDontSave,
                name       = "PixelText",
            };
            tex.LoadRawTextureData(bytes);
            tex.Apply(false, true);
            e.tex = tex;
            e.texScale = texScale;
        }

        /// <summary>Drop textures nobody has drawn for a while so changing numbers don't pile up.</summary>
        static void Sweep()
        {
            int now = Time.frameCount;
            if (now - _lastSweep < 30 && _cache.Count < MaxEntries) return;
            _lastSweep = now;
            _evict.Clear();
            foreach (var kv in _cache)
                if (now - kv.Value.lastFrame > KeepFrames) _evict.Add(kv.Key);
            foreach (var k in _evict)
            {
                var e = _cache[k];
                if (e.tex != null) UnityEngine.Object.Destroy(e.tex);
                _cache.Remove(k);
            }
        }

        /// <summary>Forget everything (resolution change, domain reload).</summary>
        public static void Clear()
        {
            foreach (var kv in _cache) if (kv.Value.tex != null) UnityEngine.Object.Destroy(kv.Value.tex);
            _cache.Clear();
        }

        public static uint Pack(Color c)
        {
            var c32 = (Color32)c;
            return ((uint)c32.r << 24) | ((uint)c32.g << 16) | ((uint)c32.b << 8) | c32.a;
        }
    }
}
