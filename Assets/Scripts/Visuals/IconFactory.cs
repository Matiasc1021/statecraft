using System.Collections.Generic;
using UnityEngine;
using Deterrence.Sim;

namespace Deterrence.Visuals
{
    /// <summary>
    /// Renders a portrait of every unit and building model once, in the player's
    /// colours, for the command card and the selection panel. A throwaway camera
    /// on a layer of its own shoots each model three-quarter view against a
    /// transparent background into a small texture.
    /// </summary>
    public static class IconFactory
    {
        const int Layer = 30;
        const int Size = 128;
        static readonly Dictionary<string, Texture2D> _icons = new Dictionary<string, Texture2D>();

        public static Texture2D Unit(UnitKind k) => _icons.TryGetValue("u" + (int)k, out var t) ? t : null;
        public static Texture2D Building(BuildingKind k) => _icons.TryGetValue("b" + (int)k, out var t) ? t : null;

        public static void RenderAll(Color team)
        {
            _icons.Clear();
            var mats = ArtKit.Team(team);
            var root = new GameObject("Icon Studio");
            root.transform.position = new Vector3(0f, -600f, 0f);
            var camGo = new GameObject("Icon Camera");
            camGo.transform.SetParent(root.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = 26f;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
            var keyGo = new GameObject("Key"); keyGo.transform.SetParent(root.transform, false);
            var key = keyGo.AddComponent<Light>(); key.type = LightType.Point; key.range = 40f; key.intensity = 6f; key.color = new Color(1f, 0.95f, 0.9f);
            key.cullingMask = 1 << Layer;
            var rt = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            try
            {
                foreach (UnitKind k in System.Enum.GetValues(typeof(UnitKind)))
                {
                    var m = UnitArt.Get(k);
                    var go = new GameObject("u"); go.transform.SetParent(root.transform, false);
                    var body = ArtKit.Spawn(m.body, go.transform, mats, "b");
                    if (m.head != null) ArtKit.Spawn(m.head, body, mats, "h");
                    if (m.legs != null) foreach (var l in m.legs) ArtKit.Spawn(l, go.transform, mats, "l");
                    _icons["u" + (int)k] = Shoot(cam, key, go, 1.25f * m.scale);
                    Object.DestroyImmediate(go);
                }
                foreach (BuildingKind k in System.Enum.GetValues(typeof(BuildingKind)))
                {
                    var m = BuildingArt.Get(k);
                    var go = new GameObject("b"); go.transform.SetParent(root.transform, false);
                    var body = ArtKit.Spawn(m.body, go.transform, mats, "b");
                    if (m.spinner != null) ArtKit.Spawn(m.spinner, body, mats, "s");
                    if (m.head != null) ArtKit.Spawn(m.head, body, mats, "h");
                    if (m.crop != null) ArtKit.Spawn(m.crop, body, mats, "c");
                    float size = Content.Building(k).size;
                    _icons["b" + (int)k] = Shoot(cam, key, go, Mathf.Max(size * 0.62f, m.height * 0.55f));
                    Object.DestroyImmediate(go);
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[Deterrence] Icon rendering failed, using text icons: " + e.Message); }
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(root);
        }

        static Texture2D Shoot(Camera cam, Light key, GameObject model, float radius)
        {
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            var b = new Bounds(model.transform.position + Vector3.up * radius * 0.8f, Vector3.one);
            foreach (var r in model.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            var centre = b.center;
            float dist = b.extents.magnitude / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f;
            var dir = Quaternion.Euler(24f, 205f, 0f) * Vector3.forward;
            cam.transform.position = centre - dir * dist;
            cam.transform.rotation = Quaternion.LookRotation(dir);
            key.transform.position = centre + new Vector3(-dist * 0.6f, dist * 0.8f, -dist * 0.9f);
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = cam.targetTexture;
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            tex.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            tex.Apply(true);
            RenderTexture.active = prev;
            return tex;
        }
    }
}
