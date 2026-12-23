// The minimap (Kirill, 2026-12-14: "en liten minikarta på skärmen ... som man kan sätta på och stänga av, där man
// ser på förhand var körskoleläraren vill att man kör"). Top right, under the score: the streets around the car,
// north up, the car as an arrow, and the whole way the instructor has planned drawn over the streets in blue, with
// a flag where the lesson ends. On and off with the Karta button or the M key; the choice is kept (GameSettings).
//
// Everything on it comes from the track and the planned lesson: the streets are the track's carriageways, the
// route is RouteOutline.Of(track, plan) - the same plan the instructor reads the directions from. A free drive has
// no plan, so it shows no route rather than a guessed one.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class Minimap : MonoBehaviour
    {
        public TrackRunner Runner;
        [Tooltip("How many metres of town the map shows across.")]
        public float ViewM = 420f;
        public KeyCode Toggle = KeyCode.M;

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color32 Backdrop = new Color32(18, 30, 43, 246);     // navy land, matches the web dashboard
        static readonly Color32 TownRoad = new Color32(155, 175, 194, 255);
        static readonly Color32 CountryRoad = new Color32(110, 132, 150, 255);
        static readonly Color32 RouteBlue = new Color32(40, 174, 255, 255);
        static readonly Color ArrowColour = new Color(0.98f, 0.98f, 1f);
        static readonly Color FlagColour = new Color(0.22f, 0.86f, 0.56f);
        const float MetresPerPixel = 2f;
        // ---- END LOOK

        /// <summary>Where it was drawn last frame (map and button), so a press there is not taken as a look.</summary>
        public static Rect Area { get; private set; }

        Texture2D streets, route, arrow;
        Track builtFor; Lesson routeFor;
        Vec2 origin; int texW, texH;
        Vec2 finish; bool hasFinish;

        void Update()
        {
            if (Input.GetKeyDown(Toggle) && Runner != null && !Runner.Paused) GameSettings.Minimap = !GameSettings.Minimap;
        }

        void OnGUI()
        {
            Area = Rect.zero;
            if (Runner == null || Runner.Sim == null || Runner.Over) return;
            var sim = Runner.Sim;
            float u = GameUI.Unit;
            float size = Mathf.Min(u * 3.4f, Screen.height * 0.34f);
            Rect safe = GameUI.Safe; float edge = GameUI.Edge;
            float top = safe.y + edge + u * 1.35f + 8f;   // under the score pill
            // On a phone the map ends above the right door mirror, and its button lies on the map's lower edge: under the
            // map it would cover the mirror and reach the accelerator.
            bool phone = Screen.height < u * 12f;
            if (phone) size = Mathf.Min(size, Screen.height * 0.47f - top);
            Rect map = new Rect(safe.xMax - size - edge, top, size, size);
            Rect button = new Rect(safe.xMax - u * 2.2f - edge, !GameSettings.Minimap ? top : phone ? map.yMax - u * 0.7f : map.yMax + 6f, u * 2.2f, u * 0.7f);

            Area = GameSettings.Minimap ? Rect.MinMaxRect(map.xMin, map.yMin, map.xMax, Mathf.Max(map.yMax, button.yMax)) : button;
            if (!GameSettings.Minimap) { Button(button); return; }

            if (builtFor != sim.Track) BuildStreets(sim.Track);
            if (routeFor != (Runner.Lesson != null ? Runner.Lesson.Lesson : null)) BuildRoute(sim.Track, Runner.Lesson != null ? Runner.Lesson.Lesson : null);
            if (streets == null) { Button(button); return; }

            // The window of the map around the car, north up.
            Vec2 car = sim.Ego.Pos;
            float half = ViewM * 0.5f;
            Rect uv = new Rect((float)((car.X - half - origin.X) / MetresPerPixel / texW), (float)((car.Y - half - origin.Y) / MetresPerPixel / texH),
                               ViewM / MetresPerPixel / texW, ViewM / MetresPerPixel / texH);
            Color keep = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.35f);
            GUI.DrawTexture(new Rect(map.x - 3, map.y - 3, map.width + 6, map.height + 6), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(map, streets, uv);
            if (route != null) GUI.DrawTextureWithTexCoords(map, route, uv);

            // The finish, if it is in view: a small flag-coloured dot.
            if (hasFinish)
            {
                Vector2 f = ToScreen(map, car, finish);
                if (map.Contains(f)) { GUI.color = FlagColour; GUI.DrawTexture(new Rect(f.x - u * 0.13f, f.y - u * 0.13f, u * 0.26f, u * 0.26f), GameUI.Rounded(Color.white, Color.white, 24)); }
            }

            // The car: an arrow at the middle, pointing the way it faces. Track 0 rad = east; screen up = north.
            if (arrow == null) arrow = Arrow(64);
            Matrix4x4 m = GUI.matrix;
            Vector2 c = map.center;
            GUIUtility.RotateAroundPivot(90f - (float)(sim.Ego.Heading * Mathf.Rad2Deg), c);
            GUI.color = ArrowColour;
            float a = u * 0.42f;
            GUI.DrawTexture(new Rect(c.x - a * 0.5f, c.y - a * 0.5f, a, a), arrow);
            GUI.matrix = m; GUI.color = keep;
            Button(button);   // last, so it lies on top of the map
        }

        void Button(Rect at)
        {
            bool sv = Runner.Language == "sv", on = GameSettings.Minimap;
            if (GameUI.RoadButton(at, on ? (sv ? "Dölj karta" : "Hide map") : (sv ? "Karta" : "Map"))) GameSettings.Minimap = !on;
        }

        Vector2 ToScreen(Rect map, Vec2 car, Vec2 p)
        {
            float k = map.width / ViewM;
            return new Vector2(map.center.x + (float)(p.X - car.X) * k, map.center.y - (float)(p.Y - car.Y) * k);
        }

        // ---- the streets, drawn once per track

        void BuildStreets(Track t)
        {
            builtFor = t; Free(ref streets); Free(ref route); routeFor = null;
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            var lines = new List<KeyValuePair<Lane, float>>(); var rural = new List<bool>();
            if (t.Carriageways.Count > 0) foreach (var cw in t.Carriageways) { lines.Add(new KeyValuePair<Lane, float>(cw.Line, (float)cw.Width)); rural.Add(cw.Rural); }
            else foreach (var l in t.Lanes.Values) { lines.Add(new KeyValuePair<Lane, float>(l, 7f)); rural.Add(false); }
            foreach (var l in lines)
                for (double s = 0; s <= l.Key.Length; s += 5) { var p = l.Key.PointAt(s); x0 = System.Math.Min(x0, p.X); y0 = System.Math.Min(y0, p.Y); x1 = System.Math.Max(x1, p.X); y1 = System.Math.Max(y1, p.Y); }
            if (x0 > x1) return;
            // Margin: half a view, so the window never runs off the texture's edge into repeated streets.
            double margin = ViewM * 0.5 + 20;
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
            routeFor = plan; Free(ref route); hasFinish = false;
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

        static Texture2D Arrow(int s)
        {
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    // A chevron pointing up (texture y grows upward): wide at the bottom, a notch in the tail.
                    float fy = (y + 0.5f) / s, fx = Mathf.Abs((x + 0.5f) / s - 0.5f) * 2f;
                    bool inside = fx <= (1f - fy) && fy >= 0.08f && !(fx < 0.45f * (1f - fy) && fy < 0.35f);
                    px[y * s + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            tex.SetPixels32(px); tex.Apply(); return tex;
        }

        static void Free(ref Texture2D t) { if (t != null) Destroy(t); t = null; }

        void OnDestroy() { Free(ref streets); Free(ref route); Free(ref arrow); }
    }
}
