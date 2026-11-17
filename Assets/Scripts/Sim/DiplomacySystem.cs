using System;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── DIPLOMACY ───────────────────────────────────────────────────────
    /// Alliances as in OpenFront: a timed, mutual promise not to attack. They
    /// expire on their own; ending one early brands you a TRAITOR — a visible,
    /// timed defence penalty that everyone can see and exploit.
    /// </summary>
    public static class DiplomacySystem
    {
        public static bool AtWar(World w, int a, int b)
        {
            for (int i = 0; i < w.attacks.Count; i++)
            {
                var k = w.attacks[i];
                if ((k.attacker == a && k.target == b) || (k.attacker == b && k.target == a)) return true;
            }
            return false;
        }

        public static int AllianceCount(World w, int id)
        {
            int n = 0;
            for (int i = 1; i < w.players.Count; i++) if (w.Allied(id, i)) n++;
            return n;
        }

        public static bool HasRequest(World w, int from, int to)
        {
            for (int i = 0; i < w.requests.Count; i++) if (w.requests[i].from == from && w.requests[i].to == to) return true;
            return false;
        }

        /// <summary>Returns null on success (sent or accepted), otherwise why not.</summary>
        public static string Request(World w, int from, int to)
        {
            var a = w.P(from); var b = w.P(to);
            if (a == null || b == null || !a.alive || !b.alive || from == to) return "Nobody to ask";
            if (w.Allied(from, to)) return "Already allied";
            if (b.IsBot) return b.name + " does not negotiate";
            if (AtWar(w, from, to)) return "You are fighting them";
            if (HasRequest(w, from, to)) return "Request already sent";

            // If they already asked us, asking back is a yes.
            if (HasRequest(w, to, from)) { Accept(w, to, from); return null; }

            if (b.IsHuman)
            {
                w.requests.Add(new AllyRequest { from = from, to = to, expireTick = w.tick + World.Ticks(Rules.RequestSeconds) });
                w.Log(SimChannel.Diplomacy, a.name + " proposes an alliance.", to, true);
                return null;
            }
            if (AiAccepts(w, a, b)) { Form(w, from, to); return null; }
            b.relation[from] -= 3f;
            w.Log(SimChannel.Diplomacy, b.name + " declined your alliance.", from);
            return null;
        }

        /// <summary>The whole of an AI's answer, so a refusal can be reasoned about.</summary>
        public static bool AiAccepts(World w, Player asker, Player ai)
        {
            if (ai.IsBot || w.IsTraitor(asker) || AtWar(w, asker.id, ai.id)) return false;
            if (AllianceCount(w, ai.id) >= 2) return false;
            float score = ai.relation[asker.id];
            if (asker.tiles > ai.tiles * 1.3f) score += 18f;                                   // better a friend than a target
            if (w.tick - ai.lastAttackedTick < World.Ticks(30f) && ai.lastAttackedBy != asker.id) score += 20f;   // already has a war
            score -= w.difficulty.aiAggression * 20f;
            score += w.rng.Range(-12f, 12f);
            return score >= 0f;
        }

        public static void Accept(World w, int from, int to)
        {
            for (int i = w.requests.Count - 1; i >= 0; i--)
                if (w.requests[i].from == from && w.requests[i].to == to) w.requests.RemoveAt(i);
            var a = w.P(from); var b = w.P(to);
            if (a == null || b == null || !a.alive || !b.alive || AtWar(w, from, to)) return;
            Form(w, from, to);
        }

        public static void Reject(World w, int from, int to)
        {
            for (int i = w.requests.Count - 1; i >= 0; i--)
                if (w.requests[i].from == from && w.requests[i].to == to) w.requests.RemoveAt(i);
            var a = w.P(from);
            if (a != null && a.relation != null) a.relation[to] -= 5f;
        }

        static void Form(World w, int a, int b)
        {
            int until = w.tick + World.Ticks(Rules.AllianceSeconds);
            w.allyUntil[a, b] = until; w.allyUntil[b, a] = until;
            w.P(a).relation[b] += 25f; w.P(b).relation[a] += 25f;
            w.Log(SimChannel.Diplomacy, w.P(a).name + " and " + w.P(b).name + " are now allied for " + (int)(Rules.AllianceSeconds / 60f) + " min.", -1);
        }

        /// <summary>End an alliance early. The breaker is a traitor for a while.</summary>
        public static void Break(World w, int breaker, int other)
        {
            if (!w.Allied(breaker, other)) return;
            w.allyUntil[breaker, other] = 0; w.allyUntil[other, breaker] = 0;
            var p = w.P(breaker);
            p.traitorUntilTick = w.tick + World.Ticks(Rules.TraitorSeconds);
            for (int i = 1; i < w.players.Count; i++)
            {
                var q = w.players[i];
                if (q == p || q.relation == null) continue;
                q.relation[breaker] -= i == other ? 70f : 20f;
            }
            w.Log(SimChannel.Diplomacy, p.name + " betrayed " + w.P(other).name + " and is a TRAITOR for " + (int)Rules.TraitorSeconds + " s (defence halved).", -1, true);
        }

        /// <summary>Give an ally a share of your troops or gold.</summary>
        public static string Donate(World w, int from, int to, bool gold)
        {
            var a = w.P(from); var b = w.P(to);
            if (a == null || b == null || !a.alive || !b.alive) return "Nobody to send to";
            if (!w.Allied(from, to)) return "Only allies accept aid";
            if (gold)
            {
                double amount = a.gold * Rules.DonateShare;
                if (amount < 1) return "No gold to send";
                a.gold -= amount; b.gold += amount;
                w.Log(SimChannel.Diplomacy, a.name + " sent " + Fmt.Num(amount) + " gold to " + b.name + ".", -1);
            }
            else
            {
                double amount = a.troops * Rules.DonateShare;
                if (amount < 1) return "No troops to send";
                a.troops -= amount; b.troops += amount;
                w.Log(SimChannel.Diplomacy, a.name + " sent " + Fmt.Num(amount) + " troops to " + b.name + ".", -1);
            }
            b.relation[from] += 10f;
            return null;
        }

        public static void Tick(World w)
        {
            if (w.phase != Phase.Playing) return;
            for (int i = w.requests.Count - 1; i >= 0; i--)
                if (w.requests[i].expireTick <= w.tick) w.requests.RemoveAt(i);

            int warn = World.Ticks(Rules.AllianceWarnSeconds);
            int n = w.players.Count;
            for (int a = 1; a < n; a++)
                for (int b = a + 1; b < n; b++)
                {
                    int until = w.allyUntil[a, b];
                    if (until == 0) continue;
                    if (!w.players[a].alive || !w.players[b].alive) { w.allyUntil[a, b] = 0; w.allyUntil[b, a] = 0; continue; }
                    if (until - w.tick == warn && (a == w.humanId || b == w.humanId))
                        w.Log(SimChannel.Diplomacy, "Your alliance with " + w.players[a == w.humanId ? b : a].name + " ends in " + (int)Rules.AllianceWarnSeconds + " s.", w.humanId, true);
                    if (until <= w.tick)
                    {
                        w.allyUntil[a, b] = 0; w.allyUntil[b, a] = 0;
                        w.Log(SimChannel.Diplomacy, "The alliance between " + w.players[a].name + " and " + w.players[b].name + " has expired.", -1);
                    }
                }
        }
    }

    /// <summary>Number formatting shared by the feed and the HUD: 12.3K, 4.56M.</summary>
    public static class Fmt
    {
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        public static string Num(double v)
        {
            double a = Math.Abs(v);
            if (a >= 999950000) return (v / 1000000000.0).ToString("0.00", Inv) + "B";
            if (a >= 9995000)   return (v / 1000000.0).ToString("0.0", Inv) + "M";
            if (a >= 999500)    return (v / 1000000.0).ToString("0.00", Inv) + "M";
            if (a >= 9950)      return (v / 1000.0).ToString("0", Inv) + "K";
            if (a >= 1000)      return (v / 1000.0).ToString("0.0", Inv) + "K";
            return v.ToString("0", Inv);
        }
    }
}
