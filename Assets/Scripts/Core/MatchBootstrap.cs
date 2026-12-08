using UnityEngine;
using Deterrence.Sim;
using Deterrence.UI;
using Deterrence.Visuals;
using Deterrence.Control;

namespace Deterrence.Core
{
    /// <summary>
    /// ── MATCH BOOTSTRAP ─────────────────────────────────────────────────
    /// Drop this on ONE empty GameObject in an empty scene and press Play — or do
    /// nothing at all: <see cref="AutoBoot"/> adds one to any scene that lacks it.
    /// It builds the camera, the lights and lens, and the 16-bit menu; on "Start"
    /// it builds the world, the clock, the 3D battlefield, the camera rig, the
    /// player's controls and the HD HUD. No prefabs, no scene wiring, no assets.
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

        Camera _cam;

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
            Application.runInBackground = true;   // an RTS keeps running behind an alt-tab
            BuildCamera();
            if (GetComponent<GraphicsSetup>() == null) gameObject.AddComponent<GraphicsSetup>();
            if (GetComponent<GameFlow>() == null)      gameObject.AddComponent<GameFlow>();
            if (GetComponent<MenuScreens>() == null)   gameObject.AddComponent<MenuScreens>();
            GraphicsSetup.Instance.ApplyMenu();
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

        void BuildCamera()
        {
            _cam = Camera.main;
            if (_cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                _cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            _cam.orthographic = false;
            _cam.cullingMask = ~0;
            _cam.cullingMask &= ~(1 << 30);   // the icon studio's layer
            GraphicsSetup.ConfigureCamera(_cam);
        }

        // ── Match lifecycle ───────────────────────────────────────────────

        public void TearDownMatch()
        {
            if (MatchRoot != null) Destroy(MatchRoot.gameObject);
            MatchRoot = null;
            var rig = _cam != null ? _cam.GetComponent<RTSCamera>() : null;
            if (rig != null) Destroy(rig);
            Time.timeScale = 1f;
            GameHud.MouseOverHud = false;
            if (GraphicsSetup.Instance != null) GraphicsSetup.Instance.ApplyMenu();
        }

        public void BuildMatch()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            MatchRoot = new GameObject("== Deterrence Era Match ==").transform;

            var sys = new GameObject("== Systems ==");
            sys.transform.SetParent(MatchRoot, false);
            sys.AddComponent<SimClock>();
            sys.AddComponent<EventLog>();
            var match = sys.AddComponent<Match>();
            int seed = fixedSeed != 0 ? fixedSeed : Random.Range(1, int.MaxValue);
            match.Build(seed);
            var w = match.world;
            long tSim = watch.ElapsedMilliseconds;

            var look = MapLook.For(w.map.id);
            GraphicsSetup.Instance.ApplyMap(look);
            long tSky = watch.ElapsedMilliseconds;

            var worldGo = new GameObject("== World ==");
            worldGo.transform.SetParent(MatchRoot, false);
            var terrain = worldGo.AddComponent<TerrainView>();
            terrain.Build(w, look);
            var fog = worldGo.AddComponent<FogOfWar>();
            fog.Build(w, terrain.mesh);
            var nodes = worldGo.AddComponent<NodeView>();
            nodes.Build(w, look, fog);
            var view = worldGo.AddComponent<WorldView>();
            var fx = worldGo.AddComponent<FxView>();
            fx.Build(w, view, fog);
            view.Build(w, fog, fx);
            long tWorld = watch.ElapsedMilliseconds;

            IconFactory.RenderAll(ArtKit.Col(w.Human.colour));

            var rig = _cam.GetComponent<RTSCamera>() ?? _cam.gameObject.AddComponent<RTSCamera>();
            var me = w.Human;
            rig.Init(w, me.startX, me.startZ - 3f);

            var ctl = new GameObject("== Player ==");
            ctl.transform.SetParent(MatchRoot, false);
            var cmd = ctl.AddComponent<Commander>();
            cmd.Init(w, view);
            var hud = ctl.AddComponent<GameHud>();
            hud.Init(w, cmd, view);

            Debug.Log($"[Deterrence] Match ready in {watch.ElapsedMilliseconds} ms (sim {tSim}, sky {tSky - tSim}, world {tWorld - tSky}, icons {watch.ElapsedMilliseconds - tWorld}).");
        }
    }
}
