using System.Collections.Generic;
using UnityEngine;
using Deterrence.Sim;
using Deterrence.Visuals;

namespace Deterrence.Control
{
    /// <summary>One button on the command card.</summary>
    public sealed class Command
    {
        public string    label, description, iconText;
        public KeyCode   key;
        public Texture2D icon;
        public Cost      cost;
        public float     seconds;
        public string    error;          // why it is disabled (null = enabled)
        public System.Func<string> run;  // returns an error string or null
        public bool      toggled;
        public int       queued;         // how many of this are already queued
    }

    /// <summary>
    /// ── COMMAND CARD ────────────────────────────────────────────────────
    /// What the current selection can do, as a list of commands with hotkeys,
    /// costs and the reason a command is unavailable. The HUD draws it; the
    /// Commander runs the same commands from the keyboard, so a button and its
    /// hotkey can never disagree.
    /// </summary>
    public static class CommandCard
    {
        public static List<Command> For(World w, List<Entity> selection, Commander cmd)
        {
            var list = new List<Command>();
            var me = w.Human;
            if (me == null || selection.Count == 0)
            {
                if (me != null && me.dimensionalCharges > 0) list.Add(Dimensional(w, cmd));
                return list;
            }
            var first = selection[0];
            if (first.owner != w.humanId) return list;

            if (first is Unit)
            {
                bool drones = false, army = false;
                foreach (var e in selection) if (e is Unit u) { if (u.kind == UnitKind.Drone) drones = true; else army = true; }
                if (drones && !army)
                {
                    foreach (var k in Content.DroneBuildList)
                    {
                        var d = Content.Building(k);
                        var kind = k;
                        list.Add(new Command {
                            label = d.displayName, description = d.description, key = Key(d.hotkey), icon = IconFactory.Building(k), iconText = d.displayName.Substring(0, 1),
                            cost = d.cost, seconds = d.buildSeconds, error = Orders.BuildError(w, me, k),
                            run = () => { cmd.BeginPlacement(kind); return null; } });
                    }
                    list.Add(new Command { label = "Stop", description = "Stop what they are doing.", key = KeyCode.Z, iconText = "■",
                                           run = () => { foreach (var e in selection) if (e is Unit u) Orders.Stop(u); return null; } });
                }
                else
                {
                    list.Add(new Command { label = "Attack-move", description = "Move, fighting everything met on the way. Then click a destination.", key = KeyCode.A, iconText = "⚔",
                                           run = () => { cmd.BeginTarget(Commander.Mode.AttackMove); return null; } });
                    list.Add(new Command { label = "Stop", description = "Stop and hold position.", key = KeyCode.S, iconText = "■",
                                           run = () => { foreach (var e in selection) if (e is Unit u) Orders.Stop(u); return null; } });
                }
                if (me.dimensionalCharges > 0) list.Add(Dimensional(w, cmd));
                return list;
            }

            if (first is Building b)
            {
                if (!b.complete) return list;
                // Every selected building of the same kind shares the card; orders go to the least busy one.
                var same = new List<Building>();
                foreach (var e in selection) if (e is Building bb && bb.kind == b.kind && bb.complete) same.Add(bb);
                Building Least() { Building best = same[0]; foreach (var x in same) if (x.queue.Count < best.queue.Count) best = x; return best; }

                foreach (var uk in Content.TrainedAt(b.kind))
                {
                    var d = Content.Unit(uk); var kind = uk;
                    int q = 0; foreach (var x in same) foreach (var it in x.queue) if (it.kind == QueueKind.Unit && it.id == (int)uk) q++;
                    list.Add(new Command {
                        label = d.displayName, description = d.description + "\n" + UnitStats(w, me, d), key = Key(d.hotkey), icon = IconFactory.Unit(uk), iconText = d.displayName.Substring(0, 1),
                        cost = d.cost, seconds = d.trainSeconds, error = Orders.TrainError(w, Least(), uk), queued = q,
                        run = () => Orders.Train(w, Least(), kind) });
                }
                foreach (var tk in Content.ResearchedAt(b.kind))
                {
                    if (me.techs[(int)tk]) continue;
                    var d = Content.Tech(tk); var kind = tk;
                    list.Add(new Command {
                        label = d.displayName, description = d.description, key = Key(d.hotkey), iconText = TechGlyph(tk),
                        cost = d.cost, seconds = d.seconds, error = Orders.ResearchError(w, b, tk), toggled = me.techQueued[(int)tk],
                        run = () => Orders.Research(w, b, kind) });
                }
                if (b.kind == BuildingKind.Nexus && me.era < Era.Deterrence)
                {
                    var next = Content.EraOf(me.era + 1);
                    list.Add(new Command {
                        label = "Advance to the " + next.displayName, iconText = next.roman, key = KeyCode.R, toggled = me.eraResearching,
                        description = EraDescription(next.era) + "\nNeeds " + next.buildingsRequired + " different buildings (not Habitats, Farms or the Nexus). You have " + ProductionSystem.QualifyingBuildings(me) + ".",
                        cost = next.cost, seconds = next.seconds, error = Orders.EraError(w, b), run = () => Orders.AdvanceEra(w, b) });
                }
                if (b.kind == BuildingKind.Exchange)
                {
                    // Top row buys, bottom row sells: Q W E / A S D. The tooltip previews the price impact.
                    string buyKeys = "QWE", sellKeys = "ASD";
                    for (int i = 0; i < Content.Traded.Length; i++)
                    {
                        var r = Content.Traded[i]; float lot = Rules.MarketLot;
                        string name = Content.ResNames[(int)r], shortName = Content.ResShort[(int)r];
                        var buyCost = new Cost(); buyCost.exotic = MarketSystem.QuoteBuy(w, r, lot);
                        list.Add(new Command {
                            label = "Buy " + Fmt.Int(lot) + " " + shortName, iconText = "+" + shortName.Substring(0, 1), key = Key(buyKeys.Substring(i, 1)), cost = buyCost,
                            description = "Pay " + Fmt.Int(buyCost.exotic) + " Exotic for " + Fmt.Int(lot) + " " + name + ".\nPrice " + MarketSystem.Price(w, r).ToString("0.00")
                                        + " → " + MarketSystem.PriceAfter(w, r, lot).ToString("0.00") + " after your order. Every player trades on the same market.",
                            error = MarketSystem.TradeError(w, me, r, lot, true), run = () => MarketSystem.Buy(w, w.Human, r, lot) });
                    }
                    for (int i = 0; i < Content.Traded.Length; i++)
                    {
                        var r = Content.Traded[i]; float lot = Rules.MarketLot;
                        string name = Content.ResNames[(int)r], shortName = Content.ResShort[(int)r];
                        float pay = MarketSystem.QuoteSell(w, r, lot);
                        list.Add(new Command {
                            label = "Sell " + Fmt.Int(lot) + " " + shortName, iconText = "-" + shortName.Substring(0, 1), key = Key(sellKeys.Substring(i, 1)),
                            description = "Get " + Fmt.Int(pay) + " Exotic for " + Fmt.Int(lot) + " " + name + ".\nPrice " + MarketSystem.Price(w, r).ToString("0.00")
                                        + " → " + MarketSystem.PriceAfter(w, r, -lot).ToString("0.00") + " after your order. Every player trades on the same market.",
                            error = MarketSystem.TradeError(w, me, r, lot, false), run = () => MarketSystem.Sell(w, w.Human, r, lot) });
                    }
                }
                if (b.kind == BuildingKind.Directorate)
                {
                    var dir = b;
                    list.Add(new Command {
                        label = "Recruit Agent", iconText = "AG", key = KeyCode.R, cost = Rules.AgentCost, seconds = Rules.AgentSeconds,
                        description = "Agents run operations. Each starts with " + Fmt.Int(Rules.AgentStartCover) + " cover; every operation spends some. You have " + me.agents.Count + " of " + Rules.MaxAgents + ".",
                        error = EspionageSystem.RecruitError(w, dir), run = () => EspionageSystem.Recruit(w, dir) });
                    var target = SpyTarget(w, me);
                    list.Add(new Command {
                        label = "Target: " + (target != null ? target.name : "none"), iconText = "◎", key = KeyCode.T,
                        description = "Choose which rival your operations aim at. Press again to cycle.",
                        error = target == null ? "No rivals left." : null, run = () => { CycleTarget(w, w.Human); return null; } });
                    var agent = EspionageSystem.IdleAgent(me);
                    foreach (var op in Content.Ops)
                    {
                        var kind = op.kind;
                        string odds = "";
                        if (agent != null)
                        {
                            var t = op.selfTargeted ? me : target;
                            odds = "\nSuccess " + Pct(EspionageSystem.SuccessChance(w, agent, op, t, agent.cover)) + (op.selfTargeted ? "" : "   Detection " + Pct(EspionageSystem.DetectChance(w, agent, op, t, agent.cover)))
                                 + "   Cover cost " + Fmt.Int(op.coverCost) + " (" + agent.Name + " has " + Fmt.Int(agent.cover) + ")";
                        }
                        list.Add(new Command {
                            label = op.displayName, description = op.description + odds, key = Key(op.hotkey), iconText = OpGlyph(kind),
                            cost = op.cost, seconds = op.seconds,
                            error = EspionageSystem.LaunchError(w, me, kind, target != null ? target.id : -1),
                            run = () => { var tt = SpyTarget(w, w.Human); return EspionageSystem.Launch(w, w.Human, kind, tt != null ? tt.id : -1); } });
                    }
                }
                if (b.kind == BuildingKind.Silo)
                {
                    foreach (var mk in Content.SiloMissiles)
                    {
                        var d = Content.Missile(mk); var kind = mk;
                        list.Add(new Command {
                            label = "Arm " + d.displayName, description = d.description + "\nBlast radius " + d.radius + (d.warheads > 1 ? " × " + d.warheads + " warheads" : "") + ".",
                            key = Key(d.hotkey), iconText = mk == MissileKind.Mirv ? "M" : mk == MissileKind.Hydrogen ? "H" : "T",
                            cost = ProductionSystem.MissileCost(me, mk), seconds = d.armSeconds, error = Orders.ArmError(w, b, mk), run = () => Orders.Arm(w, b, kind) });
                    }
                    var silo = b;
                    list.Add(new Command {
                        label = silo.loaded >= 0 ? "LAUNCH " + Content.Missile((MissileKind)silo.loaded).displayName : "Launch", key = KeyCode.L, iconText = "▲",
                        description = "Pick any point on the map. Everything in the blast takes damage — yours included.",
                        error = MissileSystem.LaunchError(w, silo), toggled = silo.loaded >= 0,
                        run = () => { cmd.BeginTarget(Commander.Mode.Launch, silo.id); return null; } });
                }
                if (me.dimensionalCharges > 0) list.Add(Dimensional(w, cmd));
            }
            return list;
        }

        static Command Dimensional(World w, Commander cmd) => new Command {
            label = "Dimensional Strike", key = KeyCode.X, iconText = "◆", toggled = true,
            description = Content.Missile(MissileKind.Dimensional).description,
            run = () => { cmd.BeginTarget(Commander.Mode.Dimensional); return null; } };

        /// <summary>The rival the human's operations aim at; falls back to the first living rival.</summary>
        public static Player SpyTarget(World w, Player me)
        {
            var t = w.P(me.spyTarget);
            if (t != null && t != me && t.alive) return t;
            foreach (var p in w.players) if (p != me && p.alive) { me.spyTarget = p.id; return p; }
            return null;
        }

        static void CycleTarget(World w, Player me)
        {
            int n = w.players.Count;
            for (int i = 1; i <= n; i++)
            {
                var p = w.players[((me.spyTarget < 0 ? 0 : me.spyTarget) + i) % n];
                if (p != me && p.alive) { me.spyTarget = p.id; return; }
            }
        }

        static string Pct(float v) => Mathf.RoundToInt(v * 100f) + "%";

        static string OpGlyph(OpKind k)
        {
            switch (k)
            {
                case OpKind.StealExotic: return "EX"; case OpKind.IndustrialEspionage: return "IE";
                case OpKind.Sabotage: return "SB"; case OpKind.MoveMarket: return "MM";
                case OpKind.Disinformation: return "DI"; default: return "CS";
            }
        }

        static string TechGlyph(TechKind k)
        {
            switch (k)
            {
                case TechKind.WeaponsI: return "W1"; case TechKind.WeaponsII: return "W2";
                case TechKind.PlatingI: return "P1"; case TechKind.PlatingII: return "P2";
                case TechKind.CuttingLasers: return "CL"; case TechKind.DeepDrills: return "DD";
                case TechKind.Hydroponics: return "HY"; case TechKind.CargoFrames: return "CF";
                default: return "OC";
            }
        }

        static string EraDescription(Era e)
        {
            switch (e)
            {
                case Era.Expansion:  return "Unlocks the Firing Range, Mech Bay, Armory, Turrets, Lancers and Scout Skiffs.";
                case Era.Industrial: return "Unlocks the Siege Foundry, Breakers, Weapons II, Plating II and Overclock.";
                default:             return "Unlocks the Missile Silo: Tactical, Hydrogen and MIRV missiles.";
            }
        }

        public static string UnitStats(World w, Player p, UnitDef d)
        {
            float atk = d.attack + (d.IsMilitary ? p.AttackBonus : 0f), arm = d.armor + (d.IsMilitary ? p.ArmorBonus : 0f);
            float hp = d.hp * (d.IsMilitary ? p.MilitaryHpMul : 1f);
            var s = "HP " + Fmt.Int(hp) + "   Attack " + atk + "   Armor " + arm + "   Range " + (d.ranged ? Mathf.Max(1.5f, d.range + w.map.rangedRangeAdd) : d.range).ToString("0.#") + "   Speed " + d.speed.ToString("0.#");
            string bonus = "";
            for (int i = 0; i < d.bonus.Length; i++) if (d.bonus[i] > 0f) bonus += (bonus.Length > 0 ? ", " : "") + "+" + d.bonus[i] + " vs " + Content.ClassNames[i];
            if (bonus.Length > 0) s += "\nBonus: " + bonus;
            return s;
        }

        public static KeyCode Key(string s)
        {
            if (string.IsNullOrEmpty(s)) return KeyCode.None;
            char c = char.ToUpperInvariant(s[0]);
            if (c >= 'A' && c <= 'Z') return KeyCode.A + (c - 'A');
            return KeyCode.None;
        }
    }
}
