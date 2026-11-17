using System;

namespace Deterrence.Sim
{
    // ── Enums ─────────────────────────────────────────────────────────────

    /// <summary>What a map tile is made of. Void is OpenFront's "water": impassable to troops, crossed by transports.</summary>
    public enum Terrain : byte { Void = 0, Plains = 1, Highland = 2, Mountain = 3, Star = 4 }

    public enum StructureKind { City = 0, Port = 1, DefensePost = 2, MissileSilo = 3, SamLauncher = 4 }

    /// <summary>Everything a silo (or the Tesseract) can throw. MirvWarhead is internal: the pieces a MIRV splits into.</summary>
    public enum MissileKind { Nuclear = 0, Hydrogen = 1, Thermonuclear = 2, Mirv = 3, Dimensional = 4, MirvWarhead = 5 }

    public enum PlayerKind { Human, Nation, Bot }

    public enum Difficulty { Easy, Normal, Hard }

    public enum SimChannel { Economy, Military, Diplomacy, Tesseract, System }

    // ── Small value types ─────────────────────────────────────────────────

    /// <summary>The simulation has no engine types, so colours travel as three bytes and the view converts them.</summary>
    public struct Rgb
    {
        public byte r, g, b;
        public Rgb(int hex) { r = (byte)((hex >> 16) & 0xFF); g = (byte)((hex >> 8) & 0xFF); b = (byte)(hex & 0xFF); }
        public Rgb(byte r, byte g, byte b) { this.r = r; this.g = g; this.b = b; }
    }

    /// <summary>One line for the player's feed. audience -1 = everyone.</summary>
    public struct SimEvent
    {
        public SimChannel channel;
        public string     text;
        public int        audience;
        public bool       alert;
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

        public float goldMul        = 1f;   // worker gold
        public float maxPopMul      = 1f;   // population cap
        public float growthMul      = 1f;   // population growth
        public float attackLossMul  = 1f;   // troops lost while attacking (lower is better)
        public float defenseMul     = 1f;   // troops attackers lose against this civ (higher is better)
        public float missileCostMul = 1f;
        public float buildCostMul   = 1f;
    }

    /// <summary>A map is a generator id plus one named, visible modifier that applies to everyone on it.</summary>
    public class MapDef
    {
        public string id, displayName, description;
        public string modifierName, modifierText;
        public int    width = 240, height = 150;
        public int    bots  = 10;

        public float attackSpeedMul    = 1f;
        public float missileSpeedMul   = 1f;
        public float transportSpeedMul = 1f;
        public float goldMul           = 1f;
        public float growthMul         = 1f;

        public Rgb voidColour, plainsColour, highlandColour, mountainColour, starColour;
    }

    public class StructureDef
    {
        public StructureKind kind;
        public string displayName, icon, description;
        public long   baseCost, maxCost;
        public float  costGrowth = 1f;      // cost(n owned) = min(maxCost, baseCost * costGrowth^n)
        public float  buildSeconds = 10f;
        public bool   needsCoast;
        public int    maxLevel = 1;
    }

    public class MissileDef
    {
        public MissileKind kind;
        public string displayName, description;
        public long   cost;
        public float  innerRadius, outerRadius;   // inside inner: certain destruction; fades to zero at outer
        public float  samHitChance;               // 0 = cannot be intercepted
        public float  siloCooldownSeconds;
        public bool   needsSilo = true;
        public bool   listed    = true;           // shown in the launch menu
    }

    public class DifficultyDef
    {
        public Difficulty level;
        public string displayName, description;
        public float  aiIncomeMul = 1f;           // gold and growth for AI nations
        public float  aiDecisionSeconds = 2.5f;
        public float  aiAggression = 0.5f;        // 0..1
    }
}
