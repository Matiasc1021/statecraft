using System;
using System.Collections.Generic;
using System.Text;

namespace Deterrence.UI
{
    /// <summary>
    /// ── PIXEL FONT ──────────────────────────────────────────────────────
    /// A hand-drawn, variable-width 5×7 pixel font with two-row descenders, plus
    /// the rich-text layout and the rasteriser that turn a string into pixels.
    ///
    /// Why it exists: the interface is meant to read like a 16-bit console menu,
    /// and no system font looks like that. Like every other piece of art in this
    /// repo it is made from code — no font asset, no TextMeshPro import — so a
    /// fresh clone still runs the moment Play is pressed.
    ///
    /// Plain C# on purpose (no UnityEngine types): the layout and rasteriser can be
    /// exercised and previewed under Mono. <see cref="PixelText"/> wraps it for IMGUI.
    /// </summary>
    public static class PixelFont
    {
        // ── Metrics (font pixels) ─────────────────────────────────────────
        public const int CapHeight  = 7;
        public const int Rows       = 9;          // cap height + two-row descender
        public const int LineGap    = 2;
        public const int LineHeight = Rows + LineGap;
        public const int Tracking   = 1;          // blank columns between glyphs
        public const int SpaceWidth = 2;

        /// <summary>One glyph: column bitmasks per row (bit 0 = leftmost column).</summary>
        sealed class Glyph
        {
            public int    width;
            public uint[] rows = new uint[Rows];
        }

        static readonly Dictionary<char, Glyph> _regular = new Dictionary<char, Glyph>();
        static readonly Dictionary<char, Glyph> _bold    = new Dictionary<char, Glyph>();
        static Glyph _fallbackRegular, _fallbackBold;

        // ── Glyph table ───────────────────────────────────────────────────
        // Rows top to bottom, '|' separated, '#' = ink. Rows 0-6 sit on the
        // baseline; rows 7-8 are the descender. Missing rows are blank.

        static readonly string[] Table =
        {
            "A", ".###.|#...#|#...#|#####|#...#|#...#|#...#",
            "B", "####.|#...#|#...#|####.|#...#|#...#|####.",
            "C", ".###.|#...#|#....|#....|#....|#...#|.###.",
            "D", "####.|#...#|#...#|#...#|#...#|#...#|####.",
            "E", "#####|#....|#....|####.|#....|#....|#####",
            "F", "#####|#....|#....|####.|#....|#....|#....",
            "G", ".###.|#...#|#....|#.###|#...#|#...#|.####",
            "H", "#...#|#...#|#...#|#####|#...#|#...#|#...#",
            "I", "###|.#.|.#.|.#.|.#.|.#.|###",
            "J", "..##|...#|...#|...#|...#|#..#|.##.",
            "K", "#...#|#..#.|#.#..|##...|#.#..|#..#.|#...#",
            "L", "#...|#...|#...|#...|#...|#...|####",
            "M", "#...#|##.##|#.#.#|#.#.#|#...#|#...#|#...#",
            "N", "#...#|#...#|##..#|#.#.#|#..##|#...#|#...#",
            "O", ".###.|#...#|#...#|#...#|#...#|#...#|.###.",
            "P", "####.|#...#|#...#|####.|#....|#....|#....",
            "Q", ".###.|#...#|#...#|#...#|#.#.#|#..#.|.##.#",
            "R", "####.|#...#|#...#|####.|#.#..|#..#.|#...#",
            "S", ".####|#....|#....|.###.|....#|....#|####.",
            "T", "#####|..#..|..#..|..#..|..#..|..#..|..#..",
            "U", "#...#|#...#|#...#|#...#|#...#|#...#|.###.",
            "V", "#...#|#...#|#...#|#...#|#...#|.#.#.|..#..",
            "W", "#...#|#...#|#...#|#.#.#|#.#.#|#.#.#|.#.#.",
            "X", "#...#|#...#|.#.#.|..#..|.#.#.|#...#|#...#",
            "Y", "#...#|#...#|.#.#.|..#..|..#..|..#..|..#..",
            "Z", "#####|....#|...#.|..#..|.#...|#....|#####",

            "a", "....|....|.##.|...#|.###|#..#|.###",
            "b", "#...|#...|###.|#..#|#..#|#..#|###.",
            "c", "....|....|.###|#...|#...|#...|.###",
            "d", "...#|...#|.###|#..#|#..#|#..#|.###",
            "e", "....|....|.##.|#..#|####|#...|.###",
            "f", ".##|#..|###|#..|#..|#..|#..",
            "g", "....|....|.###|#..#|#..#|#..#|.###|...#|.##.",
            "h", "#...|#...|###.|#..#|#..#|#..#|#..#",
            "i", "#|.|#|#|#|#|#",
            "j", ".#|..|.#|.#|.#|.#|.#|.#|#.",
            "k", "#...|#...|#..#|#.#.|##..|#.#.|#..#",
            "l", "#.|#.|#.|#.|#.|#.|.#",
            "m", ".....|.....|##.#.|#.#.#|#.#.#|#.#.#|#.#.#",
            "n", "....|....|###.|#..#|#..#|#..#|#..#",
            "o", "....|....|.##.|#..#|#..#|#..#|.##.",
            "p", "....|....|###.|#..#|#..#|#..#|###.|#...|#...",
            "q", "....|....|.###|#..#|#..#|#..#|.###|...#|...#",
            "r", "....|....|#.##|##..|#...|#...|#...",
            "s", "....|....|.###|#...|.##.|...#|###.",
            "t", "...|.#.|###|.#.|.#.|.#.|..#",
            "u", "....|....|#..#|#..#|#..#|#..#|.###",
            "v", ".....|.....|#...#|#...#|.#.#.|.#.#.|..#..",
            "w", ".....|.....|#...#|#...#|#.#.#|#.#.#|.#.#.",
            "x", ".....|.....|#...#|.#.#.|..#..|.#.#.|#...#",
            "y", "....|....|#..#|#..#|#..#|#..#|.###|...#|.##.",
            "z", "....|....|####|...#|.##.|#...|####",

            "0", ".###.|#...#|#..##|#.#.#|##..#|#...#|.###.",
            "1", "..#..|.##..|#.#..|..#..|..#..|..#..|#####",
            "2", ".###.|#...#|....#|...#.|..#..|.#...|#####",
            "3", "#####|...#.|..#..|...#.|....#|#...#|.###.",
            "4", "...#.|..##.|.#.#.|#..#.|#####|...#.|...#.",
            "5", "#####|#....|####.|....#|....#|#...#|.###.",
            "6", "..##.|.#...|#....|####.|#...#|#...#|.###.",
            "7", "#####|....#|...#.|..#..|.#...|.#...|.#...",
            "8", ".###.|#...#|#...#|.###.|#...#|#...#|.###.",
            "9", ".###.|#...#|#...#|.####|....#|...#.|.##..",

            ".", ".|.|.|.|.|.|#",
            ",", "..|..|..|..|..|.#|.#|#.",
            ":", ".|.|#|.|.|#|.",
            ";", "..|..|.#|..|..|.#|.#|#.",
            "!", "#|#|#|#|#|.|#",
            "?", ".###.|#...#|....#|...#.|..#..|.....|..#..",
            "'", "#|#",
            "\"", "#.#|#.#",
            "-", "...|...|...|###",
            "+", ".....|..#..|..#..|#####|..#..|..#..",
            "=", "....|....|####|....|####",
            "/", "....#|...#.|...#.|..#..|.#...|.#...|#....",
            "\\", "#....|.#...|.#...|..#..|...#.|...#.|....#",
            "(", ".#|#.|#.|#.|#.|#.|.#",
            ")", "#.|.#|.#|.#|.#|.#|#.",
            "[", "##|#.|#.|#.|#.|#.|##",
            "]", "##|.#|.#|.#|.#|.#|##",
            "{", "..#|.#.|.#.|#..|.#.|.#.|..#",
            "}", "#..|.#.|.#.|..#|.#.|.#.|#..",
            "<", "...#|..#.|.#..|#...|.#..|..#.|...#",
            ">", "#...|.#..|..#.|...#|..#.|.#..|#...",
            "%", "##..#|##.#.|...#.|..#..|.#...|.#.##|#..##",
            "&", ".##..|#..#.|#.#..|.#...|#.#.#|#..#.|.##.#",
            "#", ".#.#.|.#.#.|#####|.#.#.|#####|.#.#.|.#.#.",
            "$", "..#..|.####|#.#..|.###.|..#.#|####.|..#..",
            "@", ".###.|#...#|#.###|#.#.#|#.###|#....|.###.",
            "*", ".....|..#..|#.#.#|.###.|#.#.#|..#..",
            "^", "..#..|.#.#.|#...#",
            "_", ".....|.....|.....|.....|.....|.....|.....|#####",
            "`", "#.|.#",
            "|", "#|#|#|#|#|#|#|#|#",
            "~", ".....|.....|.....|.#...|#.#.#|...#.",

            "·", "..|..|..|##|##",                                  // ·  middle dot
            "—", "......|......|......|######",                     // —  em dash
            "–", "....|....|....|####",                             // –  en dash
            "→", "......|...#..|....#.|######|....#.|...#..",       // →
            "←", "......|..#...|.#....|######|.#....|..#...",       // ←
            "■", ".....|#####|#####|#####|#####|#####",             // ■
            "□", ".....|#####|#...#|#...#|#...#|#####",             // □
            "▪", "...|...|###|###|###",                             // ▪
            "▲", ".....|.....|.....|..#..|.###.|#####",             // ▲
            "▼", ".....|.....|.....|#####|.###.|..#..",             // ▼
            "▶", "#...|##..|###.|####|###.|##..|#...",              // ▶
            "◀", "...#|..##|.###|####|.###|..##|...#",              // ◀
            "▸", "...|#..|##.|###|##.|#..",                         // ▸
            "…", ".....|.....|.....|.....|.....|.....|#.#.#",       // …
            "━", "......|......|......|######|######",              // ━
            "•", "...|...|...|.#.|###|.#.",                         // •
            "✓", ".....|....#|....#|...#.|#.#..|.#...",             // ✓
            "×", ".....|#...#|.#.#.|..#..|.#.#.|#...#",             // ×
            "♦", ".....|..#..|.###.|#####|.###.|..#..",             // ♦
            "█", "#####|#####|#####|#####|#####|#####|#####",       // █
            "©", ".#####.|#.....#|#..##.#|#.#...#|#..##.#|#.....#|.#####.", // ©
        };

        static PixelFont()
        {
            for (int i = 0; i + 1 < Table.Length; i += 2)
            {
                char c = Table[i][0];
                var g = Parse(Table[i + 1]);
                _regular[c] = g;
                _bold[c]    = Embolden(g);
            }
            _regular[' '] = new Glyph { width = SpaceWidth };
            _bold[' ']    = new Glyph { width = SpaceWidth + 1 };
            _fallbackRegular = _regular['?'];
            _fallbackBold    = _bold['?'];
        }

        static Glyph Parse(string spec)
        {
            var rows = spec.Split('|');
            var g = new Glyph();
            for (int r = 0; r < rows.Length && r < Rows; r++)
            {
                g.width = Math.Max(g.width, rows[r].Length);
                uint bits = 0;
                for (int c = 0; c < rows[r].Length; c++)
                    if (rows[r][c] == '#') bits |= 1u << c;
                g.rows[r] = bits;
            }
            return g;
        }

        /// <summary>Classic emboldening: every row OR'd with itself one pixel to the right.</summary>
        static Glyph Embolden(Glyph g)
        {
            var b = new Glyph { width = g.width + 1 };
            for (int r = 0; r < Rows; r++) b.rows[r] = g.rows[r] | (g.rows[r] << 1);
            return b;
        }

        static Glyph Get(char c, bool bold)
        {
            var map = bold ? _bold : _regular;
            if (map.TryGetValue(c, out var g)) return g;
            // Typographic look-alikes before giving up.
            switch (c)
            {
                case '‘': case '’': return Get('\'', bold);
                case '“': case '”': return Get('"', bold);
                case '−': return Get('-', bold);
                case '\t':     return Get(' ', bold);
            }
            return bold ? _fallbackBold : _fallbackRegular;
        }

        public static bool Has(char c) => _regular.ContainsKey(c);

        /// <summary>Horizontal advance of one character, in font pixels.</summary>
        public static int Advance(char c, bool bold, int extraTracking = 0)
            => Get(c, bold).width + Tracking + extraTracking;

        // ── Rich text ─────────────────────────────────────────────────────
        // The HUD's strings use IMGUI rich text: <color=#RRGGBB>, <b>, <i>.
        // Italic has no pixel form here; it renders as a dimmer, secondary tone.

        public struct Span
        {
            public string text;
            public uint   color;     // 0xRRGGBBAA
            public bool   bold;
        }

        public const float ItalicDim = 0.72f;

        /// <summary>Split IMGUI-style rich text into styled spans.</summary>
        public static List<Span> ParseRich(string s, uint baseColor, bool baseBold, bool upper, List<Span> into = null)
        {
            var spans = into ?? new List<Span>();
            spans.Clear();
            if (string.IsNullOrEmpty(s)) return spans;

            var colours = new List<uint>(4) { baseColor };
            int bold = baseBold ? 1 : 0, italic = 0;
            var sb = new StringBuilder();

            int i = 0;
            while (i < s.Length)
            {
                char ch = s[i];
                if (ch == '<')
                {
                    int close = s.IndexOf('>', i + 1);
                    if (close > i)
                    {
                        string tag = s.Substring(i + 1, close - i - 1).Trim();
                        string lower = tag.ToLowerInvariant();
                        bool known = lower == "b" || lower == "/b" || lower == "i" || lower == "/i" || lower == "/color"
                                  || lower.StartsWith("color=") || lower.StartsWith("size=") || lower == "/size";
                        if (known)
                        {
                            FlushSpan(spans, sb, colours, bold, italic);
                            if (lower == "b")            bold++;
                            else if (lower == "/b")      bold = Math.Max(0, bold - 1);
                            else if (lower == "i")       italic++;
                            else if (lower == "/i")      italic = Math.Max(0, italic - 1);
                            else if (lower == "/color")  { if (colours.Count > 1) colours.RemoveAt(colours.Count - 1); }
                            else if (lower.StartsWith("color=")) colours.Add(ParseColour(tag.Substring(6), colours[colours.Count - 1]));
                            i = close + 1;
                            continue;
                        }
                    }
                }
                sb.Append(upper ? char.ToUpperInvariant(ch) : ch);
                i++;
            }
            FlushSpan(spans, sb, colours, bold, italic);
            return spans;
        }

        static void FlushSpan(List<Span> spans, StringBuilder sb, List<uint> colours, int bold, int italic)
        {
            if (sb.Length == 0) return;
            uint c = colours[colours.Count - 1];
            if (italic > 0) c = Dim(c, ItalicDim);
            spans.Add(new Span { text = sb.ToString(), color = c, bold = bold > 0 });
            sb.Length = 0;
        }

        static uint ParseColour(string v, uint fallback)
        {
            v = v.Trim().Trim('"', '\'');
            if (v.StartsWith("#")) v = v.Substring(1);
            switch (v.ToLowerInvariant())
            {
                case "white":  return 0xFFFFFFFF;
                case "black":  return 0x000000FF;
                case "red":    return 0xFF4040FF;
                case "green":  return 0x40FF60FF;
                case "yellow": return 0xFFE040FF;
                case "grey": case "gray": return 0x9090A0FF;
            }
            if (v.Length == 6 && uint.TryParse(v, System.Globalization.NumberStyles.HexNumber, null, out uint rgb)) return (rgb << 8) | 0xFF;
            if (v.Length == 8 && uint.TryParse(v, System.Globalization.NumberStyles.HexNumber, null, out uint rgba)) return rgba;
            return fallback;
        }

        public static uint Dim(uint rgba, float f)
        {
            uint r = (uint)Math.Min(255, (int)(((rgba >> 24) & 0xFF) * f));
            uint g = (uint)Math.Min(255, (int)(((rgba >> 16) & 0xFF) * f));
            uint b = (uint)Math.Min(255, (int)(((rgba >> 8) & 0xFF) * f));
            return (r << 24) | (g << 16) | (b << 8) | (rgba & 0xFF);
        }

        /// <summary>Strip tags, keep the visible characters.</summary>
        public static string StripTags(string s)
        {
            var spans = ParseRich(s, 0xFFFFFFFF, false, false);
            var sb = new StringBuilder();
            foreach (var sp in spans) sb.Append(sp.text);
            return sb.ToString();
        }

        // ── Layout ────────────────────────────────────────────────────────

        public struct Placed
        {
            public char c;
            public bool bold;
            public int  x, y;        // top-left of the glyph cell, font pixels
            public uint color;
        }

        public enum Align { Left, Center, Right }

        /// <summary>A laid-out block of text, in font pixels.</summary>
        public sealed class Layout
        {
            public readonly List<Placed> glyphs = new List<Placed>();
            public readonly List<int>    lineWidths = new List<int>();
            public int width;
            public int height;
            public int Lines => lineWidths.Count;
        }

        struct Token
        {
            public string text;
            public uint   color;
            public bool   bold;
            public bool   space;
            public bool   newline;
            public int    width;
        }

        [ThreadStatic] static List<Span>  _spanScratch;
        [ThreadStatic] static List<Token> _tokScratch;

        /// <summary>
        /// Lay out rich text. <paramref name="maxWidth"/> wraps at that many font pixels (0 = never).
        /// Width is the widest line's ink; height is lines × Rows plus the gaps between them.
        /// </summary>
        public static Layout LayoutText(string rich, uint color, bool bold, bool upper, int extraTracking,
                                        int maxWidth, Align align, Layout into = null)
        {
            var L = into ?? new Layout();
            L.glyphs.Clear(); L.lineWidths.Clear(); L.width = 0; L.height = 0;

            var spans = ParseRich(rich ?? "", color, bold, upper, _spanScratch ?? (_spanScratch = new List<Span>()));
            var toks  = _tokScratch ?? (_tokScratch = new List<Token>());
            toks.Clear();

            // Tokenise into words, single spaces and newlines, keeping each span's style.
            foreach (var sp in spans)
            {
                int start = 0;
                for (int i = 0; i <= sp.text.Length; i++)
                {
                    bool end = i == sp.text.Length;
                    char ch = end ? '\0' : sp.text[i];
                    if (end || ch == ' ' || ch == '\n')
                    {
                        if (i > start) toks.Add(Word(sp.text.Substring(start, i - start), sp, extraTracking));
                        if (!end)
                        {
                            if (ch == ' ') toks.Add(new Token { space = true, bold = sp.bold, color = sp.color, width = Advance(' ', sp.bold, extraTracking) });
                            else           toks.Add(new Token { newline = true });
                        }
                        start = i + 1;
                    }
                }
            }

            // Greedy wrap into lines of tokens.
            var lines = new List<List<Token>>();
            var cur = new List<Token>();
            int x = 0;
            for (int t = 0; t < toks.Count; t++)
            {
                var tk = toks[t];
                if (tk.newline) { lines.Add(cur); cur = new List<Token>(); x = 0; continue; }
                if (tk.space)
                {
                    if (x == 0 && lines.Count > 0) continue;   // no leading space on a wrapped line
                    cur.Add(tk); x += tk.width; continue;
                }
                if (maxWidth > 0 && x > 0 && x + tk.width - Tracking - extraTracking > maxWidth)
                {
                    TrimTrailingSpaces(cur);
                    lines.Add(cur); cur = new List<Token>(); x = 0;
                }
                if (maxWidth > 0 && tk.width - Tracking > maxWidth)
                {
                    // A word longer than the line: break it by character.
                    var piece = new StringBuilder();
                    int pw = 0;
                    foreach (char ch in tk.text)
                    {
                        int a = Advance(ch, tk.bold, extraTracking);
                        if (pw + a - Tracking > maxWidth - x && (pw > 0 || x > 0))
                        {
                            if (piece.Length > 0) cur.Add(new Token { text = piece.ToString(), color = tk.color, bold = tk.bold, width = pw });
                            lines.Add(cur); cur = new List<Token>(); x = 0;
                            piece.Length = 0; pw = 0;
                        }
                        piece.Append(ch); pw += a;
                    }
                    if (piece.Length > 0) { cur.Add(new Token { text = piece.ToString(), color = tk.color, bold = tk.bold, width = pw }); x += pw; }
                    continue;
                }
                cur.Add(tk); x += tk.width;
            }
            TrimTrailingSpaces(cur);
            lines.Add(cur);

            // Measure and place.
            int maxW = 0;
            var widths = new int[lines.Count];
            for (int l = 0; l < lines.Count; l++)
            {
                int w = 0;
                foreach (var tk in lines[l]) w += tk.width;
                if (w > 0) w -= Tracking + extraTracking;       // no tracking after the last glyph
                widths[l] = Math.Max(0, w);
                maxW = Math.Max(maxW, widths[l]);
            }
            int boxW = maxWidth > 0 && align != Align.Left ? Math.Max(maxW, maxWidth) : maxW;

            for (int l = 0; l < lines.Count; l++)
            {
                int y  = l * LineHeight;
                int px = align == Align.Center ? (boxW - widths[l]) / 2 : align == Align.Right ? boxW - widths[l] : 0;
                foreach (var tk in lines[l])
                {
                    if (tk.space) { px += tk.width; continue; }
                    foreach (char ch in tk.text)
                    {
                        L.glyphs.Add(new Placed { c = ch, bold = tk.bold, x = px, y = y, color = tk.color });
                        px += Advance(ch, tk.bold, extraTracking);
                    }
                }
                L.lineWidths.Add(widths[l]);
            }
            L.width  = boxW;
            L.height = lines.Count * LineHeight - LineGap;
            return L;
        }

        static Token Word(string text, Span sp, int extraTracking)
        {
            int w = 0;
            foreach (char ch in text) w += Advance(ch, sp.bold, extraTracking);
            return new Token { text = text, color = sp.color, bold = sp.bold, width = w };
        }

        static void TrimTrailingSpaces(List<Token> line)
        {
            while (line.Count > 0 && line[line.Count - 1].space) line.RemoveAt(line.Count - 1);
        }

        /// <summary>Width of one line of text in font pixels (no wrapping, tags ignored).</summary>
        public static int MeasureLine(string rich, bool bold = false, bool upper = false, int extraTracking = 0)
        {
            var L = LayoutText(rich, 0xFFFFFFFF, bold, upper, extraTracking, 0, Align.Left);
            int w = 0;
            foreach (var lw in L.lineWidths) w = Math.Max(w, lw);
            return w;
        }

        // ── Rasteriser ────────────────────────────────────────────────────

        /// <summary>How the ink is dressed: drop shadow, outline, vertical shading.</summary>
        public struct Effects
        {
            public bool  shadow;
            public uint  shadowColor;
            public int   shadowDx, shadowDy;
            public bool  outline;
            public uint  outlineColor;
            /// <summary>Brightness at the top and the baseline of each glyph (1 = flat).</summary>
            public float shadeTop, shadeBottom;
            /// <summary>Edge contrast when the scale is fractional (1 = linear coverage).</summary>
            public float sharpen;
            /// <summary>Colour the ink top-to-bottom from gradTop to gradBottom instead of the span colour.</summary>
            public bool  gradient;
            public uint  gradTop, gradBottom;

            public static Effects Plain => new Effects { shadeTop = 1f, shadeBottom = 1f, sharpen = 1.35f };
        }

        /// <summary>Pixels the effects add around the ink box, in font pixels.</summary>
        public static void Padding(Effects fx, out int left, out int top, out int right, out int bottom)
        {
            int o = fx.outline ? 1 : 0;
            left = o; top = o;
            right  = o + (fx.shadow ? Math.Max(0, fx.shadowDx) : 0);
            bottom = o + (fx.shadow ? Math.Max(0, fx.shadowDy) : 0);
            if (fx.shadow) { left = Math.Max(left, -fx.shadowDx); top = Math.Max(top, -fx.shadowDy); }
        }

        /// <summary>
        /// Render a layout at <paramref name="scale"/> output pixels per font pixel.
        /// Returns straight-alpha RGBA bytes, rows top to bottom (or bottom to top for Unity).
        /// Fractional scales use exact area coverage, so a 5×7 glyph stays legible and
        /// even at 1.25× instead of growing lopsided strokes.
        /// </summary>
        public static byte[] Rasterize(Layout L, float scale, Effects fx, bool bottomUp, out int outW, out int outH)
        {
            Padding(fx, out int pl, out int pt, out int pr, out int pb);
            int fw = Math.Max(1, L.width + pl + pr);
            int fh = Math.Max(1, L.height + pt + pb);

            // 1. Compose at font resolution, premultiplied RGBA floats.
            var src = new float[fw * fh * 4];
            var ink = new bool[fw * fh];
            foreach (var p in L.glyphs)
            {
                var g = Get(p.c, p.bold);
                for (int r = 0; r < Rows; r++)
                {
                    uint bits = g.rows[r];
                    if (bits == 0) continue;
                    int y = p.y + r + pt;
                    if (y < 0 || y >= fh) continue;
                    for (int c = 0; c < g.width; c++)
                        if ((bits & (1u << c)) != 0)
                        {
                            int x = p.x + c + pl;
                            if (x >= 0 && x < fw) ink[y * fw + x] = true;
                        }
                }
            }

            if (fx.shadow)
                for (int y = 0; y < fh; y++)
                    for (int x = 0; x < fw; x++)
                    {
                        int sx = x - fx.shadowDx, sy = y - fx.shadowDy;
                        if (sx >= 0 && sy >= 0 && sx < fw && sy < fh && ink[sy * fw + sx]) Over(src, (y * fw + x) * 4, fx.shadowColor, 1f);
                    }

            if (fx.outline)
                for (int y = 0; y < fh; y++)
                    for (int x = 0; x < fw; x++)
                    {
                        if (ink[y * fw + x]) continue;
                        bool near = false;
                        for (int dy = -1; dy <= 1 && !near; dy++)
                            for (int dx = -1; dx <= 1 && !near; dx++)
                            {
                                int nx = x + dx, ny = y + dy;
                                if (nx >= 0 && ny >= 0 && nx < fw && ny < fh && ink[ny * fw + nx]) near = true;
                            }
                        if (near) Over(src, (y * fw + x) * 4, fx.outlineColor, 1f);
                    }

            // Glyph ink, coloured per span, shaded per row for that 16-bit gradient.
            foreach (var p in L.glyphs)
            {
                var g = Get(p.c, p.bold);
                for (int r = 0; r < Rows; r++)
                {
                    uint bits = g.rows[r];
                    if (bits == 0) continue;
                    int y = p.y + r + pt;
                    if (y < 0 || y >= fh) continue;
                    float t = Math.Min(1f, r / (float)(CapHeight - 1));
                    float shade = fx.shadeTop + (fx.shadeBottom - fx.shadeTop) * t;
                    uint col = fx.gradient ? LerpColor(fx.gradTop, fx.gradBottom, t) : p.color;
                    for (int c = 0; c < g.width; c++)
                        if ((bits & (1u << c)) != 0)
                        {
                            int x = p.x + c + pl;
                            if (x >= 0 && x < fw) Over(src, (y * fw + x) * 4, col, shade);
                        }
                }
            }

            // 2. Resample to output pixels.
            outW = Math.Max(1, (int)Math.Ceiling(fw * scale - 0.001));
            outH = Math.Max(1, (int)Math.Ceiling(fh * scale - 0.001));
            var dst = new byte[outW * outH * 4];

            bool integer = Math.Abs(scale - Math.Round(scale)) < 0.001 && scale >= 1f;
            if (integer)
            {
                int k = (int)Math.Round(scale);
                for (int oy = 0; oy < outH; oy++)
                {
                    int sy = Math.Min(fh - 1, oy / k);
                    int row = bottomUp ? (outH - 1 - oy) : oy;
                    for (int ox = 0; ox < outW; ox++)
                    {
                        int sx = Math.Min(fw - 1, ox / k);
                        Store(dst, (row * outW + ox) * 4, src, (sy * fw + sx) * 4, 1f, 1f);
                    }
                }
                return dst;
            }

            BuildWeights(fw, outW, scale, out int[] x0, out float[] xw0, out float[] xw1);
            BuildWeights(fh, outH, scale, out int[] y0, out float[] yw0, out float[] yw1);
            var acc = new float[4];
            for (int oy = 0; oy < outH; oy++)
            {
                int row = bottomUp ? (outH - 1 - oy) : oy;
                for (int ox = 0; ox < outW; ox++)
                {
                    acc[0] = acc[1] = acc[2] = acc[3] = 0f;
                    float total = 0f;
                    for (int j = 0; j < 2; j++)
                    {
                        int sy = y0[oy] + j;
                        float wy = j == 0 ? yw0[oy] : yw1[oy];
                        if (wy <= 0f || sy >= fh) continue;
                        for (int i = 0; i < 2; i++)
                        {
                            int sx = x0[ox] + i;
                            float wx = i == 0 ? xw0[ox] : xw1[ox];
                            if (wx <= 0f || sx >= fw) continue;
                            float w = wx * wy;
                            int si = (sy * fw + sx) * 4;
                            acc[0] += src[si] * w; acc[1] += src[si + 1] * w; acc[2] += src[si + 2] * w; acc[3] += src[si + 3] * w;
                            total += w;
                        }
                    }
                    if (total > 0f) { acc[0] /= total; acc[1] /= total; acc[2] /= total; acc[3] /= total; }
                    Store(dst, (row * outW + ox) * 4, acc, 0, 1f, fx.sharpen);
                }
            }
            return dst;
        }

        /// <summary>Per output pixel: the (at most two) source pixels its footprint overlaps, and their weights.</summary>
        static void BuildWeights(int srcLen, int outLen, float scale, out int[] first, out float[] w0, out float[] w1)
        {
            first = new int[outLen]; w0 = new float[outLen]; w1 = new float[outLen];
            float inv = 1f / scale;
            for (int o = 0; o < outLen; o++)
            {
                float a = o * inv, b = (o + 1) * inv;
                int s = (int)Math.Floor(a);
                first[o] = s;
                float edge = s + 1;
                if (b <= edge) { w0[o] = b - a; w1[o] = 0f; }
                else           { w0[o] = edge - a; w1[o] = Math.Min(b, edge + 1) - edge; }
                if (s >= srcLen) { w0[o] = 0f; w1[o] = 0f; }
            }
        }

        /// <summary>Premultiplied "over" of a straight-alpha colour onto the buffer.</summary>
        static void Over(float[] buf, int i, uint rgba, float shade)
        {
            float a = (rgba & 0xFF) / 255f;
            if (a <= 0f) return;
            float r = Math.Min(1f, ((rgba >> 24) & 0xFF) / 255f * shade);
            float g = Math.Min(1f, ((rgba >> 16) & 0xFF) / 255f * shade);
            float b = Math.Min(1f, ((rgba >> 8)  & 0xFF) / 255f * shade);
            float k = 1f - a;
            buf[i]     = r * a + buf[i]     * k;
            buf[i + 1] = g * a + buf[i + 1] * k;
            buf[i + 2] = b * a + buf[i + 2] * k;
            buf[i + 3] = a     + buf[i + 3] * k;
        }

        static void Store(byte[] dst, int di, float[] src, int si, float alphaScale, float sharpen)
        {
            float a = src[si + 3] * alphaScale;
            if (a <= 0.0001f) { dst[di] = dst[di + 1] = dst[di + 2] = dst[di + 3] = 0; return; }
            float r = src[si] / src[si + 3], g = src[si + 1] / src[si + 3], b = src[si + 2] / src[si + 3];
            if (sharpen > 1f) a = Clamp01((a - 0.5f) * sharpen + 0.5f);
            dst[di]     = (byte)(Clamp01(r) * 255f + 0.5f);
            dst[di + 1] = (byte)(Clamp01(g) * 255f + 0.5f);
            dst[di + 2] = (byte)(Clamp01(b) * 255f + 0.5f);
            dst[di + 3] = (byte)(Clamp01(a) * 255f + 0.5f);
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        static uint LerpColor(uint a, uint b, float t)
        {
            uint r = 0;
            for (int sh = 24; sh >= 0; sh -= 8)
            {
                float ca = (a >> sh) & 0xFF, cb = (b >> sh) & 0xFF;
                r |= (uint)Math.Min(255, Math.Max(0, (int)(ca + (cb - ca) * t + 0.5f))) << sh;
            }
            return r;
        }
    }
}
