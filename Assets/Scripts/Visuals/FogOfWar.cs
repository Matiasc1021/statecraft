using UnityEngine;
using UnityEngine.Rendering;
using Deterrence.Sim;

namespace Deterrence.Visuals
{
    /// <summary>
    /// ── FOG OF WAR ──────────────────────────────────────────────────────
    /// AoE2's three states, for the human player: black (never seen), dimmed
    /// (explored, shows terrain and what was there) and clear (in sight of a unit
    /// or building right now). Enemy units outside sight are hidden; enemy
    /// buildings appear once explored.
    ///
    /// Drawn as a dark transparent sheet draped just above the terrain with a
    /// soft, twice-resolution alpha texture, refreshed five times a second.
    /// </summary>
    public class FogOfWar : MonoBehaviour
    {
        World _w;
        byte[] _visible;           // per cell
        bool[] _explored;
        Texture2D _tex;
        Color32[] _px;
        float _next;
        public int ExploredVersion { get; private set; }
        public bool RevealAll;
        int _owner;

        public void Build(World w, Mesh terrain)
        {
            _w = w; _owner = w.humanId;
            _visible = new byte[w.W * w.H];
            _explored = new bool[w.W * w.H];
            int T = w.W * 2;
            _tex = new Texture2D(T, T, TextureFormat.RGBA32, false, true) { name = "DE_Fog", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _px = new Color32[T * T];

            // Sheet: the terrain mesh lifted a little.
            var src = terrain.vertices;
            var v = new Vector3[src.Length];
            for (int i = 0; i < src.Length; i++) v[i] = src[i] + Vector3.up * 0.12f;
            var mesh = new Mesh { name = "DE_FogSheet", indexFormat = IndexFormat.UInt32 };
            mesh.vertices = v; mesh.uv = terrain.uv; mesh.triangles = terrain.triangles;
            mesh.RecalculateBounds();

            var mat = MaterialFactory.NewUnlit();
            mat.name = "DE_FogMat";
            mat.SetColor("_BaseColor", new Color(0.0f, 0.0f, 0.01f, 1f));
            mat.SetTexture("_BaseMap", _tex);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent - 50;

            var go = new GameObject("Fog of War");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            Refresh();
        }

        public bool Visible(float x, float z)
        {
            if (RevealAll) return true;
            int cx = (int)x, cz = (int)z;
            if (cx < 0 || cz < 0 || cx >= _w.W || cz >= _w.H) return false;
            return _visible[cz * _w.W + cx] != 0;
        }

        public bool Explored(float x, float z)
        {
            if (RevealAll) return true;
            int cx = (int)x, cz = (int)z;
            if (cx < 0 || cz < 0 || cx >= _w.W || cz >= _w.H) return false;
            return _explored[cz * _w.W + cx];
        }

        public bool AnyVisible(Building b)
        {
            if (RevealAll) return true;
            for (int z = b.cz; z < b.cz + b.size; z++)
            for (int x = b.cx; x < b.cx + b.size; x++)
                if (_visible[z * _w.W + x] != 0) return true;
            return false;
        }

        public bool AnyExplored(Building b)
        {
            if (RevealAll) return true;
            for (int z = b.cz; z < b.cz + b.size; z++)
            for (int x = b.cx; x < b.cx + b.size; x++)
                if (_explored[z * _w.W + x]) return true;
            return false;
        }

        void Update()
        {
            if (_w == null || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.2f;
            Refresh();
        }

        void Refresh()
        {
            System.Array.Clear(_visible, 0, _visible.Length);
            bool changed = false;
            foreach (var u in _w.units) if (u.owner == _owner) changed |= Stamp(u.x, u.z, u.def.sight);
            foreach (var b in _w.buildings) if (b.owner == _owner) changed |= Stamp(b.x, b.z, b.def.sight + b.size * 0.5f);
            if (changed) ExploredVersion++;
            Paint();
        }

        bool Stamp(float x, float z, float r)
        {
            bool changed = false;
            int x0 = Mathf.Max(0, (int)(x - r)), x1 = Mathf.Min(_w.W - 1, (int)(x + r));
            int z0 = Mathf.Max(0, (int)(z - r)), z1 = Mathf.Min(_w.H - 1, (int)(z + r));
            float r2 = r * r;
            for (int cz = z0; cz <= z1; cz++)
            for (int cx = x0; cx <= x1; cx++)
            {
                float dx = cx + 0.5f - x, dz = cz + 0.5f - z;
                if (dx * dx + dz * dz > r2) continue;
                int c = cz * _w.W + cx;
                _visible[c] = 1;
                if (!_explored[c]) { _explored[c] = true; changed = true; }
            }
            return changed;
        }

        void Paint()
        {
            int T = _w.W * 2;
            for (int y = 0; y < T; y++)
            for (int x = 0; x < T; x++)
            {
                // Average the 2×2 cells around this texel for soft edges.
                float sum = 0f;
                for (int k = 0; k < 4; k++)
                {
                    int cx = Mathf.Clamp((x + (k & 1) - 1) / 2, 0, _w.W - 1), cz = Mathf.Clamp((y + (k >> 1) - 1) / 2, 0, _w.H - 1);
                    int c = cz * _w.W + cx;
                    sum += RevealAll || _visible[c] != 0 ? 0f : _explored[c] ? 0.52f : 0.97f;
                }
                _px[y * T + x] = new Color32(0, 0, 0, (byte)(sum * 0.25f * 255f));
            }
            _tex.SetPixels32(_px);
            _tex.Apply(false);
        }
    }
}
