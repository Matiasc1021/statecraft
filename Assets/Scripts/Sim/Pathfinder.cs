using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── PATHFINDER ──────────────────────────────────────────────────────
    /// Grid A* (8 directions, no corner cutting) toward a GOAL RECTANGLE with a
    /// reach: "any cell whose centre is within <c>reach</c> of this rectangle". That
    /// one shape covers every order: a point (zero-size rect), standing next to a
    /// tree or a building (its footprint, reach ≈ arm's length) and shooting at
    /// something (its footprint, reach = weapon range).
    ///
    /// If the goal cannot be reached (walled in, across a chasm) the path ends at
    /// the explored cell closest to it, so units go as far as they can, the way
    /// they do in AoE2. The result is string-pulled into a few straight legs.
    /// </summary>
    public static class Pathfinder
    {
        static float[] _g;
        static int[]   _parent;
        static int[]   _stamp;
        static byte[]  _closed;
        static int     _curStamp;
        static readonly MinHeap _open = new MinHeap();
        static readonly List<int> _raw = new List<int>();

        public static int NodesThisTick;
        /// <summary>Search budget per tick. Requests past it wait for the next tick.</summary>
        public const int TickBudget = 40000;
        public static bool OverBudget => NodesThisTick > TickBudget;
        public static long TotalCalls, TotalNodes, Exhausted;
        public static int Context;
        /// <summary>Did the last Find reach its goal (false = partial path toward it)?</summary>
        public static bool LastReached;
        public static readonly long[] ExhaustedBy = new long[8];

        const float Diag = 1.41421356f;

        static void Ensure(int n)
        {
            if (_g != null && _g.Length >= n) return;
            _g = new float[n]; _parent = new int[n]; _stamp = new int[n]; _closed = new byte[n];
        }

        static float RectDist(float x, float z, float x0, float z0, float x1, float z1)
        {
            float dx = Math.Max(Math.Max(x0 - x, 0f), x - x1);
            float dz = Math.Max(Math.Max(z0 - z, 0f), z - z1);
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// Fill <paramref name="waypoints"/> with cell indices to walk through (start excluded).
        /// Returns false only when the start is sealed in. A partial path still returns true.
        /// </summary>
        public static bool Find(World w, float sx, float sz, float x0, float z0, float x1, float z1, float reach,
                                List<int> waypoints, int maxNodes = 16000)
        {
            waypoints.Clear();
            int W = w.W, H = w.H;
            Ensure(W * H);
            _curStamp++;
            if (_curStamp == int.MaxValue) { Array.Clear(_stamp, 0, _stamp.Length); _curStamp = 1; }

            LastReached = true;
            int scx = (int)sx, scz = (int)sz;
            if (!w.Passable(scx, scz))
            {
                if (!w.FindFreeNear(sx, sz, 4, out float fx, out float fz)) return false;
                scx = (int)fx; scz = (int)fz;
            }
            int start = scz * W + scx;

            // Already there?
            if (RectDist(scx + 0.5f, scz + 0.5f, x0, z0, x1, z1) <= reach) return true;

            _open.Clear();
            Visit(start, 0f, -1);
            _open.Push(Heur(scx, scz, x0, z0, x1, z1, reach), start);

            int bestCell = start; float bestH = float.MaxValue; int goal = -1; int expanded = 0;
            while (_open.Count > 0)
            {
                int c = _open.Pop();
                if (_closed[c] == 1 && _stamp[c] == _curStamp) continue;
                _closed[c] = 1;
                int cx = c % W, cz = c / W;
                float d = RectDist(cx + 0.5f, cz + 0.5f, x0, z0, x1, z1);
                if (d <= reach) { goal = c; break; }
                if (d < bestH) { bestH = d; bestCell = c; }
                if (++expanded > maxNodes) break;

                for (int k = 0; k < 8; k++)
                {
                    int dx = DX[k], dz = DZ[k];
                    int nx = cx + dx, nz = cz + dz;
                    if (!w.Passable(nx, nz)) continue;
                    if (dx != 0 && dz != 0 && (!w.Passable(cx + dx, cz) || !w.Passable(cx, cz + dz))) continue;
                    int n = nz * W + nx;
                    float ng = _g[c] + (dx != 0 && dz != 0 ? Diag : 1f);
                    if (_stamp[n] == _curStamp)
                    {
                        if (_closed[n] == 1 || ng >= _g[n]) continue;
                        _g[n] = ng; _parent[n] = c;
                    }
                    else Visit(n, ng, c);
                    _open.Push(ng + Heur(nx, nz, x0, z0, x1, z1, reach) * 1.05f, n);
                }
            }
            NodesThisTick += expanded; TotalCalls++; TotalNodes += expanded; if (goal < 0) { Exhausted++; ExhaustedBy[Context & 7]++; }
            if (goal < 0) { goal = bestCell; LastReached = false; }
            if (goal == start) return true;

            _raw.Clear();
            for (int c = goal; c != -1 && c != start; c = _parent[c]) _raw.Add(c);
            _raw.Reverse();
            Smooth(w, start, _raw, waypoints);
            return true;
        }

        static void Visit(int c, float g, int parent)
        {
            _stamp[c] = _curStamp; _g[c] = g; _parent[c] = parent; _closed[c] = 0;
        }

        static float Heur(int cx, int cz, float x0, float z0, float x1, float z1, float reach)
        {
            float px = cx + 0.5f, pz = cz + 0.5f;
            float dx = Math.Max(Math.Max(x0 - px, 0f), px - x1);
            float dz = Math.Max(Math.Max(z0 - pz, 0f), pz - z1);
            float ax = Math.Abs(dx), az = Math.Abs(dz);
            float oct = Math.Max(ax, az) + (Diag - 1f) * Math.Min(ax, az);
            return Math.Max(0f, oct - reach);
        }

        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] DZ = { 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>String-pull: keep only the cells where a straight walk would hit something.</summary>
        static void Smooth(World w, int start, List<int> raw, List<int> outPath)
        {
            int W = w.W;
            int anchor = start;
            for (int i = 0; i < raw.Count; i++)
            {
                if (i == raw.Count - 1) { outPath.Add(raw[i]); break; }
                if (!LineClear(w, anchor % W + 0.5f, anchor / W + 0.5f, raw[i + 1] % W + 0.5f, raw[i + 1] / W + 0.5f))
                {
                    outPath.Add(raw[i]);
                    anchor = raw[i];
                }
            }
        }

        /// <summary>True when a unit could walk straight from a to b (samples every quarter cell, with a little width).</summary>
        public static bool LineClear(World w, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 0.01f) return true;
            int steps = (int)(len * 4f) + 1;
            float nx = -dz / len * 0.3f, nz = dx / len * 0.3f;   // side offsets for unit width
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float px = ax + dx * t, pz = az + dz * t;
                if (!w.Passable((int)px, (int)pz)) return false;
                if (!w.Passable((int)(px + nx), (int)(pz + nz))) return false;
                if (!w.Passable((int)(px - nx), (int)(pz - nz))) return false;
            }
            return true;
        }
    }
}
