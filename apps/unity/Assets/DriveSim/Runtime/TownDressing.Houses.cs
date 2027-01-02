// Where the houses stand, and how they get on screen (Kirill, 2026-12-23: more Swedish, more realistic, "squash them
// closer to each other so it feels more populated"). What a house looks like is SwedishHouse.cs.
//
// Layout. The town has three rings, as before: a centre of stone blocks wall to wall; around it streets that are each
// one thing - a wooden row, a landshovdinge row or 1940s blocks; and villas at the edge, 3-5 m apart (was 7-16) behind
// fences and hedges. A footprint is tested as the rectangle it is. The old test used circles, which cannot stand wall
// to wall, so most of the houses meant for the centre were never built.
//
// What must stay visible: no house, fence or hedge stands nearer a junction than the old layout's houses did
// (JunctionClear), and fences and hedges are at most 1 m high, below the driver's eyes.
//
// Drawing. Every lot is drawn twice by the same code: plainly for the whole town at the start, and in detail for the
// squares near the camera, a few houses a frame so driving never stutters. One mesh per surface per square.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class TownDressing
    {
        struct Lot
        {
            public HouseKind Kind; public Vector2 P, Front, Along; public float W, D; public int Seed, Free; public bool Behind;
            public Vector2 A, B; public int Extra;   // Extra 1 fence, 2 hedge (A to B), 3 yard gate, 4 something green (W its height), 5 street furniture; 0 a house
            public Green Green; public Thing Thing;
        }
        readonly List<Lot> lots = new List<Lot>();                                         // houses only: what others must keep clear of
        readonly Dictionary<long, List<int>> lotGrid = new Dictionary<long, List<int>>();
        readonly List<Vector3> junctions = new List<Vector3>();                             // x, y and how far houses keep from it
        const float LotCell = 32f, CornerSetback = 2.0f;
        const int HousesPerFrame = 2;
        // Houses further off than this are not in memory. On a computer that is where the haze is solid (SceneLook:
        // 1250 m), so nothing is missing; a phone gives up the last hazy stretch for half the memory.
        const float HousesM = 1300f, HousesPhoneM = 700f;
        static readonly Color Gravel = new Color(0.60f, 0.57f, 0.52f);

        IEnumerable<float> Houses(List<KeyValuePair<Lane, float>> roads, Track track)
        {
            junctions.Clear();
            if (track.Network != null) foreach (var j in track.Network.Junctions)
            {
                if (j.Kind == "roundabout" || !track.Zones.ContainsKey(j.AtZone)) continue;   // a ring's own road keeps houses away
                junctions.Add(JunctionClear(P(track.Zones[j.AtZone].Mid)));
            }
            for (int q = 0; q < roads.Count; q++)
            {
                if (roadRural[q] || roads[q].Key.IsRing) continue;
                for (int side = -1; side <= 1; side += 2) { Row(roads[q].Key, roads[q].Value, side, false); Row(roads[q].Key, roads[q].Value, side, true); yield return 0.9f * q / roads.Count; }
            }
            for (int i = 0; i < lots.Count; i++)   // an end nobody built against gets windows
            {
                var l = lots[i]; l.Free = 0;
                Vector2 ax = new Vector2(l.Front.y, -l.Front.x);   // the house's own x axis: up x front
                for (int s = 0; s < 2; s++) if (LotAt(l.P + ax * ((s == 0 ? -1f : 1f) * (l.W * 0.5f + 0.7f)), i) < 0) l.Free |= 1 << s;
                lots[i] = l; SquareAt(l.P).Lots.Add(l);
                if (i % 500 == 499) yield return 0.9f + 0.1f * i / lots.Count;
            }
        }

        /// <summary>The middle of a junction and the radius houses stay out of: the corner of a block 4.5 m from both
        /// kerbs, where the old layout's nearest corner could be, and a third more: corners are cut, as they are in real blocks.</summary>
        Vector3 JunctionClear(Vector2 c)
        {
            float hw = 3f; int cx = Mathf.FloorToInt(c.x / Cell), cy = Mathf.FloorToInt(c.y / Cell); List<int> l;
            if (segGrid.TryGetValue(CellKey(cx, cy), out l)) foreach (int k in l) hw = Mathf.Max(hw, segHw[k]);
            return new Vector3(c.x, c.y, (hw + 4.5f) * 1.4143f * 1.3f);
        }

        /// <summary>One side of one street. behind: the houses in the yards at the back, seen over and between the front ones.</summary>
        void Row(Lane lane, float hw, int side, bool behind)
        {
            double s = 3 + rng.NextDouble() * 2; bool yard = false;
            while (s < lane.Length - 6)
            {
                Vector2 at = P(lane.PointAt(s)); float r = Density(at);
                HouseKind kind = KindAt(at, r); bool villa = kind == HouseKind.Cottage || kind == HouseKind.Villa;
                if (behind && villa) { s += 12; continue; }
                float w, d, setback, gap = 0f;
                switch (kind)
                {
                    case HouseKind.Stone: w = 13f + R() * 8f; d = 11.5f; setback = 0.3f; break;
                    case HouseKind.Governor: w = 13f + R() * 6f; d = 10.5f; setback = 0.4f; break;
                    case HouseKind.Folkhem: w = 17f + R() * 7f; d = 10f; setback = 2.6f; gap = 3.5f + R() * 2f; break;
                    case HouseKind.TownWood: w = 9f + R() * 5.5f; d = 8.5f; setback = 0.7f; break;
                    default: w = 8.8f + R() * 2.4f; d = 7.4f + R(); setback = 4.2f; gap = 3f + R() * 2f; break;
                }
                // Near a junction the wall steps back to where the old layout had it, or a driver coming up to a give-way
                // line would see less of the crossing street than before.
                if (JunctionWithin(at, 45f)) setback = Mathf.Max(setback, CornerSetback);
                if (behind) { if (R() < 0.45f) { s += w; continue; } gap = 1.5f + R() * 5f; }
                bool built = false, gate = false;
                for (int shrink = 0; shrink < (villa ? 1 : 2) && !built; shrink++)   // a narrower house often still fits
                {
                    if (shrink == 1) w = Mathf.Max(8.5f, w * 0.68f);
                    double mid = s + w * 0.5; if (mid + w * 0.5 > lane.Length - 1) break;
                    Vector2 a = P(lane.PointAt(mid)), d0 = (P(lane.PointAt(System.Math.Min(mid + w * 0.4, lane.Length))) - P(lane.PointAt(mid - w * 0.4))).normalized;   // the chord: follows a bend
                    Vector2 out_ = new Vector2(-d0.y, d0.x) * side; float off = hw + PavementWidth + setback + d * 0.5f;
                    if (behind) off += 11.5f + 6f + 2f * R();
                    Vector2 p = a + out_ * off;
                    built = AddLot(kind, p, -out_, w, d, PavementWidth + setback - 0.25f, behind);
                    if (!built || behind) continue;
                    Forecourt(p, d0, out_, w, d, setback, kind);
                    if (villa) Garden(p, d0, out_, w, d, setback, gap);
                    else if (kind == HouseKind.TownWood && yard && R() < 0.35f) { gate = true; gap = 3.2f; }
                    if (gate)
                    {
                        Vector2 g = p + d0 * ((w + gap) * 0.5f) - out_ * (d * 0.5f - 0.3f);
                        if (RoadEdge(g + d0 * 1.6f) > PavementWidth && ClearOfJunctions(g)) SquareAt(g).Extras.Add(new Lot { Extra = 3, P = g, Front = -out_, W = gap, Seed = rng.Next() });
                    }
                    yard = !yard;
                }
                s += built ? w + gap + 0.02f : 1.5;
            }
        }

        float R() { return (float)rng.NextDouble(); }

        /// <summary>What a street is lined with. Decided per 130 m square, so a street has one character for a while.</summary>
        HouseKind KindAt(Vector2 p, float r)
        {
            int cell = Mathf.Abs(Hash(Mathf.FloorToInt(p.x / 130f) + ":" + Mathf.FloorToInt(p.y / 130f))) % 10;
            if (r < 0.3f) return R() < 0.82f ? HouseKind.Stone : HouseKind.Governor;
            if (r > 0.65f) return R() < 0.55f ? HouseKind.Cottage : HouseKind.Villa;
            if (r < 0.42f && cell < 5) return HouseKind.Governor;
            return cell < 2 ? HouseKind.Governor : cell < 5 ? HouseKind.Folkhem : HouseKind.TownWood;
        }

        /// <summary>Street trees where there is room for a crown: few where houses stand right at the pavement.</summary>
        double TreeChance(Vector2 p) { float r = Density(p); return r < 0.3f ? 0.06 : r > 0.65f ? 0.6 : 0.2; }

        /// <summary>Put up a house if its whole footprint is clear of roads, junctions, other houses and what already
        /// stands there. front: unit vector towards the street.</summary>
        bool AddLot(HouseKind kind, Vector2 p, Vector2 front, float w, float d, float clearOfKerb, bool behind = false)
        {
            Vector2 along = new Vector2(front.y, -front.x); float hw = w * 0.5f, hd = d * 0.5f;
            int steps = Mathf.Max(2, Mathf.CeilToInt(w / 5f));
            for (int k = 0; k <= steps; k++) for (int z = -1; z <= 1; z++)
            {
                Vector2 q = p + along * (w * k / steps - hw) + front * (hd * z);
                if (RoadEdge(q) < clearOfKerb || !ClearOfJunctions(q)) return false;
            }
            foreach (int i in LotsNear(p, w)) if (Overlap(lots[i], p, along, front, hw - 0.06f, hd - 0.06f)) return false;
            foreach (var o in placed.Near(p)) if (Outside(p, along, front, hw, hd, new Vector2(o.x, o.y)) < Mathf.Min(o.z, 1.0f)) return false;
            // placed.Near looks 16 m around the middle; a wide house reaches further, so ask at its ends too.
            for (int e = -1; e <= 1; e += 2) foreach (var o in placed.Near(p + along * (hw * e))) if (Outside(p, along, front, hw, hd, new Vector2(o.x, o.y)) < Mathf.Min(o.z, 1.0f)) return false;
            long key = CellKey(Mathf.FloorToInt(p.x / LotCell), Mathf.FloorToInt(p.y / LotCell)); List<int> l;
            if (!lotGrid.TryGetValue(key, out l)) lotGrid[key] = l = new List<int>();
            l.Add(lots.Count);
            lots.Add(new Lot { Kind = kind, P = p, Front = front, Along = along, W = w, D = d, Seed = rng.Next(), Behind = behind });
            Solids.Add(Obstacle.Box(new Vec2(p.x, p.y), new Vec2(along.x, along.y), hw, hd));
            return true;
        }

        bool ClearOfJunctions(Vector2 p)
        {
            foreach (var j in junctions) { float x = p.x - j.x, y = p.y - j.y; if (x * x + y * y < j.z * j.z) return false; }
            return true;
        }

        bool JunctionWithin(Vector2 p, float m)
        {
            foreach (var j in junctions) { float x = p.x - j.x, y = p.y - j.y; if (x * x + y * y < m * m) return true; }
            return false;
        }

        IEnumerable<int> LotsNear(Vector2 p, float w)
        {
            int x0 = Mathf.FloorToInt(p.x / LotCell), y0 = Mathf.FloorToInt(p.y / LotCell);
            for (int x = x0 - 1; x <= x0 + 1; x++) for (int y = y0 - 1; y <= y0 + 1; y++)
            { List<int> l; if (lotGrid.TryGetValue(CellKey(x, y), out l)) foreach (int i in l) yield return i; }
        }

        int LotAt(Vector2 q, int not)
        {
            foreach (int i in LotsNear(q, 0f)) if (i != not && Outside(lots[i].P, lots[i].Along, lots[i].Front, lots[i].W * 0.5f, lots[i].D * 0.5f, q) <= 0f) return i;
            return -1;
        }

        bool HouseNear(Vector2 q, float r)
        {
            foreach (int i in LotsNear(q, 0f)) if (Outside(lots[i].P, lots[i].Along, lots[i].Front, lots[i].W * 0.5f, lots[i].D * 0.5f, q) < r) return true;
            return false;
        }

        /// <summary>Metres from q to a rectangle; 0 or less inside it.</summary>
        static float Outside(Vector2 c, Vector2 ax, Vector2 ay, float hx, float hy, Vector2 q)
        {
            float x = Mathf.Abs(Vector2.Dot(q - c, ax)) - hx, y = Mathf.Abs(Vector2.Dot(q - c, ay)) - hy;
            if (x <= 0f && y <= 0f) return Mathf.Max(x, y);
            x = Mathf.Max(0f, x); y = Mathf.Max(0f, y); return Mathf.Sqrt(x * x + y * y);
        }

        /// <summary>Do two rectangles overlap? (Separating axes: the sides of each.)</summary>
        static bool Overlap(Lot l, Vector2 p, Vector2 ax, Vector2 ay, float hx, float hy)
        {
            Vector2 d = p - l.P; float lx = l.W * 0.5f, ly = l.D * 0.5f;
            foreach (Vector2 n in new[] { ax, ay, l.Along, l.Front })
            {
                float a = hx * Mathf.Abs(Vector2.Dot(ax, n)) + hy * Mathf.Abs(Vector2.Dot(ay, n)), b = lx * Mathf.Abs(Vector2.Dot(l.Along, n)) + ly * Mathf.Abs(Vector2.Dot(l.Front, n));
                if (Mathf.Abs(Vector2.Dot(d, n)) >= a + b) return false;
            }
            return true;
        }

        // ---- between the wall and the pavement

        /// <summary>Paving up to the wall where houses stand at the street; a garden path to the door elsewhere.</summary>
        void Forecourt(Vector2 p, Vector2 along, Vector2 out_, float w, float d, float setback, HouseKind kind)
        {
            Vector2 wall = p - out_ * (d * 0.5f);
            if (setback < 2.1f) { Ground(Pavement, wall, along, out_, w * 0.5f + 0.1f, setback + 0.5f, KerbHeight - 0.012f); return; }
            Ground(Gravel, wall, along, out_, 0.75f, setback + 0.1f, 0.03f);
        }

        /// <summary>A flat patch from the wall out towards the street, half metres to each side.</summary>
        void Ground(Color c, Vector2 wall, Vector2 along, Vector2 out_, float half, float reach, float y)
        {
            GrassBare(wall, along, out_, half, reach);
            Vector3 a = V(wall - along * half, y), b = V(wall + along * half, y), e = V(wall + along * half - out_ * reach, y), f = V(wall - along * half - out_ * reach, y);
            Up(Get(c), a, b, e); Up(Get(c), a, e, f);
        }

        /// <summary>A villa's front garden: a fence or hedge along the pavement with openings for the path and the drive,
        /// flowers and bushes, a shed further in and now and then a tree at the back.</summary>
        void Garden(Vector2 p, Vector2 along, Vector2 out_, float w, float d, float setback, float gap)
        {
            Vector2 line = p - out_ * (d * 0.5f + setback - 0.45f); float half = (w + gap) * 0.5f; bool hedge = R() < 0.45f; int drive = R() < 0.5f ? -1 : 1;
            FenceRun(line, along, out_, drive < 0 ? -half + 3.2f : -half, -0.8f, hedge);
            FenceRun(line, along, out_, 0.8f, drive > 0 ? half - 3.2f : half, hedge);
            Vector2 sh = p + along * (drive * (w * 0.5f + gap * 0.5f)) + out_ * (d * 0.5f + 1.5f);
            Ground(Gravel, sh - out_ * 2.4f, along, out_, 1.25f, d + setback, 0.028f);
            if (R() < 0.6f) AddLot(HouseKind.Shed, sh, -out_, 3.0f, 4.6f, 5f);
            for (int g = 0; g < 6; g++)
            {
                float x = (R() - 0.5f) * (w - 0.5f); if (Mathf.Abs(x) < 1.7f) continue;
                Vector2 q = p - out_ * (d * 0.5f + 0.7f + R() * 1.6f) + along * x;
                if (RoadEdge(q) > PavementWidth + 0.8f && Free(q, 0.4f)) GardenBit(q);
            }
            if (R() < 0.6f)
            {
                Vector2 t = p + out_ * (d * 0.5f + 4f) + along * ((R() - 0.5f) * w);
                if (RoadEdge(t) > 4f && Free(t, 1.5f)) Tree(t, 0.8f + R() * 0.4f, 1);
            }
        }

        void FenceRun(Vector2 line, Vector2 along, Vector2 out_, float x0, float x1, bool hedge)
        {
            if (x1 - x0 < 0.6f) return;
            Vector2 a = line + along * x0, b = line + along * x1, m = (a + b) * 0.5f;
            foreach (Vector2 q in new[] { a, m, b }) if (RoadEdge(q) < PavementWidth + 0.15f || !ClearOfJunctions(q) || !Free(q, 0.3f)) return;
            // FrontGarden's hedge and pickets are two-sided, so the order of the ends does not matter.
            SquareAt(m).Extras.Add(new Lot { Extra = hedge ? 2 : 1, A = a, B = b, P = m });
            Solids.Add(Obstacle.Box(new Vec2(m.x, m.y), new Vec2(along.x, along.y), (x1 - x0) * 0.5f, hedge ? 0.35f : 0.06f));
        }

        // ---- drawing

        void DrawLot(HouseMesh into, Lot l, bool detail)
        {
            Vector3 front = new Vector3(l.Front.x, 0f, l.Front.y);
            if (l.Extra == 1 || l.Extra == 2) SwedishHouse.FrontGarden(into, detail, V(l.A, 0f), V(l.B, 0f), l.Extra == 2, l.Extra == 2 ? 1.0f : 0.95f);
            else if (l.Extra == 4) SwedishTree.Draw(into, detail, l.Green, V(l.P, 0f), l.W, l.Seed);
            else if (l.Extra == 5) SwedishHouse.Street(into, detail, l.Thing, V(l.P, l.W), front, l.Seed);
            else if (l.Extra == 3) SwedishHouse.YardGate(into, detail, V(l.P, 0f), front, l.W, l.Seed);
            else SwedishHouse.Draw(into, detail && !l.Behind, l.Kind, V(l.P, 0f), front, l.W, l.D, l.Seed, l.Free);
        }

        void FarHouses(Square q)
        {
            if (q.Lots.Count + q.Extras.Count == 0) return;
            var m = new HouseMesh();
            foreach (var l in q.Lots) DrawLot(m, l, false);
            foreach (var l in q.Extras) DrawLot(m, l, false);
            q.HousesFar = ShowHouses(m, "houses far");
        }

        /// <summary>Carry on with the detailed houses of a square near the camera, at most n houses now. True when done.</summary>
        bool BuildHouses(Square q, int n)
        {
            if (q.HousesNear != null) return true;
            int all = q.Lots.Count + q.Extras.Count; if (all == 0) return true;
            bool atOnce = n == int.MaxValue;
            if (q.Work == null) { q.Work = new HouseMesh(); q.Next = 0; }
            for (; n > 0 && q.Next < all; n--, q.Next++) DrawLot(q.Work, q.Next < q.Lots.Count ? q.Lots[q.Next] : q.Extras[q.Next - q.Lots.Count], true);
            if (q.Next < all) return false;
            // The meshes, one surface a call: sending all of a square to the graphics card at once is a visible hitch.
            if (q.Coming == null) { q.Coming = Child("houses near", transform); q.Coming.SetActive(false); q.Surface = 0; }
            do { ShowPart(q.Work, q.Surface++, q.Coming.transform); } while (atOnce && q.Surface < q.Work.Parts.Length);
            if (q.Surface < q.Work.Parts.Length) return false;
            q.HousesNear = q.Coming; q.Coming = null; q.Work = null;
            q.HousesNear.SetActive(true);
            if (q.HousesFar != null) q.HousesFar.SetActive(false);
            return true;
        }

        /// <summary>The plain houses of squares come into memory and leave it with distance (Play only; the editor's Scene
        /// view shows the whole town). One square a frame.</summary>
        void KeepFar(Square q, float d, ref int budget)
        {
            float reach = Application.isMobilePlatform ? HousesPhoneM : HousesM;
            if (q.HousesFar == null) { if (d < reach && budget > 0 && q.Lots.Count + q.Extras.Count > 0) { budget--; FarHouses(q); if (q.HousesNear != null) q.HousesFar.SetActive(false); } }
            else if (d > reach + 60f) { DropMeshes(q.HousesFar); Remove(q.HousesFar); q.HousesFar = null; }
        }

        void DropHouses(Square q)
        {
            q.Work = null;
            if (q.Coming != null) { DropMeshes(q.Coming); Remove(q.Coming); q.Coming = null; }
            if (q.HousesNear != null) { DropMeshes(q.HousesNear); Remove(q.HousesNear); q.HousesNear = null; }
            if (q.HousesFar != null) q.HousesFar.SetActive(true);
        }

        GameObject ShowHouses(HouseMesh h, string name)
        {
            var root = Child(name, transform);
            for (int s = 0; s < h.Parts.Length; s++) ShowPart(h, s, root.transform);
            return root;
        }

        void ShowPart(HouseMesh h, int s, Transform root)
        {
            var p = h.Parts[s]; if (p == null || p.I.Count == 0) return;
            var m = new Mesh { name = root.name + " " + (Surf)s, indexFormat = p.V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(p.V); m.SetNormals(p.N); m.SetTangents(p.T); m.SetUVs(0, p.UV); m.SetColors(p.C); m.SetTriangles(p.I, 0);
            m.RecalculateBounds(); m.UploadMeshData(true);
            var go = Child(m.name, root);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = HouseMat((Surf)s);
            // The detailed walls have real holes: without the glass in the shadow the sun shines through the house, in at one
            // window and out at another. The plain houses' windows are pictures on a whole wall, so theirs would add nothing.
            bool glass = s == (int)Surf.Window || s == (int)Surf.Shop;
            if (s == (int)Surf.Glow || glass && root.name == "houses far") mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ---- LOOK: the Visual lane may change the gloss and bump numbers. Rules: docs/agents/figures.md
        static readonly float[] Gloss = { 0.16f, 0.08f, 0.10f, 0.22f, 0.42f, 0.12f, 0.80f, 0.74f, 0.05f, 0.06f, 0.10f, 0.15f, 0.3f }, Bumpy = { 1f, 0.7f, 1f, 1f, 0.8f, 1f, 0f, 0f, 1f, 1f, 0f, 0f, 0f }, Grainy = { 0.7f, 1f, 1f, 0.7f, 0.25f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f };
        // ---- END LOOK
        static readonly Material[] houseMats = new Material[HouseMesh.Surfaces];

        static bool CutOut(Surf s) { return s == Surf.Leaf || s == Surf.Street; }

        /// <summary>One material per surface: DriveSim/TownHouse multiplies the picture by the colour in the vertices, so
        /// a red and a yellow house share a mesh and a draw call.</summary>
        static Material HouseMat(Surf s)
        {
            var m = houseMats[(int)s]; if (m != null) return m;
            if (s == Surf.Glow)
            {
                m = LookMat.Lamp(new Color(1f, 0.86f, 0.62f), 2.6f, 0.8f, true); if (m != null) return houseMats[(int)s] = m;
            }
            Shader sh = Resources.Load<Shader>(CutOut(s) ? "DriveSim/Houses/TownLeaf" : "DriveSim/Houses/TownHouse"); bool own = sh != null && sh.isSupported;
            if (!own) { Debug.LogWarning("TownDressing: the TownHouse shader is missing or unsupported here; houses are drawn without their colours."); sh = Shader.Find("Standard"); }
            m = new Material(sh) { name = "House " + s, hideFlags = HideFlags.DontSave, mainTexture = HouseTexture(s, "") };
            VisualLook.Matte(m, Gloss[(int)s]);
            if (own && !CutOut(s)) { m.SetTexture("_BumpMap", HouseTexture(s, "_n")); m.SetFloat("_BumpScale", Bumpy[(int)s]); m.SetFloat("_Grain", Grainy[(int)s]); m.SetFloat("_Lit", s == Surf.Window || s == Surf.Shop ? 1f : 0f); m.SetFloat("_Panes", s == Surf.Window ? 1f : 0f); var rough = HouseTexture(s, "_r"); if (rough != null) m.SetTexture("_RoughMap", rough); }
            return houseMats[(int)s] = m;
        }

        static Texture2D HouseTexture(Surf s, string suffix)
        {
            string file = s.ToString().ToLowerInvariant() + suffix;
            var t = Resources.Load<Texture2D>("DriveSim/Houses/" + file);   // drawn here; the rest are Poly Haven's
            return t != null ? t : Resources.Load<Texture2D>("DriveSim/CC0/Houses/" + file);
        }
    }
}
