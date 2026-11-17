using System;
using System.Collections.Generic;
using UnityEngine;

namespace Deterrence.Core
{
    /// <summary>Execution order of simulation handlers within one tick. Lower runs first.</summary>
    public static class TickOrder
    {
        public const int Population = 0;    // growth and gold first: everything else spends them
        public const int Diplomacy  = 10;
        public const int Combat     = 20;
        public const int Transport  = 30;
        public const int Structures = 40;
        public const int Missiles   = 50;
        public const int Tesseract  = 60;
        public const int AI         = 70;
        public const int Victory    = 80;
    }

    /// <summary>
    /// ── SIMULATION CLOCK ────────────────────────────────────────────────
    /// The economy does not run in Update(). It runs on a fixed tick so that
    /// every rate in the game can be expressed per SECOND and stay true whether
    /// the player is running at 30fps or 240fps — and so that a replay or a
    /// deterministic lockstep netcode layer can be bolted on later without
    /// rewriting every system.
    ///
    /// Handlers run in an explicit ORDER (see <see cref="TickOrder"/>) rather than
    /// in whatever order Start() happened to fire. The economy pass resets each
    /// faction's rate display, so it has to run before anything that adds to it.
    ///
    /// The clock also owns Time.timeScale, so game speed and pause apply to unit
    /// movement as well as to the economy. The camera uses unscaled time.
    ///
    /// Public API
    /// ──────────
    ///   SimClock.Instance.Subscribe(TickOrder.Combat, Tick)   // dt is always TickSeconds
    ///   SimClock.Instance.Unsubscribe(Tick)
    ///   SimClock.Instance.Tick / Elapsed
    ///   SimClock.Instance.speedMultiplier, paused, SetHold(key, on)
    /// </summary>
    public class SimClock : MonoBehaviour
    {
        public static SimClock Instance { get; private set; }

        public const int   TicksPerSecond = 10;
        public const float TickSeconds    = 1f / TicksPerSecond;

        [Header("Speed")]
        [Range(0.25f, 4f)] public float speedMultiplier = 1f;
        /// <summary>Player pause.</summary>
        public bool paused;
        readonly HashSet<string> _holds = new HashSet<string>();

        /// <summary>Screens that need the world frozen (spawn pick, menu, end) each hold the clock by key.</summary>
        public void SetHold(string key, bool on) { if (on) _holds.Add(key); else _holds.Remove(key); }
        public bool HasHold(string key) => _holds.Contains(key);
        public bool IsHeld => _holds.Count > 0;

        public bool IsRunning => !paused && _holds.Count == 0;

        public int   Tick    { get; private set; }
        public float Elapsed => Tick * TickSeconds;

        struct Handler { public int order; public int seq; public Action<float> fn; }
        readonly List<Handler> _handlers = new List<Handler>();
        readonly List<Handler> _snapshot = new List<Handler>();
        int _seq;

        float _accumulator;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
        }

        public void Subscribe(int order, Action<float> fn)
        {
            Unsubscribe(fn);
            _handlers.Add(new Handler { order = order, seq = _seq++, fn = fn });
            _handlers.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : a.seq.CompareTo(b.seq));
        }

        public void Unsubscribe(Action<float> fn)
        {
            for (int i = _handlers.Count - 1; i >= 0; i--)
                if (_handlers[i].fn == fn) _handlers.RemoveAt(i);
        }

        void Update()
        {
            Time.timeScale = IsRunning ? Mathf.Clamp(speedMultiplier, 0.25f, 4f) : 0f;
            if (!IsRunning) return;

            _accumulator += Time.deltaTime;     // already scaled by speedMultiplier

            // Cap catch-up so a long editor stall does not fast-forward the match.
            int guard = 0;
            while (_accumulator >= TickSeconds && guard < 8)
            {
                _accumulator -= TickSeconds;
                Tick++;
                guard++;

                _snapshot.Clear();
                _snapshot.AddRange(_handlers);
                for (int i = 0; i < _snapshot.Count; i++)
                {
                    try { _snapshot[i].fn(TickSeconds); }
                    catch (Exception e) { Debug.LogException(e); }
                }
            }
            if (guard >= 8) _accumulator = 0f;
        }

        /// <summary>Seconds -> ticks, for anything that wants to count down in ticks.</summary>
        public static int SecondsToTicks(float seconds) => Mathf.Max(1, Mathf.RoundToInt(seconds * TicksPerSecond));
    }
}
