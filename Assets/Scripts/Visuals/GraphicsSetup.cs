using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Deterrence.Visuals
{
    /// <summary>
    /// ── LIGHT, SKY AND LENS ─────────────────────────────────────────────
    /// What makes a strategy game read as high-end is mostly light: a low sun
    /// with long soft shadows, coloured rim light from a second star, a sky that
    /// tints everything, haze that separates near from far, and a filmic lens
    /// (ACES, bloom on everything that glows, a touch of vignette).
    ///
    /// This component owns all of it. It is created once on the bootstrap object;
    /// <see cref="ApplyMap"/> re-lights the scene for each battlefield.
    ///
    /// Quality targets a mid-range GPU (tested budget: a Quadro T1000 / GTX 1650
    /// class card at 1080p): URP Forward+, 4× MSAA plus SMAA, 2048 shadow map with
    /// four cascades and soft shadows, HDR bloom. Drop <see cref="msaa"/> to 2 or
    /// shadowDistance to 140 if a weaker card struggles.
    /// </summary>
    public class GraphicsSetup : MonoBehaviour
    {
        public static GraphicsSetup Instance { get; private set; }

        [Header("Quality")]
        public int   msaa           = 4;
        public float shadowDistance = 190f;
        public int   targetFps      = 120;

        Light   _sun, _sun2, _sun3;
        Volume  _volume;
        Bloom   _bloom;
        ColorAdjustments _grade;
        Vignette _vignette;
        public MapLook Look { get; private set; }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(this); return; }
            Instance = this;
            ApplyQuality();
            BuildLights();
            BuildVolume();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        // ── Pipeline ──────────────────────────────────────────────────────

        void ApplyQuality()
        {
            Application.targetFrameRate = targetFps;
            QualitySettings.vSyncCount = 0;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) { Debug.LogWarning("[Deterrence] URP asset not active — graphics settings skipped."); return; }
            urp.msaaSampleCount = msaa;
            urp.supportsHDR     = true;
            urp.renderScale     = 1f;
            urp.shadowDistance  = shadowDistance;
            urp.shadowCascadeCount = 4;
        }

        /// <summary>Post-processing and SMAA on the main camera (call again if the camera is replaced).</summary>
        public static void ConfigureCamera(Camera cam)
        {
            if (cam == null) return;
            cam.allowHDR = true;
            cam.allowMSAA = true;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane  = 2000f;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            data.renderShadows = true;
            data.requiresDepthTexture = true;
        }

        // ── Lights ────────────────────────────────────────────────────────

        void BuildLights()
        {
            _sun  = MakeLight("Sun", true);
            _sun2 = MakeLight("Second Star", false);
            _sun3 = MakeLight("Third Star", false);
            RenderSettings.sun = _sun;
        }

        Light MakeLight(string name, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.85f;
            l.shadowBias = 0.04f;
            l.shadowNormalBias = 0.35f;
            l.enabled = false;
            return l;
        }

        // ── Volume ────────────────────────────────────────────────────────

        void BuildVolume()
        {
            var go = new GameObject("Post Processing");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 10f;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "DE_PostFX";

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);

            _bloom = profile.Add<Bloom>(true);
            _bloom.threshold.Override(1.0f);
            _bloom.intensity.Override(0.8f);
            _bloom.scatter.Override(0.68f);
            _bloom.highQualityFiltering.Override(true);

            _grade = profile.Add<ColorAdjustments>(true);
            _grade.postExposure.Override(0.2f);
            _grade.contrast.Override(15f);
            _grade.saturation.Override(8f);

            _vignette = profile.Add<Vignette>(true);
            _vignette.intensity.Override(0.24f);
            _vignette.smoothness.Override(0.5f);

            var ca = profile.Add<ChromaticAberration>(true);
            ca.intensity.Override(0.06f);

            var grain = profile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(0.12f);

            var lgg = profile.Add<ShadowsMidtonesHighlights>(true);
            lgg.shadows.Override(new Vector4(0.98f, 1f, 1.04f, 0f));

            _volume.sharedProfile = profile;
        }

        // ── Per map ───────────────────────────────────────────────────────

        public void ApplyMap(MapLook look)
        {
            Look = look;
            Set(_sun,  look.sunEuler,  look.sunColour,  look.sunIntensity);
            Set(_sun2, look.sun2Euler, look.sun2Colour, look.sun2Intensity);
            Set(_sun3, look.sun3Euler, look.sun3Colour, look.sun3Intensity);

            var sky = SkyBuilder.Build(look);
            if (sky != null) RenderSettings.skybox = sky;

            RenderSettings.ambientMode         = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor     = look.ambientSky;
            RenderSettings.ambientEquatorColor = look.ambientEquator;
            RenderSettings.ambientGroundColor  = look.ambientGround;
            RenderSettings.ambientIntensity    = 1f;

            RenderSettings.fog              = true;
            RenderSettings.fogMode          = FogMode.Linear;
            RenderSettings.fogColor         = look.fog;
            RenderSettings.fogStartDistance = look.fogStart;
            RenderSettings.fogEndDistance   = look.fogEnd;

            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity   = 0.85f;
            DynamicGI.UpdateEnvironment();

            _bloom.intensity.Override(look.bloom);
            _bloom.tint.Override(look.bloomTint);
            _grade.postExposure.Override(look.exposure);
            _grade.contrast.Override(look.contrast);
            _grade.saturation.Override(look.saturation);

            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.Skybox;
                ConfigureCamera(cam);
            }
        }

        static void Set(Light l, Vector3 euler, Color c, float intensity)
        {
            l.enabled = intensity > 0.001f;
            l.transform.rotation = Quaternion.Euler(euler);
            l.color = c;
            l.intensity = intensity;
        }

        /// <summary>Menus: no world on screen, so turn the lights off and clear to black.</summary>
        public void ApplyMenu()
        {
            if (_sun != null) { _sun.enabled = false; _sun2.enabled = false; _sun3.enabled = false; }
            var cam = Camera.main;
            if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; }
        }

        /// <summary>Short screen-space punch for big explosions (missiles).</summary>
        public void Flash(float strength)
        {
            _flash = Mathf.Max(_flash, strength);
        }

        float _flash;

        void Update()
        {
            if (_flash <= 0f || Look == null) return;
            _flash = Mathf.Max(0f, _flash - Time.unscaledDeltaTime * 1.6f);
            _grade.postExposure.Override(Look.exposure + _flash * 1.4f);
            _bloom.intensity.Override(Look.bloom + _flash * 3f);
        }
    }
}
