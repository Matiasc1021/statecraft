using System.Collections.Generic;
using UnityEngine;

namespace Deterrence.Core
{
    public enum LogChannel { Economy, Tesseract, Military, Era, System, Espionage }

    public struct LogEntry
    {
        public float      time;
        public LogChannel channel;
        public string     text;
        public Color      tint;
        /// <summary>Faction this entry is addressed to. -1 means everyone sees it.</summary>
        public int        audienceFactionId;
        /// <summary>Where it happened (NaN = nowhere in particular). Space jumps the camera there.</summary>
        public float      x, z;
    }

    /// <summary>
    /// The player's feed. An RTS is only readable if you can SEE who attacked
    /// you, which missile is inbound and who just reached a new Era, so every
    /// system reports here. Entries are addressed to one player or to everyone.
    /// </summary>
    public class EventLog : MonoBehaviour
    {
        public static EventLog Instance { get; private set; }

        public const int MaxEntries = 200;
        readonly List<LogEntry> _entries = new List<LogEntry>();
        public IReadOnlyList<LogEntry> Entries => _entries;
        public float lastX, lastZ;
        public bool  hasLast;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public static void Post(LogChannel channel, string text, int audienceFactionId = -1, Color? tint = null, float x = float.NaN, float z = float.NaN)
        {
            if (Instance == null) { Debug.Log($"[{channel}] {text}"); return; }

            Instance._entries.Add(new LogEntry {
                time              = SimClock.Instance ? SimClock.Instance.Elapsed : Time.time,
                channel           = channel,
                text              = text,
                tint              = tint ?? DefaultTint(channel),
                audienceFactionId = audienceFactionId,
                x = x, z = z,
            });
            if (!float.IsNaN(x)) { Instance.lastX = x; Instance.lastZ = z; Instance.hasLast = true; }

            if (Instance._entries.Count > MaxEntries)
                Instance._entries.RemoveRange(0, Instance._entries.Count - MaxEntries);
        }

        public static Color DefaultTint(LogChannel c)
        {
            switch (c)
            {
                case LogChannel.Economy:   return new Color(0.95f, 0.85f, 0.45f);
                case LogChannel.Tesseract: return new Color(0.72f, 0.55f, 0.95f);
                case LogChannel.Military:  return new Color(0.95f, 0.45f, 0.40f);
                case LogChannel.Era:       return new Color(0.50f, 0.85f, 0.95f);
                case LogChannel.Espionage: return new Color(0.55f, 0.95f, 0.60f);
                default:                   return Color.white;
            }
        }

        /// <summary>Entries visible to a given faction, newest last.</summary>
        public List<LogEntry> For(int factionId, int max = 12)
        {
            var result = new List<LogEntry>();
            for (int i = _entries.Count - 1; i >= 0 && result.Count < max; i--)
            {
                var e = _entries[i];
                if (e.audienceFactionId == -1 || e.audienceFactionId == factionId)
                    result.Add(e);
            }
            result.Reverse();
            return result;
        }
    }
}
