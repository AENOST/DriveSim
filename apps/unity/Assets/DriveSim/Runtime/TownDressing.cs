// Dresses the track as a small Swedish town: pavements with kerbs along the roads, houses facing the streets,
// trees and street lamps (ADR-0014, "look", 2026-12-09). None of it is placed from rules - only from where the
// roads are, read from the same track JSON. One thing does feed the simulation: the footprint of everything solid
// (tree trunks, lamp posts, houses, hedges, fences, props) in Solids, which TrackRunner hands to
// Simulation.SetObstacles so the car stops at a tree instead of driving through it (Kirill, 2026-12-14).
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
    public sealed partial class TownDressing : MonoBehaviour
    {
        [Tooltip("File name under Assets/StreamingAssets/tracks. Keep this the same as TrackRunner's.")]
        public string TrackFile = "track.roundabout.yield.001.json";
        [Tooltip("Must match TrackView.LaneWidth: the pavement starts where the road drawing stops.")]
        public float LaneWidth = 7f;
        public float PavementWidth = 3f;
        public float KerbHeight = 0.12f;
        [Tooltip("Decoration authored for this track under Assets/StreamingAssets/details (drivesim.details/1). Empty = the track id without 'track.' plus .json. A missing file is fine: the town is just plainer.")]
        public string DetailsFile = "";

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color Pavement = new Color(0.60f, 0.595f, 0.58f);   // concrete slabs
        static readonly Color Setts = new Color(0.50f, 0.49f, 0.475f);      // the row of small granite stones inside the kerb
        static readonly Color Kerb = new Color(0.68f, 0.67f, 0.655f);
        static readonly Color Trunk = new Color(0.33f, 0.28f, 0.22f);
        static readonly Color LampGrey = new Color(0.23f, 0.29f, 0.35f);
        static readonly Color LampGlow = new Color(0.90f, 0.93f, 0.90f);
        static readonly Color Window = new Color(0.24f, 0.31f, 0.36f);
        static readonly Color[] Roofs = { new Color(0.20f, 0.24f, 0.29f), new Color(0.49f, 0.23f, 0.18f), new Color(0.35f, 0.40f, 0.46f) };
        static readonly Color[] Leaves = { new Color(0.29f, 0.43f, 0.23f), new Color(0.36f, 0.49f, 0.26f), new Color(0.23f, 0.36f, 0.21f) };
        // ---- END LOOK

        Dictionary<Color, Batch> batches = new Dictionary<Color, Batch>();
        readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();
        readonly List<Vector2> segA = new List<Vector2>(), segB = new List<Vector2>();
        readonly List<float> segHw = new List<float>();   // half the road's width, per segment
        Vector2 townCentre;
        readonly Placed placed = new Placed();   // x, z, radius of anything standing
        // Segments by grid cell: a big town has tens of thousands of road segments, and RoadEdge used to walk them
        // all for every pavement piece and house - billions of steps, minutes of a frozen editor.
        readonly Dictionary<long, List<int>> segGrid = new Dictionary<long, List<int>>();
        readonly Dictionary<long, int[]> segRound = new Dictionary<long, int[]>();   // SegmentsRound, kept once the roads are in
        const float Cell = 16f;
        // Times an odd number: every cell keeps a key of its own, but the keys spread out. Without it cells along a diagonal
        // hash alike, and looking up a cell was most of the time it took to lay the town out (2026-12-24).
        static long CellKey(int x, int y) { return unchecked((((long)x << 32) ^ (uint)y) * -7046029254386353131L); }
        float townRadius = 400f;   // how far the built-up town reaches from its middle (set in Rebuild)
        readonly List<bool> roadRural = new List<bool>();

        sealed class Placed : IEnumerable<Vector3>
        {
            readonly List<Vector3> all = new List<Vector3>();
            readonly Dictionary<long, List<Vector3>> grid = new Dictionary<long, List<Vector3>>();
            public void Add(Vector3 v)
            {
                all.Add(v); List<Vector3> l; long k = CellKey(Mathf.FloorToInt(v.x / Cell), Mathf.FloorToInt(v.y / Cell));
                if (!grid.TryGetValue(k, out l)) grid[k] = l = new List<Vector3>();
                l.Add(v);
            }
            public void Clear() { all.Clear(); grid.Clear(); }
            /// <summary>Everything standing within one cell of p (16 m): enough for any footprint in this town.</summary>
            public IEnumerable<Vector3> Near(Vector2 p)
            {
                int cx = Mathf.FloorToInt(p.x / Cell), cy = Mathf.FloorToInt(p.y / Cell);
                for (int x = cx - 1; x <= cx + 1; x++) for (int y = cy - 1; y <= cy + 1; y++)
                { List<Vector3> l; if (grid.TryGetValue(CellKey(x, y), out l)) foreach (var v in l) yield return v; }
            }
            public IEnumerator<Vector3> GetEnumerator() { return all.GetEnumerator(); }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() { return all.GetEnumerator(); }
        }
        /// <summary>What the car cannot drive through, in track coordinates. Filled by Rebuild.</summary>
        public readonly List<Obstacle> Solids = new List<Obstacle>();
        /// <summary>Where the street lamps' light comes from, for the evening (LookDirector).</summary>
        public readonly List<Vector3> LampHeads = new List<Vector3>();
        /// <summary>The track id the Solids were built for, so a runner on another track does not use them.</summary>
        public string BuiltFor { get; private set; }
        System.Random rng;

        // In Play the runner builds it, a little each frame (TrackRunner.LoadSteps).
        void OnEnable() { townsAlive++; if (!Application.isPlaying || FindAnyObjectByType<TrackRunner>() == null) Rebuild(); }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            Clear();
            Track track;
            try { track = TrackFiles.Get(TrackFile); }
            catch (TrackFormatException ex) { Debug.LogError("TownDressing: " + ex.Message, this); return; }
            catch (IOException ex) { Debug.LogError("TownDressing: could not read " + TrackFile + ": " + ex.Message, this); return; }
            for (var steps = Build(track); steps.MoveNext();) { }
        }

        /// <summary>The same work in small steps, for the loading screen. Gives how far it has come, 0 to 1. The town is the
        /// same town whether it is built in one go or over many frames.</summary>
        public IEnumerator<float> Build(Track track)
        {
            Clear();
            rng = new System.Random(Hash(track.Id));
            modelTrees = modelBits = 0;
            // The streets: a two-way track's carriageways at their own widths, or an older track's lanes at LaneWidth.
            var roads = new List<KeyValuePair<Lane, float>>();
            if (track.Carriageways.Count > 0) foreach (var cw in track.Carriageways) { roads.Add(new KeyValuePair<Lane, float>(cw.Line, (float)cw.Width * 0.5f)); roadRural.Add(cw.Rural); }
            else foreach (var kv in track.Lanes) { roads.Add(new KeyValuePair<Lane, float>(kv.Value, LaneWidth * 0.5f)); roadRural.Add(false); }
            yield return 0f;
            for (int q = 0; q < roads.Count; q++) { CollectRoad(roads[q].Key, roads[q].Value); GrassRoad(roads[q].Key, roads[q].Value, roadRural[q]); }
            segRound.Clear();
            yield return 0f;
            // The middle of town: the average of the junctions, or of the streets if there is no network.
            townCentre = Vector2.zero; int nc = 0;
            if (track.Network != null) foreach (var j in track.Network.Junctions) { if (track.Zones.ContainsKey(j.AtZone)) { townCentre += P(track.Zones[j.AtZone].Mid); nc++; } }
            if (nc == 0) foreach (var r in roads) { townCentre += P(r.Key.PointAt(r.Key.Length / 2)); nc++; }
            if (nc > 0) townCentre /= nc;
            // How far the built-up town reaches: three quarters of the way out to the furthest town street point.
            float far = 0f;
            for (int q = 0; q < roads.Count; q++)
                if (!roadRural[q]) for (double s = 0; s <= roads[q].Key.Length; s += 20) far = Mathf.Max(far, (P(roads[q].Key.PointAt(s)) - townCentre).magnitude);
            townRadius = Mathf.Max(200f, far * 0.75f);

            PavementLevels(roads); yield return 0f;
            for (int q = 0; q < roads.Count; q++) if (!roadRural[q]) { Pavements(roads[q].Key, roads[q].Value, paveLevel[q]); yield return 0.3f * q / roads.Count; }
            Details(track);   // first, so trees and houses keep clear of what the details author placed
            foreach (var r in roads) if (r.Key.IsRing) IslandTrees(r.Key, r.Value);
            for (int q = 0; q < roads.Count; q++) { if (roadRural[q]) Countryside(roads[q].Key, roads[q].Value); else StreetFurniture(roads[q].Key, roads[q].Value); yield return 0.3f + 0.05f * q / roads.Count; }
            foreach (float f in Houses(roads, track)) yield return 0.35f + 0.35f * f;
            for (int q = 0; q < roads.Count; q++) if (roadRural[q]) Forest(roads[q].Key, roads[q].Value, 1000 + q);   // after the farms: they keep their clearings
            foreach (float f in StreetLife(roads, track)) yield return 0.7f + 0.02f * f;
            yield return 0.72f;
            GravelBoxes(roads); yield return 0.73f;
            foreach (float f in Flush()) yield return 0.73f + 0.07f * f;
            foreach (float f in FlushSquares()) yield return 0.8f + 0.2f * f;
            Debug.Log("TownDressing: " + modelTrees + " model trees, " + lots.Count + " houses, " + modelBits + " garden plants in " + squares.Count + " squares", this);
            BuiltFor = track.Id;
        }

        void Clear()
        {
            ClearSquares();
            var doomed = new List<GameObject>();
            foreach (Transform c in transform) doomed.Add(c.gameObject);
            foreach (GameObject g in doomed) { DropMeshes(g); Remove(g); }
            GrassReset(); settling = false; batches.Clear(); segA.Clear(); segB.Clear(); segHw.Clear(); placed.Clear(); Solids.Clear(); LampHeads.Clear(); BuiltFor = null; segGrid.Clear(); segRound.Clear(); roadRural.Clear(); lots.Clear(); lotGrid.Clear();
        }

        // ---- where the roads are

        void CollectRoad(Lane lane, float hw)
        {
            int n = Mathf.Max(8, (int)(lane.Length / 2.0));
            Vector2 prev = P(lane.PointAt(0));
            for (int k = 1; k <= n; k++)
            {
                double s = lane.Length * k / n;
                if (lane.IsRing && k == n) s = 0;
                Vector2 cur = P(lane.PointAt(System.Math.Min(s, lane.Length)));
                int idx = segA.Count;
                segA.Add(prev); segB.Add(cur); segHw.Add(hw);
                int x0 = Mathf.FloorToInt((Mathf.Min(prev.x, cur.x) - hw) / Cell), x1 = Mathf.FloorToInt((Mathf.Max(prev.x, cur.x) + hw) / Cell);
                int y0 = Mathf.FloorToInt((Mathf.Min(prev.y, cur.y) - hw) / Cell), y1 = Mathf.FloorToInt((Mathf.Max(prev.y, cur.y) + hw) / Cell);
                for (int gx = x0; gx <= x1; gx++) for (int gy = y0; gy <= y1; gy++)
                { List<int> l; long key = CellKey(gx, gy); if (!segGrid.TryGetValue(key, out l)) segGrid[key] = l = new List<int>(); l.Add(idx); }
                prev = cur;
            }
        }

        /// <summary>Metres from p to the nearest road's edge: negative on a road, 0 at the kerb line. Looks one grid
        /// cell around p, so anything further than about 16 m reads as 16 - every caller asks "closer than a few m?".</summary>
        float RoadEdge(Vector2 p)
        {
            // Plain numbers instead of vectors: this is asked hundreds of thousands of times while a big town is built.
            float best = Cell, px = p.x, py = p.y;
            int cx = Mathf.FloorToInt(px / Cell), cy = Mathf.FloorToInt(py / Cell);
            foreach (int k in SegmentsRound(cx, cy))
            {
                Vector2 a = segA[k], b = segB[k];
                float ax = a.x, ay = a.y, abx = b.x - ax, aby = b.y - ay, len2 = abx * abx + aby * aby, t = 0f;
                if (len2 > 1e-6f) { t = ((px - ax) * abx + (py - ay) * aby) / len2; if (t < 0f) t = 0f; else if (t > 1f) t = 1f; }
                float dx = ax + abx * t - px, dy = ay + aby * t - py, reach = best + segHw[k], d2 = dx * dx + dy * dy;
                if (reach <= 0f || d2 > reach * reach * 1.0001f) continue;   // no nearer: the root is not needed
                float d = (float)System.Math.Sqrt(d2) - segHw[k];
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>The road pieces in this cell and the eight round it, each once. Put together the first time a cell is asked.</summary>
        int[] SegmentsRound(int cx, int cy)
        {
            int[] found; long key = CellKey(cx, cy);
            if (segRound.TryGetValue(key, out found)) return found;
            var all = new HashSet<int>(); List<int> l;
            for (int gx = cx - 1; gx <= cx + 1; gx++) for (int gy = cy - 1; gy <= cy + 1; gy++) if (segGrid.TryGetValue(CellKey(gx, gy), out l)) all.UnionWith(l);
            found = new int[all.Count]; all.CopyTo(found);
            return segRound[key] = found;
        }

        bool Free(Vector2 p, float r)
        {
            foreach (var o in placed.Near(p)) if ((new Vector2(o.x, o.y) - p).sqrMagnitude < (o.z + r) * (o.z + r)) return false;
            return !HouseNear(p, r);
        }

        // ---- pavements and kerbs

        int[] paveLevel;               // per road: which of a few heights its pavement has
        const float LevelStep = 0.003f;

        /// <summary>Where two pavements overlap at a corner they must not lie at the same height, or they flicker. Each road
        /// takes the lowest level that no road it meets has, so a town of 66 streets needs a few levels of 3 mm and no
        /// pavement ends in a step.</summary>
        void PavementLevels(List<KeyValuePair<Lane, float>> roads)
        {
            const float cell = 4f;
            paveLevel = new int[roads.Count];
            var at = new Dictionary<long, List<int>>(); var met = new HashSet<int>();
            for (int q = 0; q < roads.Count; q++)
            {
                if (roadRural[q]) continue;
                Lane lane = roads[q].Key; float off = roads[q].Value + PavementWidth * 0.5f; var mine = new HashSet<long>(); met.Clear();
                for (double s = 0; s < lane.Length; s += 2)
                {
                    Vector2 a = P(lane.PointAt(s)), d = (P(lane.PointAt(System.Math.Min(s + 0.5, lane.Length - 1e-6))) - a).normalized, n = new Vector2(-d.y, d.x) * off;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector2 p = a + n * side; int cx = Mathf.FloorToInt(p.x / cell), cy = Mathf.FloorToInt(p.y / cell); mine.Add(((long)cx << 32) ^ (uint)cy);
                        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
                            if (at.TryGetValue(((long)(cx + x) << 32) ^ (uint)(cy + y), out var others)) foreach (int o in others) met.Add(paveLevel[o]);
                    }
                }
                while (met.Contains(paveLevel[q])) paveLevel[q]++;
                foreach (long c in mine) { if (!at.TryGetValue(c, out var l)) at[c] = l = new List<int>(); l.Add(q); }
            }
        }

        void Pavements(Lane lane, float hw, int level)
        {
            // Each lane gets a pavement both sides, cut wherever it would lie on another road - that is what
            // opens the corners at junctions without the track having to say where the junctions are.
            float lift = KerbHeight + level * LevelStep;
            int n = Mathf.Max(8, (int)(lane.Length / 2.0));
            for (int side = -1; side <= 1; side += 2)
            {
                if (lane.IsRing && (lane.Ccw ? side > 0 : side < 0)) continue;   // a ring's inner side is the island
                float inner = hw, outer = hw + PavementWidth; bool open = true; Vector2 endI = Vector2.zero, endO = Vector2.zero;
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
                    if (RoadEdge(mid) < PavementWidth * 0.5f - 0.05f || RoadEdge(ao) < -0.05f || RoadEdge(bo) < -0.05f)   // lies on another road
                    { if (!open) ToTheRoad(lane, side, inner, s0, 1, endI, endO, lift); open = true; continue; }
                    if (open && k > 0) ToTheRoad(lane, side, inner, s0, -1, ai, ao, lift);
                    open = false; endI = bi; endO = bo;
                    Slab(side, ai, ao, bi, bo, lift);
                }
            }
        }

        /// <summary>The pieces above are about 2 m long, so the last whole one stops short of a crossing road. This lays the
        /// rest, up to that road's edge, and closes it with a kerb. No grass is left in the corner.</summary>
        void ToTheRoad(Lane lane, int side, float inner, double s, int way, Vector2 i, Vector2 o, float lift)
        {
            Vector2 toI = i, toO = o; bool longer = false;
            for (int k = 1; k <= 80; k++)
            {
                double at = s + way * k * 0.05; if (at < 0.0 || at > lane.Length - 0.01) break;
                Vector2 a = P(lane.PointAt(at)), n;
                if (lane.IsRing) n = (a - P(lane.Center)).normalized;
                else { double back = System.Math.Max(0.0, at - 0.25); Vector2 d = (P(lane.PointAt(System.Math.Min(lane.Length - 1e-6, back + 0.5))) - P(lane.PointAt(back))).normalized; n = new Vector2(-d.y, d.x) * side; }
                Vector2 ni = a + n * inner, no = a + n * (inner + PavementWidth);
                if (RoadEdge(Vector2.Lerp(ni, no, 0.1f)) < 0f || RoadEdge((ni + no) * 0.5f) < 0f || RoadEdge(no) < 0f) break;
                toI = ni; toO = no; longer = true;
            }
            if (longer) { if (way > 0) Slab(side, i, o, toI, toO, lift); else Slab(side, toI, toO, i, o, lift); }
            KerbEnd(toI, toO, lift);
        }

        void Slab(int side, Vector2 ai, Vector2 ao, Vector2 bi, Vector2 bo, float lift)
        {
            // Unity draws clockwise faces; which order is clockwise flips with the side of the road.
            var top = Get(Pavement); var kerb = Get(Kerb);
            const float strip = 0.11f; Vector2 am = Vector2.Lerp(ai, ao, strip), bm = Vector2.Lerp(bi, bo, strip); var setts = Get(Setts);
            if (side < 0) setts.Quad(V(ai, lift), V(bi, lift), V(bm, lift), V(am, lift)); else setts.Quad(V(am, lift), V(bm, lift), V(bi, lift), V(ai, lift));
            if (side < 0)
            {
                top.Quad(V(am, lift), V(bm, lift), V(bo, lift), V(ao, lift));
                kerb.Quad(V(ai, 0.02f), V(bi, 0.02f), V(bi, lift), V(ai, lift));   // the kerb face towards the road
            }
            else
            {
                top.Quad(V(ao, lift), V(bo, lift), V(bm, lift), V(am, lift));
                kerb.Quad(V(ai, lift), V(bi, lift), V(bi, 0.02f), V(ai, 0.02f));
            }
        }

        /// <summary>Where a pavement stops at a corner: a kerb across its end, seen from both sides, instead of a gap with
        /// grass in it.</summary>
        void KerbEnd(Vector2 i, Vector2 o, float lift)
        {
            var kerb = Get(Kerb);
            kerb.Quad(V(i, 0f), V(o, 0f), V(o, lift), V(i, lift)); kerb.Quad(V(o, 0f), V(i, 0f), V(i, lift), V(o, lift));
        }

        // ---- trees and lamps

        void GravelBoxes(List<KeyValuePair<Lane, float>> roads)
        {
            const string path = "DriveSim/GravelBox";
            GameObject asset = Resources.Load<GameObject>(path + "/GravelBox");
            if (asset == null || PavementWidth < 1.8f) return;
            const float width = 0.68f, length = 1.08f, radius = 0.65f, spacing = 105f;
            var boxes = new List<Vector2>();
            for (int i = 0; i < roads.Count; i++)
            {
                Lane lane = roads[i].Key;
                if (roadRural[i] || lane.IsRing) continue;
                float offset = roads[i].Value + PavementWidth - 0.55f;
                int side = i % 2 == 0 ? -1 : 1;
                for (double s = 24 + i % 4 * 5; s <= lane.Length - 14; s += 210)
                {
                    Vector2 here = P(lane.PointAt(s));
                    Vector2 forward = (P(lane.PointAt(s + 1)) - here).normalized;
                    if (forward.sqrMagnitude < 0.5f) continue;
                    Vector2 verge = new Vector2(-forward.y, forward.x);
                    Vector2 p = here + verge * (side * offset);
                    float edge = RoadEdge(p);
                    if (edge < radius || edge > PavementWidth - width * 0.5f || !Free(p, radius)) continue;
                    if (boxes.Exists(box => (box - p).sqrMagnitude < spacing * spacing)) continue;
                    float yaw = Mathf.Atan2(forward.x, forward.y) * Mathf.Rad2Deg + (side > 0 ? 180f : 0f);
                    if (!LocalDriveSimModel.Place(asset, path, transform, V(p, KerbHeight + paveLevel[i] * LevelStep),
                        Quaternion.Euler(0f, yaw, 0f), width, length)) continue;
                    boxes.Add(p);
                    Solids.Add(Obstacle.Box(new Vec2(p.x, p.y), new Vec2(forward.x, forward.y), length * 0.5f, width * 0.5f));
                }
            }
        }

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
                    if (RoadEdge(p) < 0.8f || !Free(p, 1.5f)) continue;
                    if (lamp && side < 0) Lamp(p, -side * left);
                    else if (rng.NextDouble() < TreeChance(p)) Tree(p, 0.8f + (float)rng.NextDouble() * 0.5f);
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

        /// <summary>where: 0 a street or an island, 1 a garden, 2 the countryside. It decides what grows there.</summary>
        void Tree(Vector2 p, float scale, int where = 0)
        {
            placed.Add(new Vector3(p.x, p.y, 1.6f * scale));
            Solids.Add(Obstacle.Circle(new Vec2(p.x, p.y), 0.25f * scale));   // the trunk; the crown is above the car
            if (RealTree(p, scale, where)) return;   // TownDressing.Trees.cs
            if (ModelTree(p, scale)) return;   // a CC0 birch or leaf tree (TownDressing.Models.cs)
            Box(Get(Trunk), V(p, 0f), 0.35f * scale, 2.55f * scale, 0.35f * scale, Mathf.Repeat(p.x * 17f + p.y * 11f, 90f));
            int leaf = rng.Next(Leaves.Length);
            float angle = CrownPhase(V(p, 0f));
            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * scale;
            Crown(Get(Leaves[leaf]), V(p, 1.95f * scale), 1.52f * scale, (3.15f + 0.35f * Mathf.Cos(angle)) * scale);
            Crown(Get(Leaves[(leaf + 1) % Leaves.Length]), V(p, 2.46f * scale) + offset * 0.66f, 0.89f * scale, 2.15f * scale);
            Crown(Get(Leaves[leaf]), V(p, 2.24f * scale) - offset * 0.69f, 0.84f * scale, 1.89f * scale);
        }

        void Bush(Vector2 p, float scale)
        {
            bool one = rng.Next(2) == 0;
            if (Plant(p, one ? Green.Spirea : Green.Rose, 1.3f * scale) || (UseModels && ModelBit(p, one ? "Bush_1" : "Bush_2", 1.3f * scale))) return;
            Crown(Get(Leaves[rng.Next(Leaves.Length)]), V(p, 0f), 1.2f * scale, 1.0f * scale);
        }

        void Lamp(Vector2 p, Vector2 towardRoad)
        {
            placed.Add(new Vector3(p.x, p.y, 0.6f));
            Solids.Add(Obstacle.Circle(new Vec2(p.x, p.y), 0.12f));
            bool old = StreetThings && Density(p) < 0.3f; Vector2 head = p + towardRoad.normalized * (old ? 0f : StreetThings ? 1.36f : 0.9f);
            LampHeads.Add(new Vector3(head.x, old ? 4.1f : StreetThings ? 5.95f : 4.85f, head.y));
            if (StreetThings) { SquareAt(p).Extras.Add(new Lot { Extra = 5, Thing = Density(p) < 0.3f ? Thing.OldLamp : Thing.Lamp, P = p, Front = towardRoad }); return; }
            Box(Get(LampGrey), V(p, 0f), 0.14f, 5.2f, 0.14f, 0f);
            Vector2 arm = p + towardRoad * 0.9f;
            Box(Get(LampGrey), V((p + arm) * 0.5f, 5.1f), 0.12f, 0.12f, 1.0f, Mathf.Atan2(towardRoad.x, towardRoad.y) * Mathf.Rad2Deg);
            Box(Get(LampGrey), V(arm, 5.01f), 0.45f, 0.10f, 0.30f, 0f);
            Box(Get(LampGlow), V(arm, 4.95f), 0.38f, 0.065f, 0.25f, 0f);
        }

        // ---- houses: TownDressing.Houses.cs

        /// <summary>0 in the middle of town, 1 at the edge of the built-up area and beyond.</summary>
        float Density(Vector2 p) { return Mathf.Clamp01((p - townCentre).magnitude / townRadius); }

        // ---- the country road: no pavements, lamps or houses in rows - trees in loose groups and now and then a farm

        void Countryside(Lane lane, float hw)
        {
            if (lane.IsRing) return;
            for (double s = 10; s < lane.Length - 10; s += 14 + rng.NextDouble() * 10)
            {
                Vector2 a = P(lane.PointAt(s)), b = P(lane.PointAt(System.Math.Min(s + 0.5, lane.Length)));
                Vector2 d = (b - a).normalized;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 left = new Vector2(-d.y, d.x) * side;
                    if (rng.NextDouble() < 0.4)
                    {
                        Vector2 t = a + left * (hw + 6f + (float)rng.NextDouble() * 12f);
                        if (RoadEdge(t) > 4f && Free(t, 1.5f)) Tree(t, 0.9f + (float)rng.NextDouble() * 0.6f, 2);
                    }
                    if (rng.NextDouble() < 0.025)   // a farm, set well back, gable to the road
                    {
                        Vector2 f = a + left * (hw + 28f + (float)rng.NextDouble() * 10f);
                        if (RoadEdge(f) < 12f || !Free(f, 7f) || !AddLot(HouseKind.Cottage, f, -left, 11f, 8f, 5f)) continue;
                        Vector2 barn = f + d * 17f + left * 3f;
                        if (RoadEdge(barn) > 12f && Free(barn, 8f)) AddLot(HouseKind.Barn, barn, -left, 15f, 9f, 5f);
                    }
                }
            }
        }

        /// <summary>Forest in long stretches along the country road, open fields between them. It stands well back from the road and
        /// keeps clear of junctions, so it hides nobody. Its own dice: everything else in town stays where it was. Nothing to drive
        /// into (Solids): the lesson has ended long before a car gets that far out (PracticeArea).</summary>
        void Forest(Lane lane, float hw, int seed)
        {
            if (lane.IsRing || lane.Length < 200 || !RealTrees) return;
            var dice = new System.Random(seed);
            System.Func<float> r = () => (float)dice.NextDouble();
            for (int side = -1; side <= 1; side += 2)
                for (float s = 70f + r() * 120f; s < lane.Length - 70f; s += 110f + r() * 190f)
                {
                    float end = Mathf.Min(s + 90f + r() * 200f, (float)lane.Length - 70f); bool spruce = r() < 0.6f;
                    for (; s < end; s += 4.2f + r() * 2.6f)
                    {
                        Vector2 a = P(lane.PointAt(s)), d = (P(lane.PointAt(System.Math.Min(s + 1, lane.Length))) - a).normalized, left = new Vector2(-d.y, d.x) * side;
                        for (int row = 0; row < ForestRows; row++)
                        {
                            Vector2 p = a + left * (hw + 19f + row * 6.5f + r() * 5f) + d * (r() * 4f - 2f); float k = r(), h = r(); int look = dice.Next();
                            if (RoadEdge(p) < 16f || !Free(p, 2f) || LotAt(p, -1) >= 0) continue;
                            // Birches at the edge, where the light is; tall dark trees behind them.
                            Green g = k < (row == 0 ? 0.30f : 0.10f) ? Green.Birch : (k < 0.80f) == spruce ? Green.Spruce : Green.Pine;
                            SquareAt(p).Extras.Add(new Lot { Extra = 4, Green = g, P = p, W = (g == Green.Birch ? 8f : 10.5f) * (0.75f + 0.55f * h) + row * 1.2f, Seed = look });
                            modelTrees++;
                        }
                    }
                }
        }
        const int ForestRows = 3;

        // ---- authored details (drivesim.details/1)
        // The contract is enforced in CI by packages/sim-contracts (validateDetails): off the road, away from signs,
        // plain shop-sign text. Here the file is read leniently - a prop this build does not know is skipped with a
        // warning, never an error - because decoration must never be able to stop a lesson from loading.

        void Details(Track track)
        {
            string file = string.IsNullOrEmpty(DetailsFile) ? track.Id.Replace("track.", "") + ".json" : DetailsFile;
            string path = Path.Combine(Application.streamingAssetsPath, "details", file);
            if (!GameFile.Exists(path)) return;
            List<object> props;
            try
            {
                var root = Json.Obj(Json.Parse(GameFile.ReadAllText(path)), "details");
                if (Json.Str(Json.Get(root, "schema", "details"), "schema") != "drivesim.details/1" || Json.Str(Json.Get(root, "track", "details"), "track") != track.Id)
                { Debug.LogWarning("TownDressing: " + file + " is not drivesim.details/1 for " + track.Id + "; skipped", this); return; }
                props = Json.Arr(Json.Get(root, "props", "details"), "props");
            }
            catch (System.Exception ex) { Debug.LogWarning("TownDressing: could not read " + file + ": " + ex.Message, this); return; }

            int skipped = 0;
            foreach (var po in props)
            {
                try { if (!Prop(Json.Obj(po, "prop"))) skipped++; }
                catch (JsonException) { skipped++; }
            }
            if (skipped > 0) Debug.LogWarning("TownDressing: skipped " + skipped + " detail(s) this build cannot draw", this);
        }

        bool Prop(Dictionary<string, object> d)
        {
            string type = Json.Str(Json.Get(d, "type", "prop"), "type");
            var pa = Json.Arr(Json.Get(d, "pos", "prop"), "pos");
            Vector2 p = new Vector2((float)Json.Num(pa[0], "x"), (float)Json.Num(pa[1], "y"));
            object o;
            // Track degrees: 0 = east, counter-clockwise. Unity yaw: 0 = +z (north), clockwise.
            float yaw = d.TryGetValue("facing_deg", out o) ? 90f - (float)Json.Num(o, "facing_deg") : 0f;
            float sc = d.TryGetValue("scale", out o) ? Mathf.Clamp((float)Json.Num(o, "scale"), 0.5f, 2f) : 1f;
            Color? tint = null;
            Color parsed;
            if (d.TryGetValue("color", out o) && ColorUtility.TryParseHtmlString(Json.Str(o, "color"), out parsed)) tint = parsed;
            Color wood = new Color(0.52f, 0.40f, 0.29f), metal = LampGrey, stone = Kerb;
            Quaternion q = Quaternion.Euler(0, yaw, 0);
            System.Func<float, float, Vector2> local = (x, z) => { Vector3 v = q * new Vector3(x * sc, 0, z * sc); return p + new Vector2(v.x, v.z); };

            switch (type)
            {
                case "bench":
                    for (int k = 0; k < 3; k++)
                    {
                        Box(Get(tint ?? wood), V(local(0, -0.15f + k * 0.15f), 0.42f * sc), 1.8f * sc, 0.08f * sc, 0.135f * sc, yaw);
                        Box(Get(tint ?? wood), V(local(0, -0.22f), (0.50f + k * 0.15f) * sc), 1.8f * sc, 0.135f * sc, 0.06f * sc, yaw);
                    }
                    Box(Get(metal), V(local(-0.8f, 0), 0), 0.06f * sc, 0.42f * sc, 0.45f * sc, yaw);
                    Box(Get(metal), V(local(0.8f, 0), 0), 0.06f * sc, 0.42f * sc, 0.45f * sc, yaw);
                    break;
                case "picnic_table":
                    for (int k = 0; k < 3; k++) Box(Get(tint ?? wood), V(local(0, (k - 1) * 0.265f), 0.72f * sc), 1.8f * sc, 0.06f * sc, 0.25f * sc, yaw);
                    Box(Get(tint ?? wood), V(local(0, 0.65f), 0.42f * sc), 1.8f * sc, 0.06f * sc, 0.3f * sc, yaw);
                    Box(Get(tint ?? wood), V(local(0, -0.65f), 0.42f * sc), 1.8f * sc, 0.06f * sc, 0.3f * sc, yaw);
                    foreach (float x in new[] { -0.65f, 0.65f })
                    {
                        Box(Get(metal), V(local(x, 0), 0), 0.10f * sc, 0.72f * sc, 0.10f * sc, yaw);
                        Box(Get(metal), V(local(x, 0), 0.37f * sc), 0.10f * sc, 0.05f * sc, 1.5f * sc, yaw);
                    }
                    break;
                case "bin":
                    Box(Get(tint ?? Leaves[2]), V(p, 0), 0.5f * sc, 0.82f * sc, 0.5f * sc, yaw);
                    Box(Get(metal), V(p, 0.82f * sc), 0.5f * sc, 0.08f * sc, 0.5f * sc, yaw);
                    Box(Get(Window), V(local(0, 0.253f), 0.66f * sc), 0.30f * sc, 0.10f * sc, 0.015f * sc, yaw);
                    break;
                case "bollard":
                    Box(Get(tint ?? metal), V(p, 0), 0.18f * sc, 0.84f * sc, 0.18f * sc, 45f);
                    Box(Get(stone), V(p, 0.84f * sc), 0.18f * sc, 0.06f * sc, 0.18f * sc, 45f);
                    break;
                case "planter":
                    Box(Get(tint ?? stone), V(p, 0), 1.2f * sc, 0.42f * sc, 1.2f * sc, yaw);
                    Box(Get(metal), V(p, 0.42f * sc), 1.2f * sc, 0.08f * sc, 1.2f * sc, yaw);
                    Crown(Get(Leaves[1]), V(p, 0.45f * sc), 0.55f * sc, 0.8f * sc);
                    break;
                case "flowerbed":
                    Box(Get(new Color(0.35f, 0.26f, 0.18f)), V(p, 0), 2.6f * sc, 0.12f * sc, 1.6f * sc, yaw);
                    for (int k = 0; k < 6; k++) Crown(Get(k % 2 == 0 ? (tint ?? new Color(0.85f, 0.35f, 0.55f)) : Leaves[0]), V(local(-1f + k * 0.4f, (k % 2) * 0.4f - 0.2f), 0.1f * sc), 0.22f * sc, 0.35f * sc);
                    break;
                case "bike_rack":
                    for (int k = 0; k < 4; k++)
                    {
                        float x = -0.75f + k * 0.5f;
                        foreach (float z in new[] { -0.325f, 0.325f }) Box(Get(tint ?? metal), V(local(x, z), 0), 0.05f * sc, 0.8f * sc, 0.05f * sc, yaw);
                        Box(Get(tint ?? metal), V(local(x, 0), 0.75f * sc), 0.05f * sc, 0.05f * sc, 0.7f * sc, yaw);
                    }
                    break;
                case "bus_shelter":
                    // Frame and low panels; open sightlines above the bench instead of an opaque wall.
                    Box(Get(tint ?? metal), V(local(0, -0.7f), 0), 3.4f * sc, 0.52f * sc, 0.08f * sc, yaw);
                    foreach (float x in new[] { -1.65f, 1.65f })
                    {
                        Box(Get(tint ?? metal), V(local(x, -0.7f), 0), 0.08f * sc, 2.4f * sc, 0.08f * sc, yaw);
                        Box(Get(tint ?? metal), V(local(x, 0.66f), 0), 0.08f * sc, 2.4f * sc, 0.08f * sc, yaw);
                        Box(Get(stone), V(local(x, 0), 0), 0.06f * sc, 0.52f * sc, 1.4f * sc, yaw);
                    }
                    Box(Get(tint ?? metal), V(local(0, -0.1f), 2.4f * sc), 3.6f * sc, 0.12f * sc, 1.6f * sc, yaw);
                    Box(Get(wood), V(local(0, -0.45f), 0.45f * sc), 2.4f * sc, 0.06f * sc, 0.4f * sc, yaw);
                    break;
                case "kiosk":
                    Box(Get(tint ?? new Color(0.82f, 0.63f, 0.31f)), V(p, 0), 2.6f * sc, 2.5f * sc, 2.2f * sc, yaw);
                    Roof(Get(Roofs[1]), V(p, 2.5f * sc), 2.6f * sc, 0.8f * sc, 2.8f * sc, yaw + 90f);
                    Box(Get(Kerb), V(local(0, 1.115f), 0.94f * sc), 1.75f * sc, 1.0f * sc, 0.05f * sc, yaw);
                    Box(Get(Window), V(local(0, 1.145f), 1.0f * sc), 1.6f * sc, 0.9f * sc, 0.04f * sc, yaw);
                    break;
                case "fountain":
                    // A real open basin, not a water box hidden underneath a solid stone lid.
                    Box(Get(stone), V(p, 0), 3.6f * sc, 0.12f * sc, 3.6f * sc, yaw);
                    Box(Get(new Color(0.35f, 0.58f, 0.72f)), V(p, 0.12f * sc), 3.1f * sc, 0.27f * sc, 3.1f * sc, yaw);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Box(Get(stone), V(local(side * 1.675f, 0), 0.12f * sc), 0.25f * sc, 0.38f * sc, 3.6f * sc, yaw);
                        Box(Get(stone), V(local(0, side * 1.675f), 0.12f * sc), 3.1f * sc, 0.38f * sc, 0.25f * sc, yaw);
                    }
                    Box(Get(stone), V(p, 0.4f * sc), 0.5f * sc, 1.4f * sc, 0.5f * sc, yaw);
                    break;
                case "flagpole":
                    Box(Get(new Color(0.9f, 0.9f, 0.9f)), V(p, 0), 0.1f * sc, 7f * sc, 0.1f * sc, 0f);
                    Box(Get(tint ?? new Color(0.0f, 0.32f, 0.58f)), V(local(0.75f, 0), 5.8f * sc), 1.5f * sc, 0.9f * sc, 0.03f * sc, yaw);
                    // The authored flags are Swedish blue (or the default). Put the yellow cross on both faces.
                    if (!tint.HasValue || (tint.Value.b > tint.Value.r + 0.2f && tint.Value.b > tint.Value.g + 0.1f))
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Color gold = new Color(0.99f, 0.80f, 0f);
                            Box(Get(gold), V(local(0.5625f, side * 0.021f), 5.8f * sc), 0.1875f * sc, 0.9f * sc, 0.008f * sc, yaw);
                            Box(Get(gold), V(local(0.234375f, side * 0.021f), 6.16f * sc), 0.46875f * sc, 0.18f * sc, 0.008f * sc, yaw);
                            Box(Get(gold), V(local(1.078125f, side * 0.021f), 6.16f * sc), 0.84375f * sc, 0.18f * sc, 0.008f * sc, yaw);
                        }
                    break;
                case "mailbox":
                    Box(Get(metal), V(p, 0), 0.08f * sc, 1.0f * sc, 0.08f * sc, 0f);
                    Box(Get(tint ?? new Color(0.99f, 0.80f, 0.0f)), V(p, 1.0f * sc), 0.45f * sc, 0.35f * sc, 0.35f * sc, yaw);
                    Box(Get(Window), V(local(0, 0.178f), 1.24f * sc), 0.32f * sc, 0.045f * sc, 0.009f * sc, yaw);
                    break;
                case "tree": Tree(p, 0.8f * sc); return true;   // Tree() adds its own footprint
                case "hedge":
                case "fence":
                {
                    var ta = Json.Arr(Json.Get(d, "to", "prop"), "to");
                    Vector2 b = new Vector2((float)Json.Num(ta[0], "x"), (float)Json.Num(ta[1], "y"));
                    Vector2 mid = (p + b) * 0.5f, dir = b - p;
                    float len = dir.magnitude, segYaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                    if (len < 0.1f) return false;
                    if (type == "hedge") Box(Get(tint ?? Leaves[2]), V(mid, 0), 0.9f * sc, 1.2f * sc, len, segYaw);
                    else
                    {
                        Color fc = tint ?? new Color(0.92f, 0.90f, 0.85f);
                        Box(Get(fc), V(mid, 0.45f * sc), 0.05f * sc, 0.1f * sc, len, segYaw);
                        Box(Get(fc), V(mid, 0.85f * sc), 0.05f * sc, 0.1f * sc, len, segYaw);
                        int posts = Mathf.Max(2, (int)(len / 2f) + 1);
                        for (int k = 0; k < posts; k++) Box(Get(fc), V(Vector2.Lerp(p, b, k / (float)(posts - 1)), 0), 0.1f * sc, 1.05f * sc, 0.1f * sc, segYaw);
                    }
                    for (float t = 0; t <= 1f; t += 2f / Mathf.Max(2f, len)) { Vector2 c = Vector2.Lerp(p, b, t); placed.Add(new Vector3(c.x, c.y, 0.8f)); }
                    Solids.Add(Obstacle.Box(new Vec2(mid.x, mid.y), new Vec2(dir.x, dir.y), len * 0.5f, (type == "hedge" ? 0.45f : 0.1f) * sc));
                    return true;
                }
                case "shop_sign":
                {
                    Color sc2 = tint ?? new Color(0.56f, 0.14f, 0.11f);
                    Box(Get(metal), V(local(-0.5f, 0), 0), 0.08f * sc, 2.6f * sc, 0.08f * sc, 0f);
                    Box(Get(metal), V(local(0.5f, 0), 0), 0.08f * sc, 2.6f * sc, 0.08f * sc, 0f);
                    Box(Get(sc2), V(p, 1.9f * sc), 1.4f * sc, 0.6f * sc, 0.08f * sc, yaw);
                    object txt;
                    if (d.TryGetValue("text", out txt)) Label(Json.Str(txt, "text"), V(local(0, 0.05f), 2.2f * sc), yaw, sc);
                    break;
                }
                default: return false;
            }
            placed.Add(new Vector3(p.x, p.y, 1.2f * sc));
            Solids.Add(Obstacle.Circle(new Vec2(p.x, p.y), 0.7f * sc));   // a bench, a sign, a bin: roughly its size
            return true;
        }

        // Shop-sign text: a legacy TextMesh with the built-in font, white on the board, on both faces.
        void Label(string text, Vector3 pos, float yaw, float sc)
        {
            for (int side = 0; side < 2; side++)
            {
                var go = new GameObject("label");
                go.transform.SetParent(transform, false);
                Vector3 normal = Quaternion.Euler(0, yaw, 0) * Vector3.forward * (side == 0 ? 0.05f : -0.05f) * sc;
                go.transform.position = pos + normal;
                go.transform.rotation = Quaternion.Euler(0, yaw + (side == 0 ? 180f : 0f), 0);
                var tm = go.AddComponent<TextMesh>();
                Font f = BuiltinFont();
                if (f == null) { Destroy0(go); return; }   // no font in this build: a blank board beats an error
                if (words == null) words = LookMat.Words(f);
                tm.font = f;
                go.GetComponent<MeshRenderer>().sharedMaterial = words != null ? words : f.material;
                tm.text = text; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
                tm.characterSize = 0.06f * sc; tm.fontSize = 48; tm.color = Color.white;
            }
        }

        static Font font; static Material words;
        static Font BuiltinFont()
        {
            if (font != null) return font;
            // Unity 2022.2+ ships LegacyRuntime.ttf; older versions called it Arial.ttf.
            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch (System.ArgumentException) { }
            if (font == null) try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch (System.ArgumentException) { }
            return font;
        }

        static void Destroy0(GameObject g) { if (Application.isPlaying) Destroy(g); else DestroyImmediate(g); }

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

        static float CrownPhase(Vector3 p) => Mathf.Repeat(p.x * 0.37f + p.z * 0.51f, Mathf.PI * 2f);

        // Gently irregular ellipsoids with smooth normals. The phase leaves the layout's random stream alone.
        void Crown(Batch b, Vector3 baseCentre, float radius, float height)
        {
            const int sides = 12, rings = 5;
            float phase = CrownPhase(baseCentre);
            float halfHeight = height * 0.5f;
            Vector3 centre = baseCentre + Vector3.up * halfHeight;
            var points = new Vector3[sides * rings];
            var normals = new Vector3[points.Length];
            for (int ring = 0; ring < rings; ring++)
            {
                float latitude = Mathf.PI * ((ring + 1f) / (rings + 1f) - 0.5f);
                float width = Mathf.Cos(latitude), y = Mathf.Sin(latitude);
                for (int k = 0; k < sides; k++)
                {
                    float angle = phase + k * Mathf.PI * 2f / sides;
                    float ripple = 1f + 0.09f * Mathf.Sin(3f * angle + latitude * 2f)
                                      + 0.05f * Mathf.Cos(5f * angle - phase);
                    float x = Mathf.Cos(angle) * width, z = Mathf.Sin(angle) * width;
                    int i = ring * sides + k;
                    points[i] = centre + new Vector3(x * radius * ripple, y * halfHeight, z * radius * ripple);
                    normals[i] = new Vector3(x / radius, y / halfHeight, z / radius).normalized;
                }
            }
            void Triangle(int i, int j, int k) => b.Tri(points[i], points[j], points[k], normals[i], normals[j], normals[k]);
            for (int k = 0; k < sides; k++)
            {
                int next = (k + 1) % sides;
                b.Tri(points[k], points[next], baseCentre, normals[k], normals[next], Vector3.down);
                for (int ring = 0; ring < rings - 1; ring++)
                {
                    int i = ring * sides + k, j = ring * sides + next;
                    Triangle(j, i, i + sides);
                    Triangle(j, i + sides, j + sides);
                }
                int last = (rings - 1) * sides;
                b.Tri(points[last + next], points[last + k], baseCentre + Vector3.up * height,
                    normals[last + next], normals[last + k], Vector3.up);
            }
        }

        // ---- batching: one mesh per colour

        sealed class Batch
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                Tri(a, b, c, n, n, n);
            }
            public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
            {
                V.Add(a); V.Add(b); V.Add(c);
                N.Add(na); N.Add(nb); N.Add(nc);
            }
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(a, b, c); Tri(a, c, d); }
        }

        Batch Get(Color c)
        {
            Batch b;
            if (!batches.TryGetValue(c, out b)) { b = new Batch(); batches[c] = b; }
            return b;
        }

        // One mesh per colour per 250 m tile: a mesh per colour for the whole town could never be culled, so the
        // GPU drew every house in a 3 km town every frame. Tiles off screen are skipped by Unity's frustum culling.
        const float Tile = 250f;

        IEnumerable<float> Flush()
        {
            int done = 0;
            foreach (var kv in batches)
            {
                yield return (float)done++ / batches.Count;
                var src = kv.Value;
                var tiles = new Dictionary<long, Batch>();
                for (int t = 0; t + 2 < src.V.Count; t += 3)   // every triangle has its own three vertices (Batch.Tri)
                {
                    Vector3 c = (src.V[t] + src.V[t + 1] + src.V[t + 2]) / 3f;
                    long key = CellKey(Mathf.FloorToInt(c.x / Tile), Mathf.FloorToInt(c.z / Tile));
                    if (!tiles.TryGetValue(key, out var batch)) tiles[key] = batch = new Batch();
                    batch.Tri(src.V[t], src.V[t + 1], src.V[t + 2], src.N[t], src.N[t + 1], src.N[t + 2]);
                }
                foreach (var tile in tiles)
                {
                    Draw(kv.Key, tile.Value, transform); yield return (float)done / batches.Count;
                }
            }
        }

        /// <summary>A batch as one mesh under parent.</summary>
        void Draw(Color colour, Batch batch, Transform parent)
        {
            var m = new Mesh { name = "town " + ColorUtility.ToHtmlStringRGB(colour), indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var tri = new List<int>(batch.V.Count);
            for (int k = 0; k < batch.V.Count; k++) tri.Add(k);
            m.SetVertices(batch.V); m.SetTriangles(tri, 0); m.SetNormals(batch.N);
            if (colour == Pavement) m.uv = VisualLook.PlanarUV(batch.V, 2.4f);
            else if (colour == Setts) m.uv = VisualLook.PlanarUV(batch.V, 0.7f);
            m.RecalculateBounds();
            Show(m, colour, parent);
        }

        void Show(Mesh m, Color colour, Transform parent)
        {
            var go = Child(m.name, parent);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = Mat(colour);
        }

        /// <summary>Everything here is built again each time the scene opens (OnEnable), so none of it is saved with the
        /// scene: the big town's meshes made that one file 1 GB of the player (2026-12-22).</summary>
        static GameObject Child(string name, Transform parent)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild };
            go.transform.SetParent(parent, false);
            return go;
        }

        static void Remove(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        static void DropMeshes(GameObject g) { foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) Remove(mf.sharedMesh); }

        Material Mat(Color c)
        {
            Material m;
            if (mats.TryGetValue(c, out m) && m != null) return m;
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader s = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
            if (s == null) s = Shader.Find("Standard");
            if (LookMat.Surface != null) s = LookMat.Surface;
            m = new Material(s) { name = "TownDressing", hideFlags = HideFlags.DontSave, color = c };
            // Matte: houses and trees, not polished plastic.
            VisualLook.Matte(m);
            if (c == Pavement || c == Setts) { m.mainTexture = c == Setts ? VisualLook.Setts : VisualLook.Paving; VisualLook.Scale(m, c == Setts ? 0.7f : 2.4f); VisualLook.Matte(m, 0.12f); LookMat.Detail(m, 1f, 0.8f, 900f, 0f, true, true); }
            else LookMat.Detail(m, 0f, 0f, 300f, 0f, true, false);
            if (c == LampGlow) { var glass = LookMat.Lamp(c, 2.2f, 0.6f, true); if (glass != null) m = glass; }
            mats[c] = m;
            return m;
        }

        static Vector2 P(Vec2 v) { return new Vector2((float)v.X, (float)v.Y); }
        static Vector3 V(Vector2 p, float y) { return new Vector3(p.x, y, p.y); }
        static int Hash(string s) { unchecked { int h = 17; foreach (char ch in s) h = h * 31 + ch; return h; } }
    }
}
