// The speedometer (Kirill, 2026-12-13: "en mer synlig fartmätare"): a round dial with a needle and the speed in
// big figures, under the pause button, and beside it the limit in force as a speed-limit sign.
//
// Every number on it comes from the simulation: the speed is the car's, the limit is Track.SpeedLimitAt - the
// lowest max_speed rule whose zone the car is in. Where no rule covers the car there is no sign, not a guess.
// The figures turn yellow above the limit and red above limit + tolerance, which is where the simulation starts
// counting a speeding fault (after half a second) - the same line, not a stricter or kinder one.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class Speedometer : MonoBehaviour
    {
        public TrackRunner Runner;
        [Tooltip("Top of the dial in km/h. Town driving lives under 50, so 80 gives the needle room to move.")]
        public float MaxKmh = 80f;
        [Tooltip("Where the scale starts and ends, in degrees clockwise from straight up.")]
        public float StartDeg = -135f, EndDeg = 135f;

        /// <summary>Where it was drawn last frame, in GUI coordinates, so a press there is not taken as a look.</summary>
        public static Rect Area { get; private set; }

        Texture2D face, needle, sign; int faceSize = -1, signSize = -1;
        GUIStyle digits, unitStyle, tick, signText;
        float shownKmh;

        void OnGUI()
        {
            if (Runner == null || Runner.Sim == null || Runner.Over) { Area = Rect.zero; return; }
            float u = GameUI.Unit;
            float d = Mathf.Min(u * 3.0f, Screen.height * 0.34f);
            Rect r = new Rect(10f, 10f + u * 0.85f, d, d);
            Area = new Rect(r.x, r.y, r.width + d * 0.5f, r.height);
            Ensure(Mathf.RoundToInt(d));

            var sim = Runner.Sim;
            float kmh = Mathf.Abs((float)sim.Ego.Speed) * 3.6f;
            bool reverse = sim.Ego.Speed < -0.05;
            // The needle eases a touch so it does not shiver; the figures are the exact value.
            shownKmh = Mathf.Lerp(shownKmh, kmh, 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.08f));

            double limit, tol;
            bool hasLimit = sim.Track.SpeedLimitAt(sim.Ego.Pos, out limit, out tol);
            Color state = !hasLimit || kmh <= limit + 0.5 ? GameUI.Ink : kmh <= limit + tol ? GameUI.Yellow : GameUI.Bad;

            Color keep = GUI.color; Matrix4x4 m = GUI.matrix;
            GUI.DrawTexture(r, face);
            Vector2 c = r.center;
            float rad = d * 0.5f;

            // Scale numbers, every 20.
            for (int k = 0; k <= (int)MaxKmh; k += 20)
            {
                float a = Angle(k) * Mathf.Deg2Rad;
                Vector2 p = c + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * rad * 0.64f;
                GUI.Label(new Rect(p.x - rad * 0.25f, p.y - rad * 0.12f, rad * 0.5f, rad * 0.24f), k.ToString(), tick);
            }
            // The limit, marked on the scale.
            if (hasLimit && limit <= MaxKmh)
            {
                GUI.color = GameUI.Bad;
                GUIUtility.RotateAroundPivot(Angle((float)limit), c);
                GUI.DrawTexture(new Rect(c.x - rad * 0.035f, r.y + rad * 0.03f, rad * 0.07f, rad * 0.2f), Texture2D.whiteTexture);
                GUI.matrix = m;
            }
            // The needle.
            GUI.color = state == GameUI.Ink ? GameUI.Yellow : state;
            GUIUtility.RotateAroundPivot(Angle(Mathf.Min(shownKmh, MaxKmh + 4f)), c);
            GUI.DrawTexture(new Rect(c.x - rad * 0.045f, c.y - rad * 0.86f, rad * 0.09f, rad * 0.98f), needle);
            GUI.matrix = m;
            GUI.color = GameUI.Card;
            GUI.DrawTexture(new Rect(c.x - rad * 0.12f, c.y - rad * 0.12f, rad * 0.24f, rad * 0.24f), GameUI.Disc(false));

            // The figures.
            GUI.color = state;
            GUI.Label(new Rect(r.x, c.y + rad * 0.12f, d, rad * 0.46f), (reverse ? "R " : "") + Mathf.RoundToInt(kmh), digits);
            GUI.color = GameUI.Muted;
            GUI.Label(new Rect(r.x, c.y + rad * 0.55f, d, rad * 0.22f), "km/h", unitStyle);

            // The sign in force, as the C31 sign looks: white, red ring, black figures.
            if (hasLimit)
            {
                float s = d * 0.42f;
                EnsureSign(Mathf.RoundToInt(s));
                Rect sr = new Rect(r.xMax - s * 0.35f, r.y - s * 0.05f, s, s);
                GUI.color = Color.white;
                GUI.DrawTexture(sr, sign);
                signText.fontSize = Mathf.RoundToInt(s * (limit >= 100 ? 0.34f : 0.42f));
                GUI.Label(sr, ((int)limit).ToString(), signText);
            }
            GUI.color = keep; GUI.matrix = m;
        }

        float Angle(float kmh) { return Mathf.Lerp(StartDeg, EndDeg, Mathf.Clamp01(kmh / MaxKmh)); }

        void Ensure(int size)
        {
            if (face != null && faceSize == size) return;
            faceSize = size;
            if (face != null) Destroy(face);
            face = Face(size);
            if (needle == null) needle = Needle();
            digits = new GUIStyle { fontSize = Mathf.RoundToInt(size * 0.2f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            digits.normal.textColor = Color.white;
            unitStyle = new GUIStyle { fontSize = Mathf.RoundToInt(size * 0.075f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            unitStyle.normal.textColor = Color.white;
            tick = new GUIStyle { fontSize = Mathf.RoundToInt(Mathf.Max(10f, size * 0.075f)), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            tick.normal.textColor = GameUI.Muted;
            signText = new GUIStyle { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            signText.normal.textColor = new Color(0.07f, 0.07f, 0.08f);
        }

        void EnsureSign(int size)
        {
            if (sign != null && signSize == size) return;
            signSize = size;
            if (sign != null) Destroy(sign);
            sign = Sign(size);
        }

        // ---- textures, made once per size: no image assets.

        Texture2D Face(int s)
        {
            var t = New(s, s);
            var px = new Color[s * s];
            float c = (s - 1) / 2f, R = s / 2f - 1f;
            Color bg = GameUI.Alpha(GameUI.Bg, 0.86f), rim = GameUI.LineStrong, minor = GameUI.Alpha(GameUI.Muted, 0.8f), major = GameUI.Ink;
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dx = x - c, dy = y - c, dist = Mathf.Sqrt(dx * dx + dy * dy);   // texture row 0 is the bottom: +dy is up
                    float a = Mathf.Clamp01(R - dist + 0.5f);
                    if (a <= 0f) { px[y * s + x] = Color.clear; continue; }
                    Color col = dist > R - Mathf.Max(2f, s * 0.018f) ? rim : bg;
                    // Ticks: a major one every 10 km/h, a minor one every 5, on the outer ring of the scale.
                    float ang = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;   // clockwise from up
                    if (ang >= StartDeg - 1f && ang <= EndDeg + 1f && dist < R * 0.93f)
                    {
                        float kmh = (ang - StartDeg) / (EndDeg - StartDeg) * MaxKmh;
                        float to5 = Mathf.Abs(kmh - Mathf.Round(kmh / 5f) * 5f) / MaxKmh * (EndDeg - StartDeg) * Mathf.Deg2Rad * dist;
                        bool isMajor = Mathf.Abs(Mathf.Round(kmh / 5f) * 5f % 10f) < 0.01f;
                        float len = isMajor ? R * 0.16f : R * 0.09f, w = isMajor ? Mathf.Max(1.5f, s * 0.012f) : Mathf.Max(1f, s * 0.007f);
                        if (dist > R * 0.93f - len && to5 < w) col = isMajor ? major : minor;
                    }
                    col.a *= a;
                    px[y * s + x] = col;
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        static Texture2D Needle()
        {
            const int w = 16, h = 128;
            var t = New(w, h);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // Tapered to a point at the top (the tip), round at the hub.
                    float half = Mathf.Lerp(w * 0.5f, 1.2f, y / (float)h);
                    float a = Mathf.Clamp01(half - Mathf.Abs(x + 0.5f - w * 0.5f) + 0.5f);
                    px[y * w + x] = new Color(1f, 1f, 1f, a);
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        static Texture2D Sign(int s)
        {
            var t = New(s, s);
            var px = new Color[s * s];
            float c = (s - 1) / 2f, R = s / 2f - 1f;
            Color red = new Color(0.84f, 0.0f, 0.11f), white = new Color(0.98f, 0.98f, 0.97f), edge = new Color(0.85f, 0.85f, 0.85f);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float dist = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(R - dist + 0.5f);
                    Color col = dist > R - Mathf.Max(1f, s * 0.03f) ? edge : dist > R * 0.80f ? red : white;
                    col.a *= a;
                    px[y * s + x] = col;
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        static Texture2D New(int w, int h)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
        }

        void OnDestroy() { if (face != null) Destroy(face); if (needle != null) Destroy(needle); if (sign != null) Destroy(sign); }
    }
}
