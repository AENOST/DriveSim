// Draws the track you are driving on, from the same JSON the simulation runs on. Nothing here feeds the
// sim: if the drawing and the rules ever disagree, the drawing is wrong.
//
// Lane width is the one number on screen that is not in the track data - the schema has centrelines, not
// widths - so it is a drawing choice, not a measurement. Everything else comes from the file.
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

        public Color RoadColour = new Color(0.17f, 0.17f, 0.19f);
        public Color IslandColour = new Color(0.30f, 0.38f, 0.26f);
        public Color EdgeColour = new Color(0.90f, 0.90f, 0.88f);
        [Tooltip("Zones a rule points at.")] public Color ZoneColour = new Color(1f, 0.78f, 0.2f);
        [Tooltip("Zones nothing is scored on.")] public Color IdleZoneColour = new Color(0.45f, 0.47f, 0.5f);

        Material roadMat, islandMat, lineMat;

        void OnEnable() { Rebuild(); }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            Clear();

            Track track;
            string path = Path.Combine(Application.streamingAssetsPath, "tracks", TrackFile);
            try { track = TrackLoader.Parse(File.ReadAllText(path)); }
            catch (TrackFormatException ex) { Debug.LogError("TrackView: " + ex.Message, this); return; }
            catch (IOException ex) { Debug.LogError("TrackView: could not read " + path + ": " + ex.Message, this); return; }

            // A zone matters to the learner when a rule points at it. Which ones those are is in the track,
            // so colour them from that rather than from a list of names I would have to keep in step.
            var ruled = new HashSet<string>();
            foreach (RuleSpec r in track.Rules) if (!string.IsNullOrEmpty(r.Zone)) ruled.Add(r.Zone);

            foreach (KeyValuePair<string, Lane> kv in track.Lanes) DrawLane(kv.Key, kv.Value);
            foreach (KeyValuePair<string, Zone> kv in track.Zones)
                DrawZone(kv.Key, kv.Value, ruled.Contains(kv.Key) ? ZoneColour : IdleZoneColour);
        }

        void Clear()
        {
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

        Material RoadMaterial()
        {
            if (roadMat == null) roadMat = Lit("TrackView road", RoadColour);
            return roadMat;
        }

        Material IslandMaterial()
        {
            if (islandMat == null) islandMat = Lit("TrackView island", IslandColour);
            return islandMat;
        }

        static Material Lit(string name, Color colour)
        {
            var m = new Material(PipelineShader("Lit")) { name = name, hideFlags = HideFlags.DontSave };
            m.color = colour;
            return m;
        }

        Material LineMaterial()
        {
            if (lineMat != null) return lineMat;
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
