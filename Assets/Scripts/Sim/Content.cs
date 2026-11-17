using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── RULES ───────────────────────────────────────────────────────────
    /// Every match-tuning number in the game. Nothing else hardcodes balance:
    /// if a fight feels wrong, the fix is in this file.
    /// Rates are per SECOND unless the name says otherwise.
    /// </summary>
    public static class Rules
    {
        // ── Match ─────────────────────────────────────────────────────────
        public const float WinLandShare        = 0.80f;   // own this share of all land to win
        public const int   SpawnRadius         = 4;       // starting blob
        public const int   SpawnMinDistance    = 18;      // tiles between two starts
        public const float StartTroops         = 9000f;
        public const float StartWorkers        = 3000f;
        public const float StartGold           = 20000f;

        // ── Population ────────────────────────────────────────────────────
        public const float PopBase             = 60000f;
        public const float PopPerTilePow       = 1800f;   // × tiles^PopTileExp
        public const float PopTileExp          = 0.6f;
        public const float PopPerCityLevel     = 200000f;
        public const float BotPopMul           = 0.35f;   // bots are the map's small fry
        public const float GrowthBase          = 100f;    // per second
        public const float GrowthPow           = 0.7f;
        public const float GrowthScale         = 1.8f;    // per second: pop^GrowthPow × this
        public const float RebalancePerSecond  = 0.20f;   // how fast troops<->workers follows the slider
        public const float OverCapDecay        = 0.08f;   // per second, of the excess
        public const float DefaultTroopRatio   = 0.60f;
        public const float DefaultAttackRatio  = 0.30f;

        // ── Gold ──────────────────────────────────────────────────────────
        public const float GoldPerWorker       = 0.10f;   // per worker per second
        public const float GoldBase            = 150f;    // per second, so a crippled player can still act

        // ── Attacks ───────────────────────────────────────────────────────
        public const float ExpandRate          = 1.5f;    // tiles/s into unclaimed land, × (2 + sqrt(front))
        public const float ConquerRate         = 1.1f;    // tiles/s into a player, × (1 + sqrt(front)) × odds
        public const float OddsMin             = 0.10f;
        public const float OddsMax             = 2.50f;
        public const float DefenseFactor       = 0.85f;   // attacker loss per tile = base + defender density × this
        public const float DefenderLossPerTile = 1.00f;   // × defender density
        public const float RetreatLoss         = 0.25f;
        public const int   RemnantTiles        = 12;      // a player reduced to this is annexed outright
        public const float TraitorDefenseMul   = 0.50f;
        public const float FalloutCostMul      = 2.0f;
        public static readonly float[] TerrainSpeedCost   = { 99f, 1.0f, 1.5f, 2.2f, 99f };
        public static readonly float[] UnclaimedLoss      = { 0f, 14f, 20f, 30f, 0f };
        public static readonly float[] TerrainLossBase    = { 0f, 10f, 15f, 22f, 0f };
        public static readonly float[] TerrainDefenseMul  = { 0f, 1.0f, 1.3f, 1.7f, 0f };

        // ── Transports ────────────────────────────────────────────────────
        public const int   MaxTransports       = 3;
        public const float TransportSpeed      = 9f;      // tiles/s
        public const float TransportMinTroops  = 500f;

        // ── Structures ────────────────────────────────────────────────────
        public const float DefensePostRadius   = 12f;
        public const float DefensePostLossMul  = 4.0f;
        public const float DefensePostSpeedCost= 2.5f;
        public const float SamRange            = 22f;
        public const float SamCooldownSeconds  = 12f;
        public const float TradeIntervalSeconds= 18f;
        public const float TradeBaseGold       = 12000f;
        public const float TradeGoldPerTile    = 250f;
        public const float TradeShipSpeed      = 10f;

        // ── Missiles ──────────────────────────────────────────────────────
        public const float MissileSpeed        = 26f;     // tiles/s
        public const float MissileMinSeconds   = 2.5f;
        public const float NukeKillMul         = 1.0f;    // population lost per destroyed tile × density
        public const float FalloutDecay        = 4f;      // of 255, per second
        public const int   MirvMinWarheads     = 10;
        public const int   MirvMaxWarheads     = 60;
        public const int   MirvTilesPerWarhead = 45;
        public const float MirvWarheadSeconds  = 1.6f;

        // ── Tesseract ─────────────────────────────────────────────────────
        /// <summary>Chance that a match has a Tesseract at all. Rolled once per match.</summary>
        public const float TesseractSpawnChance = 0.36f;
        public const float TesseractMinSeconds  = 90f;
        public const float TesseractMaxSeconds  = 300f;
        public const float TesseractHoldSeconds = 40f;    // hold its tile this long to claim it

        // ── Diplomacy ─────────────────────────────────────────────────────
        public const float AllianceSeconds     = 300f;
        public const float AllianceWarnSeconds = 30f;
        public const float RequestSeconds      = 25f;
        public const float TraitorSeconds      = 45f;
        public const float DonateShare         = 0.10f;
    }

    /// <summary>
    /// ── CONTENT ─────────────────────────────────────────────────────────
    /// The five civilisations, the three maps, the structures and the missiles.
    /// Ids are stable keys (AI, settings and tests use them); display names are
    /// free to change.
    /// </summary>
    public static class Content
    {
        public static readonly List<CivDef>        Civs         = new List<CivDef>();
        public static readonly List<MapDef>        Maps         = new List<MapDef>();
        public static readonly List<DifficultyDef> Difficulties = new List<DifficultyDef>();
        static readonly StructureDef[] _structures = new StructureDef[5];
        static readonly MissileDef[]   _missiles   = new MissileDef[6];

        public static readonly string[] BotNames =
        {
            "Kuiper Drifters", "Oort Remnant", "Bunker Fleet", "Halo Colony", "Gravity Wardens", "Blue Space",
            "Bronze Age", "Natural Selection", "Far Listeners", "Red Coast", "Dust Nomads", "Lightsail Guild",
            "Curvature Cult", "Ring Miners", "Silent Station", "Comet Herders",
        };

        public static readonly int[] BotColours =
        {
            0x7A8C6A, 0x8C7A6A, 0x6A7A8C, 0x8C6A84, 0x6A8C88, 0x9A9070, 0x70809A, 0x9A7078,
            0x789A70, 0x8A78A0, 0xA08A78, 0x78A09A, 0x94846C, 0x6C9484, 0x846C94, 0x8E8E72,
        };

        static Content()
        {
            // ── Civilisations ─────────────────────────────────────────────
            Civs.Add(new CivDef {
                id = "trisolaris", displayName = "Tri-Solaris", emblem = "trisolaris", colour = new Rgb(0xE8502A),
                tagline = "A fleet that has already lost one home.",
                bonusName = "Fleet doctrine", bonusText = "-15% troops lost when attacking",
                attackLossMul = 0.85f });
            Civs.Add(new CivDef {
                id = "earth", displayName = "Earth", emblem = "earth", colour = new Rgb(0x3C8CFF),
                tagline = "Peace, kept by a finger on the switch.",
                bonusName = "Deterrence industry", bonusText = "-20% missile cost",
                missileCostMul = 0.80f });
            Civs.Add(new CivDef {
                id = "centauri", displayName = "Alpha Centauri", emblem = "centauri", colour = new Rgb(0xE6C229),
                tagline = "Settlers of the nearest light.",
                bonusName = "Home stars", bonusText = "+15% population cap",
                maxPopMul = 1.15f });
            Civs.Add(new CivDef {
                id = "pluckers", displayName = "Star-Pluckers", emblem = "pluckers", colour = new Rgb(0xA05CFF),
                tagline = "They mine suns the way others mine rock.",
                bonusName = "Stellar harvest", bonusText = "+20% gold from workers",
                goldMul = 1.20f });
            Civs.Add(new CivDef {
                id = "zero", displayName = "Zero.01", emblem = "zero", colour = new Rgb(0x2FE0B0),
                tagline = "Everything returns to the start.",
                bonusName = "Reset protocol", bonusText = "+15% defence (attackers lose more)",
                defenseMul = 1.15f });

            // ── Maps ──────────────────────────────────────────────────────
            Maps.Add(new MapDef {
                id = "black_domain", displayName = "Black Domain",
                description = "One huge slow-light region sealed off from the universe. A single landmass, few ways around a neighbour.",
                modifierName = "Reduced lightspeed", modifierText = "Attacks advance 25% slower, missiles and transports fly at half speed",
                attackSpeedMul = 0.75f, missileSpeedMul = 0.5f, transportSpeedMul = 0.5f, bots = 12,
                voidColour = new Rgb(0x020106), plainsColour = new Rgb(0x2A2440), highlandColour = new Rgb(0x1E1A32),
                mountainColour = new Rgb(0x3C3458), starColour = new Rgb(0x000000) });
            Maps.Add(new MapDef {
                id = "three_suns", displayName = "Three-Sun System",
                description = "Three stars and the debris rings around them, joined by thin bridges. The suns themselves are impassable.",
                modifierName = "Triple sunlight", modifierText = "+20% gold income for everyone",
                goldMul = 1.2f, bots = 10,
                voidColour = new Rgb(0x0A0408), plainsColour = new Rgb(0x5A3A26), highlandColour = new Rgb(0x6E4A2A),
                mountainColour = new Rgb(0x8A5A30), starColour = new Rgb(0xFFE08A) });
            Maps.Add(new MapDef {
                id = "pluto", displayName = "Pluto Surroundings",
                description = "Pluto, Charon and a scatter of Kuiper bodies. Islands everywhere: transports and ports matter.",
                modifierName = "Deep cold", modifierText = "-15% population growth for everyone",
                growthMul = 0.85f, bots = 10,
                voidColour = new Rgb(0x03060E), plainsColour = new Rgb(0x55606E), highlandColour = new Rgb(0x6E7884),
                mountainColour = new Rgb(0x9AA6B2), starColour = new Rgb(0xFFFFFF) });

            // ── Structures ────────────────────────────────────────────────
            _structures[(int)StructureKind.City] = new StructureDef {
                kind = StructureKind.City, displayName = "City", icon = "city",
                description = "+200K population cap per level",
                baseCost = 125000, maxCost = 1000000, costGrowth = 2f, buildSeconds = 8f, maxLevel = 5 };
            _structures[(int)StructureKind.Port] = new StructureDef {
                kind = StructureKind.Port, displayName = "Port", icon = "port",
                description = "Trade ships bring gold to both ends. Must touch the void",
                baseCost = 125000, maxCost = 1000000, costGrowth = 2f, buildSeconds = 8f, needsCoast = true, maxLevel = 3 };
            _structures[(int)StructureKind.DefensePost] = new StructureDef {
                kind = StructureKind.DefensePost, displayName = "Defense Post", icon = "post",
                description = "Attackers within 12 tiles lose 4x troops and advance slower",
                baseCost = 50000, maxCost = 250000, costGrowth = 1.5f, buildSeconds = 5f };
            _structures[(int)StructureKind.MissileSilo] = new StructureDef {
                kind = StructureKind.MissileSilo, displayName = "Missile Silo", icon = "silo",
                description = "Launches missiles anywhere on the map. Levels shorten the reload",
                baseCost = 1000000, maxCost = 1000000, costGrowth = 1f, buildSeconds = 12f, maxLevel = 3 };
            _structures[(int)StructureKind.SamLauncher] = new StructureDef {
                kind = StructureKind.SamLauncher, displayName = "SAM Launcher", icon = "sam",
                description = "Shoots down incoming missiles within 22 tiles. Cannot stop a MIRV",
                baseCost = 1500000, maxCost = 3000000, costGrowth = 1.5f, buildSeconds = 12f, maxLevel = 3 };

            // ── Missiles ──────────────────────────────────────────────────
            _missiles[(int)MissileKind.Nuclear] = new MissileDef {
                kind = MissileKind.Nuclear, displayName = "Nuclear Missile", description = "Small blast. Cheap, easy to intercept",
                cost = 750000, innerRadius = 5f, outerRadius = 9f, samHitChance = 0.75f, siloCooldownSeconds = 8f };
            _missiles[(int)MissileKind.Hydrogen] = new MissileDef {
                kind = MissileKind.Hydrogen, displayName = "Hydrogen Missile", description = "Large blast that guts a region",
                cost = 5000000, innerRadius = 11f, outerRadius = 17f, samHitChance = 0.60f, siloCooldownSeconds = 12f };
            _missiles[(int)MissileKind.Thermonuclear] = new MissileDef {
                kind = MissileKind.Thermonuclear, displayName = "Thermonuclear Missile", description = "Multi-stage warhead. Erases a small nation",
                cost = 12000000, innerRadius = 17f, outerRadius = 25f, samHitChance = 0.45f, siloCooldownSeconds = 20f };
            _missiles[(int)MissileKind.Mirv] = new MissileDef {
                kind = MissileKind.Mirv, displayName = "MIRV", description = "Splits into warheads across the whole target nation. Cannot be intercepted",
                cost = 25000000, innerRadius = 0f, outerRadius = 0f, samHitChance = 0f, siloCooldownSeconds = 30f };
            _missiles[(int)MissileKind.Dimensional] = new MissileDef {
                kind = MissileKind.Dimensional, displayName = "Dimensional Strike", description = "Tesseract only. Arrives instantly, cannot be intercepted",
                cost = 0, innerRadius = 19f, outerRadius = 27f, samHitChance = 0f, siloCooldownSeconds = 0f, needsSilo = false, listed = false };
            _missiles[(int)MissileKind.MirvWarhead] = new MissileDef {
                kind = MissileKind.MirvWarhead, displayName = "MIRV Warhead", description = "",
                cost = 0, innerRadius = 3f, outerRadius = 5.5f, samHitChance = 0f, siloCooldownSeconds = 0f, needsSilo = false, listed = false };

            // ── Difficulty ────────────────────────────────────────────────
            Difficulties.Add(new DifficultyDef { level = Difficulty.Easy, displayName = "Stable Era",
                description = "Rival civilisations earn 25% less and think slowly.", aiIncomeMul = 0.75f, aiDecisionSeconds = 4f, aiAggression = 0.30f });
            Difficulties.Add(new DifficultyDef { level = Difficulty.Normal, displayName = "Deterrence Era",
                description = "Even terms. Rivals expand, build silos and punish weakness.", aiIncomeMul = 1f, aiDecisionSeconds = 2.5f, aiAggression = 0.55f });
            Difficulties.Add(new DifficultyDef { level = Difficulty.Hard, displayName = "Chaotic Era",
                description = "Rivals earn 25% more, decide fast and strike first.", aiIncomeMul = 1.25f, aiDecisionSeconds = 1.5f, aiAggression = 0.80f });
        }

        public static void Warm() { }

        public static CivDef Civ(string id)
        {
            for (int i = 0; i < Civs.Count; i++) if (Civs[i].id == id) return Civs[i];
            return null;
        }

        public static MapDef Map(string id)
        {
            for (int i = 0; i < Maps.Count; i++) if (Maps[i].id == id) return Maps[i];
            return null;
        }

        public static DifficultyDef DifficultyOf(Difficulty d)
        {
            for (int i = 0; i < Difficulties.Count; i++) if (Difficulties[i].level == d) return Difficulties[i];
            return Difficulties[1];
        }

        public static StructureDef Structure(StructureKind k) => _structures[(int)k];
        public static MissileDef   Missile(MissileKind k)     => _missiles[(int)k];

        public static readonly StructureKind[] StructureKinds =
            { StructureKind.City, StructureKind.Port, StructureKind.DefensePost, StructureKind.MissileSilo, StructureKind.SamLauncher };

        public static readonly MissileKind[] SiloMissiles =
            { MissileKind.Nuclear, MissileKind.Hydrogen, MissileKind.Thermonuclear, MissileKind.Mirv };
    }
}
