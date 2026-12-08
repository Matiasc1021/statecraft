using UnityEngine;

namespace Deterrence.UI
{
    /// <summary>
    /// The menu's sky: a dark gradient, a field of twinkling pixel stars and three
    /// suns drifting on slow orbits. All procedural, drawn in virtual GUI units
    /// (call after HudLayout.Begin), so there is still no art asset in the repo.
    /// </summary>
    public sealed class StarBackdrop
    {
        struct Star { public float x, y, phase; public int size; public Color c; }
        Star[] _stars;

        void Init()
        {
            var rng = new System.Random(4242);
            _stars = new Star[190];
            for (int i = 0; i < _stars.Length; i++)
            {
                float warm = (float)rng.NextDouble();
                _stars[i] = new Star {
                    x = (float)rng.NextDouble(), y = (float)rng.NextDouble(), phase = (float)rng.NextDouble() * 6.28f,
                    size = rng.Next(10) == 0 ? 2 : 1,
                    c = Color.Lerp(new Color(0.75f, 0.85f, 1f), new Color(1f, 0.9f, 0.75f), warm),
                };
            }
        }

        /// <param name="dim">0 = full brightness (title), up to 1 = nearly black (behind a window).</param>
        public void Draw(float dim = 0f)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (_stars == null) Init();
            float w = HudLayout.Width, h = HudLayout.Height, t = Time.unscaledTime;
            float a = HudPaint.AP;

            HudPaint.VGradient(new Rect(0f, 0f, w, h), HudPaint.Hex6(0x02030A), HudPaint.Hex6(0x0C0820), 12);

            for (int i = 0; i < _stars.Length; i++)
            {
                var s = _stars[i];
                float tw = 0.55f + 0.45f * Mathf.Sin(t * (0.6f + (i % 7) * 0.25f) + s.phase);
                HudPaint.Fill(HudPaint.Snap(new Rect(s.x * w, s.y * h, s.size * a, s.size * a)), HudPaint.Alpha(s.c, tw));
            }

            // Three suns on a slow, slightly irregular dance.
            var centre = new Vector2(w * 0.5f, h * 0.40f);
            Sun(centre + Orbit(t * 0.11f, w * 0.30f, h * 0.16f, 0f),    h * 0.050f, HudPaint.Hex6(0xFFD27A));
            Sun(centre + Orbit(t * 0.07f, w * 0.38f, h * 0.24f, 2.2f),  h * 0.034f, HudPaint.Hex6(0xFF8A4A));
            Sun(centre + Orbit(t * 0.16f, w * 0.20f, h * 0.30f, 4.1f),  h * 0.024f, HudPaint.Hex6(0xFFF2D0));

            if (dim > 0f) HudPaint.Fill(new Rect(0f, 0f, w, h), new Color(0.01f, 0f, 0.04f, Mathf.Clamp01(dim) * 0.8f));
        }

        static Vector2 Orbit(float ang, float rx, float ry, float phase)
            => new Vector2(Mathf.Cos(ang + phase) * rx, Mathf.Sin(ang * 1.3f + phase) * ry);

        /// <summary>A pixel disc with a soft halo, built from horizontal spans.</summary>
        static void Sun(Vector2 c, float r, Color col)
        {
            float a = HudPaint.AP * 2f;
            Disc(c, r * 2.1f, HudPaint.Alpha(col, 0.07f), a);
            Disc(c, r * 1.5f, HudPaint.Alpha(col, 0.12f), a);
            Disc(c, r, col, a);
            Disc(c + new Vector2(-r * 0.25f, -r * 0.25f), r * 0.45f, HudPaint.Alpha(Color.white, 0.55f), a);
        }

        static void Disc(Vector2 c, float r, Color col, float step)
        {
            for (float y = -r; y <= r; y += step)
            {
                float half = Mathf.Sqrt(Mathf.Max(0f, r * r - y * y));
                HudPaint.Fill(HudPaint.Snap(new Rect(c.x - half, c.y + y, half * 2f, step)), col);
            }
        }

        public void Dispose() { _stars = null; }
    }
}
