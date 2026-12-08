using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── MAP GENERATION ──────────────────────────────────────────────────
    /// Builds the terrain grid, the visual height field and every resource node
    /// for one of the three battlefields, then places each civilisation's
    /// Command Nexus, Drones and Scout. AoE2's fairness rule applies: every start
    /// gets the same resources at the same distances (forest, bio blooms, an
    /// energy vein, exotic matter), only the angles differ.
    ///
    /// Impassable terrain is the map's character — the event horizon of the
    /// Black Domain, the plasma wells of the Three-Sun System, Pluto's crevasses —
    /// and a final pass carves corridors so every start can reach every other.
    /// </summary>
    public static class MapGen
    {
        public const int StartClearRadius = 14;

        public static void Generate(World w)
        {
            var rng = w.rng;
            var n1 = new Noise2(rng); var n2 = new Noise2(rng); var n3 = new Noise2(rng);
            int W = w.W, H = w.H;
            var cellH = new float[W * H];

            // ── Start positions ───────────────────────────────────────────
            int count = w.players.Count;
            float a0 = rng.Range(0f, (float)Math.PI * 2f);
            float ring = W * Rules.StartRingShare;
            for (int i = 0; i < count; i++)
            {
                float a = a0 + i * (float)Math.PI * 2f / count + rng.Range(-0.12f, 0.12f);
                w.players[i].startX = (int)(W * 0.5f + (float)Math.Cos(a) * ring) + 0.5f;
                w.players[i].startZ = (int)(H * 0.5f + (float)Math.Sin(a) * ring) + 0.5f;
            }

            // ── Terrain ───────────────────────────────────────────────────
            for (int z = 0; z < H; z++)
            for (int x = 0; x < W; x++)
            {
                int c = z * W + x;
                float u = x / 24f, v = z / 24f;
                float baseH = (n1.Fbm(u, v) - 0.5f) * 3.2f;
                float near = NearestStart(w, x + 0.5f, z + 0.5f);
                bool open = near < StartClearRadius;
                float hh = baseH;
                byte blk = 0, surf = n2.Fbm(x / 9f, z / 9f) > 0.62f ? (byte)1 : (byte)0;

                switch (w.map.id)
                {
                    case "black_domain":
                    {
                        float dc = MathS.Dist(x + 0.5f, z + 0.5f, W * 0.5f, H * 0.5f);
                        float horizon = W * 0.085f;
                        if (dc < horizon) { blk = 1; hh = -7f + dc / horizon * 2f; surf = 3; }
                        else if (dc < horizon + 3f) { hh = MathS.Lerp(-2f, baseH, (dc - horizon) / 3f); surf = 2; }
                        float ridge = n3.Ridge(x / 30f, z / 30f);
                        if (!open && dc > horizon + 6f && ridge > 0.94f) { blk = 1; hh = baseH + 3.5f + (ridge - 0.94f) * 60f; surf = 1; }
                        break;
                    }
                    case "three_suns":
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            float a = (float)Math.PI * 0.5f + k * (float)Math.PI * 2f / 3f + a0 * 0.5f;
                            float wx = W * 0.5f + (float)Math.Cos(a) * W * 0.19f, wz = H * 0.5f + (float)Math.Sin(a) * H * 0.19f;
                            float d = MathS.Dist(x + 0.5f, z + 0.5f, wx, wz);
                            float r = W * 0.06f;
                            if (d < r && NearestStart(w, wx, wz) > StartClearRadius + r) { blk = 1; hh = -5f + d / r * 1.5f; surf = 3; }
                            else if (d < r + 4f) { hh = Math.Min(hh, MathS.Lerp(-1.5f, baseH, (d - r) / 4f)); if (surf != 3) surf = 2; }
                        }
                        float mesa = n3.Fbm(x / 20f, z / 20f);
                        if (!open && blk == 0 && mesa > 0.73f) { blk = 1; hh = baseH + 4f + (mesa - 0.73f) * 30f; surf = 1; }
                        break;
                    }
                    default: // pluto
                    {
                        float crack = n3.Ridge(x / 34f, z / 34f);
                        if (!open && crack > 0.955f) { blk = 1; hh = -4.5f; surf = 3; }
                        else if (crack > 0.93f) { hh = Math.Min(hh, -0.6f); surf = 2; }
                        float lake = n2.Fbm(x / 28f + 50f, z / 28f + 50f);
                        if (blk == 0 && lake < 0.3f) { hh = Math.Min(hh, -0.35f); surf = 3; }
                        break;
                    }
                }
                if (open && blk != 0) { blk = 0; hh = baseH; surf = 0; }
                if (x < 2 || z < 2 || x >= W - 2 || z >= H - 2) blk = 1;
                w.blocked[c] = blk; w.surface[c] = surf; cellH[c] = hh;
            }

            Connect(w, cellH);
            RimSurface(w);
            BuildHeights(w, cellH);

            // ── Starts and their fair share of resources ──────────────────
            foreach (var p in w.players)
            {
                int ncx = (int)p.startX - 2, ncz = (int)p.startZ - 2;
                ClearArea(w, ncx - 1, ncz - 1, 6);
                w.AddBuilding(p.id, BuildingKind.Nexus, ncx, ncz, true);
            }
            float[] angles = new float[4];
            foreach (var p in w.players)
            {
                float toCentre = (float)Math.Atan2(H * 0.5f - p.startZ, W * 0.5f - p.startX);
                float baseA = toCentre + rng.Range(-0.6f, 0.6f);
                for (int k = 0; k < 4; k++) angles[k] = baseA + k * (float)Math.PI * 0.5f + rng.Range(-0.35f, 0.35f);
                // Shuffle which resource gets which quadrant.
                for (int k = 3; k > 0; k--) { int j = rng.Range(0, k + 1); float t = angles[k]; angles[k] = angles[j]; angles[j] = t; }

                Cluster(w, NodeKind.BioBloom,     p.startX, p.startZ, angles[0], 7.5f, 7, 1.6f);
                Forest(w, p.startX, p.startZ, angles[1], 12.5f, 48, n2);
                Cluster(w, NodeKind.EnergyVein,   p.startX, p.startZ, angles[2], 10.5f, 7, 1.5f);
                Cluster(w, NodeKind.ExoticCluster,p.startX, p.startZ, angles[3], 11.5f, 5, 1.4f, w.map.exoticAmountMul);
                Forest(w, p.startX, p.startZ, angles[3] + 0.9f, 17f, 26, n2);
                Cluster(w, NodeKind.EnergyVein,   p.startX, p.startZ, angles[0] + 0.5f, 21f, 6, 1.5f);
                Cluster(w, NodeKind.BioBloom,     p.startX, p.startZ, angles[2] + 0.7f, 16f, 5, 1.6f);
            }

            // ── The wilds ─────────────────────────────────────────────────
            for (int z = 4; z < H - 4; z++)
            for (int x = 4; x < W - 4; x++)
            {
                if (NearestStart(w, x + 0.5f, z + 0.5f) < 22f) continue;
                float f = n2.Fbm(x / 13f + 100f, z / 13f + 100f);
                if (f > 0.66f && rng.Chance(0.62f)) w.AddNode(NodeKind.AlloySpire, x, z);
            }
            int extras = 6 + count * 2;
            for (int i = 0; i < extras; i++)
            {
                for (int tries = 0; tries < 60; tries++)
                {
                    float x = rng.Range(10f, W - 10f), z = rng.Range(10f, H - 10f);
                    if (NearestStart(w, x, z) < 30f) continue;
                    if (!w.Passable((int)x, (int)z)) continue;
                    var kind = i % 3 == 0 ? NodeKind.ExoticCluster : i % 3 == 1 ? NodeKind.EnergyVein : NodeKind.BioBloom;
                    // Three-Sun: the extra energy hugs the plasma wells.
                    if (w.map.id == "three_suns" && kind == NodeKind.EnergyVein && w.surface[(int)z * W + (int)x] != 2) continue;
                    Cluster(w, kind, x, z, 0f, 0f, kind == NodeKind.BioBloom ? 5 : 6, 1.5f, kind == NodeKind.ExoticCluster ? w.map.exoticAmountMul : 1f);
                    break;
                }
            }

            // ── Units ─────────────────────────────────────────────────────
            foreach (var p in w.players)
            {
                for (int i = 0; i < Rules.StartDrones; i++)
                {
                    float a = i * 2.1f;
                    if (w.FindFreeNear(p.startX + (float)Math.Cos(a) * 3.2f, p.startZ + (float)Math.Sin(a) * 3.2f, 4, out float fx, out float fz))
                        w.SpawnUnit(p.id, UnitKind.Drone, fx, fz);
                }
                if (w.FindFreeNear(p.startX + 3.5f, p.startZ - 3.5f, 5, out float sx, out float sz))
                    w.SpawnUnit(p.id, UnitKind.Scout, sx, sz);
                p.unitsTrained = 0;
            }
            ProductionSystem.Recount(w);
        }

        static float NearestStart(World w, float x, float z)
        {
            float best = float.MaxValue;
            foreach (var p in w.players) best = Math.Min(best, MathS.Dist(x, z, p.startX, p.startZ));
            return best;
        }

        static void ClearArea(World w, int x0, int z0, int size)
        {
            for (int z = z0; z < z0 + size; z++)
            for (int x = x0; x < x0 + size; x++)
            {
                if (!w.InBounds(x, z)) continue;
                int c = w.Cell(x, z);
                var e = w.Get(w.occupant[c]);
                if (e is Node) w.Remove(e);
                w.blocked[c] = 0;
            }
        }

        /// <summary>A compact clump of nodes around a point at (angle, distance) from an origin.</summary>
        static void Cluster(World w, NodeKind kind, float ox, float oz, float angle, float dist, int count, float spread, float amountMul = 1f)
        {
            float cx = ox + (float)Math.Cos(angle) * dist, cz = oz + (float)Math.Sin(angle) * dist;
            int placed = 0;
            for (int tries = 0; tries < count * 30 && placed < count; tries++)
            {
                float r = spread * (float)Math.Sqrt(tries / (float)count + 0.3f);
                float a = w.rng.Range(0f, (float)Math.PI * 2f);
                int x = (int)(cx + (float)Math.Cos(a) * r), z = (int)(cz + (float)Math.Sin(a) * r);
                if (!SafeForNode(w, x, z)) continue;
                if (w.AddNode(kind, x, z, amountMul) != null) placed++;
            }
        }

        /// <summary>A noisy forest patch of Alloy Spires.</summary>
        static void Forest(World w, float ox, float oz, float angle, float dist, int count, Noise2 n)
        {
            float cx = ox + (float)Math.Cos(angle) * dist, cz = oz + (float)Math.Sin(angle) * dist;
            int placed = 0;
            for (int r = 0; r < 9 && placed < count; r++)
            for (int dz = -r; dz <= r && placed < count; dz++)
            for (int dx = -r; dx <= r && placed < count; dx++)
            {
                if (Math.Abs(dx) != r && Math.Abs(dz) != r) continue;
                int x = (int)cx + dx, z = (int)cz + dz;
                if (n.Fbm(x / 4f, z / 4f) < 0.38f && r > 2) continue;
                if (!SafeForNode(w, x, z)) continue;
                if (w.AddNode(NodeKind.AlloySpire, x, z) != null) placed++;
            }
        }

        /// <summary>Not on hazards, not on the Nexus or its doorstep.</summary>
        static bool SafeForNode(World w, int x, int z)
        {
            if (x < 3 || z < 3 || x >= w.W - 3 || z >= w.H - 3) return false;
            if (!w.Passable(x, z)) return false;
            foreach (var p in w.players)
                if (Math.Abs(x + 0.5f - p.startX) < 5.5f && Math.Abs(z + 0.5f - p.startZ) < 5.5f) return false;
            return true;
        }

        // ── Connectivity ──────────────────────────────────────────────────

        /// <summary>Flood from the first start; carve a corridor to the centre for any start it misses.</summary>
        static void Connect(World w, float[] cellH)
        {
            for (int pass = 0; pass < w.players.Count; pass++)
            {
                var seen = Flood(w, (int)w.players[0].startX, (int)w.players[0].startZ);
                Player missing = null;
                foreach (var p in w.players) if (!seen[w.CellOf(p.startX, p.startZ)]) { missing = p; break; }
                if (missing == null) return;
                // Carve from the missing start toward the nearest reachable cell.
                int best = -1; float bd = float.MaxValue;
                for (int c = 0; c < seen.Length; c++)
                {
                    if (!seen[c]) continue;
                    float d = MathS.Dist2(c % w.W, c / w.W, missing.startX, missing.startZ);
                    if (d < bd) { bd = d; best = c; }
                }
                if (best < 0) return;
                Carve(w, cellH, missing.startX, missing.startZ, best % w.W + 0.5f, best / w.W + 0.5f);
            }
        }

        static bool[] Flood(World w, int sx, int sz)
        {
            var seen = new bool[w.W * w.H];
            var q = new Queue<int>();
            int s = w.Cell(sx, sz); seen[s] = true; q.Enqueue(s);
            while (q.Count > 0)
            {
                int c = q.Dequeue(); int x = c % w.W, z = c / w.W;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), nz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (!w.InBounds(nx, nz)) continue;
                    int n = w.Cell(nx, nz);
                    if (seen[n] || w.blocked[n] != 0) continue;
                    seen[n] = true; q.Enqueue(n);
                }
            }
            return seen;
        }

        static void Carve(World w, float[] cellH, float ax, float az, float bx, float bz)
        {
            float len = MathS.Dist(ax, az, bx, bz);
            int steps = (int)(len * 2f) + 2;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float x = MathS.Lerp(ax, bx, t), z = MathS.Lerp(az, bz, t);
                for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int cx = (int)x + dx, cz = (int)z + dz;
                    if (cx < 2 || cz < 2 || cx >= w.W - 2 || cz >= w.H - 2) continue;
                    int c = w.Cell(cx, cz);
                    if (w.blocked[c] != 0) { w.blocked[c] = 0; cellH[c] = 0.2f; w.surface[c] = 2; }
                }
            }
        }

        /// <summary>Cells next to impassable terrain get the "rim" surface (scorch, frost, glow) for the painter.</summary>
        static void RimSurface(World w)
        {
            for (int z = 1; z < w.H - 1; z++)
            for (int x = 1; x < w.W - 1; x++)
            {
                int c = w.Cell(x, z);
                if (w.blocked[c] != 0 || w.surface[c] >= 2) continue;
                bool rim = false;
                for (int dz = -1; dz <= 1 && !rim; dz++)
                for (int dx = -1; dx <= 1 && !rim; dx++)
                    if (w.blocked[w.Cell(x + dx, z + dz)] != 0 && x + dx > 1 && z + dz > 1 && x + dx < w.W - 2 && z + dz < w.H - 2) rim = true;
                if (rim) w.surface[c] = 2;
            }
        }

        /// <summary>Vertex heights: average of the four cells around each vertex, then one smoothing pass.</summary>
        static void BuildHeights(World w, float[] cellH)
        {
            int W = w.W, H = w.H, S = W + 1;
            var tmp = new float[S * (H + 1)];
            for (int z = 0; z <= H; z++)
            for (int x = 0; x <= W; x++)
            {
                float sum = 0f; int n = 0;
                for (int dz = -1; dz <= 0; dz++)
                for (int dx = -1; dx <= 0; dx++)
                {
                    int cx = x + dx, cz = z + dz;
                    if (cx < 0 || cz < 0 || cx >= W || cz >= H) continue;
                    sum += cellH[cz * W + cx]; n++;
                }
                tmp[z * S + x] = n > 0 ? sum / n : 0f;
            }
            for (int z = 0; z <= H; z++)
            for (int x = 0; x <= W; x++)
            {
                float sum = 0f; int n = 0;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int vx = x + dx, vz = z + dz;
                    if (vx < 0 || vz < 0 || vx > W || vz > H) continue;
                    sum += tmp[vz * S + vx]; n++;
                }
                w.height[z * S + x] = sum / n;
            }
        }
    }
}
