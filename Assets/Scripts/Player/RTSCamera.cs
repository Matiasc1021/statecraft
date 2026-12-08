using UnityEngine;
using Deterrence.Core;
using Deterrence.Sim;
using Deterrence.UI;

namespace Deterrence.Visuals
{
    /// <summary>
    /// ── RTS CAMERA ──────────────────────────────────────────────────────
    /// AoE2-style controls: arrow keys or the screen edge pan, the mouse wheel
    /// zooms (and tilts: low and cinematic up close, steep and tactical far out),
    /// middle-drag pans, Alt + middle-drag or [ ] rotate, Home resets the angle.
    /// The camera orbits a focus point on the ground and never leaves the plate.
    /// </summary>
    public class RTSCamera : MonoBehaviour
    {
        public static RTSCamera Instance { get; private set; }

        public float panSpeed = 34f, edgeBorder = 6f;
        public float minDist = 12f, maxDist = 95f;
        public float yaw = 45f;

        World _w;
        Camera _cam;
        Vector3 _focus;
        float _dist = 46f, _distTarget = 46f;
        float _shake;
        Vector3 _lastMouse;

        void Awake() { Instance = this; _cam = GetComponent<Camera>(); }
        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Init(World w, float x, float z)
        {
            _w = w;
            _focus = new Vector3(x, 0f, z);
            _dist = _distTarget = 34f;
            yaw = 45f;
            Apply(0f);
        }

        public void FocusOn(float x, float z) { _focus.x = x; _focus.z = z; }
        public void SetDistance(float d) { _distTarget = _dist = Mathf.Clamp(d, minDist, maxDist); }
        public Vector3 Focus => _focus;

        public void Shake(float strength, Vector3 at)
        {
            float d = Vector3.Distance(at, transform.position);
            _shake = Mathf.Max(_shake, strength * Mathf.Clamp01(1.4f - d / 140f));
        }

        void LateUpdate()
        {
            if (_w == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            bool blocked = GameFlow.WorldInputBlocked;
            var m = Input.mousePosition;
            if (!blocked)
            {
                var move = Vector2.zero;
                if (Input.GetKey(KeyCode.UpArrow))    move.y += 1f;
                if (Input.GetKey(KeyCode.DownArrow))  move.y -= 1f;
                if (Input.GetKey(KeyCode.LeftArrow))  move.x -= 1f;
                if (Input.GetKey(KeyCode.RightArrow)) move.x += 1f;
                if (Application.isFocused && m.x >= 0 && m.y >= 0 && m.x <= Screen.width && m.y <= Screen.height)
                {
                    if (m.x < edgeBorder) move.x -= 1f;
                    if (m.x > Screen.width - edgeBorder) move.x += 1f;
                    if (m.y < edgeBorder) move.y -= 1f;
                    if (m.y > Screen.height - edgeBorder) move.y += 1f;
                }
                if (move.sqrMagnitude > 0f)
                {
                    float speed = panSpeed * Mathf.Lerp(0.6f, 1.8f, Mathf.InverseLerp(minDist, maxDist, _dist)) * (Input.GetKey(KeyCode.LeftShift) ? 2f : 1f);
                    var rot = Quaternion.Euler(0f, yaw, 0f);
                    _focus += rot * new Vector3(move.x, 0f, move.y).normalized * speed * dt;
                }

                if (Input.GetMouseButton(2))
                {
                    var d = m - _lastMouse;
                    if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) yaw += d.x * 0.25f;
                    else
                    {
                        float k = _dist * 0.0022f;
                        var rot = Quaternion.Euler(0f, yaw, 0f);
                        _focus -= rot * new Vector3(d.x, 0f, d.y) * k;
                    }
                }
                if (Input.GetKey(KeyCode.LeftBracket))  yaw -= 70f * dt;
                if (Input.GetKey(KeyCode.RightBracket)) yaw += 70f * dt;
                if (Input.GetKeyDown(KeyCode.Home)) yaw = 45f;

                if (!GameHud.MouseOverHud)
                {
                    float scroll = Input.mouseScrollDelta.y;
                    if (Mathf.Abs(scroll) > 0.01f) _distTarget = Mathf.Clamp(_distTarget * (1f - scroll * 0.12f), minDist, maxDist);
                }
            }
            _lastMouse = m;
            _focus.x = Mathf.Clamp(_focus.x, 4f, _w.W - 4f);
            _focus.z = Mathf.Clamp(_focus.z, -6f, _w.H - 4f);
            _dist = Mathf.Lerp(_dist, _distTarget, 1f - Mathf.Exp(-10f * dt));
            Apply(dt);
        }

        void Apply(float dt)
        {
            float t = Mathf.InverseLerp(minDist, maxDist, _dist);
            float pitch = Mathf.Lerp(38f, 60f, t);
            float groundY = _w.HeightAt(Mathf.Clamp(_focus.x, 0f, _w.W - 1), Mathf.Clamp(_focus.z, 0f, _w.H - 1));
            _focus.y = Mathf.Lerp(_focus.y, Mathf.Max(0f, groundY), dt > 0f ? 1f - Mathf.Exp(-4f * dt) : 1f);
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            var pos = _focus - rot * Vector3.forward * _dist;
            if (_shake > 0.001f)
            {
                float tt = Time.unscaledTime * 40f;
                pos += new Vector3(Mathf.PerlinNoise(tt, 0f) - 0.5f, Mathf.PerlinNoise(0f, tt) - 0.5f, Mathf.PerlinNoise(tt, tt) - 0.5f) * _shake * 2.2f;
                _shake = Mathf.Max(0f, _shake - dt * 1.8f);
            }
            transform.SetPositionAndRotation(pos, rot);
            if (_cam != null) _cam.fieldOfView = Mathf.Lerp(38f, 44f, t);
        }

        /// <summary>Corners of the view on the ground plane (for the minimap's frustum outline).</summary>
        public Vector3[] GroundCorners()
        {
            var r = new Vector3[4];
            var vp = new[] { new Vector3(0, 0), new Vector3(1, 0), new Vector3(1, 1), new Vector3(0, 1) };
            var plane = new Plane(Vector3.up, new Vector3(0f, _focus.y, 0f));
            for (int i = 0; i < 4; i++)
            {
                var ray = _cam.ViewportPointToRay(vp[i]);
                r[i] = plane.Raycast(ray, out float d) ? ray.GetPoint(Mathf.Min(d, 400f)) : ray.GetPoint(400f);
            }
            return r;
        }
    }
}
