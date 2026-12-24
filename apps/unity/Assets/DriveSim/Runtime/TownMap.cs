// The town as a picture seen from above: one with the streets, one with the instructor's planned route, both drawn once
// per track. Shown by the minimap on the screen (Minimap.cs) and by the screen in the car (DriverCockpit.Screen.cs).
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class TownMap
    {
        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color32 Backdrop = new Color32(18, 30, 43, 246);     // navy land, matches the web dashboard
        static readonly Color32 TownRoad = new Color32(155, 175, 194, 255);
        static readonly Color32 CountryRoad = new Color32(110, 132, 150, 255);
        static readonly Color32 RouteBlue = new Color32(40, 174, 255, 255);
        const float MetresPerPixel = 2f;
        // ---- END LOOK

        Texture2D streets, route;
        Track builtFor; Lesson routeFor;
        Vec2 origin; int texW, texH;
        Vec2 finish; bool hasFinish;

        public Texture2D Streets { get { return streets; } }
        /// <summary>Null when nothing is planned (a free drive).</summary>
        public Texture2D Route { get { return route; } }
        public bool HasFinish { get { return hasFinish; } }
        public Vec2 Finish { get { return finish; } }

        /// <summary>Where a place is on the pictures, 0..1, and how much of them one metre is.</summary>
        public Vector2 Uv(Vec2 p) { return new Vector2((float)((p.X - origin.X) / MetresPerPixel / texW), (float)((p.Y - origin.Y) / MetresPerPixel / texH)); }
        public Vector2 UvPerMetre { get { return new Vector2(1f / MetresPerPixel / texW, 1f / MetresPerPixel / texH); } }

        /// <summary>Draws the pictures again if the track or the plan is a new one. False = nothing to show.</summary>
        public bool Ensure(TrackRunner runner, float viewM)
        {
            Track t = runner.Sim.Track; Lesson plan = runner.Lesson != null ? runner.Lesson.Lesson : null;
            if (builtFor != t) BuildStreets(t, viewM);
            if (routeFor != plan) BuildRoute(t, plan);
            return streets != null;
        }

        // ---- the streets, drawn once per track

        void BuildStreets(Track t, float viewM)
        {
            builtFor = t; Drop(ref streets); Drop(ref route); routeFor = null;
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            var lines = new List<KeyValuePair<Lane, float>>(); var rural = new List<bool>();
            if (t.Carriageways.Count > 0) foreach (var cw in t.Carriageways) { lines.Add(new KeyValuePair<Lane, float>(cw.Line, (float)cw.Width)); rural.Add(cw.Rural); }
            else foreach (var l in t.Lanes.Values) { lines.Add(new KeyValuePair<Lane, float>(l, 7f)); rural.Add(false); }
            foreach (var l in lines)
                for (double s = 0; s <= l.Key.Length; s += 5) { var p = l.Key.PointAt(s); x0 = System.Math.Min(x0, p.X); y0 = System.Math.Min(y0, p.Y); x1 = System.Math.Max(x1, p.X); y1 = System.Math.Max(y1, p.Y); }
            if (x0 > x1) return;
            // Margin: half a view, so the window never runs off the texture's edge into repeated streets.
            double margin = viewM * 0.5 + 20;
            origin = new Vec2(x0 - margin, y0 - margin);
            texW = Mathf.Clamp((int)System.Math.Ceiling((x1 - x0 + 2 * margin) / MetresPerPixel), 16, 4096);
            texH = Mathf.Clamp((int)System.Math.Ceiling((y1 - y0 + 2 * margin) / MetresPerPixel), 16, 4096);
            var px = new Color32[texW * texH];
            for (int i = 0; i < px.Length; i++) px[i] = Backdrop;
            for (int k = 0; k < lines.Count; k++)
            {
                var lane = lines[k].Key; float r = Mathf.Max(1.2f, lines[k].Value * 0.5f / MetresPerPixel);
                Color32 col = rural[k] ? CountryRoad : TownRoad;
                for (double s = 0; s <= lane.Length; s += MetresPerPixel * 0.7) Dot(px, lane.PointAt(s), r, col);
            }
            streets = Make(px);
        }

        void BuildRoute(Track t, Lesson plan)
        {
            routeFor = plan; Drop(ref route); hasFinish = false;
            if (plan == null || streets == null) return;
            var pts = RouteOutline.Of(t, plan, MetresPerPixel);
            if (pts.Count < 2) return;
            var px = new Color32[texW * texH];   // all clear
            for (int k = 1; k < pts.Count; k++)
            {
                Vec2 a = pts[k - 1], b = pts[k]; double len = Vec2.Distance(a, b);
                for (double s = 0; s <= len; s += MetresPerPixel * 0.6) Dot(px, a + (b - a) * (len > 0 ? s / len : 0), 2.4f, RouteBlue);
            }
            route = Make(px);
            finish = pts[pts.Count - 1]; hasFinish = true;
        }

        void Dot(Color32[] px, Vec2 p, float r, Color32 col)
        {
            float cx = (float)((p.X - origin.X) / MetresPerPixel), cy = (float)((p.Y - origin.Y) / MetresPerPixel);
            int xa = Mathf.Max(0, Mathf.FloorToInt(cx - r)), xb = Mathf.Min(texW - 1, Mathf.CeilToInt(cx + r));
            int ya = Mathf.Max(0, Mathf.FloorToInt(cy - r)), yb = Mathf.Min(texH - 1, Mathf.CeilToInt(cy + r));
            for (int y = ya; y <= yb; y++)
                for (int x = xa; x <= xb; x++)
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) px[y * texW + x] = col;
        }

        Texture2D Make(Color32[] px)
        {
            var tex = new Texture2D(texW, texH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            tex.SetPixels32(px); tex.Apply(false, true);   // no longer readable: half the memory
            return tex;
        }

        static void Drop(ref Texture2D t) { if (t != null) Object.Destroy(t); t = null; }
        public void Free() { Drop(ref streets); Drop(ref route); builtFor = null; routeFor = null; }
    }
}
