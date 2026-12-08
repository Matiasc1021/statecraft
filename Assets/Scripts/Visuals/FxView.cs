using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Deterrence.Sim;
using Deterrence.Core;

namespace Deterrence.Visuals
{
    /// <summary>
    /// ── EFFECTS ─────────────────────────────────────────────────────────
    /// Turns the sim's FxEvents into light and motion: tracer bolts in the
    /// shooter's colour, muzzle flashes, sparks, explosions with debris, missile
    /// arcs with smoke trails, nuclear-scale blasts with a shockwave ring and a
    /// screen flash, and the Era-up pulse. Pooled where it matters (tracers,
    /// flash lights) so a big fight does not allocate.
    /// </summary>
    public class FxView : MonoBehaviour
    {
        World _w;
        WorldView _view;
        FogOfWar _fog;

        sealed class Tracer { public LineRenderer lr; public float t, life; public Vector3 a, b; public Color c; }
        readonly List<Tracer> _tracers = new List<Tracer>();
        readonly Stack<Tracer> _freeTracers = new Stack<Tracer>();

        sealed class Flash { public Light l; public float t, life, peak; }
        readonly List<Flash> _flashes = new List<Flash>();
        readonly Stack<Flash> _freeFlashes = new Stack<Flash>();
        const int MaxFlashes = 10;

        sealed class Flight
        {
            public Transform body; public TrailRenderer trail;
            public Vector3 from, to; public float t, duration; public MissileKind kind; public int owner;
        }
        readonly List<Flight> _flights = new List<Flight>();

        sealed class Wave { public Transform t; public Material m; public float age, life, radius; public Color c; }
        readonly List<Wave> _waves = new List<Wave>();

        Material _tracerMat, _missileMat, _waveMat;
        Mesh _ringMesh;

        public void Build(World w, WorldView view, FogOfWar fog)
        {
            _w = w; _view = view; _fog = fog;
            _tracerMat = Surfaces.Particles(Color.white, true);
            _missileMat = Surfaces.Paint(new Color(0.85f, 0.86f, 0.9f), 0.7f, 0.8f, 0f);
            var mb = new MeshBuilder();
            _waveMat = MaterialFactory.NewUnlit();
            _waveMat.SetFloat("_Surface", 1f); _waveMat.SetFloat("_Blend", 2f);
            _waveMat.SetOverrideTag("RenderType", "Transparent");
            _waveMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); _waveMat.SetInt("_DstBlend", (int)BlendMode.One); _waveMat.SetInt("_ZWrite", 0);
            _waveMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _waveMat.renderQueue = (int)RenderQueue.Transparent;
            _waveMat.SetTexture("_BaseMap", RingTexture());
            mb.Ring(_waveMat, Vector3.zero, 0.0f, 1f, 64);
            _ringMesh = mb.BuildMesh("FxRing");
            // UVs from Ring: u around, v 0 inner..1 outer; our ring texture is radial in v.
        }

        static Texture2D RingTexture()
        {
            var t = new Texture2D(4, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
            {
                float v = y / 63f;
                float a = Mathf.Exp(-Mathf.Pow((v - 0.9f) / 0.07f, 2f)) + 0.15f * v * v;
                for (int x = 0; x < 4; x++) t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
            }
            t.Apply();
            return t;
        }

        Vector3 At(float x, float z, float up) => new Vector3(x, _w.HeightAt(x, z) + up, z);

        Color TeamColour(int owner)
        {
            var p = _w.P(owner);
            return p != null ? ArtKit.Col(p.colour) : new Color(1f, 0.9f, 0.7f);
        }

        // ── Events ────────────────────────────────────────────────────────

        public void Handle(FxEvent e)
        {
            bool seen = _fog == null || _fog.Visible(e.x, e.z) || _fog.Visible(e.tx, e.tz);
            switch (e.kind)
            {
                case FxKind.Shot:
                {
                    if (!seen) return;
                    Vector3 from, to;
                    var uv = _view.UnitViewOf(e.sourceId);
                    if (uv != null) { from = uv.MuzzleWorld; uv.Fired(); }
                    else { var bv = _view.BuildingViewOf(e.sourceId); from = bv != null ? bv.Top - Vector3.up * 0.4f : At(e.x, e.z, 1.5f); }
                    var tv = _view.UnitViewOf(e.targetId);
                    var tb = tv == null ? _view.BuildingViewOf(e.targetId) : null;
                    to = tv != null ? tv.Centre : tb != null ? tb.transform.position + Vector3.up * tb.Height * 0.5f : At(e.tx, e.tz, 0.8f);
                    to += Random.insideUnitSphere * 0.15f;
                    var c = TeamColour(e.owner);
                    bool heavy = e.variant == (int)UnitKind.Breaker;
                    AddTracer(from, to, Color.Lerp(c, Color.white, 0.35f) * (heavy ? 6f : 3.5f), heavy ? 0.25f : 0.09f, heavy ? 0.16f : 0.05f);
                    AddFlash(from, Color.Lerp(c, Color.white, 0.5f), heavy ? 6f : 2.2f, heavy ? 6f : 3f, 0.07f);
                    if (heavy) { Sparks(to, new Color(0.6f, 0.85f, 1f), 18, 4f); AddFlash(to, new Color(0.6f, 0.85f, 1f), 8f, 7f, 0.15f); Sfx.World(Sfx.WorldKind.Arc, to); }
                    else { Sparks(to, Color.Lerp(c, Color.white, 0.5f), 4, 2f); Sfx.World(Sfx.WorldKind.Shot, from); }
                    break;
                }
                case FxKind.Melee:
                {
                    if (!seen) return;
                    var uv = _view.UnitViewOf(e.sourceId); uv?.Fired();
                    var tv = _view.UnitViewOf(e.targetId);
                    var p = tv != null ? tv.Centre : At(e.tx, e.tz, 0.8f);
                    Sparks(p, new Color(1f, 0.8f, 0.5f), 6, 2.5f);
                    Sfx.World(Sfx.WorldKind.Hit, p);
                    break;
                }
                case FxKind.Death:
                {
                    if (!seen) return;
                    var p = At(e.x, e.z, 0.7f);
                    Fx.Explosion(p, transform, e.variant == (int)UnitKind.Drone ? 0.25f : e.variant >= (int)UnitKind.Strider ? 0.6f : 0.35f);
                    Debris(p, TeamColour(e.owner), 6);
                    Sfx.World(Sfx.WorldKind.Boom, p);
                    break;
                }
                case FxKind.BuildingDeath:
                {
                    if (!seen && !(_fog != null && _fog.Explored(e.x, e.z))) return;
                    var p = At(e.x, e.z, 1f);
                    Fx.Explosion(p, transform, 0.6f + e.radius * 0.35f);
                    Debris(p, TeamColour(e.owner), 14 + (int)e.radius * 3);
                    AddWave(At(e.x, e.z, 0.2f), new Color(1f, 0.6f, 0.3f), e.radius * 2.5f, 0.8f);
                    Sfx.World(Sfx.WorldKind.BigBoom, p);
                    RTSCamera.Instance?.Shake(0.25f, p);
                    break;
                }
                case FxKind.MissileLaunch: Launch(e); break;
                case FxKind.MissileImpact: Impact(e); break;
                case FxKind.Intercept:
                {
                    var p = At(e.tx, e.tz, 26f);
                    Fx.Explosion(p, transform, 1.2f);
                    AddFlash(p, new Color(1f, 0.85f, 0.6f), 20f, 40f, 0.5f);
                    AddTracer(At(e.x, e.z, 2f), p, new Color(1f, 0.9f, 0.6f) * 6f, 0.35f, 0.12f);
                    for (int i = _flights.Count - 1; i >= 0; i--)
                        if (Vector3.Distance(_flights[i].to, At(e.tx, e.tz, 0f)) < 2f) EndFlight(i);
                    Sfx.World(Sfx.WorldKind.BigBoom, p);
                    break;
                }
                case FxKind.Completed:
                {
                    if (e.owner != _w.humanId && !seen) return;
                    var p = At(e.x, e.z, 0.3f);
                    if (e.variant >= 1000)
                    {
                        // Era advance: a big pulse of the civ's colour.
                        AddWave(p, TeamColour(e.owner), 22f, 2.2f);
                        AddWave(p, Color.white, 12f, 1.4f);
                        AddFlash(p + Vector3.up * 5f, TeamColour(e.owner), 14f, 30f, 1.2f);
                        if (e.owner == _w.humanId) Sfx.Play(Sfx.Kind.Victory);
                    }
                    else
                    {
                        AddWave(p, TeamColour(e.owner), 4f, 0.7f);
                        Sparks(p + Vector3.up, TeamColour(e.owner), 14, 3f);
                        if (e.owner == _w.humanId) Sfx.Play(Sfx.Kind.Success);
                    }
                    break;
                }
                case FxKind.Tesseract:
                {
                    var p = At(e.x, e.z, 1.5f);
                    AddWave(At(e.x, e.z, 0.2f), new Color(0.5f, 0.9f, 1f), 18f, 1.6f);
                    AddFlash(p, new Color(0.5f, 0.9f, 1f), 16f, 30f, 1.5f);
                    break;
                }
            }
        }

        // ── Missiles ──────────────────────────────────────────────────────

        void Launch(FxEvent e)
        {
            var bv = _view.BuildingViewOf(_w.missiles.Count > 0 ? _w.missiles[_w.missiles.Count - 1].siloId : 0);
            bv?.Launched();
            var go = new GameObject("Missile in flight");
            go.transform.SetParent(transform, false);
            var mb = new MeshBuilder();
            float s = e.variant == (int)MissileKind.Dimensional ? 0f : 1f;
            mb.Lathe(_missileMat, Vector3.zero, new[] { new Vector2(0.25f, 0f), new Vector2(0.3f, 0.3f), new Vector2(0.3f, 2.4f), new Vector2(0.001f, 3.2f) }, 12, false);
            var body = mb.ToObject("Body", go.transform, false);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.transform.localPosition = new Vector3(0f, 0f, -1.6f);
            body.SetActive(s > 0f);
            var trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Surfaces.Particles(Color.white, false);
            trail.time = 3.5f; trail.minVertexDistance = 0.6f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 3.5f));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.8f, 0.5f), 0f), new GradientColorKey(new Color(0.55f, 0.55f, 0.58f), 0.15f), new GradientColorKey(new Color(0.4f, 0.4f, 0.42f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.2f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = g;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.7f, 0.4f); l.range = 12f; l.intensity = 5f; l.shadows = LightShadows.None;
            var from = At(e.x, e.z, 1f); var to = At(e.tx, e.tz, 0f);
            go.transform.position = from;
            _flights.Add(new Flight { body = go.transform, trail = trail, from = from, to = to, duration = Mathf.Max(0.5f, e.radius), kind = (MissileKind)e.variant, owner = e.owner });
            if (e.variant != (int)MissileKind.Dimensional)
            {
                Fx.Explosion(from, transform, 0.5f);
                Sfx.World(Sfx.WorldKind.Launch, from, true);
            }
        }

        void Impact(FxEvent e)
        {
            var p = At(e.x, e.z, 0.5f);
            bool dim = e.variant == (int)MissileKind.Dimensional;
            float r = e.radius;
            var col = dim ? new Color(0.5f, 0.9f, 1f) : new Color(1f, 0.62f, 0.3f);
            Fx.Explosion(p, transform, r * 0.45f);
            Fx.Explosion(p + Vector3.up * r * 0.4f, transform, r * 0.3f);
            AddWave(At(e.x, e.z, 0.3f), col, r * 2.6f, 1.6f);
            AddWave(At(e.x, e.z, 0.6f), Color.white, r * 1.4f, 0.7f);
            AddFlash(p + Vector3.up * r * 0.5f, col, 40f, r * 6f, 1.6f);
            Debris(p, new Color(0.3f, 0.28f, 0.26f), 30);
            float d = Camera.main != null ? Vector3.Distance(Camera.main.transform.position, p) : 50f;
            GraphicsSetup.Instance?.Flash(Mathf.Clamp01(1.2f - d / 220f) * (dim ? 1f : 0.7f));
            RTSCamera.Instance?.Shake(Mathf.Clamp01(r / 10f), p);
            Sfx.World(Sfx.WorldKind.Nuke, p, true);
            for (int i = _flights.Count - 1; i >= 0; i--)
                if (Vector3.Distance(_flights[i].to, At(e.x, e.z, 0f)) < r + 2f && _flights[i].t >= _flights[i].duration - 0.3f) EndFlight(i);
        }

        void EndFlight(int i)
        {
            var f = _flights[i];
            _flights.RemoveAt(i);
            if (f.body == null) return;
            f.trail.emitting = false;
            var l = f.body.GetComponent<Light>(); if (l != null) l.enabled = false;
            foreach (Transform c in f.body) c.gameObject.SetActive(false);
            Destroy(f.body.gameObject, f.trail.time);
        }

        // ── Primitives ────────────────────────────────────────────────────

        void AddTracer(Vector3 a, Vector3 b, Color c, float life, float width)
        {
            var t = _freeTracers.Count > 0 ? _freeTracers.Pop() : NewTracer();
            t.a = a; t.b = b; t.c = c; t.t = 0f; t.life = life;
            t.lr.widthMultiplier = width;
            t.lr.SetPosition(0, a); t.lr.SetPosition(1, b);
            t.lr.enabled = true;
            _tracers.Add(t);
        }

        Tracer NewTracer()
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = _tracerMat; lr.positionCount = 2; lr.useWorldSpace = true;
            lr.shadowCastingMode = ShadowCastingMode.Off; lr.receiveShadows = false;
            lr.numCapVertices = 2;
            return new Tracer { lr = lr };
        }

        void AddFlash(Vector3 p, Color c, float intensity, float range, float life)
        {
            Flash f;
            if (_freeFlashes.Count > 0) f = _freeFlashes.Pop();
            else if (_flashes.Count < MaxFlashes)
            {
                var go = new GameObject("Flash"); go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>(); l.type = LightType.Point; l.shadows = LightShadows.None;
                f = new Flash { l = l };
            }
            else return;
            f.l.transform.position = p; f.l.color = c; f.l.range = range; f.l.intensity = intensity; f.l.enabled = true;
            f.t = 0f; f.life = life; f.peak = intensity;
            _flashes.Add(f);
        }

        void AddWave(Vector3 p, Color c, float radius, float life)
        {
            var go = new GameObject("Wave");
            go.transform.SetParent(transform, false);
            go.transform.position = p;
            go.AddComponent<MeshFilter>().sharedMesh = _ringMesh;
            var r = go.AddComponent<MeshRenderer>();
            var m = new Material(_waveMat);
            r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            _waves.Add(new Wave { t = go.transform, m = m, life = life, radius = radius, c = c * 3f });
        }

        void Sparks(Vector3 p, Color c, int count, float speed)
        {
            var go = new GameObject("Sparks");
            go.transform.SetParent(transform, false);
            go.transform.position = p;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.duration = 0.1f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            main.startColor = c * 3f; main.gravityModifier = 0.8f; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.05f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = _tracerMat; r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.06f; r.lengthScale = 1f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        void Debris(Vector3 p, Color c, int count)
        {
            var go = new GameObject("Debris");
            go.transform.SetParent(transform, false);
            go.transform.position = p;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.duration = 0.1f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
            main.startColor = Color.Lerp(c, new Color(0.2f, 0.2f, 0.22f), 0.5f); main.gravityModifier = 2f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation3D = true;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.3f;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-6f, 6f); rot.y = new ParticleSystem.MinMaxCurve(-6f, 6f); rot.z = new ParticleSystem.MinMaxCurve(-6f, 6f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            r.sharedMaterial = Surfaces.Get("hull_dark", Color.white);
            r.shadowCastingMode = ShadowCastingMode.On;
            ps.Play();
        }

        // ── Frame ─────────────────────────────────────────────────────────

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = _tracers.Count - 1; i >= 0; i--)
            {
                var t = _tracers[i];
                t.t += dt;
                float k = 1f - t.t / t.life;
                if (k <= 0f) { t.lr.enabled = false; _tracers.RemoveAt(i); _freeTracers.Push(t); continue; }
                // The bolt travels: its tail catches up with the head.
                float head = Mathf.Clamp01(t.t / (t.life * 0.4f)), tail = Mathf.Clamp01((t.t - t.life * 0.2f) / (t.life * 0.8f));
                t.lr.SetPosition(0, Vector3.Lerp(t.a, t.b, tail));
                t.lr.SetPosition(1, Vector3.Lerp(t.a, t.b, head));
                t.lr.startColor = t.c * k; t.lr.endColor = t.c;
            }
            for (int i = _flashes.Count - 1; i >= 0; i--)
            {
                var f = _flashes[i];
                f.t += dt;
                float k = 1f - f.t / f.life;
                if (k <= 0f) { f.l.enabled = false; _flashes.RemoveAt(i); _freeFlashes.Push(f); continue; }
                f.l.intensity = f.peak * k * k;
            }
            for (int i = _flights.Count - 1; i >= 0; i--)
            {
                var f = _flights[i];
                if (f.body == null) { _flights.RemoveAt(i); continue; }
                f.t += dt;
                float u = Mathf.Clamp01(f.t / f.duration);
                float dist = Vector3.Distance(f.from, f.to);
                float arc = Mathf.Max(18f, dist * 0.45f);
                var pos = Vector3.Lerp(f.from, f.to, u) + Vector3.up * (4f * arc * u * (1f - u));
                var next = Vector3.Lerp(f.from, f.to, Mathf.Min(1f, u + 0.01f)) + Vector3.up * (4f * arc * (u + 0.01f) * (1f - u - 0.01f));
                f.body.position = pos;
                if ((next - pos).sqrMagnitude > 0.0001f) f.body.rotation = Quaternion.LookRotation(next - pos);
                if (u >= 1f) EndFlight(i);
            }
            for (int i = _waves.Count - 1; i >= 0; i--)
            {
                var wv = _waves[i];
                wv.age += dt;
                float k = wv.age / wv.life;
                if (k >= 1f) { Destroy(wv.t.gameObject); Destroy(wv.m); _waves.RemoveAt(i); continue; }
                float r = wv.radius * (1f - Mathf.Pow(1f - k, 3f));
                wv.t.localScale = new Vector3(r, 1f, r);
                var c = wv.c; c.a = (1f - k) * (1f - k);
                wv.m.SetColor("_BaseColor", c);
            }
        }
    }
}
