using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── MISSILES ────────────────────────────────────────────────────────
    /// The Deterrence Era's late game. A Silo arms one missile at a time and can
    /// launch it at any point on the map. Turrets near the impact point each get
    /// one shot at it (except MIRVs and the Tesseract's Dimensional Strike). The
    /// blast hurts everything inside it — including your own units.
    /// </summary>
    public static class MissileSystem
    {
        static readonly List<Unit> _near = new List<Unit>();
        static readonly List<(float x, float z, float at, MissileKind kind, int owner)> _pendingWarheads = new List<(float, float, float, MissileKind, int)>();

        public static string LaunchError(World w, Building silo)
        {
            if (silo == null || silo.kind != BuildingKind.Silo || !silo.complete) return "Select a completed Missile Silo.";
            if (silo.loaded < 0) return "No missile armed.";
            return null;
        }

        public static string Launch(World w, Building silo, float x, float z)
        {
            var err = LaunchError(w, silo);
            if (err != null) return err;
            var kind = (MissileKind)silo.loaded;
            silo.loaded = -1;
            Fire(w, silo.owner, kind, silo.x, silo.z, x, z, silo.id);
            return null;
        }

        public static string Dimensional(World w, int owner, float x, float z)
        {
            var p = w.P(owner);
            if (p == null || p.dimensionalCharges <= 0) return "No Dimensional Strike charge. Claim the Tesseract first.";
            p.dimensionalCharges--;
            Fire(w, owner, MissileKind.Dimensional, x, z, x, z, 0);
            return null;
        }

        static void Fire(World w, int owner, MissileKind kind, float sx, float sz, float tx, float tz, int siloId)
        {
            var p = w.P(owner);
            float dist = MathS.Dist(sx, sz, tx, tz);
            float dur = kind == MissileKind.Dimensional ? 1.2f
                      : Math.Max(Rules.MissileMinSeconds, dist / (Rules.MissileSpeed * w.map.missileSpeedMul));
            w.missiles.Add(new Missile { owner = owner, kind = kind, sx = sx, sz = sz, tx = tx, tz = tz, duration = dur, siloId = siloId });
            p.missilesLaunched++;
            w.Fx(new FxEvent { kind = FxKind.MissileLaunch, owner = owner, x = sx, z = sz, tx = tx, tz = tz, radius = dur, variant = (int)kind });
            var def = Content.Missile(kind);
            w.Post(SimChannel.Military, p.name + " launched a " + def.displayName + "! Impact in " + Math.Ceiling(dur) + "s.", -1, true, tx, tz);
        }

        public static void Tick(World w)
        {
            for (int i = w.missiles.Count - 1; i >= 0; i--)
            {
                var m = w.missiles[i];
                m.t += World.Dt;
                if (m.t < m.duration) continue;
                w.missiles.RemoveAt(i);
                Arrive(w, m);
            }
            for (int i = _pendingWarheads.Count - 1; i >= 0; i--)
            {
                var h = _pendingWarheads[i];
                if (w.Time < h.at) continue;
                _pendingWarheads.RemoveAt(i);
                Blast(w, h.owner, h.kind, h.x, h.z, Content.Missile(h.kind).radius);
            }
        }

        public static void ClearPending() => _pendingWarheads.Clear();

        static void Arrive(World w, Missile m)
        {
            var def = Content.Missile(m.kind);
            if (def.interceptChance > 0f)
            {
                foreach (var b in w.buildings)
                {
                    if (b.kind != BuildingKind.Turret || !b.complete || !w.Enemies(b.owner, m.owner)) continue;
                    if (World.EdgeDistance(m.tx, m.tz, b) > Rules.InterceptRange) continue;
                    if (!w.rng.Chance(def.interceptChance)) continue;
                    w.Fx(new FxEvent { kind = FxKind.Intercept, owner = b.owner, x = b.x, z = b.z, tx = m.tx, tz = m.tz, variant = (int)m.kind });
                    w.Post(SimChannel.Military, w.NameOf(b.owner) + "'s turret shot down a " + def.displayName + ".", -1, true, m.tx, m.tz);
                    return;
                }
            }
            if (def.warheads > 1)
            {
                for (int k = 0; k < def.warheads; k++)
                {
                    float a = w.rng.Range(0f, (float)Math.PI * 2f), r = (float)Math.Sqrt(w.rng.Next()) * def.scatter;
                    _pendingWarheads.Add((m.tx + (float)Math.Cos(a) * r, m.tz + (float)Math.Sin(a) * r, w.Time + k * 0.25f, m.kind, m.owner));
                }
                return;
            }
            Blast(w, m.owner, m.kind, m.tx, m.tz, def.radius);
        }

        /// <summary>Full damage inside 40% of the radius, fading to a quarter at the edge.</summary>
        static void Blast(World w, int owner, MissileKind kind, float x, float z, float radius)
        {
            var def = Content.Missile(kind);
            w.Fx(new FxEvent { kind = FxKind.MissileImpact, owner = owner, x = x, z = z, radius = radius, variant = (int)kind });
            w.RebuildBuckets();
            w.UnitsNear(x, z, radius + 1f, _near);
            foreach (var u in _near.ToArray())
            {
                float d = MathS.Dist(u.x, u.z, x, z);
                if (d > radius + u.Radius) continue;
                UnitSystem.Damage(w, u, def.unitDamage * Falloff(d, radius), owner, 0);
            }
            foreach (var b in w.buildings.ToArray())
            {
                float d = World.EdgeDistance(x, z, b);
                if (d > radius) continue;
                UnitSystem.Damage(w, b, def.buildingDamage * Falloff(d, radius), owner, 0);
            }
        }

        static float Falloff(float d, float r)
        {
            float t = MathS.Clamp01(d / Math.Max(0.1f, r));
            return t < 0.4f ? 1f : MathS.Lerp(1f, 0.25f, (t - 0.4f) / 0.6f);
        }
    }

    /// <summary>
    /// ── TESSERACT ───────────────────────────────────────────────────────
    /// Rolled once per match (36%). Between minutes 4 and 7 it appears near the
    /// map centre. Keep units next to it, with no enemy units next to it, for 20
    /// seconds and it is yours: one Dimensional Strike — instant, unstoppable,
    /// anywhere on the map. Contesting it pauses the count; leaving resets it.
    /// </summary>
    public static class TesseractSystem
    {
        static readonly List<Unit> _near = new List<Unit>();

        public static void Init(World w)
        {
            var t = w.tesseract;
            t.inMatch = w.rng.Chance(Rules.TesseractSpawnChance);
            t.spawnAt = w.rng.Range(Rules.TesseractMinSeconds, Rules.TesseractMaxSeconds);
            // Near the centre, on open ground.
            for (int tries = 0; tries < 200; tries++)
            {
                float a = w.rng.Range(0f, (float)Math.PI * 2f), r = w.rng.Range(0f, w.W * 0.12f);
                float x = w.W * 0.5f + (float)Math.Cos(a) * r, z = w.H * 0.5f + (float)Math.Sin(a) * r;
                if (w.Passable((int)x, (int)z) && w.Passable((int)x + 1, (int)z) && w.Passable((int)x, (int)z + 1)) { t.x = (int)x + 0.5f; t.z = (int)z + 0.5f; return; }
            }
            t.x = w.W * 0.5f; t.z = w.H * 0.5f;
        }

        public static void Tick(World w)
        {
            var t = w.tesseract;
            if (!t.inMatch || t.claimed) return;
            if (!t.present)
            {
                if (w.Time < t.spawnAt) return;
                t.present = true;
                w.Fx(new FxEvent { kind = FxKind.Tesseract, x = t.x, z = t.z, variant = 0 });
                w.Post(SimChannel.Tesseract, "A TESSERACT has appeared near the centre of the map. Hold it for " + Rules.TesseractHoldSeconds + "s to claim a Dimensional Strike.", -1, true, t.x, t.z);
                return;
            }

            w.UnitsNear(t.x, t.z, Rules.TesseractRadius, _near);
            int owner = -1; bool contested = false;
            foreach (var u in _near)
            {
                if (owner == -1) owner = u.owner;
                else if (u.owner != owner) { contested = true; break; }
            }
            if (owner == -1) { t.holder = -1; t.hold = 0f; return; }
            if (contested) return;
            if (owner != t.holder)
            {
                t.holder = owner; t.hold = 0f;
                w.Post(SimChannel.Tesseract, w.NameOf(owner) + " is channelling the Tesseract.", -1, true, t.x, t.z);
            }
            t.hold += World.Dt;
            if (t.hold < Rules.TesseractHoldSeconds) return;

            t.claimed = true; t.present = false; t.claimedBy = owner;
            w.P(owner).dimensionalCharges++;
            w.Fx(new FxEvent { kind = FxKind.Tesseract, x = t.x, z = t.z, owner = owner, variant = 1 });
            w.Post(SimChannel.Tesseract, w.NameOf(owner) + " has claimed the Tesseract and holds a Dimensional Strike.", -1, true, t.x, t.z);
        }
    }

    /// <summary>
    /// ── VICTORY ─────────────────────────────────────────────────────────
    /// Conquest: a civilisation with no buildings and no Drones left is out (its
    /// stragglers disband). Last one standing wins.
    /// </summary>
    public static class VictorySystem
    {
        public static void Tick(World w)
        {
            if (w.phase == Phase.Over || w.tick % 10 != 0) return;
            foreach (var p in w.players)
            {
                if (!p.alive) continue;
                bool hasBuilding = false;
                foreach (var b in w.buildings) if (b.owner == p.id) { hasBuilding = true; break; }
                bool alive = !p.resigned && (hasBuilding || p.unitCount[(int)UnitKind.Drone] > 0);
                if (alive) continue;
                p.alive = false; p.eliminatedAt = w.Time;
                foreach (var u in w.units.ToArray()) if (u.owner == p.id) UnitSystem.Kill(w, u, -1);
                foreach (var b in w.buildings.ToArray()) if (b.owner == p.id) UnitSystem.Kill(w, b, -1);
                w.Post(SimChannel.System, p.name + (p.resigned ? " has resigned." : " has been eliminated."), -1, true);
            }
            int aliveCount = 0, last = -1;
            foreach (var p in w.players) if (p.alive) { aliveCount++; last = p.id; }
            var human = w.Human;
            if (aliveCount <= 1)
            {
                w.phase = Phase.Over; w.winnerId = last;
                w.endReason = last >= 0 ? w.NameOf(last) + " is the last civilisation standing." : "No civilisation survived.";
            }
            else if (human != null && !human.alive)
            {
                w.phase = Phase.Over; w.winnerId = -1;
                w.endReason = human.resigned ? "You resigned." : "Your last building and Drone fell.";
            }
        }
    }
}
