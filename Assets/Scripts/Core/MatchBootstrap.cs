using UnityEngine;
using Deterrence.Sim;
using Deterrence.UI;

namespace Deterrence.Core
{
    /// <summary>
    /// ── MATCH BOOTSTRAP ─────────────────────────────────────────────────
    /// Drop this on ONE empty GameObject in an empty scene and press Play — or do
    /// nothing at all: <see cref="AutoBoot"/> adds one to any scene that lacks it.
    /// It builds the camera and the menu, and on "Start" the world, the clock,
    /// the map view and the HUD. No prefabs, no scene wiring, no assets.
    ///
    /// That constraint is deliberate. A prototype that only runs from one blessed
    /// .scene file rots the first time someone opens it on another machine; a game
    /// built from code runs from a fresh clone forever, and the setup is reviewable
    /// in a diff.
    ///
    /// Everything a match creates is parented under <see cref="MatchRoot"/>, so a
    /// restart is "destroy one object, build again".
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class MatchBootstrap : MonoBehaviour
    {
        public static Transform MatchRoot { get; private set; }

        [Header("Development")]
        [Tooltip("Skip the main menu and start a match immediately with the settings below.")]
        public bool       skipMenu;
        public string     devPlayerCivId = "earth";
        public string     devMapId       = "three_suns";
        public Difficulty devDifficulty  = Difficulty.Normal;
        [Tooltip("0 = a new random map every match. Any other value reproduces that match.")]
        public int        fixedSeed;

        // ── Auto boot ─────────────────────────────────────────────────────

        /// <summary>Pressing Play in ANY scene of this project starts the game. Also what a build runs.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoBoot()
        {
            if (Object.FindAnyObjectByType<MatchBootstrap>() != null) return;
            new GameObject("Match Bootstrap").AddComponent<MatchBootstrap>();
        }

        void Awake()
        {
            Content.Warm();
            if (GetComponent<GameFlow>() == null)    gameObject.AddComponent<GameFlow>();
            if (GetComponent<MenuScreens>() == null) gameObject.AddComponent<MenuScreens>();
            BuildEnvironment();
        }

        void Start()
        {
            if (skipMenu)
            {
                MatchSettings.playerCivId = devPlayerCivId;
                MatchSettings.mapId       = devMapId;
                MatchSettings.difficulty  = devDifficulty;
                GameFlow.Instance.StartMatch();
            }
        }

        // ── Environment (persists across matches) ─────────────────────────

        /// <summary>
        /// The whole game is drawn by IMGUI (the map is one texture), so the camera
        /// only has to exist and clear the screen to black.
        /// </summary>
        void BuildEnvironment()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            cam.clearFlags      = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask     = 0;
            cam.orthographic    = true;
        }

        // ── Match lifecycle ───────────────────────────────────────────────

        public void TearDownMatch()
        {
            if (MatchRoot != null) Destroy(MatchRoot.gameObject);
            MatchRoot = null;
            Time.timeScale = 1f;
        }

        public void BuildMatch()
        {
            MatchRoot = new GameObject("== Deterrence Era Match ==").transform;

            var go = new GameObject("== Systems ==");
            go.transform.SetParent(MatchRoot, false);
            go.AddComponent<SimClock>();
            go.AddComponent<EventLog>();
            var match = go.AddComponent<Match>();

            int seed = fixedSeed != 0 ? fixedSeed : Random.Range(1, int.MaxValue);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            match.Build(seed);

            go.AddComponent<MapView>().Build(match.world);
            go.AddComponent<HUD>();
            Debug.Log($"[Deterrence] World built in {watch.ElapsedMilliseconds} ms.");
        }
    }
}
