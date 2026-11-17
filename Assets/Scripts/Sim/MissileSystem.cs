using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── MISSILES ────────────────────────────────────────────────────────
    /// What a Missile Silo is for. Four warheads of rising size and price —
    /// Nuclear, Hydrogen, Thermonuclear and the MIRV, which splits over the whole
    /// target nation and cannot be intercepted — plus the Tesseract's Dimensional
    /// Strike, which needs no silo and no flight time.
    ///
    /// A blast returns land to nobody, kills the population living on it, wrecks
    /// structures and leaves FALLOUT: for a minute the ground costs double to
    /// take. SAM launchers shoot at missiles aimed near them; each kind has its
    /// own chance to get through. Range is the whole map, as in OpenFront.
    /// </summary>
    public static class MissileSystem
    {
        public static long Cost(Player p, MissileKind kind) => (long)(Content.Missile(kind).cost * p.MissileCostMul);

        public static Structure FindSilo(World w, int playerId, int targetTile, out bool anySilo)
        {
            Structure best = null; float bestD = 1e9f;
            anySilo = false;
            for (int i = 0; i < w.structures.Count; i++)
            {
                var s = w.structures[i];
                if (s.owner != playerId || s.kind != StructureKind.MissileSilo || !s.Active) continue;
                anySilo = true;
                if (s.readyTick > w.tick) continue;
                float d = w.Dist(s.tile, targetTile);
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        /// <summary>Null when the launch is allowed, otherwise the reason shown on the button.</summary>
        public static string LaunchError(World w, int playerId, MissileKind kind, int targetTile)
        {
            var p = w.P(playerId);
            if (p == null || !p.alive || w.phase != Phase.Playing) return "Cannot launch now";
            if (targetTile < 0 || targetTile >= w.terrain.Length) return "No target";
            var def = Content.Missile(kind);
            if (kind == MissileKind.Dimensional) return p.dimensionalCharges > 0 ? null : "Needs the Tesseract";
            if (!def.listed) return "Not launchable";
            bool any;
            var silo = FindSilo(w, playerId, targetTile, out any);
            if (!any) return "Build a Missile Silo first";
            if (silo == null) return "Silos reloading";
            if (p.gold < Cost(p, kind)) return "Need " + Fmt.Num(Cost(p, kind)) + " gold";
            return null;
        }

        public static string Launch(World w, int playerId, MissileKind kind, int targetTile)
        {
            string err = LaunchError(w, playerId, kind, targetTile);
            if (err != null) return err;
            var p = w.P(playerId);
            var def = Content.Missile(kind);
            int victimId = w.owner[targetTile];
            var victim = w.P(victimId);
            p.missilesLaunched++;

            if (kind == MissileKind.Dimensional)
            {
                p.dimensionalCharges--;
                w.Log(SimChannel.Tesseract, p.name + " unleashed a DIMENSIONAL STRIKE" + (victim != null && victim != p ? " on " + victim.name : "") + ".", -1, true);
                Detonate(w, targetTile, def, playerId);
                return null;
            }

            bool any;
            var silo = FindSilo(w, playerId, targetTile, out any);
            p.gold -= Cost(p, kind);
            silo.readyTick = w.tick + World.Ticks(def.siloCooldownSeconds / Math.Max(1, silo.level));
            float seconds = Math.Max(Rules.MissileMinSeconds, w.Dist(silo.tile, targetTile) / (Rules.MissileSpeed * w.map.missileSpeedMul));
            w.missiles.Add(new Missile {
                id = w.NextId(), owner = playerId, kind = kind, fromTile = silo.tile, targetTile = targetTile, targetPlayer = victimId,
                startTick = w.tick, arriveTick = w.tick + World.Ticks(seconds) });

            if (victim != null && victim != p)
            {
                if (victim.relation != null) victim.relation[playerId] -= 40f;
                w.Log(SimChannel.Military, "INCOMING: " + p.name + " launched a " + def.displayName + " at you!", victimId, true);
            }
            if (kind == MissileKind.Mirv)
                w.Log(SimChannel.Military, p.name + " launched a MIRV" + (victim != null ? " at " + victim.name : "") + ".", -1, true);
            return null;
        }

        /// <summary>Where a missile is right now, in tile coordinates, with a little arc for the view.</summary>
        public static void Position(World w, Missile m, out float x, out float y, out float u)
        {
            u = m.arriveTick <= m.startTick ? 1f : (w.tick - m.startTick) / (float)(m.arriveTick - m.startTick);
            if (u < 0f) u = 0f; else if (u > 1f) u = 1f;
            x = w.X(m.fromTile) + (w.X(m.targetTile) - w.X(m.fromTile)) * u;
            y = w.Y(m.fromTile) + (w.Y(m.targetTile) - w.Y(m.fromTile)) * u;
        }

        public static void Tick(World w)
        {
            if (w.phase != Phase.Playing) return;

            for (int i = w.missiles.Count - 1; i >= 0; i--)
            {
                var m = w.missiles[i];
                var def = Content.Missile(m.kind);
                if (def.samHitChance > 0f && TryIntercept(w, m, def)) { w.missiles.RemoveAt(i); continue; }
                if (w.tick < m.arriveTick) continue;
                w.missiles.RemoveAt(i);
                if (m.kind == MissileKind.Mirv) Split(w, m);
                else Detonate(w, m.targetTile, def, m.owner);
            }

            // Fallout cools once a second.
            if (w.tick % World.TicksPerSecond == 0 && w.falloutTiles.Count > 0)
            {
                int step = (int)Rules.FalloutDecay;
                for (int i = w.falloutTiles.Count - 1; i >= 0; i--)
                {
                    int t = w.falloutTiles[i];
                    int v = w.fallout[t] - step;
                    if (v <= 0)
                    {
                        w.fallout[t] = 0;
                        w.falloutTiles[i] = w.falloutTiles[w.falloutTiles.Count - 1];
                        w.falloutTiles.RemoveAt(w.falloutTiles.Count - 1);
                    }
                    else w.fallout[t] = (byte)v;
                    if (v <= 0 || (w.tick / World.TicksPerSecond) % 4 == 0) w.MarkDirty(t);
                }
            }
        }

        // ── SAM ───────────────────────────────────────────────────────────

        static bool TryIntercept(World w, Missile m, MissileDef def)
        {
            float x, y, u;
            Position(w, m, out x, out y, out u);
            for (int i = 0; i < w.structures.Count; i++)
            {
                var s = w.structures[i];
                if (s.kind != StructureKind.SamLauncher || !s.Active || s.readyTick > w.tick) continue;
                if (s.owner == m.owner || w.Allied(s.owner, m.owner)) continue;
                if (m.samTried.Contains(s.id)) continue;
                // A SAM only fires at what threatens its own neighbourhood.
                if (w.Dist(s.tile, m.targetTile) > Rules.SamRange) continue;
                float dx = w.X(s.tile) - x, dy = w.Y(s.tile) - y;
                if (dx * dx + dy * dy > Rules.SamRange * Rules.SamRange) continue;

                m.samTried.Add(s.id);
                s.readyTick = w.tick + World.Ticks(Rules.SamCooldownSeconds / Math.Max(1, s.level));
                if (!w.rng.Chance(def.samHitChance)) continue;

                var owner = w.P(s.owner); var launcher = w.P(m.owner);
                if (owner != null) owner.missilesIntercepted++;
                w.Log(SimChannel.Military, (owner != null ? owner.name : "A SAM") + " shot down a " + def.displayName + (launcher != null ? " from " + launcher.name : "") + ".", -1);
                w.blasts.Add(new Blast { tile = w.Idx((int)x, (int)y), radius = 2f, kind = MissileKind.MirvWarhead });
                return true;
            }
            return false;
        }

        // ── MIRV ──────────────────────────────────────────────────────────

        static void Split(World w, Missile m)
        {
            var victim = w.P(m.targetPlayer);
            bool nation = victim != null && victim.alive && victim.tiles > 0;
            int count = nation ? victim.tiles / Rules.MirvTilesPerWarhead : Rules.MirvMinWarheads;
            if (count < Rules.MirvMinWarheads) count = Rules.MirvMinWarheads;
            if (count > Rules.MirvMaxWarheads) count = Rules.MirvMaxWarheads;
            for (int k = 0; k < count; k++)
            {
                int t = nation ? RandomTileOf(w, victim.id) : -1;
                if (t < 0)
                {
                    int x = w.X(m.targetTile) + w.rng.Range(-24, 25), y = w.Y(m.targetTile) + w.rng.Range(-24, 25);
                    if (!w.InBounds(x, y)) continue;
                    t = w.Idx(x, y);
                }
                w.missiles.Add(new Missile {
                    id = w.NextId(), owner = m.owner, kind = MissileKind.MirvWarhead, fromTile = m.targetTile, targetTile = t, targetPlayer = m.targetPlayer,
                    startTick = w.tick, arriveTick = w.tick + World.Ticks(Rules.MirvWarheadSeconds) + w.rng.Range(0, 8) });
            }
        }

        /// <summary>A uniformly random tile of a player (rejection sampling, falling back to its border).</summary>
        public static int RandomTileOf(World w, int playerId)
        {
            var p = w.P(playerId);
            if (p == null || p.tiles <= 0) return -1;
            for (int i = 0; i < 60; i++)
            {
                int t = w.rng.Range(0, w.owner.Length);
                if (w.owner[t] == playerId) return t;
            }
            if (p.border.Count == 0) return -1;
            int pick = w.rng.Range(0, p.border.Count);
            foreach (int b in p.border) if (pick-- == 0) return b;
            return -1;
        }

        // ── Blast ─────────────────────────────────────────────────────────

        public static void Detonate(World w, int tile, MissileDef def, int launcherId)
        {
            int cx = w.X(tile), cy = w.Y(tile);
            int R = (int)Math.Ceiling(def.outerRadius);
            var lost = new int[w.players.Count];
            for (int y = cy - R; y <= cy + R; y++)
                for (int x = cx - R; x <= cx + R; x++)
                {
                    if (!w.InBounds(x, y)) continue;
                    float d = (float)Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (d > def.outerRadius) continue;
                    if (d > def.innerRadius && !w.rng.Chance(1f - (d - def.innerRadius) / Math.Max(0.01f, def.outerRadius - def.innerRadius))) continue;
                    int t = w.Idx(x, y);
                    if (!w.IsLand(t)) continue;

                    int o = w.owner[t];
                    if (o > 0)
                    {
                        var v = w.players[o];
                        if (v.tiles > 0)
                        {
                            v.troops  -= v.troops  / v.tiles * Rules.NukeKillMul;
                            v.workers -= v.workers / v.tiles * Rules.NukeKillMul;
                            if (v.troops < 0) v.troops = 0;
                            if (v.workers < 0) v.workers = 0;
                        }
                        v.tilesLost++; lost[o]++;
                        w.SetOwner(t, 0);
                    }
                    StructureSystem.OnTileDestroyed(w, t);
                    if (w.fallout[t] == 0) w.falloutTiles.Add(t);
                    w.fallout[t] = 255;
                    w.MarkDirty(t);
                }
            w.blasts.Add(new Blast { tile = tile, radius = def.outerRadius, kind = def.kind });

            var launcher = w.P(launcherId);
            for (int o = 1; o < lost.Length; o++)
            {
                if (lost[o] == 0) continue;
                var v = w.players[o];
                if (o != launcherId)
                {
                    if (v.relation != null) v.relation[launcherId] -= 50f;
                    v.lastAttackedBy = launcherId; v.lastAttackedTick = w.tick;
                    if (w.Allied(o, launcherId)) DiplomacySystem.Break(w, launcherId, o);
                    if (def.kind != MissileKind.MirvWarhead || lost[o] > 20)
                        w.Log(SimChannel.Military, def.displayName + (launcher != null ? " from " + launcher.name : "") + " hit you: " + lost[o] + " tiles lost.", o, true);
                }
                if (v.alive && v.tiles <= 0) CombatSystem.Eliminate(w, v, launcherId);
            }
        }
    }

    /// <summary>
    /// ── TESSERACT ───────────────────────────────────────────────────────
    /// A fragment of four-dimensional space. It is NOT in every match: each match
    /// rolls once against Rules.TesseractSpawnChance (36%). When it is, it
    /// surfaces on a random tile some minutes in, everyone is told where, and
    /// whoever holds that tile for Rules.TesseractHoldSeconds claims it — one
    /// Dimensional Strike that needs no silo and that no SAM can stop.
    /// </summary>
    public static class TesseractSystem
    {
        public static void Tick(World w)
        {
            if (w.phase != Phase.Playing) return;
            var ts = w.tesseract;
            if (!ts.inMatch || ts.claimed) return;

            if (!ts.present)
            {
                if (w.tick < ts.spawnTick) return;
                int pick = -1;
                for (int i = 0; i < 400 && pick < 0; i++)          // prefer land nobody holds yet
                {
                    int t = w.rng.Range(0, w.terrain.Length);
                    if (w.IsLand(t) && w.owner[t] == 0) pick = t;
                }
                // Otherwise a contested spot: a border tile that faces another player.
                for (int i = 0; i < 4000 && pick < 0; i++)
                {
                    int t = w.rng.Range(0, w.terrain.Length);
                    if (!w.IsLand(t) || !w.isBorder[t]) continue;
                    int x = t % w.W, y = t / w.W;
                    for (int d = 0; d < 4 && pick < 0; d++)
                    {
                        int o2 = w.owner[(y + World.DY[d]) * w.W + x + World.DX[d]];
                        if (o2 > 0 && o2 != w.owner[t]) pick = t;
                    }
                }
                for (int i = 0; i < 4000 && pick < 0; i++)
                {
                    int t = w.rng.Range(0, w.terrain.Length);
                    if (w.IsLand(t)) pick = t;
                }
                if (pick < 0) { ts.inMatch = false; return; }
                ts.tile = pick; ts.present = true; ts.holder = 0; ts.holdTicks = 0;
                w.MarkDirty(pick);
                w.Log(SimChannel.Tesseract, "A TESSERACT has surfaced. Hold its tile for " + (int)Rules.TesseractHoldSeconds + " s to claim a Dimensional Strike.", -1, true);
                return;
            }

            int o = w.owner[ts.tile];
            if (o == 0) { ts.holder = 0; ts.holdTicks = 0; return; }
            if (o != ts.holder)
            {
                ts.holder = o; ts.holdTicks = 0;
                w.Log(SimChannel.Tesseract, w.P(o).name + " has seized the Tesseract site.", -1, o != w.humanId);
            }
            if (++ts.holdTicks < World.Ticks(Rules.TesseractHoldSeconds)) return;

            ts.claimed = true; ts.present = false; ts.claimedBy = o;
            w.P(o).dimensionalCharges++;
            w.MarkDirty(ts.tile);
            w.Log(SimChannel.Tesseract, w.P(o).name + " has claimed the Tesseract and holds a Dimensional Strike.", -1, true);
        }
    }
}
