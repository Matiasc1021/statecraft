using System;

namespace Deterrence.Sim
{
    /// <summary>
    /// The shared commodity market's state: one price pressure per resource and
    /// a short price history. Lives on World so a seed replays a match exactly.
    /// </summary>
    public sealed class MarketState
    {
        public readonly float[]   pressure = new float[4];
        public readonly float[][] history  = { new float[Rules.MarketHistory], new float[Rules.MarketHistory], new float[Rules.MarketHistory], new float[Rules.MarketHistory] };
        public int historyCount;
    }

    /// <summary>
    /// ── THE COMMODITY MARKET ────────────────────────────────────────────
    /// Ported from Statecraft. One global price per resource, quoted in Exotic
    /// Matter. Prices are not scripted; they come from pressure:
    ///
    ///     price = base × clamp(1 + pressure, MinPressureMul, MaxPressureMul)
    ///
    /// Buying pushes pressure up by qty / depth, selling pushes it down, and it
    /// mean-reverts every tick. Energy is the thin market, so the same order moves
    /// it more than Alloy. Everyone shares the same books, which is what makes
    /// dumping, cornering and front-running possible: your trade is your rival's
    /// price.
    /// </summary>
    public static class MarketSystem
    {
        // ── Tick ──────────────────────────────────────────────────────────

        public static void Tick(World w)
        {
            var m = w.market;
            foreach (var r in Content.Traded)
            {
                int i = (int)r;
                m.pressure[i] *= Math.Max(0f, 1f - Rules.MarketReversion * World.Dt);
                m.pressure[i] += w.rng.Range(-Rules.MarketNoise, Rules.MarketNoise) * World.Dt * 10f;
            }
            if (w.tick % 10 == 0)   // one history sample per second
            {
                if (m.historyCount == Rules.MarketHistory)
                    for (int i = 0; i < 4; i++) Array.Copy(m.history[i], 1, m.history[i], 0, Rules.MarketHistory - 1);
                int slot = Math.Min(m.historyCount, Rules.MarketHistory - 1);
                foreach (var r in Content.Traded) m.history[(int)r][slot] = Price(w, r);
                if (m.historyCount < Rules.MarketHistory) m.historyCount++;
            }
        }

        // ── Quotes ────────────────────────────────────────────────────────

        public static bool Tradable(Res r) => r != Res.Exotic;

        /// <summary>Mid price of one unit, in Exotic.</summary>
        public static float Price(World w, Res r)
        {
            if (!Tradable(r)) return 1f;
            float mul = Math.Min(Rules.MaxPressureMul, Math.Max(Rules.MinPressureMul, 1f + w.market.pressure[(int)r]));
            return Rules.MarketBasePrice[(int)r] * mul;
        }

        /// <summary>How far the price sits from fair value: -0.75 … +3. The HUD colours on this.</summary>
        public static float Deviation(World w, Res r) => Price(w, r) / Rules.MarketBasePrice[(int)r] - 1f;

        static float Impact(Res r, float qty) => Math.Min(0.6f, Math.Max(0f, qty / Math.Max(1f, Rules.MarketDepth[(int)r])));

        /// <summary>Exotic a buy of qty costs right now, spread and own impact included.</summary>
        public static float QuoteBuy(World w, Res r, float qty)  => qty * Price(w, r) * (1f + Rules.MarketSpread) * (1f + Impact(r, qty) * 0.5f);

        /// <summary>Exotic a sale of qty pays right now, after spread and own impact.</summary>
        public static float QuoteSell(World w, Res r, float qty) => qty * Price(w, r) * (1f - Rules.MarketSpread) * (1f - Impact(r, qty) * 0.5f);

        /// <summary>The price after a trade of signedQty settles: the "price impact preview".</summary>
        public static float PriceAfter(World w, Res r, float signedQty)
        {
            float p = Clamp(w.market.pressure[(int)r] + signedQty / Math.Max(1f, Rules.MarketDepth[(int)r]));
            return Rules.MarketBasePrice[(int)r] * Math.Min(Rules.MaxPressureMul, Math.Max(Rules.MinPressureMul, 1f + p));
        }

        // ── Orders (player and AI alike) ──────────────────────────────────

        public static string TradeError(World w, Player p, Res r, float qty, bool buy)
        {
            if (!Tradable(r)) return "Exotic Matter is the currency; it is not traded.";
            if (qty <= 0f) return "Nothing to trade.";
            if (p.buildingCount[(int)BuildingKind.Exchange] == 0) return "Needs a completed Commodity Exchange.";
            if (buy)
            {
                float cost = QuoteBuy(w, r, qty);
                if (p.stock.exotic < cost - 0.001f) return "Not enough Exotic: " + Fmt.Int(qty) + " " + Content.ResShort[(int)r] + " costs " + Fmt.Int(cost) + ".";
            }
            else if (p.stock[r] < qty - 0.001f) return "Not enough " + Content.ResNames[(int)r] + " to sell.";
            return null;
        }

        public static string Buy(World w, Player p, Res r, float qty)
        {
            var err = TradeError(w, p, r, qty, true);
            if (err != null) return err;
            float cost = QuoteBuy(w, r, qty);
            p.stock.exotic -= cost;
            p.stock[r] += qty;
            p.exoticFromMarket -= cost;
            Push(w, r, +qty);
            return null;
        }

        public static string Sell(World w, Player p, Res r, float qty)
        {
            var err = TradeError(w, p, r, qty, false);
            if (err != null) return err;
            float pay = QuoteSell(w, r, qty);
            p.stock[r] -= qty;
            p.stock.exotic += pay;
            p.exoticFromMarket += pay;
            Push(w, r, -qty);
            return null;
        }

        /// <summary>A deliberate price shock, for espionage operations.</summary>
        public static void Shock(World w, Res r, float fraction)
        {
            if (Tradable(r)) w.market.pressure[(int)r] = Clamp(w.market.pressure[(int)r] + fraction);
        }

        /// <summary>The traded resource a player holds most value in: what a market attack should target.</summary>
        public static Res LargestHolding(World w, Player p)
        {
            Res best = Res.Alloy; float bestV = -1f;
            foreach (var r in Content.Traded) { float v = p.stock[r] * Price(w, r); if (v > bestV) { bestV = v; best = r; } }
            return best;
        }

        static void Push(World w, Res r, float signedQty)
            => w.market.pressure[(int)r] = Clamp(w.market.pressure[(int)r] + signedQty / Math.Max(1f, Rules.MarketDepth[(int)r]));

        static float Clamp(float pressure) => Math.Min(Rules.MaxPressureMul - 1f, Math.Max(Rules.MinPressureMul - 1f, pressure));
    }
}
