using System;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── PRODUCTION ──────────────────────────────────────────────────────
    /// Population counts, training queues, research, Era advances and missile
    /// arming. Everything is paid for when it is QUEUED (refunded on cancel), and
    /// a unit at the front of a queue waits while its owner is out of housing —
    /// the AoE2 rules, so the HUD's "housed" warning means exactly that.
    /// </summary>
    public static class ProductionSystem
    {
        public static void Tick(World w)
        {
            Recount(w);
            foreach (var b in w.buildings.ToArray())
            {
                if (b.dead || !b.complete || b.queue.Count == 0) { if (!b.dead) b.housed = false; continue; }
                var item = b.queue[0];
                var p = w.P(b.owner);
                if (b.sabotagedUntil > w.Time) continue;   // espionage: halted
                if (item.kind == QueueKind.Unit && p.pop >= p.popCap)
                {
                    b.housed = true; p.housed = true;
                    continue;
                }
                b.housed = false;
                b.queueTime += World.Dt;
                if (b.queueTime + 0.0001f < Seconds(p, item)) continue;
                b.queue.RemoveAt(0);
                b.queueTime = 0f;
                Complete(w, b, p, item);
            }
        }

        public static float Seconds(Player p, QueueItem item)
        {
            switch (item.kind)
            {
                case QueueKind.Unit:    return Content.Unit((UnitKind)item.id).trainSeconds;
                case QueueKind.Tech:    return Content.Tech((TechKind)item.id).seconds;
                case QueueKind.Era:     return Content.EraOf((Era)item.id).seconds;
                case QueueKind.Agent:   return Rules.AgentSeconds;
                default:                return Content.Missile((MissileKind)item.id).armSeconds;
            }
        }

        /// <summary>Rebuild counts, population and housing for every player.</summary>
        public static void Recount(World w)
        {
            foreach (var p in w.players)
            {
                Array.Clear(p.unitCount, 0, p.unitCount.Length);
                Array.Clear(p.buildingCount, 0, p.buildingCount.Length);
                Array.Clear(p.foundationCount, 0, p.foundationCount.Length);
                p.pop = 0; p.popCap = 0; p.housed = false;
            }
            foreach (var u in w.units)
            {
                var p = w.P(u.owner); if (p == null) continue;
                p.unitCount[(int)u.kind]++; p.pop++;
            }
            foreach (var b in w.buildings)
            {
                var p = w.P(b.owner); if (p == null) continue;
                if (!b.complete) { p.foundationCount[(int)b.kind]++; continue; }
                p.buildingCount[(int)b.kind]++;
                if (b.def.housing > 0)
                    p.popCap += b.kind == BuildingKind.Habitat ? (int)Math.Round(b.def.housing * p.HousingMul) : b.def.housing;
            }
            foreach (var p in w.players) p.popCap = Math.Min(p.popCap, Rules.MaxPopulation);
        }

        static void Complete(World w, Building b, Player p, QueueItem item)
        {
            switch (item.kind)
            {
                case QueueKind.Unit:
                {
                    var kind = (UnitKind)item.id;
                    float towardX = b.hasRally ? b.rallyX : w.W * 0.5f, towardZ = b.hasRally ? b.rallyZ : w.H * 0.5f;
                    if (!w.ExitPoint(b, towardX, towardZ, out float sx, out float sz)) { sx = b.x; sz = b.MaxZ + 0.5f; }
                    var u = w.SpawnUnit(b.owner, kind, sx, sz);
                    p.pop++;
                    var rt = w.Get(b.rallyTargetId);
                    if (kind == UnitKind.Drone && rt is Node n) Orders.Gather(w, u, n);
                    else if (kind == UnitKind.Drone && rt is Building fb && fb.kind == BuildingKind.Farm && fb.owner == u.owner) Orders.Gather(w, u, fb);
                    else if (b.hasRally) Orders.MoveOne(u, b.rallyX, b.rallyZ, false);
                    break;
                }
                case QueueKind.Tech:
                {
                    p.techs[item.id] = true; p.techQueued[item.id] = false;
                    w.Post(SimChannel.Economy, Content.Tech((TechKind)item.id).displayName + " researched.", p.id, false, b.x, b.z);
                    break;
                }
                case QueueKind.Era:
                {
                    p.era = (Era)item.id; p.eraResearching = false;
                    if (p.era == Era.Expansion) p.eraTime2 = w.Time;
                    if (p.era == Era.Industrial) p.eraTime3 = w.Time;
                    if (p.era == Era.Deterrence) p.eraTime4 = w.Time;
                    w.Fx(new FxEvent { kind = FxKind.Completed, sourceId = b.id, owner = b.owner, x = b.x, z = b.z, variant = 1000 + item.id });
                    w.Post(SimChannel.Era, p.name + " has entered the " + Content.EraOf(p.era).displayName + ".", -1, p.IsHuman, b.x, b.z);
                    break;
                }
                case QueueKind.Agent:
                {
                    EspionageSystem.AddAgent(w, p);
                    w.Post(SimChannel.Espionage, "A new Agent has joined the Directorate.", p.id, false, b.x, b.z);
                    break;
                }
                case QueueKind.Missile:
                {
                    b.loaded = item.id;
                    w.Post(SimChannel.Military, Content.Missile((MissileKind)item.id).displayName + " armed and ready to launch.", p.id, true, b.x, b.z);
                    break;
                }
            }
        }

        /// <summary>Distinct building kinds that count toward the next Era (everything except Nexus, Habitat and Farm).</summary>
        public static int QualifyingBuildings(Player p)
        {
            int n = 0;
            for (int i = 0; i < p.buildingCount.Length; i++)
            {
                var k = (BuildingKind)i;
                if (k == BuildingKind.Nexus || k == BuildingKind.Habitat || k == BuildingKind.Farm) continue;
                if (p.buildingCount[i] > 0) n++;
            }
            return n;
        }

        public static Cost MissileCost(Player p, MissileKind k) => Content.Missile(k).cost.Scaled(p.MissileCostMul);
    }
}
