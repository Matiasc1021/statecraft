using System;
using System.Collections.Generic;
using UnityEngine;
using Deterrence.Sim;

namespace Deterrence.Core
{
    /// <summary>
    /// ── MATCH ───────────────────────────────────────────────────────────
    /// The bridge between Unity and the simulation. It owns the <see cref="World"/>,
    /// subscribes every sim system to the <see cref="SimClock"/> in an explicit
    /// order, forwards the sim's events to the feed and tells GameFlow when the
    /// match is decided.
    ///
    /// No rule lives here. If you are looking for how something works, it is in
    /// Assets/Scripts/Sim; if you are looking for a number, it is in Sim/Content.cs.
    /// </summary>
    public class Match : MonoBehaviour
    {
        public static Match Instance { get; private set; }

        public World world;
        readonly List<Action<float>> _handlers = new List<Action<float>>();

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            var clock = SimClock.Instance;
            if (clock != null) foreach (var h in _handlers) clock.Unsubscribe(h);
        }

        /// <summary>Create the world from <see cref="MatchSettings"/> and wait for the player's starting tile.</summary>
        public void Build(int seed)
        {
            var map  = Content.Map(MatchSettings.mapId) ?? Content.Maps[0];
            var diff = Content.DifficultyOf(MatchSettings.difficulty);
            world = new World(map, seed, diff);
            world.onEvent = OnEvent;

            // The player's civilisation first, then the other four as AI nations.
            var mine = Content.Civ(MatchSettings.playerCivId) ?? Content.Civs[0];
            world.AddPlayer(mine.displayName, mine, PlayerKind.Human, mine.colour);
            foreach (var c in Content.Civs)
                if (c != mine) world.AddPlayer(c.displayName, c, PlayerKind.Nation, c.colour);
            for (int i = 0; i < map.bots; i++)
                world.AddPlayer(Content.BotNames[i % Content.BotNames.Length], null, PlayerKind.Bot, new Rgb(Content.BotColours[i % Content.BotColours.Length]));
            world.SealPlayers();

            // Everyone else picks first, so the player can see who they would be next to.
            world.PlaceRemainingSpawns(world.humanId);

            var clock = SimClock.Instance;
            clock.SetHold(GameFlow.SpawnHold, true);
            Subscribe(TickOrder.Population, dt => { world.tick++; PopulationSystem.Tick(world); });
            Subscribe(TickOrder.Diplomacy,  dt => DiplomacySystem.Tick(world));
            Subscribe(TickOrder.Combat,     dt => CombatSystem.Tick(world));
            Subscribe(TickOrder.Transport,  dt => TransportSystem.Tick(world));
            Subscribe(TickOrder.Structures, dt => StructureSystem.Tick(world));
            Subscribe(TickOrder.Missiles,   dt => MissileSystem.Tick(world));
            Subscribe(TickOrder.Tesseract,  dt => TesseractSystem.Tick(world));
            Subscribe(TickOrder.AI,         dt => AISystem.Tick(world));
            Subscribe(TickOrder.Victory,    dt => { VictorySystem.Tick(world); CheckEnd(); });

            Debug.Log($"[Deterrence] Match built: {mine.displayName} on {map.displayName}, {diff.displayName}, seed {seed}, " +
                      $"{world.landTiles} land tiles, Tesseract {(world.tesseract.inMatch ? "in this match" : "absent")}.");
        }

        void Subscribe(int order, Action<float> fn)
        {
            _handlers.Add(fn);
            SimClock.Instance.Subscribe(order, fn);
        }

        // ── Spawn pick ────────────────────────────────────────────────────

        public bool AwaitingSpawn => world != null && world.phase == Phase.Spawn;

        /// <summary>The player clicked a starting tile. False if it is not a legal start.</summary>
        public bool TrySpawn(int tile)
        {
            if (!AwaitingSpawn) return false;
            if (!world.CanSpawnAt(tile, world.humanId)) return false;
            world.Human.spawnTile = tile;
            Begin();
            return true;
        }

        public void SpawnRandomly()
        {
            if (!AwaitingSpawn) return;
            world.PlaceRemainingSpawns();
            if (world.Human.spawnTile < 0) return;
            Begin();
        }

        void Begin()
        {
            world.Begin();
            SimClock.Instance?.SetHold(GameFlow.SpawnHold, false);
            Sfx.Play(Sfx.Kind.Confirm);
        }

        // ── Sim → Unity ───────────────────────────────────────────────────

        void OnEvent(SimEvent e)
        {
            LogChannel c;
            switch (e.channel)
            {
                case SimChannel.Economy:   c = LogChannel.Economy;   break;
                case SimChannel.Military:  c = LogChannel.Military;  break;
                case SimChannel.Diplomacy: c = LogChannel.Diplomacy; break;
                case SimChannel.Tesseract: c = LogChannel.Tesseract; break;
                default:                   c = LogChannel.System;    break;
            }
            EventLog.Post(c, e.text, e.audience);
            if (e.alert && (e.audience == -1 || e.audience == world.humanId)) Sfx.Play(Sfx.Kind.Alert);
        }

        void CheckEnd()
        {
            if (world.phase != Phase.Over || GameFlow.IsOver) return;
            var human  = world.Human;
            var winner = world.P(world.winnerId);
            bool won = winner != null && human != null && winner.id == human.id;
            GameFlow.Instance?.EndMatch(won, won ? "The universe is yours" : (winner != null ? winner.name + " prevails" : "Extinction"), world.endReason);
        }
    }
}
