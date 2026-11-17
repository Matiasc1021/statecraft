using System.Collections.Generic;
using UnityEngine;

namespace Deterrence.UI
{
    /// <summary>
    /// ── HUD PAINT ───────────────────────────────────────────────────────
    /// The 16-bit cyberpunk paint kit every screen draws with: the neon palette,
    /// pixel-snapped boxes with chamfered corners, segmented LED bars, stepped
    /// sparklines, pixel icons and CRT scanlines.
    ///
    /// Everything snaps to the real screen-pixel grid (see <see cref="Snap"/>), so
    /// borders stay one crisp pixel wide at any resolution instead of smearing
    /// across two. IMGUI stays the toolkit on purpose: no Canvas, no prefabs, no
    /// imported art — the repo still runs the moment it is cloned.
    /// </summary>
    public static class HudPaint
    {
        // ── Palette ───────────────────────────────────────────────────────
        public static readonly Color Void      = Hex6(0x07040F);
        public static readonly Color Night     = Hex6(0x0E0A26);
        public static readonly Color Night2    = Hex6(0x1A1240);
        public static readonly Color Plate     = Hex6(0x1B2150);
        public static readonly Color PlateHi   = Hex6(0x2C3680);
        public static readonly Color Edge      = Hex6(0x2E3A7A);
        public static readonly Color Cyan      = Hex6(0x36E8FF);
        public static readonly Color Magenta   = Hex6(0xFF3FB0);
        public static readonly Color Violet    = Hex6(0x8A5CFF);
        public static readonly Color Gold      = Hex6(0xFFD23F);
        public static readonly Color Ink       = Hex6(0xE8F4FF);
        public static readonly Color Good      = Hex6(0x5CFF8A);
        public static readonly Color Warn      = Hex6(0xFFC23F);
        public static readonly Color Bad       = Hex6(0xFF4F6D);
        public static readonly Color Muted     = Hex6(0x8C93C4);
        public static readonly Color Dim       = Hex6(0x5A6090);
        public static readonly Color Accent    = Cyan;
        public static readonly Color ShadowInk = new Color(0f, 0f, 0f, 0.78f);

        public static Color Grade(float v01) => v01 > 0.6f ? Good : v01 > 0.35f ? Warn : Bad;

        public static Color Hex6(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
        public static Color Lighten(Color c, float t) => Color.Lerp(c, Color.white, t);
        public static Color Darken(Color c, float t)  => Color.Lerp(c, Color.black, t);
        public static Color Alpha(Color c, float a)   { c.a = a; return c; }

        // ── Rich-text helpers (the pixel font reads IMGUI tags) ───────────
        public static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
        public static string Tinted(string text, Color c) => $"<color=#{Hex(c)}>{text}</color>";
        public static string Signed(float v, string format = "0.0") => (v >= 0f ? "+" : "") + v.ToString(format);

        // ── Textures ──────────────────────────────────────────────────────
        static Texture2D _px, _scan, _vignette;
        static readonly Dictionary<long, Texture2D> _gradients = new Dictionary<long, Texture2D>();

        public static Texture2D Pixel
        {
            get
            {
                if (_px == null)
                {
                    _px = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, name = "HudPixel" };
                    _px.SetPixel(0, 0, Color.white);
                    _px.Apply();
                }
                return _px;
            }
        }

        // ── Pixel grid ────────────────────────────────────────────────────
        // GUI units are scaled by HudLayout.Scale, which is rarely a whole number.
        // Snapping each box to whole screen pixels — and drawing its details in
        // whole "art pixels" from there — is what keeps the pixel art pixel-sharp.

        static Vector2 _origin;

        /// <summary>Call with an identity GUI.matrix at the top of OnGUI (HudLayout.Begin does).</summary>
        public static void CaptureOrigin() => _origin = GUIUtility.GUIToScreenPoint(Vector2.zero);

        /// <summary>One screen pixel, in GUI units.</summary>
        public static float OnePx => 1f / HudLayout.Scale;
        /// <summary>Screen pixels per art pixel: the chunkiness of borders, bars and icons.</summary>
        public static int ArtPx => Mathf.Max(1, Mathf.FloorToInt(HudLayout.Scale + 0.5f));
        /// <summary>One art pixel, in GUI units.</summary>
        public static float AP => ArtPx / HudLayout.Scale;

        /// <summary>
        /// Nudge a GUI point by less than one screen pixel so it lands on a pixel edge.
        /// Uses only the forward GUI→screen mapping (measured locally, so it holds inside
        /// areas and scroll views): ScreenToGUIPoint does not invert it under a scaled
        /// GUI.matrix inside GUILayout areas, and would shift whole panels.
        /// </summary>
        public static Vector2 SnapPoint(Vector2 p)
        {
            var s = GUIUtility.GUIToScreenPoint(p);
            var t = GUIUtility.GUIToScreenPoint(p + Vector2.one);
            float kx = t.x - s.x, ky = t.y - s.y;           // screen pixels per GUI unit, here
            if (kx < 0.05f || ky < 0.05f) return p;
            float rx = s.x - _origin.x, ry = s.y - _origin.y;
            return new Vector2(p.x + (Mathf.Round(rx) - rx) / kx, p.y + (Mathf.Round(ry) - ry) / ky);
        }

        public static Rect Snap(Rect r)
        {
            var a = SnapPoint(r.min);
            var b = SnapPoint(r.max);
            return Rect.MinMaxRect(a.x, a.y, Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        static bool Repainting => Event.current != null && Event.current.type == EventType.Repaint;

        // ── Raw fills ─────────────────────────────────────────────────────

        public static void Fill(Rect r, Color c)
        {
            if (!Repainting || c.a <= 0f) return;
            var old = GUI.color; bool en = GUI.enabled;
            GUI.color = c; GUI.enabled = true;
            GUI.DrawTexture(r, Pixel);
            GUI.color = old; GUI.enabled = en;
        }

        public static void Frame(Rect r, Color c, float t = 1f)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y + t, t, r.height - 2f * t), c);
            Fill(new Rect(r.xMax - t, r.y + t, t, r.height - 2f * t), c);
        }

        /// <summary>A banded vertical gradient — eight steps of colour, the way a 16-bit palette would do it.</summary>
        public static void VGradient(Rect r, Color top, Color bottom, int bands = 8)
        {
            if (!Repainting) return;
            bands = Mathf.Clamp(bands, 2, 64);
            long key = ((long)PixelText.Pack(top) << 32) ^ PixelText.Pack(bottom) ^ ((long)bands << 58);
            if (!_gradients.TryGetValue(key, out var tex) || tex == null)
            {
                tex = new Texture2D(1, bands, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave, name = "HudGradient" };
                for (int i = 0; i < bands; i++)
                    tex.SetPixel(0, bands - 1 - i, Color.Lerp(top, bottom, i / (float)(bands - 1)));
                tex.Apply();
                _gradients[key] = tex;
            }
            var old = GUI.color; bool en = GUI.enabled;
            GUI.color = Color.white; GUI.enabled = true;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true);
            GUI.color = old; GUI.enabled = en;
        }

        static readonly Dictionary<long, Texture2D> _hgradients = new Dictionary<long, Texture2D>();

        /// <summary>A banded left-to-right gradient — the heat ramp inside a gauge.</summary>
        public static void HGradient(Rect r, Color left, Color right, int bands = 8)
        {
            if (!Repainting || r.width <= 0f) return;
            bands = Mathf.Clamp(bands, 2, 64);
            long key = ((long)PixelText.Pack(left) << 32) ^ PixelText.Pack(right) ^ ((long)bands << 58);
            if (!_hgradients.TryGetValue(key, out var tex) || tex == null)
            {
                tex = new Texture2D(bands, 1, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave, name = "HudHGradient" };
                for (int i = 0; i < bands; i++) tex.SetPixel(i, 0, Color.Lerp(left, right, i / (float)(bands - 1)));
                tex.Apply();
                _hgradients[key] = tex;
            }
            var old = GUI.color; bool en = GUI.enabled;
            GUI.color = Color.white; GUI.enabled = true;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true);
            GUI.color = old; GUI.enabled = en;
        }

        // ── Pixel boxes ───────────────────────────────────────────────────

        /// <summary>Which corners are cut on the diagonal.</summary>
        [System.Flags] public enum Corners { None = 0, TL = 1, TR = 2, BL = 4, BR = 8, Tech = TL | BR, All = 15 }

        /// <summary>
        /// A pixel-art box: a dark outline ring, a coloured border ring, a banded fill,
        /// and diagonally cut corners. Built from runs of whole art pixels.
        /// </summary>
        public static void PixelBox(Rect r, Color outline, Color border, Color fillTop, Color fillBottom, int chamfer = 2, Corners corners = Corners.Tech)
        {
            if (!Repainting) return;
            var R = Snap(r);
            float a = AP;
            int W = Mathf.Max(1, Mathf.RoundToInt(R.width / a));
            int H = Mathf.Max(1, Mathf.RoundToInt(R.height / a));
            int c = Mathf.Clamp(chamfer, 0, Mathf.Max(0, Mathf.Min(W, H) / 2 - 2));
            int band = Mathf.Min(c + 2, H / 2);

            var old = GUI.color; bool en = GUI.enabled;
            GUI.enabled = true;

            // Top and bottom bands: per-row runs (that is where the diagonals live).
            // Only the first and last few columns of a row can differ; the middle is one run.
            int edge = Mathf.Min(W, c + 3);
            for (int j = 0; j < H; j++)
            {
                if (j == band && H - band > band) j = H - band;    // skip the uniform middle
                var fill = j < H / 2 ? fillTop : fillBottom;
                if (W > 2 * edge)
                {
                    Runs(R, a, j, 0, edge, W, H, c, corners, outline, border, fill);
                    int mid = Layer(edge, j, W, H, c, corners);
                    if (mid >= 0) Raw(R.x + edge * a, R.y + j * a, (W - 2 * edge) * a, a, mid == 0 ? outline : mid == 1 ? border : fill);
                    Runs(R, a, j, W - edge, W, W, H, c, corners, outline, border, fill);
                }
                else Runs(R, a, j, 0, W, W, H, c, corners, outline, border, fill);
            }

            // Uniform middle: two rings as strips, then the gradient fill.
            if (H - 2 * band > 0)
            {
                float y = R.y + band * a, h = (H - 2 * band) * a;
                Raw(R.x, y, a, h, outline);
                Raw(R.x + (W - 1) * a, y, a, h, outline);
                if (W > 2)
                {
                    Raw(R.x + a, y, a, h, border);
                    Raw(R.x + (W - 2) * a, y, a, h, border);
                }
                if (W > 4)
                {
                    float t = band / (float)H, b = 1f - t;
                    var r2 = new Rect(R.x + 2 * a, y, (W - 4) * a, h);
                    if (fillTop == fillBottom) Raw(r2.x, r2.y, r2.width, r2.height, fillTop);
                    else VGradient(r2, Color.Lerp(fillTop, fillBottom, t), Color.Lerp(fillTop, fillBottom, b), Mathf.Clamp((H - 2 * band) / 3, 2, 10));
                }
            }

            GUI.color = old; GUI.enabled = en;
        }

        static bool Same(int a, int b) => (a >= 2 && b >= 2) || a == b;

        static void Runs(Rect R, float a, int j, int from, int to, int W, int H, int c, Corners corners,
                         Color outline, Color border, Color fill)
        {
            int i = from;
            while (i < to)
            {
                int layer = Layer(i, j, W, H, c, corners);
                int start = i;
                while (i < to && Same(Layer(i, j, W, H, c, corners), layer)) i++;
                if (layer < 0) continue;
                Raw(R.x + start * a, R.y + j * a, (i - start) * a, a, layer == 0 ? outline : layer == 1 ? border : fill);
            }
        }

        static int Layer(int i, int j, int W, int H, int c, Corners k)
        {
            int d = Mathf.Min(Mathf.Min(i, j), Mathf.Min(W - 1 - i, H - 1 - j));
            if (c > 0)
            {
                if ((k & Corners.TL) != 0) d = Mathf.Min(d, i + j - c);
                if ((k & Corners.TR) != 0) d = Mathf.Min(d, (W - 1 - i) + j - c);
                if ((k & Corners.BL) != 0) d = Mathf.Min(d, i + (H - 1 - j) - c);
                if ((k & Corners.BR) != 0) d = Mathf.Min(d, (W - 1 - i) + (H - 1 - j) - c);
            }
            return d;
        }

        static void Raw(float x, float y, float w, float h, Color c)
        {
            if (c.a <= 0f || w <= 0f || h <= 0f) return;
            GUI.color = c;
            GUI.DrawTexture(new Rect(x, y, w, h), Pixel);
        }

        /// <summary>A HUD side panel: translucent night-blue with a cyan edge.</summary>
        public static void Panel(Rect r)
        {
            PixelBox(r, Alpha(Void, 0.95f), Alpha(Edge, 0.95f), Alpha(Night, 0.93f), Alpha(Night2, 0.93f), 3);
        }

        /// <summary>A window with a title strip: the 16-bit menu box. Returns the content rect.</summary>
        public static Rect Window(Rect r, string title, Color accent)
        {
            PixelBox(r, Void, accent, Alpha(Night, 0.97f), Alpha(Night2, 0.97f), 4);
            bool titled = !string.IsNullOrEmpty(title);
            if (titled)
            {
                var strip = TitleStrip(r);
                Fill(Snap(strip), Alpha(Darken(accent, 0.72f), 0.85f));
                Fill(Snap(new Rect(strip.x, strip.yMax, strip.width, AP)), Alpha(accent, 0.6f));
                var st = TextStyle.Header.With(Lighten(accent, 0.2f));
                PixelText.DrawIn(new Rect(strip.x + 8f, strip.y, strip.width - 16f, strip.height), "▸ " + title, st);
                // Rivets on the title strip: small pixel details sell the hardware look.
                float a = AP;
                Fill(Snap(new Rect(strip.xMax - 10f * a, strip.y + strip.height * 0.5f - a, 2f * a, 2f * a)), Alpha(accent, 0.8f));
                Fill(Snap(new Rect(strip.xMax - 6f * a, strip.y + strip.height * 0.5f - a, 2f * a, 2f * a)), Alpha(accent, 0.5f));
            }
            return WindowInner(r, titled);
        }

        static Rect TitleStrip(Rect r)
        {
            float a = AP;
            float th = PixelText.CapHeight(TextStyle.Header) + 10f;
            return new Rect(r.x + 3f * a, r.y + 3f * a, r.width - 6f * a, th);
        }

        /// <summary>The content rect of a window, without drawing it.</summary>
        public static Rect WindowInner(Rect r, bool titled)
        {
            float a = AP;
            const float pad = 10f;
            if (!titled) return new Rect(r.x + pad, r.y + pad, r.width - 2f * pad, r.height - 2f * pad);
            var strip = TitleStrip(r);
            float top = strip.yMax + a + 8f;
            return new Rect(r.x + pad, top, r.width - 2f * pad, r.yMax - pad - top);
        }

        /// <summary>A centred modal frame: double neon border.</summary>
        public static void Modal(Rect r)
        {
            PixelBox(r, Void, Magenta, Alpha(Night, 0.98f), Alpha(Night2, 0.98f), 5);
            float a = AP;
            var inner = new Rect(r.x + 3f * a, r.y + 3f * a, r.width - 6f * a, r.height - 6f * a);
            PixelBox(inner, new Color(0, 0, 0, 0), Alpha(Cyan, 0.35f), new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), 3);
        }

        // ── Buttons ───────────────────────────────────────────────────────

        public enum ButtonState { Normal, Hover, Pressed, On, Disabled }

        public static void ButtonArt(Rect r, ButtonState s, Color accent)
        {
            switch (s)
            {
                case ButtonState.Hover:
                    PixelBox(r, Void, accent, Lighten(Plate, 0.12f), Plate, 2); break;
                case ButtonState.Pressed:
                    PixelBox(r, Void, accent, Darken(Plate, 0.35f), Darken(Plate, 0.15f), 2); break;
                case ButtonState.On:
                    PixelBox(r, Void, accent, Color.Lerp(Plate, accent, 0.28f), Color.Lerp(Plate, accent, 0.12f), 2); break;
                case ButtonState.Disabled:
                    PixelBox(r, Alpha(Void, 0.9f), Hex6(0x262B4A), Hex6(0x10132A), Hex6(0x0C0F22), 2); break;
                default:
                    PixelBox(r, Void, Edge, PlateHi, Plate, 2); break;
            }
        }

        // ── Bars ──────────────────────────────────────────────────────────
        // Segmented LED bars with a highlight row, a shadow row, a bright leading
        // edge and — when keyed — easing, a fighting-game damage trail and a shine.

        sealed class BarAnim { public float shown, trail, last; }
        static readonly Dictionary<string, BarAnim> _bars = new Dictionary<string, BarAnim>();

        public static void Bar(Rect r, float fill01, Color tint) => Bar(r, fill01, tint, null);

        public static void Bar(Rect r, float fill01, Color tint, string key, bool segmented = true)
        {
            if (!Repainting) return;
            float v = Mathf.Clamp01(fill01);
            float shown = v, trail = v;
            float now = Time.unscaledTime;
            if (key != null)
            {
                if (!_bars.TryGetValue(key, out var an)) { an = new BarAnim { shown = v, trail = v, last = now }; _bars[key] = an; }
                float dt = Mathf.Clamp(now - an.last, 0f, 0.1f);
                an.last = now;
                an.shown = Mathf.MoveTowards(Mathf.Lerp(an.shown, v, 1f - Mathf.Exp(-dt * 10f)), v, dt * 0.05f);
                if (v >= an.trail) an.trail = an.shown;
                else an.trail = Mathf.Max(an.shown, an.trail - dt * 0.35f);
                shown = an.shown; trail = an.trail;
            }

            var R = Snap(r);
            float a = AP;
            int W = Mathf.Max(3, Mathf.RoundToInt(R.width / a));
            int H = Mathf.Max(3, Mathf.RoundToInt(R.height / a));
            var old = GUI.color; bool en = GUI.enabled;
            GUI.enabled = true;

            int iw = W - 2, ih = H - 2;
            float ix = R.x + a, iy = R.y + a;
            int fw  = Mathf.RoundToInt(iw * shown);
            int tw  = Mathf.RoundToInt(iw * trail);

            // Neon glow: the lit length of the tube bleeds a little light around the case.
            if (fw > 0)
            {
                float gl = (fw + 2) * a;
                Raw(R.x - a, R.y - a, gl + 2f * a, H * a + 2f * a, Alpha(tint, 0.26f));
                if (H >= 6) Raw(R.x - 2f * a, R.y - 2f * a, gl + 4f * a, H * a + 4f * a, Alpha(tint, 0.09f));
            }

            // Case and well.
            Raw(R.x, R.y, W * a, H * a, Void);
            Raw(ix, iy, iw * a, ih * a, Hex6(0x0B0E24));

            int seg = segmented && ih >= 2 ? Mathf.Max(3, ih + 2) : 0;
            // Faint empty segments so an empty bar still reads as a gauge.
            if (seg > 0)
                for (int x = seg - 1; x < iw; x += seg) Raw(ix + x * a, iy, a, ih * a, Hex6(0x060814));

            if (tw > fw) Raw(ix + fw * a, iy, (tw - fw) * a, ih * a, Alpha(Lighten(tint, 0.5f), 0.55f));

            if (fw > 0)
            {
                // Heat ramp: darker at the base, hottest at the leading edge.
                HGradient(new Rect(ix, iy, fw * a, ih * a), Darken(tint, 0.3f), Lighten(tint, 0.12f), Mathf.Clamp(fw / 3, 2, 12));
                GUI.color = old;
                if (ih >= 3)
                {
                    Raw(ix, iy, fw * a, a, Alpha(Lighten(tint, 0.6f), 0.85f));
                    Raw(ix, iy + (ih - 1) * a, fw * a, a, Alpha(Darken(tint, 0.5f), 0.9f));
                }
                else if (ih == 2) Raw(ix, iy, fw * a, a, Alpha(Lighten(tint, 0.4f), 0.85f));
                if (seg > 0)
                    for (int x = seg - 1; x < fw - 1; x += seg) Raw(ix + x * a, iy, a, ih * a, Alpha(Darken(tint, 0.65f), 0.85f));
                Raw(ix + (fw - 1) * a, iy, a, ih * a, Lighten(tint, 0.75f));    // hot leading edge

                if (key != null && fw > 6)
                {
                    float phase = Mathf.Repeat(now * 0.45f + (key.GetHashCode() & 0xFF) / 255f, 1.6f);
                    if (phase < 1f)
                    {
                        int sx = Mathf.RoundToInt(phase * (fw + 4)) - 4;
                        int x0 = Mathf.Max(0, sx), x1 = Mathf.Min(fw - 1, sx + 3);
                        if (x1 > x0) Raw(ix + x0 * a, iy, (x1 - x0) * a, ih * a, new Color(1f, 1f, 1f, 0.28f));
                    }
                }
            }

            GUI.color = old; GUI.enabled = en;
        }

        /// <summary>A thin pixel tick across a bar, e.g. the dominance threshold.</summary>
        public static void BarMarker(Rect r, float at01, Color c)
        {
            if (!Repainting) return;
            var R = Snap(r);
            float a = AP;
            float x = R.x + Mathf.Round(Mathf.Clamp01(at01) * (R.width / a - 1)) * a;
            Fill(new Rect(x, R.y - a, a, R.height + 2f * a), c);
        }

        /// <summary>A stepped, filled price history: retro equaliser columns with a bright top pixel.</summary>
        public static void Sparkline(Rect r, float[] values, Color tint, float baseline)
        {
            if (!Repainting) return;
            var R = Snap(r);
            float a = AP;
            Raw2(R, Alpha(Void, 0.6f));
            if (values == null || values.Length < 2) return;

            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < values.Length; i++) { min = Mathf.Min(min, values[i]); max = Mathf.Max(max, values[i]); }
            min = Mathf.Min(min, baseline); max = Mathf.Max(max, baseline);
            if (max - min < 0.0001f) max = min + 1f;

            int W = Mathf.Max(2, Mathf.RoundToInt(R.width / a));
            int H = Mathf.Max(2, Mathf.RoundToInt(R.height / a));
            var old = GUI.color; bool en = GUI.enabled; GUI.enabled = true;

            int by = H - 1 - Mathf.RoundToInt((baseline - min) / (max - min) * (H - 1));
            for (int x = 0; x < W; x += 2) Raw(R.x + x * a, R.y + by * a, a, a, new Color(1f, 1f, 1f, 0.25f));

            for (int x = 0; x < W; x++)
            {
                float t = x / (float)(W - 1) * (values.Length - 1);
                int i0 = Mathf.FloorToInt(t), i1 = Mathf.Min(values.Length - 1, i0 + 1);
                float v = Mathf.Lerp(values[i0], values[i1], t - i0);
                int h = 1 + Mathf.RoundToInt((v - min) / (max - min) * (H - 1));
                Raw(R.x + x * a, R.y + (H - h) * a, a, h * a, Alpha(tint, 0.28f));
                Raw(R.x + x * a, R.y + (H - h) * a, a, a, tint);
            }
            GUI.color = old; GUI.enabled = en;
        }

        static void Raw2(Rect r, Color c) { var old = GUI.color; bool en = GUI.enabled; GUI.enabled = true; Raw(r.x, r.y, r.width, r.height, c); GUI.color = old; GUI.enabled = en; }

        // ── CRT dressing ──────────────────────────────────────────────────

        /// <summary>Darkens every other screen row — the CRT scanline look.</summary>
        public static void Scanlines(Rect r, float strength = 0.18f)
        {
            if (!Repainting) return;
            if (_scan == null)
            {
                _scan = new Texture2D(1, 2, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave, name = "HudScan" };
                _scan.SetPixel(0, 0, new Color(0f, 0f, 0f, 1f));
                _scan.SetPixel(0, 1, new Color(0f, 0f, 0f, 0f));
                _scan.Apply();
            }
            var R = Snap(r);
            float rows = R.height * HudLayout.Scale / Mathf.Max(2, ArtPx * 2);
            var old = GUI.color; bool en = GUI.enabled;
            GUI.color = new Color(1f, 1f, 1f, strength); GUI.enabled = true;
            GUI.DrawTextureWithTexCoords(R, _scan, new Rect(0f, 0f, 1f, rows), true);
            GUI.color = old; GUI.enabled = en;
        }

        /// <summary>Darkened corners, like the curve of an old tube.</summary>
        public static void Vignette(Rect r, float strength = 0.65f)
        {
            if (!Repainting) return;
            if (_vignette == null)
            {
                const int n = 64;
                _vignette = new Texture2D(n, n, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave, name = "HudVignette" };
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                        float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy);
                        _vignette.SetPixel(x, y, new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.35f, d))));
                    }
                _vignette.Apply();
            }
            var old = GUI.color; bool en = GUI.enabled;
            GUI.color = new Color(1f, 1f, 1f, strength); GUI.enabled = true;
            GUI.DrawTexture(r, _vignette, ScaleMode.StretchToFill, true);
            GUI.color = old; GUI.enabled = en;
        }

        // ── Icons ─────────────────────────────────────────────────────────
        // Hand-placed pixel icons: '#' takes the tint, 'o' is a dark outline, '+' is
        // a highlight. Built once into textures; tinted with GUI.color at draw time.

        static readonly Dictionary<string, string[]> IconArt = new Dictionary<string, string[]>
        {
            // Resources (7×7)
            { "creds", new[] { "..###..", ".#+++#.", "#+#####", "#+#....", "#+#####", ".#+++#.", "..###.." } },
            { "power", new[] { "....##.", "...##..", "..##...", ".#####.", "...##..", "..##...", ".##...." } },
            { "scrap", new[] { ".#.#.#.", ".#####.", "###+###", "##+.+##", "###+###", ".#####.", ".#.#.#." } },
            { "chips", new[] { ".#.#.#.", "#######", "#+++++#", "#+###+#", "#+++++#", "#######", ".#.#.#." } },
            { "data",  new[] { ".#####.", "#+++++#", ".#####.", "#+++++#", ".#####.", "#+++++#", ".#####." } },
            // Interface glyphs (7×7)
            { "eye",   new[] { ".......", "..###..", ".#+++#.", "#+###+#", ".#+++#.", "..###..", "......." } },
            { "alert", new[] { "...#...", "..#+#..", "..#+#..", ".#+#+#.", ".#+++#.", "#+#+#+#", "#######" } },
            { "lock",  new[] { "..###..", ".#...#.", ".#...#.", "#######", "#+++++#", "#++#++#", "#######" } },
            { "clock", new[] { "..###..", ".#+#+#.", "#++#++#", "#++##+#", "#+++++#", ".#+++#.", "..###.." } },
            // Deterrence Era resources and structures (7×7)
            { "gold",    new[] { "..###..", ".#+++#.", "#+###+#", "#+#.#+#", "#+###+#", ".#+++#.", "..###.." } },
            { "troops",  new[] { "...#...", "..###..", "..#+#..", ".#####.", "#.###.#", "..#.#..", ".##.##." } },
            { "workers", new[] { "..###..", ".#####.", "..#+#..", "..###..", ".#####.", "#.###.#", "..#.#.." } },
            { "land",    new[] { ".......", "..##...", ".####.#", "#######", "#######", ".#####.", "......." } },
            { "city",    new[] { "...#...", "..###..", "#.#+#.#", "###+###", "#+###+#", "#+#+#+#", "#######" } },
            { "port",    new[] { "...#...", "..###..", "...#...", "#..#..#", "#..#..#", ".#.#.#.", "..###.." } },
            { "post",    new[] { "#.#.#.#", "#######", ".#+++#.", ".#+#+#.", ".#+++#.", ".#####.", "#######" } },
            { "silo",    new[] { "...#...", "..#+#..", "..#+#..", "..#+#..", ".##+##.", "#######", "#.#.#.#" } },
            { "sam",     new[] { "#.....#", ".#...#.", "..#.#..", "...#...", "..###..", ".#+++#.", "#######" } },
            { "missile", new[] { "....###", "...#+##", "..#+##.", ".#+##..", "###+...", ".##....", "#.#...." } },
            { "tesseract", new[] { "#######", "#.....#", "#.###.#", "#.#+#.#", "#.###.#", "#.....#", "#######" } },
            { "ally",    new[] { ".......", ".#...#.", "#+#.#+#", "#++#++#", ".#+++#.", "..#+#..", "...#..." } },
            // Civilisation emblems (11×11)
            { "trisolaris", new[] { "....###....", "...#+++#...", "...#+#+#...", "....###....", "...........", ".###...###.",
                                    "#+++#.#+++#", "#+#+#.#+#+#", "#+++#.#+++#", ".###...###.", "..........." } },
            { "earth",   new[] { "...#####...", "..#++#++#..", ".#+##+++##.", "#+###++++##", "#++##+++###", "#+++++#+###",
                             "#++++###++#", "#+++####++#", ".#++###++#.", "..#++#++#..", "...#####..." } },
            { "centauri", new[] { ".....#.....", ".....#.....", "..#..#..#..", "...#.#.#...", "....###....", "####+++####",
                                  "....###....", "...#.#.#...", "..#..#..#..", ".....#.....", ".....#....." } },
            { "pluckers", new[] { "...........", ".#.......#.", ".##.....##.", ".#+#...#+#.", ".#++###++#.", ".#+++++++#.",
                                  "..#+#+#+#..", "...#+++#...", "....#+#....", ".....#.....", "..........." } },
            { "zero",    new[] { "...#####...", "..#+++++#..", ".#+#####+#.", "#+#.....#+#", "#+#..#..#+#", "#+#.###.#+#",
                             "#+#..#..#+#", "#+#.....#+#", ".#+#####+#.", "..#+++++#..", "...#####..." } },
            // Corp emblems (11×11)
            { "nexus", new[] { "...#####...", "..#+++++#..", ".#+#+#+#+#.", "#+#+++++#+#", "#+++###+++#", "###########",
                               "#+++###+++#", "#+#+++++#+#", ".#+#+#+#+#.", "..#+++++#..", "...#####..." } },
            { "kurogane", new[] { "...#.#.#...", "..#######..", ".##+++++##.", "##++###++##", ".#+#...#+#.", "##+#...#+##",
                                  ".#+#...#+#.", "##++###++##", ".##+++++##.", "..#######..", "...#.#.#..." } },
            { "umbra", new[] { "...........", "...#####...", ".##+++++##.", "#++#####++#", "#+##+++##+#", "#+#++#++#+#",
                               "#+##+++##+#", "#++#####++#", ".##+++++##.", "...#####...", "..........." } },
            { "helix", new[] { "#+.....+#..", ".#+...+#...", "..#+.+#....", "...#+#.....", "..#+.+#....", ".#+...+#...",
                               "#+.....+#..", ".#+...+#...", "..#+.+#....", "...#+#.....", "..#+.+#...." } },
        };

        static readonly Dictionary<string, Texture2D> _icons = new Dictionary<string, Texture2D>();

        static Texture2D IconTex(string id)
        {
            if (_icons.TryGetValue(id, out var t) && t != null) return t;
            if (!IconArt.TryGetValue(id, out var art)) return null;
            int h = art.Length, w = 0;
            foreach (var row in art) w = Mathf.Max(w, row.Length);
            // One pixel of dark outline all round, baked in.
            t = new Texture2D(w + 2, h + 2, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave, name = "HudIcon_" + id };
            var px = new Color[(w + 2) * (h + 2)];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < art[y].Length; x++)
                {
                    char ch = art[y][x];
                    if (ch == '.') continue;
                    var c = ch == '+' ? new Color(0.62f, 0.62f, 0.62f, 1f) : Color.white;
                    px[(h - y) * (w + 2) + x + 1] = c;
                }
            for (int y = 0; y < h + 2; y++)
                for (int x = 0; x < w + 2; x++)
                {
                    int i = y * (w + 2) + x;
                    if (px[i].a > 0f) continue;
                    bool near = false;
                    for (int dy = -1; dy <= 1 && !near; dy++)
                        for (int dx = -1; dx <= 1 && !near; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= w + 2 || ny >= h + 2) continue;
                            var n = px[ny * (w + 2) + nx];
                            if (n.a > 0f && (n.r > 0.01f)) near = true;
                        }
                    if (near) px[i] = new Color(0f, 0f, 0f, 0.9f);
                }
            t.SetPixels(px);
            t.Apply();
            _icons[id] = t;
            return t;
        }

        /// <summary>Size of an icon in GUI units at an integer zoom (1 = one art pixel per icon pixel).</summary>
        public static Vector2 IconSize(string id, int zoom = 1)
        {
            var t = IconTex(id);
            if (t == null) return Vector2.zero;
            return new Vector2(t.width, t.height) * AP * Mathf.Max(1, zoom);
        }

        public static void Icon(Vector2 pos, string id, Color tint, int zoom = 1)
        {
            if (!Repainting) return;
            var t = IconTex(id);
            if (t == null) return;
            var p = SnapPoint(pos);
            var sz = IconSize(id, zoom);
            var old = GUI.color; bool en = GUI.enabled;
            GUI.color = tint; GUI.enabled = true;
            GUI.DrawTexture(new Rect(p.x, p.y, sz.x, sz.y), t, ScaleMode.StretchToFill, true);
            GUI.color = old; GUI.enabled = en;
        }
    }
}
