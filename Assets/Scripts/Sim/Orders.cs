using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── ORDERS ──────────────────────────────────────────────────────────
    /// The only way anyone changes what units and buildings do. The human's
    /// mouse and keyboard and the AI call exactly these methods, so the AI can
    /// never do something the player cannot.
    ///
    /// Methods that can fail return null on success or the reason as a short
    /// sentence; the *Error variants give the reason without acting, which is
    /// what the command card uses to grey out buttons.
    /// </summary>
    public static class Orders
    {
        static void Reset(Unit u)
        {
            u.path.Clear(); u.pathIndex = 0; u.pathGoalKey = -1; u.stuck = 0;
            u.autoTarget = false; u.targetId = 0; u.acquireTimer = 0f;
        }

        // ── Unit orders ───────────────────────────────────────────────────

        public static void Stop(Unit u) { Reset(u); u.order = OrderKind.Idle; }

        public static void MoveOne(Unit u, float x, float z, bool attack)
        {
            Reset(u);
            u.order = attack ? OrderKind.AttackMove : OrderKind.Move;
            u.tx = x; u.tz = z;
        }

        /// <summary>Group move: units fan out into a loose block facing the direction of travel.</summary>
        public static void Move(World w, IList<Unit> units, float x, float z, bool attack)
        {
            if (units.Count == 0) return;
            if (units.Count == 1) { MoveOne(units[0], x, z, attack); return; }
            float cx = 0f, cz = 0f;
            foreach (var u in units) { cx += u.x; cz += u.z; }
            cx /= units.Count; cz /= units.Count;
            float dx = x - cx, dz = z - cz, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 0.01f) { dx = 0f; dz = 1f; len = 1f; }
            dx /= len; dz /= len;
            float rx = dz, rz = -dx;              // right-hand side of the direction of travel

            // Melee in front, ranged behind, siege at the back — the way AoE2 formations read.
            var sorted = new List<Unit>(units);
            sorted.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            int cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(units.Count * 1.6f)));
            float spacing = 1.25f;
            for (int i = 0; i < sorted.Count; i++)
            {
                int row = i / cols, col = i % cols;
                int inRow = Math.Min(cols, sorted.Count - row * cols);
                float side = (col - (inRow - 1) * 0.5f) * spacing;
                float back = row * spacing;
                float px = x + rx * side - dx * back, pz = z + rz * side - dz * back;
                if (!w.Passable((int)px, (int)pz) && w.FindFreeNear(px, pz, 3, out float fx, out float fz)) { px = fx; pz = fz; }
                MoveOne(sorted[i], px, pz, attack);
            }
        }

        static int Rank(Unit u) => u.def.ranged ? (u.kind == UnitKind.Breaker ? 2 : 1) : 0;

        public static void Attack(World w, IList<Unit> units, Entity t)
        {
            foreach (var u in units)
            {
                if (u.owner == t.owner) continue;
                Reset(u);
                u.order = OrderKind.Attack; u.targetId = t.id; u.autoTarget = false;
            }
        }

        /// <summary>Send a drone to a node or one of its own farms.</summary>
        public static void Gather(World w, Unit u, Entity target)
        {
            if (u.kind != UnitKind.Drone) return;
            Reset(u);
            u.order = OrderKind.Gather; u.targetId = target.id;
            if (target is Node n) { u.lastNodeId = n.id; u.lastNodeKind = n.kind; u.lastNodeX = n.x; u.lastNodeZ = n.z; u.lastWasFarm = false; }
            else if (target is Building b) { u.lastNodeId = b.id; u.lastNodeX = b.x; u.lastNodeZ = b.z; u.lastWasFarm = true; }
        }

        public static void BuildOrRepair(World w, IList<Unit> drones, Building b)
        {
            foreach (var u in drones)
            {
                if (u.kind != UnitKind.Drone || u.owner != b.owner) continue;
                Reset(u);
                u.order = OrderKind.Build; u.targetId = b.id; u.buildKind = b.kind;
            }
        }

        /// <summary>
        /// Right-click: what the clicked thing means for each unit. Drones gather nodes
        /// and own farms, build/repair own buildings and drop cargo at drop-offs;
        /// soldiers attack enemies; everyone else moves.
        /// </summary>
        public static void Smart(World w, IList<Unit> units, float x, float z, Entity clicked)
        {
            var movers = new List<Unit>();
            foreach (var u in units)
            {
                if (clicked != null && clicked.owner >= 0 && w.Enemies(u.owner, clicked.owner))
                { Attack(w, new[] { u }, clicked); continue; }
                if (u.kind == UnitKind.Drone && clicked is Node n) { Gather(w, u, n); continue; }
                if (u.kind == UnitKind.Drone && clicked is Building b && b.owner == u.owner)
                {
                    if (!b.complete || b.hp < b.maxHp - 0.5f) { BuildOrRepair(w, new[] { u }, b); continue; }
                    if (b.kind == BuildingKind.Farm) { Gather(w, u, b); continue; }
                    if (u.carry > 0f && b.def.dropoff[(int)u.carryRes]) { Reset(u); u.order = OrderKind.Return; continue; }
                }
                movers.Add(u);
            }
            if (movers.Count > 0) Move(w, movers, x, z, false);
        }

        // ── Construction ──────────────────────────────────────────────────

        public static string BuildError(World w, Player p, BuildingKind k)
        {
            var d = Content.Building(k);
            if (p.era < d.era) return "Requires the " + Content.EraOf(d.era).displayName + ".";
            if (d.requires != BuildingKind.Nexus && p.buildingCount[(int)d.requires] == 0)
                return "Requires a completed " + Content.Building(d.requires).displayName + ".";
            if (d.maxPerPlayer > 0 && p.buildingCount[(int)k] + p.foundationCount[(int)k] >= d.maxPerPlayer)
                return "Limit of " + d.maxPerPlayer + " reached.";
            if (!p.CanAfford(d.cost)) return "Not enough resources (" + d.cost + ").";
            return null;
        }

        /// <summary>Lay a foundation, pay for it and send the builders. Null on success.</summary>
        public static string Place(World w, int owner, IList<Unit> builders, BuildingKind k, int cx, int cz, out Building placed)
        {
            placed = null;
            var p = w.P(owner);
            var err = BuildError(w, p, k);
            if (err != null) return err;
            if (!w.CanPlace(k, cx, cz)) return "Cannot build there.";
            p.Pay(Content.Building(k).cost);
            placed = w.AddBuilding(owner, k, cx, cz, false);
            BuildOrRepair(w, builders, placed);
            return null;
        }

        // ── Queues ────────────────────────────────────────────────────────

        static string QueueFull(Building b) => b.queue.Count >= Rules.QueueLength ? "Queue is full." : null;

        public static string TrainError(World w, Building b, UnitKind k)
        {
            var p = w.P(b.owner); var d = Content.Unit(k);
            if (!b.complete) return "Still under construction.";
            if (d.trainedAt != b.kind) return "Not trained here.";
            if (p.era < d.era) return "Requires the " + Content.EraOf(d.era).displayName + ".";
            if (!p.CanAfford(d.cost)) return "Not enough resources (" + d.cost + ").";
            return QueueFull(b);
        }

        public static string Train(World w, Building b, UnitKind k)
        {
            var err = TrainError(w, b, k);
            if (err != null) return err;
            var c = Content.Unit(k).cost;
            w.P(b.owner).Pay(c);
            b.queue.Add(new QueueItem { kind = QueueKind.Unit, id = (int)k, paid = c });
            return null;
        }

        public static string ResearchError(World w, Building b, TechKind k)
        {
            var p = w.P(b.owner); var d = Content.Tech(k);
            if (!b.complete) return "Still under construction.";
            if (d.at != b.kind) return "Not researched here.";
            if (p.techs[(int)k]) return "Already researched.";
            if (p.techQueued[(int)k]) return "Already in progress.";
            if ((int)d.requires >= 0 && !p.techs[(int)d.requires]) return "Requires " + Content.Tech(d.requires).displayName + ".";
            if (p.era < d.era) return "Requires the " + Content.EraOf(d.era).displayName + ".";
            if (!p.CanAfford(d.cost)) return "Not enough resources (" + d.cost + ").";
            return QueueFull(b);
        }

        public static string Research(World w, Building b, TechKind k)
        {
            var err = ResearchError(w, b, k);
            if (err != null) return err;
            var p = w.P(b.owner); var c = Content.Tech(k).cost;
            p.Pay(c); p.techQueued[(int)k] = true;
            b.queue.Add(new QueueItem { kind = QueueKind.Tech, id = (int)k, paid = c });
            return null;
        }

        public static string EraError(World w, Building nexus)
        {
            var p = w.P(nexus.owner);
            if (nexus.kind != BuildingKind.Nexus) return "Only a Command Nexus can advance the Era.";
            if (!nexus.complete) return "Still under construction.";
            if (p.era == Era.Deterrence) return "Already in the final Era.";
            if (p.eraResearching) return "Already advancing.";
            var next = Content.EraOf(p.era + 1);
            int have = ProductionSystem.QualifyingBuildings(p);
            if (have < next.buildingsRequired) return "Needs " + next.buildingsRequired + " different buildings (have " + have + "). Habitats, Farms and the Nexus do not count.";
            if (!p.CanAfford(next.cost)) return "Not enough resources (" + next.cost + ").";
            return QueueFull(nexus);
        }

        public static string AdvanceEra(World w, Building nexus)
        {
            var err = EraError(w, nexus);
            if (err != null) return err;
            var p = w.P(nexus.owner); var next = Content.EraOf(p.era + 1);
            p.Pay(next.cost); p.eraResearching = true;
            nexus.queue.Add(new QueueItem { kind = QueueKind.Era, id = (int)next.era, paid = next.cost });
            if (p.IsHuman) w.Post(SimChannel.Era, "Advancing to the " + next.displayName + "…", p.id);
            return null;
        }

        public static string ArmError(World w, Building silo, MissileKind k)
        {
            var p = w.P(silo.owner);
            if (silo.kind != BuildingKind.Silo) return "Only a Missile Silo arms missiles.";
            if (!silo.complete) return "Still under construction.";
            if (silo.loaded >= 0 || silo.queue.Count > 0) return "The silo holds one missile at a time.";
            if (!p.CanAfford(ProductionSystem.MissileCost(p, k))) return "Not enough resources (" + ProductionSystem.MissileCost(p, k) + ").";
            return null;
        }

        public static string Arm(World w, Building silo, MissileKind k)
        {
            var err = ArmError(w, silo, k);
            if (err != null) return err;
            var p = w.P(silo.owner); var c = ProductionSystem.MissileCost(p, k);
            p.Pay(c);
            silo.queue.Add(new QueueItem { kind = QueueKind.Missile, id = (int)k, paid = c });
            return null;
        }

        public static void Cancel(World w, Building b, int index)
        {
            if (index < 0 || index >= b.queue.Count) return;
            var item = b.queue[index];
            var p = w.P(b.owner);
            p.Refund(item.paid);
            if (item.kind == QueueKind.Era) p.eraResearching = false;
            if (item.kind == QueueKind.Tech) p.techQueued[item.id] = false;
            b.queue.RemoveAt(index);
            if (index == 0) b.queueTime = 0f;
        }

        public static void SetRally(World w, Building b, float x, float z, Entity target)
        {
            b.hasRally = true; b.rallyX = x; b.rallyZ = z;
            b.rallyTargetId = target != null && (target is Node || (target is Building fb && fb.kind == BuildingKind.Farm)) ? target.id : 0;
        }

        // ── Destruction ───────────────────────────────────────────────────

        /// <summary>Delete key: destroy your own unit or building (a foundation refunds its cost).</summary>
        public static void Delete(World w, Entity e, int owner)
        {
            if (e == null || e.owner != owner) return;
            if (e is Building b && !b.complete && b.progress < 0.01f) w.P(owner).Refund(b.def.cost);
            UnitSystem.Kill(w, e, owner);
        }

        public static void Resign(World w, int player)
        {
            var p = w.P(player);
            if (p == null || !p.alive) return;
            p.resigned = true;
        }
    }
}
