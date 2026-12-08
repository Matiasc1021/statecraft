using System.Collections;
using UnityEngine;
using Deterrence.Sim;

namespace Deterrence.Core
{
    /// <summary>
    /// What the player picked on the setup screen. Static so it survives a restart.
    /// Rivals are the other civilisations, in Content order, up to <see cref="rivals"/>.
    /// </summary>
    public static class MatchSettings
    {
        public static string     playerCivId = "earth";
        public static string     mapId       = "three_suns";
        public static Difficulty difficulty  = Difficulty.Normal;
        public static int        rivals      = Rules.DefaultRivals;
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
        

        public State  state = State.Menu;
        public bool   pauseMenuOpen;
        public bool   helpOpen;

        public bool   playerWon;
        public string endHeadline;
        public string endDetail;
        public float  endTime;

        MatchBootstrap _bootstrap;

        public bool   matchMenuOpen => pauseMenuOpen || helpOpen;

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

        // ── Development hooks (called by the editor harness) ──────────────

        /// <summary>"civ map rivals difficulty" — start a match without clicking through the menu.</summary>
        public static string DevStart(string arg)
        {
            var a = (arg ?? "").Split(' ');
            if (a.Length > 0 && a[0].Length > 0) MatchSettings.playerCivId = a[0];
            if (a.Length > 1) MatchSettings.mapId = a[1];
            if (a.Length > 2) MatchSettings.rivals = int.Parse(a[2]);
            if (a.Length > 3) MatchSettings.difficulty = (Difficulty)int.Parse(a[3]);
            Instance.StartMatch();
            return "starting " + MatchSettings.playerCivId + " on " + MatchSettings.mapId;
        }

        /// <summary>"on"/"off": let the AI play the human seat too (soak tests); "speed N" also accepted.</summary>
        public static string DevAutopilot(string arg)
        {
            AISystem.Autopilot = arg == "on";
            return "autopilot " + AISystem.Autopilot;
        }

        public static string DevSpeed(string arg)
        {
            if (SimClock.Instance != null) SimClock.Instance.speedMultiplier = float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture);
            return "speed " + arg;
        }

        public static string DevReveal(string arg)
        {
            var fog = Deterrence.Visuals.WorldView.Instance != null ? Deterrence.Visuals.WorldView.Instance.Fog : null;
            if (fog != null) fog.RevealAll = arg != "off";
            return "reveal " + (fog != null && fog.RevealAll);
        }

        public static string DevCamera(string arg)
        {
            var a = arg.Split(' ');
            var cam = Deterrence.Visuals.RTSCamera.Instance;
            if (cam == null) return "no camera";
            cam.FocusOn(float.Parse(a[0]), float.Parse(a[1]));
            if (a.Length > 2) cam.SetDistance(float.Parse(a[2]));
            return "camera " + arg;
        }

        public static string DevState(string arg)
        {
            var w = Match.Instance != null ? Match.Instance.world : null;
            if (w == null) return "no match";
            var sb = new System.Text.StringBuilder();
            sb.Append("t=" + Fmt.Time(w.Time) + " units " + w.units.Count + " buildings " + w.buildings.Count + " fps " + (1f / Mathf.Max(0.0001f, _fpsDt)).ToString("0") + "\n");
            foreach (var p in w.players)
                sb.Append("  " + p.name + " alive " + p.alive + " era " + ((int)p.era + 1) + " pop " + p.pop + "/" + p.popCap + " stock " + p.stock + "\n");
            return sb.ToString();
        }

        /// <summary>Toggle expensive features to find a frame-rate culprit: "msaa N", "shadows D", "post 0/1", "scale R", "hud 0/1", "nodes 0/1", "fog 0/1".</summary>
        public static string DevQuality(string arg)
        {
            var a = arg.Split(' ');
            float v = float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture);
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            switch (a[0])
            {
                case "msaa":    urp.msaaSampleCount = (int)v; break;
                case "shadows": urp.shadowDistance = v; break;
                case "scale":   urp.renderScale = v; break;
                case "post":    foreach (var vol in Object.FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None)) vol.enabled = v > 0f; break;
                case "hud":     foreach (var h in Object.FindObjectsByType<Deterrence.UI.GameHud>(FindObjectsSortMode.None)) h.enabled = v > 0f; break;
                case "nodes":   foreach (var n in Object.FindObjectsByType<Deterrence.Visuals.NodeView>(FindObjectsSortMode.None)) n.enabled = v > 0f; break;
                case "fog":     foreach (var f in Object.FindObjectsByType<Deterrence.Visuals.FogOfWar>(FindObjectsSortMode.None)) f.enabled = v > 0f; break;
                case "aa":      Camera.main.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().antialiasing = v > 0f ? UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing : UnityEngine.Rendering.Universal.AntialiasingMode.None; break;
            }
            return arg + "  screen " + Screen.width + "x" + Screen.height + "  fps " + (1f / Mathf.Max(0.0001f, _fpsDt)).ToString("0");
        }

        static float _fpsDt = 0.016f;
        void LateUpdate() { _fpsDt = Mathf.Lerp(_fpsDt, Time.unscaledDeltaTime, 0.05f); }

        public static string DevFps(string arg) => "fps " + (1f / Mathf.Max(0.0001f, _fpsDt)).ToString("0") + " screen " + Screen.width + "x" + Screen.height;

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>True when a full-screen UI owns the mouse and the map must ignore input.</summary>
        public static bool WorldInputBlocked
            => Instance == null || Instance.state != State.Playing || Instance.pauseMenuOpen || Instance.loading;
    }
}
