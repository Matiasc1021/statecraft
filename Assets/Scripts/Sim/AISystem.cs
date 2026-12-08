using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>Per-player AI memory. Lives on <see cref="Player.ai"/>.</summary>
    public sealed class AIBrain
    {
        public int   nextThinkTick;
        public int   lastThreatTick = -99999;
        public float threatX, threatZ;
        public int   threatBy = -1;

        public int   attackTarget = -1;
        public int   waves;
        public int   nextWaveTick;
        public int   scoutLeg;
        public float wantArmy = 10f;
        public int   nextOpTick = 3000;   // no operations in the first five minutes
    }

    /// <summary>
    /// ── AI ──────────────────────────────────────────────────────────────
    /// A scripted AoE2-style opponent. Every few seconds (difficulty) it:
    ///   1. keeps every Nexus training Drones up to the Era's target,
    ///   2. sends idle Drones to whichever resource is furthest below its share,
    ///   3. lays Habitats before it is housed, and drop-offs next to far resources,
    ///   4. raises the buildings the next Era needs and clicks up when it can,
    ///   5. keeps military buildings producing a counter-mix, researches upgrades,
    ///   6. defends anything attacked, sends attack waves once the army is big
    ///      enough, contests the Tesseract and fires missiles at enemy bases.
    /// It sees the whole map (no fog) — a deliberate simplification, as in many
    /// RTS skirmish AIs. It uses exactly the same <see cref="Orders"/> as the player.
    /// </summary>
    public static class AISystem
    {
        /// <summary>When true the human player is played by the AI too (balance tests).</summary>
        public static bool Autopilot;

        static readonly List<Unit> _drones = new List<Unit>();
        static readonly List<Unit> _army   = new List<Unit>();
        static readonly List<Unit> _tmp    = new List<Unit>();
        static readonly int[] _gatherers = new int[4];

        static readonly float[][] Shares =
        {
            new[] { 0.50f, 0.38f, 0.12f, 0.00f },   // Colony
            new[] { 0.42f, 0.26f, 0.22f, 0.10f },   // Expansion
            new[] { 0.38f, 0.16f, 0.30f, 0.16f },   // Industrial
            new[] { 0.34f, 0.14f, 0.32f, 0.20f },   // Deterrence
        };
        static readonly int[] DroneTarget = { 22, 32, 42, 48 };

        public static void Tick(World w)
        {
            if (w.phase != Phase.Playing) return;
            foreach (var p in w.players)
            {
                if (!p.alive) continue;
                if (p.ai == null) { if (Autopilot && p.IsHuman) p.ai = new AIBrain(); else continue; }
                if (p.IsHuman && !Autopilot) continue;
                if (w.tick < p.ai.nextThinkTick) continue;
                p.ai.nextThinkTick = w.tick + Math.Max(1, (int)(w.difficulty.aiDecisionSeconds * 10f)) + (p.id % 3);
                Think(w, p);
            }
        }

        static void Think(World w, Player p)
        {
            var ai = p.ai;
            _drones.Clear(); _army.Clear();
            foreach (var u in w.units)
            {
                if (u.owner != p.id) continue;
                if (u.kind == UnitKind.Drone) _drones.Add(u);
                else if (u.kind != UnitKind.Scout) _army.Add(u);
            }
            var nexus = MainNexus(w, p);
            if (nexus == null) { Rebuild(w, p); return; }

            int era = (int)p.era;
            int droneTarget = DroneTarget[era];
            bool eraReady = p.era < Era.Deterrence && !p.eraResearching && _drones.Count >= droneTarget * 0.8f
                         && ProductionSystem.QualifyingBuildings(p) >= Content.EraOf(p.era + 1).buildingsRequired;
            Cost reserve = eraReady ? Content.EraOf(p.era + 1).cost : default(Cost);

            // ── 1. Era ────────────────────────────────────────────────────
            if (eraReady && Orders.EraError(w, nexus) == null) Orders.AdvanceEra(w, nexus);

            // ── 2. Housing ────────────────────────────────────────────────
            int pending = p.foundationCount[(int)BuildingKind.Habitat];
            if (p.popCap < Rules.MaxPopulation && p.popCap - p.pop <= 4 + era * 2 && pending < (era >= 2 ? 2 : 1))
                TryBuild(w, p, BuildingKind.Habitat, nexus.x, nexus.z, 6, 16, false);

            // ── 3. Drones ─────────────────────────────────────────────────
            int queuedDrones = 0;
            foreach (var b in w.buildings)
                if (b.owner == p.id && b.kind == BuildingKind.Nexus)
                    foreach (var q in b.queue) if (q.kind == QueueKind.Unit) queuedDrones++;
            foreach (var b in w.buildings)
            {
                if (b.owner != p.id || b.kind != BuildingKind.Nexus || !b.complete || b.queue.Count >= 2) continue;
                if (_drones.Count + queuedDrones >= droneTarget) break;
                if (Orders.Train(w, b, UnitKind.Drone) == null) queuedDrones++;
            }

            // ── 4. Workers: builders first, then gatherers ────────────────
            AssignBuilders(w, p);
            AssignGatherers(w, p, nexus);

            // ── 5. Buildings ──────────────────────────────────────────────
            Dropoffs(w, p, nexus);
            Farms(w, p, nexus);
            if (_drones.Count >= 10) Want(w, p, nexus, BuildingKind.Barracks, 1);
            if (p.era >= Era.Expansion)
            {
                Want(w, p, nexus, BuildingKind.Range, 1);
                Want(w, p, nexus, BuildingKind.MechBay, 1);
                Want(w, p, nexus, BuildingKind.Armory, 1);
                if (_drones.Count >= 20) Want(w, p, nexus, BuildingKind.Exchange, 1);
                if (_drones.Count >= 24) Want(w, p, nexus, BuildingKind.Directorate, 1);
                if (_drones.Count >= 24) Want(w, p, nexus, BuildingKind.Turret, 1 + era - 1);
            }
            if (p.era >= Era.Industrial)
            {
                Want(w, p, nexus, BuildingKind.Foundry, 1);
                Want(w, p, nexus, BuildingKind.Barracks, 2);
                Want(w, p, nexus, BuildingKind.Range, 2);
            }
            if (p.era >= Era.Deterrence) Want(w, p, nexus, BuildingKind.Silo, 1);

            // ── 5b. Market: cover shortages with Exotic, dump big surpluses ──
            Trade(w, p);
            Spy(w, p);

            // ── 6. Research ───────────────────────────────────────────────
            foreach (var b in w.buildings)
            {
                if (b.owner != p.id || !b.complete || b.queue.Count > 0) continue;
                foreach (var t in Content.ResearchedAt(b.kind))
                {
                    if (Orders.ResearchError(w, b, t) != null) continue;
                    if (!Affordable(p, Content.Tech(t).cost, reserve)) continue;
                    Orders.Research(w, b, t);
                    break;
                }
            }

            // ── 7. Army ───────────────────────────────────────────────────
            Produce(w, p, reserve);
            Missiles(w, p);
            Command(w, p, nexus);
            Scout(w, p);
        }

        static Building MainNexus(World w, Player p)
        {
            Building best = null;
            foreach (var b in w.buildings) if (b.owner == p.id && b.kind == BuildingKind.Nexus && (best == null || b.complete)) best = b;
            return best;
        }

        /// <summary>Lost the Nexus: put every drone on a new one if it can be afforded.</summary>
        static void Rebuild(World w, Player p)
        {
            if (_drones.Count == 0 || p.foundationCount[(int)BuildingKind.Nexus] > 0) { AssignBuilders(w, p); return; }
            var d = _drones[0];
            TryBuild(w, p, BuildingKind.Nexus, d.x, d.z, 2, 20, false);
            AssignBuilders(w, p);
        }

        static bool Affordable(Player p, Cost c, Cost reserve)
            => p.stock.bio - reserve.bio >= c.bio && p.stock.alloy - reserve.alloy >= c.alloy
            && p.stock.energy - reserve.energy >= c.energy && p.stock.exotic - reserve.exotic >= c.exotic;

        // ── Economy ───────────────────────────────────────────────────────

        static void AssignBuilders(World w, Player p)
        {
            foreach (var b in w.buildings)
            {
                if (b.owner != p.id || b.complete) continue;
                int assigned = 0;
                foreach (var u in _drones) if (u.order == OrderKind.Build && u.targetId == b.id) assigned++;
                int want = b.kind == BuildingKind.Nexus || b.kind == BuildingKind.Silo ? 4 : b.kind == BuildingKind.Habitat || b.kind == BuildingKind.Farm ? 1 : 2;
                for (int k = assigned; k < want; k++)
                {
                    Unit best = null; float bd = float.MaxValue;
                    foreach (var u in _drones)
                    {
                        if (u.order == OrderKind.Build) continue;
                        float d = MathS.Dist2(u.x, u.z, b.x, b.z) - (u.order == OrderKind.Idle ? 400f : 0f);
                        if (d < bd) { bd = d; best = u; }
                    }
                    if (best == null) break;
                    Orders.BuildOrRepair(w, new[] { best }, b);
                }
            }
        }

        static Res ResOf(World w, Unit u)
        {
            if (u.order == OrderKind.Return) return u.carryRes;
            var t = w.Get(u.targetId);
            if (t is Node n) return n.def.res;
            if (t is Building) return Res.Bio;
            return u.carryRes;
        }

        static void AssignGatherers(World w, Player p, Building nexus)
        {
            Array.Clear(_gatherers, 0, 4);
            foreach (var u in _drones)
                if (u.order == OrderKind.Gather || u.order == OrderKind.Return) _gatherers[(int)ResOf(w, u)]++;
            var share = DynamicShares(p);
            int total = _drones.Count;

            // Rebalance: pull a few drones off a resource we are drowning in.
            for (int r = 0; r < 4; r++)
            {
                if (p.stock[(Res)r] < 900f + 300f * (int)p.era || _gatherers[r] <= share[r] * total * 0.6f) continue;
                int moved = 0;
                foreach (var u in _drones)
                {
                    if (moved >= 2) break;
                    if (u.order != OrderKind.Gather || ResOf(w, u) != (Res)r || u.carry > 0f) continue;
                    Orders.Stop(u); _gatherers[r]--; moved++;
                }
            }

            foreach (var u in _drones)
            {
                if (u.order != OrderKind.Idle) continue;
                // Most under-served resource first.
                int pick = 0; float worst = float.MaxValue;
                for (int r = 0; r < 4; r++)
                {
                    if (share[r] <= 0f) continue;
                    float ratio = _gatherers[r] / Math.Max(0.01f, share[r] * total);
                    if (ratio < worst) { worst = ratio; pick = r; }
                }
                if (SendTo(w, p, u, (Res)pick, nexus)) _gatherers[pick]++;
                else
                {
                    for (int r = 0; r < 4; r++)
                        if (r != pick && share[r] > 0f && SendTo(w, p, u, (Res)r, nexus)) { _gatherers[r]++; break; }
                }
            }
        }

        static readonly float[] _share = new float[4];

        /// <summary>The Era's base shares, shrunk for anything we already hold plenty of.</summary>
        static float[] DynamicShares(Player p)
        {
            var b = Shares[(int)p.era];
            float sum = 0f;
            for (int r = 0; r < 4; r++) { _share[r] = b[r] / (1f + p.stock[(Res)r] / 700f); sum += _share[r]; }
            for (int r = 0; r < 4; r++) _share[r] = sum > 0f ? _share[r] / sum : 0.25f;
            return _share;
        }

        static bool SendTo(World w, Player p, Unit u, Res r, Building nexus)
        {
            if (r == Res.Bio)
            {
                var farm = w.FreeFarm(p.id, nexus.x, nexus.z, 30f, u.id, w.RegionOf(u.x, u.z));
                if (farm != null) { Orders.Gather(w, u, farm); return true; }
            }
            // Nearest node of the resource to any of our drop-offs for it.
            Node best = null; float bd = float.MaxValue;
            int region = w.RegionOf(u.x, u.z);
            foreach (var n in w.nodes)
            {
                if (n.def.res != r || n.amount <= 0f) continue;
                float d = MathS.Dist2(n.x, n.z, nexus.x, nexus.z);
                if (d > 60f * 60f || !w.Reachable(n, region) || (p.avoid.Count > 0 && p.Avoided(n.x, n.z, w.tick))) continue;
                var drop = w.NearestDropoff(p.id, r, n.x, n.z);
                if (drop != null) d = Math.Min(d, MathS.Dist2(n.x, n.z, drop.x, drop.z) * 0.6f);
                d += EnemyPressure(w, p, n.x, n.z);
                if (d < bd) { bd = d; best = n; }
            }
            if (best == null || bd > 60f * 60f) return false;
            Orders.Gather(w, u, best);
            return true;
        }

        /// <summary>Discourage gathering next to an enemy base.</summary>
        static float EnemyPressure(World w, Player p, float x, float z)
        {
            foreach (var o in w.players)
                if (o.id != p.id && o.alive && MathS.Dist2(o.startX, o.startZ, x, z) < 30f * 30f) return 10000f;
            return 0f;
        }

        /// <summary>A drop-off next to any resource our gatherers walk too far for.</summary>
        static void Dropoffs(World w, Player p, Building nexus)
        {
            if (p.foundationCount[(int)BuildingKind.Refinery] + p.foundationCount[(int)BuildingKind.Extractor] + p.foundationCount[(int)BuildingKind.BioDome] > 0) return;
            // Bio Dome first: it unlocks farms and is an Era building.
            if (p.buildingCount[(int)BuildingKind.BioDome] == 0)
            {
                var bloom = w.NearestNodeOfRes(Res.Bio, nexus.x, nexus.z, 22f);
                float bx = bloom != null ? bloom.x : nexus.x, bz = bloom != null ? bloom.z : nexus.z;
                if (TryBuild(w, p, BuildingKind.BioDome, bx, bz, 2, 9, true)) return;
            }
            foreach (var r in new[] { Res.Alloy, Res.Energy, Res.Exotic })
            {
                if (r == Res.Exotic && p.era == Era.Colony) continue;
                var kind = r == Res.Alloy ? BuildingKind.Refinery : BuildingKind.Extractor;
                // Where are our gatherers of this resource working?
                float sx = 0f, sz = 0f; int n = 0;
                foreach (var u in _drones)
                {
                    if (u.order != OrderKind.Gather || ResOf(w, u) != r) continue;
                    var node = w.GetNode(u.targetId); if (node == null) continue;
                    sx += node.x; sz += node.z; n++;
                }
                Node target;
                if (n > 0) target = w.NearestNodeOfRes(r, sx / n, sz / n, 10f);
                else target = w.NearestNodeOfRes(r, nexus.x, nexus.z, 30f);
                if (target == null) continue;
                var drop = w.NearestDropoff(p.id, r, target.x, target.z);
                if (drop != null && World.EdgeDistance(target.x, target.z, drop) < 7f) continue;
                if (TryBuild(w, p, kind, target.x, target.z, 2, 8, true)) return;
            }
        }

        static void Farms(World w, Player p, Building nexus)
        {
            if (p.buildingCount[(int)BuildingKind.BioDome] == 0) return;
            if (p.foundationCount[(int)BuildingKind.Farm] > 0) return;
            int blooms = 0;
            foreach (var n in w.nodes) if (n.kind == NodeKind.BioBloom && MathS.Dist2(n.x, n.z, nexus.x, nexus.z) < 24f * 24f) blooms++;
            int farms = p.buildingCount[(int)BuildingKind.Farm];
            int wantBio = (int)(_drones.Count * Shares[(int)p.era][0]);
            int bloomSlots = Math.Min(blooms, 6);
            if (farms + bloomSlots >= wantBio) return;
            Building anchor = nexus;
            foreach (var b in w.buildings) if (b.owner == p.id && b.kind == BuildingKind.BioDome && b.complete) { anchor = b; break; }
            TryBuild(w, p, BuildingKind.Farm, anchor.x, anchor.z, 3, 12, false);
        }

        static void Want(World w, Player p, Building nexus, BuildingKind k, int count)
        {
            if (p.buildingCount[(int)k] + p.foundationCount[(int)k] >= count) return;
            if (Orders.BuildError(w, p, k) != null) return;
            float minR = k == BuildingKind.Turret ? 5f : 8f;
            TryBuild(w, p, k, nexus.x, nexus.z, (int)minR, 20, false);
        }

        /// <summary>Find a spot on a ring around (x, z) with a clear walkway round it, and lay the foundation.</summary>
        static bool TryBuild(World w, Player p, BuildingKind k, float x, float z, int minR, int maxR, bool nearResource)
        {
            if (Orders.BuildError(w, p, k) != null) return false;
            int s = Content.Building(k).size;
            int ox = (int)x, oz = (int)z;
            int salt = w.rng.Range(0, 8);
            int home = HomeRegion(w, p);
            for (int r = minR; r <= maxR; r++)
            {
                for (int i = 0; i < 8 * r; i++)
                {
                    int idx = (i + salt * r) % (8 * r);
                    int dx, dz;
                    RingPoint(r, idx, out dx, out dz);
                    int cx = ox + dx - s / 2, cz = oz + dz - s / 2;
                    if (!w.CanPlace(k, cx, cz) || !Margin(w, cx, cz, s, nearResource, k)) continue;
                    if (home >= 0 && w.RegionOf(cx - 0.5f, cz - 0.5f) != home && w.RegionOf(cx + s + 0.5f, cz + s + 0.5f) != home) continue;
                    _tmp.Clear();
                    string err = Orders.Place(w, p.id, _tmp, k, cx, cz, out var placed);
                    return err == null;
                }
            }
            return false;
        }

        /// <summary>The walkable region our drones live in (where the first one stands).</summary>
        static int HomeRegion(World w, Player p)
        {
            foreach (var u in _drones) return w.RegionOf(u.x, u.z);
            return -1;
        }

        static void RingPoint(int r, int i, out int dx, out int dz)
        {
            int side = i / (2 * r), off = i % (2 * r);
            switch (side)
            {
                case 0:  dx = -r + off; dz = -r; break;
                case 1:  dx = r; dz = -r + off; break;
                case 2:  dx = r - off; dz = r; break;
                default: dx = -r; dz = r - off; break;
            }
        }

        /// <summary>Keep a one-cell walkway around new buildings so the base never walls itself in.</summary>
        static bool Margin(World w, int cx, int cz, int s, bool allowNodes, BuildingKind k)
        {
            for (int z = cz - 1; z <= cz + s; z++)
            for (int x = cx - 1; x <= cx + s; x++)
            {
                if (x >= cx && x < cx + s && z >= cz && z < cz + s) continue;
                if (!w.InBounds(x, z)) return false;
                int c = w.Cell(x, z);
                if (w.blocked[c] != 0) return false;
                var e = w.Get(w.occupant[c]);
                if (e is Building b && b.def.blocks) return false;
                if (e is Node && !allowNodes) return false;
            }
            return true;
        }

        // ── Military ──────────────────────────────────────────────────────

        static void Produce(World w, Player p, Cost reserve)
        {
            foreach (var b in w.buildings)
            {
                if (b.owner != p.id || !b.complete || b.queue.Count >= 2) continue;
                if (b.kind != BuildingKind.Barracks && b.kind != BuildingKind.Range && b.kind != BuildingKind.MechBay && b.kind != BuildingKind.Foundry) continue;
                var options = Content.TrainedAt(b.kind);
                UnitKind pick = options[0];
                float roll = w.rng.Next();
                switch (b.kind)
                {
                    case BuildingKind.Barracks: pick = p.era >= Era.Expansion && roll < 0.55f ? UnitKind.Lancer : UnitKind.Trooper; break;
                    case BuildingKind.Range:    pick = roll < 0.65f ? UnitKind.Marksman : UnitKind.Interceptor; break;
                    case BuildingKind.MechBay:  pick = UnitKind.Strider; break;
                    case BuildingKind.Foundry:  pick = UnitKind.Breaker; break;
                }
                if (pick == UnitKind.Breaker && p.unitCount[(int)UnitKind.Breaker] >= 2 + (int)p.era) continue;
                if (Orders.TrainError(w, b, pick) != null) continue;
                if (!Affordable(p, Content.Unit(pick).cost, reserve)) continue;
                Orders.Train(w, b, pick);
            }
        }

        static void Missiles(World w, Player p)
        {
            foreach (var b in w.buildings)
            {
                if (b.owner != p.id || b.kind != BuildingKind.Silo || !b.complete) continue;
                if (b.loaded >= 0)
                {
                    var target = EnemyTarget(w, p, b.x, b.z, true);
                    if (target != null) MissileSystem.Launch(w, b, target.x, target.z);
                    continue;
                }
                if (b.queue.Count > 0) continue;
                foreach (var k in new[] { MissileKind.Mirv, MissileKind.Hydrogen, MissileKind.Tactical })
                    if (Orders.ArmError(w, b, k) == null) { Orders.Arm(w, b, k); break; }
            }
            if (p.dimensionalCharges > 0)
            {
                var t = EnemyTarget(w, p, p.startX, p.startZ, true);
                if (t != null) MissileSystem.Dimensional(w, p.id, t.x, t.z);
            }
        }

        /// <summary>The enemy building to hit: the nearest Nexus (or anything) of the chosen rival.</summary>
        static Building EnemyTarget(World w, Player p, float x, float z, bool preferNexus)
        {
            int rival = Rival(w, p);
            Building best = null; float bd = float.MaxValue;
            foreach (var b in w.buildings)
            {
                if (b.owner != rival) continue;
                float d = MathS.Dist2(b.x, b.z, x, z) - (preferNexus && b.kind == BuildingKind.Nexus ? 1e6f : 0f) - (b.kind == BuildingKind.Silo ? 5e5f : 0f);
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }

        /// <summary>Who we are at war with this wave: whoever hit us last, else the nearest living rival.</summary>
        static int Rival(World w, Player p)
        {
            var ai = p.ai;
            if (ai.attackTarget >= 0 && w.P(ai.attackTarget).alive) return ai.attackTarget;
            if (ai.threatBy >= 0 && w.P(ai.threatBy) != null && w.P(ai.threatBy).alive) { ai.attackTarget = ai.threatBy; return ai.attackTarget; }
            int best = -1; float bd = float.MaxValue;
            foreach (var o in w.players)
            {
                if (o.id == p.id || !o.alive) continue;
                float d = MathS.Dist2(o.startX, o.startZ, p.startX, p.startZ) * (0.8f + w.rng.Next() * 0.4f);
                if (d < bd) { bd = d; best = o.id; }
            }
            ai.attackTarget = best;
            return best;
        }

        static void Command(World w, Player p, Building nexus)
        {
            var ai = p.ai;
            bool threatened = w.tick - ai.lastThreatTick < 100 && MathS.Dist(ai.threatX, ai.threatZ, nexus.x, nexus.z) < 35f;

            // Tesseract: send a squad.
            var tes = w.tesseract;
            int squad = 0;
            if (tes.present && !tes.claimed && _army.Count >= 4)
            {
                foreach (var u in _army)
                {
                    if (squad >= Math.Min(8, _army.Count / 2)) break;
                    squad++;
                    if (u.order == OrderKind.Idle || (u.order == OrderKind.AttackMove && MathS.Dist(u.tx, u.tz, tes.x, tes.z) > 3f && u.targetId == 0))
                        Orders.MoveOne(u, tes.x + (squad % 3) - 1, tes.z + (squad / 3) - 1, true);
                }
            }

            if (threatened)
            {
                _tmp.Clear();
                foreach (var u in _army) if (u.order == OrderKind.Idle || u.order == OrderKind.Move) _tmp.Add(u);
                if (_tmp.Count > 0) Orders.Move(w, _tmp, ai.threatX, ai.threatZ, true);
                return;
            }

            float first = w.difficulty.aiFirstAttackSeconds;
            ai.wantArmy = 8f + ai.waves * 5f + (int)p.era * 3f;
            ai.wantArmy *= 1.4f - w.difficulty.aiAggression;
            int free = _army.Count - squad;
            if (w.Time < first || free < ai.wantArmy)
            {
                // Gather the army at a rally point between the base and the map centre.
                float rx = MathS.Lerp(nexus.x, w.W * 0.5f, 0.22f), rz = MathS.Lerp(nexus.z, w.H * 0.5f, 0.22f);
                _tmp.Clear();
                foreach (var u in _army) if (u.order == OrderKind.Idle && MathS.Dist(u.x, u.z, rx, rz) > 8f) _tmp.Add(u);
                if (_tmp.Count > 0) Orders.Move(w, _tmp, rx, rz, true);
                return;
            }

            if (w.tick < ai.nextWaveTick && ai.waves > 0)
            {
                // Mid-wave: idle soldiers rejoin the push.
                var tgt = EnemyTarget(w, p, nexus.x, nexus.z, false);
                if (tgt == null) { ai.attackTarget = -1; return; }
                _tmp.Clear();
                foreach (var u in _army) if (u.order == OrderKind.Idle) _tmp.Add(u);
                if (_tmp.Count > 0) Orders.Move(w, _tmp, tgt.x, tgt.z, true);
                return;
            }

            var target = EnemyTarget(w, p, nexus.x, nexus.z, false);
            if (target == null) { ai.attackTarget = -1; return; }
            _tmp.Clear();
            int skip = 0;
            foreach (var u in _army)
            {
                if (skip < squad) { skip++; continue; }
                _tmp.Add(u);
            }
            Orders.Move(w, _tmp, target.x, target.z, true);
            ai.waves++;
            ai.nextWaveTick = w.tick + 900;
            if (w.rng.Chance(0.35f)) ai.attackTarget = -1;   // sometimes pick a new rival next wave
            w.Post(SimChannel.Military, p.name + " is on the march.", w.humanId == ai.attackTarget ? w.humanId : -2, false, target.x, target.z);
        }

        static void Scout(World w, Player p)
        {
            foreach (var u in w.units)
            {
                if (u.owner != p.id || u.kind != UnitKind.Scout || u.order != OrderKind.Idle) continue;
                float a = p.ai.scoutLeg * 1.3f + p.id;
                float r = w.W * (0.15f + 0.08f * (p.ai.scoutLeg % 4));
                float x = MathS.Clamp(w.W * 0.5f + (float)Math.Cos(a) * r, 6f, w.W - 6f), z = MathS.Clamp(w.H * 0.5f + (float)Math.Sin(a) * r, 6f, w.H - 6f);
                p.ai.scoutLeg++;
                Orders.MoveOne(u, x, z, false);
            }
        }
        /// <summary>
        /// Espionage: keep two Agents, sweep when caught recently, otherwise hit the
        /// strongest rival with whatever hurts them most right now. Same orders as
        /// the player's Directorate buttons.
        /// </summary>
        static void Spy(World w, Player p)
        {
            if (p.buildingCount[(int)BuildingKind.Directorate] == 0) return;
            foreach (var b in w.buildings)
            {
                if (b.owner != p.id || b.kind != BuildingKind.Directorate || !b.complete) continue;
                if (EspionageSystem.AgentsAndQueued(w, p) < 2) EspionageSystem.Recruit(w, b);
                break;
            }
            if (w.tick < p.ai.nextOpTick || EspionageSystem.IdleAgent(p) == null) return;
            p.ai.nextOpTick = w.tick + (int)(90f / Math.Max(0.2f, w.difficulty.aiAggression) * 10f) / 2;

            if (w.tick - p.lastCaughtTick < 1200 && p.sweepUntil <= w.Time
                && EspionageSystem.Launch(w, p, OpKind.CounterSweep, p.id) == null) return;

            Player target = null; float best = -1f;
            foreach (var o in w.players)
            {
                if (o == p || !o.alive) continue;
                float score = o.stock.exotic + o.pop * 10f + (int)o.era * 300f + (o.IsHuman ? 200f : 0f);
                if (score > best) { best = score; target = o; }
            }
            if (target == null) return;
            OpKind pick;
            float roll = w.rng.Next();
            if (target.stock.exotic > 300f && roll < 0.45f) pick = OpKind.StealExotic;
            else if (p.era >= Era.Industrial && p.buildingCount[(int)BuildingKind.Exchange] > 0 && roll < 0.6f) pick = OpKind.MoveMarket;
            else if (roll < 0.8f) pick = OpKind.Sabotage;
            else pick = OpKind.IndustrialEspionage;
            if (EspionageSystem.Launch(w, p, pick, target.id) != null)
                EspionageSystem.Launch(w, p, OpKind.Sabotage, target.id);
        }

        /// <summary>
        /// One trade per decision at most. Buys a resource the AI is short of when it
        /// has Exotic to spare, and sells a large surplus when the price is good. It
        /// uses the same MarketSystem orders as the player's Exchange buttons.
        /// </summary>
        static void Trade(World w, Player p)
        {
            if (p.buildingCount[(int)BuildingKind.Exchange] == 0) return;
            float lot = Rules.MarketLot;
            foreach (var r in Content.Traded)
            {
                if (p.stock[r] < 100f && p.stock.exotic > 400f && MarketSystem.Deviation(w, r) < 0.6f
                    && MarketSystem.Buy(w, p, r, lot) == null) return;
            }
            foreach (var r in Content.Traded)
            {
                if (p.stock[r] > 1200f && MarketSystem.Deviation(w, r) > -0.3f
                    && MarketSystem.Sell(w, p, r, lot) == null) return;
            }
        }
    }
}
