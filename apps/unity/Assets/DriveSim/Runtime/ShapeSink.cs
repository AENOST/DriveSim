// Shapes built in code and collected into one mesh per material: rounded boxes, bent tubes, round knobs, extruded
// profiles and flat strokes. The driver's cockpit is a couple of hundred of them, and as separate objects they would
// be a couple of hundred draw calls; collected they are one per material and moving part.
//
// Set At for where the next shapes go, call the shape methods, then Flush to a parent.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public sealed class ShapeSink
    {
        sealed class Part { public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>(); public readonly List<Vector2> U = new List<Vector2>(); public readonly List<int> T = new List<int>(); }
        readonly Dictionary<Material, Part> parts = new Dictionary<Material, Part>();

        /// <summary>Where the following shapes are placed, in the parent's frame.</summary>
        public Matrix4x4 At = Matrix4x4.identity;
        public void Place(Vector3 pos) { At = Matrix4x4.TRS(pos, Quaternion.identity, Vector3.one); }
        public void Place(Vector3 pos, Quaternion rot) { At = Matrix4x4.TRS(pos, rot, Vector3.one); }

        void Tri(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
        {
            Part p;
            if (!parts.TryGetValue(m, out p)) parts[m] = p = new Part();
            // Unity draws the side a triangle's points go clockwise on; the normals say which side is out.
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), na + nb + nc) < 0f) { Vector3 t = b; b = c; c = t; t = nb; nb = nc; nc = t; }
            Vector3 side = na + nb + nc;
            Add(p, a, na, side); Add(p, b, nb, side); Add(p, c, nc, side);
        }

        void Add(Part p, Vector3 v, Vector3 n, Vector3 side) { p.T.Add(p.V.Count); p.V.Add(At.MultiplyPoint3x4(v)); p.N.Add(At.MultiplyVector(n).normalized); p.U.Add(Flat(v, side)); }

        /// <summary>Texture coordinates in metres, laid on from the side the surface faces most.</summary>
        static Vector2 Flat(Vector3 v, Vector3 n)
        {
            float x = Mathf.Abs(n.x), y = Mathf.Abs(n.y), z = Mathf.Abs(n.z);
            return x > y && x > z ? new Vector2(v.z, v.y) : y > z ? new Vector2(v.x, v.z) : new Vector2(v.x, v.y);
        }

        void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
        { Tri(m, a, b, c, na, nb, nc); Tri(m, a, c, d, na, nc, nd); }

        /// <summary>A plain box, for things too small for a rounded edge to show.</summary>
        public void Box(Material m, Vector3 centre, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            for (int axis = 0; axis < 3; axis++)
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 n = Axis(axis) * s, u = Axis((axis + 1) % 3), v = Axis((axis + 2) % 3);
                    Vector3 o = centre + n * Along(h, axis); u *= Along(h, (axis + 1) % 3); v *= Along(h, (axis + 2) % 3);
                    Quad(m, o - u - v, o + u - v, o + u + v, o - u + v, n, n, n, n);
                }
        }

        static Vector3 Axis(int i) { return i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward; }
        static float Along(Vector3 v, int i) { return i == 0 ? v.x : i == 1 ? v.y : v.z; }

        /// <summary>A box with rounded edges and corners of radius r. steps: rings of the rounding, more for what is seen close.</summary>
        public void Round(Material m, Vector3 centre, Vector3 size, float r, int steps = 1)
        {
            Vector3 h = size * 0.5f; r = Mathf.Min(r, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.999f);
            Vector3 core = h - Vector3.one * r;
            // Each face is a grid: the flat middle and the rings of the rounding on every side.
            int w = 2 * steps + 2; var g = new float[w];
            for (int i = 0; i <= steps; i++) { g[steps - i] = -Mathf.Tan(i * 0.25f * Mathf.PI / steps); g[steps + 1 + i] = -g[steps - i]; }
            for (int axis = 0; axis < 3; axis++)
                for (int s = -1; s <= 1; s += 2)
                {
                    int au = (axis + 1) % 3, av = (axis + 2) % 3;
                    var p = new Vector3[w * w]; var n = new Vector3[w * w];
                    for (int i = 0; i < w; i++) for (int j = 0; j < w; j++)
                    {
                        // Direction out of the corner sphere; its angle over the edge is 0 on the flat, 45 degrees at the edge.
                        Vector3 dir = (Axis(axis) * s + Axis(au) * g[i] + Axis(av) * g[j]).normalized;
                        Vector3 c = Axis(axis) * (s * Along(core, axis)) + Axis(au) * ((i > steps ? 1f : -1f) * Along(core, au)) + Axis(av) * ((j > steps ? 1f : -1f) * Along(core, av));
                        p[i * w + j] = centre + c + dir * r; n[i * w + j] = dir;
                    }
                    for (int i = 0; i < w - 1; i++) for (int j = 0; j < w - 1; j++)
                    {
                        int k = i * w + j;
                        Quad(m, p[k], p[k + w], p[k + w + 1], p[k + 1], n[k], n[k + w], n[k + w + 1], n[k + 1]);
                    }
                }
        }

        /// <summary>A stuffed cushion: rounder than a box all the way, without a flat middle.</summary>
        public void Cushion(Material m, Vector3 centre, Vector3 size, int cells = 10)
        {
            Vector3 h = size * 0.5f; int w = cells + 1;
            for (int axis = 0; axis < 3; axis++)
                for (int s = -1; s <= 1; s += 2)
                {
                    int au = (axis + 1) % 3, av = (axis + 2) % 3; var p = new Vector3[w * w]; var n = new Vector3[w * w];
                    for (int i = 0; i < w; i++) for (int j = 0; j < w; j++)
                    {
                        Vector3 d = Axis(axis) * s + Axis(au) * (2f * i / cells - 1f) + Axis(av) * (2f * j / cells - 1f);
                        d /= Mathf.Pow(Mathf.Pow(Mathf.Abs(d.x), 3.4f) + Mathf.Pow(Mathf.Abs(d.y), 3.4f) + Mathf.Pow(Mathf.Abs(d.z), 3.4f), 1f / 3.4f);
                        p[i * w + j] = centre + Vector3.Scale(d, h);
                        n[i * w + j] = new Vector3(Bend(d.x) / h.x, Bend(d.y) / h.y, Bend(d.z) / h.z).normalized;
                    }
                    for (int i = 0; i < cells; i++) for (int j = 0; j < cells; j++)
                    {
                        int k = i * w + j;
                        Quad(m, p[k], p[k + w], p[k + w + 1], p[k + 1], n[k], n[k + w], n[k + w + 1], n[k + 1]);
                    }
                }
        }

        static float Bend(float d) { return Mathf.Sign(d) * Mathf.Pow(Mathf.Abs(d), 2.4f); }

        /// <summary>A round bar through the points.</summary>
        public void Tube(Material m, IList<Vector3> path, float r, int sides = 8, bool closed = false)
        {
            int n = path.Count; var ring = new Vector3[n, sides]; var norm = new Vector3[n, sides];
            Vector3 side = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = path[closed ? (i + n - 1) % n : Mathf.Max(0, i - 1)], b = path[closed ? (i + 1) % n : Mathf.Min(n - 1, i + 1)];
                Vector3 t = (b - a).normalized;
                // Carried along from the last ring, so the tube never twists.
                side = i == 0 ? Vector3.Cross(t, Mathf.Abs(t.y) > 0.9f ? Vector3.right : Vector3.up).normalized : (side - t * Vector3.Dot(side, t)).normalized;
                Vector3 up = Vector3.Cross(side, t);
                for (int k = 0; k < sides; k++)
                {
                    float w = k * 2f * Mathf.PI / sides;
                    norm[i, k] = side * Mathf.Cos(w) + up * Mathf.Sin(w); ring[i, k] = path[i] + norm[i, k] * r;
                }
            }
            for (int i = 0; i < (closed ? n : n - 1); i++)
                for (int k = 0; k < sides; k++)
                {
                    int j = (i + 1) % n, l = (k + 1) % sides;
                    Quad(m, ring[i, k], ring[j, k], ring[j, l], ring[i, l], norm[i, k], norm[j, k], norm[j, l], norm[i, l]);
                }
            if (closed) return;
            for (int e = 0; e < 2; e++)
            {
                int i = e == 0 ? 0 : n - 1; Vector3 o = (path[i] - path[e == 0 ? 1 : n - 2]).normalized;
                for (int k = 0; k < sides; k++) Tri(m, path[i], ring[i, k], ring[i, (k + 1) % sides], o, o, o);
            }
        }

        /// <summary>Part of a circle in the plane of z = 0, as a tube: from and to in degrees, counter-clockwise from +x.</summary>
        public void Arc(Material m, float radius, float r, float from, float to, int steps, int sides = 8)
        {
            bool closed = to - from >= 359.9f;
            var path = new List<Vector3>();
            for (int i = 0; i < (closed ? steps : steps + 1); i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad;
                path.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius);
            }
            Tube(m, path, r, sides, closed);
        }

        /// <summary>Something turned on a lathe round the z axis: pairs of (radius, z).</summary>
        public void Turned(Material m, float[] profile, int sides = 20)
        {
            for (int i = 0; i + 3 < profile.Length; i += 2)
            {
                float r0 = profile[i], z0 = profile[i + 1], r1 = profile[i + 2], z1 = profile[i + 3];
                float dr = r1 - r0, dz = z1 - z0, l = Mathf.Max(1e-6f, Mathf.Sqrt(dr * dr + dz * dz));
                for (int k = 0; k < sides; k++)
                {
                    Vector3 a = Spoke(k, sides), b = Spoke(k + 1, sides), back = Vector3.forward;
                    Vector3 na = a * (-dz / l) + back * (dr / l), nb = b * (-dz / l) + back * (dr / l);
                    Vector3 p0 = a * r0 + back * z0, p1 = a * r1 + back * z1, p2 = b * r1 + back * z1, p3 = b * r0 + back * z0;
                    if (r0 > 1e-5f) Tri(m, p0, p1, p3, na, na, nb);
                    if (r1 > 1e-5f) Tri(m, p1, p2, p3, na, nb, nb);
                }
            }
        }
        static Vector3 Spoke(int k, int sides) { float w = k * 2f * Mathf.PI / sides; return new Vector3(Mathf.Cos(w), Mathf.Sin(w), 0f); }

        /// <summary>A sleeve or a trouser leg along +z from the origin, r0 wide at the start and r1 at the end, both ends
        /// domed: by 0 (a cut edge) to 1 (half a ball, for a joint). flat: how high it is for its width. folds: soft rings
        /// of gathered cloth, this many and this deep.</summary>
        public void Sleeve(Material m, float length, float r0, float r1, float dome0, float dome1, float flat, int folds, float deep)
        {
            const int sides = 24, cap = 5; int rings = folds > 0 ? folds * 6 + 1 : 7, all = rings + 2 * cap;
            var p = new Vector3[all, sides]; var n = new Vector3[all, sides];
            System.Func<float, float, Vector3> at = (t, w) =>
            {
                float r = Mathf.Lerp(r0, r1, t);
                if (folds > 0) { float ring = t * folds + 0.16f * Mathf.Sin(w * 2f + t * 9f); r += deep * (Mathf.Sin(ring * 2f * Mathf.PI) + 0.5f * Mathf.Sin(ring * 4.6f * Mathf.PI + w)) * Mathf.Sin(t * Mathf.PI); }
                return new Vector3(Mathf.Cos(w) * r, Mathf.Sin(w) * r * flat, t * length);
            };
            for (int i = 0; i < all; i++)
                for (int k = 0; k < sides; k++)
                {
                    float w = k * 2f * Mathf.PI / sides, t = Mathf.Clamp01((i - cap) / (float)(rings - 1));
                    Vector3 q = at(t, w), side = Vector3.Cross((at(t, w + 0.05f) - at(t, w - 0.05f)) * 1000f, (at(Mathf.Min(1f, t + 0.01f), w) - at(Mathf.Max(0f, t - 0.01f), w)) * 1000f).normalized;   // Unity calls very short vectors zero
                    int end = i < cap ? cap - i : Mathf.Max(0, i - cap - rings + 1);
                    if (end > 0)
                    {
                        bool first = i < cap; float a = end * 0.5f * Mathf.PI / cap, dome = first ? dome0 : dome1; Vector3 way = first ? Vector3.back : Vector3.forward, middle = new Vector3(0f, 0f, q.z);
                        q = middle + (q - middle) * Mathf.Max(0.001f, Mathf.Cos(a)) + way * (Mathf.Max(0.06f, dome) * (first ? r0 : r1) * Mathf.Sin(a));
                        side = (side * (Mathf.Cos(a) * Mathf.Max(0.06f, dome)) + way * Mathf.Sin(a)).normalized;
                    }
                    p[i, k] = q; n[i, k] = side;
                }
            for (int i = 0; i + 1 < all; i++)
                for (int k = 0; k < sides; k++) { int l = (k + 1) % sides; Quad(m, p[i, k], p[i, l], p[i + 1, l], p[i + 1, k], n[i, k], n[i, l], n[i + 1, l], n[i + 1, k]); }
        }

        /// <summary>A rectangle with round corners, clockwise seen from -z. taper makes the right-hand end lower than the left
        /// (or the other way round when negative), as a door mirror is lower at its outer end.</summary>
        public static Vector2[] Outline(float w, float h, float r, float taper = 0f, int perCorner = 9)
        {
            r = Mathf.Min(r, Mathf.Min(w, h) * 0.5f);
            var o = new Vector2[perCorner * 4];
            for (int c = 0; c < 4; c++)
                for (int k = 0; k < perCorner; k++)
                {
                    float a = (90f - c * 90f - 90f * k / (perCorner - 1)) * Mathf.Deg2Rad;
                    float x = (c < 2 ? 1f : -1f) * (w * 0.5f - r) + Mathf.Cos(a) * r, y = (c == 0 || c == 3 ? 1f : -1f) * (h * 0.5f - r) + Mathf.Sin(a) * r;
                    o[c * perCorner + k] = new Vector2(x, y * (1f - taper * x / (w * 0.5f)));
                }
            return o;
        }

        /// <summary>A shell round the z axis: the outline at each (scale, z) pair, joined smoothly. The pairs may run from the front to
        /// the back or the other way: its outside is the outside either way.</summary>
        public void Shell(Material m, Vector2[] outline, params float[] stations)
        {
            int n = outline.Length, rings = stations.Length / 2; float way = stations[rings * 2 - 1] < stations[1] ? -1f : 1f;
            var p = new Vector3[rings, n]; var q = new Vector3[rings, n];
            for (int i = 0; i < rings; i++)
            {
                int a = Mathf.Max(0, i - 1), b = Mathf.Min(rings - 1, i + 1);
                float ds = stations[b * 2] - stations[a * 2], dz = stations[b * 2 + 1] - stations[a * 2 + 1];
                for (int k = 0; k < n; k++)
                {
                    Vector2 d = (outline[(k + 1) % n] - outline[(k + n - 1) % n]).normalized, o = outline[k], side = new Vector2(-d.y, d.x);
                    p[i, k] = new Vector3(o.x * stations[i * 2], o.y * stations[i * 2], stations[i * 2 + 1]);
                    q[i, k] = new Vector3(side.x * dz, side.y * dz, -Vector2.Dot(o, side) * ds).normalized * way;
                }
            }
            for (int i = 0; i + 1 < rings; i++)
                for (int k = 0; k < n; k++) { int l = (k + 1) % n; Quad(m, p[i, k], p[i, l], p[i + 1, l], p[i + 1, k], q[i, k], q[i, l], q[i + 1, l], q[i + 1, k]); }
        }

        /// <summary>A closed outline (star-shaped seen from its middle) drawn out straight from `from` to `from + along`.
        /// u and v are the outline's axes. Corners sharper than 50 degrees stay sharp.</summary>
        public void Extrude(Material m, Vector2[] outline, Vector3 u, Vector3 v, Vector3 from, Vector3 along)
        {
            int n = outline.Length; Vector2 mid = Vector2.zero; float area = 0f;
            for (int i = 0; i < n; i++) { mid += outline[i]; Vector2 a = outline[i], b = outline[(i + 1) % n]; area += a.x * b.y - a.y * b.x; }
            mid /= n; float turn = area > 0f ? 1f : -1f;
            var edge = new Vector2[n];
            for (int i = 0; i < n; i++) { Vector2 d = (outline[(i + 1) % n] - outline[i]).normalized; edge[i] = new Vector2(d.y, -d.x) * turn; }
            System.Func<Vector2, Vector3> P = q => from + u * q.x + v * q.y, D = q => u * q.x + v * q.y;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n; Vector2 before = edge[(i + n - 1) % n], after = edge[j];
                Vector3 ni = D(Vector2.Dot(before, edge[i]) > 0.64f ? (before + edge[i]).normalized : edge[i]);
                Vector3 nj = D(Vector2.Dot(after, edge[i]) > 0.64f ? (after + edge[i]).normalized : edge[i]);
                Vector3 a = P(outline[i]), b = P(outline[j]);
                Quad(m, a, b, b + along, a + along, ni, nj, nj, ni);
                Vector3 end = along.normalized;
                Tri(m, P(mid), a, b, -end, -end, -end); Tri(m, P(mid) + along, a + along, b + along, end, end, end);
            }
        }

        /// <summary>Flat lines facing -z (towards the driver), as the track's signs are lettered: x, y pairs in a unit box
        /// drawn w x h with its lower left corner at corner.</summary>
        public void Strokes(Material m, float[][] strokes, Vector3 corner, float w, float h, float width)
        {
            foreach (var s in strokes)
                for (int k = 0; k + 3 < s.Length; k += 2)
                {
                    Vector3 a = corner + new Vector3(s[k] * w, s[k + 1] * h, 0f), b = corner + new Vector3(s[k + 2] * w, s[k + 3] * h, 0f);
                    Vector3 d = (b - a).normalized, o = new Vector3(-d.y, d.x, 0f) * (width * 0.5f), e = d * (width * 0.5f), n = Vector3.back;
                    Quad(m, a - e - o, b + e - o, b + e + o, a - e + o, n, n, n, n);
                }
        }

        /// <summary>As Strokes, but drawn as with a round pen: bends of less than 65 degrees become curves, and corners and ends are
        /// rounded. For print that is seen close to.</summary>
        public void Pen(Material m, float[][] strokes, Vector3 corner, float w, float h, float width)
        {
            foreach (var s in strokes)
            {
                int n = s.Length / 2; var p = new Vector2[n]; for (int i = 0; i < n; i++) p[i] = new Vector2(s[i * 2] * w, s[i * 2 + 1] * h);
                bool closed = n > 3 && (p[0] - p[n - 1]).magnitude < 1e-5f; var tangent = new Vector2[n]; var bends = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    if (!closed && (i == 0 || i == n - 1)) continue;
                    Vector2 a = p[i] - p[i == 0 ? n - 2 : i - 1], b = p[i == n - 1 ? 1 : i + 1] - p[i]; float la = a.magnitude, lb = b.magnitude; a /= la; b /= lb;
                    if (Vector2.Dot(a, b) < 0.42f) continue;
                    bends[i] = true; tangent[i] = la > 1.8f * lb ? a : lb > 1.8f * la ? b : (a * lb + b * la).normalized;   // a long straight stays straight
                }
                var line = new List<Vector2>(); var way = new List<Vector2>();
                for (int i = 0; i + 1 < n; i++)
                {
                    Vector2 d = p[i + 1] - p[i]; float len = d.magnitude; d /= len;
                    Vector2 t0 = bends[i] ? tangent[i] : d, t1 = bends[i + 1] ? tangent[i + 1] : d;
                    if (!bends[i] && bends[i + 1]) t0 = d * (2f * Vector2.Dot(d, t1)) - t1; else if (bends[i] && !bends[i + 1]) t1 = d * (2f * Vector2.Dot(d, t0)) - t0;
                    int parts = Mathf.Clamp(Mathf.CeilToInt(Mathf.Acos(Mathf.Clamp(Vector2.Dot(t0, t1), -1f, 1f)) * Mathf.Rad2Deg / 9f), 1, 8);
                    if (!bends[i] || i == 0) { line.Add(p[i]); way.Add(t0); }
                    for (int k = 1; k <= parts; k++)
                    {
                        float u = k / (float)parts, v = 1f - u;
                        line.Add(p[i] * (v * v * (1f + 2f * u)) + p[i + 1] * (u * u * (3f - 2f * u)) + (t0 * (v * v * u) - t1 * (u * u * v)) * len);
                        way.Add((t0 * v + t1 * u).normalized);
                    }
                    if (!bends[i + 1]) { Ribbon(m, corner, line, way, width); line.Clear(); way.Clear(); }
                }
                if (line.Count > 1) Ribbon(m, corner, line, way, width);
                for (int i = 0; i < n; i++) if (!bends[i]) Dot(m, corner + (Vector3)p[i], width * 0.5f);
            }
        }

        void Ribbon(Material m, Vector3 corner, List<Vector2> line, List<Vector2> way, float width)
        {
            Vector3 n = Vector3.back;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                Vector3 a = corner + (Vector3)line[i], b = corner + (Vector3)line[i + 1], oa = new Vector3(-way[i].y, way[i].x, 0f) * (width * 0.5f), ob = new Vector3(-way[i + 1].y, way[i + 1].x, 0f) * (width * 0.5f);
                Quad(m, a - oa, b - ob, b + ob, a + oa, n, n, n, n);
            }
        }

        void Dot(Material m, Vector3 at, float r)
        {
            const int N = 12; Vector3 n = Vector3.back;
            for (int i = 0; i < N; i++)
            {
                float a = Mathf.PI * 2f * i / N, b = Mathf.PI * 2f * (i + 1) / N;
                Tri(m, at, at + new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0f) * r, at + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * r, n, n, n);
            }
        }

        /// <summary>A bent sheet through rows of points, equally many in each: panels, pillars and linings. It faces towards.</summary>
        public void Sheet(Material m, Vector3[][] rows, Vector3 towards)
        {
            int a = rows.Length, b = rows[0].Length; var n = new Vector3[a, b];
            for (int i = 0; i < a; i++)
                for (int k = 0; k < b; k++)
                {
                    Vector3 du = rows[Mathf.Min(a - 1, i + 1)][k] - rows[Mathf.Max(0, i - 1)][k], dv = rows[i][Mathf.Min(b - 1, k + 1)] - rows[i][Mathf.Max(0, k - 1)];
                    n[i, k] = Vector3.Cross(du * 100f, dv * 100f).normalized; if (Vector3.Dot(n[i, k], towards - rows[i][k]) < 0f) n[i, k] = -n[i, k];
                }
            for (int i = 0; i + 1 < a; i++)
                for (int k = 0; k + 1 < b; k++) Quad(m, rows[i][k], rows[i][k + 1], rows[i + 1][k + 1], rows[i + 1][k], n[i, k], n[i, k + 1], n[i + 1, k + 1], n[i + 1, k]);
        }

        /// <summary>A flat bar facing -z from a to b, wa wide at a and wb at b: a dial's marks and needles.</summary>
        public void Taper(Material m, Vector3 a, Vector3 b, float wa, float wb)
        {
            Vector3 d = (b - a).normalized, o = new Vector3(-d.y, d.x, 0f) * 0.5f, n = Vector3.back;
            Quad(m, a - o * wa, b - o * wb, b + o * wb, a + o * wa, n, n, n, n);
        }

        /// <summary>Four corners facing -z.</summary>
        public void Flat(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Vector3 n = Vector3.back; Quad(m, a, b, c, d, n, n, n, n); }

        /// <summary>One object per material under parent. They cast and take no shadows.</summary>
        public void Flush(Transform parent)
        {
            foreach (var kv in parts)
            {
                var mesh = new Mesh { name = "cockpit", hideFlags = HideFlags.DontSave };
                if (kv.Value.V.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(kv.Value.V); mesh.SetNormals(kv.Value.N); mesh.SetUVs(0, kv.Value.U); mesh.SetTriangles(kv.Value.T, 0); mesh.RecalculateBounds();
                var go = new GameObject("cockpit part");
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = kv.Key;
                // The cabin is lit by the day outside, not shadowed by its own roof into a black box.
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            }
            parts.Clear(); At = Matrix4x4.identity;
        }
    }
}
