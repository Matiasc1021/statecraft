using System;
using System.Collections.Generic;

namespace Deterrence.Sim
{
    // ── State objects ─────────────────────────────────────────────────────
    // Plain data. Systems (PopulationSystem, CombatSystem, ...) mutate them;
    // nothing in here changes the world on its own.

    public sealed class Player
    {
        public int        id;
        public string     name;
        public CivDef     civ;          // null for bots
        public PlayerKind kind;
        public Rgb        colour;
        public bool       alive = true;
        public int        eliminatedBy = -1;

        public double troops, workers, gold;
        public float  troopRatio  = Rules.DefaultTroopRatio;    // share of population kept as troops
        public float  attackRatio = Rules.DefaultAttackRatio;   // share of troops sent per attack

        public int    tiles;
        public long   sumX, sumY;                               // for the name label's centroid
        public int    spawnTile = -1;
        public readonly HashSet<int> border = new HashSet<int>();

        public int    traitorUntilTick;
        public int    dimensionalCharges;
        public float  incomeMul = 1f;                           // difficulty, AI only

        // Display (rebuilt every tick by PopulationSystem)
        public double maxPop, goldPerSecond, growthPerSecond;

        // AI
        public float[] relation;                                // -100 hostile .. +100 friendly, indexed by player id
        public int     nextAiTick;
        public int     lastAttackedBy = -1;
        public int     lastAttackedTick = -99999;

        // Stats for the end screen
        public int    tilesConquered, tilesLost, missilesLaunched, missilesIntercepted, peakTiles;
        public double goldEarned;

        public bool   IsHuman => kind == PlayerKind.Human;
        public bool   IsBot   => kind == PlayerKind.Bot;
        public double Population => troops + workers;

        public float AttackLossMul  => civ != null ? civ.attackLossMul  : 1f;
        public float DefenseMul     => civ != null ? civ.defenseMul     : 1f;
        public float GoldMul        => civ != null ? civ.goldMul        : 1f;
        public float MaxPopMul      => civ != null ? civ.maxPopMul      : 1f;
        public float GrowthMul      => civ != null ? civ.growthMul      : 1f;
        public float MissileCostMul => civ != null ? civ.missileCostMul : 1f;
        public float BuildCostMul   => civ != null ? civ.buildCostMul   : 1f;
    }

    public sealed class Structure
    {
        public int           id;
        public StructureKind kind;
        public int           owner;
        public int           tile;
        public int           level;              // 0 while the first level is under construction
        public int           buildTicksLeft;     // > 0 while a level is being added
        public int           readyTick;          // silo / SAM reload
        public int           nextTradeTick;      // ports
        public bool Active => level > 0;
    }

    public sealed class Attack
    {
        public int    id, attacker, target;      // target 0 = unclaimed land
        public double troops;
        public bool   retreating;
        public int    conquered;
        public float  carry;                     // fractional tile budget carried between ticks
        public int    reseedTick;
        public readonly TileHeap front = new TileHeap();
    }

    public sealed class Transport
    {
        public int       id, owner, target, destTile;
        public double    troops;
        public List<int> path;                   // void tiles from launch to landing
        public float     progress;               // tiles travelled
    }

    public sealed class Missile
    {
        public int         id, owner, fromTile, targetTile, targetPlayer;
        public MissileKind kind;
        public int         startTick, arriveTick;
        public readonly List<int> samTried = new List<int>();
    }

    public sealed class TradeShip
    {
        public int   fromTile, toTile, startTick, arriveTick;
        public float gold;
    }

    /// <summary>A detonation the view should draw. Drained by the view; the sim never reads it back.</summary>
    public struct Blast { public int tile; public float radius; public MissileKind kind; }

    public sealed class AllyRequest { public int from, to, expireTick; }

    public sealed class TesseractState
    {
        public bool inMatch;        // rolled once per match against Rules.TesseractSpawnChance
        public bool present;        // on the map right now
        public bool claimed;
        public int  spawnTick;
        public int  tile = -1;
        public int  holder;         // player currently holding the tile
        public int  holdTicks;
        public int  claimedBy;
    }

    public enum Phase { Spawn, Playing, Over }

    /// <summary>
    /// ── WORLD ───────────────────────────────────────────────────────────
    /// The whole match as data: the tile grid (terrain, owner, fallout), the
    /// players and everything in flight. It has no engine types, so the entire
    /// Sim folder compiles and runs under plain Mono — that is how the balance
    /// tests run without opening Unity.
    ///
    /// World only offers primitives that keep its own bookkeeping consistent
    /// (SetOwner maintains tile counts, centroids and border sets). Rules live in
    /// the systems.
    /// </summary>
    public sealed class World
    {
        public const int TicksPerSecond = 10;
        public const float Dt = 1f / TicksPerSecond;

        public readonly MapDef        map;
        public readonly DifficultyDef difficulty;
        public readonly Rng           rng;
        public readonly int           W, H;
        public readonly Terrain[]     terrain;
        public readonly short[]       owner;        // 0 = nobody
        public readonly byte[]        fallout;      // 0..255
        public readonly bool[]        isBorder;
        public int                    landTiles;

        public readonly List<Player>     players    = new List<Player> { null };   // index = id, 0 unused
        public readonly List<Structure>  structures = new List<Structure>();
        public readonly Dictionary<int, Structure> structureAt = new Dictionary<int, Structure>();
        public readonly List<Attack>     attacks    = new List<Attack>();
        public readonly List<Transport>  transports = new List<Transport>();
        public readonly List<Missile>    missiles   = new List<Missile>();
        public readonly List<TradeShip>  tradeShips = new List<TradeShip>();
        public readonly List<AllyRequest> requests  = new List<AllyRequest>();
        public readonly List<int>        falloutTiles = new List<int>();
        public readonly TesseractState   tesseract  = new TesseractState();
        public int[,]                    allyUntil;                                 // tick an alliance ends, 0 = none

        public Phase phase = Phase.Spawn;
        public int   tick;
        public int   humanId = -1;
        public int   winnerId = -1;
        public string endReason = "";
        int _nextId = 1;

        // View hand-off
        public readonly List<int>   dirtyTiles = new List<int>();
        readonly bool[]             _dirty;
        public readonly List<Blast> blasts = new List<Blast>();
        public Action<SimEvent>     onEvent;

        public static readonly int[] DX = { 1, -1, 0, 0 };
        public static readonly int[] DY = { 0, 0, 1, -1 };

        public World(MapDef map, int seed, DifficultyDef difficulty)
        {
            this.map = map; this.difficulty = difficulty;
            rng = new Rng(seed);
            W = map.width; H = map.height;
            terrain  = MapGen.Generate(map, seed);
            owner    = new short[W * H];
            fallout  = new byte[W * H];
            isBorder = new bool[W * H];
            _dirty   = new bool[W * H];
            for (int i = 0; i < terrain.Length; i++) if (MapGen.IsLand(terrain[i])) landTiles++;

            tesseract.inMatch = rng.Chance(Rules.TesseractSpawnChance);
            if (tesseract.inMatch)
                tesseract.spawnTick = (int)(rng.Range(Rules.TesseractMinSeconds, Rules.TesseractMaxSeconds) * TicksPerSecond);
        }

        // ── Geometry ──────────────────────────────────────────────────────

        public int  NextId() => _nextId++;
        public int  X(int t) => t % W;
        public int  Y(int t) => t / W;
        public int  Idx(int x, int y) => y * W + x;
        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
        public bool IsLand(int t) => MapGen.IsLand(terrain[t]);
        public float Seconds => tick * Dt;
        public static int Ticks(float seconds) => Math.Max(1, (int)Math.Round(seconds * TicksPerSecond));

        public float Dist(int a, int b)
        {
            float dx = a % W - b % W, dy = a / W - b / W;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>Land that touches the void: where ports go and transports land.</summary>
        public bool IsCoast(int t)
        {
            if (!IsLand(t)) return false;
            int x = t % W, y = t / W;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + DX[d], ny = y + DY[d];
                if (InBounds(nx, ny) && terrain[ny * W + nx] == Terrain.Void) return true;
            }
            return false;
        }

        // ── Players ───────────────────────────────────────────────────────

        public Player AddPlayer(string name, CivDef civ, PlayerKind kind, Rgb colour)
        {
            var p = new Player { id = players.Count, name = name, civ = civ, kind = kind, colour = colour };
            players.Add(p);
            if (kind == PlayerKind.Human) humanId = p.id;
            if (kind == PlayerKind.Nation) p.incomeMul = difficulty.aiIncomeMul;
            return p;
        }

        public Player P(int id) => id > 0 && id < players.Count ? players[id] : null;
        public Player Human => P(humanId);

        /// <summary>Call once every player is added: sizes the per-player tables.</summary>
        public void SealPlayers()
        {
            int n = players.Count;
            allyUntil = new int[n, n];
            for (int i = 1; i < n; i++) players[i].relation = new float[n];
        }

        public bool Allied(int a, int b)
            => a > 0 && b > 0 && a != b && allyUntil != null && allyUntil[a, b] > tick;

        public bool IsTraitor(Player p) => p != null && p.traitorUntilTick > tick;

        // ── Ownership ─────────────────────────────────────────────────────

        /// <summary>The only way a tile changes hands. Keeps counts, centroids, border sets and the view in step.</summary>
        public void SetOwner(int t, int newOwner)
        {
            int old = owner[t];
            if (old == newOwner) return;
            int x = t % W, y = t / W;
            if (old > 0)
            {
                var po = players[old];
                po.tiles--; po.sumX -= x; po.sumY -= y;
                po.border.Remove(t);
            }
            owner[t] = (short)newOwner;
            if (newOwner > 0)
            {
                var pn = players[newOwner];
                pn.tiles++; pn.sumX += x; pn.sumY += y;
                if (pn.tiles > pn.peakTiles) pn.peakTiles = pn.tiles;
            }
            RefreshBorder(t);
            for (int d = 0; d < 4; d++)
            {
                int nx = x + DX[d], ny = y + DY[d];
                if (InBounds(nx, ny)) RefreshBorder(ny * W + nx);
            }
        }

        void RefreshBorder(int t)
        {
            int o = owner[t];
            bool b = false;
            if (o > 0)
            {
                int x = t % W, y = t / W;
                for (int d = 0; d < 4 && !b; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    if (!InBounds(nx, ny) || owner[ny * W + nx] != o) b = true;
                }
                if (b) players[o].border.Add(t); else players[o].border.Remove(t);
            }
            isBorder[t] = b;
            MarkDirty(t);
        }

        public void MarkDirty(int t)
        {
            if (_dirty[t]) return;
            _dirty[t] = true;
            dirtyTiles.Add(t);
        }

        /// <summary>The view calls this after repainting the tiles in <see cref="dirtyTiles"/>.</summary>
        public void ClearDirty()
        {
            for (int i = 0; i < dirtyTiles.Count; i++) _dirty[dirtyTiles[i]] = false;
            dirtyTiles.Clear();
        }

        // ── Spawning ──────────────────────────────────────────────────────

        public bool CanSpawnAt(int t, int ignorePlayer = -1)
        {
            if (t < 0 || t >= terrain.Length || !IsLand(t)) return false;
            for (int i = 1; i < players.Count; i++)
            {
                var p = players[i];
                if (p.id == ignorePlayer || p.spawnTile < 0) continue;
                if (Dist(t, p.spawnTile) < Rules.SpawnMinDistance) return false;
            }
            return true;
        }

        /// <summary>Scatter every player who has no start yet, keeping them far apart (best of several random tries each).</summary>
        public void PlaceRemainingSpawns(int skipId = -1)
        {
            for (int i = 1; i < players.Count; i++)
            {
                var p = players[i];
                if (p.spawnTile >= 0 || p.id == skipId) continue;
                int best = -1; float bestScore = -1f;
                int samples = p.IsBot ? 30 : 90;       // nations get the roomier starts
                for (int s = 0; s < samples; s++)
                {
                    int t = rng.Range(0, terrain.Length);
                    if (!IsLand(t)) continue;
                    float nearest = 1e9f;
                    for (int j = 1; j < players.Count; j++)
                    {
                        var q = players[j];
                        if (q.spawnTile < 0 || q == p) continue;
                        float d = Dist(t, q.spawnTile);
                        if (d < nearest) nearest = d;
                    }
                    if (nearest > bestScore) { bestScore = nearest; best = t; }
                }
                if (best < 0 || bestScore < Rules.SpawnMinDistance * 0.6f) { p.alive = false; continue; }   // map is full
                p.spawnTile = best;
            }
        }

        /// <summary>Hand out the starting blobs and start the clock.</summary>
        public void Begin()
        {
            PlaceRemainingSpawns();
            for (int i = 1; i < players.Count; i++)
            {
                var p = players[i];
                if (!p.alive || p.spawnTile < 0) continue;
                int cx = X(p.spawnTile), cy = Y(p.spawnTile), r = Rules.SpawnRadius;
                for (int y = cy - r; y <= cy + r; y++)
                    for (int x = cx - r; x <= cx + r; x++)
                    {
                        if (!InBounds(x, y)) continue;
                        int t = Idx(x, y);
                        if (!IsLand(t) || owner[t] != 0) continue;
                        if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r + 1) continue;
                        SetOwner(t, p.id);
                    }
                float scale = p.IsBot ? 0.5f : 1f;
                p.troops  = Rules.StartTroops * scale;
                p.workers = Rules.StartWorkers * scale;
                p.gold    = Rules.StartGold * scale;
                p.troopRatio = p.IsHuman ? Rules.DefaultTroopRatio : 0.65f;
                p.nextAiTick = rng.Range(5, 40);
            }
            phase = Phase.Playing;
            Log(SimChannel.System, "Deterrence begins. Left click to attack, right click for orders.", -1);
        }

        // ── Feed ──────────────────────────────────────────────────────────

        public void Log(SimChannel channel, string text, int audience = -1, bool alert = false)
        {
            if (onEvent != null) onEvent(new SimEvent { channel = channel, text = text, audience = audience, alert = alert });
        }

        /// <summary>Remove a structure entirely (blast, or a captured defense post).</summary>
        public void RemoveStructure(Structure s)
        {
            structures.Remove(s);
            Structure at;
            if (structureAt.TryGetValue(s.tile, out at) && at == s) structureAt.Remove(s.tile);
            MarkDirty(s.tile);
        }

        public int StructureLevels(int playerId, StructureKind kind)
        {
            int n = 0;
            for (int i = 0; i < structures.Count; i++)
                if (structures[i].owner == playerId && structures[i].kind == kind) n += Math.Max(1, structures[i].level + (structures[i].buildTicksLeft > 0 && structures[i].level > 0 ? 1 : 0));
            return n;
        }

        public int ActiveLevels(int playerId, StructureKind kind)
        {
            int n = 0;
            for (int i = 0; i < structures.Count; i++)
                if (structures[i].owner == playerId && structures[i].kind == kind) n += structures[i].level;
            return n;
        }
    }
}
