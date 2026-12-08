using System;

namespace Deterrence.Sim
{
    /// <summary>What one player believes about one rival, and how fresh it is.</summary>
    public sealed class IntelRecord
    {
        public int   lastLookTick = -1;     // -1 = never seen
        public int   noiseSeed;             // fixed at each look so estimates do not flicker
        public float disinfoUntil;          // match time; while active the rival's numbers are biased
        public int   disinfoSign = 1;
    }

    /// <summary>A number as a player sees it: the estimate and a ± band.</summary>
    public struct Estimate
    {
        public float value, plusMinus;
        public bool  known;
        public override string ToString() => !known ? "?" : "~" + Fmt.Int(value) + " ±" + Fmt.Int(plusMinus);
    }

    /// <summary>
    /// ── RIVAL INTEL ─────────────────────────────────────────────────────
    /// Ported from Statecraft. You never see a rival's true stockpile or army,
    /// only an estimate whose error grows with the age of your last look. A look
    /// happens when one of your units comes near a rival building, or when an
    /// espionage operation against them succeeds. Disinformation makes a rival's
    /// estimates of you wrong without making them wider, so they cannot tell.
    /// Reading an estimate never touches the world's Rng, so the HUD may call it freely.
    /// </summary>
    public static class IntelSystem
    {
        public static IntelRecord Record(Player viewer, int targetId)
        {
            while (viewer.intel.Count <= targetId) viewer.intel.Add(new IntelRecord());
            return viewer.intel[targetId];
        }

        public static void Refresh(World w, Player viewer, Player target)
        {
            var r = Record(viewer, target.id);
            r.lastLookTick = w.tick;
            r.noiseSeed = (int)(w.rng.NextUInt() & 0x7FFFFFFF);
        }

        /// <summary>Make target's estimates of liar wrong for a while.</summary>
        public static void Corrupt(World w, Player target, Player liar)
        {
            var r = Record(target, liar.id);
            r.disinfoUntil = w.Time + Rules.DisinfoSeconds;
            r.disinfoSign = w.rng.Chance(0.5f) ? 1 : -1;
        }

        // ── Scouting: once a second, units near rival buildings refresh intel ──

        public static void Tick(World w)
        {
            if (w.tick % 10 != 5) return;
            float r2 = Rules.IntelScoutRange * Rules.IntelScoutRange;
            foreach (var viewer in w.players)
            {
                if (!viewer.alive) continue;
                foreach (var target in w.players)
                {
                    if (target == viewer || !target.alive) continue;
                    var rec = Record(viewer, target.id);
                    if (rec.lastLookTick >= 0 && w.tick - rec.lastLookTick < 50) continue;   // fresh enough
                    if (Sees(w, viewer, target, r2)) Refresh(w, viewer, target);
                }
            }
        }

        static bool Sees(World w, Player viewer, Player target, float r2)
        {
            foreach (var b in w.buildings)
            {
                if (b.owner != target.id || b.dead) continue;
                foreach (var u in w.units)
                    if (u.owner == viewer.id && !u.dead && MathS.Dist2(u.x, u.z, b.x, b.z) <= r2) return true;
            }
            return false;
        }

        // ── Estimates ─────────────────────────────────────────────────────

        public static float AgeSeconds(World w, Player viewer, int targetId)
        {
            var r = Record(viewer, targetId);
            return r.lastLookTick < 0 ? float.PositiveInfinity : (w.tick - r.lastLookTick) * World.Dt;
        }

        public static float ErrorShare(World w, Player viewer, int targetId)
        {
            float age = AgeSeconds(w, viewer, targetId);
            return float.IsInfinity(age) ? 1f : Math.Min(Rules.IntelMaxError, Rules.IntelBaseError + age * Rules.IntelErrorPerSecond);
        }

        public static Estimate Exotic(World w, Player viewer, Player t) => Make(w, viewer, t, t.stock.exotic, 1);
        public static Estimate Army(World w, Player viewer, Player t)
        {
            int n = 0;
            for (int i = 1; i < t.unitCount.Length; i++) n += t.unitCount[i];
            return Make(w, viewer, t, n, 2);
        }
        public static Estimate Drones(World w, Player viewer, Player t) => Make(w, viewer, t, t.unitCount[(int)UnitKind.Drone], 3);

        static Estimate Make(World w, Player viewer, Player t, float truth, int salt)
        {
            if (viewer == t) return new Estimate { value = truth, plusMinus = 0f, known = true };
            var r = Record(viewer, t.id);
            if (r.lastLookTick < 0) return new Estimate { known = false };
            float err = ErrorShare(w, viewer, t.id);
            // Deterministic noise in [-1, 1], fixed per look and per stat, so the number holds still between looks.
            uint h = (uint)(r.noiseSeed * 31 + salt * 977 + t.id * 7919);
            h ^= h << 13; h ^= h >> 17; h ^= h << 5;
            float noise = (h & 0xFFFF) / 32767.5f - 1f;
            float v = truth * (1f + noise * err * 0.7f);
            if (r.disinfoUntil > w.Time) v *= 1f + r.disinfoSign * Rules.DisinfoBias;
            return new Estimate { value = Math.Max(0f, v), plusMinus = Math.Max(1f, truth * err), known = true };
        }
    }
}
