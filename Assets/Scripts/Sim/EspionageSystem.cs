using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>An Agent of a Directorate: idle, or running one operation.</summary>
    public sealed class Agent
    {
        public int    id;
        public float  skill;            // 40..70, rolled at recruitment
        public float  cover;            // 0..100, spent by every operation
        public bool   busy;
        public OpKind op;
        public int    targetId = -1;
        public float  secondsLeft;
        public float  coverAtLaunch;
        public string Name => "Agent " + (char)('A' + (id % 26));
    }

    /// <summary>
    /// ── ESPIONAGE ───────────────────────────────────────────────────────
    /// Ported from Statecraft. Espionage is a second economy: you pay Energy and
    /// Exotic for a CHANCE to move a rival's economy, and the price of trying is
    /// cover. Every operation resolves as two independent rolls, success and
    /// detection, so there are four outcomes:
    ///
    ///   clean success · loud success · quiet failure · blown (may burn the agent)
    ///
    /// Defence never blocks an operation outright; security only shifts the odds.
    /// Every number is in Rules; every roll uses the world's seeded Rng.
    /// </summary>
    public static class EspionageSystem
    {
        // ── Agents ────────────────────────────────────────────────────────

        public static void AddAgent(World w, Player p)
        {
            int id = 0;
            foreach (var a in p.agents) id = Math.Max(id, a.id + 1);
            p.agents.Add(new Agent { id = id, skill = 40f + w.rng.Next() * 30f, cover = Rules.AgentStartCover });
        }

        public static Agent IdleAgent(Player p)
        {
            Agent best = null;
            foreach (var a in p.agents) if (!a.busy && (best == null || a.cover > best.cover)) best = a;
            return best;
        }

        /// <summary>Agents owned plus agents being recruited.</summary>
        public static int AgentsAndQueued(World w, Player p)
        {
            int n = p.agents.Count;
            foreach (var b in w.buildings) if (b.owner == p.id) foreach (var q in b.queue) if (q.kind == QueueKind.Agent) n++;
            return n;
        }

        public static string RecruitError(World w, Building b)
        {
            var p = w.P(b.owner);
            if (b.kind != BuildingKind.Directorate) return "Only a Directorate recruits Agents.";
            if (!b.complete) return "Still under construction.";
            if (AgentsAndQueued(w, p) >= Rules.MaxAgents) return "At most " + Rules.MaxAgents + " Agents.";
            if (!p.CanAfford(Rules.AgentCost)) return "Not enough resources (" + Rules.AgentCost + ").";
            return b.queue.Count >= Rules.QueueLength ? "Queue is full." : null;
        }

        public static string Recruit(World w, Building b)
        {
            var err = RecruitError(w, b);
            if (err != null) return err;
            w.P(b.owner).Pay(Rules.AgentCost);
            b.queue.Add(new QueueItem { kind = QueueKind.Agent, id = 0, paid = Rules.AgentCost });
            return null;
        }

        // ── Security ──────────────────────────────────────────────────────

        public static float Security(World w, Player p)
        {
            float s = p.buildingCount[(int)BuildingKind.Directorate] * Rules.SecurityPerDirectorate
                    + Math.Min(Rules.TurretSecurityCap, p.buildingCount[(int)BuildingKind.Turret] * Rules.SecurityPerTurret);
            if (p.sweepUntil > w.Time) s += Rules.SweepSecurity;
            return s;
        }

        // ── Odds (also the HUD preview) ───────────────────────────────────

        public static float SuccessChance(World w, Agent a, OpDef op, Player target, float cover)
        {
            float sec = op.selfTargeted || target == null ? 0f : Security(w, target);
            return Clamp(op.baseSuccess + (a.skill - 50f) * Rules.SkillWeight + cover / 100f * Rules.CoverSuccessWeight - sec * Rules.SecurityWeight, 0.05f, 0.95f);
        }

        public static float DetectChance(World w, Agent a, OpDef op, Player target, float cover)
        {
            if (op.selfTargeted || target == null) return 0f;
            return Clamp(op.baseDetection + Security(w, target) * Rules.SecurityDetectWeight - cover / 100f * Rules.CoverStealthWeight, 0f, 0.95f);
        }

        // ── Launching (player and AI alike) ───────────────────────────────

        public static string LaunchError(World w, Player p, OpKind k, int targetId)
        {
            var op = Content.Operation(k);
            if (p.buildingCount[(int)BuildingKind.Directorate] == 0) return "Needs a completed Intelligence Directorate.";
            if (p.era < op.era) return "Requires the " + Content.EraOf(op.era).displayName + ".";
            if (IdleAgent(p) == null) return p.agents.Count == 0 ? "Recruit an Agent first." : "Every Agent is busy.";
            if (!op.selfTargeted)
            {
                var t = w.P(targetId);
                if (t == null || t == p || !t.alive) return "Pick a rival to target.";
            }
            if (!p.CanAfford(op.cost)) return "Not enough resources (" + op.cost + ").";
            return null;
        }

        public static string Launch(World w, Player p, OpKind k, int targetId)
        {
            var err = LaunchError(w, p, k, targetId);
            if (err != null) return err;
            var op = Content.Operation(k);
            var a = IdleAgent(p);
            p.Pay(op.cost);
            a.busy = true; a.op = k; a.targetId = op.selfTargeted ? p.id : targetId;
            a.secondsLeft = op.seconds; a.coverAtLaunch = a.cover;
            p.opsRun++;
            w.Post(SimChannel.Espionage, a.Name + ": " + op.displayName + (op.selfTargeted ? "" : " against " + w.NameOf(targetId)) + " under way.", p.id);
            return null;
        }

        // ── Tick ──────────────────────────────────────────────────────────

        public static void Tick(World w)
        {
            foreach (var p in w.players)
            {
                for (int i = p.agents.Count - 1; i >= 0; i--)
                {
                    var a = p.agents[i];
                    if (!a.busy) continue;
                    a.secondsLeft -= World.Dt;
                    if (a.secondsLeft > 0f) continue;
                    Resolve(w, p, a);
                }
                p.agents.RemoveAll(x => x.cover <= 0f && !x.busy);
            }
        }

        static void Resolve(World w, Player p, Agent a)
        {
            var op = Content.Operation(a.op);
            var target = w.P(a.targetId);
            a.busy = false;
            a.cover = Math.Max(0f, a.cover - op.coverCost);
            if (target == null) return;

            bool success  = w.rng.Chance(SuccessChance(w, a, op, target, a.coverAtLaunch));
            bool detected = w.rng.Chance(DetectChance(w, a, op, target, a.coverAtLaunch));
            if (success)
            {
                p.opsSucceeded++;
                Apply(w, op, p, target);
                if (!op.selfTargeted) IntelSystem.Refresh(w, p, target);
            }
            else
                w.Post(SimChannel.Espionage, op.displayName + (op.selfTargeted ? "" : " against " + target.name) + " failed." + (detected ? " The agent was spotted." : " No trace left."), p.id);

            if (!detected) return;
            p.opsDetected++; target.opsCaught++; target.lastCaughtTick = w.tick;
            w.Post(SimChannel.Espionage, "COUNTER-INTELLIGENCE: " + p.name + " ran " + op.displayName + " against us" + (success ? " and it worked." : " and we stopped it."), target.id, true);
            if ((!success && w.rng.Chance(Rules.BurnChanceOnBlown)) || a.cover <= 1f)
            {
                a.cover = 0f;
                w.Post(SimChannel.Espionage, a.Name + " was burned. We have lost them.", p.id, true);
            }
        }

        // ── Effects ───────────────────────────────────────────────────────

        static void Apply(World w, OpDef op, Player p, Player t)
        {
            switch (op.kind)
            {
                case OpKind.StealExotic:
                {
                    float amt = Math.Min(Math.Max(0f, t.stock.exotic) * Rules.StealShare, Rules.StealMax);
                    t.stock.exotic -= amt; p.stock.exotic += amt;
                    w.Post(SimChannel.Espionage, "Exfiltrated " + Fmt.Int(amt) + " Exotic from " + t.name + ".", p.id);
                    w.Post(SimChannel.Economy, Fmt.Int(amt) + " Exotic has gone missing from our stores.", t.id, true);
                    break;
                }
                case OpKind.IndustrialEspionage:
                {
                    for (int i = 0; i < Content.Techs.Length; i++)
                    {
                        if (!t.techs[i] || p.techs[i] || p.techQueued[i]) continue;
                        p.techs[i] = true;
                        w.Post(SimChannel.Espionage, "Stole " + Content.Techs[i].displayName + " from " + t.name + ".", p.id);
                        return;
                    }
                    w.Post(SimChannel.Espionage, t.name + " had no technology we lack.", p.id);
                    break;
                }
                case OpKind.Sabotage:
                {
                    Building hit = null; int best = -1;
                    foreach (var b in w.buildings)
                    {
                        if (b.owner != t.id || !b.complete || b.dead || b.kind == BuildingKind.Habitat || b.kind == BuildingKind.Farm) continue;
                        int score = b.queue.Count * 10 + (b.kind == BuildingKind.Nexus ? 5 : 0) + (b.id % 5);
                        if (score > best) { best = score; hit = b; }
                    }
                    if (hit == null) { w.Post(SimChannel.Espionage, "Nothing of " + t.name + "'s worth hitting.", p.id); break; }
                    hit.sabotagedUntil = w.Time + Rules.SabotageSeconds;
                    w.Post(SimChannel.Espionage, t.name + "'s " + hit.def.displayName + " is offline for " + Fmt.Int(Rules.SabotageSeconds) + "s.", p.id);
                    w.Post(SimChannel.Economy, "Our " + hit.def.displayName + " has gone offline. Sabotage suspected.", t.id, true, hit.x, hit.z);
                    break;
                }
                case OpKind.MoveMarket:
                {
                    var r = MarketSystem.LargestHolding(w, t);
                    MarketSystem.Shock(w, r, Rules.MarketShock);
                    w.Post(SimChannel.Espionage, Content.ResNames[(int)r] + " driven down: " + t.name + " holds the most of it.", p.id);
                    w.Post(SimChannel.Economy, "The " + Content.ResNames[(int)r] + " price has crashed. Someone moved against us.", t.id, true);
                    break;
                }
                case OpKind.Disinformation:
                {
                    IntelSystem.Corrupt(w, t, p);
                    w.Post(SimChannel.Espionage, t.name + "'s picture of us is now wrong, and they do not know it.", p.id);
                    break;
                }
                case OpKind.CounterSweep:
                {
                    p.sweepUntil = w.Time + Rules.SweepSeconds;
                    w.Post(SimChannel.Espionage, "Sweep complete: security +" + Fmt.Int(Rules.SweepSecurity) + " for " + Fmt.Int(Rules.SweepSeconds) + "s.", p.id);
                    foreach (var other in w.players)
                    {
                        if (other == p) continue;
                        foreach (var a in other.agents)
                        {
                            if (!a.busy || a.targetId != p.id || !w.rng.Chance(Rules.SweepCatchChance)) continue;
                            a.busy = false; a.cover = 0f;
                            p.opsCaught++; p.lastCaughtTick = w.tick;
                            w.Post(SimChannel.Espionage, "The sweep caught one of " + other.name + "'s agents in place.", p.id, true);
                            w.Post(SimChannel.Espionage, a.Name + " was rolled up mid-operation.", other.id, true);
                        }
                    }
                    break;
                }
            }
        }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
