using System.Collections;
using UnityEngine;
using Deterrence.Sim;

namespace Deterrence.Core
{
    /// <summary>
    /// What the player picked on the setup screen. Static so it survives a restart.
    /// Rivals are always the other four civilisations; the map decides how many
    /// bots fill the gaps.
    /// </summary>
    public static class MatchSettings
    {
        public static string     playerCivId = "earth";
        public static string     mapId       = "three_suns";
        public static Difficulty difficulty  = Difficulty.Normal;
    }

    /// <summary>
    /// ── GAME FLOW ───────────────────────────────────────────────────────
    /// Menu → Playing → Ended, plus the in-match pause menu. Lives on the
    /// persistent bootstrap object; everything a match creates lives under one
    /// root that is destroyed on restart, so a new match is always a clean one.
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        public enum State { Menu, Playing, Ended }

        public static GameFlow Instance { get; private set; }
        public static bool IsOver    => Instance != null && Instance.state == State.Ended;
        public static bool IsPlaying => Instance != null && Instance.state == State.Playing;

        public const string MenuHold  = "menu";
        public const string EndedHold = "ended";
        public const string SpawnHold = "spawn";

        public State  state = State.Menu;
        public bool   pauseMenuOpen;
        public bool   helpOpen;

        public bool   playerWon;
        public string endHeadline;
        public string endDetail;
        public float  endTime;

        MatchBootstrap _bootstrap;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance   = this;
            _bootstrap = GetComponent<MatchBootstrap>();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        // ── Transitions ───────────────────────────────────────────────────

        public void StartMatch()
        {
            if (_bootstrap == null) return;
            StartCoroutine(Rebuild());
        }

        public void Restart() => StartMatch();

        public void ToMainMenu()
        {
            if (_bootstrap != null) _bootstrap.TearDownMatch();
            state = State.Menu;
            pauseMenuOpen = false;
            helpOpen = false;
            Time.timeScale = 1f;
        }

        /// <summary>True for the frames between "Start" and the finished map. The menu shows a message.</summary>
        public bool loading;

        IEnumerator Rebuild()
        {
            state = State.Menu;               // nothing ticks the old match while it is torn down
            pauseMenuOpen = false;
            helpOpen = false;
            loading = true;
            _bootstrap.TearDownMatch();
            yield return null;                // let Destroy() run so singletons clear
            yield return null;                // and let the "charting" message draw
            try { _bootstrap.BuildMatch(); }
            finally { loading = false; }
            state = State.Playing;
            Sfx.Play(Sfx.Kind.Confirm);
        }

        public void EndMatch(bool won, string headline, string detail)
        {
            if (state == State.Ended) return;
            state       = State.Ended;
            playerWon   = won;
            endHeadline = headline;
            endDetail   = detail;
            endTime     = SimClock.Instance != null ? SimClock.Instance.Elapsed : 0f;
            pauseMenuOpen = false;
            SimClock.Instance?.SetHold(EndedHold, true);
            Sfx.Play(won ? Sfx.Kind.Victory : Sfx.Kind.Defeat);
            Debug.Log($"[Deterrence] Match over — {(won ? "VICTORY" : "DEFEAT")}: {headline}. {detail}");
        }

        public void TogglePauseMenu()
        {
            if (state != State.Playing) return;
            pauseMenuOpen = !pauseMenuOpen;
            if (!pauseMenuOpen) helpOpen = false;
            SimClock.Instance?.SetHold(MenuHold, pauseMenuOpen);
        }

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>
        /// True when a full-screen UI owns the mouse and the map must ignore input.
        /// The spawn pick holds the clock but still needs map clicks, so this looks
        /// at the screens, not at the clock.
        /// </summary>
        public static bool WorldInputBlocked
            => Instance == null || Instance.state != State.Playing || Instance.pauseMenuOpen || Instance.loading;
    }
}
