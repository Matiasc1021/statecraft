using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── AI ──────────────────────────────────────────────────────────────
    /// Drives the rival civilisations (Nations) and the small fry (Bots). They
    /// play by the player's rules through the same orders — no free gold beyond
    /// the difficulty multiplier printed on the menu.
    ///
    /// The ORDER of the checks in <see cref="Think"/> is the strategy:
    ///   1. take free land   2. grow the economy   3. arm (silo, SAM)
    ///   4. punish whoever hurt us / cut down the leader   5. eat a weak neighbour
    /// Bots only do 1 and, rarely, 5.
    /// </summary>
    public static class AISystem
    {
        /// <summary>Tests set this so the human seat is played by the nation AI.</summary>
        public static bool Autopilot;

        static readonly Dictionary<int, int> _neighbours = new Dictionary<int, int>();

        public static void Tick(World w)
        {
            if (w.phase != Phase.Playing) return;
            for (int i = 1; i < w.players.Count; i++)
            {
                var p = w.players[i];
                if (!p.alive || (p.IsHuman && !Autopilot)) continue;
                if (w.tick < p.nextAiTick) continue;
                float seconds = p.IsBot ? 3.5f : w.difficulty.aiDecisionSeconds;
                p.nextAiTick = w.tick + World.Ticks(seconds * w.rng.Range(0.8f, 1.25f));
                Think(w, p);
            }
        }

        static void Think(World w, Player p)
        {
            bool nation = !p.IsBot;
            float aggression = w.difficulty.aiAggression;

            // Grudges fade.
            for (int i = 1; i < p.relation.Length; i++) p.relation[i] *= 0.985f;

            bool underAttack = w.tick - p.lastAttackedTick < World.Ticks(12f);
            p.troopRatio = underAttack ? 0.80f : (nation ? 0.58f : 0.70f);

            // Who do we touch, and how much?
            _neighbours.Clear();
            foreach (int b in p.border)
            {
                int x = b % w.W, y = b / w.W;
                for (int d = 0; d < 4; d++)
                {
                    int n = (y + World.DY[d]) * w.W + x + World.DX[d];
                    int o = w.owner[n];
                    if (o == p.id || !w.IsLand(n)) continue;
                    int c; _neighbours.TryGetValue(o, out c); _neighbours[o] = c + 1;
                }
            }

            int outgoing = 0;
            for (int i = 0; i < w.attacks.Count; i++) if (w.attacks[i].attacker == p.id) outgoing++;
            double troopCap = Math.Max(1.0, p.maxPop * p.troopRatio);
            float full = (float)(p.troops / troopCap);

            // 1. Free land.
            if (_neighbours.ContainsKey(0) && full > 0.30f && CombatSystem.Find(w, p.id, 0) == null)
            {
                CombatSystem.Launch(w, p.id, 0, p.troops * (underAttack ? 0.15 : 0.40));
                outgoing++;
            }

            if (nation)
            {
                // 2-3. Economy and arms.
                Build(w, p, underAttack);
                // 4. Missiles and the Tesseract.
                Strike(w, p, aggression);
                // Friends.
                if (w.rng.Chance(0.06f)) SeekAlliance(w, p);
                // Islands.
                if (!_neighbours.ContainsKey(0) && full > 0.55f && w.rng.Chance(0.20f)) Colonise(w, p);
            }

            // 5. A weak neighbour.
            if (outgoing < (nation ? 2 : 1) && full > (nation ? 0.60f : 0.75f))
            {
                Player best = null; float bestScore = 0f;
                foreach (var kv in _neighbours)
                {
                    var q = w.P(kv.Key);
                    if (q == null || !q.alive || w.Allied(p.id, q.id)) continue;
                    float score = (float)(p.troops / Math.Max(1.0, q.troops));
                    if (q.IsBot) score *= 1.4f;
                    if (w.IsTraitor(q)) score *= 1.5f;
                    score += -p.relation[q.id] / 60f;
                    if (w.tick - q.lastAttackedTick < World.Ticks(15f) && q.lastAttackedBy != p.id) score += 0.3f;   // pile on
                    if (score > bestScore) { bestScore = score; best = q; }
                }
                float need = nation ? 1.7f - aggression * 0.6f : 2.2f;
                if (best != null && bestScore >= need)
                    CombatSystem.Launch(w, p.id, best.id, p.troops * (nation ? 0.50 : 0.40));
            }

            // No land war available: cross the void against the weakest reachable rival.
            if (nation && outgoing == 0 && full > 0.65f && TransportSystem.Count(w, p.id) == 0 && w.rng.Chance(0.35f)) Invade(w, p, aggression);

            // Strike back at whoever is on our soil, if we did not already.
            if (underAttack && p.lastAttackedBy > 0 && full > 0.35f)
            {
                var foe = w.P(p.lastAttackedBy);
                if (foe != null && foe.alive && !w.Allied(p.id, foe.id) && CombatSystem.Find(w, p.id, foe.id) == null)
                    CombatSystem.Launch(w, p.id, foe.id, p.troops * 0.35);
            }
        }

        // ── Building ──────────────────────────────────────────────────────

        static void Build(World w, Player p, bool underAttack)
        {
            int cities = w.StructureLevels(p.id, StructureKind.City);
            int ports  = w.StructureLevels(p.id, StructureKind.Port);
            int silos  = w.StructureLevels(p.id, StructureKind.MissileSilo);
            int sams   = w.StructureLevels(p.id, StructureKind.SamLauncher);

            // A post on the threatened border comes before anything else.
            if (underAttack && p.lastAttackedBy > 0 && p.gold >= StructureSystem.Cost(w, p, StructureKind.DefensePost)
                && w.StructureLevels(p.id, StructureKind.DefensePost) < 6)
            {
                int t = BorderTileFacing(w, p, p.lastAttackedBy);
                if (t >= 0 && !PostNear(w, p.id, t)) { StructureSystem.Build(w, p.id, StructureKind.DefensePost, t); return; }
            }

            if (ports == 0 && p.gold >= StructureSystem.Cost(w, p, StructureKind.Port))
            {
                int t = CoastTile(w, p);
                if (t >= 0) { StructureSystem.Build(w, p.id, StructureKind.Port, t); return; }
            }
            bool crowded = p.Population > p.maxPop * 0.80;
            if (crowded && cities < 4 && p.gold >= StructureSystem.Cost(w, p, StructureKind.City))
            {
                if (BuildAnywhere(w, p, StructureKind.City)) return;
            }
            if (cities >= 1 && silos == 0 && p.gold >= StructureSystem.Cost(w, p, StructureKind.MissileSilo))
            {
                if (BuildAnywhere(w, p, StructureKind.MissileSilo)) return;
            }
            if (silos >= 1 && sams == 0 && p.gold >= StructureSystem.Cost(w, p, StructureKind.SamLauncher))
            {
                if (BuildAnywhere(w, p, StructureKind.SamLauncher)) return;
            }
            if (crowded && cities < 8 && silos >= 1 && p.gold >= StructureSystem.Cost(w, p, StructureKind.City) * 2)
                BuildAnywhere(w, p, StructureKind.City);
        }

        /// <summary>Upgrade an existing one if possible, otherwise a random interior tile.</summary>
        static bool BuildAnywhere(World w, Player p, StructureKind kind)
        {
            for (int i = 0; i < w.structures.Count; i++)
            {
                var s = w.structures[i];
                if (s.owner == p.id && s.kind == kind && w.rng.Chance(0.5f) && StructureSystem.BuildError(w, p.id, kind, s.tile) == null)
                    return StructureSystem.Build(w, p.id, kind, s.tile) == null;
            }
            for (int tries = 0; tries < 12; tries++)
            {
                int t = MissileSystem.RandomTileOf(w, p.id);
                if (t < 0) return false;
                if (w.isBorder[t] && tries < 8) continue;                 // keep valuables off the front
                if (StructureSystem.BuildError(w, p.id, kind, t) == null) return StructureSystem.Build(w, p.id, kind, t) == null;
            }
            return false;
        }

        static int CoastTile(World w, Player p)
        {
            foreach (int b in p.border) if (w.IsCoast(b) && !w.structureAt.ContainsKey(b)) return b;
            return -1;
        }

        static int BorderTileFacing(World w, Player p, int foeId)
        {
            foreach (int b in p.border)
            {
                if (w.structureAt.ContainsKey(b)) continue;
                int x = b % w.W, y = b / w.W;
                for (int d = 0; d < 4; d++)
                    if (w.owner[(y + World.DY[d]) * w.W + x + World.DX[d]] == foeId) return b;
            }
            return -1;
        }

        static bool PostNear(World w, int id, int tile)
        {
            for (int i = 0; i < w.structures.Count; i++)
            {
                var s = w.structures[i];
                if (s.owner == id && s.kind == StructureKind.DefensePost && w.Dist(s.tile, tile) < Rules.DefensePostRadius) return true;
            }
            return false;
        }

        // ── Missiles ──────────────────────────────────────────────────────

        static void Strike(World w, Player p, float aggression)
        {
            // Who deserves it: the one we hate most, or a runaway leader.
            Player foe = null; float worst = 0f;
            for (int i = 1; i < w.players.Count; i++)
            {
                var q = w.players[i];
                if (q == p || !q.alive || w.Allied(p.id, q.id)) continue;
                float share = q.tiles / (float)Math.Max(1, w.landTiles);
                float score = -p.relation[q.id] + (share > 0.28f ? (share - 0.28f) * 400f : 0f) + (q.IsBot ? -40f : 0f);
                if (score > worst) { worst = score; foe = q; }
            }
            if (foe == null || worst < 30f - aggression * 20f) return;

            if (p.dimensionalCharges > 0)
            {
                int t = PickTarget(w, p, foe, Content.Missile(MissileKind.Dimensional));
                if (t >= 0) { MissileSystem.Launch(w, p.id, MissileKind.Dimensional, t); return; }
            }

            bool any;
            if (MissileSystem.FindSilo(w, p.id, foe.spawnTile >= 0 ? foe.spawnTile : 0, out any) == null) return;

            float foeShare = foe.tiles / (float)Math.Max(1, w.landTiles);
            MissileKind kind = MissileKind.Nuclear; bool chosen = false;
            if (foeShare > 0.30f && p.gold >= MissileSystem.Cost(p, MissileKind.Mirv)) { kind = MissileKind.Mirv; chosen = true; }
            else
            {
                MissileKind[] order = { MissileKind.Thermonuclear, MissileKind.Hydrogen, MissileKind.Nuclear };
                for (int i = 0; i < order.Length && !chosen; i++)
                {
                    // Do not empty the treasury on one shot unless it is the cheap one.
                    double reserve = order[i] == MissileKind.Nuclear ? 0 : MissileSystem.Cost(p, order[i]) * 0.25;
                    if (p.gold >= MissileSystem.Cost(p, order[i]) + reserve && foe.tiles > Content.Missile(order[i]).innerRadius * Content.Missile(order[i]).innerRadius * 2f)
                    { kind = order[i]; chosen = true; }
                }
            }
            if (!chosen) return;
            int target = PickTarget(w, p, foe, Content.Missile(kind));
            if (target >= 0) MissileSystem.Launch(w, p.id, kind, target);
        }

        /// <summary>An enemy structure if there is one, otherwise random enemy land — never close enough to burn ourselves.</summary>
        static int PickTarget(World w, Player p, Player foe, MissileDef def)
        {
            float safe = def.outerRadius + 2f;
            for (int tries = 0; tries < 10; tries++)
            {
                int t = -1;
                if (tries < 4)
                {
                    int seen = 0;
                    for (int i = 0; i < w.structures.Count; i++)
                        if (w.structures[i].owner == foe.id && w.rng.Range(0, ++seen) == 0) t = w.structures[i].tile;
                }
                if (t < 0) t = MissileSystem.RandomTileOf(w, foe.id);
                if (t < 0) return -1;
                bool ours = false;
                int cx = w.X(t), cy = w.Y(t);
                for (int k = 0; k < 12 && !ours; k++)
                {
                    double ang = k * Math.PI / 6.0;
                    int x = cx + (int)(Math.Cos(ang) * safe * 0.8f), y = cy + (int)(Math.Sin(ang) * safe * 0.8f);
                    if (w.InBounds(x, y) && w.owner[w.Idx(x, y)] == p.id) ours = true;
                }
                if (!ours) return t;
            }
            return -1;
        }

        // ── Diplomacy and islands ─────────────────────────────────────────

        static void SeekAlliance(World w, Player p)
        {
            if (DiplomacySystem.AllianceCount(w, p.id) >= 2) return;
            foreach (var kv in _neighbours)
            {
                var q = w.P(kv.Key);
                if (q == null || !q.alive || q.IsBot || w.Allied(p.id, q.id)) continue;
                if (p.relation[q.id] < 0f || q.tiles < p.tiles) continue;          // only court the strong and the friendly
                if (DiplomacySystem.Request(w, p.id, q.id) == null) return;
            }
        }

        static void Invade(World w, Player p, float aggression)
        {
            Player best = null; float bestScore = 0f;
            for (int i = 1; i < w.players.Count; i++)
            {
                var q = w.players[i];
                if (q == p || !q.alive || w.Allied(p.id, q.id) || _neighbours.ContainsKey(q.id)) continue;
                float score = (float)(p.troops / Math.Max(1.0, q.troops)) + -p.relation[q.id] / 60f;
                if (score > bestScore) { bestScore = score; best = q; }
            }
            if (best == null || bestScore < 2.0f - aggression * 0.6f) return;
            int t = MissileSystem.RandomTileOf(w, best.id);
            if (t >= 0) TransportSystem.Launch(w, p.id, t, p.troops * 0.45);
        }

        static void Colonise(World w, Player p)
        {
            for (int tries = 0; tries < 30; tries++)
            {
                int t = w.rng.Range(0, w.terrain.Length);
                if (!w.IsLand(t) || w.owner[t] != 0) continue;
                TransportSystem.Launch(w, p.id, t, p.troops * 0.25);
                return;
            }
        }
    }

    /// <summary>
    /// ── VICTORY ─────────────────────────────────────────────────────────
    /// OpenFront's ending: hold Rules.WinLandShare of all land, or be the last
    /// one standing. The human losing every tile ends the match at once.
    /// </summary>
    public static class VictorySystem
    {
        public static void Tick(World w)
        {
            if (w.phase != Phase.Playing || w.tick % 5 != 0) return;
            Player top = null; int alive = 0;
            for (int i = 1; i < w.players.Count; i++)
            {
                var p = w.players[i];
                if (!p.alive) continue;
                alive++;
                if (top == null || p.tiles > top.tiles) top = p;
            }
            var human = w.Human;
            if (human != null && !human.alive && !AISystem.Autopilot)
            {
                var by = w.P(human.eliminatedBy);
                End(w, top != null ? top.id : -1, "Eliminated by " + (by != null ? by.name : "the void") + ".");
            }
            else if (top != null && top.tiles >= Rules.WinLandShare * w.landTiles)
                End(w, top.id, top.name + " controls " + (int)(Rules.WinLandShare * 100f) + "% of all land.");
            else if (alive <= 1 && top != null)
                End(w, top.id, top.name + " is the last civilisation standing.");
        }

        static void End(World w, int winner, string reason)
        {
            w.phase = Phase.Over;
            w.winnerId = winner;
            w.endReason = reason;
        }
    }

    /// <summary>One full simulation tick, in the order the Unity runner subscribes the systems.</summary>
    public static class Simulation
    {
        public static void Step(World w)
        {
            if (w.phase != Phase.Playing) return;
            w.tick++;
            PopulationSystem.Tick(w);
            DiplomacySystem.Tick(w);
            CombatSystem.Tick(w);
            TransportSystem.Tick(w);
            StructureSystem.Tick(w);
            MissileSystem.Tick(w);
            TesseractSystem.Tick(w);
            AISystem.Tick(w);
            VictorySystem.Tick(w);
        }
    }
}
