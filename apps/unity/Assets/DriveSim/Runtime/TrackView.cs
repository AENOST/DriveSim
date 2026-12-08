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
        public Color ZoneColour = new Color(1f, 0.78f, 0.2f);

        Material roadMat, lineMat;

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

            foreach (KeyValuePair<string, Lane> kv in track.Lanes) DrawLane(kv.Key, kv.Value);
            foreach (KeyValuePair<string, Zone> kv in track.Zones) DrawZone(kv.Key, kv.Value);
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
            var go = new GameObject("lane:" + id);
            go.transform.SetParent(transform, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = StripMesh(lane, LaneWidth * 0.5f, Mathf.Max(2, Segments));
            mr.sharedMaterial = RoadMaterial();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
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

        void DrawZone(string id, Zone zone)
        {
            var go = new GameObject("zone:" + id);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.widthMultiplier = 0.35f;
            lr.sharedMaterial = LineMaterial();
            lr.startColor = lr.endColor = ZoneColour;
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
            if (roadMat != null) return roadMat;
            roadMat = new Material(PipelineShader("Lit")) { name = "TrackView road" };
            roadMat.color = RoadColour;
            roadMat.hideFlags = HideFlags.DontSave;
            return roadMat;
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
