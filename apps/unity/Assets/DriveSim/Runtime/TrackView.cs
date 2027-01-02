// Draws the track you are driving on, from the same JSON the simulation runs on. Nothing here feeds the
// sim: if the drawing and the rules ever disagree, the drawing is wrong.
//
// Lane width is the one number on screen that is not in the track data for the older tracks - their schema has
// centrelines, not widths - so it is a drawing choice there. A track with carriageways (two-way streets) gives
// its own widths, and those are drawn instead of the lanes. Everything else comes from the file.
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    [ExecuteAlways]
    public sealed class TrackView : MonoBehaviour
    {
        [Tooltip("File name under Assets/StreamingAssets/tracks. Keep this the same as TrackRunner's.")]
        public string TrackFile = "track.roundabout.yield.001.json";

        [Tooltip("Metres. Not from the track data - the schema stores centrelines only.")]
        public float LaneWidth = 7f;

        [Tooltip("Samples per lane. A ring needs enough to stop looking like a polygon.")]
        public int Segments = 96;

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        // The road surface, roundabout islands and edge lines. Not the geometry: where a road, a line or a zebra is,
        // how wide, and whether a centre line is dashed or solid, come from the track and carry the rules.
        public Color RoadColour = new Color(0.235f, 0.265f, 0.30f);
        public Color IslandColour = new Color(0.39f, 0.49f, 0.31f);
        public Color EdgeColour = new Color(0.96f, 0.96f, 0.94f);
        static readonly Color Marking = new Color(0.97f, 0.97f, 0.95f);   // painted lines, zebras, stop lines: stay white

        Material RoadMaterial()
        {
            if (roadMat == null)
            {
                roadMat = Lit("TrackView road", Color.Lerp(RoadColour, new Color(RoadColour.grayscale, RoadColour.grayscale, RoadColour.grayscale), 0.55f));   // the filmic tone curve deepens colours: less blue in, the same out
                roadMat.mainTexture = VisualLook.Asphalt; VisualLook.Scale(roadMat, 6f);
                VisualLook.Matte(roadMat, 0.14f);
                LookMat.Detail(roadMat, 1f, 0f, 512f, 1f, true, true);
            }
            return roadMat;
        }

        Material IslandMaterial()
        {
            if (islandMat == null)
            {
                islandMat = Lit("TrackView island", IslandColour);
                islandMat.mainTexture = VisualLook.Island;
                VisualLook.Matte(islandMat);
                LookMat.Detail(islandMat, 0.7f, 0.6f, 700f, 0f, true, false);
            }
            return islandMat;
        }
        // ---- END LOOK

        [Tooltip("Outline the track's zones, to check a track by eye. Off for learners: on the road the outlines look like paint that Swedish roads do not have.")]
        public bool ShowZones = false;
        [Tooltip("Zones a rule points at.")] public Color ZoneColour = new Color(1f, 0.78f, 0.2f);
        [Tooltip("Zones nothing is scored on.")] public Color IdleZoneColour = new Color(0.45f, 0.47f, 0.5f);

        Material roadMat, islandMat, lineMat;
        readonly Dictionary<Color, Material> flat = new Dictionary<Color, Material>();

        // Swedish sign colours. B1 has a YELLOW field, not white - that is what sets it apart from most countries.
        static readonly Color SignRed = new Color(0.80f, 0.07f, 0.09f);
        static readonly Color SignYellow = new Color(0.98f, 0.80f, 0.10f);
        static readonly Color SignWhite = new Color(0.97f, 0.97f, 0.97f);
        static readonly Color SignBlack = new Color(0.08f, 0.08f, 0.08f);
        static readonly Color PoleGrey = new Color(0.55f, 0.60f, 0.65f);

        // In Play the runner draws it, a little each frame (TrackRunner.LoadSteps).
        void OnEnable() { if (!Application.isPlaying || FindAnyObjectByType<TrackRunner>() == null) Rebuild(); }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            Clear();
            Track track;
            try { track = TrackFiles.Get(TrackFile); }
            catch (TrackFormatException ex) { Debug.LogError("TrackView: " + ex.Message, this); return; }
            catch (IOException ex) { Debug.LogError("TrackView: could not read " + TrackFile + ": " + ex.Message, this); return; }
            for (var steps = Build(track); steps.MoveNext();) { }
        }

        /// <summary>The track id the road was drawn for; null while there is none.</summary>
        public string BuiltFor { get; private set; }

        /// <summary>The same work in small steps, for the loading screen. Gives how far it has come, 0 to 1.</summary>
        public IEnumerator<float> Build(Track track)
        {
            Clear();
            int all = System.Math.Max(1, track.Carriageways.Count + track.Signs.Count + track.Crossings.Count), done = 0;

            // A zone matters to the learner when a rule points at it. Which ones those are is in the track,
            // so colour them from that rather than from a list of names I would have to keep in step.
            var ruled = new HashSet<string>();
            foreach (RuleSpec r in track.Rules) if (!string.IsNullOrEmpty(r.Zone)) ruled.Add(r.Zone);

            // Two-way streets draw their road surface; their lanes are only where the cars drive, 1.75 m either side
            // of the middle, and drawing those as roads would put a road on each half of the street.
            if (track.Carriageways.Count > 0) foreach (Carriageway cw in track.Carriageways) { DrawCarriageway(cw, track.Carriageways, track.Crossings); yield return (float)++done / all; }
            else foreach (KeyValuePair<string, Lane> kv in track.Lanes) DrawLane(kv.Key, kv.Value);
            foreach (Bump b in track.Bumps) DrawBump(b);
            foreach (Sign sg in track.Signs) { DrawSign(sg, track); yield return (float)++done / all; }
            foreach (Crossing x in track.Crossings) { DrawCrossing(x); CrossingSigns(x); yield return (float)++done / all; }
            // Traffic signals: the stop line is road paint, drawn here; the lights change, so TrackRunner draws those.
            foreach (TrafficSignal sg in track.Signals)
                Bar(transform, new Vector3((float)sg.LineA.X, 0.03f, (float)sg.LineA.Y), new Vector3((float)sg.LineB.X, 0.03f, (float)sg.LineB.Y), 0.4f);
            if (ShowZones) foreach (KeyValuePair<string, Zone> kv in track.Zones)
                DrawZone(kv.Key, kv.Value, ruled.Contains(kv.Key) ? ZoneColour : IdleZoneColour);

            // Drawn again every time the scene opens, so not saved with it: saving the big town's scene from the editor
            // wrote 47 MB of road (2026-12-22).
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t != transform) t.gameObject.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
            BuiltFor = track.Id;
        }

        void Clear()
        {
            BuiltFor = null;
            // OnEnable runs on every recompile, so without this the track stacks up copy on copy.
            var doomed = new List<GameObject>();
            foreach (Transform c in transform) doomed.Add(c.gameObject);
            foreach (GameObject g in doomed)
            {
                if (Application.isPlaying) Destroy(g); else DestroyImmediate(g);
            }
        }

        void DrawLane(string id, Lane lane)
        {
            int segs = Mathf.Max(2, Segments);
            float hw = LaneWidth * 0.5f;

            var go = new GameObject("lane:" + id);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = StripMesh(lane, hw, segs);
            mr.sharedMaterial = RoadMaterial();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Edge lines. Without them a ribbon of asphalt gives you nothing to place the car against.
            EdgeLine(go.transform, "edge:left", Sample(lane, hw, segs), lane.IsRing);
            EdgeLine(go.transform, "edge:right", Sample(lane, -hw, segs), lane.IsRing);

            // A roundabout reads as a roundabout once the middle is filled in; the island is the ring's
            // inner edge, so it comes straight out of the radius and the width drawn above.
            if (lane.IsRing && lane.Radius > hw)
            {
                var island = new GameObject("island:" + id);
                island.transform.SetParent(go.transform, false);
                var imf = island.AddComponent<MeshFilter>();
                var imr = island.AddComponent<MeshRenderer>();
                imf.sharedMesh = DiscMesh((float)(lane.Radius - hw), 64,
                    new Vector3((float)lane.Center.X, 0f, (float)lane.Center.Y));
                imr.sharedMaterial = IslandMaterial();
                imr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        /// <summary>A two-way street: asphalt the width the track gives and the centre line: dashed (mittlinje, M1: 3 m
        /// lines with 3 m gaps in a built-up area and 9 m gaps outside, TSFS 2010:171) or solid. The country road has
        /// edge lines; a town street has a kerb there instead. Paint stops where another street crosses: no edge line
        /// across a junction mouth, no centre line through the junction.</summary>
        /// <summary>The box round a road's surface, with a margin in metres.</summary>
        static void Box(Carriageway c, double margin, out Vec2 lo, out Vec2 hi)
        {
            double r = c.Width / 2 + margin; Lane l = c.Line;
            if (l.IsRing) { r += l.Radius; lo = l.Center - new Vec2(r, r); hi = l.Center + new Vec2(r, r); return; }
            lo = hi = l.Points[0];
            foreach (var p in l.Points) { lo = new Vec2(System.Math.Min(lo.X, p.X), System.Math.Min(lo.Y, p.Y)); hi = new Vec2(System.Math.Max(hi.X, p.X), System.Math.Max(hi.Y, p.Y)); }
            lo = lo - new Vec2(r, r); hi = hi + new Vec2(r, r);
        }

        void DrawCarriageway(Carriageway cw, List<Carriageway> all, List<Crossing> zebras)
        {
            Lane line = cw.Line;
            float hw = (float)cw.Width * 0.5f;
            var go = new GameObject("carriageway:" + cw.Id);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = StripMesh(line, hw, Mathf.Max(2, (int)(line.Length / 2.0)));
            mr.sharedMaterial = RoadMaterial();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var verts = new List<Vector3>(); var tris = new List<int>();
            const double step = 0.5;
            // Only the roads whose surface can meet this one's: the big town has 66, and this is asked every half metre.
            var beside = new List<Carriageway>(); Vec2 lo, hi; Box(cw, 2, out lo, out hi);
            foreach (var o in all) { Vec2 a, b; Box(o, 2, out a, out b); if (o != cw && a.X <= hi.X && b.X >= lo.X && a.Y <= hi.Y && b.Y >= lo.Y) beside.Add(o); }
            var boxes = new Vec2[beside.Count * 2]; for (int i = 0; i < beside.Count; i++) Box(beside[i], 1, out boxes[i * 2], out boxes[i * 2 + 1]);
            System.Func<Vec2, bool> crossed = p =>
            {
                for (int i = 0; i < beside.Count; i++)
                {
                    Vec2 a = boxes[i * 2], b = boxes[i * 2 + 1]; double l; Vec2 t;
                    if (p.X >= a.X && p.X <= b.X && p.Y >= a.Y && p.Y <= b.Y && beside[i].Offset(p, out l, out t)) return true;
                }
                return false;
            };
            // Edge lines, one strip per unbroken run on each side. Only where there is no pavement: in town the kerb is the edge.
            if (cw.Rural) for (int side = -1; side <= 1; side += 2)
            {
                double runStart = -1;
                for (double s = 0; s <= line.Length + 1e-6; s += step)
                {
                    bool paint = !crossed(Edge(line, s, side * (hw + 0.2))) && s < line.Length - 1e-6;
                    if (paint && runStart < 0) runStart = s;
                    if (!paint && runStart >= 0) { Paint(verts, tris, line, runStart, s, side * (hw - 0.15), 0.14f); runStart = -1; }
                }
                if (runStart >= 0) Paint(verts, tris, line, runStart, line.Length, side * (hw - 0.15), 0.14f);
            }
            // The centre line, kept a metre clear of any street crossing it, and off the zebra crossings.
            System.Func<Vec2, bool> onZebra = p =>
            {
                foreach (var z in zebras)
                {
                    Vec2 ab = z.B - z.A, ap = p - z.A; double len = ab.Length; if (len < 0.1) continue;
                    double across = (ap.X * ab.X + ap.Y * ab.Y) / len, off = System.Math.Abs(ap.X * ab.Y - ap.Y * ab.X) / len;
                    if (across > -0.5 && across < len + 0.5 && off < z.Width * 0.5 + 0.3) return true;
                }
                return false;
            };
            if (cw.Centre != CentreLine.None)
            {
                double on = cw.Centre == CentreLine.Dashed ? 3 : line.Length, period = cw.Centre == CentreLine.Dashed ? (cw.Rural ? 12 : 6) : line.Length;
                for (double s0 = 1; s0 < line.Length - 1; s0 += period)
                {
                    double s1 = System.Math.Min(s0 + on, line.Length - 1);
                    double a = -1;
                    for (double s = s0; s <= s1 + 1e-6; s += step)
                    {
                        bool clear = !onZebra(line.PointAt(s)) && !crossed(line.PointAt(s - 1)) && !crossed(line.PointAt(System.Math.Min(line.Length, s + 1))) && !crossed(Edge(line, s, hw + 0.2)) && !crossed(Edge(line, s, -hw - 0.2));
                        if (clear && a < 0) a = s;
                        if ((!clear || s + step > s1 + 1e-6) && a >= 0) { double b = clear ? s1 : s - step; if (b - a > 0.4) Paint(verts, tris, line, a, b, 0, 0.12f); a = -1; }
                    }
                }
            }
            if (verts.Count == 0) return;
            var paintGo = new GameObject("markings");
            paintGo.transform.SetParent(go.transform, false);
            var m = new Mesh { name = "markings" };
            if (verts.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(verts); m.SetTriangles(tris, 0); m.RecalculateNormals(); m.RecalculateBounds();
            paintGo.AddComponent<MeshFilter>().sharedMesh = m;
            var pr = paintGo.AddComponent<MeshRenderer>();
            pr.sharedMaterial = Flat(Marking);
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>A speed bump: a low hump of asphalt across the street with white wedges painted on it, as
        /// Swedish farthinder are marked.</summary>
        void DrawBump(Bump b)
        {
            var go = new GameObject("bump:" + b.Id);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3((float)b.At.X, 0f, (float)b.At.Y);
            go.transform.localRotation = Quaternion.Euler(0f, 90f - (float)b.HeadingDeg, 0f);
            var hump = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            DestroyCollider(hump);   // edit mode too: TrackView is [ExecuteAlways], and Destroy throws outside Play
            hump.transform.SetParent(go.transform, false);
            // A flattened cylinder lying across the road reads as a rounded hump 1.8 m long and 8 cm high.
            hump.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            hump.transform.localScale = new Vector3(0.16f, (float)b.Width / 2f, 1.8f);
            hump.GetComponent<Renderer>().sharedMaterial = RoadMaterial();
            for (int k = -2; k <= 2; k++)
            {
                var w = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyCollider(w);
                w.transform.SetParent(go.transform, false);
                w.transform.localPosition = new Vector3(k * (float)b.Width / 5.5f, 0.085f, 0f);
                w.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
                w.transform.localScale = new Vector3(0.35f, 0.01f, 0.35f);
                var paint = w.GetComponent<Renderer>(); paint.sharedMaterial = Flat(Marking); paint.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        /// <summary>The point offset metres to the left (positive) of the line at arc length s.</summary>
        static Vec2 Edge(Lane line, double s, double offset)
        {
            s = System.Math.Max(0, System.Math.Min(line.Length, s));
            Vec2 a = line.PointAt(System.Math.Max(0, s - 0.05)), b = line.PointAt(System.Math.Min(line.Length, s + 0.05)), d = b - a;
            double l = d.Length; if (l < 1e-9) return line.PointAt(s);
            return line.PointAt(s) + new Vec2(-d.Y / l, d.X / l) * offset;
        }

        /// <summary>A painted strip along the line from s0 to s1, offset sideways, as quads in one shared mesh.</summary>
        static void Paint(List<Vector3> verts, List<int> tris, Lane line, double s0, double s1, double offset, float width)
        {
            int n = System.Math.Max(1, (int)System.Math.Ceiling((s1 - s0) / 4.0));
            for (int i = 0; i < n; i++)
            {
                double a = s0 + (s1 - s0) * i / n, b = s0 + (s1 - s0) * (i + 1) / n;
                Vec2 pa = Edge(line, a, offset - width / 2), qa = Edge(line, a, offset + width / 2);
                Vec2 pb = Edge(line, b, offset - width / 2), qb = Edge(line, b, offset + width / 2);
                int k = verts.Count;
                verts.Add(new Vector3((float)pa.X, 0.025f, (float)pa.Y)); verts.Add(new Vector3((float)qa.X, 0.025f, (float)qa.Y));
                verts.Add(new Vector3((float)pb.X, 0.025f, (float)pb.Y)); verts.Add(new Vector3((float)qb.X, 0.025f, (float)qb.Y));
                // Both windings, as for the road strips.
                tris.Add(k); tris.Add(k + 2); tris.Add(k + 1); tris.Add(k + 1); tris.Add(k + 2); tris.Add(k + 3);
                tris.Add(k); tris.Add(k + 1); tris.Add(k + 2); tris.Add(k + 1); tris.Add(k + 3); tris.Add(k + 2);
            }
        }

        void EdgeLine(Transform parent, string name, Vector3[] pts, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = loop;
            lr.widthMultiplier = 0.14f;
            lr.sharedMaterial = LineMaterial();
            lr.startColor = lr.endColor = EdgeColour;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.positionCount = pts.Length;
            for (int i = 0; i < pts.Length; i++) lr.SetPosition(i, pts[i] + Vector3.up * 0.01f);
        }

        /// <summary>Lane centreline pushed sideways by offset metres (positive = left of travel).</summary>
        Vector3[] Sample(Lane lane, float offset, int segments)
        {
            double len = lane.Length;
            bool closed = lane.IsRing;
            int n = closed ? segments : segments + 1;
            double stepLen = len / segments;
            var outp = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                double s = stepLen * i;
                Vec2 p = lane.PointAt(Wrap(s, len, closed));
                Vec2 q = lane.PointAt(Wrap(s + System.Math.Min(0.05, stepLen * 0.5), len, closed));
                Vector3 d = new Vector3((float)(q.X - p.X), 0f, (float)(q.Y - p.Y));
                if (d.sqrMagnitude < 1e-9f) d = Vector3.forward;
                d.Normalize();
                Vector3 side = new Vector3(-d.z, 0f, d.x) * offset;
                outp[i] = new Vector3((float)p.X, 0f, (float)p.Y) + side;
            }
            return outp;
        }

        static Mesh DiscMesh(float radius, int segments, Vector3 centre)
        {
            var verts = new Vector3[segments + 1];
            var norms = new Vector3[segments + 1];
            verts[0] = centre; norms[0] = Vector3.up;
            for (int i = 0; i < segments; i++)
            {
                float a = (float)(i * 2.0 * System.Math.PI / segments);
                verts[i + 1] = centre + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                norms[i + 1] = Vector3.up;
            }
            var tris = new List<int>(segments * 6);
            for (int i = 0; i < segments; i++)
            {
                int b = i + 1, c = (i + 1) % segments + 1;
                tris.Add(0); tris.Add(b); tris.Add(c);   // both windings, same reason as the lane strips
                tris.Add(0); tris.Add(c); tris.Add(b);
            }
            var m = new Mesh { name = "island" };
            m.vertices = verts; m.normals = norms; m.triangles = tris.ToArray();
            m.uv = VisualLook.PlanarUV(verts, 6f);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>A flat ribbon of road, sampled by arc length so rings and polylines take one path.</summary>
        Mesh StripMesh(Lane lane, float halfWidth, int segments)
        {
            double len = lane.Length;
            bool closed = lane.IsRing;
            int samples = closed ? segments : segments + 1;
            double step = len / segments;

            var verts = new Vector3[samples * 2];
            var norms = new Vector3[samples * 2];

            for (int i = 0; i < samples; i++)
            {
                double s = step * i;
                Vec2 p = lane.PointAt(Wrap(s, len, closed));
                // Tangent by finite difference. A tiny step keeps corners honest on a polyline.
                Vec2 q = lane.PointAt(Wrap(s + System.Math.Min(0.05, step * 0.5), len, closed));
                Vector3 d = new Vector3((float)(q.X - p.X), 0f, (float)(q.Y - p.Y));
                if (d.sqrMagnitude < 1e-9f) d = Vector3.forward;
                d.Normalize();
                Vector3 side = new Vector3(-d.z, 0f, d.x) * halfWidth;
                Vector3 mid = new Vector3((float)p.X, 0f, (float)p.Y);
                verts[i * 2] = mid - side;
                verts[i * 2 + 1] = mid + side;
                norms[i * 2] = Vector3.up;
                norms[i * 2 + 1] = Vector3.up;
            }

            int quads = closed ? segments : segments;
            var tris = new List<int>(quads * 12);
            for (int i = 0; i < quads; i++)
            {
                int a = i * 2, b = i * 2 + 1;
                int c = ((i + 1) % samples) * 2, e = ((i + 1) % samples) * 2 + 1;
                // Both windings on purpose. Getting the facing wrong leaves an invisible road, and I cannot
                // run this to check which way round it comes out; the normals are pinned up either way.
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(e);
                tris.Add(a); tris.Add(b); tris.Add(c);
                tris.Add(b); tris.Add(e); tris.Add(c);
            }

            var m = new Mesh { name = "lane" };
            if (verts.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.vertices = verts;
            m.normals = norms;
            m.triangles = tris.ToArray();
            m.uv = VisualLook.PlanarUV(verts, 4f);
            m.RecalculateBounds();
            return m;
        }

        static double Wrap(double s, double len, bool closed)
        {
            if (closed) { s %= len; if (s < 0) s += len; return s; }
            return s < 0 ? 0 : (s > len ? len : s);
        }

        void DrawZone(string id, Zone zone, Color colour)
        {
            var go = new GameObject("zone:" + id);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.widthMultiplier = 0.35f;
            lr.sharedMaterial = LineMaterial();
            lr.startColor = lr.endColor = colour;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            if (zone.IsCircle)
            {
                const int n = 48;
                lr.positionCount = n;
                for (int i = 0; i < n; i++)
                {
                    float a = (float)(i * 2.0 * System.Math.PI / n);
                    lr.SetPosition(i, new Vector3(
                        (float)(zone.Center.X + System.Math.Cos(a) * zone.Radius), 0.02f,
                        (float)(zone.Center.Y + System.Math.Sin(a) * zone.Radius)));
                }
            }
            else
            {
                lr.positionCount = 4;
                lr.SetPosition(0, new Vector3((float)zone.Min.X, 0.02f, (float)zone.Min.Y));
                lr.SetPosition(1, new Vector3((float)zone.Max.X, 0.02f, (float)zone.Min.Y));
                lr.SetPosition(2, new Vector3((float)zone.Max.X, 0.02f, (float)zone.Max.Y));
                lr.SetPosition(3, new Vector3((float)zone.Min.X, 0.02f, (float)zone.Max.Y));
            }
        }

        // ---- signs and road markings

        void DrawSign(Sign sg, Track track)
        {
            var root = new GameObject("sign:" + sg.Id + " (" + sg.Type + ")");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = new Vector3((float)sg.Pos.X, 0f, (float)sg.Pos.Y);
            float a = (float)(sg.FacingDeg * System.Math.PI / 180.0);
            var facing = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));   // sim (x, y) is Unity (x, z)

            bool round = sg.Type == "b1" && AtRoundabout(sg, track);
            float plateH = round ? 2.7f : 2.0f;   // two signs on one pole at a roundabout
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "pole";
            DestroyCollider(pole);
            pole.transform.SetParent(root.transform, false);
            pole.transform.localScale = new Vector3(0.08f, plateH * 0.5f, 0.08f);
            pole.transform.localPosition = new Vector3(0f, plateH * 0.5f, 0f);
            var steel = pole.GetComponent<MeshRenderer>(); steel.sharedMaterial = Flat(PoleGrey); steel.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var plate = new GameObject("plate");
            plate.transform.SetParent(root.transform, false);
            plate.transform.localPosition = new Vector3(0f, plateH, 0f) + facing * 0.06f;
            // Local +z points away from the driver the sign is for, so "towards the driver" is local -z.
            plate.transform.rotation = Quaternion.LookRotation(-facing, Vector3.up);

            if (sg.Type == "b1")
            {
                // Väjningsplikt: point-down triangle, red border, yellow field. 900 mm side, a normal urban size.
                Face(plate.transform, "border", Triangle(0.9f), SignRed, 0f);
                Face(plate.transform, "field", Triangle(0.9f * 0.70f), SignYellow, -0.01f);
                if (round)
                {
                    // D3 Cirkulationsplats, under the give-way sign at every entry: blue, three white arrows going round.
                    var d3 = new GameObject("d3");
                    d3.transform.SetParent(plate.transform, false);
                    d3.transform.localPosition = new Vector3(0f, -0.92f, 0f);
                    Face(d3.transform, "rim", Circle(0.32f), SignWhite, 0f);
                    Face(d3.transform, "field", Circle(0.30f), SignBlue, -0.01f);
                    Strokes(d3.transform, new[] { RoundaboutArrows(12) }, 0.5f, 0.5f, 0f, 0.045f, SignWhite);
                }
            }
            else if (sg.Type == "c31")
            {
                // Hastighetsbegränsning: red ring, yellow field, black numerals. 800 mm across, an urban size.
                Face(plate.transform, "ring", Circle(0.40f), SignRed, 0f);
                Face(plate.transform, "field", Circle(0.31f), SignYellow, -0.01f);
                string digits = ((int)System.Math.Round(sg.Kmh)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                var glyphs = new float[digits.Length][][];
                for (int i = 0; i < digits.Length; i++) glyphs[i] = Digits[digits[i] - '0'];
                Strokes(plate.transform, glyphs, 0.13f, 0.26f, 0.06f, 0.035f, SignBlack);
            }
            else if (sg.Type == "a30")
            {
                // Varning för cirkulationsplats: point-up triangle, red border, yellow field, three black arrows
                // going round counter-clockwise. 1200 mm side, the size used out on a country road.
                var tri = new GameObject("a30");
                tri.transform.SetParent(plate.transform, false);
                tri.transform.localRotation = Quaternion.Euler(0f, 0f, 180f);   // Triangle() points down; this one points up
                Face(tri.transform, "border", Triangle(1.2f), SignRed, 0f);
                Face(tri.transform, "field", Triangle(1.2f * 0.70f), SignYellow, -0.01f);
                var sym = new GameObject("symbol");
                sym.transform.SetParent(plate.transform, false);
                sym.transform.localPosition = new Vector3(0f, -0.04f, 0f);
                Strokes(sym.transform, new[] { RoundaboutArrows(12) }, 0.36f, 0.36f, 0f, 0.035f, SignBlack);
                if (!double.IsNaN(sg.DistanceM))
                {
                    // T2 Avstånd: a white plate under the sign with the real distance, "400 m".
                    var t2 = new GameObject("T2 " + sg.DistanceM + " m");
                    t2.transform.SetParent(plate.transform, false);
                    t2.transform.localPosition = new Vector3(0f, -0.62f, 0f);
                    Face(t2.transform, "rim", Rectangle(0.86f, 0.30f), SignBlack, 0f);
                    Face(t2.transform, "field", Rectangle(0.82f, 0.26f), SignWhite, -0.01f);
                    string digits = ((int)System.Math.Round(sg.DistanceM)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var glyphs = new float[digits.Length + 2][][];
                    for (int i = 0; i < digits.Length; i++) glyphs[i] = Digits[digits[i] - '0'];
                    glyphs[digits.Length] = new float[0][];       // a space
                    glyphs[digits.Length + 1] = MetreM;
                    Strokes(t2.transform, glyphs, 0.09f, 0.16f, 0.04f, 0.026f, SignBlack);
                }
            }
            else
            {
                // Stopplikt: red octagon with a white rim and STOP.
                Face(plate.transform, "rim", Octagon(0.45f), SignWhite, 0f);
                Face(plate.transform, "field", Octagon(0.41f), SignRed, -0.01f);
                Strokes(plate.transform, Letters, 0.11f, 0.17f, 0.045f, 0.028f, SignWhite);
            }

            if (sg.HasLine)
            {
                var la = new Vector3((float)sg.LineA.X, 0.025f, (float)sg.LineA.Y);
                var lb = new Vector3((float)sg.LineB.X, 0.025f, (float)sg.LineB.Y);
                if (sg.Type == "b2") Bar(root.transform, la, lb, 0.4f);              // heldragen stopplinje
                else SharkTeeth(root.transform, la, lb, facing);                    // väjningslinje
            }
        }

        static readonly Color SignBlue = new Color(0.0f, 0.32f, 0.65f);

        static bool AtRoundabout(Sign sg, Track track)
        {
            foreach (var l in track.Lanes.Values) if (l.IsRing && Vec2.Distance(l.Center, sg.Pos) < l.Radius + 12) return true;
            return false;
        }

        /// <summary>B3 Övergångsställe at a zebra, on the right for each direction: a crossing is marked with the sign as
        /// well as the paint. Blue square, white triangle, a black figure walking over bars.</summary>
        void CrossingSigns(Crossing x)
        {
            Vector3 a = new Vector3((float)x.A.X, 0f, (float)x.A.Y), b = new Vector3((float)x.B.X, 0f, (float)x.B.Y);
            Vector3 across = (b - a).normalized;
            CrossingSign(a - across * 0.7f, new Vector3(across.z, 0f, -across.x), (float)x.Width);
            CrossingSign(b + across * 0.7f, new Vector3(-across.z, 0f, across.x), (float)x.Width);
        }

        /// <summary>At a kerb point of the crossing. travel is the way traffic on this side of the street goes; the sign
        /// stands just before the zebra and faces it.</summary>
        void CrossingSign(Vector3 kerb, Vector3 travel, float width)
        {
            var root = new GameObject("sign:b3");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = kerb - travel * (width * 0.5f + 0.4f);
            const float plateH = 2.3f;
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "pole"; DestroyCollider(pole);
            pole.transform.SetParent(root.transform, false);
            pole.transform.localScale = new Vector3(0.08f, plateH * 0.5f, 0.08f);
            pole.transform.localPosition = new Vector3(0f, plateH * 0.5f, 0f);
            var steel = pole.GetComponent<MeshRenderer>(); steel.sharedMaterial = Flat(PoleGrey); steel.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var plate = new GameObject("plate");
            plate.transform.SetParent(root.transform, false);
            plate.transform.localPosition = new Vector3(0f, plateH, 0f) - travel * 0.06f;
            plate.transform.rotation = Quaternion.LookRotation(travel, Vector3.up);
            Face(plate.transform, "rim", Rectangle(0.60f, 0.60f), SignWhite, 0f);
            Face(plate.transform, "field", Rectangle(0.57f, 0.57f), SignBlue, -0.01f);
            var tri = new GameObject("triangle");
            tri.transform.SetParent(plate.transform, false);
            tri.transform.localPosition = new Vector3(0f, -0.06f, 0f);
            tri.transform.localRotation = Quaternion.Euler(0f, 0f, 180f);   // Triangle() points down; this one points up
            Face(tri.transform, "white", Triangle(0.50f), SignWhite, -0.02f);
            var man = new GameObject("figure");
            man.transform.SetParent(plate.transform, false);
            man.transform.localPosition = new Vector3(0f, -0.06f, -0.02f);
            Strokes(man.transform, new[] { Walker }, 0.22f, 0.30f, 0f, 0.026f, SignBlack);
        }

        // A walking figure in a unit box: head, body, arms, legs, and the bars underfoot.
        static readonly float[][] Walker =
        {
            new float[] { .47f, .97f, .53f, .97f }, new float[] { .5f, .86f, .46f, .5f },
            new float[] { .28f, .56f, .5f, .78f, .72f, .6f }, new float[] { .22f, .12f, .46f, .5f, .62f, .3f, .74f, .12f },
            new float[] { .0f, .02f, .16f, .02f }, new float[] { .28f, .02f, .44f, .02f }, new float[] { .56f, .02f, .72f, .02f }, new float[] { .84f, .02f, 1f, .02f },
        };

        static void DestroyCollider(GameObject g)
        {
            var c = g.GetComponent<Collider>();
            if (c == null) return;
            if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
        }

        static Vector3[] Triangle(float side)
        {
            float h = side * 0.8660254f;   // centroid on the origin, point down
            return new[] { new Vector3(-side / 2, h / 3, 0), new Vector3(side / 2, h / 3, 0), new Vector3(0, -2 * h / 3, 0) };
        }

        static Vector3[] Octagon(float r)
        {
            var v = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float t = (22.5f + 45f * i) * Mathf.Deg2Rad;   // flat top and bottom, like the real sign
                v[i] = new Vector3(Mathf.Cos(t) * r, Mathf.Sin(t) * r, 0);
            }
            return v;
        }

        static Vector3[] Circle(float r)
        {
            var v = new Vector3[40];
            for (int i = 0; i < v.Length; i++)
            {
                float t = i * 2f * Mathf.PI / v.Length;
                v[i] = new Vector3(Mathf.Cos(t) * r, Mathf.Sin(t) * r, 0);
            }
            return v;
        }

        /// <summary>A flat convex shape in the plate's plane, visible from both sides.</summary>
        void Face(Transform parent, string name, Vector3[] ring, Color c, float z)
        {
            if (z == 0f) Face(parent, name + " back", ring, PoleGrey, 0.008f);   // the back of a plate is bare metal
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0, 0, z);
            var verts = new Vector3[ring.Length + 1];
            verts[0] = Vector3.zero;
            for (int i = 0; i < ring.Length; i++) verts[i + 1] = ring[i];
            var tris = new List<int>();
            for (int i = 0; i < ring.Length; i++)
            {
                int b = i + 1, e = (i + 1) % ring.Length + 1;
                tris.Add(0); tris.Add(b); tris.Add(e);
                tris.Add(0); tris.Add(e); tris.Add(b);
            }
            var m = new Mesh { name = name, vertices = verts, triangles = tris.ToArray() };
            m.RecalculateNormals(); m.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Flat(c);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // STOP drawn as strokes. The project has no text module, and a dependency I cannot test from here is a worse
        // risk than four hand-drawn letters. Each letter is strokes in a unit box.
        static readonly float[][][] Letters =
        {
            new[] { new float[] { 1, 1, 0, 1, 0, .5f, 1, .5f, 1, 0, 0, 0 } },                    // S
            new[] { new float[] { 0, 1, 1, 1 }, new float[] { .5f, 1, .5f, 0 } },                    // T
            new[] { new float[] { 0, 0, 1, 0, 1, 1, 0, 1, 0, 0 } },                                  // O
            new[] { new float[] { 0, 0, 0, 1, 1, 1, 1, .5f, 0, .5f } },                             // P
        };

        // Numerals for speed-limit signs, same stroke style as the letters.
        internal static readonly float[][][] Digits =
        {
            new[] { new float[] { 0, 0, 1, 0, 1, 1, 0, 1, 0, 0 } },                                  // 0
            new[] { new float[] { .25f, .8f, .55f, 1, .55f, 0 } },                                   // 1
            new[] { new float[] { 0, 1, 1, 1, 1, .5f, 0, .5f, 0, 0, 1, 0 } },                       // 2
            new[] { new float[] { 0, 1, 1, 1, 1, 0, 0, 0 }, new float[] { .2f, .5f, 1, .5f } },       // 3
            new[] { new float[] { 0, 1, 0, .45f, 1, .45f }, new float[] { .75f, .8f, .75f, 0 } },    // 4
            new[] { new float[] { 1, 1, 0, 1, 0, .55f, 1, .55f, 1, 0, 0, 0 } },                     // 5
            new[] { new float[] { 1, 1, 0, 1, 0, 0, 1, 0, 1, .5f, 0, .5f } },                        // 6
            new[] { new float[] { 0, 1, 1, 1, .35f, 0 } },                                            // 7
            new[] { new float[] { 0, 0, 1, 0, 1, 1, 0, 1, 0, 0 }, new float[] { 0, .5f, 1, .5f } },  // 8
            new[] { new float[] { 1, .5f, 0, .5f, 0, 1, 1, 1, 1, 0, 0, 0 } },                        // 9
        };

        // "m" for the T2 distance plate, lower case: x-height 0.6 of the box.
        static readonly float[][] MetreM =
        {
            new float[] { 0, 0, 0, .6f, .5f, .6f, .5f, 0 }, new float[] { .5f, .6f, 1, .6f, 1, 0 },
        };

        /// <summary>The A30 symbol in a unit box: three arcs round the centre, counter-clockwise, each with an arrowhead.</summary>
        static float[][] RoundaboutArrows(int segs)
        {
            var strokes = new System.Collections.Generic.List<float[]>();
            const float r = 0.38f, cx = 0.5f, cy = 0.5f;
            for (int k = 0; k < 3; k++)
            {
                float a0 = (k * 120f + 15f) * Mathf.Deg2Rad, a1 = (k * 120f + 95f) * Mathf.Deg2Rad;
                var arc = new float[(segs + 1) * 2];
                for (int i = 0; i <= segs; i++)
                {
                    float a = a0 + (a1 - a0) * i / segs;
                    arc[i * 2] = cx + r * Mathf.Cos(a); arc[i * 2 + 1] = cy + r * Mathf.Sin(a);
                }
                strokes.Add(arc);
                // arrowhead at the end, pointing on round (counter-clockwise)
                float ex = cx + r * Mathf.Cos(a1), ey = cy + r * Mathf.Sin(a1);
                float tx = -Mathf.Sin(a1), ty = Mathf.Cos(a1);          // tangent, counter-clockwise
                float nx = Mathf.Cos(a1), ny = Mathf.Sin(a1);           // outward
                const float L = 0.16f, Wd = 0.10f;
                strokes.Add(new[] { ex - tx * L + nx * Wd, ey - ty * L + ny * Wd, ex, ey, ex - tx * L - nx * Wd, ey - ty * L - ny * Wd });
            }
            return strokes.ToArray();
        }

        static Vector3[] Rectangle(float w, float h)
        {
            return new[] { new Vector3(-w / 2, -h / 2, 0), new Vector3(w / 2, -h / 2, 0), new Vector3(w / 2, h / 2, 0), new Vector3(-w / 2, h / 2, 0) };
        }

        /// <summary>Glyphs as strokes, centred on the plate, each in a w x h box.</summary>
        void Strokes(Transform plate, float[][][] glyphs, float w, float h, float gap, float width, Color colour)
        {
            float x0 = -(glyphs.Length * w + (glyphs.Length - 1) * gap) / 2;
            for (int i = 0; i < glyphs.Length; i++)
                foreach (float[] stroke in glyphs[i])
                {
                    var go = new GameObject("stroke");
                    go.transform.SetParent(plate, false);
                    var lr = go.AddComponent<LineRenderer>();
                    lr.useWorldSpace = false;
                    lr.alignment = LineAlignment.TransformZ;   // flat on the plate, not turned towards the camera
                    lr.widthMultiplier = width;
                    lr.numCapVertices = 2; lr.numCornerVertices = 2;
                    lr.sharedMaterial = LineMaterial();
                    lr.startColor = lr.endColor = colour;
                    lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    lr.positionCount = stroke.Length / 2;
                    for (int k = 0; k < stroke.Length; k += 2)
                        lr.SetPosition(k / 2, new Vector3(x0 + i * (w + gap) + stroke[k] * w, -h / 2 + stroke[k + 1] * h, -0.02f));
                }
        }

        void Bar(Transform parent, Vector3 a, Vector3 b, float width)
        {
            var along = (b - a).normalized; var side = new Vector3(along.z, 0, -along.x) * (width / 2);
            var pts = new[] { a - side, b - side, b + side, a + side };
            RoadPoly(parent, "stop line", pts);
        }

        /// <summary>Väjningslinje: a row of triangles across the lane, points towards the driver who has to give way.</summary>
        void SharkTeeth(Transform parent, Vector3 a, Vector3 b, Vector3 towardDriver)
        {
            float len = Vector3.Distance(a, b); var along = (b - a).normalized;
            const float tooth = 0.5f, gapM = 0.5f, depth = 0.7f;   // M14: 0.50 m base, 0.70 m high, 0.50 m apart
            for (float d = gapM / 2; d + tooth <= len; d += tooth + gapM)
            {
                Vector3 p0 = a + along * d, p1 = a + along * (d + tooth);
                Vector3 apex = (p0 + p1) / 2 + towardDriver * depth;
                RoadPoly(parent, "tooth", new[] { p0, p1, apex });
            }
        }

        // A zebra crossing: white bars half a metre wide with half-metre gaps, running along the road, laid across it
        // from kerb to kerb. Drawn because the pedestrian rule is only fair if the learner can see where it applies.
        void DrawCrossing(Crossing x)
        {
            Vector3 a = new Vector3((float)x.A.X, 0.03f, (float)x.A.Y), b = new Vector3((float)x.B.X, 0.03f, (float)x.B.Y);
            Vector3 across = b - a; float len = across.magnitude; across /= len;
            Vector3 alongRoad = new Vector3(across.z, 0, -across.x) * ((float)x.Width / 2f);
            for (float d = 0.25f; d <= len - 0.25f + 1e-3f; d += 1.0f)
            {
                Vector3 c = a + across * d;   // bar centre; each bar is 0.5 m across, so 0.5 m gaps between them
                Bar(transform, c - alongRoad, c + alongRoad, 0.5f);
            }
        }

        void RoadPoly(Transform parent, string name, Vector3[] worldish)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);   // markings are in track space, not the sign's
            var c = Vector3.zero; foreach (var p in worldish) c += p; c /= worldish.Length;
            var verts = new Vector3[worldish.Length + 1]; verts[0] = c;
            for (int i = 0; i < worldish.Length; i++) verts[i + 1] = worldish[i];
            var tris = new List<int>();
            for (int i = 0; i < worldish.Length; i++)
            {
                int b = i + 1, e = (i + 1) % worldish.Length + 1;
                tris.Add(0); tris.Add(b); tris.Add(e); tris.Add(0); tris.Add(e); tris.Add(b);
            }
            var m = new Mesh { name = name, vertices = verts, triangles = tris.ToArray() };
            m.RecalculateNormals(); m.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Flat(Marking);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        Material Flat(Color c)
        {
            Material m;
            if (flat.TryGetValue(c, out m) && m != null) return m;
            // Unlit: a sign should read the same in shade as in sun, which is roughly what retroreflection buys.
            m = LookMat.Paint("TrackView flat") ?? new Material(PipelineShader("Unlit")) { name = "TrackView flat", hideFlags = HideFlags.DontSave };
            m.color = c;
            if (c == Marking) m.SetFloat("_Line", 1f);   // road paint: brighter in the evening, as the edge lines are
            flat[c] = m;
            return m;
        }

        static Material Lit(string name, Color colour)
        {
            var m = new Material(LookMat.Surface != null ? LookMat.Surface : PipelineShader("Lit")) { name = name, hideFlags = HideFlags.DontSave };
            m.color = colour;
            return m;
        }

        Material LineMaterial()
        {
            if (lineMat != null) return lineMat;
            lineMat = LookMat.Paint("TrackView line", true); if (lineMat != null) return lineMat;
            // Sprites/Default is unlit and present in both pipelines, which is what a line wants.
            Shader s = Shader.Find("Sprites/Default");
            if (s == null) s = PipelineShader("Unlit");
            lineMat = new Material(s) { name = "TrackView line", hideFlags = HideFlags.DontSave };
            return lineMat;
        }

        /// <summary>Picks the shader for whichever pipeline is live; the wrong one renders magenta.</summary>
        static Shader PipelineShader(string kind)
        {
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader s = Shader.Find(srp ? "Universal Render Pipeline/" + kind : kind == "Lit" ? "Standard" : "Unlit/Color");
            if (s == null) s = Shader.Find("Universal Render Pipeline/" + kind);
            if (s == null) s = Shader.Find("Standard");
            return s;
        }
    }
}
