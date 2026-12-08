using UnityEngine;
using Deterrence.Sim;

namespace Deterrence.Visuals
{
    /// <summary>
    /// The 3D body of one unit. Interpolates between sim ticks, sits on the
    /// terrain, turns smoothly, walks (legs), hovers (bob), carries cargo and
    /// shows a working beam while gathering or building.
    /// </summary>
    public class UnitView : MonoBehaviour
    {
        public Unit unit;
        UnitArt.Model _model;
        Transform _body, _head;
        Transform[] _legs;
        Transform _cargo;
        LineRenderer _beam;
        Renderer[] _renderers;
        World _w;

        public Vector3 prev, cur;
        float _yaw, _walk, _recoil, _hoverSeed;
        bool _shown = true;
        public Vector3 MuzzleWorld => (_head != null ? _head : _body).TransformPoint(_model.muzzle);
        public Vector3 Centre => transform.position + Vector3.up * 0.8f;

        static Material _beamMat;
        static readonly Material[] _cargoMats = new Material[4];

        public void Init(World w, Unit u, Material[] team)
        {
            _w = w; unit = u;
            _model = UnitArt.Get(u.kind);
            transform.localScale = Vector3.one * _model.scale;
            _body = ArtKit.Spawn(_model.body, transform, team, "Body");
            if (_model.head != null) _head = ArtKit.Spawn(_model.head, _body, team, "Head");
            if (_model.legs != null)
            {
                _legs = new Transform[_model.legs.Length];
                for (int i = 0; i < _legs.Length; i++) _legs[i] = ArtKit.Spawn(_model.legs[i], transform, team, "Leg" + i);
            }
            if (u.kind == UnitKind.Drone)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(_body, false);
                c.transform.localPosition = new Vector3(0f, 0.36f, 0.32f);
                c.transform.localScale = new Vector3(0.22f, 0.18f, 0.22f);
                _cargo = c.transform;
                _cargo.gameObject.SetActive(false);

                var bgo = new GameObject("Beam");
                bgo.transform.SetParent(transform, false);
                _beam = bgo.AddComponent<LineRenderer>();
                if (_beamMat == null) _beamMat = Surfaces.Particles(Color.white, true);
                _beam.sharedMaterial = _beamMat;
                _beam.widthMultiplier = 0.06f;
                _beam.positionCount = 2;
                _beam.useWorldSpace = true;
                _beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _beam.enabled = false;
            }
            _renderers = GetComponentsInChildren<Renderer>(true);
            cur = prev = Ground(u.x, u.z);
            transform.position = cur;
            _yaw = u.facing * Mathf.Rad2Deg;
            _hoverSeed = u.id * 0.37f;
        }

        Vector3 Ground(float x, float z) => new Vector3(x, _w.HeightAt(x, z), z);

        public void OnTick()
        {
            prev = cur;
            cur = Ground(unit.x, unit.z);
            if ((cur - prev).sqrMagnitude > 4f) prev = cur;   // teleports (pushed out of a footprint)
        }

        public void Fired() => _recoil = 1f;

        public void SetShown(bool shown)
        {
            if (shown == _shown) return;
            _shown = shown;
            foreach (var r in _renderers) if (r != null) r.enabled = shown;
            if (!shown && _beam != null) _beam.enabled = false;
        }

        public void Frame(float alpha, float dt, float time)
        {
            var p = Vector3.Lerp(prev, cur, alpha);
            float targetYaw = unit.facing * Mathf.Rad2Deg;
            _yaw = Mathf.LerpAngle(_yaw, targetYaw, 1f - Mathf.Exp(-12f * dt));

            if (_model.hover)
            {
                p.y += 0.06f * Mathf.Sin(time * 2.6f + _hoverSeed);
                float bank = Mathf.Clamp(Mathf.DeltaAngle(_yaw, targetYaw) * 0.4f, -15f, 15f);
                _body.localRotation = Quaternion.Euler(unit.moving ? 6f : 0f, 0f, -bank);
            }
            transform.SetPositionAndRotation(p, Quaternion.Euler(0f, _yaw, 0f));

            // Walk cycle.
            if (_legs != null)
            {
                if (unit.moving) _walk += dt * unit.def.speed * 2.6f;
                float amp = unit.moving ? 28f : 0f;
                for (int i = 0; i < _legs.Length; i++)
                {
                    float a = Mathf.Sin(_walk + _model.legPhase[i]) * amp;
                    _legs[i].localRotation = Quaternion.Slerp(_legs[i].localRotation, Quaternion.Euler(a, 0f, 0f), 1f - Mathf.Exp(-18f * dt));
                }
                float bob = unit.moving ? Mathf.Abs(Mathf.Sin(_walk)) * 0.05f : 0f;
                _body.localPosition = new Vector3(0f, bob, 0f);
            }

            // Recoil / work jitter.
            _recoil = Mathf.Max(0f, _recoil - dt * 6f);
            var back = -Vector3.forward * 0.08f * _recoil;
            if (_head != null)
            {
                _head.localPosition = _model.head.pivot + back;
                var t = _w.Get(unit.targetId);
                if (t != null && (unit.order == OrderKind.Attack || unit.order == OrderKind.AttackMove))
                {
                    var dir = new Vector3(t.x - unit.x, 0f, t.z - unit.z);
                    if (dir.sqrMagnitude > 0.01f)
                    {
                        var local = Quaternion.Inverse(transform.rotation) * Quaternion.LookRotation(dir);
                        _head.localRotation = Quaternion.Slerp(_head.localRotation, local, 1f - Mathf.Exp(-10f * dt));
                    }
                }
                else _head.localRotation = Quaternion.Slerp(_head.localRotation, Quaternion.identity, 1f - Mathf.Exp(-4f * dt));
            }
            else if (_legs != null) _body.localPosition += back;

            if (unit.kind == UnitKind.Drone) DroneFx(time);
        }

        void DroneFx(float time)
        {
            bool carrying = unit.carry > 0.5f;
            if (_cargo.gameObject.activeSelf != carrying) _cargo.gameObject.SetActive(carrying);
            if (carrying)
            {
                var r = _cargo.GetComponent<Renderer>();
                int k = (int)unit.carryRes;
                if (_cargoMats[k] == null)
                {
                    var c = k == 0 ? new Color(0.4f, 1f, 0.45f) : k == 1 ? new Color(0.7f, 0.8f, 0.9f) : k == 2 ? new Color(1f, 0.75f, 0.25f) : new Color(0.75f, 0.35f, 1f);
                    _cargoMats[k] = Surfaces.Paint(c, 0.8f, k == 1 ? 0.9f : 0f, k == 1 ? 0f : 1.6f);
                }
                if (r.sharedMaterial != _cargoMats[k]) r.sharedMaterial = _cargoMats[k];
            }

            bool beam = _shown && unit.working;
            if (beam)
            {
                var t = _w.Get(unit.targetId);
                if (t == null) beam = false;
                else
                {
                    Vector3 to;
                    if (t is Building b) to = new Vector3(Mathf.Clamp(unit.x + Mathf.Sin(time * 3f + _hoverSeed) * 0.8f, b.MinX, b.MaxX), _w.HeightAt(b.x, b.z) + 0.6f + Mathf.Abs(Mathf.Sin(time * 2f)) * 0.8f,
                                                         Mathf.Clamp(unit.z + Mathf.Cos(time * 2.3f) * 0.8f, b.MinZ, b.MaxZ));
                    else to = new Vector3(t.x, _w.HeightAt(t.x, t.z) + 0.6f, t.z);
                    if (unit.order == OrderKind.Gather && t is Building farm) to = new Vector3(unit.x + Mathf.Sin(time * 2f) * 0.4f, _w.HeightAt(unit.x, unit.z) + 0.1f, unit.z + 0.5f);
                    _beam.SetPosition(0, _body.TransformPoint(new Vector3(0f, 0.45f, 0.42f)));
                    _beam.SetPosition(1, to);
                    var c = unit.order == OrderKind.Build ? new Color(0.5f, 0.9f, 1f) :
                            unit.carryRes == Res.Bio ? new Color(0.4f, 1f, 0.45f) : unit.carryRes == Res.Alloy ? new Color(0.7f, 0.85f, 1f) :
                            unit.carryRes == Res.Energy ? new Color(1f, 0.75f, 0.25f) : new Color(0.75f, 0.35f, 1f);
                    float flick = 0.6f + 0.4f * Mathf.PerlinNoise(time * 9f, _hoverSeed);
                    _beam.startColor = c * 2f * flick; _beam.endColor = c * 3f * flick;
                }
            }
            if (_beam.enabled != beam) _beam.enabled = beam;
        }
    }

    /// <summary>
    /// The 3D body of one building: rises out of its scaffold while under
    /// construction, then animates its moving parts (ring, drill, crane, turret,
    /// the silo's missile) and smokes and burns when badly damaged.
    /// </summary>
    public class BuildingView : MonoBehaviour
    {
        public Building building;
        BuildingArt.Model _model;
        World _w;
        Transform _body, _spinner, _head, _missile, _crop, _scaffold;
        ParticleSystem _smoke, _fire;
        Renderer[] _renderers;
        bool _shown = true;
        float _baseY;
        float _missileRise;

        public float Height => _model.height;
        public Vector3 Top => transform.position + Vector3.up * _model.height;

        public void Init(World w, Building b, Material[] team)
        {
            _w = w; building = b;
            _model = BuildingArt.Get(b.kind);
            // Sit on the highest corner so no part floats; the plinth hides the rest.
            float h = float.MinValue;
            for (int z = 0; z <= 1; z++) for (int x = 0; x <= 1; x++) h = Mathf.Max(h, w.HeightAt(b.cx + x * b.size, b.cz + z * b.size));
            h = Mathf.Max(h, w.HeightAt(b.x, b.z));
            _baseY = h;
            transform.position = new Vector3(b.x, h, b.z);
            transform.rotation = Quaternion.Euler(0f, ((b.cx * 7 + b.cz * 13) % 4) * 90f * (b.kind == BuildingKind.Nexus || b.kind == BuildingKind.Silo ? 0f : 1f), 0f);
            _body = ArtKit.Spawn(_model.body, transform, team, "Body");
            if (_model.spinner != null) _spinner = ArtKit.Spawn(_model.spinner, _body, team, "Spinner");
            if (_model.head != null)    _head    = ArtKit.Spawn(_model.head, _body, team, "Head");
            if (_model.missile != null) { _missile = ArtKit.Spawn(_model.missile, _body, team, "Missile"); _missile.gameObject.SetActive(false); }
            if (_model.crop != null)    _crop    = ArtKit.Spawn(_model.crop, _body, team, "Crop", false);
            _scaffold = ArtKit.Spawn(BuildingArt.Scaffold, transform, team, "Scaffold", false);
            _scaffold.localScale = new Vector3(b.size, Mathf.Max(1.2f, _model.height * 1.05f), b.size);
            _renderers = GetComponentsInChildren<Renderer>(true);
            Frame(0f, 0f);
        }

        public void SetShown(bool shown)
        {
            if (shown == _shown) return;
            _shown = shown;
            foreach (var r in _renderers) if (r != null) r.enabled = shown;
            if (_smoke != null) _smoke.gameObject.SetActive(shown);
            if (_fire != null) _fire.gameObject.SetActive(shown);
        }

        public void Launched() { _missileRise = 0f; if (_missile != null) _missile.gameObject.SetActive(false); }

        public void Frame(float dt, float time)
        {
            var b = building;
            float prog = b.complete ? 1f : Mathf.Clamp01(b.progress);
            _body.localScale = new Vector3(1f, Mathf.Lerp(0.06f, 1f, Mathf.SmoothStep(0f, 1f, prog)), 1f);
            bool scaffold = !b.complete;
            if (_scaffold.gameObject.activeSelf != scaffold) _scaffold.gameObject.SetActive(scaffold);

            if (b.complete)
            {
                if (_spinner != null)
                {
                    float rate = _model.spinRate * (b.kind == BuildingKind.Extractor || b.kind == BuildingKind.Refinery ? (b.queue.Count > 0 ? 1.4f : 1f) : 1f);
                    _spinner.Rotate(0f, rate * dt, 0f, Space.Self);
                }
                if (_head != null)
                {
                    var t = _w.Get(b.targetId);
                    float yaw = t != null ? Mathf.Atan2(t.x - b.x, t.z - b.z) * Mathf.Rad2Deg - transform.eulerAngles.y : Mathf.Sin(time * 0.3f + b.id) * 60f;
                    _head.localRotation = Quaternion.Slerp(_head.localRotation, Quaternion.Euler(0f, yaw, 0f), 1f - Mathf.Exp(-(t != null ? 10f : 1.5f) * dt));
                }
                if (_missile != null)
                {
                    bool armed = b.loaded >= 0;
                    if (armed && !_missile.gameObject.activeSelf) { _missile.gameObject.SetActive(true); _missileRise = 0f; }
                    if (!armed && _missile.gameObject.activeSelf) _missile.gameObject.SetActive(false);
                    if (armed) { _missileRise = Mathf.Min(1f, _missileRise + dt * 0.4f); _missile.localPosition = new Vector3(0f, Mathf.Lerp(-1.8f, 0.25f, Mathf.SmoothStep(0f, 1f, _missileRise)), 0f); }
                }
                if (_crop != null)
                {
                    float full = Rules.FarmBio;
                    float f = Mathf.Clamp01(b.farmBio / full);
                    _crop.localScale = new Vector3(1f, 0.3f + 0.7f * f, 1f);
                }
                if (_model.smoke != Vector3.zero && _smoke == null)
                    _smoke = Fx.Plume(transform, _model.smoke, new Color(0.3f, 0.3f, 0.32f, 0.6f), 4f, 0.7f, 1.6f, 4f);
            }

            bool burning = b.complete && b.hp < b.maxHp * 0.5f;
            if (burning && _fire == null)
            {
                _fire = Fx.Plume(transform, Vector3.up * _model.height * 0.6f, new Color(0.15f, 0.12f, 0.1f, 0.85f), 10f, 1.2f, 2.2f, 3f);
                var flames = Fx.Plume(_fire.transform, Vector3.zero, new Color(1f, 0.5f, 0.2f, 0.8f), 14f, 0.6f, 1.2f, 0.8f);
                flames.GetComponent<ParticleSystemRenderer>().sharedMaterial = Surfaces.Particles(Color.white, true);
                flames.transform.localRotation = Quaternion.identity;
                _fire.gameObject.SetActive(_shown);
            }
            else if (!burning && _fire != null) { Destroy(_fire.gameObject); _fire = null; }
        }
    }
}
