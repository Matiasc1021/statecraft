using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    // ── State objects ─────────────────────────────────────────────────────
    // Plain data. Systems mutate them; nothing in here acts on its own.

    public abstract class Entity
    {
        public int   id;
        public int   owner = -1;        // -1 = nature
        public float x, z;              // world position in cells (cell centres are at i + 0.5)
        public float hp, maxHp;
        public bool  dead;
        public abstract float Radius { get; }
    }

    public sealed class Unit : Entity
    {
        public UnitKind kind;
        public UnitDef  def;

        // Orders
        public OrderKind order;
        public int       targetId;
        public float     tx, tz;                     // move / attack-move destination
        public bool      autoTarget;                 // current target was acquired, not ordered
        public float     guardX, guardZ;             // where an auto chase started
        public BuildingKind buildKind;               // for the view's "builder" pose

        // Path
        public List<int> path = new List<int>();
        public int       pathIndex;
        public int       pathGoalKey = -1;           // what the current path leads to
        public int       repathAtTick;
        public int       stuck;
        public float     progressX, progressZ;
        public int       progressTick;

        // Work
        public Res       carryRes;
        public float     carry;
        public int       lastNodeId = -1;
        public NodeKind  lastNodeKind;
        public bool      lastWasFarm;
        public float     lastNodeX, lastNodeZ;
        public bool      working;                    // gathering or building this tick (view)
        public bool      pathPartial;                // the last plan could not reach its goal

        // Combat
        public float     cooldown;
        public float     acquireTimer;
        public int       lastAttacker = -1;
        public int       lastAttackedTick = -9999;

        // View hints
        public float     facing;                     // radians, 0 = +z
        public bool      moving;
        public int       group;                      // control group bits set by the human

        public override float Radius => def.radius;
    }

    public struct QueueItem
    {
        public QueueKind kind;
        public int       id;      // UnitKind / TechKind / Era / MissileKind
        public Cost      paid;
    }

    public sealed class Building : Entity
    {
        public BuildingKind kind;
        public BuildingDef  def;
        public int          cx, cz;                  // lowest cell of the footprint
        public int          size;
        public bool         complete;
        public float        progress;                // 0..1 while under construction
        public int          builders;                // builders this tick
        public float        armorBonus;

        public readonly List<QueueItem> queue = new List<QueueItem>();
        public float        queueTime;               // seconds into queue[0]
        public bool         housed;                  // queue blocked by population

        public bool         hasRally;
        public float        rallyX, rallyZ;
        public int          rallyTargetId;

        // Weapons (Nexus, Turret)
        public float        cooldown, acquireTimer;
        public int          targetId;

        // Farm
        public float        farmBio;
        public int          farmerId = -1;

        // Silo
        public int          loaded = -1;             // MissileKind, -1 = empty

        // Espionage: production halts while sabotaged.
        public float        sabotagedUntil;          // match time

        public override float Radius => size * 0.5f;
        public float MinX => cx;
        public float MinZ => cz;
        public float MaxX => cx + size;
        public float MaxZ => cz + size;
    }

    public sealed class Node : Entity
    {
        public NodeKind kind;
        public NodeDef  def;
        public float    amount, startAmount;
        public int      cell;
        public int      variant;                     // visual variety
        public override float Radius => def.radius;
    }

    public sealed class Missile
    {
        public int         owner;
        public MissileKind kind;
        public float       sx, sz, tx, tz;
        public float       t, duration;
        public int         siloId;
    }

    public sealed class TesseractState
    {
        public bool  inMatch;          // rolled at the start
        public bool  present;          // on the map now
        public bool  claimed;
        public float spawnAt;
        public float x, z;
        public int   holder = -1;      // who is channelling it
        public float hold;             // seconds held
        public int   claimedBy = -1;
    }

    public sealed class Player
    {
        public int        id;
        public string     name;
        public CivDef     civ;
        public PlayerKind kind;
        public Rgb        colour;
        public bool       alive = true;
        public bool       resigned;

        public Cost       stock;
        public Era        era;
        public bool       eraResearching;
        public readonly bool[] techs = new bool[16];
        public readonly bool[] techQueued = new bool[16];
        public int        pop, popCap;
        public bool       housed;
        public int        dimensionalCharges;
        public float      aiGatherMul = 1f;
        public float      startX, startZ;

        // Counts rebuilt every tick by the production pass.
        public readonly int[] unitCount     = new int[8];
        public readonly int[] buildingCount = new int[15];   // complete only
        public readonly int[] foundationCount = new int[15];

        // Stats for the end screen.
        public Cost  gathered;
        public int   unitsTrained, unitsLost, kills, buildingsBuilt, buildingsLost, missilesLaunched;
        public float eraTime2, eraTime3, eraTime4;
        public float exoticFromMarket;
        public int   opsRun, opsSucceeded, opsDetected, opsCaught;   // espionage, as attacker / as defender

        // ── Espionage ─────────────────────────────────────────────────────
        public readonly List<Agent> agents = new List<Agent>();
        public int   spyTarget = -1;            // rival the Directorate's operations aim at
        public float sweepUntil;                // counter-intelligence sweep active until this match time
        public int   lastCaughtTick = -99999;   // last time we caught a hostile agent
        /// <summary>Intel on each rival, indexed by player id. Built lazily by IntelSystem.</summary>
        public readonly List<IntelRecord> intel = new List<IntelRecord>();   // net Exotic earned (+) or spent (-) on the Exchange
        public float eliminatedAt;

        public AIBrain ai;

        /// <summary>Resource spots our drones found no way to (x, z, until tick). Skipped when picking where to gather.</summary>
        public readonly List<float[]> avoid = new List<float[]>();

        public bool Avoided(float x, float z, int tick)
        {
            for (int i = avoid.Count - 1; i >= 0; i--)
            {
                var a = avoid[i];
                if (a[2] < tick) { avoid.RemoveAt(i); continue; }
                if (MathS.Dist2(a[0], a[1], x, z) < 25f) return true;
            }
            return false;
        }

        public bool IsHuman => kind == PlayerKind.Human;

        public float MilitaryHpMul   => civ != null ? civ.militaryHpMul   : 1f;
        public float MissileCostMul  => civ != null ? civ.missileCostMul  : 1f;
        public float HousingMul      => civ != null ? civ.housingMul      : 1f;
        public float EnergyGatherMul => civ != null ? civ.energyGatherMul : 1f;
        public float BuildingHpMul   => civ != null ? civ.buildingHpMul   : 1f;

        public float AttackBonus => (techs[(int)TechKind.WeaponsI] ? Rules.WeaponsBonus : 0f) + (techs[(int)TechKind.WeaponsII] ? Rules.WeaponsBonus : 0f);
        public float ArmorBonus  => (techs[(int)TechKind.PlatingI] ? Rules.PlatingBonus : 0f) + (techs[(int)TechKind.PlatingII] ? Rules.PlatingBonus : 0f);
        public float Carry       => Rules.CarryCapacity + (techs[(int)TechKind.CargoFrames] ? Rules.CargoFramesCarry : 0f);

        public bool CanAfford(Cost c) => stock.bio >= c.bio - 0.001f && stock.alloy >= c.alloy - 0.001f && stock.energy >= c.energy - 0.001f && stock.exotic >= c.exotic - 0.001f;
        public void Pay(Cost c)    { stock.bio -= c.bio; stock.alloy -= c.alloy; stock.energy -= c.energy; stock.exotic -= c.exotic; }
        public void Refund(Cost c) { stock.bio += c.bio; stock.alloy += c.alloy; stock.energy += c.energy; stock.exotic += c.exotic; }
    }

    public enum Phase { Playing, Over }

    // ── World ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The whole match state: map grid, every unit, building and resource node,
    /// the players and their stockpiles. Systems mutate it inside SimClock ticks.
    /// The grid is one cell per world metre; units move continuously across it,
    /// buildings and nodes occupy whole cells.
    /// </summary>
    public sealed class World
    {
        public const float Dt = 0.1f;   // seconds per tick (10 Hz)

        public readonly MapDef        map;
        public readonly DifficultyDef difficulty;
        public readonly int           seed;
        public readonly Rng           rng;
        public readonly int           W, H;

        /// <summary>0 = walkable ground, 1 = impassable terrain (chasm, ridge, plasma well, crevasse).</summary>
        public readonly byte[]  blocked;
        /// <summary>Visual height at each grid VERTEX, (W+1) × (H+1). The sim only uses it for the view.</summary>
        public readonly float[] height;
        /// <summary>Visual surface type per cell for the terrain painter (0 ground, 1 rough, 2 hazard rim, 3 special).</summary>
        public readonly byte[]  surface;
        /// <summary>Entity id occupying the cell (building or node), 0 = free.</summary>
        public readonly int[]   occupant;

        public readonly List<Player>   players   = new List<Player>();
        public readonly List<Unit>     units     = new List<Unit>();
        public readonly List<Building> buildings = new List<Building>();
        public readonly List<Node>     nodes     = new List<Node>();
        public readonly List<Missile>  missiles  = new List<Missile>();
        readonly Dictionary<int, Entity> _byId   = new Dictionary<int, Entity>();
        public readonly TesseractState tesseract = new TesseractState();
        public readonly MarketState    market    = new MarketState();

        public int    tick;
        public float  Time => tick * Dt;
        public Phase  phase = Phase.Playing;
        public int    winnerId = -1;
        public string endReason = "";
        public int    humanId = -1;
        int _nextId = 1;

        public Action<SimEvent> onEvent;
        public readonly List<FxEvent> fx = new List<FxEvent>();   // drained by the view every frame

        // Spatial hash of units, rebuilt every tick.
        const int Bucket = 4;
        readonly int _bw, _bh;
        readonly List<Unit>[] _buckets;

        public World(MapDef map, int seed, DifficultyDef diff)
        {
            this.map = map; this.seed = seed; difficulty = diff;
            rng = new Rng(seed);
            W = map.size; H = map.size;
            blocked  = new byte[W * H];
            surface  = new byte[W * H];
            occupant = new int[W * H];
            height   = new float[(W + 1) * (H + 1)];
            _bw = (W + Bucket - 1) / Bucket; _bh = (H + Bucket - 1) / Bucket;
            _buckets = new List<Unit>[_bw * _bh];
            _region = new int[W * H];
            for (int i = 0; i < _buckets.Length; i++) _buckets[i] = new List<Unit>();
        }

        // ── Lookup ────────────────────────────────────────────────────────

        public Player P(int id) => id >= 0 && id < players.Count ? players[id] : null;
        public Player Human => P(humanId);
        public Entity Get(int id) => id != 0 && _byId.TryGetValue(id, out var e) && !e.dead ? e : null;
        public Unit     GetUnit(int id)     => Get(id) as Unit;
        public Building GetBuilding(int id) => Get(id) as Building;
        public Node     GetNode(int id)     => Get(id) as Node;

        public bool InBounds(int cx, int cz) => cx >= 0 && cz >= 0 && cx < W && cz < H;
        public int  Cell(int cx, int cz) => cz * W + cx;
        public int  CellOf(float x, float z) => Cell(Clampi((int)x, 0, W - 1), Clampi((int)z, 0, H - 1));
        static int Clampi(int v, int a, int b) => v < a ? a : v > b ? b : v;

        /// <summary>Can a unit stand in this cell? Terrain, buildings that block, and resource nodes all stop it.</summary>
        public bool Passable(int cx, int cz)
        {
            if (!InBounds(cx, cz)) return false;
            int c = cz * W + cx;
            if (blocked[c] != 0) return false;
            int occ = occupant[c];
            if (occ == 0) return true;
            var e = Get(occ);
            if (e == null) { occupant[c] = 0; return true; }
            if (e is Building b) return !b.def.blocks;
            return false;
        }

        public bool PassableCell(int c) => Passable(c % W, c / W);

        public float HeightAt(float x, float z)
        {
            x = MathS.Clamp(x, 0f, W - 0.001f); z = MathS.Clamp(z, 0f, H - 0.001f);
            int ix = (int)x, iz = (int)z; float fx = x - ix, fz = z - iz;
            int s = W + 1;
            float a = height[iz * s + ix], b = height[iz * s + ix + 1], c = height[(iz + 1) * s + ix], d = height[(iz + 1) * s + ix + 1];
            return MathS.Lerp(MathS.Lerp(a, b, fx), MathS.Lerp(c, d, fx), fz);
        }

        // ── Players ───────────────────────────────────────────────────────

        public Player AddPlayer(string name, CivDef civ, PlayerKind kind, Rgb colour)
        {
            var p = new Player { id = players.Count, name = name, civ = civ, kind = kind, colour = colour, stock = Rules.StartStock };
            if (kind == PlayerKind.Human) humanId = p.id;
            else { p.aiGatherMul = difficulty.aiGatherMul; p.ai = new AIBrain(); }
            players.Add(p);
            return p;
        }

        public bool Enemies(int a, int b) => a >= 0 && b >= 0 && a != b;

        // ── Entities ──────────────────────────────────────────────────────

        public Unit SpawnUnit(int owner, UnitKind kind, float x, float z)
        {
            var def = Content.Unit(kind);
            var p = P(owner);
            float hp = def.hp * (def.IsMilitary && p != null ? p.MilitaryHpMul : 1f);
            var u = new Unit { id = _nextId++, owner = owner, kind = kind, def = def, x = x, z = z, hp = hp, maxHp = hp, order = OrderKind.Idle,
                               facing = (float)(rng.Next() * Math.PI * 2) };
            units.Add(u);
            _byId[u.id] = u;
            if (p != null) p.unitsTrained++;
            return u;
        }

        public Node AddNode(NodeKind kind, int cx, int cz, float amountMul = 1f)
        {
            if (!InBounds(cx, cz)) return null;
            int c = Cell(cx, cz);
            if (blocked[c] != 0 || occupant[c] != 0) return null;
            var def = Content.Node(kind);
            var n = new Node { id = _nextId++, kind = kind, def = def, x = cx + 0.5f, z = cz + 0.5f, cell = c,
                               amount = def.amount * amountMul, startAmount = def.amount * amountMul, hp = 1, maxHp = 1, variant = rng.Range(0, 1000) };
            nodes.Add(n);
            _byId[n.id] = n;
            occupant[c] = n.id;
            _regionDirty = true;
            return n;
        }

        /// <summary>Can this footprint take a building? Ignores units (they are pushed aside).</summary>
        public bool CanPlace(BuildingKind kind, int cx, int cz)
        {
            int s = Content.Building(kind).size;
            if (cx < 1 || cz < 1 || cx + s > W - 1 || cz + s > H - 1) return false;
            for (int z = cz; z < cz + s; z++)
            for (int x = cx; x < cx + s; x++)
            {
                int c = z * W + x;
                if (blocked[c] != 0) return false;
                if (occupant[c] != 0 && Get(occupant[c]) != null) return false;
            }
            return true;
        }

        public Building AddBuilding(int owner, BuildingKind kind, int cx, int cz, bool complete)
        {
            var def = Content.Building(kind);
            var p = P(owner);
            float hp = def.hp * (p != null ? p.BuildingHpMul : 1f);
            var b = new Building { id = _nextId++, owner = owner, kind = kind, def = def, cx = cx, cz = cz, size = def.size,
                                   x = cx + def.size * 0.5f, z = cz + def.size * 0.5f, maxHp = hp, complete = complete,
                                   progress = complete ? 1f : 0f, hp = complete ? hp : Math.Max(1f, hp * 0.02f) };
            if (kind == BuildingKind.Farm)
                b.farmBio = Rules.FarmBio + (p != null && p.techs[(int)TechKind.Hydroponics] ? Rules.HydroponicsFarmBonus : 0f);
            buildings.Add(b);
            _byId[b.id] = b;
            for (int z = cz; z < cz + def.size; z++)
            for (int x = cx; x < cx + def.size; x++) occupant[z * W + x] = b.id;
            if (def.blocks) { PushUnitsOutOf(b); _regionDirty = true; }
            return b;
        }

        /// <summary>Units standing where a blocking footprint just appeared step to the nearest free cell.</summary>
        void PushUnitsOutOf(Building b)
        {
            foreach (var u in units)
            {
                if (u.dead) continue;
                if (u.x < b.MinX - 0.2f || u.x > b.MaxX + 0.2f || u.z < b.MinZ - 0.2f || u.z > b.MaxZ + 0.2f) continue;
                if (FindFreeNear(u.x, u.z, 6, out float fx, out float fz)) { u.x = fx; u.z = fz; u.path.Clear(); }
            }
        }

        /// <summary>Nearest passable cell centre to a point, spiralling out up to maxRing.</summary>
        public bool FindFreeNear(float x, float z, int maxRing, out float fx, out float fz)
        {
            int ox = (int)x, oz = (int)z;
            for (int r = 0; r <= maxRing; r++)
            {
                float best = float.MaxValue; int bx = -1, bz = -1;
                for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Abs(dx) != r && Math.Abs(dz) != r) continue;
                    int cx = ox + dx, cz = oz + dz;
                    if (!Passable(cx, cz)) continue;
                    float d = MathS.Dist2(cx + 0.5f, cz + 0.5f, x, z);
                    if (d < best) { best = d; bx = cx; bz = cz; }
                }
                if (bx >= 0) { fx = bx + 0.5f; fz = bz + 0.5f; return true; }
            }
            fx = x; fz = z;
            return false;
        }

        /// <summary>A free cell just outside a building's footprint, on the side nearest (toward) a point.</summary>
        public bool ExitPoint(Building b, float towardX, float towardZ, out float fx, out float fz)
        {
            float best = float.MaxValue; fx = b.x; fz = b.z; bool found = false;
            for (int ring = 0; ring < 4 && !found; ring++)
            {
                int x0 = b.cx - 1 - ring, z0 = b.cz - 1 - ring, x1 = b.cx + b.size + ring, z1 = b.cz + b.size + ring;
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (x != x0 && x != x1 && z != z0 && z != z1) continue;
                    if (!Passable(x, z)) continue;
                    float d = MathS.Dist2(x + 0.5f, z + 0.5f, towardX, towardZ);
                    if (d < best) { best = d; fx = x + 0.5f; fz = z + 0.5f; found = true; }
                }
            }
            return found;
        }

        public void Remove(Entity e)
        {
            if (e.dead) return;
            e.dead = true;
            _byId.Remove(e.id);
            if (e is Unit u) units.Remove(u);
            else if (e is Building b)
            {
                buildings.Remove(b);
                for (int z = b.cz; z < b.cz + b.size; z++)
                for (int x = b.cx; x < b.cx + b.size; x++)
                    if (occupant[z * W + x] == b.id) occupant[z * W + x] = 0;
                _regionDirty = true;
                // Refund nothing (AoE2): what was queued is lost with the building.
                var p = P(b.owner);
                if (p != null)
                    foreach (var q in b.queue)
                    {
                        if (q.kind == QueueKind.Era) p.eraResearching = false;
                        if (q.kind == QueueKind.Tech) p.techQueued[q.id] = false;
                    }
            }
            else if (e is Node n)
            {
                nodes.Remove(n);
                if (occupant[n.cell] == n.id) occupant[n.cell] = 0;
                _regionDirty = true;
            }
        }

        // ── Spatial hash ──────────────────────────────────────────────────

        public void RebuildBuckets()
        {
            foreach (var b in _buckets) b.Clear();
            foreach (var u in units)
            {
                int bx = Clampi((int)(u.x / Bucket), 0, _bw - 1), bz = Clampi((int)(u.z / Bucket), 0, _bh - 1);
                _buckets[bz * _bw + bx].Add(u);
            }
        }

        /// <summary>Units within radius of a point (from the last bucket rebuild). Fills and returns <paramref name="into"/>.</summary>
        public List<Unit> UnitsNear(float x, float z, float radius, List<Unit> into)
        {
            into.Clear();
            int x0 = Clampi((int)((x - radius) / Bucket), 0, _bw - 1), x1 = Clampi((int)((x + radius) / Bucket), 0, _bw - 1);
            int z0 = Clampi((int)((z - radius) / Bucket), 0, _bh - 1), z1 = Clampi((int)((z + radius) / Bucket), 0, _bh - 1);
            float r2 = radius * radius;
            for (int bz = z0; bz <= z1; bz++)
            for (int bx = x0; bx <= x1; bx++)
                foreach (var u in _buckets[bz * _bw + bx])
                    if (!u.dead && MathS.Dist2(u.x, u.z, x, z) <= r2) into.Add(u);
            return into;
        }

        // ── Geometry ──────────────────────────────────────────────────────

        /// <summary>Distance from a point to the edge of an entity (footprint for buildings, circle for the rest).</summary>
        public static float EdgeDistance(float x, float z, Entity e)
        {
            if (e is Building b)
            {
                float dx = Math.Max(Math.Max(b.MinX - x, 0f), x - b.MaxX);
                float dz = Math.Max(Math.Max(b.MinZ - z, 0f), z - b.MaxZ);
                return (float)Math.Sqrt(dx * dx + dz * dz);
            }
            return Math.Max(0f, MathS.Dist(x, z, e.x, e.z) - e.Radius);
        }

        // ── Queries ───────────────────────────────────────────────────────

        public Building NearestDropoff(int owner, Res res, float x, float z)
        {
            Building best = null; float bd = float.MaxValue;
            foreach (var b in buildings)
            {
                if (b.owner != owner || !b.complete || !b.def.dropoff[(int)res]) continue;
                float d = EdgeDistance(x, z, b);
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }

        // ── Reachability ──────────────────────────────────────────────────
        // Walkable cells labelled by connected region (4-neighbour, which is exactly
        // what the no-corner-cutting pathfinder can traverse). Rebuilt lazily when a
        // node, a building or terrain changes. Lets gatherers skip spires sealed
        // inside a forest or across a chasm instead of searching the whole map.

        readonly int[] _region;
        bool _regionDirty = true;
        readonly Queue<int> _flood = new Queue<int>();

        public void MarkRegionsDirty() => _regionDirty = true;

        public int RegionOf(float x, float z)
        {
            EnsureRegions();
            int cx = (int)x, cz = (int)z;
            if (!InBounds(cx, cz)) return -1;
            int r = _region[cz * W + cx];
            if (r >= 0) return r;
            // Standing on a just-blocked cell: use a neighbour's region.
            for (int k = 0; k < 8; k++)
            {
                int nx = cx + (k % 3) - 1, nz = cz + (k / 3) - 1;
                if (InBounds(nx, nz) && _region[nz * W + nx] >= 0) return _region[nz * W + nx];
            }
            return -1;
        }

        void EnsureRegions()
        {
            if (!_regionDirty) return;
            _regionDirty = false;
            for (int i = 0; i < _region.Length; i++) _region[i] = -1;
            int label = 0;
            for (int c = 0; c < _region.Length; c++)
            {
                if (_region[c] >= 0 || !PassableCell(c)) continue;
                _region[c] = label; _flood.Clear(); _flood.Enqueue(c);
                while (_flood.Count > 0)
                {
                    int q = _flood.Dequeue(); int qx = q % W, qz = q / W;
                    if (qx + 1 < W  && _region[q + 1] < 0 && PassableCell(q + 1)) { _region[q + 1] = label; _flood.Enqueue(q + 1); }
                    if (qx > 0      && _region[q - 1] < 0 && PassableCell(q - 1)) { _region[q - 1] = label; _flood.Enqueue(q - 1); }
                    if (qz + 1 < H  && _region[q + W] < 0 && PassableCell(q + W)) { _region[q + W] = label; _flood.Enqueue(q + W); }
                    if (qz > 0      && _region[q - W] < 0 && PassableCell(q - W)) { _region[q - W] = label; _flood.Enqueue(q - W); }
                }
                label++;
            }
        }

        /// <summary>Can someone in <paramref name="region"/> stand next to this node? (region &lt; 0: any walkable neighbour.)</summary>
        public bool Reachable(Node n, int region)
        {
            EnsureRegions();
            int cx = n.cell % W, cz = n.cell / W;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                int nx = cx + dx, nz = cz + dz;
                if (!InBounds(nx, nz)) continue;
                int r = _region[nz * W + nx];
                if (r >= 0 && (region < 0 || r == region)) return true;
            }
            return false;
        }

        public bool Exposed(Node n) => Reachable(n, -1);

        public Node NearestNode(NodeKind kind, float x, float z, float maxDist, int exclude = 0, int region = int.MinValue, Player avoidFor = null)
        {
            Node best = null; float bd = maxDist * maxDist;
            if (region == int.MinValue) region = RegionOf(x, z);
            foreach (var n in nodes)
            {
                if (n.kind != kind || n.id == exclude || n.amount <= 0f) continue;
                if (avoidFor != null && avoidFor.avoid.Count > 0 && avoidFor.Avoided(n.x, n.z, tick)) continue;
                if (MathS.Dist2(n.x, n.z, x, z) >= bd || !Reachable(n, region)) continue;
                float d = MathS.Dist2(n.x, n.z, x, z);
                if (d < bd) { bd = d; best = n; }
            }
            return best;
        }

        public Node NearestNodeOfRes(Res res, float x, float z, float maxDist, int region = int.MinValue)
        {
            Node best = null; float bd = maxDist * maxDist;
            if (region == int.MinValue) region = RegionOf(x, z);
            foreach (var n in nodes)
            {
                if (n.def.res != res || n.amount <= 0f) continue;
                float d = MathS.Dist2(n.x, n.z, x, z);
                if (d >= bd || !Reachable(n, region)) continue;
                if (d < bd) { bd = d; best = n; }
            }
            return best;
        }

        public Building FreeFarm(int owner, float x, float z, float maxDist, int forUnit, int region = -1)
        {
            Building best = null; float bd = maxDist * maxDist;
            foreach (var b in buildings)
            {
                if (b.owner != owner || b.kind != BuildingKind.Farm || !b.complete) continue;
                if (region >= 0 && RegionOf(b.x, b.z) != region) continue;
                if (b.farmerId != -1 && b.farmerId != forUnit && GetUnit(b.farmerId) != null) continue;
                float d = MathS.Dist2(b.x, b.z, x, z);
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }

        // ── Events ────────────────────────────────────────────────────────

        public void Post(SimChannel ch, string text, int audience = -1, bool alert = false, float x = float.NaN, float z = float.NaN)
            => onEvent?.Invoke(new SimEvent { channel = ch, text = text, audience = audience, alert = alert, x = x, z = z });

        public void Fx(FxEvent e) { if (fx.Count < 4000) fx.Add(e); }

        public string NameOf(int owner) => P(owner)?.name ?? "Nature";
    }
}
