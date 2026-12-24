// One look for everything drawn on top of the driving lesson: the instructor's cards, the score, the pause menu
// and the touch controls (ADR-0014, 2026-12-10). Colours are the web app's dark palette as Kirill's friend left it
// in apps/web/css/style.css (:root / data-theme="dark"), so the game reads as part of the app. If that palette
// changes, change it here too - there is no build step to share it, on purpose.
//
// Rounded panels are small textures made in code and nine-sliced by GUIStyle.border, so they stay crisp at any
// size without image assets.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public static class GameUI
    {
        // style.css, dark theme
        public static readonly Color Bg = Hex(0x090d17), Card = Hex(0x121b2c), CardHover = Hex(0x23334c), Line = Hex(0x28374f),
            LineStrong = Hex(0x485d7c), Ink = Hex(0xf7f9ff), Muted = Hex(0xb4c2db), Yellow = Hex(0xfecb00), YellowInk = Hex(0x111827),
            Ok = Hex(0x34b376), Bad = Hex(0xe5585d), Blue = Hex(0x0968d6), OkInk = Hex(0x72e3a9), BadInk = Hex(0xffa8ab),
            Accent = Hex(0x63bdff), Action = Hex(0x0063dd), ActionHover = Hex(0x0579ce), ActionEdge = Hex(0x188de8),
            ActionInk = Color.white;

        static readonly Dictionary<long, Texture2D> textures = new Dictionary<long, Texture2D>();
        static GUIStyle card, cardText, title, label, muted, button, selected, pill, remark, plate, plateText, small, smallHead;
        static int sizedFor = -1;

        /// <summary>Set only by the picture tool in the editor, to see another device's screen. Zero in the game.</summary>
        public static float TestDpi; public static Rect TestSafe;

        /// <summary>Pixels in a millimetre on this screen.</summary>
        public static float PerMm { get { return (float)HudSize.PixelsPerMm(TestDpi > 0f ? TestDpi : Screen.dpi, Screen.width, Screen.height, Application.isMobilePlatform); } }

        /// <summary>The unit menus and labels are built from; it follows the screen (SimCore HudSize).</summary>
        public static float Unit { get { return (float)HudSize.MenuUnit(Screen.width, Screen.height, PerMm); } }

        /// <summary>The part of the screen no notch or home bar covers, in GUI coordinates (y down).</summary>
        public static Rect Safe
        {
            get
            {
                Rect s = TestSafe.width > 0f ? TestSafe : Screen.safeArea;
                return s.width > 0f && s.height > 0f ? new Rect(s.x, Screen.height - s.y - s.height, s.width, s.height) : new Rect(0f, 0f, Screen.width, Screen.height);
            }
        }

        /// <summary>Air between the screen's edge and what is drawn: 2 mm, so a phone's round corners cut nothing off.</summary>
        public static float Edge { get { return Mathf.Max(10f, PerMm * 2f); } }

        /// <summary>How solid a button's plate is (the learner's setting). A pressed one always shows clearly.</summary>
        public static float PlateAlpha(bool pressed) { float a = 1f - GameSettings.SeeThrough; return pressed ? Mathf.Max(a, 0.85f) : a; }
        /// <summary>The words and arrows fade only half as much, so a button can always be found and read.</summary>
        public static float InkAlpha { get { return 1f - GameSettings.SeeThrough * 0.5f; } }

        /// <summary>A button over the road (pause, view, map), as see-through as the learner chose.</summary>
        public static bool RoadButton(Rect r, string text)
        {
            Ensure();
            Color keep = GUI.color;
            GUI.color = Alpha(keep, keep.a * PlateAlpha(false));
            bool pressed = GUI.Button(r, GUIContent.none, plate);
            GUI.color = Alpha(keep, keep.a * InkAlpha);
            GUI.Label(r, text, plateText);
            GUI.color = keep;
            return pressed;
        }
        /// <summary>The same plate for the blinkers and the gear, which read fingers themselves.</summary>
        public static GUIStyle Plate { get { Ensure(); return plate; } }

        public static GUIStyle CardStyle { get { Ensure(); return card; } }
        public static GUIStyle CardText { get { Ensure(); return cardText; } }
        public static GUIStyle Title { get { Ensure(); return title; } }
        public static GUIStyle Label { get { Ensure(); return label; } }
        public static GUIStyle Muted_ { get { Ensure(); return muted; } }
        public static GUIStyle Button { get { Ensure(); return button; } }
        public static GUIStyle Selected { get { Ensure(); return selected; } }
        public static GUIStyle Pill { get { Ensure(); return pill; } }
        public static GUIStyle Remark { get { Ensure(); return remark; } }

        /// <summary>Reading text without a box, for lists (the end of a lesson).</summary>
        public static GUIStyle Small { get { Ensure(); return small; } }
        /// <summary>A heading over Small; whoever draws it sets the colour.</summary>
        public static GUIStyle SmallHead { get { Ensure(); return smallHead; } }

        static void Ensure()
        {
            int size = Mathf.RoundToInt(Unit);
            if (card != null && sizedFor == size) return;
            sizedFor = size;
            float u = Unit;
            int r = 14;
            card = Panel(Rounded(Alpha(Card, 0.96f), Line, r), r);
            card.padding = new RectOffset((int)(u * 0.35f), (int)(u * 0.35f), (int)(u * 0.25f), (int)(u * 0.25f));

            cardText = Text(Ink, u * 0.42f, FontStyle.Bold, TextAnchor.MiddleCenter);
            cardText.normal.background = Rounded(Alpha(Card, 0.96f), Line, r);
            cardText.border = new RectOffset(r, r, r, r);
            cardText.padding = new RectOffset((int)(u * 0.4f), (int)(u * 0.4f), (int)(u * 0.2f), (int)(u * 0.2f));

            title = Text(Ink, u * 0.5f, FontStyle.Bold, TextAnchor.MiddleLeft);
            label = Text(Ink, u * 0.34f, FontStyle.Normal, TextAnchor.MiddleLeft);
            muted = Text(Muted, u * 0.28f, FontStyle.Normal, TextAnchor.MiddleLeft);
            muted.wordWrap = true;

            button = Text(Ink, u * 0.32f, FontStyle.Bold, TextAnchor.MiddleCenter);
            button.normal.background = Rounded(CardHover, LineStrong, r);
            button.hover.background = Rounded(Hex(0x30435f), Accent, r);
            button.active.background = Rounded(Line, Accent, r);
            button.hover.textColor = button.active.textColor = Ink;
            button.border = new RectOffset(r, r, r, r);
            button.fixedHeight = u * 0.95f;
            button.margin = new RectOffset(4, 4, 4, 4);

            selected = new GUIStyle(button);
            selected.normal.background = Rounded(Action, ActionEdge, r);
            selected.hover.background = Rounded(ActionHover, Accent, r);
            selected.active.background = Rounded(Hex(0x064da8), Accent, r);
            selected.normal.textColor = selected.hover.textColor = selected.active.textColor = ActionInk;

            pill = Text(Ink, u * 0.3f, FontStyle.Bold, TextAnchor.MiddleCenter);
            pill.normal.background = Rounded(Alpha(Card, 0.93f), Line, r);
            pill.border = new RectOffset(r, r, r, r);
            pill.padding = new RectOffset((int)(u * 0.3f), (int)(u * 0.3f), 4, 4);

            small = Text(Ink, u * 0.34f, FontStyle.Normal, TextAnchor.UpperLeft);
            smallHead = Text(Ink, u * 0.39f, FontStyle.Bold, TextAnchor.UpperLeft);

            plate = Panel(Rounded(Card, LineStrong, r), r);
            plateText = Text(Ink, u * 0.3f, FontStyle.Bold, TextAnchor.MiddleCenter);
            plateText.wordWrap = false;

            remark = Text(Ink, u * 0.34f, FontStyle.Bold, TextAnchor.MiddleCenter);
            remark.border = new RectOffset(r, r, r, r);
            remark.padding = new RectOffset((int)(u * 0.35f), (int)(u * 0.35f), (int)(u * 0.15f), (int)(u * 0.15f));
        }

        /// <summary>The remark card's background for a tone: a dark card with a coloured edge.</summary>
        public static Texture2D RemarkBackground(DriveSim.Sim.LineTone tone)
        {
            Color edge = tone == DriveSim.Sim.LineTone.Good ? Ok : tone == DriveSim.Sim.LineTone.Bad ? Bad : Blue;
            return Rounded(Alpha(Card, 0.94f), edge, 12, 3);
        }

        /// <summary>A panel for what went well (green) or what did not (red): the card colour with a hint of the edge's.</summary>
        public static Texture2D Tinted(Color edge) { return Rounded(Color.Lerp(Card, edge, 0.13f), edge, 12, 2); }

        /// <summary>A green disc with a tick or a red one with a cross. Drawn here, because not every device's font has the
        /// signs; and the shape says it too, for whoever cannot tell the colours apart.</summary>
        public static Texture2D Mark(bool good)
        {
            long key = 0x3A2CL | (good ? 1L << 40 : 0);
            Texture2D t;
            if (textures.TryGetValue(key, out t) && t != null) return t;
            const int s = 64;
            t = New(s, s);
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)   // y up, as in every texture
                for (int x = 0; x < s; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float ink = good ? Mathf.Min(ToLine(p, new Vector2(18, 32), new Vector2(28, 21)), ToLine(p, new Vector2(28, 21), new Vector2(46, 43)))
                                     : Mathf.Min(ToLine(p, new Vector2(21, 21), new Vector2(43, 43)), ToLine(p, new Vector2(21, 43), new Vector2(43, 21)));
                    Color c = Color.Lerp(good ? Ok : Bad, Color.white, Mathf.Clamp01(4.5f - ink));
                    c.a = Mathf.Clamp01(s / 2f - (p - new Vector2(s / 2f, s / 2f)).magnitude);
                    px[y * s + x] = c;
                }
            t.SetPixels(px); t.Apply();
            textures[key] = t;
            return t;
        }

        static float ToLine(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            return (p - a - d * Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude)).magnitude;
        }

        /// <summary>A pedal: a tall rounded plate with horizontal ribs, like a real one. Solid; the drawer sets how see-through.</summary>
        public static Texture2D Pedal(bool pressed)
        {
            long key = 0x5ED0L | (pressed ? 1L << 40 : 0);
            Texture2D t;
            if (textures.TryGetValue(key, out t) && t != null) return t;
            const int w = 64, h = 128, rad = 14;
            t = New(w, h);
            Color plate = pressed ? Action : CardHover;
            Color rib = pressed ? Hex(0x064da8) : Color.Lerp(CardHover, Bg, 0.6f);
            Color edge = pressed ? Accent : LineStrong;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float a = RoundedAlpha(x, y, w, h, rad);
                    if (a <= 0f) { px[y * w + x] = Color.clear; continue; }
                    bool border = RoundedAlpha(x, y, w, h, rad, 3) <= 0f;
                    bool ribbed = !border && y > 14 && y < h - 14 && (y % 14) < 4 && x > 10 && x < w - 10;
                    Color c = border ? edge : ribbed ? rib : plate;
                    c.a *= a;
                    px[y * w + x] = c;
                }
            t.SetPixels(px); t.Apply();
            textures[key] = t;
            return t;
        }

        /// <summary>A round touch button. Solid; the drawer sets how see-through.</summary>
        public static Texture2D Disc(bool pressed)
        {
            long key = 0xD15CL | (pressed ? 1L << 40 : 0);
            Texture2D t;
            if (textures.TryGetValue(key, out t) && t != null) return t;
            const int s = 96;
            t = New(s, s);
            Color fill = pressed ? Action : CardHover, edge = pressed ? Accent : LineStrong;
            var px = new Color[s * s];
            float c = (s - 1) / 2f, R = s / 2f - 1f;
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = Mathf.Clamp01(R - d + 0.5f);
                    Color col = d > R - 3f ? edge : fill;
                    col.a *= a;
                    px[y * s + x] = col;
                }
            t.SetPixels(px); t.Apply();
            textures[key] = t;
            return t;
        }

        // ---- helpers

        static GUIStyle Panel(Texture2D bg, int r)
        {
            var s = new GUIStyle();
            s.normal.background = bg;
            s.border = new RectOffset(r, r, r, r);
            return s;
        }

        static GUIStyle Text(Color c, float size, FontStyle f, TextAnchor a)
        {
            var s = new GUIStyle { fontSize = Mathf.RoundToInt(size), fontStyle = f, alignment = a, wordWrap = true, richText = false };
            s.normal.textColor = c;
            return s;
        }

        /// <summary>A rounded rectangle texture with a border, to be nine-sliced with border = radius.</summary>
        public static Texture2D Rounded(Color fill, Color edge, int radius, int edgeWidth = 1)
        {
            long key = ((long)ColorKey(fill) << 24) ^ ColorKey(edge) ^ ((long)radius << 52) ^ ((long)edgeWidth << 60);
            Texture2D t;
            if (textures.TryGetValue(key, out t) && t != null) return t;
            int r = Mathf.Min(radius, 24), s = r * 2 + 4;
            t = New(s, s);
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float a = RoundedAlpha(x, y, s, s, r);
                    if (a <= 0f) { px[y * s + x] = Color.clear; continue; }
                    Color c = RoundedAlpha(x, y, s, s, r, edgeWidth) <= 0f ? edge : fill;
                    c.a *= a;
                    px[y * s + x] = c;
                }
            t.SetPixels(px); t.Apply();
            textures[key] = t;
            return t;
        }

        // Coverage of pixel (x, y) by a w x h rectangle with corner radius r, shrunk by inset.
        static float RoundedAlpha(int x, int y, int w, int h, float r, float inset = 0f)
        {
            float px = x + 0.5f, py = y + 0.5f;
            float l = inset, b = inset, rr = w - inset, tt = h - inset, rad = Mathf.Max(0f, r - inset);
            float cx = Mathf.Clamp(px, l + rad, rr - rad), cy = Mathf.Clamp(py, b + rad, tt - rad);
            float d = Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
            if (px < l || px > rr || py < b || py > tt) return 0f;
            return Mathf.Clamp01(rad - d + 0.5f + (rad <= 0f ? 1f : 0f));
        }

        static Texture2D New(int w, int h)
        {
            return new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
        }

        public static Color Alpha(Color c, float a) { c.a = a; return c; }
        static Color Hex(int rgb) { return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f); }
        static int ColorKey(Color c) { return (Mathf.RoundToInt(c.r * 63) << 18) | (Mathf.RoundToInt(c.g * 63) << 12) | (Mathf.RoundToInt(c.b * 63) << 6) | Mathf.RoundToInt(c.a * 63); }
    }
}
