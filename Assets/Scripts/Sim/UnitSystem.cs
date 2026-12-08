using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── UNITS ───────────────────────────────────────────────────────────
    /// Everything a unit does in a tick: walk its path, gather and carry, build
    /// and repair, find targets and fight. Also the building weapons (Nexus and
    /// Turrets) and construction progress, because both depend on who is
    /// standing where this tick.
    ///
    /// AoE2 conventions throughout: drones carry a load back to the nearest
    /// drop-off that takes it; several drones on one foundation speed it up with
    /// diminishing returns (3n / (n + 2)); idle soldiers answer anything that
    /// attacks them and attack-move picks fights on the way.
    /// </summary>
    public static class UnitSystem
    {
        static readonly List<Unit> _near = new List<Unit>();
        static readonly List<Unit> _snapshot = new List<Unit>();

        public static void Tick(World w)
        {
            w.RebuildBuckets();
            Pathfinder.NodesThisTick = 0;
            foreach (var b in w.buildings) b.builders = 0;

            _snapshot.Clear();
            _snapshot.AddRange(w.units);
            foreach (var u in _snapshot)
                if (!u.dead) Update(w, u);

            Separate(w);
            BuildingWeapons(w);
            Construction(w);
        }

        // ── Per unit ──────────────────────────────────────────────────────

        static void Update(World w, Unit u)
        {
            u.working = false;
            u.moving  = false;
            if (u.cooldown > 0f) u.cooldown -= World.Dt;

            Pathfinder.Context = (int)u.order;
            switch (u.order)
            {
                case OrderKind.Idle:       Idle(w, u);       break;
                case OrderKind.Move:       MoveOrder(w, u);  break;
                case OrderKind.AttackMove: AttackMove(w, u); break;
                case OrderKind.Attack:     AttackOrder(w, u); break;
                case OrderKind.Gather:     Gather(w, u);     break;
                case OrderKind.Return:     Return(w, u);     break;
                case OrderKind.Build:      Build(w, u);      break;
            }
        }

        static void Idle(World w, Unit u)
        {
            if (!u.def.IsMilitary) return;
            u.acquireTimer -= World.Dt;
            if (u.acquireTimer > 0f) return;
            u.acquireTimer = Rules.AcquireInterval;
            var t = Acquire(w, u, u.def.sight, u.kind == UnitKind.Breaker);
            if (t != null)
            {
                u.order = OrderKind.Attack; u.targetId = t.id; u.autoTarget = true;
                u.guardX = u.x; u.guardZ = u.z; u.path.Clear();
            }
        }

        static void MoveOrder(World w, Unit u)
        {
            if (Follow(w, u, -2, u.tx, u.tz, u.tx, u.tz, 0.35f))
            {
                u.order = OrderKind.Idle; u.path.Clear();
                u.acquireTimer = 0.3f;
            }
        }

        static void AttackMove(World w, Unit u)
        {
            var t = w.Get(u.targetId);
            if (t != null && t.owner >= 0 && w.Enemies(u.owner, t.owner))
            {
                Engage(w, u, t, false);
                return;
            }
            u.targetId = 0;
            u.acquireTimer -= World.Dt;
            if (u.acquireTimer <= 0f)
            {
                u.acquireTimer = Rules.AcquireInterval;
                var found = Acquire(w, u, u.def.sight, true);
                if (found != null) { u.targetId = found.id; u.path.Clear(); Engage(w, u, found, false); return; }
            }
            if (Follow(w, u, -3, u.tx, u.tz, u.tx, u.tz, 0.6f)) { u.order = OrderKind.Idle; u.path.Clear(); }
        }

        static void AttackOrder(World w, Unit u)
        {
            var t = w.Get(u.targetId);
            if (t == null || t.owner < 0 || t.owner == u.owner)
            {
                u.order = OrderKind.Idle; u.targetId = 0; u.path.Clear();
                u.acquireTimer = 0f;
                return;
            }
            Engage(w, u, t, u.autoTarget);
        }

        static float Range(World w, Unit u)
        {
            float r = u.def.range;
            if (u.def.ranged) r = Math.Max(1.5f, r + w.map.rangedRangeAdd);
            return r;
        }

        /// <summary>Close to weapon range and fire. Leashed chases give up when they wander too far from where they started.</summary>
        static void Engage(World w, Unit u, Entity t, bool leashed)
        {
            float range = Range(w, u);
            float edge = World.EdgeDistance(u.x, u.z, t) - u.Radius;
            if (edge <= range + 0.1f)
            {
                u.path.Clear();
                Face(u, t.x, t.z);
                if (u.cooldown <= 0f)
                {
                    u.cooldown = u.def.cooldown;
                    Hit(w, u, t);
                }
                return;
            }
            if (leashed && MathS.Dist(u.x, u.z, u.guardX, u.guardZ) > Rules.GuardLeash)
            {
                u.order = OrderKind.Move; u.tx = u.guardX; u.tz = u.guardZ; u.targetId = 0; u.autoTarget = false; u.path.Clear();
                return;
            }
            GetRect(t, out float x0, out float z0, out float x1, out float z1);
            Follow(w, u, t.id, x0, z0, x1, z1, Math.Max(0.3f, range + u.Radius - 0.35f), t is Unit ? 8 : 40);
        }

        // ── Gathering ─────────────────────────────────────────────────────

        static void Gather(World w, Unit u)
        {
            var p = w.P(u.owner);
            var tgt = w.Get(u.targetId);
            var node = tgt as Node;
            var farm = tgt as Building;
            if (farm != null && (farm.kind != BuildingKind.Farm || farm.owner != u.owner || !farm.complete)) farm = null;
            if (farm != null && farm.farmerId != -1 && farm.farmerId != u.id && w.GetUnit(farm.farmerId) != null) farm = null;

            if ((node == null || node.amount <= 0f) && (farm == null || farm.farmBio <= 0f))
            {
                node = null; farm = null;
                int region = w.RegionOf(u.x, u.z);
                if (u.lastWasFarm) farm = w.FreeFarm(u.owner, u.lastNodeX, u.lastNodeZ, 10f, u.id, region);
                else if (u.lastNodeId >= 0) node = w.NearestNode(u.lastNodeKind, u.lastNodeX, u.lastNodeZ, Rules.ReGatherRadius, 0, region, p);
                if (node == null && farm == null)
                {
                    if (u.carry > 0f) { u.order = OrderKind.Return; return; }
                    u.order = OrderKind.Idle; u.path.Clear();
                    return;
                }
                u.targetId = node != null ? node.id : farm.id;
                u.path.Clear();
            }

            Res res = node != null ? node.def.res : Res.Bio;
            if (u.carry > 0f && u.carryRes != res) u.carry = 0f;      // dropped, as in AoE2
            u.carryRes = res;
            u.lastWasFarm = farm != null;
            if (node != null) { u.lastNodeId = node.id; u.lastNodeKind = node.kind; u.lastNodeX = node.x; u.lastNodeZ = node.z; }
            else { u.lastNodeId = farm.id; u.lastNodeX = farm.x; u.lastNodeZ = farm.z; farm.farmerId = u.id; }

            if (u.carry >= p.Carry - 0.001f) { u.order = OrderKind.Return; u.path.Clear(); return; }

            Entity target = (Entity)node ?? farm;
            bool inReach = farm != null
                ? World.EdgeDistance(u.x, u.z, farm) <= 0.05f
                : World.EdgeDistance(u.x, u.z, node) <= u.Radius + 0.45f;
            if (!inReach)
            {
                if (farm != null)
                {
                    float fx = farm.cx + 0.6f + (u.id % 3) * 0.9f, fz = farm.cz + 0.6f + ((u.id / 3) % 3) * 0.9f;
                    if (Follow(w, u, farm.id, fx, fz, fx, fz, 0.3f)) { if (World.EdgeDistance(u.x, u.z, farm) > 0.05f) Unreachable(w, u); }
                }
                else
                {
                    bool done = Follow(w, u, node.id, node.x - node.Radius, node.z - node.Radius, node.x + node.Radius, node.z + node.Radius, u.Radius + 0.3f);
                    if (u.pathPartial || (done && World.EdgeDistance(u.x, u.z, node) > u.Radius + 0.45f)) Unreachable(w, u);
                }
                return;
            }

            u.path.Clear();
            u.working = true;
            if (farm == null) Face(u, node.x, node.z);
            float rate = GatherRate(w, p, res, farm != null);
            float room = p.Carry - u.carry;
            if (farm != null)
            {
                float amt = Math.Min(rate * World.Dt, Math.Min(room, farm.farmBio));
                u.carry += amt; farm.farmBio -= amt;
                if (farm.farmBio <= 0.001f)
                {
                    w.Post(SimChannel.Economy, "A Hydro Farm is exhausted. Rebuild it to keep Biomass flowing.", u.owner, false, farm.x, farm.z);
                    w.Remove(farm);
                    u.lastWasFarm = true;
                }
            }
            else
            {
                float amt = Math.Min(rate * World.Dt, Math.Min(room, node.amount));
                u.carry += amt; node.amount -= amt;
                if (node.amount <= 0.001f) w.Remove(node);
            }
        }

        /// <summary>The node cannot be reached (walled in by its neighbours or terrain): try the next nearest one.</summary>
        static void Unreachable(World w, Unit u)
        {
            u.stuck = 0; u.pathPartial = false;
            var p = w.P(u.owner);
            var bad = w.Get(u.targetId);
            if (bad != null) p.avoid.Add(new[] { bad.x, bad.z, w.tick + 1800f });
            var other = w.NearestNode(u.lastNodeKind, u.x, u.z, Rules.ReGatherRadius, u.targetId, w.RegionOf(u.x, u.z), p);
            if (other != null && !u.lastWasFarm) { u.targetId = other.id; u.path.Clear(); }
            else { u.order = u.carry > 0f ? OrderKind.Return : OrderKind.Idle; u.path.Clear(); }
        }

        public static float GatherRate(World w, Player p, Res res, bool farm)
        {
            float r = farm ? Rules.FarmRate : Rules.GatherRate[(int)res];
            r *= w.map.gatherMul[(int)res];
            r *= p.aiGatherMul;
            if (res == Res.Energy) r *= p.EnergyGatherMul;
            if (res == Res.Alloy && p.techs[(int)TechKind.CuttingLasers]) r *= Rules.GatherTechMul;
            if ((res == Res.Energy || res == Res.Exotic) && p.techs[(int)TechKind.DeepDrills]) r *= Rules.GatherTechMul;
            if (res == Res.Bio && p.techs[(int)TechKind.Hydroponics]) r *= Rules.GatherTechMul;
            if (p.techs[(int)TechKind.Overclock]) r *= Rules.OverclockMul;
            return r;
        }

        static int _noDropoffWarnTick = -9999;

        static void Return(World w, Unit u)
        {
            var p = w.P(u.owner);
            if (u.carry <= 0f) { u.order = OrderKind.Gather; u.targetId = u.lastNodeId; u.path.Clear(); return; }
            var drop = w.NearestDropoff(u.owner, u.carryRes, u.x, u.z);
            if (drop == null)
            {
                u.order = OrderKind.Idle; u.path.Clear();
                if (p.IsHuman && w.tick - _noDropoffWarnTick > 300)
                {
                    _noDropoffWarnTick = w.tick;
                    w.Post(SimChannel.Economy, "No drop-off for " + Content.ResNames[(int)u.carryRes] + ". Build one near the resource.", u.owner, true, u.x, u.z);
                }
                return;
            }
            if (World.EdgeDistance(u.x, u.z, drop) <= u.Radius + 0.5f)
            {
                p.stock[u.carryRes] += u.carry;
                var g = p.gathered; g[u.carryRes] += u.carry; p.gathered = g;
                u.carry = 0f;
                u.order = OrderKind.Gather; u.targetId = u.lastNodeId; u.path.Clear();
                return;
            }
            Follow(w, u, drop.id, drop.MinX, drop.MinZ, drop.MaxX, drop.MaxZ, u.Radius + 0.4f, 60);
        }

        // ── Building ──────────────────────────────────────────────────────

        static void Build(World w, Unit u)
        {
            var b = w.GetBuilding(u.targetId);
            if (b == null || b.owner != u.owner) { u.order = OrderKind.Idle; u.path.Clear(); return; }
            if (b.complete && b.hp >= b.maxHp - 0.01f) { AfterBuilt(w, u, b); return; }

            u.buildKind = b.kind;
            if (World.EdgeDistance(u.x, u.z, b) <= u.Radius + 0.55f)
            {
                u.path.Clear();
                u.working = true;
                Face(u, b.x, b.z);
                b.builders++;
                return;
            }
            Follow(w, u, b.id, b.MinX, b.MinZ, b.MaxX, b.MaxZ, u.Radius + 0.45f, 60);
        }

        /// <summary>AoE2: a drone that finishes a drop-off starts gathering what it takes; a farm's builder farms it.</summary>
        static void AfterBuilt(World w, Unit u, Building b)
        {
            u.path.Clear();
            if (b.kind == BuildingKind.Farm && (b.farmerId == -1 || w.GetUnit(b.farmerId) == null))
            {
                u.order = OrderKind.Gather; u.targetId = b.id; b.farmerId = u.id; u.lastWasFarm = true;
                return;
            }
            for (int r = 0; r < 4; r++)
            {
                if (!b.def.dropoff[r] || b.kind == BuildingKind.Nexus) continue;
                var n = w.NearestNodeOfRes((Res)r, b.x, b.z, 12f, w.RegionOf(u.x, u.z));
                if (n != null) { u.order = OrderKind.Gather; u.targetId = n.id; u.lastWasFarm = false; return; }
            }
            u.order = OrderKind.Idle;
        }

        static void Construction(World w)
        {
            foreach (var b in w.buildings.ToArray())
            {
                if (b.dead || b.builders <= 0) continue;
                float n = b.builders;
                if (!b.complete)
                {
                    float rate = 3f * n / (n + 2f) / b.def.buildSeconds;
                    float dp = Math.Min(rate * World.Dt, 1f - b.progress);
                    b.progress += dp;
                    b.hp = Math.Min(b.maxHp, b.hp + b.maxHp * dp);
                    if (b.progress >= 0.9999f)
                    {
                        b.progress = 1f; b.complete = true;
                        var p = w.P(b.owner);
                        p.buildingsBuilt++;
                        w.Fx(new FxEvent { kind = FxKind.Completed, sourceId = b.id, owner = b.owner, x = b.x, z = b.z, variant = (int)b.kind });
                        if (b.kind != BuildingKind.Farm && b.kind != BuildingKind.Habitat)
                            w.Post(SimChannel.Economy, b.def.displayName + " complete.", b.owner, false, b.x, b.z);
                        if (b.kind == BuildingKind.Silo)
                            w.Post(SimChannel.Military, p.name + " has raised a Missile Silo.", -1, true, b.x, b.z);
                    }
                }
                else if (b.hp < b.maxHp)
                {
                    b.hp = Math.Min(b.maxHp, b.hp + b.maxHp / b.def.buildSeconds * 0.5f * n * World.Dt);
                }
            }
        }

        // ── Combat ────────────────────────────────────────────────────────

        /// <summary>
        /// Best enemy near a unit: armed units first, then workers, then (if allowed)
        /// buildings. Closer is better; a unit already attacking us wins ties.
        /// </summary>
        static Entity Acquire(World w, Unit u, float radius, bool buildingsToo)
        {
            Entity best = null; float bestScore = float.MaxValue;
            w.UnitsNear(u.x, u.z, radius, _near);
            foreach (var o in _near)
            {
                if (o.owner < 0 || !w.Enemies(u.owner, o.owner)) continue;
                float d = MathS.Dist(u.x, u.z, o.x, o.z);
                float score = d - (o.def.IsMilitary ? 3f : 0f) - (o.id == u.lastAttacker ? 2f : 0f);
                if (score < bestScore) { bestScore = score; best = o; }
            }
            if (best != null || !buildingsToo) return best;
            foreach (var b in w.buildings)
            {
                if (b.owner < 0 || !w.Enemies(u.owner, b.owner)) continue;
                float d = World.EdgeDistance(u.x, u.z, b);
                if (d > radius) continue;
                float score = d + (b.kind == BuildingKind.Farm ? 4f : 0f) - (b.def.attack > 0 ? 2f : 0f);
                if (score < bestScore) { bestScore = score; best = b; }
            }
            return best;
        }

        static ArmorClass ClassOf(Entity e) => e is Unit uu ? uu.def.armorClass : ArmorClass.Building;

        static float ArmorOf(World w, Entity e)
        {
            if (e is Unit u) return u.def.armor + (u.def.IsMilitary ? w.P(u.owner).ArmorBonus : 0f);
            if (e is Building b) return b.def.armor;
            return 0f;
        }

        static void Hit(World w, Unit u, Entity t)
        {
            var p = w.P(u.owner);
            float atk = u.def.attack + (u.def.IsMilitary ? p.AttackBonus : 0f);
            float dmg = Math.Max(1f, atk + u.def.bonus[(int)ClassOf(t)] - ArmorOf(w, t));
            w.Fx(new FxEvent { kind = u.def.ranged ? FxKind.Shot : FxKind.Melee, sourceId = u.id, targetId = t.id, owner = u.owner,
                               x = u.x, z = u.z, tx = t.x, tz = t.z, variant = (int)u.kind });
            Damage(w, t, dmg, u.owner, u.id);
            if (u.def.splash > 0f)
            {
                w.UnitsNear(t.x, t.z, u.def.splash, _near);
                foreach (var o in _near.ToArray())
                {
                    if (o == t || o.dead || !w.Enemies(u.owner, o.owner)) continue;
                    float sd = Math.Max(1f, atk * 0.5f + u.def.bonus[(int)o.def.armorClass] * 0.5f - ArmorOf(w, o));
                    Damage(w, o, sd, u.owner, u.id);
                }
            }
        }

        /// <summary>Apply damage, report it, wake idle defenders, and remove the dead.</summary>
        public static void Damage(World w, Entity t, float dmg, int byOwner, int byId)
        {
            if (t.dead || t is Node) return;
            t.hp -= dmg;
            var victim = w.P(t.owner);
            if (victim != null && victim.IsHuman && byOwner != t.owner && w.tick - _attackAlertTick > 150)
            {
                _attackAlertTick = w.tick;
                w.Post(SimChannel.Military, (t is Building ? "Your base" : "Your units") + " are under attack!", t.owner, true, t.x, t.z);
            }
            if (victim != null && victim.ai != null && byOwner >= 0 && byOwner != t.owner)
            {
                victim.ai.lastThreatTick = w.tick; victim.ai.threatX = t.x; victim.ai.threatZ = t.z; victim.ai.threatBy = byOwner;
            }

            if (t is Unit u)
            {
                u.lastAttacker = byId; u.lastAttackedTick = w.tick;
                if (u.def.IsMilitary && u.order == OrderKind.Idle)
                {
                    var a = w.Get(byId);
                    if (a != null && MathS.Dist(a.x, a.z, u.x, u.z) <= Rules.RetaliateRange)
                    { u.order = OrderKind.Attack; u.targetId = a.id; u.autoTarget = true; u.guardX = u.x; u.guardZ = u.z; u.path.Clear(); }
                }
            }
            if (t.hp <= 0f) Kill(w, t, byOwner);
        }

        static int _attackAlertTick = -9999;

        public static void Kill(World w, Entity t, int byOwner)
        {
            if (t.dead) return;
            var victim = w.P(t.owner);
            var killer = w.P(byOwner);
            if (t is Unit u)
            {
                w.Fx(new FxEvent { kind = FxKind.Death, sourceId = u.id, owner = u.owner, x = u.x, z = u.z, variant = (int)u.kind });
                if (victim != null) victim.unitsLost++;
                if (killer != null && killer != victim) killer.kills++;
                foreach (var b in w.buildings) if (b.farmerId == u.id) b.farmerId = -1;
            }
            else if (t is Building b)
            {
                w.Fx(new FxEvent { kind = FxKind.BuildingDeath, sourceId = b.id, owner = b.owner, x = b.x, z = b.z, radius = b.size, variant = (int)b.kind });
                if (victim != null) victim.buildingsLost++;
                if (killer != null && killer != victim) killer.kills++;
                if (b.kind != BuildingKind.Farm && victim != null)
                    w.Post(SimChannel.Military, victim.name + " lost a " + b.def.displayName + (killer != null && killer != victim ? " to " + killer.name : "") + ".",
                           b.kind == BuildingKind.Nexus ? -1 : b.owner, b.owner == w.humanId, b.x, b.z);
            }
            w.Remove(t);
        }

        static void BuildingWeapons(World w)
        {
            foreach (var b in w.buildings)
            {
                if (!b.complete || b.def.attack <= 0f) continue;
                if (b.cooldown > 0f) b.cooldown -= World.Dt;
                var t = w.GetUnit(b.targetId);
                if (t != null && World.EdgeDistance(t.x, t.z, b) > b.def.range + t.Radius) t = null;
                if (t == null)
                {
                    b.acquireTimer -= World.Dt;
                    if (b.acquireTimer > 0f) continue;
                    b.acquireTimer = Rules.AcquireInterval;
                    float best = float.MaxValue;
                    w.UnitsNear(b.x, b.z, b.def.range + b.size, _near);
                    foreach (var o in _near)
                    {
                        if (!w.Enemies(b.owner, o.owner)) continue;
                        float d = World.EdgeDistance(o.x, o.z, b);
                        if (d > b.def.range + o.Radius) continue;
                        float score = d - (o.def.IsMilitary ? 3f : 0f);
                        if (score < best) { best = score; t = o; }
                    }
                    b.targetId = t != null ? t.id : 0;
                }
                if (t == null || b.cooldown > 0f) continue;
                b.cooldown = b.def.cooldown;
                float dmg = Math.Max(1f, b.def.attack - ArmorOf(w, t));
                w.Fx(new FxEvent { kind = FxKind.Shot, sourceId = b.id, targetId = t.id, owner = b.owner, x = b.x, z = b.z, tx = t.x, tz = t.z, variant = 100 + (int)b.kind });
                Damage(w, t, dmg, b.owner, b.id);
            }
        }

        // ── Movement ──────────────────────────────────────────────────────

        static void GetRect(Entity e, out float x0, out float z0, out float x1, out float z1)
        {
            if (e is Building b) { x0 = b.MinX; z0 = b.MinZ; x1 = b.MaxX; z1 = b.MaxZ; return; }
            float r = e.Radius;
            x0 = e.x - r; z0 = e.z - r; x1 = e.x + r; z1 = e.z + r;
        }

        static void Face(Unit u, float x, float z)
        {
            float dx = x - u.x, dz = z - u.z;
            if (dx * dx + dz * dz > 0.0001f) u.facing = (float)Math.Atan2(dx, dz);
        }

        /// <summary>
        /// Walk toward a goal rectangle. Re-plans when the goal changes, on a timer
        /// for moving targets, and when the unit stops making progress. Returns true
        /// when the path is used up (the caller checks whether it actually got there).
        /// </summary>
        static bool Follow(World w, Unit u, int goalKey, float x0, float z0, float x1, float z1, float reach, int repathTicks = 0)
        {
            bool need = u.pathGoalKey != goalKey || (u.path.Count == 0 && u.pathIndex == 0) || (repathTicks > 0 && w.tick >= u.repathAtTick);
            if (need)
            {
                if (Pathfinder.OverBudget) return false;      // wait a tick
                Pathfinder.Find(w, u.x, u.z, x0, z0, x1, z1, reach, u.path);
                u.pathPartial = !Pathfinder.LastReached;
                u.pathIndex = 0; u.pathGoalKey = goalKey;
                u.repathAtTick = w.tick + (repathTicks > 0 ? repathTicks : 999999);
                u.progressTick = w.tick; u.progressX = u.x; u.progressZ = u.z;
                if (u.path.Count == 0) u.pathIndex = 1;   // planned, nothing to walk
            }
            if (u.pathIndex >= u.path.Count)
            {
                // Final approach: straight at the nearest point of the goal, off the cell grid.
                float px = MathS.Clamp(u.x, x0, x1), pz = MathS.Clamp(u.z, z0, z1);
                float d = MathS.Dist(u.x, u.z, px, pz);
                bool point = x0 == x1 && z0 == z1;
                if (d <= (point ? 0.05f : Math.Max(0.05f, reach - 0.15f))) return true;
                if (!Pathfinder.LineClear(w, u.x, u.z, px, pz) && !point)
                {
                    // Aim at the edge cell next to the goal instead of through a corner.
                    float ex = u.x + (px - u.x) * 0.5f, ez = u.z + (pz - u.z) * 0.5f;
                    if (!w.Passable((int)ex, (int)ez)) return true;
                    px = ex; pz = ez;
                }
                if (StepToward(w, u, px, pz)) return point;
                return StuckCheck(w, u);
            }
            int c = u.path[u.pathIndex];
            float wx = c % w.W + 0.5f, wz = c / w.W + 0.5f;
            bool last = u.pathIndex == u.path.Count - 1;
            if (last && x0 == x1 && z0 == z1) { wx = x0; wz = z0; }
            if (StepToward(w, u, wx, wz)) u.pathIndex++;

            return StuckCheck(w, u);
        }

        /// <summary>Once a second: no progress means re-plan; four times in a row means give up (true).</summary>
        static bool StuckCheck(World w, Unit u)
        {
            if (w.tick - u.progressTick >= 10)
            {
                if (MathS.Dist(u.x, u.z, u.progressX, u.progressZ) < 0.25f)
                {
                    u.stuck++;
                    u.pathGoalKey = -99;
                    if (u.stuck >= 4) { u.stuck = 0; u.path.Clear(); u.pathIndex = 1; return true; }
                }
                else u.stuck = 0;
                u.progressTick = w.tick; u.progressX = u.x; u.progressZ = u.z;
            }
            return false;
        }

        /// <summary>Move toward a point at full speed; true when it is reached this tick.</summary>
        static bool StepToward(World w, Unit u, float x, float z)
        {
            float dx = x - u.x, dz = z - u.z;
            float d = (float)Math.Sqrt(dx * dx + dz * dz);
            float step = u.def.speed * w.map.moveSpeedMul * World.Dt;
            u.moving = true;
            if (d > 0.0001f) u.facing = (float)Math.Atan2(dx, dz);
            if (d <= step) { u.x = x; u.z = z; return true; }
            float nx = u.x + dx / d * step, nz = u.z + dz / d * step;
            if (w.Passable((int)nx, (int)nz)) { u.x = nx; u.z = nz; }
            else
            {
                // Slide along whichever axis is free.
                if (w.Passable((int)nx, (int)u.z)) u.x = nx;
                else if (w.Passable((int)u.x, (int)nz)) u.z = nz;
            }
            return false;
        }

        /// <summary>Soft collision: overlapping units nudge each other apart; the one standing still gives way more.</summary>
        static void Separate(World w)
        {
            w.RebuildBuckets();
            foreach (var u in w.units)
            {
                if (u.dead) continue;
                w.UnitsNear(u.x, u.z, u.Radius + 0.8f, _near);
                float px = 0f, pz = 0f;
                foreach (var o in _near)
                {
                    if (o == u) continue;
                    float min = u.Radius + o.Radius;
                    float dx = u.x - o.x, dz = u.z - o.z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 >= min * min) continue;
                    float d = (float)Math.Sqrt(d2);
                    if (d < 0.001f) { dx = (u.id % 7) - 3f; dz = (u.id % 5) - 2f; d = (float)Math.Sqrt(dx * dx + dz * dz) + 0.001f; }
                    float overlap = min - d;
                    float share = u.moving && !o.moving ? 0.25f : !u.moving && o.moving ? 0.75f : 0.5f;
                    if (u.working) share *= 0.3f;
                    px += dx / d * overlap * share; pz += dz / d * overlap * share;
                }
                float len = (float)Math.Sqrt(px * px + pz * pz);
                if (len < 0.001f) continue;
                float cap = 0.12f;
                if (len > cap) { px *= cap / len; pz *= cap / len; }
                float nx = u.x + px, nz = u.z + pz;
                if (w.Passable((int)nx, (int)nz)) { u.x = nx; u.z = nz; }
            }
        }
    }
}
