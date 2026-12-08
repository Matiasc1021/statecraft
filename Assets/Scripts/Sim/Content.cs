using System.Collections.Generic;

namespace Deterrence.Sim
{
    /// <summary>
    /// ── RULES ───────────────────────────────────────────────────────────
    /// Every match-tuning number that is not part of a unit, building or tech
    /// definition. Rates are per SECOND unless the name says otherwise. Distances
    /// are in map cells (1 cell = 1 world metre).
    /// </summary>
    public static class Rules
    {
        // ── Match ─────────────────────────────────────────────────────────
        public static readonly Cost StartStock   = new Cost(200f, 200f, 100f, 200f);
        public const int   StartDrones           = 3;
        public const int   MaxPopulation         = 200;
        public const float StartRingShare        = 0.36f;   // starts sit on a circle of this share of the map
        public const int   DefaultRivals         = 3;

        // ── Economy ───────────────────────────────────────────────────────
        /// <summary>Base gather rate per drone, indexed by Res. Farms use FarmRate.</summary>
        public static readonly float[] GatherRate = { 0.70f, 0.75f, 0.70f, 0.62f };
        public const float FarmRate              = 0.62f;
        public const float FarmBio               = 250f;
        public const float HydroponicsFarmBonus  = 100f;
        public const float CarryCapacity         = 10f;
        public const float CargoFramesCarry      = 4f;
        public const float GatherTechMul         = 1.15f;
        public const float OverclockMul          = 1.10f;
        public const float BuilderReach          = 0.9f;    // how close to a footprint a drone must stand to build
        public const float ReGatherRadius        = 14f;     // a drone whose node runs dry looks this far for another
        public const int   QueueLength           = 5;

        // ── Combat ────────────────────────────────────────────────────────
        public const float WeaponsBonus          = 1f;      // per Weapons tech
        public const float PlatingBonus          = 1f;      // per Plating tech
        public const float AcquireInterval       = 0.5f;
        public const float BuildingAcquireRange  = 1f;      // buildings use their own range; this pads it
        public const float ProjectileSpeed       = 22f;     // view only; the sim resolves hits after Distance/ProjectileSpeed
        public const float RetaliateRange        = 9f;      // idle units answer attacks from this far
        public const float GuardLeash            = 14f;     // auto-acquired chases stop this far from where they started

        // ── Missiles ──────────────────────────────────────────────────────
        public const float MissileSpeed          = 24f;
        public const float MissileMinSeconds     = 3f;
        public const float InterceptRange        = 11f;     // turrets this close to the impact point get a shot
        public const int   MaxSilos              = 2;

        // ── Tesseract ─────────────────────────────────────────────────────
        /// <summary>Chance that a match has a Tesseract at all. Rolled once per match.</summary>
        public const float TesseractSpawnChance  = 0.36f;
        public const float TesseractMinSeconds   = 240f;
        public const float TesseractMaxSeconds   = 420f;
        public const float TesseractHoldSeconds  = 20f;     // stand next to it, uncontested, this long
        public const float TesseractRadius       = 4f;

        // ── Commodity market (Exchange) ──────────────────────────────────
        // Bio, Alloy and Energy trade against Exotic Matter, the game's gold.
        // price = base × clamp(1 + pressure, MinPressureMul, MaxPressureMul);
        // a trade of q units adds ±q / depth to pressure, which decays each second.
        /// <summary>Fair price in Exotic per unit, indexed by Res (Exotic itself unused).</summary>
        public static readonly float[] MarketBasePrice = { 1.0f, 1.0f, 1.3f, 1f };
        /// <summary>Units that move a price by 100%. Thin markets move more per trade.</summary>
        public static readonly float[] MarketDepth     = { 900f, 1200f, 600f, 1f };
        public const float MarketLot             = 100f;    // one button press buys or sells this much
        public const float MarketSpread          = 0.08f;   // cut lost on every trade, each way
        public const float MarketReversion       = 0.12f;   // share of pressure that decays per second
        public const float MarketNoise           = 0.004f;  // random drift per second, keeps prices alive
        public const float MinPressureMul        = 0.25f;
        public const float MaxPressureMul        = 4.0f;
        public const int   MarketHistory         = 180;     // samples kept for the price chart (one per second)

        // ── Espionage (Directorate) ──────────────────────────────────────
        //   success  = base + (skill-50)×SkillWeight + cover/100×CoverSuccess − security×SecurityWeight
        //   detected = base + security×SecurityDetect − cover/100×CoverStealth
        // Rolled independently, both clamped. A blown op (failed AND detected) may burn the agent.
        public static readonly Cost AgentCost    = new Cost(0, 0, 50, 100);
        public const float AgentSeconds          = 30f;
        public const int   MaxAgents             = 3;
        public const float AgentStartCover       = 100f;
        public const float SkillWeight           = 0.006f;
        public const float CoverSuccessWeight    = 0.15f;
        public const float SecurityWeight        = 0.004f;
        public const float SecurityDetectWeight  = 0.003f;
        public const float CoverStealthWeight    = 0.25f;
        public const float BurnChanceOnBlown     = 0.45f;
        public const float SecurityPerDirectorate = 20f;
        public const float SecurityPerTurret     = 4f;
        public const float TurretSecurityCap     = 20f;
        public const float SweepSecurity         = 25f;
        public const float SweepSeconds          = 180f;
        public const float SweepCatchChance      = 0.35f;
        public const float StealShare            = 0.30f;   // of the target's Exotic
        public const float StealMax              = 250f;
        public const float SabotageSeconds       = 60f;
        public const float MarketShock           = -0.25f;
        public const float DisinfoSeconds        = 120f;
        public const float DisinfoBias           = 0.45f;   // their estimates of you are off by this share

        // ── Intel ─────────────────────────────────────────────────────────
        // How wrong your picture of a rival is grows with the age of your last look.
        public const float IntelBaseError        = 0.10f;
        public const float IntelErrorPerSecond   = 0.004f;
        public const float IntelMaxError         = 0.60f;
        public const float IntelScoutRange       = 12f;     // a unit this close to a rival building refreshes intel on them
    }

    /// <summary>
    /// ── CONTENT ─────────────────────────────────────────────────────────
    /// The five civilisations, the three maps, every unit, building, tech, Era
    /// and missile. Ids are stable keys; display names are free to change.
    /// </summary>
    public static class Content
    {
        public static readonly List<CivDef>        Civs         = new List<CivDef>();
        public static readonly List<MapDef>        Maps         = new List<MapDef>();
        public static readonly List<DifficultyDef> Difficulties = new List<DifficultyDef>();

        public static readonly UnitDef[]     Units     = new UnitDef[8];
        public static readonly BuildingDef[] Buildings = new BuildingDef[15];
        public static readonly OpDef[]       Ops       = new OpDef[6];
        public static readonly NodeDef[]     Nodes     = new NodeDef[4];
        public static readonly TechDef[]     Techs     = new TechDef[9];
        public static readonly EraDef[]      Eras      = new EraDef[4];
        public static readonly MissileDef[]  Missiles  = new MissileDef[4];

        public static readonly string[] ResNames = { "Biomass", "Alloy", "Energy", "Exotic Matter" };
        public static readonly string[] ResShort = { "Bio", "Alloy", "Energy", "Exotic" };
        public static readonly string[] ClassNames = { "Worker", "Infantry", "Ranged", "Mech", "Siege", "Building" };

        static Content()
        {
            // ── Civilisations ─────────────────────────────────────────────
            Civs.Add(new CivDef {
                id = "trisolaris", displayName = "Tri-Solaris", emblem = "trisolaris", colour = new Rgb(0xE8502A),
                tagline = "A fleet that has already lost one home.",
                bonusName = "Fleet doctrine", bonusText = "Military units have +15% HP",
                militaryHpMul = 1.15f });
            Civs.Add(new CivDef {
                id = "earth", displayName = "Earth", emblem = "earth", colour = new Rgb(0x3C8CFF),
                tagline = "Peace, kept by a finger on the switch.",
                bonusName = "Deterrence industry", bonusText = "Missiles cost 25% less",
                missileCostMul = 0.75f });
            Civs.Add(new CivDef {
                id = "centauri", displayName = "Alpha Centauri", emblem = "centauri", colour = new Rgb(0xE6C229),
                tagline = "Settlers of the nearest light.",
                bonusName = "Home stars", bonusText = "Habitats house 7 instead of 5",
                housingMul = 1.4f });
            Civs.Add(new CivDef {
                id = "pluckers", displayName = "Star-Pluckers", emblem = "pluckers", colour = new Rgb(0xA05CFF),
                tagline = "They mine suns the way others mine rock.",
                bonusName = "Stellar harvest", bonusText = "Drones gather Energy 20% faster",
                energyGatherMul = 1.2f });
            Civs.Add(new CivDef {
                id = "zero", displayName = "Zero.01", emblem = "zero", colour = new Rgb(0x2FE0B0),
                tagline = "Everything returns to the start.",
                bonusName = "Reset protocol", bonusText = "Buildings have +25% HP",
                buildingHpMul = 1.25f });

            // ── Maps ──────────────────────────────────────────────────────
            Maps.Add(new MapDef {
                id = "black_domain", displayName = "Black Domain",
                description = "An obsidian shelf around a sealed region of slow light. The event horizon at the centre swallows anything that walks in.",
                modifierName = "Reduced lightspeed", modifierText = "Missiles fly at half speed; ranged units lose 1 range",
                missileSpeedMul = 0.5f, rangedRangeAdd = -1f });
            Maps.Add(new MapDef {
                id = "three_suns", displayName = "Three-Sun System",
                description = "Scorched plates between three plasma wells. Energy veins ring every well; the wells themselves are impassable.",
                modifierName = "Triple sunlight", modifierText = "+20% Energy gathering for everyone",
                gatherMul = new[] { 1f, 1f, 1.2f, 1f } });
            Maps.Add(new MapDef {
                id = "pluto", displayName = "Pluto Surroundings",
                description = "Nitrogen ice cut by crevasses into plateaus joined by narrow ice bridges. Exotic matter lies thick under the frost.",
                modifierName = "Deep cold", modifierText = "-15% Biomass gathering; Exotic deposits hold 50% more",
                gatherMul = new[] { 0.85f, 1f, 1f, 1f }, exoticAmountMul = 1.5f });

            // ── Resource nodes ────────────────────────────────────────────
            Nodes[(int)NodeKind.AlloySpire]    = new NodeDef { kind = NodeKind.AlloySpire,    displayName = "Alloy Spire",    res = Res.Alloy,  amount = 100f, radius = 0.5f };
            Nodes[(int)NodeKind.BioBloom]      = new NodeDef { kind = NodeKind.BioBloom,      displayName = "Bio Bloom",      res = Res.Bio,    amount = 125f, radius = 0.6f };
            Nodes[(int)NodeKind.EnergyVein]    = new NodeDef { kind = NodeKind.EnergyVein,    displayName = "Energy Vein",    res = Res.Energy, amount = 800f, radius = 0.6f };
            Nodes[(int)NodeKind.ExoticCluster] = new NodeDef { kind = NodeKind.ExoticCluster, displayName = "Exotic Cluster", res = Res.Exotic, amount = 350f, radius = 0.6f };

            // ── Units ─────────────────────────────────────────────────────
            U(UnitKind.Drone, "Drone", "Gathers, builds and repairs. Cheap and fragile.", "Q",
              ArmorClass.Worker, new Cost(50, 0, 0, 0), 15f, Era.Colony, BuildingKind.Nexus,
              hp: 25, atk: 3, armor: 0, range: 0.6f, cd: 2f, sight: 5f, speed: 2.4f, radius: 0.35f);
            U(UnitKind.Scout, "Scout Skiff", "Fast hover-scout. Finds resources and rivals.", "W",
              ArmorClass.Mech, new Cost(80, 0, 0, 0), 22f, Era.Expansion, BuildingKind.MechBay,
              hp: 45, atk: 3, armor: 0, range: 0.7f, cd: 2f, sight: 10f, speed: 4.4f, radius: 0.5f);
            U(UnitKind.Trooper, "Trooper", "Line infantry. Good against Lancers and buildings.", "Q",
              ArmorClass.Infantry, new Cost(60, 0, 20, 0), 18f, Era.Colony, BuildingKind.Barracks,
              hp: 45, atk: 5, armor: 1, range: 0.7f, cd: 2f, sight: 5f, speed: 2.2f, radius: 0.4f)
              .bonus[(int)ArmorClass.Building] = 3f;
            U(UnitKind.Lancer, "Lancer", "Cheap anti-mech infantry. Counters Striders.", "W",
              ArmorClass.Infantry, new Cost(35, 25, 0, 0), 15f, Era.Expansion, BuildingKind.Barracks,
              hp: 45, atk: 3, armor: 0, range: 0.8f, cd: 3f, sight: 5f, speed: 2.2f, radius: 0.4f)
              .bonus[(int)ArmorClass.Mech] = 12f;
            var mk = U(UnitKind.Marksman, "Marksman", "Ranged rifle. Outranges and shreds infantry.", "Q",
              ArmorClass.Ranged, new Cost(0, 25, 45, 0), 20f, Era.Expansion, BuildingKind.Range,
              hp: 30, atk: 4, armor: 0, range: 5f, cd: 2f, sight: 7f, speed: 2.2f, radius: 0.4f);
            mk.ranged = true; mk.bonus[(int)ArmorClass.Infantry] = 2f;
            var ic = U(UnitKind.Interceptor, "Interceptor", "Flechette skirmisher. Counters Marksmen.", "W",
              ArmorClass.Ranged, new Cost(25, 35, 0, 0), 18f, Era.Expansion, BuildingKind.Range,
              hp: 30, atk: 2, armor: 1, range: 4.5f, cd: 3f, sight: 6f, speed: 2.2f, radius: 0.4f);
            ic.ranged = true; ic.bonus[(int)ArmorClass.Ranged] = 4f;
            U(UnitKind.Strider, "Strider", "Fast assault walker. Runs down ranged units and siege.", "Q",
              ArmorClass.Mech, new Cost(60, 0, 75, 0), 22f, Era.Expansion, BuildingKind.MechBay,
              hp: 100, atk: 8, armor: 2, range: 0.9f, cd: 1.9f, sight: 6f, speed: 3.4f, radius: 0.55f)
              .bonus[(int)ArmorClass.Ranged] = 4f;
            var br = U(UnitKind.Breaker, "Breaker", "Arc-cannon siege crawler. Wrecks buildings and blobs.", "Q",
              ArmorClass.Siege, new Cost(0, 160, 135, 0), 30f, Era.Industrial, BuildingKind.Foundry,
              hp: 60, atk: 30, armor: 0, range: 7f, cd: 6f, sight: 8f, speed: 1.6f, radius: 0.75f);
            br.ranged = true; br.splash = 1.5f; br.bonus[(int)ArmorClass.Building] = 60f; br.bonus[(int)ArmorClass.Siege] = 10f;
            Units[(int)UnitKind.Strider].bonus[(int)ArmorClass.Siege] = 10f;

            // ── Buildings ─────────────────────────────────────────────────
            var nexus = B(BuildingKind.Nexus, "Command Nexus", "Trains Drones, takes every resource, researches the next Era.", "C",
              new Cost(0, 275, 0, 100), 120f, Era.Colony, 4, hp: 2400, armor: 3);
            nexus.housing = 5; nexus.attack = 5; nexus.range = 6f; nexus.cooldown = 2f; nexus.sight = 10f;
            for (int i = 0; i < 4; i++) nexus.dropoff[i] = true;
            B(BuildingKind.Habitat, "Habitat", "Houses 5 population.", "E",
              new Cost(0, 30, 0, 0), 20f, Era.Colony, 2, hp: 550, armor: 1).housing = 5;
            B(BuildingKind.Refinery, "Alloy Refinery", "Drop-off for Alloy. Researches Cutting Lasers.", "A",
              new Cost(0, 100, 0, 0), 25f, Era.Colony, 3, hp: 1000, armor: 1).dropoff[(int)Res.Alloy] = true;
            var ex = B(BuildingKind.Extractor, "Extractor Hub", "Drop-off for Energy and Exotic Matter. Researches Deep Drills.", "S",
              new Cost(0, 100, 0, 0), 25f, Era.Colony, 3, hp: 1000, armor: 1);
            ex.dropoff[(int)Res.Energy] = true; ex.dropoff[(int)Res.Exotic] = true;
            B(BuildingKind.BioDome, "Bio Dome", "Drop-off for Biomass. Unlocks Farms.", "D",
              new Cost(0, 100, 0, 0), 30f, Era.Colony, 3, hp: 1000, armor: 1).dropoff[(int)Res.Bio] = true;
            var farm = B(BuildingKind.Farm, "Hydro Farm", "A renewable Biomass field worked by one Drone. Walkable.", "F",
              new Cost(0, 60, 0, 0), 15f, Era.Colony, 3, hp: 480, armor: 0);
            farm.blocks = false; farm.requires = BuildingKind.BioDome;
            B(BuildingKind.Barracks, "Barracks", "Trains Troopers and Lancers.", "B",
              new Cost(0, 175, 0, 0), 40f, Era.Colony, 3, hp: 1200, armor: 2);
            B(BuildingKind.Range, "Firing Range", "Trains Marksmen and Interceptors.", "R",
              new Cost(0, 175, 0, 0), 40f, Era.Expansion, 3, hp: 1200, armor: 2).requires = BuildingKind.Barracks;
            B(BuildingKind.MechBay, "Mech Bay", "Trains Striders and Scout Skiffs.", "M",
              new Cost(0, 175, 0, 0), 40f, Era.Expansion, 3, hp: 1200, armor: 2).requires = BuildingKind.Barracks;
            B(BuildingKind.Armory, "Armory", "Researches weapon and plating upgrades.", "Y",
              new Cost(0, 150, 0, 0), 40f, Era.Expansion, 3, hp: 1200, armor: 2);
            B(BuildingKind.Foundry, "Siege Foundry", "Builds Breakers.", "G",
              new Cost(0, 200, 100, 0), 50f, Era.Industrial, 4, hp: 1500, armor: 2);
            var tur = B(BuildingKind.Turret, "Defense Turret", "Fires on enemies within 8. Gets a shot at incoming missiles.", "T",
              new Cost(0, 25, 0, 125), 45f, Era.Expansion, 2, hp: 1000, armor: 4);
            tur.attack = 7; tur.range = 8f; tur.cooldown = 2f; tur.sight = 10f;
            var silo = B(BuildingKind.Silo, "Missile Silo", "Arms Tactical, Hydrogen and MIRV missiles. Launch anywhere on the map.", "N",
              new Cost(0, 400, 300, 400), 80f, Era.Deterrence, 3, hp: 2000, armor: 4);
            silo.maxPerPlayer = Rules.MaxSilos; silo.sight = 8f;
            B(BuildingKind.Directorate, "Intelligence Directorate", "Recruits Agents and runs espionage operations. Every Directorate raises your security.", "J",
              new Cost(0, 150, 50, 50), 45f, Era.Expansion, 3, hp: 1100, armor: 2).requires = BuildingKind.Barracks;
            B(BuildingKind.Exchange, "Commodity Exchange", "Buy and sell Biomass, Alloy and Energy for Exotic Matter. Your own trades move the price.", "K",
              new Cost(0, 175, 0, 0), 40f, Era.Expansion, 3, hp: 1200, armor: 2);

            // ── Techs ─────────────────────────────────────────────────────
            T(TechKind.WeaponsI,  "Weapons I",  "+1 attack for every military unit.", "Q", new Cost(150, 0, 50, 0),  30f, Era.Expansion,  BuildingKind.Armory);
            T(TechKind.PlatingI,  "Plating I",  "+1 armor for every military unit.",  "W", new Cost(150, 0, 75, 0),  30f, Era.Expansion,  BuildingKind.Armory);
            T(TechKind.WeaponsII, "Weapons II", "+1 more attack.",                    "E", new Cost(250, 0, 150, 0), 45f, Era.Industrial, BuildingKind.Armory).requires = TechKind.WeaponsI;
            T(TechKind.PlatingII, "Plating II", "+1 more armor.",                     "R", new Cost(250, 0, 175, 0), 45f, Era.Industrial, BuildingKind.Armory).requires = TechKind.PlatingI;
            T(TechKind.CuttingLasers, "Cutting Lasers", "+15% Alloy gathering.",              "Q", new Cost(75, 75, 0, 0),  25f, Era.Colony,    BuildingKind.Refinery);
            T(TechKind.DeepDrills,    "Deep Drills",    "+15% Energy and Exotic gathering.",  "Q", new Cost(100, 75, 0, 0), 30f, Era.Colony,    BuildingKind.Extractor);
            T(TechKind.Hydroponics,   "Hydroponics",    "+15% Biomass gathering; new Farms hold +100.", "Q", new Cost(75, 75, 0, 0), 25f, Era.Expansion, BuildingKind.BioDome);
            T(TechKind.CargoFrames,   "Cargo Frames",   "Drones carry 4 more per trip.",      "W", new Cost(100, 0, 50, 0), 30f, Era.Expansion, BuildingKind.Nexus);
            T(TechKind.Overclock,     "Overclock",      "+10% gathering of every resource.",  "E", new Cost(200, 0, 150, 0), 40f, Era.Industrial, BuildingKind.Nexus);

            // ── Espionage operations ──────────────────────────────────────
            Op(OpKind.StealExotic, "Exfiltrate Exotic", "Steal 30% of the target's Exotic Matter (up to 250).", "Q",
               new Cost(0, 0, 60, 40), 40f, 0.55f, 0.30f, 15f, Era.Expansion);
            Op(OpKind.IndustrialEspionage, "Industrial Espionage", "Copy one technology the target has and you lack.", "W",
               new Cost(0, 0, 120, 80), 60f, 0.40f, 0.35f, 25f, Era.Expansion);
            Op(OpKind.Sabotage, "Sabotage", "Halt one of the target's production buildings for 60s.", "E",
               new Cost(0, 50, 80, 40), 45f, 0.50f, 0.40f, 20f, Era.Expansion);
            Op(OpKind.MoveMarket, "Move the Market", "Crash the price of whatever the target holds most of by 25%.", "A",
               new Cost(0, 0, 60, 120), 30f, 0.60f, 0.25f, 15f, Era.Industrial);
            Op(OpKind.Disinformation, "Plant Disinformation", "For 120s the target's estimates of you are badly wrong.", "S",
               new Cost(0, 0, 80, 60), 35f, 0.60f, 0.20f, 10f, Era.Expansion);
            Op(OpKind.CounterSweep, "Counter-Intelligence Sweep", "+25 security for 180s; may catch agents already working against you.", "D",
               new Cost(0, 0, 100, 0), 20f, 0.90f, 0f, 0f, Era.Expansion).selfTargeted = true;

            // ── Eras ──────────────────────────────────────────────────────
            Eras[0] = new EraDef { era = Era.Colony,     displayName = "Colony Era",     roman = "I" };
            Eras[1] = new EraDef { era = Era.Expansion,  displayName = "Expansion Era",  roman = "II",  cost = new Cost(500, 0, 0, 0),    seconds = 60f, buildingsRequired = 2 };
            Eras[2] = new EraDef { era = Era.Industrial, displayName = "Industrial Era", roman = "III", cost = new Cost(800, 0, 200, 0),  seconds = 75f, buildingsRequired = 4 };
            Eras[3] = new EraDef { era = Era.Deterrence, displayName = "Deterrence Era", roman = "IV",  cost = new Cost(1000, 0, 800, 0), seconds = 90f, buildingsRequired = 6 };

            // ── Missiles ──────────────────────────────────────────────────
            Missiles[(int)MissileKind.Tactical] = new MissileDef { kind = MissileKind.Tactical, displayName = "Tactical Missile", hotkey = "Q",
                description = "Small blast. Turrets near the target can shoot it down.", cost = new Cost(0, 0, 200, 200), armSeconds = 35f,
                radius = 6f, unitDamage = 220f, buildingDamage = 1200f, interceptChance = 0.30f };
            Missiles[(int)MissileKind.Hydrogen] = new MissileDef { kind = MissileKind.Hydrogen, displayName = "Hydrogen Missile", hotkey = "W",
                description = "Large blast that guts a base.", cost = new Cost(0, 0, 500, 450), armSeconds = 60f,
                radius = 10f, unitDamage = 400f, buildingDamage = 2600f, interceptChance = 0.20f };
            Missiles[(int)MissileKind.Mirv] = new MissileDef { kind = MissileKind.Mirv, displayName = "MIRV", hotkey = "E",
                description = "Six warheads scattered over the target. Cannot be intercepted.", cost = new Cost(0, 0, 900, 800), armSeconds = 90f,
                radius = 5f, unitDamage = 250f, buildingDamage = 1100f, warheads = 6, scatter = 12f, interceptChance = 0f };
            Missiles[(int)MissileKind.Dimensional] = new MissileDef { kind = MissileKind.Dimensional, displayName = "Dimensional Strike", hotkey = "X",
                description = "Tesseract only. Arrives at once, cannot be intercepted, erases a base.", cost = new Cost(0, 0, 0, 0), armSeconds = 0f,
                radius = 14f, unitDamage = 1000f, buildingDamage = 6000f, interceptChance = 0f, listed = false };

            // ── Difficulty ────────────────────────────────────────────────
            Difficulties.Add(new DifficultyDef { level = Difficulty.Easy, displayName = "Stable Era",
                description = "Rivals gather 25% slower, think slowly and attack late.", aiGatherMul = 0.75f, aiDecisionSeconds = 3f, aiFirstAttackSeconds = 720f, aiAggression = 0.3f });
            Difficulties.Add(new DifficultyDef { level = Difficulty.Normal, displayName = "Deterrence Era",
                description = "Even terms. Rivals boom, advance Eras and raid you.", aiGatherMul = 1f, aiDecisionSeconds = 2f, aiFirstAttackSeconds = 480f, aiAggression = 0.55f });
            Difficulties.Add(new DifficultyDef { level = Difficulty.Hard, displayName = "Chaotic Era",
                description = "Rivals gather 25% faster, decide fast and strike early.", aiGatherMul = 1.25f, aiDecisionSeconds = 1f, aiFirstAttackSeconds = 330f, aiAggression = 0.8f });
        }

        static UnitDef U(UnitKind k, string name, string desc, string hotkey, ArmorClass ac, Cost cost, float secs, Era era, BuildingKind at,
                         float hp, float atk, float armor, float range, float cd, float sight, float speed, float radius)
        {
            var d = new UnitDef { kind = k, displayName = name, description = desc, hotkey = hotkey, armorClass = ac, cost = cost, trainSeconds = secs,
                                  era = era, trainedAt = at, hp = hp, attack = atk, armor = armor, range = range, cooldown = cd, sight = sight,
                                  speed = speed, radius = radius };
            Units[(int)k] = d;
            return d;
        }

        static BuildingDef B(BuildingKind k, string name, string desc, string hotkey, Cost cost, float secs, Era era, int size, float hp, float armor)
        {
            var d = new BuildingDef { kind = k, displayName = name, description = desc, hotkey = hotkey, cost = cost, buildSeconds = secs,
                                      era = era, size = size, hp = hp, armor = armor };
            Buildings[(int)k] = d;
            return d;
        }

        static OpDef Op(OpKind k, string name, string desc, string hotkey, Cost cost, float secs, float success, float detect, float coverCost, Era era)
        {
            var d = new OpDef { kind = k, displayName = name, description = desc, hotkey = hotkey, cost = cost, seconds = secs,
                                baseSuccess = success, baseDetection = detect, coverCost = coverCost, era = era };
            Ops[(int)k] = d;
            return d;
        }

        static TechDef T(TechKind k, string name, string desc, string hotkey, Cost cost, float secs, Era era, BuildingKind at)
        {
            var d = new TechDef { kind = k, displayName = name, description = desc, hotkey = hotkey, cost = cost, seconds = secs, era = era, at = at };
            Techs[(int)k] = d;
            return d;
        }

        public static void Warm() { }

        public static UnitDef     Unit(UnitKind k)         => Units[(int)k];
        public static BuildingDef Building(BuildingKind k) => Buildings[(int)k];
        public static NodeDef     Node(NodeKind k)         => Nodes[(int)k];
        public static TechDef     Tech(TechKind k)         => Techs[(int)k];
        public static EraDef      EraOf(Era e)             => Eras[(int)e];
        public static MissileDef  Missile(MissileKind k)   => Missiles[(int)k];
        public static OpDef       Operation(OpKind k)      => Ops[(int)k];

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

        /// <summary>Units a building can train, in command-card order.</summary>
        public static List<UnitKind> TrainedAt(BuildingKind b)
        {
            var list = new List<UnitKind>();
            foreach (var u in Units) if (u.trainedAt == b) list.Add(u.kind);
            return list;
        }

        /// <summary>Techs a building can research, in command-card order.</summary>
        public static List<TechKind> ResearchedAt(BuildingKind b)
        {
            var list = new List<TechKind>();
            foreach (var t in Techs) if (t.at == b) list.Add(t.kind);
            return list;
        }

        /// <summary>What a Drone can build, in command-card order.</summary>
        public static readonly BuildingKind[] DroneBuildList =
        {
            BuildingKind.Habitat, BuildingKind.Refinery, BuildingKind.Extractor, BuildingKind.BioDome, BuildingKind.Farm,
            BuildingKind.Barracks, BuildingKind.Range, BuildingKind.MechBay, BuildingKind.Armory, BuildingKind.Turret,
            BuildingKind.Foundry, BuildingKind.Exchange, BuildingKind.Directorate, BuildingKind.Nexus, BuildingKind.Silo,
        };

        /// <summary>Resources the Exchange trades, in command-card order. Exotic is the currency.</summary>
        public static readonly Res[] Traded = { Res.Bio, Res.Alloy, Res.Energy };

        public static readonly MissileKind[] SiloMissiles = { MissileKind.Tactical, MissileKind.Hydrogen, MissileKind.Mirv };
    }
}
