using System;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── POPULATION & GOLD ───────────────────────────────────────────────
    /// OpenFront's core economy: one population pool that grows toward a cap set
    /// by land and cities, split by a slider into TROOPS (fight) and WORKERS (earn
    /// gold). Growth is fastest around half the cap, so sending troops away makes
    /// room to regrow them — the reason attacking is not simply a loss.
    ///
    /// Runs first in the tick: everything after it spends what this produces.
    /// </summary>
    public static class PopulationSystem
    {
        public static double MaxPopulation(World w, Player p)
        {
            double cap = Rules.PopBase + Rules.PopPerTilePow * Math.Pow(Math.Max(0, p.tiles), Rules.PopTileExp)
                       + Rules.PopPerCityLevel * w.ActiveLevels(p.id, StructureKind.City);
            cap *= p.MaxPopMul;
            if (p.IsBot) cap *= Rules.BotPopMul;
            return cap;
        }

        public static void Tick(World w)
        {
            if (w.phase != Phase.Playing) return;
            float dt = World.Dt;
            for (int i = 1; i < w.players.Count; i++)
            {
                var p = w.players[i];
                if (!p.alive) continue;

                p.maxPop = MaxPopulation(w, p);
                double pop = p.troops + p.workers;

                // Growth
                double room = 1.0 - pop / Math.Max(1.0, p.maxPop);
                double growth = 0;
                if (room > 0)
                {
                    growth = (Rules.GrowthBase + Math.Pow(Math.Max(1.0, pop), Rules.GrowthPow) * Rules.GrowthScale)
                           * room * p.GrowthMul * w.map.growthMul * p.incomeMul;
                    p.troops  += growth * dt * p.troopRatio;
                    p.workers += growth * dt * (1f - p.troopRatio);
                }
                else if (pop > p.maxPop)
                {
                    // Lost land or a city: the excess drains away rather than vanishing in one tick.
                    double cut = (pop - p.maxPop) * Rules.OverCapDecay * dt;
                    double share = pop > 0 ? p.troops / pop : 0.5;
                    p.troops  -= cut * share;
                    p.workers -= cut * (1 - share);
                    growth = -cut / dt;
                }
                p.growthPerSecond = growth;

                // The slider: population drifts between jobs, it does not teleport.
                pop = p.troops + p.workers;
                double move = (pop * p.troopRatio - p.troops) * Rules.RebalancePerSecond * dt;
                p.troops  += move;
                p.workers -= move;
                if (p.troops < 0)  p.troops = 0;
                if (p.workers < 0) p.workers = 0;

                // Gold
                double income = (Rules.GoldBase + p.workers * Rules.GoldPerWorker) * p.GoldMul * w.map.goldMul * p.incomeMul;
                p.goldPerSecond = income;
                p.gold       += income * dt;
                p.goldEarned += income * dt;
            }
        }
    }
}
