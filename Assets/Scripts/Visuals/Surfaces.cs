using System.Collections.Generic;
using UnityEngine;

namespace Deterrence.Visuals
{
    /// <summary>
    /// Named physically based materials built on <see cref="ProcTex"/>. Every mesh in
    /// the game uses UVs measured in METRES, so a material's tiling is simply
    /// 1 / (metres per texture repeat) and a window is the same size on every building.
    ///
    /// Cached by key: one material per (surface, tint), shared by every object that
    /// uses it, which keeps the SRP batcher happy.
    /// </summary>
    public static class Surfaces
    {
        static readonly Dictionary<string, Material> _cache = new Dictionary<string, Material>();

        static Shader Lit => MaterialFactory.LitShader;

        /// <summary>A textured PBR surface, optionally tinted (multiplies the albedo).</summary>
        public static Material Get(string texId, Color? tint = null, float emission = 0f)
        {
            var t = tint ?? Color.white;
            string key = texId + "|" + ColorUtility.ToHtmlStringRGB(t) + "|" + emission.ToString("0.00");
            if (_cache.TryGetValue(key, out var m) && m != null) return m;

            var set = ProcTex.Get(texId);
            m = MaterialFactory.NewLit();
            m.name = "SC_" + texId;
            m.SetColor("_BaseColor", t);
            m.color = t;
            SetTex(m, "_BaseMap", set.albedo, set.tileMetres);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", set.albedo);

            m.SetTexture("_BumpMap", set.normal);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");

            m.SetTexture("_MetallicGlossMap", set.mask);
            m.SetFloat("_Metallic", 1f);
            m.SetFloat("_Smoothness", 1f);
            m.SetFloat("_GlossMapScale", 1f);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");

            if (set.emission != null && emission > 0f)
            {
                m.SetTexture("_EmissionMap", set.emission);
                m.SetColor("_EmissionColor", Color.white * emission);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            _cache[key] = m;
            return m;
        }

        /// <summary>A textured surface whose emission map glows in a given colour (team lights, windows).</summary>
        public static Material Glowing(string texId, Color tint, Color emission)
        {
            string key = texId + "|g|" + ColorUtility.ToHtmlStringRGB(tint) + "|" + ColorUtility.ToHtmlStringRGBA(emission) + emission.maxColorComponent.ToString("0.0");
            if (_cache.TryGetValue(key, out var m) && m != null) return m;
            var set = ProcTex.Get(texId);
            m = new Material(Get(texId, tint)) { name = "DE_" + texId + "_glow" };
            if (set.emission != null)
            {
                m.SetTexture("_EmissionMap", set.emission);
                m.SetColor("_EmissionColor", emission);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            _cache[key] = m;
            return m;
        }

        /// <summary>A flat painted surface (plastic, paint, fabric): colour, smoothness, metallic, optional glow.</summary>
        public static Material Paint(Color c, float smoothness = 0.35f, float metallic = 0f, float glow = 0f)
        {
            string key = "paint|" + ColorUtility.ToHtmlStringRGBA(c) + "|" + smoothness.ToString("0.00") + "|" + metallic.ToString("0.00") + "|" + glow.ToString("0.00");
            if (_cache.TryGetValue(key, out var m) && m != null) return m;
            m = MaterialFactory.NewLit();
            m.name = "SC_paint";
            m.SetColor("_BaseColor", c);
            m.color = c;
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (glow > 0f)
            {
                m.SetColor("_EmissionColor", c * glow);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            _cache[key] = m;
            return m;
        }

        /// <summary>
        /// The baked ground: a single non-repeating albedo/normal over the whole map,
        /// plus a repeating detail map so the grass still has texture up close.
        /// </summary>
        public static Material Ground(Texture2D albedo, Texture2D normal)
        {
            var m = MaterialFactory.NewLit();
            m.name = "SC_ground";
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseMap", albedo);
            m.SetTexture("_BumpMap", normal);
            m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_Smoothness", 0.12f);
            m.SetFloat("_Metallic", 0f);

            var detail = ProcTex.Get("grass_detail");
            if (m.HasProperty("_DetailAlbedoMap"))
            {
                m.SetTexture("_DetailAlbedoMap", detail.albedo);
                m.SetTexture("_DetailNormalMap", detail.normal);
                m.SetFloat("_DetailAlbedoMapScale", 1f);
                m.SetFloat("_DetailNormalMapScale", 0.8f);
                // Ground UVs span 0..1 over the whole map; repeat the detail every ~3 m.
                m.SetTextureScale("_DetailAlbedoMap", new Vector2(120f, 120f));
                m.EnableKeyword("_DETAIL_MULX2");
            }
            return m;
        }

        /// <summary>Transparent soft-particle material for smoke, steam and dust.</summary>
        public static Material Particles(Color c, bool additive)
        {
            string key = "fx|" + ColorUtility.ToHtmlStringRGBA(c) + (additive ? "|add" : "|alpha");
            if (_cache.TryGetValue(key, out var m) && m != null) return m;

            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            m = sh != null ? new Material(sh) : MaterialFactory.NewUnlit();
            m.name = "SC_fx";
            m.SetTexture("_BaseMap", ProcTex.Puff);
            m.mainTexture = ProcTex.Puff;
            m.SetColor("_BaseColor", c);
            m.color = c;
            m.SetFloat("_Surface", 1f);                                   // transparent
            m.SetFloat("_Blend", additive ? 2f : 0f);                     // 0 alpha, 2 additive
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            _cache[key] = m;
            return m;
        }

        static void SetTex(Material m, string prop, Texture tex, Vector2 tileMetres)
        {
            m.SetTexture(prop, tex);
            m.SetTextureScale(prop, new Vector2(1f / Mathf.Max(0.01f, tileMetres.x), 1f / Mathf.Max(0.01f, tileMetres.y)));
        }
    }
}
