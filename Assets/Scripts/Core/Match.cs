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
        /// <summary>Seconds since the last sim tick, 0..1 of a tick. The view interpolates with it.</summary>
        public float TickAlpha { get; private set; }
        float _lastTickTime;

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

        /// <summary>Create the world from <see cref="MatchSettings"/>.</summary>
        public void Build(int seed)
        {
            var map  = Content.Map(MatchSettings.mapId) ?? Content.Maps[0];
            var diff = Content.DifficultyOf(MatchSettings.difficulty);
            var mine = Content.Civ(MatchSettings.playerCivId) ?? Content.Civs[0];
            AISystem.Autopilot = false;
            world = Simulation.Create(map, diff, seed, mine, Mathf.Clamp(MatchSettings.rivals, 1, Content.Civs.Count - 1));
            world.onEvent = OnEvent;

            Subscribe(TickOrder.Production, dt => { world.tick++; ProductionSystem.Tick(world); });
            Subscribe(TickOrder.Units,      dt => UnitSystem.Tick(world));
            Subscribe(TickOrder.Missiles,   dt => MissileSystem.Tick(world));
            Subscribe(TickOrder.Tesseract,  dt => TesseractSystem.Tick(world));
            Subscribe(TickOrder.AI,         dt => AISystem.Tick(world));
            Subscribe(TickOrder.Victory,    dt => { VictorySystem.Tick(world); CheckEnd(); _lastTickTime = Time.time; });

            Debug.Log($"[Deterrence] Match built: {mine.displayName} on {map.displayName}, {diff.displayName}, {world.players.Count - 1} rivals, seed {seed}, " +
                      $"{world.nodes.Count} resource nodes, Tesseract {(world.tesseract.inMatch ? "in this match" : "absent")}.");
            EventLog.Post(LogChannel.System, "Build Drones at the Command Nexus, gather, and advance through the four Eras. Destroy every rival building and Drone to win.", world.humanId);
        }

        void Update()
        {
            TickAlpha = Mathf.Clamp01((Time.time - _lastTickTime) / SimClock.TickSeconds);
        }

        void Subscribe(int order, Action<float> fn)
        {
            _handlers.Add(fn);
            SimClock.Instance.Subscribe(order, fn);
        }

        // ── Sim → Unity ───────────────────────────────────────────────────

        void OnEvent(SimEvent e)
        {
            if (e.audience != -1 && e.audience != world.humanId) return;
            LogChannel c;
            switch (e.channel)
            {
                case SimChannel.Economy:   c = LogChannel.Economy;   break;
                case SimChannel.Military:  c = LogChannel.Military;  break;
                case SimChannel.Era:       c = LogChannel.Era;       break;
                case SimChannel.Tesseract: c = LogChannel.Tesseract; break;
                case SimChannel.Espionage: c = LogChannel.Espionage; break;
                default:                   c = LogChannel.System;    break;
            }
            EventLog.Post(c, e.text, e.audience, null, e.x, e.z);
            if (e.alert) Sfx.Play(Sfx.Kind.Alert);
        }

        void CheckEnd()
        {
            if (world.phase != Phase.Over || GameFlow.IsOver) return;
            var human  = world.Human;
            bool won = world.winnerId >= 0 && human != null && world.winnerId == human.id;
            var winner = world.P(world.winnerId);
            GameFlow.Instance?.EndMatch(won, won ? "The galaxy is yours" : winner != null ? winner.name + " prevails" : "Defeat", world.endReason);
        }
    }
}
