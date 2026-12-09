// Dresses the track as a small Swedish town: pavements with kerbs along the roads, houses facing the streets,
// trees and street lamps (ADR-0014, "look", 2026-12-09). Pure decoration: nothing here feeds the simulation,
// and none of it is placed from rules - only from where the roads are, read from the same track JSON.
//
// Style (Kirill): somewhere between low-poly, realistic and cartoon - clean shapes, real proportions, warm
// Scandinavian facade colours. One style only; three switchable styles would weigh the app down.
//
// Everything of one colour is merged into one mesh, so the whole town is a few dozen draw calls - it has to
// run on a phone. The layout is seeded from the track id, so the same track always gets the same town.
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    [ExecuteAlways]
    public sealed class TownDressing : MonoBehaviour
    {
        [Tooltip("File name under Assets/StreamingAssets/tracks. Keep this the same as TrackRunner's.")]
        public string TrackFile = "track.roundabout.yield.001.json";
        [Tooltip("Must match TrackView.LaneWidth: the pavement starts where the road drawing stops.")]
        public float LaneWidth = 7f;
        public float PavementWidth = 3f;
        public float KerbHeight = 0.12f;

        static readonly Color Pavement = new Color(0.62f, 0.62f, 0.60f);
        static readonly Color Kerb = new Color(0.78f, 0.78f, 0.76f);
        static readonly Color Trunk = new Color(0.36f, 0.25f, 0.17f);
        static readonly Color LampGrey = new Color(0.25f, 0.27f, 0.29f);
        static readonly Color LampGlow = new Color(1.0f, 0.93f, 0.70f);
        static readonly Color Window = new Color(0.16f, 0.21f, 0.27f);
        static readonly Color Door = new Color(0.30f, 0.20f, 0.14f);
        // Facades seen in Swedish small towns: falu red, ochre, white, pale yellow, grey-blue, brick, sage.
        static readonly Color[] Facades =
        {
            new Color(0.56f, 0.14f, 0.11f), new Color(0.82f, 0.63f, 0.31f), new Color(0.92f, 0.90f, 0.85f),
            new Color(0.93f, 0.85f, 0.57f), new Color(0.60f, 0.67f, 0.72f), new Color(0.62f, 0.33f, 0.23f),
            new Color(0.62f, 0.70f, 0.58f),
        };
        static readonly Color[] Roofs = { new Color(0.20f, 0.20f, 0.22f), new Color(0.48f, 0.18f, 0.13f), new Color(0.32f, 0.34f, 0.36f) };
        static readonly Color[] Leaves = { new Color(0.24f, 0.45f, 0.20f), new Color(0.30f, 0.52f, 0.24f), new Color(0.20f, 0.38f, 0.22f) };

        readonly Dictionary<Color, Batch> batches = new Dictionary<Color, Batch>();
        readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();
        readonly List<Vector2> segA = new List<Vector2>(), segB = new List<Vector2>();
        readonly List<Vector3> placed = new List<Vector3>();   // x, z, radius of anything standing
        System.Random rng;

        void OnEnable() { Rebuild(); }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            Clear();
            Track track;
            string path = Path.Combine(Application.streamingAssetsPath, "tracks", TrackFile);
            try { track = TrackLoader.Parse(File.ReadAllText(path)); }
            catch (TrackFormatException ex) { Debug.LogError("TownDressing: " + ex.Message, this); return; }
            catch (IOException ex) { Debug.LogError("TownDressing: could not read " + path + ": " + ex.Message, this); return; }

            rng = new System.Random(Hash(track.Id));
            foreach (var kv in track.Lanes) CollectRoad(kv.Value);

            float hw = LaneWidth * 0.5f;
            int i = 0;
            foreach (var kv in track.Lanes) Pavements(kv.Value, hw, i++);
            foreach (var kv in track.Lanes) if (kv.Value.IsRing) IslandTrees(kv.Value, hw);
            foreach (var kv in track.Lanes) StreetFurniture(kv.Value, hw);
            Houses(track, hw);
            Flush();
        }

        void Clear()
        {
            var doomed = new List<GameObject>();
            foreach (Transform c in transform) doomed.Add(c.gameObject);
            foreach (GameObject g in doomed) { if (Application.isPlaying) Destroy(g); else DestroyImmediate(g); }
            batches.Clear(); segA.Clear(); segB.Clear(); placed.Clear();
        }

        // ---- where the roads are

        void CollectRoad(Lane lane)
        {
            int n = Mathf.Max(8, (int)(lane.Length / 2.0));
            Vector2 prev = P(lane.PointAt(0));
            for (int k = 1; k <= n; k++)
            {
                double s = lane.Length * k / n;
                if (lane.IsRing && k == n) s = 0;
                Vector2 cur = P(lane.PointAt(System.Math.Min(s, lane.Length)));
                segA.Add(prev); segB.Add(cur); prev = cur;
            }
        }

        /// <summary>Distance from p to the nearest road centreline.</summary>
        float RoadDistance(Vector2 p)
        {
            float best = float.MaxValue;
            for (int k = 0; k < segA.Count; k++)
            {
                Vector2 a = segA[k], ab = segB[k] - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                float d = (a + ab * t - p).sqrMagnitude;
                if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        bool Free(Vector2 p, float r)
        {
            foreach (var o in placed) if ((new Vector2(o.x, o.y) - p).sqrMagnitude < (o.z + r) * (o.z + r)) return false;
            return true;
        }

        // ---- pavements and kerbs

        void Pavements(Lane lane, float hw, int index)
        {
            // Each lane gets a pavement both sides, cut wherever it would lie on another road - that is what
            // opens the corners at junctions without the track having to say where the junctions are.
            float lift = KerbHeight + index * 0.002f;   // overlapping corners must not flicker
            int n = Mathf.Max(8, (int)(lane.Length / 2.0));
            for (int side = -1; side <= 1; side += 2)
            {
                if (lane.IsRing && (lane.Ccw ? side > 0 : side < 0)) continue;   // a ring's inner side is the island
                float inner = hw, outer = hw + PavementWidth;
                for (int k = 0; k < n; k++)
                {
                    double s0 = lane.Length * k / n, s1 = lane.Length * (k + 1) / n;
                    Vector2 a = P(lane.PointAt(s0)), b = P(lane.PointAt(System.Math.Min(s1, lane.Length - 1e-6)));
                    if (lane.IsRing && k == n - 1) b = P(lane.PointAt(0));
                    Vector2 d = (b - a); if (d.sqrMagnitude < 1e-6f) continue; d.Normalize();
                    Vector2 left = new Vector2(-d.y, d.x) * side;   // side = +1 left of travel, -1 right
                    Vector2 ai = a + left * inner, ao = a + left * outer, bi = b + left * inner, bo = b + left * outer;
                    if (lane.IsRing)
                    {
                        // Offset along the radius at each end, not along one normal per segment: on a curve the
                        // per-segment normals leave wedge-shaped gaps along the outer edge.
                        Vector2 c = P(lane.Center), ra = (a - c).normalized, rb = (b - c).normalized;
                        ai = a + ra * inner; ao = a + ra * outer; bi = b + rb * inner; bo = b + rb * outer;
                    }
                    Vector2 mid = (a + b) * 0.5f + left * (inner + outer) * 0.5f;
                    if (RoadDistance(mid) < hw + PavementWidth * 0.5f - 0.05f) continue;   // lies on another road
                    if (RoadDistance(ao) < hw - 0.05f || RoadDistance(bo) < hw - 0.05f) continue;
                    // Unity draws clockwise faces; which order is clockwise flips with the side of the road.
                    var top = Get(Pavement); var kerb = Get(Kerb);
                    if (side < 0)
                    {
                        top.Quad(V(ai, lift), V(bi, lift), V(bo, lift), V(ao, lift));
                        kerb.Quad(V(ai, 0.02f), V(bi, 0.02f), V(bi, lift), V(ai, lift));   // the kerb face towards the road
                    }
                    else
                    {
                        top.Quad(V(ao, lift), V(bo, lift), V(bi, lift), V(ai, lift));
                        kerb.Quad(V(ai, lift), V(bi, lift), V(bi, 0.02f), V(ai, 0.02f));
                    }
                }
            }
        }

        // ---- trees and lamps

        void StreetFurniture(Lane lane, float hw)
        {
            if (lane.IsRing) return;
            float off = hw + PavementWidth - 0.6f;
            double step = 14;
            for (double s = 6; s < lane.Length - 6; s += step)
            {
                Vector2 a = P(lane.PointAt(s)), b = P(lane.PointAt(System.Math.Min(s + 0.5, lane.Length)));
                Vector2 d = (b - a).normalized; Vector2 left = new Vector2(-d.y, d.x);
                bool lamp = ((int)(s / step)) % 2 == 0;   // every other stop: a lamp each ~28 m
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 p = a + left * side * off;
                    if (RoadDistance(p) < hw + 0.8f || !Free(p, 1.5f)) continue;
                    if (lamp && side < 0) Lamp(p, -side * left);
                    else if (rng.NextDouble() < 0.7) Tree(p, 0.8f + (float)rng.NextDouble() * 0.5f);
                }
            }
        }

        void IslandTrees(Lane ring, float hw)
        {
            float r = (float)ring.Radius - hw - 1.2f;
            if (r < 1.5f) return;
            Vector2 c = P(ring.Center);
            Tree(c, 1.1f);
            for (int k = 0; k < 5; k++)
            {
                float a = k * Mathf.PI * 2f / 5f;
                Bush(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * 0.75f, 0.6f);
            }
        }

        void Tree(Vector2 p, float scale)
        {
            placed.Add(new Vector3(p.x, p.y, 1.6f * scale));
            Box(Get(Trunk), V(p, 0f), 0.35f * scale, 2.2f * scale, 0.35f * scale, 0f);
            Color leaf = Leaves[rng.Next(Leaves.Length)];
            Crown(Get(leaf), V(p, 2.0f * scale), 1.7f * scale, 2.6f * scale);
            Crown(Get(leaf), V(p, 3.4f * scale), 1.2f * scale, 1.9f * scale);
        }

        void Bush(Vector2 p, float scale) { Crown(Get(Leaves[rng.Next(Leaves.Length)]), V(p, 0f), 1.2f * scale, 1.0f * scale); }

        void Lamp(Vector2 p, Vector2 towardRoad)
        {
            placed.Add(new Vector3(p.x, p.y, 0.6f));
            Box(Get(LampGrey), V(p, 0f), 0.14f, 5.2f, 0.14f, 0f);
            Vector2 arm = p + towardRoad * 0.9f;
            Box(Get(LampGrey), V((p + arm) * 0.5f, 5.1f), 0.12f, 0.12f, 1.0f, Mathf.Atan2(towardRoad.x, towardRoad.y) * Mathf.Rad2Deg);
            Box(Get(LampGlow), V(arm, 4.95f), 0.45f, 0.12f, 0.3f, 0f);
        }

        // ---- houses

        void Houses(Track track, float hw)
        {
            // Houses stand in rows along the streets, fronts to the road, with random widths and gaps - that is
            // what makes it read as a town rather than boxes scattered on grass. A second row behind the first
            // fills some of the blocks. A spot is kept only if the whole footprint stays off every road and
            // pavement and clear of what already stands (trees, lamps, other houses).
            float setback = hw + PavementWidth + 1.5f;
            foreach (var kv in track.Lanes)
            {
                Lane lane = kv.Value;
                if (lane.IsRing) continue;
                for (int row = 0; row < 2; row++)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        double s = 4 + rng.NextDouble() * 4;
                        while (s < lane.Length - 4)
                        {
                            float w = 8f + (float)rng.NextDouble() * 6f, depth = 7f + (float)rng.NextDouble() * 4f;
                            double sm = s + w * 0.5;
                            if (sm > lane.Length - 2) break;
                            Vector2 a = P(lane.PointAt(sm)), b = P(lane.PointAt(System.Math.Min(sm + 0.5, lane.Length)));
                            Vector2 d = (b - a).normalized, left = new Vector2(-d.y, d.x) * side;
                            float off = setback + depth * 0.5f + row * (depth + 7f);
                            Vector2 p = a + left * off;
                            if (row == 0 || rng.NextDouble() < 0.6) TryHouse(p, d, left, w, depth, setback);
                            s += w + 1.5 + rng.NextDouble() * 3.5;
                        }
                    }
            }
        }

        void TryHouse(Vector2 p, Vector2 along, Vector2 out_, float w, float depth, float setback)
        {
            float radius = Mathf.Sqrt(w * w + depth * depth) * 0.5f;
            if (!Free(p, radius * 0.8f)) return;
            for (int cx = -1; cx <= 1; cx += 2)
                for (int cy = -1; cy <= 1; cy += 2)
                    if (RoadDistance(p + along * (w * 0.5f * cx) + out_ * (depth * 0.5f * cy)) < setback) return;
            placed.Add(new Vector3(p.x, p.y, radius * 0.8f));
            float yaw = Mathf.Atan2(along.x, along.y) * Mathf.Rad2Deg;
            House(p, yaw, w, depth, 1 + rng.Next(3));
        }

        void House(Vector2 p, float yaw, float w, float depth, int floors)
        {
            const float floorH = 3f;
            float h = floors * floorH + 0.4f;
            Color facade = Facades[rng.Next(Facades.Length)];
            Box(Get(facade), V(p, 0f), depth, h, w, yaw);   // box along the road: length w on the road's axis
            // Gable roof along the long side.
            float roofH = 1.6f + (float)rng.NextDouble() * 1.4f;
            Roof(Get(Roofs[rng.Next(Roofs.Length)]), V(p, h), depth + 0.6f, roofH, w + 0.6f, yaw);

            // Windows and a door on both long faces. Which face looks at the road does not matter: both get them.
            Quaternion q = Quaternion.Euler(0, yaw, 0);
            var win = Get(Window);
            int perRow = Mathf.Max(1, (int)(w / 2.6f));
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 normal = q * new Vector3(side, 0, 0);
                Vector3 along = q * Vector3.forward;
                Vector3 face = V(p, 0f) + normal * (depth * 0.5f + 0.02f);
                for (int f = 0; f < floors; f++)
                    for (int k = 0; k < perRow; k++)
                    {
                        float t = (k + 0.5f) / perRow - 0.5f;
                        bool door = f == 0 && k == perRow / 2;
                        Vector3 c = face + along * (t * w) + Vector3.up * (f * floorH + (door ? 1.1f : 1.6f));
                        float ww = door ? 1.0f : 1.1f, wh = door ? 2.2f : 1.3f;
                        var target = door ? Get(Door) : win;
                        Vector3 a = along * (ww * 0.5f), u = Vector3.up * (wh * 0.5f);
                        if (side > 0) target.Quad(c + a - u, c - a - u, c - a + u, c + a + u);
                        else target.Quad(c - a - u, c + a - u, c + a + u, c - a + u);
                    }
            }
        }

        // ---- shapes

        // A box standing on its base centre. sx across, sy up, sz along, turned by yaw.
        void Box(Batch b, Vector3 baseCentre, float sx, float sy, float sz, float yaw)
        {
            Quaternion q = Quaternion.Euler(0, yaw, 0);
            Vector3 X = q * new Vector3(sx * 0.5f, 0, 0), Z = q * new Vector3(0, 0, sz * 0.5f), Y = new Vector3(0, sy, 0);
            Vector3 c = baseCentre;
            Vector3 p0 = c - X - Z, p1 = c + X - Z, p2 = c + X + Z, p3 = c - X + Z;
            b.Quad(p0 + Y, p3 + Y, p2 + Y, p1 + Y);   // top
            b.Quad(p0, p0 + Y, p1 + Y, p1);           // sides, clockwise seen from outside
            b.Quad(p1, p1 + Y, p2 + Y, p2);
            b.Quad(p2, p2 + Y, p3 + Y, p3);
            b.Quad(p3, p3 + Y, p0 + Y, p0);
        }

        // A gable roof: ridge runs along z, slopes fall to +-x.
        void Roof(Batch b, Vector3 baseCentre, float sx, float rise, float sz, float yaw)
        {
            Quaternion q = Quaternion.Euler(0, yaw, 0);
            Vector3 X = q * new Vector3(sx * 0.5f, 0, 0), Z = q * new Vector3(0, 0, sz * 0.5f), R = new Vector3(0, rise, 0);
            Vector3 c = baseCentre;
            Vector3 l0 = c - X - Z, l1 = c - X + Z, r0 = c + X - Z, r1 = c + X + Z, t0 = c - Z + R, t1 = c + Z + R;
            b.Quad(l0, l1, t1, t0);   // left slope
            b.Quad(r1, r0, t0, t1);   // right slope
            b.Tri(r0, l0, t0);        // gable ends
            b.Tri(l1, r1, t1);
        }

        // A low-poly crown: an eight-sided double cone.
        void Crown(Batch b, Vector3 baseCentre, float radius, float height)
        {
            const int n = 8;
            Vector3 top = baseCentre + Vector3.up * height, mid = baseCentre + Vector3.up * (height * 0.35f);
            for (int k = 0; k < n; k++)
            {
                float a0 = k * Mathf.PI * 2f / n, a1 = (k + 1) * Mathf.PI * 2f / n;
                Vector3 e0 = mid + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * radius;
                Vector3 e1 = mid + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * radius;
                b.Tri(e1, e0, top);
                b.Tri(e0, e1, baseCentre);
            }
        }

        // ---- batching: one mesh per colour

        sealed class Batch
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<int> T = new List<int>();
            public void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                // Each triangle gets its own vertices, so lighting stays faceted - that is the low-poly look.
                int i = V.Count; V.Add(a); V.Add(b); V.Add(c); T.Add(i); T.Add(i + 1); T.Add(i + 2);
            }
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(a, b, c); Tri(a, c, d); }
        }

        Batch Get(Color c)
        {
            Batch b;
            if (!batches.TryGetValue(c, out b)) { b = new Batch(); batches[c] = b; }
            return b;
        }

        void Flush()
        {
            foreach (var kv in batches)
            {
                if (kv.Value.T.Count == 0) continue;
                var go = new GameObject("town " + ColorUtility.ToHtmlStringRGB(kv.Key));
                go.transform.SetParent(transform, false);
                var m = new Mesh { name = go.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.SetVertices(kv.Value.V); m.SetTriangles(kv.Value.T, 0);
                m.RecalculateNormals(); m.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = Mat(kv.Key);
            }
        }

        Material Mat(Color c)
        {
            Material m;
            if (mats.TryGetValue(c, out m) && m != null) return m;
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader s = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
            if (s == null) s = Shader.Find("Standard");
            m = new Material(s) { name = "TownDressing", hideFlags = HideFlags.DontSave, color = c };
            // Matte: houses and trees, not polished plastic.
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.08f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.08f);
            mats[c] = m;
            return m;
        }

        static Vector2 P(Vec2 v) { return new Vector2((float)v.X, (float)v.Y); }
        static Vector3 V(Vector2 p, float y) { return new Vector3(p.x, y, p.y); }
        static int Hash(string s) { unchecked { int h = 17; foreach (char ch in s) h = h * 31 + ch; return h; } }
    }
}
