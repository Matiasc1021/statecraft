using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── STRUCTURES ──────────────────────────────────────────────────────
    /// Cities, ports, defense posts, missile silos and SAM launchers. One per
    /// tile; building the same kind again on the tile adds a level. Each extra
    /// structure of a kind costs more than the last (see StructureDef.costGrowth).
    /// A structure belongs to whoever owns its tile: conquer the tile and it is
    /// yours — except defense posts, which are destroyed.
    ///
    /// Ports trade on their own: a ship leaves for a random foreign port and pays
    /// both ends on arrival, more for longer routes.
    /// </summary>
    public static class StructureSystem
    {
        static readonly List<Structure> _ports = new List<Structure>();

        public static long Cost(World w, Player p, StructureKind kind)
        {
            var def = Content.Structure(kind);
            int owned = w.StructureLevels(p.id, kind);
            double c = Math.Min(def.maxCost, def.baseCost * Math.Pow(def.costGrowth, owned));
            return (long)(c * p.BuildCostMul);
        }

        /// <summary>Null when the build is allowed, otherwise the reason shown on the button.</summary>
        public static string BuildError(World w, int playerId, StructureKind kind, int tile)
        {
            var p = w.P(playerId);
            if (p == null || !p.alive || w.phase != Phase.Playing) return "Cannot build now";
            if (tile < 0 || tile >= w.owner.Length || w.owner[tile] != playerId) return "Build on your own land";
            var def = Content.Structure(kind);
            Structure s;
            if (w.structureAt.TryGetValue(tile, out s))
            {
                if (s.kind != kind) return "Tile already has a " + Content.Structure(s.kind).displayName;
                if (s.buildTicksLeft > 0) return "Still under construction";
                if (s.level >= def.maxLevel) return def.maxLevel > 1 ? "Already at max level" : "Already built here";
            }
            if (def.needsCoast && !w.IsCoast(tile)) return "Must touch the void";
            if (p.gold < Cost(w, p, kind)) return "Need " + Fmt.Num(Cost(w, p, kind)) + " gold";
            return null;
        }

        public static string Build(World w, int playerId, StructureKind kind, int tile)
        {
            string err = BuildError(w, playerId, kind, tile);
            if (err != null) return err;
            var p = w.P(playerId);
            var def = Content.Structure(kind);
            p.gold -= Cost(w, p, kind);
            Structure s;
            if (!w.structureAt.TryGetValue(tile, out s))
            {
                s = new Structure { id = w.NextId(), kind = kind, owner = playerId, tile = tile };
                w.structures.Add(s);
                w.structureAt[tile] = s;
            }
            s.buildTicksLeft = World.Ticks(def.buildSeconds);
            w.MarkDirty(tile);
            return null;
        }

        public static void OnTileCaptured(World w, int tile, int newOwner)
        {
            Structure s;
            if (!w.structureAt.TryGetValue(tile, out s)) return;
            if (s.kind == StructureKind.DefensePost || s.level == 0) { w.RemoveStructure(s); return; }
            s.owner = newOwner;
            s.buildTicksLeft = 0;
        }

        public static void OnTileDestroyed(World w, int tile)
        {
            Structure s;
            if (w.structureAt.TryGetValue(tile, out s)) w.RemoveStructure(s);
        }

        public static void Tick(World w)
        {
            if (w.phase != Phase.Playing) return;

            _ports.Clear();
            for (int i = 0; i < w.structures.Count; i++)
            {
                var s = w.structures[i];
                if (s.buildTicksLeft > 0 && --s.buildTicksLeft == 0)
                {
                    s.level++;
                    w.MarkDirty(s.tile);
                    if (s.kind == StructureKind.Port && s.level == 1) s.nextTradeTick = w.tick + World.Ticks(4f);
                    if (s.owner == w.humanId)
                        w.Log(SimChannel.Economy, Content.Structure(s.kind).displayName + (s.level > 1 ? " upgraded to level " + s.level : " completed") + ".", s.owner);
                }
                if (s.kind == StructureKind.Port && s.Active) _ports.Add(s);
            }

            // Departures
            for (int i = 0; i < _ports.Count; i++)
            {
                var s = _ports[i];
                if (w.tick < s.nextTradeTick) continue;
                s.nextTradeTick = w.tick + World.Ticks(Rules.TradeIntervalSeconds / s.level * w.rng.Range(0.85f, 1.15f));
                Structure partner = null; int seen = 0;
                for (int j = 0; j < _ports.Count; j++)
                {
                    var o = _ports[j];
                    if (o.owner == s.owner || DiplomacySystem.AtWar(w, s.owner, o.owner)) continue;
                    if (w.rng.Range(0, ++seen) == 0) partner = o;      // reservoir pick
                }
                if (partner == null) continue;
                float dist = w.Dist(s.tile, partner.tile);
                w.tradeShips.Add(new TradeShip {
                    fromTile = s.tile, toTile = partner.tile, startTick = w.tick,
                    arriveTick = w.tick + World.Ticks(dist / Rules.TradeShipSpeed),
                    gold = Rules.TradeBaseGold + dist * Rules.TradeGoldPerTile });
            }

            // Arrivals: both ends are paid, whoever owns them by then.
            for (int i = w.tradeShips.Count - 1; i >= 0; i--)
            {
                var ship = w.tradeShips[i];
                if (w.tick < ship.arriveTick) continue;
                w.tradeShips.RemoveAt(i);
                Structure a, b;
                if (!w.structureAt.TryGetValue(ship.fromTile, out a) || !w.structureAt.TryGetValue(ship.toTile, out b)) continue;
                if (a.kind != StructureKind.Port || b.kind != StructureKind.Port || a.owner == b.owner) continue;
                Pay(w, a.owner, ship.gold); Pay(w, b.owner, ship.gold);
            }
        }

        static void Pay(World w, int id, float gold)
        {
            var p = w.P(id);
            if (p == null || !p.alive) return;
            double g = gold * w.map.goldMul;
            p.gold += g; p.goldEarned += g;
        }
    }
}
