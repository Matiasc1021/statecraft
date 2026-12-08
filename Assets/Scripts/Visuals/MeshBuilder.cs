using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Deterrence.Visuals
{
    /// <summary>
    /// Accumulates boxes, cylinders, lathed profiles and spheres into ONE mesh with a
    /// submesh per material. A whole building becomes one renderer (a handful of draw
    /// calls), and every face gets UVs measured in metres in the builder's own space,
    /// so facade textures line up floor-to-floor across separate pieces.
    /// </summary>
    public class MeshBuilder
    {
        readonly List<Vector3>  _v  = new List<Vector3>();
        readonly List<Vector3>  _n  = new List<Vector3>();
        readonly List<Vector2>  _uv = new List<Vector2>();
        readonly List<Material> _mats = new List<Material>();
        readonly List<List<int>> _tris = new List<List<int>>();

        public int VertexCount => _v.Count;

        List<int> Sub(Material m)
        {
            int i = _mats.IndexOf(m);
            if (i < 0) { _mats.Add(m); _tris.Add(new List<int>()); i = _mats.Count - 1; }
            return _tris[i];
        }

        int Vert(Vector3 p, Vector3 n, Vector2 uv) { _v.Add(p); _n.Add(n); _uv.Add(uv); return _v.Count - 1; }

        /// <summary>A quad from four corners (counter-clockwise seen from the front) with explicit UVs.</summary>
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            var n = Vector3.Cross(b - a, d - a).normalized;
            var t = Sub(m);
            int i0 = Vert(a, n, ua), i1 = Vert(b, n, ub), i2 = Vert(c, n, uc), i3 = Vert(d, n, ud);
            // Unity treats clockwise-from-the-front as the front face: normal = cross(b - a, c - a).
            t.Add(i0); t.Add(i1); t.Add(i2);
            t.Add(i0); t.Add(i2); t.Add(i3);
        }

        /// <summary>Double-sided quad (flags, signs, fins).</summary>
        public void Card(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            float w = Vector3.Distance(a, b), h = Vector3.Distance(a, d);
            Quad(m, a, b, c, d, new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, h), new Vector2(0, h));
            Quad(m, b, a, d, c, new Vector2(0, 0), new Vector2(w, 0), new Vector2(w, h), new Vector2(0, h));
        }

        /// <summary>
        /// Axis-aligned (optionally Y-rotated) box. <paramref name="centre"/> is the centre of the
        /// BASE, so boxes stack naturally: Box(new Vector3(0, 3, 0), ...) sits on top of a 3 m box.
        /// </summary>
        public void Box(Material m, Vector3 centre, Vector3 size, float yaw = 0f, Material top = null, bool bottom = false)
        {
            var rot = new Yaw(yaw);
            float hx = size.x * 0.5f, hz = size.z * 0.5f, h = size.y;
            // Sides: u runs along the face in metres (offset by the face position so textures tile continuously), v = height.
            float y0 = centre.y, y1 = centre.y + h;
            float ox = centre.x, oz = centre.z;
            // +Z
            Quad(m, At(centre, rot, -hx, 0, hz), At(centre, rot, hx, 0, hz), At(centre, rot, hx, h, hz), At(centre, rot, -hx, h, hz),
                 new Vector2(ox - hx, y0), new Vector2(ox + hx, y0), new Vector2(ox + hx, y1), new Vector2(ox - hx, y1));
            // -Z
            Quad(m, At(centre, rot, hx, 0, -hz), At(centre, rot, -hx, 0, -hz), At(centre, rot, -hx, h, -hz), At(centre, rot, hx, h, -hz),
                 new Vector2(-ox - hx, y0), new Vector2(-ox + hx, y0), new Vector2(-ox + hx, y1), new Vector2(-ox - hx, y1));
            // +X
            Quad(m, At(centre, rot, hx, 0, hz), At(centre, rot, hx, 0, -hz), At(centre, rot, hx, h, -hz), At(centre, rot, hx, h, hz),
                 new Vector2(-oz - hz, y0), new Vector2(-oz + hz, y0), new Vector2(-oz + hz, y1), new Vector2(-oz - hz, y1));
            // -X
            Quad(m, At(centre, rot, -hx, 0, -hz), At(centre, rot, -hx, 0, hz), At(centre, rot, -hx, h, hz), At(centre, rot, -hx, h, -hz),
                 new Vector2(oz - hz, y0), new Vector2(oz + hz, y0), new Vector2(oz + hz, y1), new Vector2(oz - hz, y1));
            // Top
            var tm = top ?? m;
            Quad(tm, At(centre, rot, -hx, h, hz), At(centre, rot, hx, h, hz), At(centre, rot, hx, h, -hz), At(centre, rot, -hx, h, -hz),
                 new Vector2(ox - hx, oz + hz), new Vector2(ox + hx, oz + hz), new Vector2(ox + hx, oz - hz), new Vector2(ox - hx, oz - hz));
            if (bottom)
                Quad(m, At(centre, rot, -hx, 0, -hz), At(centre, rot, hx, 0, -hz), At(centre, rot, hx, 0, hz), At(centre, rot, -hx, 0, hz),
                     new Vector2(ox - hx, oz - hz), new Vector2(ox + hx, oz - hz), new Vector2(ox + hx, oz + hz), new Vector2(ox - hx, oz + hz));
        }

        /// <summary>
        /// Surface of revolution around a vertical axis at <paramref name="basePos"/>.
        /// Profile points are (radius, height). Smooth normals; caps where radius is non-zero at the ends.
        /// </summary>
        public void Lathe(Material m, Vector3 basePos, Vector2[] profile, int segments, bool capTop = true, bool capBottom = false, Material capMat = null)
        {
            var t = Sub(m);
            int rings = profile.Length;
            // Arc length along the profile for the V coordinate.
            var vlen = new float[rings];
            for (int i = 1; i < rings; i++) vlen[i] = vlen[i - 1] + Vector2.Distance(profile[i], profile[i - 1]);

            int start = _v.Count;
            for (int r = 0; r < rings; r++)
            {
                // Profile normal: perpendicular to the local tangent in the (radius, y) plane.
                Vector2 tan = r == 0 ? profile[1] - profile[0] : r == rings - 1 ? profile[r] - profile[r - 1] : profile[r + 1] - profile[r - 1];
                var pn = new Vector2(tan.y, -tan.x).normalized;
                for (int s = 0; s <= segments; s++)
                {
                    float a = s / (float)segments * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    var p = basePos + new Vector3(ca * profile[r].x, profile[r].y, sa * profile[r].x);
                    var n = new Vector3(ca * pn.x, pn.y, sa * pn.x).normalized;
                    float circ = Mathf.Max(0.5f, profile[r].x) * Mathf.PI * 2f;
                    Vert(p, n, new Vector2(s / (float)segments * circ, vlen[r]));
                }
            }
            int stride = segments + 1;
            for (int r = 0; r < rings - 1; r++)
            for (int s = 0; s < segments; s++)
            {
                int a = start + r * stride + s, b = a + 1, c = a + stride, d = c + 1;
                t.Add(a); t.Add(c); t.Add(b);
                t.Add(b); t.Add(c); t.Add(d);
            }
            if (capTop && profile[rings - 1].x > 0.001f) Disc(capMat ?? m, basePos + Vector3.up * profile[rings - 1].y, profile[rings - 1].x, segments, true);
            if (capBottom && profile[0].x > 0.001f)      Disc(capMat ?? m, basePos + Vector3.up * profile[0].y, profile[0].x, segments, false);
        }

        public void Disc(Material m, Vector3 centre, float radius, int segments, bool up)
        {
            var t = Sub(m);
            var n = up ? Vector3.up : Vector3.down;
            int c = Vert(centre, n, new Vector2(centre.x, centre.z));
            int first = _v.Count;
            for (int s = 0; s <= segments; s++)
            {
                float a = s / (float)segments * Mathf.PI * 2f;
                var p = centre + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                Vert(p, n, new Vector2(p.x, p.z));
            }
            for (int s = 0; s < segments; s++)
            {
                if (up) { t.Add(c); t.Add(first + s + 1); t.Add(first + s); }
                else    { t.Add(c); t.Add(first + s); t.Add(first + s + 1); }
            }
        }

        /// <summary>A flat upward-facing annulus (selection rings, markings).</summary>
        public void Ring(Material m, Vector3 centre, float inner, float outer, int segments = 32)
        {
            var t = Sub(m);
            int start = _v.Count;
            for (int s = 0; s <= segments; s++)
            {
                float a = s / (float)segments * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vert(centre + dir * inner, Vector3.up, new Vector2(s / (float)segments, 0f));
                Vert(centre + dir * outer, Vector3.up, new Vector2(s / (float)segments, 1f));
            }
            for (int s = 0; s < segments; s++)
            {
                int i0 = start + s * 2, o0 = i0 + 1, i1 = i0 + 2, o1 = i0 + 3;
                t.Add(i0); t.Add(i1); t.Add(o0);
                t.Add(o0); t.Add(i1); t.Add(o1);
            }
        }

        public void Cylinder(Material m, Vector3 basePos, float radius, float height, int segments = 16, bool capTop = true, Material capMat = null)
            => Lathe(m, basePos, new[] { new Vector2(radius, 0f), new Vector2(radius, height) }, segments, capTop, false, capMat);

        public void Cone(Material m, Vector3 basePos, float radius, float height, int segments = 12)
            => Lathe(m, basePos, new[] { new Vector2(radius, 0f), new Vector2(0.001f, height) }, segments, false, true);

        /// <summary>Upper hemisphere (domes, tank heads).</summary>
        public void Dome(Material m, Vector3 basePos, float radius, int segments = 20, float squash = 1f)
        {
            var prof = new Vector2[8];
            for (int i = 0; i < prof.Length; i++)
            {
                float a = i / (float)(prof.Length - 1) * Mathf.PI * 0.5f;
                prof[i] = new Vector2(Mathf.Cos(a) * radius + (i == prof.Length - 1 ? 0.001f : 0f), Mathf.Sin(a) * radius * squash);
            }
            Lathe(m, basePos, prof, segments, false);
        }

        /// <summary>
        /// Lumpy sphere for rocks, boulders and tree canopies: radius modulated by
        /// noise, flattened by <paramref name="squash"/>.
        /// </summary>
        public void Blob(Material m, Vector3 centre, float radius, int seed, float roughness = 0.25f, float squash = 1f, int rings = 8, int segs = 12)
        {
            var t = Sub(m);
            int start = _v.Count;
            for (int r = 0; r <= rings; r++)
            {
                float phi = r / (float)rings * Mathf.PI;
                for (int s = 0; s <= segs; s++)
                {
                    float th = s / (float)segs * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    int ss = s == segs ? 0 : s;                                  // weld the seam
                    // Poles collapse to one point, so they must take one noise value or triangles fold.
                    float n = (r == 0 || r == rings) ? 0.5f
                            : Noise.Fbm(ss * 0.9f + seed * 3.1f, r * 0.9f + seed * 1.7f, seed, 3, 0);
                    float rr = radius * (1f + (n - 0.5f) * 2f * roughness);
                    var p = centre + new Vector3(dir.x * rr, dir.y * rr * squash, dir.z * rr);
                    Vert(p, dir, new Vector2(th * radius, phi * radius));
                }
            }
            int stride = segs + 1;
            for (int r = 0; r < rings; r++)
            for (int s = 0; s < segs; s++)
            {
                int a = start + r * stride + s, b = a + 1, c = a + stride, d = c + 1;
                t.Add(a); t.Add(b); t.Add(c);
                t.Add(b); t.Add(d); t.Add(c);
            }
        }

        /// <summary>
        /// Extrude a convex polygon. The profile lives in the plane spanned by
        /// <paramref name="uAxis"/> and <paramref name="vAxis"/> and is swept along
        /// <paramref name="along"/> for <paramref name="length"/> metres. Winding of the
        /// profile does not matter; faces are oriented outward from its centroid.
        /// Used for pediments, sawtooth roofs, ramps and wedges.
        /// </summary>
        public void Extrude(Material m, Vector3 origin, Vector3 uAxis, Vector3 vAxis, Vector3 along, Vector2[] profile, float length, Material capMat = null)
        {
            int n = profile.Length;
            var centroid2 = Vector2.zero;
            foreach (var q in profile) centroid2 += q;
            centroid2 /= n;
            var ax = along.normalized * length;
            var centre = OnPlane(origin, uAxis, vAxis, centroid2) + ax * 0.5f;

            float run = 0f;
            for (int i = 0; i < n; i++)
            {
                var p0 = OnPlane(origin, uAxis, vAxis, profile[i]); var p1 = OnPlane(origin, uAxis, vAxis, profile[(i + 1) % n]);
                float edge = Vector3.Distance(p0, p1);
                var a = p0; var b = p1; var c = p1 + ax; var d = p0 + ax;
                // Orient outward: the face normal must point away from the prism centre.
                var nrm = Vector3.Cross(b - a, d - a);
                if (Vector3.Dot(nrm, (a + c) * 0.5f - centre) < 0f) { var tmp = a; a = b; b = tmp; tmp = c; c = d; d = tmp; }
                Quad(m, a, b, c, d, new Vector2(run, 0f), new Vector2(run + edge, 0f), new Vector2(run + edge, length), new Vector2(run, length));
                run += edge;
            }
            // End caps as fans.
            var cm = capMat ?? m;
            for (int end = 0; end < 2; end++)
            {
                var off = end == 0 ? Vector3.zero : ax;
                var tris = Sub(cm);
                var capC = OnPlane(origin, uAxis, vAxis, centroid2) + off;
                var outward = end == 0 ? -ax.normalized : ax.normalized;
                int ci = Vert(capC, outward, new Vector2(Vector3.Dot(capC, uAxis), Vector3.Dot(capC, vAxis)));
                int first = _v.Count;
                for (int i = 0; i < n; i++)
                {
                    var q = OnPlane(origin, uAxis, vAxis, profile[i]) + off;
                    Vert(q, outward, new Vector2(Vector3.Dot(q, uAxis), Vector3.Dot(q, vAxis)));
                }
                for (int i = 0; i < n; i++)
                {
                    int i0 = first + i, i1 = first + (i + 1) % n;
                    var fn = Vector3.Cross(_v[i0] - capC, _v[i1] - capC);
                    if (Vector3.Dot(fn, outward) >= 0f) { tris.Add(ci); tris.Add(i0); tris.Add(i1); }
                    else                                 { tris.Add(ci); tris.Add(i1); tris.Add(i0); }
                }
            }
        }

        /// <summary>A beam between two points with a square section (pipes, trusses, poles).</summary>
        public void Beam(Material m, Vector3 from, Vector3 to, float thickness)
        {
            var dir = to - from;
            float len = dir.magnitude;
            if (len < 0.001f) return;
            var rot = Quaternion.FromToRotation(Vector3.up, dir / len);
            float h = thickness * 0.5f;
            var c0 = new[] { At(from, rot, -h, 0, -h), At(from, rot, h, 0, -h), At(from, rot, h, 0, h), At(from, rot, -h, 0, h) };
            var c1 = new[] { At(from, rot, -h, len, -h), At(from, rot, h, len, -h), At(from, rot, h, len, h), At(from, rot, -h, len, h) };
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Quad(m, c0[j], c0[i], c1[i], c1[j], new Vector2(0, 0), new Vector2(thickness, 0), new Vector2(thickness, len), new Vector2(0, len));
            }
        }

        static Vector3 OnPlane(Vector3 origin, Vector3 u, Vector3 v, Vector2 q) => origin + u * q.x + v * q.y;
        static Vector3 At(Vector3 origin, Quaternion rot, float x, float y, float z) => origin + rot * new Vector3(x, y, z);
        static Vector3 At(Vector3 origin, Yaw rot, float x, float y, float z) => origin + rot.Apply(new Vector3(x, y, z));

        /// <summary>Rotation about Y in plain maths (same sense as Quaternion.Euler(0, deg, 0)).</summary>
        struct Yaw
        {
            readonly float c, s;
            public Yaw(float degrees) { c = Mathf.Cos(degrees * Mathf.Deg2Rad); s = Mathf.Sin(degrees * Mathf.Deg2Rad); }
            public Vector3 Apply(Vector3 v) => new Vector3(v.x * c + v.z * s, v.y, -v.x * s + v.z * c);
        }

        // ── Output ────────────────────────────────────────────────────────

        public Mesh BuildMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (_v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_v);
            mesh.SetNormals(_n);
            mesh.SetUVs(0, _uv);
            mesh.subMeshCount = _tris.Count;
            for (int i = 0; i < _tris.Count; i++) mesh.SetTriangles(_tris[i], i, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        public Material[] Materials => _mats.ToArray();

        /// <summary>Emit a GameObject holding everything built so far.</summary>
        public GameObject ToObject(string name, Transform parent, bool castShadows = true)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = BuildMesh(name);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = Materials;
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = true;
            return go;
        }
    }
}
