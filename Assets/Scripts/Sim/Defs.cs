using System;

namespace Deterrence.Sim
{
    // ── Enums ─────────────────────────────────────────────────────────────

    /// <summary>The four resources. Bio = AoE2 food, Alloy = wood, Energy = gold, Exotic = stone.</summary>
    public enum Res { Bio = 0, Alloy = 1, Energy = 2, Exotic = 3 }

    /// <summary>The four Eras, the game's AoE2 ages.</summary>
    public enum Era { Colony = 0, Expansion = 1, Industrial = 2, Deterrence = 3 }

    /// <summary>Damage classes. Bonus damage and counters are expressed against these.</summary>
    public enum ArmorClass { Worker = 0, Infantry = 1, Ranged = 2, Mech = 3, Siege = 4, Building = 5 }

    public enum UnitKind { Drone = 0, Scout = 1, Trooper = 2, Lancer = 3, Marksman = 4, Interceptor = 5, Strider = 6, Breaker = 7 }

    public enum BuildingKind
    {
        Nexus = 0, Habitat = 1, Refinery = 2, Extractor = 3, BioDome = 4, Farm = 5,
        Barracks = 6, Range = 7, MechBay = 8, Armory = 9, Foundry = 10, Turret = 11, Silo = 12,
        Exchange = 13, Directorate = 14,
    }

    /// <summary>Natural resource nodes on the map. Farms are buildings that act as Bio nodes.</summary>
    public enum NodeKind { AlloySpire = 0, BioBloom = 1, EnergyVein = 2, ExoticCluster = 3 }

    public enum TechKind
    {
        WeaponsI = 0, WeaponsII = 1, PlatingI = 2, PlatingII = 3,
        CuttingLasers = 4, DeepDrills = 5, Hydroponics = 6, CargoFrames = 7, Overclock = 8,
    }

    public enum MissileKind { Tactical = 0, Hydrogen = 1, Mirv = 2, Dimensional = 3 }

    public enum OrderKind { Idle, Move, AttackMove, Attack, Gather, Build, Return }

    public enum PlayerKind { Human, AI }

    public enum Difficulty { Easy, Normal, Hard }

    public enum SimChannel { Economy, Military, Era, Tesseract, System, Espionage }

    /// <summary>What a production slot is making.</summary>
    public enum QueueKind { Unit, Tech, Era, Missile, Agent }

    /// <summary>Espionage operations, run by an Agent from a Directorate.</summary>
    public enum OpKind { StealExotic = 0, IndustrialEspionage = 1, Sabotage = 2, MoveMarket = 3, Disinformation = 4, CounterSweep = 5 }

    // ── Small value types ─────────────────────────────────────────────────

    /// <summary>The simulation has no engine types, so colours travel as three bytes and the view converts them.</summary>
    public struct Rgb
    {
        public byte r, g, b;
        public Rgb(int hex) { r = (byte)((hex >> 16) & 0xFF); g = (byte)((hex >> 8) & 0xFF); b = (byte)(hex & 0xFF); }
    }

    /// <summary>A bundle of the four resources. Used for costs, stockpiles and income.</summary>
    public struct Cost
    {
        public float bio, alloy, energy, exotic;
        public Cost(float bio, float alloy, float energy, float exotic) { this.bio = bio; this.alloy = alloy; this.energy = energy; this.exotic = exotic; }

        public float this[Res r]
        {
            get { switch (r) { case Res.Bio: return bio; case Res.Alloy: return alloy; case Res.Energy: return energy; default: return exotic; } }
            set { switch (r) { case Res.Bio: bio = value; break; case Res.Alloy: alloy = value; break; case Res.Energy: energy = value; break; default: exotic = value; break; } }
        }

        public Cost Scaled(float m) => new Cost(bio * m, alloy * m, energy * m, exotic * m);
        public bool IsZero => bio <= 0f && alloy <= 0f && energy <= 0f && exotic <= 0f;

        public override string ToString()
        {
            var s = "";
            if (bio    > 0f) s += Fmt.Int(bio)    + " Bio  ";
            if (alloy  > 0f) s += Fmt.Int(alloy)  + " Alloy  ";
            if (energy > 0f) s += Fmt.Int(energy) + " Energy  ";
            if (exotic > 0f) s += Fmt.Int(exotic) + " Exotic  ";
            return s.TrimEnd();
        }
    }

    /// <summary>One line for the player's feed. audience -1 = everyone.</summary>
    public struct SimEvent
    {
        public SimChannel channel;
        public string     text;
        public int        audience;
        public bool       alert;
        public float      x, z;          // where it happened, NaN if nowhere in particular
    }

    /// <summary>Something the view should animate this tick (a shot, a blast, a death).</summary>
    public enum FxKind { Shot, Melee, Death, BuildingDeath, MissileLaunch, MissileImpact, Intercept, Completed, Tesseract }

    public struct FxEvent
    {
        public FxKind kind;
        public int    sourceId, targetId, owner;
        public float  x, z, tx, tz;      // from → to (or just x,z)
        public float  radius;
        public int    variant;           // unit kind, missile kind, ...
    }

    // ── Definitions (pure data, filled in Content.cs) ─────────────────────

    /// <summary>
    /// A civilisation is one colour, one emblem and exactly ONE named bonus. No
    /// hidden rules: the multiplier on the card is the whole difference.
    /// </summary>
    public class CivDef
    {
        public string id, displayName, tagline, emblem;
        public string bonusName, bonusText;
        public Rgb    colour;

        public float militaryHpMul   = 1f;
        public float missileCostMul  = 1f;
        public float housingMul      = 1f;   // habitats and pop cap
        public float energyGatherMul = 1f;
        public float buildingHpMul   = 1f;
    }

    /// <summary>A map is a generator id plus one named, visible modifier that applies to everyone on it.</summary>
    public class MapDef
    {
        public string id, displayName, description;
        public string modifierName, modifierText;
        public int    size = 192;

        public float     missileSpeedMul = 1f;
        public float     rangedRangeAdd  = 0f;
        public float     moveSpeedMul    = 1f;
        public float[]   gatherMul       = { 1f, 1f, 1f, 1f };
        public float     exoticAmountMul = 1f;
    }

    public class UnitDef
    {
        public UnitKind   kind;
        public string     displayName, description, hotkey;
        public ArmorClass armorClass;
        public Cost       cost;
        public float      trainSeconds;
        public Era        era;
        public BuildingKind trainedAt;

        public float hp, attack, armor, range, cooldown, sight, speed, radius;
        public float[] bonus = new float[6];   // extra damage against each ArmorClass
        public bool  ranged;
        public float splash;                   // area damage radius (siege)
        public bool  IsMilitary => kind != UnitKind.Drone;
    }

    public class BuildingDef
    {
        public BuildingKind kind;
        public string       displayName, description, hotkey;
        public Cost         cost;
        public float        buildSeconds;
        public Era          era;
        public int          size;                  // footprint is size × size cells
        public float        hp, armor;
        public int          housing;
        public bool[]       dropoff = new bool[4]; // which resources it accepts
        public float        attack, range, cooldown, sight = 8f;
        public BuildingKind requires = BuildingKind.Nexus;  // must own one (complete) to build. Nexus = no requirement
        public bool         blocks = true;         // farms do not block movement
        public int          maxPerPlayer;          // 0 = unlimited
    }

    public class NodeDef
    {
        public NodeKind kind;
        public string   displayName;
        public Res      res;
        public float    amount;
        public float    radius;
    }

    public class TechDef
    {
        public TechKind     kind;
        public string       displayName, description, hotkey;
        public Cost         cost;
        public float        seconds;
        public Era          era;
        public BuildingKind at;
        public TechKind     requires = (TechKind)(-1);
    }

    public class EraDef
    {
        public Era    era;
        public string displayName, roman;
        public Cost   cost;          // cost to ENTER this era
        public float  seconds;
        public int    buildingsRequired;   // distinct qualifying building kinds owned (not Nexus, Habitat, Farm)
    }

    public class MissileDef
    {
        public MissileKind kind;
        public string      displayName, description, hotkey;
        public Cost        cost;
        public float       armSeconds;
        public float       radius;
        public float       unitDamage, buildingDamage;
        public int         warheads = 1;
        public float       scatter;
        public float       interceptChance;   // per turret in range
        public bool        listed = true;
    }

    public class DifficultyDef
    {
        public Difficulty level;
        public string displayName, description;
        public float  aiGatherMul = 1f;
        public float  aiDecisionSeconds = 2f;
        public float  aiFirstAttackSeconds = 480f;
        public float  aiAggression = 0.5f;
    }

    /// <summary>
    /// One espionage operation. Success and detection are rolled independently,
    /// so there are four outcomes: clean success, loud success, quiet failure and
    /// a blown operation. See EspionageSystem.
    /// </summary>
    public class OpDef
    {
        public OpKind kind;
        public string displayName, description, hotkey;
        public Cost   cost;
        public float  seconds;
        public float  baseSuccess, baseDetection;
        public float  coverCost;          // cover the agent loses whatever happens
        public Era    era;
        public bool   selfTargeted;
    }
}
