using UnityEngine;

namespace Deterrence.Visuals
{
    /// <summary>
    /// The art direction of one battlefield in one place: ground and rock colours,
    /// what glows in the hazards, the suns, the ambient light, the haze and the sky.
    /// TerrainView, SkyBuilder and GraphicsSetup all read from here, so a map's look
    /// is tuned by editing one block of numbers.
    /// </summary>
    public sealed class MapLook
    {
        public string id;

        // Ground
        public Color ground, groundAlt, rough, rim, hazard, cliff;
        public float groundSmooth, roughSmooth, hazardSmooth;
        public Color rimGlow, hazardGlow;      // emission (HDR)
        public float hazardLightRange = 26f;

        // Light
        public Vector3 sunEuler;
        public Color   sunColour;
        public float   sunIntensity;
        public Vector3 sun2Euler, sun3Euler;
        public Color   sun2Colour, sun3Colour;
        public float   sun2Intensity, sun3Intensity;
        public Color   ambientSky, ambientEquator, ambientGround;

        // Air
        public Color fog;
        public float fogStart, fogEnd;
        public float exposure, contrast, saturation, bloom;
        public Color bloomTint;

        // Sky
        public Color skyTop, skyHorizon, nebulaA, nebulaB;
        public float starDensity;

        public static MapLook For(string mapId)
        {
            switch (mapId)
            {
                case "black_domain": return BlackDomain();
                case "pluto":        return Pluto();
                default:             return ThreeSuns();
            }
        }

        static MapLook BlackDomain() => new MapLook
        {
            id = "black_domain",
            ground = new Color(0.115f, 0.105f, 0.14f), groundAlt = new Color(0.17f, 0.15f, 0.20f), rough = new Color(0.07f, 0.065f, 0.085f),
            rim = new Color(0.05f, 0.04f, 0.07f), hazard = new Color(0.005f, 0.005f, 0.01f), cliff = new Color(0.10f, 0.09f, 0.12f),
            groundSmooth = 0.62f, roughSmooth = 0.35f, hazardSmooth = 0.95f,
            rimGlow = new Color(0.55f, 0.18f, 1.0f) * 2.2f, hazardGlow = new Color(0.9f, 0.45f, 1.0f) * 0.3f,
            sunEuler = new Vector3(34f, 132f, 0f), sunColour = new Color(0.78f, 0.84f, 1.0f), sunIntensity = 1.35f,
            sun2Euler = new Vector3(18f, 320f, 0f), sun2Colour = new Color(0.62f, 0.30f, 1.0f), sun2Intensity = 0.65f,
            sun3Euler = new Vector3(60f, 40f, 0f), sun3Colour = Color.black, sun3Intensity = 0f,
            ambientSky = new Color(0.16f, 0.13f, 0.28f), ambientEquator = new Color(0.10f, 0.08f, 0.16f), ambientGround = new Color(0.04f, 0.03f, 0.07f),
            fog = new Color(0.05f, 0.035f, 0.10f), fogStart = 120f, fogEnd = 420f,
            exposure = 0.75f, contrast = 18f, saturation = 12f, bloom = 0.9f, bloomTint = new Color(0.85f, 0.75f, 1f),
            skyTop = new Color(0.005f, 0.004f, 0.012f), skyHorizon = new Color(0.06f, 0.03f, 0.10f),
            nebulaA = new Color(0.45f, 0.12f, 0.70f), nebulaB = new Color(0.10f, 0.20f, 0.60f), starDensity = 1.0f,
        };

        static MapLook ThreeSuns() => new MapLook
        {
            id = "three_suns",
            ground = new Color(0.46f, 0.30f, 0.18f), groundAlt = new Color(0.56f, 0.40f, 0.24f), rough = new Color(0.20f, 0.13f, 0.10f),
            rim = new Color(0.10f, 0.06f, 0.04f), hazard = new Color(1.0f, 0.55f, 0.15f), cliff = new Color(0.30f, 0.19f, 0.13f),
            groundSmooth = 0.18f, roughSmooth = 0.22f, hazardSmooth = 0.6f,
            rimGlow = new Color(1.0f, 0.35f, 0.05f) * 1.6f, hazardGlow = new Color(1.0f, 0.55f, 0.12f) * 6f,
            sunEuler = new Vector3(46f, 150f, 0f), sunColour = new Color(1.0f, 0.86f, 0.62f), sunIntensity = 1.75f,
            sun2Euler = new Vector3(22f, 40f, 0f), sun2Colour = new Color(1.0f, 0.36f, 0.18f), sun2Intensity = 0.7f,
            sun3Euler = new Vector3(30f, 270f, 0f), sun3Colour = new Color(0.55f, 0.72f, 1.0f), sun3Intensity = 0.45f,
            ambientSky = new Color(0.55f, 0.40f, 0.32f), ambientEquator = new Color(0.40f, 0.27f, 0.19f), ambientGround = new Color(0.16f, 0.10f, 0.07f),
            fog = new Color(0.55f, 0.32f, 0.18f), fogStart = 140f, fogEnd = 520f,
            exposure = 0.45f, contrast = 16f, saturation = 10f, bloom = 0.75f, bloomTint = new Color(1f, 0.85f, 0.7f),
            skyTop = new Color(0.10f, 0.05f, 0.08f), skyHorizon = new Color(0.85f, 0.45f, 0.22f),
            nebulaA = new Color(0.9f, 0.4f, 0.2f), nebulaB = new Color(0.5f, 0.2f, 0.4f), starDensity = 0.35f,
        };

        static MapLook Pluto() => new MapLook
        {
            id = "pluto",
            ground = new Color(0.74f, 0.77f, 0.82f), groundAlt = new Color(0.62f, 0.50f, 0.42f), rough = new Color(0.36f, 0.40f, 0.48f),
            rim = new Color(0.50f, 0.62f, 0.78f), hazard = new Color(0.02f, 0.05f, 0.10f), cliff = new Color(0.45f, 0.50f, 0.58f),
            groundSmooth = 0.45f, roughSmooth = 0.3f, hazardSmooth = 0.9f,
            rimGlow = new Color(0.25f, 0.6f, 1.0f) * 0.25f, hazardGlow = new Color(0.2f, 0.55f, 1.0f) * 1.4f,
            sunEuler = new Vector3(24f, 118f, 0f), sunColour = new Color(1.0f, 0.97f, 0.92f), sunIntensity = 1.45f,
            sun2Euler = new Vector3(40f, 300f, 0f), sun2Colour = new Color(0.55f, 0.65f, 0.85f), sun2Intensity = 0.25f,
            sun3Euler = new Vector3(60f, 40f, 0f), sun3Colour = Color.black, sun3Intensity = 0f,
            ambientSky = new Color(0.30f, 0.38f, 0.55f), ambientEquator = new Color(0.22f, 0.26f, 0.36f), ambientGround = new Color(0.10f, 0.11f, 0.15f),
            fog = new Color(0.30f, 0.38f, 0.52f), fogStart = 150f, fogEnd = 560f,
            exposure = 0.3f, contrast = 14f, saturation = 4f, bloom = 0.55f, bloomTint = new Color(0.8f, 0.9f, 1f),
            skyTop = new Color(0.004f, 0.006f, 0.014f), skyHorizon = new Color(0.10f, 0.13f, 0.22f),
            nebulaA = new Color(0.25f, 0.35f, 0.7f), nebulaB = new Color(0.55f, 0.45f, 0.40f), starDensity = 0.9f,
        };
    }
}
