using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── COMBAT ──────────────────────────────────────────────────────────
    /// OpenFront's territory war. You do not move units: you commit a share of
    /// your troops against a NEIGHBOUR (or against unclaimed land) and the attack
    /// eats their border tile by tile until the troops run out.
    ///
    ///   speed   grows with the length of the shared front and with the odds
    ///           (attack troops vs the defender's troops)
    ///   cost    per tile = terrain base + defender density × DefenseFactor,
    ///           multiplied by terrain, defense posts, fallout and civ bonuses
    ///   defender loses its troop density for every tile taken
    ///
    /// Opposing attacks cancel troop for troop before either advances. A player
    /// with no land left is eliminated and the conqueror inherits their gold.
    /// </summary>
    public static class CombatSystem
    {
        static readonly List<Structure> _posts = new List<Structure>();

        // ── Queries ───────────────────────────────────────────────────────

        /// <summary>Does the attacker touch any land tile owned by target (0 = unclaimed)?</summary>
        public static bool HasFront(World w, Player a, int targetId)
        {
            foreach (int b in a.border)
            {
                int x = b % w.W, y = b / w.W;
                for (int d = 0; d < 4; d++)
                {
                    int n = (y + World.DY[d]) * w.W + x + World.DX[d];
                    if (w.owner[n] == targetId && w.IsLand(n)) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Can the attacker reach this exact tile over land, through its owner's
        /// territory? If not, the click means "send a transport".
        /// </summary>
        public static bool HasLandRoute(World w, int attackerId, int tile)
        {
            if (!w.IsLand(tile)) return false;
            int target = w.owner[tile];
            if (target == attackerId) return false;
            var seen = new HashSet<int>();
            var queue = new Queue<int>();
            queue.Enqueue(tile); seen.Add(tile);
            int budget = 9000;
            while (queue.Count > 0 && budget-- > 0)
            {
                int c = queue.Dequeue();
                int x = c % w.W, y = c / w.W;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + World.DX[d], ny = y + World.DY[d];
                    if (!w.InBounds(nx, ny)) continue;
                    int n = ny * w.W + nx;
                    if (w.owner[n] == attackerId) return true;
                    if (w.owner[n] != target || !w.IsLand(n) || !seen.Add(n)) continue;
                    queue.Enqueue(n);
                }
            }
            return false;
        }

        public static Attack Find(World w, int attacker, int target)
        {
            for (int i = 0; i < w.attacks.Count; i++)
                if (w.attacks[i].attacker == attacker && w.attacks[i].target == target && !w.attacks[i].retreating) return w.attacks[i];
            return null;
        }

        // ── Orders ────────────────────────────────────────────────────────

        /// <summary>Start or reinforce a land attack. troops ≤ 0 means "use the attack-ratio slider". Null on success.</summary>
        public static string Launch(World w, int attackerId, int targetId, double troops = -1)
        {
            var a = w.P(attackerId);
            if (a == null || !a.alive || w.phase != Phase.Playing) return "Cannot attack now";
            if (targetId == attackerId) return "That is your own land";
            if (targetId > 0)
            {
                var t = w.P(targetId);
                if (t == null || !t.alive) return "They are already gone";
                if (w.Allied(attackerId, targetId)) return "Allied: break the alliance first";
            }
            if (!HasFront(w, a, targetId)) return "No shared border";
            double send = troops > 0 ? Math.Min(troops, a.troops) : a.troops * a.attackRatio;
            if (send < 50) return "Not enough troops";
            a.troops -= send;
            Commit(w, attackerId, targetId, send);
            return null;
        }

        /// <summary>Put troops that have already left their owner's pool onto a front (also used by landings).</summary>
        public static void Commit(World w, int attackerId, int targetId, double send)
        {
            var a = w.P(attackerId);
            var t = w.P(targetId);

            // Opposing attacks meet in the middle first.
            if (t != null)
            {
                for (int i = 0; i < w.attacks.Count && send > 0; i++)
                {
                    var b = w.attacks[i];
                    if (b.attacker != targetId || b.target != attackerId || b.retreating) continue;
                    double m = Math.Min(send, b.troops);
                    send -= m; b.troops -= m;
                }
                t.lastAttackedBy = attackerId;
                if (w.tick - t.lastAttackedTick > World.Ticks(20f))
                    w.Log(SimChannel.Military, a.name + " is attacking you!", targetId, true);
                t.lastAttackedTick = w.tick;
                if (t.relation != null) t.relation[attackerId] -= 30f;
            }
            if (send <= 0) return;

            var existing = Find(w, attackerId, targetId);
            if (existing != null) { existing.troops += send; existing.reseedTick = 0; return; }

            var atk = new Attack { id = w.NextId(), attacker = attackerId, target = targetId, troops = send };
            Seed(w, atk);
            w.attacks.Add(atk);
        }

        public static void Retreat(World w, int attackId)
        {
            for (int i = 0; i < w.attacks.Count; i++)
                if (w.attacks[i].id == attackId) w.attacks[i].retreating = true;
        }

        // ── Front ─────────────────────────────────────────────────────────

        static float Priority(World w, Attack a, int tile)
            => a.conquered * 0.015f + Rules.TerrainSpeedCost[(int)w.terrain[tile]] * (0.6f + w.rng.Next());

        static void Seed(World w, Attack a)
        {
            a.front.Clear();
            a.reseedTick = w.tick + 20;
            var p = w.P(a.attacker);
            foreach (int b in p.border)
            {
                int x = b % w.W, y = b / w.W;
                for (int d = 0; d < 4; d++)
                {
                    int n = (y + World.DY[d]) * w.W + x + World.DX[d];
                    if (w.owner[n] == a.target && w.IsLand(n)) a.front.Push(Priority(w, a, n), n);
                }
            }
        }

        static bool TouchesAttacker(World w, int tile, int attackerId)
        {
            int x = tile % w.W, y = tile / w.W;
            for (int d = 0; d < 4; d++)
                if (w.owner[(y + World.DY[d]) * w.W + x + World.DX[d]] == attackerId) return true;
            return false;
        }

        // ── Tick ──────────────────────────────────────────────────────────

        public static void Tick(World w)
        {
            if (w.phase != Phase.Playing) return;
            // Snapshot: an elimination inside Step removes the victim's own attacks from the list.
            var snapshot = w.attacks.ToArray();
            for (int i = 0; i < snapshot.Length; i++)
            {
                var a = snapshot[i];
                if (!w.attacks.Contains(a)) continue;
                if (Step(w, a)) w.attacks.Remove(a);
            }
        }

        static void ReturnTroops(World w, Attack a, double share)
        {
            var p = w.P(a.attacker);
            if (p != null && p.alive && a.troops > 0) p.troops += a.troops * share;
            a.troops = 0;
        }

        /// <summary>Advance one attack by one tick. True when it is over.</summary>
        static bool Step(World w, Attack a)
        {
            var atk = w.P(a.attacker);
            var def = w.P(a.target);
            if (atk == null || !atk.alive) return true;
            if (a.troops <= 0) return true;
            if (a.retreating)                              { ReturnTroops(w, a, 1f - Rules.RetreatLoss); return true; }
            if (a.target > 0 && (def == null || !def.alive)) { ReturnTroops(w, a, 1f); return true; }
            if (a.target > 0 && w.Allied(a.attacker, a.target)) { ReturnTroops(w, a, 1f); return true; }

            if (a.front.Count == 0 || w.tick >= a.reseedTick) Seed(w, a);
            if (a.front.Count == 0) { ReturnTroops(w, a, 1f); return true; }      // nothing left to take

            // How many tiles this tick.
            float front = (float)Math.Sqrt(a.front.Count);
            float rate;
            double density = 0;
            if (def == null) rate = Rules.ExpandRate * (2f + front);
            else
            {
                density = def.troops / Math.Max(1, def.tiles);
                float odds = (float)(a.troops / Math.Max(1.0, def.troops)) * 2f;
                if (odds < Rules.OddsMin) odds = Rules.OddsMin; else if (odds > Rules.OddsMax) odds = Rules.OddsMax;
                rate = Rules.ConquerRate * (1f + front) * odds;
            }
            a.carry += rate * w.map.attackSpeedMul * World.Dt;

            _posts.Clear();
            if (def != null)
                for (int i = 0; i < w.structures.Count; i++)
                {
                    var s = w.structures[i];
                    if (s.owner == def.id && s.kind == StructureKind.DefensePost && s.Active) _posts.Add(s);
                }
            float defMul = def == null ? 1f : def.DefenseMul * (w.IsTraitor(def) ? Rules.TraitorDefenseMul : 1f);

            int guard = 4000;
            while (a.front.Count > 0 && guard-- > 0)
            {
                float prio;
                int t = a.front.Pop(out prio);
                if (w.owner[t] != a.target || !TouchesAttacker(w, t, a.attacker)) continue;   // stale entry

                int terr = (int)w.terrain[t];
                bool hot  = w.fallout[t] > 0;
                bool post = false;
                for (int i = 0; i < _posts.Count && !post; i++)
                    post = w.Dist(_posts[i].tile, t) <= Rules.DefensePostRadius;

                float cost = Rules.TerrainSpeedCost[terr] * (hot ? Rules.FalloutCostMul : 1f) * (post ? Rules.DefensePostSpeedCost : 1f);
                if (a.carry < cost) { a.front.Push(prio, t); break; }
                a.carry -= cost;

                double loss;
                if (def == null) loss = Rules.UnclaimedLoss[terr] * (hot ? Rules.FalloutCostMul : 1f);
                else
                {
                    loss = (Rules.TerrainLossBase[terr] + density * Rules.DefenseFactor * Rules.TerrainDefenseMul[terr])
                         * defMul * (post ? Rules.DefensePostLossMul : 1f) * (hot ? Rules.FalloutCostMul : 1f);
                    double dl = Math.Min(def.troops, density * Rules.DefenderLossPerTile);
                    def.troops -= dl;
                    def.workers -= def.workers / Math.Max(1, def.tiles);     // the people on that land go with it
                    def.tilesLost++;
                }
                a.troops -= loss * atk.AttackLossMul;

                w.SetOwner(t, a.attacker);
                StructureSystem.OnTileCaptured(w, t, a.attacker);
                a.conquered++; atk.tilesConquered++;

                int x = t % w.W, y = t / w.W;
                for (int d = 0; d < 4; d++)
                {
                    int n = (y + World.DY[d]) * w.W + x + World.DX[d];
                    if (w.owner[n] == a.target && w.IsLand(n)) a.front.Push(Priority(w, a, n), n);
                }
                if (a.troops <= 0) break;
            }
            // A stalled front must not bank unlimited speed.
            if (a.carry > 6f) a.carry = 6f;

            if (def != null && def.alive)
            {
                if (def.tiles > 0 && def.tiles <= Rules.RemnantTiles && a.troops > 0) Annex(w, def, a.attacker);
                if (def.tiles <= 0) { Eliminate(w, def, a.attacker); ReturnTroops(w, a, 1f); return true; }
            }
            return a.troops <= 0;
        }

        /// <summary>A handful of tiles cannot hold out: the attacker takes what is left.</summary>
        static void Annex(World w, Player victim, int attackerId)
        {
            for (int t = 0; t < w.owner.Length && victim.tiles > 0; t++)
                if (w.owner[t] == victim.id)
                {
                    w.SetOwner(t, attackerId);
                    StructureSystem.OnTileCaptured(w, t, attackerId);
                }
        }

        public static void Eliminate(World w, Player victim, int byId)
        {
            if (!victim.alive) return;
            victim.alive = false;
            victim.eliminatedBy = byId;
            var by = w.P(byId);
            if (by != null && by != victim) { by.gold += victim.gold; }
            victim.gold = 0; victim.troops = 0; victim.workers = 0;
            for (int i = w.attacks.Count - 1; i >= 0; i--)    if (w.attacks[i].attacker == victim.id) w.attacks.RemoveAt(i);
            for (int i = w.transports.Count - 1; i >= 0; i--) if (w.transports[i].owner == victim.id) w.transports.RemoveAt(i);
            for (int i = w.requests.Count - 1; i >= 0; i--)   if (w.requests[i].from == victim.id || w.requests[i].to == victim.id) w.requests.RemoveAt(i);
            // Anything it still holds (a nuke can leave scraps) goes back to nobody.
            if (victim.tiles > 0)
                for (int t = 0; t < w.owner.Length && victim.tiles > 0; t++)
                    if (w.owner[t] == victim.id) { w.SetOwner(t, 0); StructureSystem.OnTileDestroyed(w, t); }
            w.Log(SimChannel.Military, (by != null && by != victim ? by.name + " has eliminated " + victim.name : victim.name + " has fallen") + ".", -1, !victim.IsBot);
        }
    }

    /// <summary>
    /// ── TRANSPORTS ──────────────────────────────────────────────────────
    /// OpenFront's boats: troops cross the void from your coast to somebody
    /// else's and open a front where they land. At most three at once.
    /// </summary>
    public static class TransportSystem
    {
        public static int Count(World w, int ownerId)
        {
            int n = 0;
            for (int i = 0; i < w.transports.Count; i++) if (w.transports[i].owner == ownerId) n++;
            return n;
        }

        /// <summary>Send a transport toward the landmass under the clicked tile. Null on success.</summary>
        public static string Launch(World w, int ownerId, int clickedTile, double troops = -1)
        {
            var p = w.P(ownerId);
            if (p == null || !p.alive || w.phase != Phase.Playing) return "Cannot launch now";
            if (!w.IsLand(clickedTile)) return "Transports need land to aim at";
            int target = w.owner[clickedTile];
            if (target == ownerId) return "That is your own land";
            if (w.Allied(ownerId, target)) return "Allied: break the alliance first";
            if (Count(w, ownerId) >= Rules.MaxTransports) return "All " + Rules.MaxTransports + " transports are in flight";

            int dest = NearestCoast(w, clickedTile, target);
            if (dest < 0) return "No landing site there";
            var path = VoidPath(w, dest, ownerId);
            if (path == null) return "No route through the void";

            double send = troops > 0 ? Math.Min(troops, p.troops) : p.troops * p.attackRatio;
            if (send < Rules.TransportMinTroops) return "Not enough troops for a transport";
            p.troops -= send;
            w.transports.Add(new Transport { id = w.NextId(), owner = ownerId, target = target, destTile = dest, troops = send, path = path });
            return null;
        }

        static int NearestCoast(World w, int from, int target)
        {
            var seen = new HashSet<int>();
            var queue = new Queue<int>();
            queue.Enqueue(from); seen.Add(from);
            int budget = 6000;
            while (queue.Count > 0 && budget-- > 0)
            {
                int c = queue.Dequeue();
                if (w.IsCoast(c)) return c;
                int x = c % w.W, y = c / w.W;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + World.DX[d], ny = y + World.DY[d];
                    if (!w.InBounds(nx, ny)) continue;
                    int n = ny * w.W + nx;
                    if (w.owner[n] != target || !w.IsLand(n) || !seen.Add(n)) continue;
                    queue.Enqueue(n);
                }
            }
            return -1;
        }

        /// <summary>Breadth-first through the void from the landing site back to any of the owner's coasts.</summary>
        static List<int> VoidPath(World w, int dest, int ownerId)
        {
            var parent = new int[w.terrain.Length];
            for (int i = 0; i < parent.Length; i++) parent[i] = -2;
            var queue = new Queue<int>();
            int dx0 = dest % w.W, dy0 = dest / w.W;
            for (int d = 0; d < 4; d++)
            {
                int nx = dx0 + World.DX[d], ny = dy0 + World.DY[d];
                if (!w.InBounds(nx, ny)) continue;
                int n = ny * w.W + nx;
                if (w.terrain[n] == Terrain.Void && parent[n] == -2) { parent[n] = -1; queue.Enqueue(n); }
            }
            while (queue.Count > 0)
            {
                int c = queue.Dequeue();
                int x = c % w.W, y = c / w.W;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + World.DX[d], ny = y + World.DY[d];
                    if (!w.InBounds(nx, ny)) continue;
                    int n = ny * w.W + nx;
                    if (w.owner[n] == ownerId)
                    {
                        // c is a void tile off the owner's coast: walk back to the landing site.
                        var path = new List<int>();
                        for (int k = c; k >= 0; k = parent[k]) path.Add(k);
                        return path;
                    }
                    if (w.terrain[n] != Terrain.Void || parent[n] != -2) continue;
                    parent[n] = c; queue.Enqueue(n);
                }
            }
            return null;
        }

        /// <summary>Tile a transport is over right now (for drawing).</summary>
        public static int Position(Transport t)
        {
            int i = (int)t.progress;
            if (i >= t.path.Count) i = t.path.Count - 1;
            return t.path[i < 0 ? 0 : i];
        }

        public static void Tick(World w)
        {
            if (w.phase != Phase.Playing) return;
            for (int i = w.transports.Count - 1; i >= 0; i--)
            {
                var t = w.transports[i];
                var p = w.P(t.owner);
                if (p == null || !p.alive) { w.transports.RemoveAt(i); continue; }
                t.progress += Rules.TransportSpeed * w.map.transportSpeedMul * World.Dt;
                if (t.progress < t.path.Count) continue;

                w.transports.RemoveAt(i);
                int holder = w.owner[t.destTile];
                if (holder == t.owner || w.Allied(holder, t.owner) || !w.IsLand(t.destTile)) { p.troops += t.troops; continue; }   // nothing to fight: they come home
                var victim = w.P(holder);
                if (victim != null) { victim.tilesLost++; }
                w.SetOwner(t.destTile, t.owner);
                StructureSystem.OnTileCaptured(w, t.destTile, t.owner);
                p.tilesConquered++;
                CombatSystem.Commit(w, t.owner, holder, t.troops);
                if (victim != null && victim.alive && victim.tiles <= 0) CombatSystem.Eliminate(w, victim, t.owner);
            }
        }
    }
}
