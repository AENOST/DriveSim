// The cabin around the driver, after the newer Volvo S60 (Kirill, 2026-12-24: "base the inside cockpit by the S60 cockpit"):
// an upright centre screen between two tall air vents, one low, wide dashboard with a band of light wood, a steering
// wheel with a button field on each spoke, a clean centre console with a knurled start knob, and metal pedals with rubber
// studs. Only the layout is taken from it: every shape is made here in code, the emblem is the game's own D.
//
// Windows, pillars, roof, seats, door mirrors and bonnet follow the learner's own car: their places were measured on the
// model car-sedan-a, so what frames the street from inside is what you see from outside. A real windscreen is close
// and a real dashboard short; the cabin before this one was 20 cm too long and 10 cm too wide, and seemed to stick out.
//
// Everything is in the cabin's frame, see DriverCockpit.cs. What faces the driver faces -z.
using System.Collections.Generic;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class DriverCockpit
    {
        // ---- the learner's car, measured. Right-hand side; the left one mirrors it.
        // The front pillar from the bottom up: along the side window, and along the windscreen.
        static readonly Vector3[] PillarSide = { V(.786f, .90f, 2.02f), V(.765f, .97f, 1.95f), V(.742f, 1.03f, 1.88f), V(.715f, 1.105f, 1.755f), V(.692f, 1.16f, 1.65f), V(.655f, 1.25f, 1.45f), V(.640f, 1.29f, 1.29f) };
        static readonly Vector3[] PillarScreen = { V(.655f, .930f, 2.16f), V(.680f, 1.02f, 2.04f), V(.680f, 1.07f, 1.94f), V(.650f, 1.14f, 1.81f), V(.620f, 1.21f, 1.68f), V(.585f, 1.285f, 1.52f), V(.540f, 1.302f, 1.47f) };
        // The roof across, from the windscreen back: z, half its width, its height at the side and in the middle.
        static readonly float[] RoofLine = { 1.49f, .575f, 1.298f, 1.313f, 1.29f, .640f, 1.292f, 1.325f, 1.10f, .625f, 1.311f, 1.338f, .90f, .612f, 1.327f, 1.345f, .60f, .618f, 1.315f, 1.345f, .30f, .640f, 1.265f, 1.336f, .10f, .690f, 1.190f, 1.322f };
        // The rear pillar: along the side window, and along the rear window.
        static readonly Vector3[] RearSide = { V(.640f, 1.265f, .30f), V(.655f, 1.24f, .22f), V(.690f, 1.17f, .13f), V(.710f, 1.11f, .07f), V(.735f, 1.02f, .05f), V(.75f, .92f, .05f) };
        static readonly Vector3[] RearScreen = { V(.440f, 1.325f, .10f), V(.520f, 1.28f, -.03f), V(.530f, 1.20f, -.25f), V(.530f, 1.15f, -.40f), V(.540f, 1.07f, -.52f), V(.56f, .92f, -.52f) };
        const float GlassX = 0.772f;
        /// <summary>The lower edge of the side windows: it rises towards the back.</summary>
        static float Sill(float z) { return 1.048f - 0.066f * z; }

        static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }
        static Vector3 Side(Vector3 p, int e) { return new Vector3(p.x * e, p.y, p.z); }
        static Vector3 In(Vector3 p) { return new Vector3(0f, 0.95f, p.z * 0.5f + 0.4f); }   // a point well inside, for what faces the people

        void Dashboard(ShapeSink s)
        {
            Material top = Mat(SoftTop, false, 0.06f, Grain.Leather), panel = Mat(Panel, false, 0.18f, Grain.Leather), satin = Mat(Satin, false, 0.55f, Grain.Brushed), dark = Mat(Dark, false, 0.12f), stitch = Mat(Stitch, false, 0.05f), gloss = Mat(GlossBlack, false, 0.7f), wood = Mat(Driftwood, false, 0.22f, Grain.Wood), glow = Mat(Glow, true);
            // The soft top: from the windscreen, level, then rolling over to the front edge.
            Vector3 left = V(-0.735f, 0f, 0f), wide = V(1.47f, 0f, 0f);
            s.Extrude(top, new[] { new Vector2(2.22f, 0.80f), new Vector2(2.22f, 0.930f), new Vector2(2.10f, 0.945f), new Vector2(1.96f, 0.949f), new Vector2(1.89f, 0.943f), new Vector2(1.848f, 0.929f),
                new Vector2(1.822f, 0.903f), new Vector2(1.818f, 0.888f), new Vector2(1.826f, 0.876f), new Vector2(1.85f, 0.872f), new Vector2(1.85f, 0.80f) }, Vector3.forward, Vector3.up, left, wide);
            for (int i = 0; i < 59; i++)   // stitching along the front edge
            {
                float x = -0.715f + i * 0.0246f; if (Mathf.Abs(x + 0.37f) < 0.205f || Mathf.Abs(x - ScreenAt.x) < 0.145f) continue;
                s.Place(V(x, 0.9170f, 1.8345f), Quaternion.Euler(-45f, 0f, 0f)); s.Box(stitch, Vector3.zero, V(0.013f, 0.002f, 0.003f));
            }
            s.Place(Vector3.zero);
            s.Round(dark, V(0f, 0.940f, 2.135f), V(1.10f, 0.006f, 0.030f), 0.002f);   // demister slot
            for (int e = -1; e <= 1; e += 2)   // sail panels: where dashboard, door and pillar meet
                s.Sheet(top, new[] { new[] { Side(V(.735f, .80f, 1.83f), e), Side(V(.735f, .80f, 2.24f), e) }, new[] { Side(V(.735f, .935f, 1.86f), e), Side(V(.735f, .935f, 2.24f), e) } }, V(0f, 0.9f, 1.9f));

            // The lower dashboard slopes away over the knees.
            s.Extrude(panel, new[] { new Vector2(2.20f, 0.88f), new Vector2(1.836f, 0.876f), new Vector2(1.826f, 0.800f), new Vector2(1.822f, 0.775f), new Vector2(1.826f, 0.715f), new Vector2(1.846f, 0.665f),
                new Vector2(1.90f, 0.605f), new Vector2(2.02f, 0.565f), new Vector2(2.20f, 0.55f) }, Vector3.forward, Vector3.up, left, wide);
            // A band of light wood between two thin lines of metal, with light under it.
            foreach (var band in new[] { new Vector2(0.176f, 0.640f), new Vector2(-0.640f, -0.150f) })
            {
                float x = (band.x + band.y) * 0.5f, w = band.y - band.x;
                s.Round(wood, V(x, 0.8440f, 1.8260f), V(w, 0.0540f, 0.016f), 0.005f);
                s.Round(satin, V(x, 0.8730f, 1.8225f), V(w, 0.0036f, 0.014f), 0.0016f); s.Round(satin, V(x, 0.8150f, 1.8215f), V(w, 0.0036f, 0.014f), 0.0016f);
                s.Box(glow, V(x, 0.8115f, 1.8170f), V(w - 0.01f, 0.0014f, 0.003f));
            }
            for (int e = -1; e <= 1; e += 2) TallVent(s, V(e * 0.682f, 0.835f, 1.8170f), Quaternion.identity, 0.056f, 0.118f);
            // Glovebox: only its seam shows, and the button that opens it.
            s.Round(dark, V(0.420f, 0.727f, 1.8240f), V(0.486f, 0.108f, 0.008f), 0.0035f); s.Round(panel, V(0.420f, 0.727f, 1.8225f), V(0.4815f, 0.1035f, 0.010f), 0.0045f);
            s.Round(satin, V(0.205f, 0.758f, 1.8165f), V(0.022f, 0.009f, 0.005f), 0.0022f);
            // The light switch, and the button for the boot under it.
            s.Round(gloss, V(-0.620f, 0.742f, 1.8225f), V(0.088f, 0.082f, 0.012f), 0.005f); Knurled(s, V(-0.620f, 0.750f, 1.8165f), Quaternion.identity, 0.0185f, 0.014f, true);
            s.Round(dark, V(-0.620f, 0.7115f, 1.8160f), V(0.040f, 0.009f, 0.004f), 0.0018f);
            Pedals(s);
            // The floor, and the bulkhead behind the pedals.
            Material carpet = Mat(Carpet, false, 0f, Grain.Carpet);
            s.Box(carpet, V(0f, 0.30f, 0.90f), V(1.50f, 0.04f, 2.7f)); s.Box(carpet, V(0f, 0.45f, 2.19f), V(1.50f, 0.40f, 0.05f));
            s.Place(V(0f, 0.375f, 2.08f), Quaternion.Euler(-38f, 0f, 0f)); s.Box(carpet, Vector3.zero, V(1.50f, 0.02f, 0.36f)); s.Place(Vector3.zero);   // the toe board
            for (int e = -1; e <= 1; e += 2) s.Box(panel, V(e * 0.765f, 0.60f, 2.10f), V(0.06f, 0.62f, 0.24f));   // kick panels
        }

        /// <summary>Metal pads with rubber studs: the brake hangs from above, the accelerator stands on the floor, and beside them a rest for the left foot.</summary>
        void Pedals(ShapeSink s)
        {
            Material satin = Mat(Satin, false, 0.55f, Grain.Brushed), rubber = Mat(Dark, false, 0.10f), steel = Mat(Panel, false, 0.35f);
            Pad(s, V(-0.405f, 0.445f, 1.965f), -28f, 0.112f, 0.070f, 4, 2, 0.0062f);
            Beam(s, steel, V(-0.405f, 0.455f, 1.978f), V(-0.405f, 0.66f, 2.12f), 0.014f, 0.030f);
            Pad(s, V(-0.270f, 0.415f, 1.990f), -32f, 0.054f, 0.178f, 2, 7, 0.0058f);
            s.Place(V(-0.270f, 0.336f, 1.955f), Quaternion.Euler(-32f, 0f, 0f)); s.Round(rubber, Vector3.zero, V(0.062f, 0.026f, 0.022f), 0.006f);
            Pad(s, V(-0.600f, 0.415f, 2.000f), -36f, 0.070f, 0.200f, 2, 7, 0.0058f);
            s.Place(Vector3.zero);
        }

        void Pad(ShapeSink s, Vector3 at, float tip, float w, float h, int across, int up, float stud)
        {
            Material satin = Mat(Satin, false, 0.60f, Grain.Brushed), rubber = Mat(Dark, false, 0.10f);
            Quaternion turn = Quaternion.Euler(tip, 0f, 0f); s.Place(at, turn);
            s.Round(rubber, V(0f, 0f, 0.005f), V(w + 0.008f, h + 0.008f, 0.012f), 0.0055f); s.Round(satin, Vector3.zero, V(w, h, 0.009f), 0.0042f);
            for (int i = 0; i < across; i++)
                for (int k = 0; k < up; k++)
                {
                    float x = (i - (across - 1) * 0.5f) * (w - 0.014f) / across, y = (k - (up - 1) * 0.5f) * (h - 0.012f) / up;
                    s.Place(at + turn * V(x, y, -0.0042f), turn); s.Turned(rubber, new[] { stud, 0f, stud * 0.92f, -0.0022f, stud * 0.6f, -0.0030f, 0f, -0.0030f }, 12);
                }
            s.Place(Vector3.zero);
        }

        /// <summary>An upright air vent: metal frame, level blades, and a knurled wheel in the middle to turn them with.</summary>
        void TallVent(ShapeSink s, Vector3 at, Quaternion turn, float w, float h)
        {
            Material satin = Mat(Satin, false, 0.60f, Grain.Brushed), deep = Mat(GlossBlack, false, 0.10f), blade = Mat(Dark, false, 0.35f);
            s.Place(at, turn); Vector2[] frame = ShapeSink.Outline(w, h, 0.010f);
            s.Shell(satin, frame, 1.00f, 0.008f, 1.00f, -0.002f, 0.985f, -0.0045f, 0.955f, -0.005f, 0.925f, -0.0035f, 0.915f, 0.006f);
            s.Box(deep, V(0f, 0f, 0.008f), V(w * 0.96f, h * 0.96f, 0.002f));
            int n = Mathf.Max(5, Mathf.RoundToInt(h / 0.0135f));
            for (int i = 0; i < n; i++)
            {
                float y = Mathf.Lerp(-h * 0.5f + 0.012f, h * 0.5f - 0.012f, i / (n - 1f));
                s.Place(at + turn * V(0f, y, 0.001f), turn * Quaternion.Euler(22f, 0f, 0f)); s.Round(blade, Vector3.zero, V(w * 0.90f, 0.0030f, 0.012f), 0.0013f);
            }
            s.Place(at + turn * V(0f, 0f, -0.0050f), turn);
            s.Round(satin, Vector3.zero, V(0.0125f, 0.030f, 0.011f), 0.0035f);
            for (int i = 0; i < 9; i++) s.Box(deep, V(0f, -0.0112f + i * 0.0028f, -0.0055f), V(0.0105f, 0.0009f, 0.0009f));
            s.Place(Vector3.zero);
        }

        /// <summary>A round metal knob with a knurled edge, sticking out towards -z.</summary>
        void Knurled(ShapeSink s, Vector3 at, Quaternion turn, float r, float deep, bool mark)
        {
            Material satin = Mat(Satin, false, 0.62f, Grain.Brushed), dark = Mat(Dark, false, 0.15f), face = Mat(GlossBlack, false, 0.6f);
            s.Place(at, turn);
            s.Turned(dark, new[] { r * 1.16f, 0.002f, r * 1.16f, -0.0015f, r * 0.95f, -0.002f }, 32);
            s.Turned(satin, new[] { r * 0.95f, 0f, r * 0.95f, -deep + 0.0015f, r * 0.88f, -deep, r * 0.74f, -deep - 0.0004f, r * 0.72f, -deep + 0.0008f }, 32); s.Turned(face, new[] { r * 0.73f, -deep + 0.0006f, 0f, -deep + 0.0002f }, 24);
            const int N = 30;
            for (int i = 0; i < N; i++)
            {
                float a = i * 360f / N; s.Place(at + turn * (Quaternion.Euler(0f, 0f, a) * V(r * 0.955f, 0f, -deep * 0.5f)), turn * Quaternion.Euler(0f, 0f, a + 45f));
                s.Box(satin, Vector3.zero, V(r * 0.13f, r * 0.13f, deep * 0.72f));
            }
            s.Place(at, turn); if (mark) s.Box(Mat(Print, true), V(0f, r * 0.50f, -deep - 0.0002f), V(0.0016f, r * 0.36f, 0.0006f));
            s.Place(Vector3.zero);
        }

        // The upright screen, turned a little to the driver and leaning back.
        static readonly Vector3 ScreenAt = new Vector3(0.040f, 0.884f, 1.806f); static readonly Quaternion ScreenTurn = Quaternion.Euler(9f, 7f, 0f);
        const float FrameW = 0.172f, FrameH = 0.236f;

        void Centre(ShapeSink s)
        {
            Material panel = Mat(Panel, false, 0.18f, Grain.Leather), dark = Mat(Dark, false, 0.12f), gloss = Mat(GlossBlack, false, 0.8f), satin = Mat(Satin, false, 0.55f, Grain.Brushed), leather = Mat(Leather, false, 0.22f, Grain.Leather), wood = Mat(Driftwood, false, 0.22f, Grain.Wood), stitch = Mat(Stitch, false, 0.05f), print = Mat(PrintSoft, true);
            System.Func<float, float, float, Vector3> on = (x, y, z) => ScreenAt + ScreenTurn * V(x, y, z);
            // What the screen and its vents stand in.
            s.Place(ScreenAt, ScreenTurn);
            s.Round(leather, V(0f, 0.004f, 0.018f), V(0.300f, 0.236f, 0.030f), 0.012f);
            s.Shell(satin, ShapeSink.Outline(FrameW + 0.006f, FrameH + 0.006f, 0.014f), 0.93f, -0.0085f, 0.985f, -0.0092f, 1f, -0.006f, 1f, 0.012f);
            s.Round(gloss, V(0f, 0f, 0.001f), V(FrameW, FrameH, 0.022f), 0.009f);
            s.Round(satin, V(0f, -0.1075f, -0.0100f), V(0.024f, 0.0048f, 0.0030f), 0.0014f);   // the one button on it
            // Its menu, seen when the map is off: four plain rows. Nothing on them pretends to be a reading.
            Material tile = Mat(Tile, true), ink = Mat(TileInk, true);
            float[][][] icons = {
                new[] { new float[] { .5f, .05f, .2f, .6f, .35f, .92f, .65f, .92f, .8f, .6f, .5f, .05f } },   // place
                new[] { new float[] { .3f, .1f, .3f, .9f, .85f, .75f, .85f, .1f }, new float[] { .12f, .1f, .3f, .1f }, new float[] { .66f, .1f, .85f, .1f } },   // music
                new[] { new float[] { .1f, .5f, .5f, .95f, .9f, .5f }, new float[] { .22f, .5f, .22f, .05f, .78f, .05f, .78f, .5f } },   // home
                new[] { new float[] { .1f, .25f, .9f, .25f }, new float[] { .1f, .5f, .9f, .5f }, new float[] { .1f, .75f, .9f, .75f } } };   // settings
            for (int i = 0; i < 4; i++)
            {
                float y = 0.082f - i * 0.0505f; s.Box(tile, V(0f, y, -0.0104f), V(0.148f, 0.046f, 0.0006f));
                s.Pen(ink, icons[i], V(-0.062f, y - 0.011f, -0.0109f), 0.022f, 0.022f, 0.0022f);
            }
            s.Place(Vector3.zero);
            for (int e = -1; e <= 1; e += 2) TallVent(s, on(e * 0.1185f, 0.012f, -0.0010f), ScreenTurn, 0.046f, 0.190f);
            // Under the screen: a strip with the volume knob and six buttons.
            s.Place(on(0f, -0.1380f, 0.004f), ScreenTurn);
            s.Round(satin, V(0f, 0f, 0.002f), V(0.286f, 0.0345f, 0.014f), 0.006f); s.Round(gloss, V(0f, 0f, 0f), V(0.280f, 0.0290f, 0.014f), 0.006f);
            for (int e = -1; e <= 1; e += 2)
                for (int i = 0; i < 3; i++) s.Round(dark, V(e * (0.045f + i * 0.036f), 0f, -0.0070f), V(0.0325f, 0.0215f, 0.0045f), 0.0018f);
            float z = -0.0102f; const float I = 0.0110f; System.Func<float, Vector3> icon = x => V(x - I * 0.5f, -I * 0.5f, z);
            s.Pen(Mat(WarnRed, true), new[] { new float[] { 0, .05f, .5f, .95f, 1, .05f, 0, .05f }, new float[] { .30f, .24f, .5f, .60f, .70f, .24f, .30f, .24f } }, icon(-0.045f), I, I, 0.0010f);   // hazard lights
            float[][] heat = { new float[] { .2f, .35f, .3f, .55f, .2f, .75f, .3f, .95f }, new float[] { .5f, .35f, .6f, .55f, .5f, .75f, .6f, .95f }, new float[] { .8f, .35f, .9f, .55f, .8f, .75f, .9f, .95f } };
            s.Pen(print, heat, icon(-0.081f), I, I, 0.0008f); s.Pen(print, new[] { new float[] { 0, .25f, .15f, 0, .85f, 0, 1, .25f } }, icon(-0.081f), I, I, 0.0008f);   // windscreen
            s.Pen(print, heat, icon(0.081f), I, I, 0.0008f); s.Pen(print, new[] { new float[] { 0, 0, 1, 0, 1, .22f, 0, .22f, 0, 0 } }, icon(0.081f), I, I, 0.0008f);   // rear window
            s.Pen(print, new[] { new float[] { 0, .1f, .5f, .5f, 0, .9f, 0, .1f }, new float[] { .5f, .1f, 1, .5f, .5f, .9f, .5f, .1f } }, icon(0.045f), I, I, 0.0009f);   // next
            s.Pen(print, new[] { new float[] { .5f, .5f, .5f, 1 }, Oval(.5f, .45f, .42f, .42f, 125f, 415f) }, icon(-0.117f), I, I, 0.0009f);   // off
            s.Pen(print, new[] { Oval(.5f, .5f, .28f, .28f, 0f, 360f), Oval(.5f, .5f, .5f, .5f, 200f, 340f) }, icon(0.117f), I, I, 0.0009f);
            Knurled(s, on(0f, -0.1380f, -0.0030f), ScreenTurn, 0.0165f, 0.015f, false);

            // The console between the seats: a slope up to the dashboard, then level.
            s.Extrude(panel, new[] { new Vector2(1.92f, 0.30f), new Vector2(1.92f, 0.690f), new Vector2(1.84f, 0.680f), new Vector2(1.76f, 0.638f), new Vector2(1.66f, 0.606f), new Vector2(1.56f, 0.598f),
                new Vector2(0.74f, 0.598f), new Vector2(0.70f, 0.30f) }, Vector3.forward, Vector3.up, V(-0.115f, 0f, 0f), V(0.23f, 0f, 0f));
            s.Round(satin, V(0f, 0.5990f, 1.335f), V(0.196f, 0.010f, 0.450f), 0.0045f); s.Round(wood, V(0f, 0.6000f, 1.335f), V(0.188f, 0.012f, 0.442f), 0.0050f);
            s.Round(gloss, V(-0.012f, 0.6045f, 1.450f), V(0.098f, 0.007f, 0.170f), 0.0030f);
            s.Place(V(-0.01f, 0.608f, 1.47f), Quaternion.Euler(90f, 0f, 0f));   // gear lever: collar, leather boot, stem, knob
            s.Turned(satin, new[] { 0.041f, 0f, 0.041f, -0.004f, 0.036f, -0.0055f }, 28); s.Turned(leather, new[] { 0.037f, -0.003f, 0.034f, -0.012f, 0.026f, -0.020f, 0.019f, -0.036f, 0.012f, -0.050f, 0f, -0.051f }, 20);
            s.Place(V(-0.01f, 0.61f, 1.47f), Quaternion.Euler(-10f, 0f, 0f));
            s.Tube(satin, new[] { V(0f, 0.02f, 0f), V(0f, 0.075f, 0f) }, 0.0075f, 12);
            s.Round(leather, V(0f, 0.095f, 0f), V(0.043f, 0.056f, 0.060f), 0.02f); s.Round(satin, V(0f, 0.1010f, -0.0010f), V(0.0445f, 0.010f, 0.0615f), 0.0048f); s.Round(gloss, V(0f, 0.1222f, 0f), V(0.026f, 0.004f, 0.036f), 0.0019f);
            Knurled(s, V(0.066f, 0.606f, 1.500f), Quaternion.Euler(90f, 0f, 0f), 0.0185f, 0.015f, true);   // start
            for (int i = 0; i < 9; i++) s.Box(satin, V(0.066f, 0.6095f, 1.424f + i * 0.0036f), V(0.013f, 0.0055f, 0.0022f));        // the roller for how the car drives
            s.Round(dark, V(0.066f, 0.6060f, 1.385f), V(0.024f, 0.008f, 0.034f), 0.003f); s.Box(Mat(WarnRed, true), V(0.066f, 0.6101f, 1.385f), V(0.006f, 0.0008f, 0.006f));   // parking brake
            for (int i = 0; i < 11; i++) s.Round(dark, V(0f, 0.6075f, 1.340f - i * 0.0190f), V(0.150f, 0.006f, 0.0172f), 0.0022f);   // the shutter over the cup holders
            s.Round(satin, V(0f, 0.6105f, 1.342f), V(0.050f, 0.004f, 0.006f), 0.0018f);
            s.Round(leather, V(0f, 0.628f, 0.920f), V(0.205f, 0.066f, 0.36f), 0.024f);         // armrest
            for (int e = -1; e <= 1; e += 2) for (int i = 0; i < 12; i++) s.Box(stitch, V(e * 0.076f, 0.6612f, 0.785f + i * 0.0246f), V(0.002f, 0.0015f, 0.013f));
        }

        void Doors(ShapeSink s)
        {
            Material panel = Mat(Panel, false, 0.18f, Grain.Leather), top = Mat(SoftTop, false, 0.06f, Grain.Leather), satin = Mat(Satin, false, 0.55f, Grain.Brushed), dark = Mat(Dark, false, 0.12f), gloss = Mat(GlossBlack, false, 0.7f), leather = Mat(Leather, false, 0.22f, Grain.Leather), fabric = Mat(Seat, false, 0.04f, Grain.Leather), wood = Mat(Driftwood, false, 0.22f, Grain.Wood), stitch = Mat(Stitch, false, 0.05f), print = Mat(PrintSoft, true);
            for (int e = -1; e <= 1; e += 2)
            {
                Vector3 across = V(e, 0f, 0f);
                for (int row = 0; row < 2; row++)
                {
                    // Every part follows the lower edge of the windows, down to the lower panel.
                    float z0 = row == 0 ? 0.94f : 0.06f, len = row == 0 ? 1.06f : 0.82f; Vector3 from = V(0f, Sill(z0), z0), along = V(0f, Sill(z0 + len) - Sill(z0), len);
                    System.Func<float, float, float, Vector3> at = (x, y, t) => V(e * x, Sill(z0 + len * t) + y, z0 + len * t); Quaternion lie = Quaternion.LookRotation(along, Vector3.up);
                    s.Extrude(dark, new[] { new Vector2(0.785f, -0.02f), new Vector2(0.785f, 0.004f), new Vector2(GlassX - 0.010f, 0.004f), new Vector2(GlassX - 0.010f, -0.02f) }, across, Vector3.up, from, along);   // the window's seal
                    s.Extrude(top, new[] { new Vector2(0.80f, -0.068f), new Vector2(0.765f, 0.000f), new Vector2(0.745f, 0.001f), new Vector2(0.728f, -0.007f), new Vector2(0.717f, -0.024f), new Vector2(0.714f, -0.045f), new Vector2(0.719f, -0.068f) }, across, Vector3.up, from, along);
                    s.Extrude(wood, new[] { new Vector2(0.80f, -0.120f), new Vector2(0.80f, -0.072f), new Vector2(0.719f, -0.072f), new Vector2(0.717f, -0.096f), new Vector2(0.720f, -0.120f) }, across, Vector3.up, from, along);
                    foreach (float y in new[] { -0.070f, -0.122f }) s.Extrude(satin, new[] { new Vector2(0.80f, y - 0.0018f), new Vector2(0.80f, y + 0.0018f), new Vector2(0.7145f, y + 0.0018f), new Vector2(0.7145f, y - 0.0018f) }, across, Vector3.up, from, along);
                    s.Extrude(fabric, new[] { new Vector2(0.80f, -0.262f), new Vector2(0.80f, -0.124f), new Vector2(0.722f, -0.124f), new Vector2(0.713f, -0.190f), new Vector2(0.716f, -0.262f) }, across, Vector3.up, from, along);
                    s.Extrude(panel, new[] { new Vector2(0.80f, -0.68f), new Vector2(0.80f, -0.262f), new Vector2(0.722f, -0.262f), new Vector2(0.708f, -0.36f), new Vector2(0.716f, -0.55f), new Vector2(0.745f, -0.68f) }, across, Vector3.up, from, along);
                    for (int i = 0; i < (int)(len / 0.0246f) - 1; i++) { s.Place(at(0.7150f, -0.0345f, (0.02f + i * 0.0246f) / len), lie * Quaternion.Euler(0f, 0f, e * -8f)); s.Box(stitch, Vector3.zero, V(0.003f, 0.002f, 0.013f)); }

                    // Armrest with the window switches on it, a pull handle in front, the door handle above.
                    float mid = 0.46f; s.Place(at(0.672f, -0.252f, mid), lie); s.Round(leather, Vector3.zero, V(0.100f, 0.056f, len * 0.56f), 0.022f);
                    s.Place(at(0.668f, -0.2225f, mid + 0.14f), lie); s.Round(gloss, Vector3.zero, V(0.062f, 0.006f, 0.150f), 0.0028f);
                    int sw = row == 0 && e < 0 ? 4 : 1;   // four on the driver's door
                    for (int i = 0; i < sw; i++)
                    {
                        Vector3 p = V((sw == 1 ? 0f : i % 2 == 0 ? -0.0135f : 0.0135f), 0.0055f, 0.020f - (i / 2) * 0.034f);
                        s.Place(at(0.668f, -0.2225f, mid + 0.14f) + lie * p, lie * Quaternion.Euler(-10f, 0f, 0f)); s.Round(dark, Vector3.zero, V(0.021f, 0.008f, 0.026f), 0.003f); s.Round(satin, V(0f, 0.0025f, 0.0115f), V(0.019f, 0.004f, 0.0035f), 0.0014f);
                    }
                    if (sw == 4) { s.Place(Vector3.zero); Knurled(s, at(0.668f, -0.2195f, mid + 0.14f) + lie * V(0f, 0f, 0.058f), lie * Quaternion.Euler(90f, 0f, 0f), 0.0085f, 0.007f, false); }   // the mirrors
                    s.Place(at(0f, 0f, 0f), lie); float hz = len * (mid + 0.30f);
                    s.Tube(satin, new[] { V(e * 0.716f, -0.215f, hz + 0.035f), V(e * 0.690f, -0.196f, hz + 0.030f), V(e * 0.684f, -0.165f, hz + 0.006f), V(e * 0.690f, -0.140f, hz - 0.018f), V(e * 0.716f, -0.128f, hz - 0.026f) }, 0.0075f, 12);
                    s.Round(dark, V(e * 0.7165f, -0.158f, len * (mid + 0.05f)), V(0.006f, 0.040f, 0.112f), 0.0028f); s.Round(satin, V(e * 0.7110f, -0.156f, len * (mid + 0.05f)), V(0.007f, 0.018f, 0.094f), 0.0032f);

                    // The loudspeaker: a metal plate with small holes, and a pocket behind it.
                    float sz = len * 0.80f, sy = -0.395f; s.Round(Mat(Grille, false, 0.5f, Grain.Brushed), V(e * 0.7085f, sy, sz), V(0.008f, 0.150f, 0.180f), 0.0035f);
                    for (int i = 0; i < 9; i++) for (int k = 0; k < 11; k++) s.Box(dark, V(e * 0.7044f, sy - 0.056f + i * 0.014f, sz - 0.070f + k * 0.014f), V(0.0008f, 0.0058f, 0.0058f));
                    s.Round(dark, V(e * 0.712f, -0.505f, len * 0.42f), V(0.008f, 0.075f, len * 0.44f), 0.0035f); s.Round(panel, V(e * 0.700f, -0.530f, len * 0.42f), V(0.018f, 0.085f, len * 0.45f), 0.008f);
                    s.Place(Vector3.zero);
                }
                s.Round(panel, V(e * 0.742f, 0.63f, 0.905f), V(0.050f, 0.70f, 0.075f), 0.012f);   // between the doors
                s.Box(panel, V(e * 0.745f, 0.66f, -0.235f), V(0.035f, 0.66f, 0.61f));   // beside the rear seat, back to the shelf
            }
        }

        void Roof(ShapeSink s)
        {
            Color low = new Color(Lining.r * 0.88f, Lining.g * 0.88f, Lining.b * 0.88f);
            Material lining = Mat(Lining, false, 0.02f, Grain.Cloth), pillar = Mat(low, false, 0.04f, Grain.Cloth), dark = Mat(Dark, false, 0.12f), satin = Mat(Satin, false, 0.55f, Grain.Brushed), gloss = Mat(GlossBlack, false, 0.8f), print = Mat(Print, false, 0.5f);
            // The headliner: crowned across, as pressed.
            int rows = RoofLine.Length / 4; var roof = new Vector3[rows][];
            for (int i = 0; i < rows; i++)
            {
                roof[i] = new Vector3[13];
                for (int k = 0; k < 13; k++) { float u = (k - 6) / 6f; roof[i][k] = V(u * RoofLine[i * 4 + 1], Mathf.Lerp(RoofLine[i * 4 + 3], RoofLine[i * 4 + 2], u * u), RoofLine[i * 4]); }
            }
            s.Sheet(lining, roof, V(0f, 0.6f, 0.8f));
            s.Round(lining, V(0f, 1.306f, 1.488f), V(1.10f, 0.024f, 0.036f), 0.010f); s.Round(lining, V(0f, 1.322f, 0.105f), V(1.00f, 0.022f, 0.04f), 0.009f);
            for (int e = -1; e <= 1; e += 2)
            {
                // The pillars, padded a little towards the people, with a dark seal along the glass.
                Pillar(s, pillar, dark, PillarSide, PillarScreen, e, 0.016f); Pillar(s, pillar, dark, RearSide, RearScreen, e, 0.020f);
                for (int i = 0; i + 1 < rows; i++)   // the rail over the doors
                    Beam(s, pillar, Side(V(RoofLine[i * 4 + 1], RoofLine[i * 4 + 2] + 0.004f, RoofLine[i * 4]), e), Side(V(RoofLine[i * 4 + 5], RoofLine[i * 4 + 6] + 0.004f, RoofLine[i * 4 + 4]), e), 0.055f, 0.040f);
                Beam(s, pillar, V(e * 0.752f, 0.97f, 0.905f), V(e * 0.618f, 1.315f, 0.900f), 0.034f, 0.088f);
                // Sun visor with its mirror's lid and hinge, a grab handle, and the seat belt on the middle pillar.
                s.Place(V(e * 0.335f, 1.2955f, 1.395f), Quaternion.Euler(4f, 0f, e * -1.5f));
                s.Round(lining, Vector3.zero, V(0.36f, 0.014f, 0.140f), 0.0065f); s.Round(pillar, V(0f, -0.0072f, 0f), V(0.12f, 0.003f, 0.066f), 0.0014f);
                s.Place(Vector3.zero); s.Tube(dark, new[] { V(e * 0.525f, 1.293f, 1.460f), V(e * 0.36f, 1.293f, 1.460f) }, 0.004f);
                s.Tube(pillar, new[] { V(e * 0.605f, 1.302f, 1.22f), V(e * 0.590f, 1.272f, 1.20f), V(e * 0.588f, 1.272f, 1.09f), V(e * 0.603f, 1.306f, 1.07f) }, 0.0085f, 10);
                s.Round(dark, V(e * 0.690f, 1.13f, 0.915f), V(0.018f, 0.055f, 0.040f), 0.007f);
                Beam(s, dark, V(e * 0.700f, 1.11f, 0.925f), V(e * 0.705f, 0.48f, 0.945f), 0.004f, 0.044f);
            }
            // Overhead console with two reading lights and their buttons, and the mirror on its stem.
            s.Round(pillar, V(0f, 1.313f, 1.370f), V(0.150f, 0.024f, 0.185f), 0.010f);
            for (int e = -1; e <= 1; e += 2) { s.Round(print, V(e * 0.043f, 1.3012f, 1.385f), V(0.044f, 0.005f, 0.032f), 0.0022f); s.Round(gloss, V(e * 0.043f, 1.3010f, 1.345f), V(0.024f, 0.005f, 0.016f), 0.0020f); }
            s.Round(dark, V(0f, 1.296f, 1.575f), V(0.078f, 0.046f, 0.070f), 0.018f);   // the sensor housing on the glass
            s.Tube(dark, new[] { V(0f, 1.292f, 1.590f), V(0f, 1.262f, 1.615f), InsideMirror + V(0f, 0f, 0.012f) }, 0.0085f);
            s.Place(InsideMirror, InsideMirrorTurn);
            s.Shell(gloss, InsideOutline, 0.94f, -0.0115f, 0.955f, -0.0155f, 1.00f, -0.0150f, 1.015f, -0.010f, 1.015f, 0.002f, 0.97f, 0.012f, 0.80f, 0.019f, 0.45f, 0.023f, 0f, 0.024f);
            s.Place(Vector3.zero);
        }

        void Pillar(ShapeSink s, Material m, Material seal, Vector3[] outer, Vector3[] inner, int e, float pad)
        {
            var rows = new Vector3[outer.Length][]; var a = new Vector3[outer.Length]; var b = new Vector3[outer.Length];
            for (int i = 0; i < outer.Length; i++)
            {
                Vector3 p = Side(outer[i], e), q = Side(inner[i], e), way = (In(p) - (p + q) * 0.5f).normalized * pad;
                rows[i] = new[] { p, Vector3.Lerp(p, q, 0.12f) + way * 0.75f, Vector3.Lerp(p, q, 0.38f) + way, Vector3.Lerp(p, q, 0.62f) + way, Vector3.Lerp(p, q, 0.88f) + way * 0.75f, q }; a[i] = p; b[i] = q;
            }
            s.Sheet(m, rows, V(0f, 1.0f, (outer[0].z + 1f) * 0.5f)); s.Tube(seal, a, 0.007f); s.Tube(seal, b, 0.007f);
        }

        static void Beam(ShapeSink s, Material m, Vector3 a, Vector3 b, float w, float d)
        {
            s.Place((a + b) * 0.5f, Quaternion.LookRotation(b - a, Vector3.forward));
            s.Round(m, Vector3.zero, new Vector3(w, d, Vector3.Distance(a, b)), Mathf.Min(w, d) * 0.35f);
            s.Place(Vector3.zero);
        }

        void Seats(ShapeSink s)
        {
            Material fabric = Mat(Seat, false, 0.06f, Grain.Leather), side = Mat(SeatSide, false, 0.15f, Grain.Leather), satin = Mat(Satin, false, 0.55f, Grain.Brushed), dark = Mat(Dark, false, 0.12f), stitch = Mat(Stitch, false, 0.05f);
            for (int e = -1; e <= 1; e += 2)
            {
                float x = e * 0.38f;
                s.Place(V(x, 0.470f, 1.340f), Quaternion.Euler(-8f, 0f, 0f));
                s.Round(fabric, Vector3.zero, V(0.35f, 0.13f, 0.50f), 0.05f, 4);
                for (int b = -1; b <= 1; b += 2) s.Round(side, V(b * 0.198f, 0.014f, 0f), V(0.090f, 0.15f, 0.50f), 0.044f, 4);
                for (int i = 0; i < 4; i++) for (int k = 0; k < 12; k++) s.Box(stitch, V(-0.1353f + k * 0.0246f, 0.0655f, -0.15f + i * 0.10f), V(0.013f, 0.0015f, 0.002f));
                s.Round(dark, V(0f, -0.10f, 0f), V(0.40f, 0.08f, 0.44f), 0.02f);
                s.Place(V(x, 0.530f, 1.085f), Quaternion.Euler(-22f, 0f, 0f));   // the back, leaning
                s.Round(fabric, V(0f, 0.285f, 0f), V(0.33f, 0.60f, 0.12f), 0.05f, 4);
                for (int b = -1; b <= 1; b += 2) s.Round(side, V(b * 0.190f, 0.265f, 0.020f), V(0.095f, 0.54f, 0.14f), 0.047f, 4);
                for (int i = 0; i < 4; i++) for (int k = 0; k < 11; k++) s.Box(stitch, V(-0.123f + k * 0.0246f, 0.12f + i * 0.11f, 0.0605f), V(0.013f, 0.002f, 0.0015f));
                for (int b = -1; b <= 1; b += 2) s.Tube(satin, new[] { V(b * 0.055f, 0.56f, 0.005f), V(b * 0.055f, 0.63f, 0.015f) }, 0.006f);
                s.Place(V(x, 0.530f, 1.085f) + Quaternion.Euler(-22f, 0f, 0f) * V(0f, 0.675f, 0.022f), Quaternion.Euler(-10f, 0f, 0f)); s.Cushion(side, Vector3.zero, V(0.262f, 0.165f, 0.105f), 12);
            }
            s.Place(Vector3.zero);
            // Rear bench, its backrest, and the shelf behind it.
            s.Round(fabric, V(0f, 0.455f, 0.33f), V(1.30f, 0.15f, 0.46f), 0.05f);
            s.Place(V(0f, 0.500f, 0.080f), Quaternion.Euler(-22f, 0f, 0f)); s.Round(fabric, V(0f, 0.27f, 0f), V(1.30f, 0.56f, 0.13f), 0.05f);
            for (int i = -1; i <= 1; i++) s.Cushion(side, V(i * 0.40f, 0.585f, 0.01f), V(0.24f, 0.13f, 0.095f));
            s.Place(Vector3.zero);
            s.Round(dark, V(0f, 0.975f, -0.335f), V(1.48f, 0.03f, 0.42f), 0.01f); s.Box(dark, V(0f, 0.62f, -0.16f), V(1.48f, 0.70f, 0.02f));
        }

        // Height of the bonnet from the middle to the side, from the windscreen forward: z, then at each of BonnetX.
        static readonly float[] BonnetX = { 0f, .2f, .4f, .6f, .7f, .8f, .86f };
        static readonly float[][] Bonnet = { new[] { 2.22f, .940f, .938f, .935f, .930f, .925f, .87f, .80f }, new[] { 2.32f, .968f, .965f, .960f, .950f, .942f, .865f, .79f }, new[] { 2.55f, .960f, .958f, .950f, .930f, .918f, .83f, .75f }, new[] { 2.75f, .930f, .928f, .918f, .890f, .870f, .78f, .69f },
            new[] { 2.95f, .890f, .886f, .864f, .830f, .790f, .69f, .58f }, new[] { 3.15f, .830f, .822f, .800f, .755f, .670f, .55f, .44f }, new[] { 3.28f, .775f, .762f, .728f, .650f, .54f, .43f, .36f } };

        void Outside(ShapeSink s)
        {
            Material body = Mat(paint, false, 0.55f), dark = Mat(Dark, false, 0.12f), gloss = Mat(GlossBlack, false, 0.6f);
            var skin = new Vector3[Bonnet.Length][];
            for (int i = 0; i < skin.Length; i++) { skin[i] = new Vector3[13]; for (int k = 0; k < 13; k++) { int c = Mathf.Abs(k - 6); skin[i][k] = V(k < 6 ? -BonnetX[c] : BonnetX[c], Bonnet[i][c + 1], Bonnet[i][0]); } }
            s.Sheet(body, skin, V(0f, 9f, 2.5f));
            s.Round(dark, V(0f, 0.935f, 2.225f), V(1.36f, 0.03f, 0.10f), 0.012f);   // cowl under the windscreen
            for (int k = 0; k < 2; k++)   // wipers, parked
            {
                float x = k == 0 ? -0.56f : 0.02f;
                s.Tube(dark, new[] { V(x, 0.955f, 2.20f), V(x + 0.28f, 0.978f, 2.155f) }, 0.005f, 6);
                s.Tube(dark, new[] { V(x + 0.02f, 0.981f, 2.148f), V(x + 0.54f, 0.979f, 2.148f) }, 0.0035f, 6);
            }
            for (int e = -1; e <= 1; e += 2)   // door mirrors; their glass is made in Mirrors()
            {
                // It stands on a black panel in the front corner of the side window, as on the car: a plate from the window's edge up to the pillar.
                Vector3 inside = V(e * 0.5f, 1.0f, 1.80f); float z0 = 1.700f, z1 = 1.985f;
                var plate = new Vector3[7][];
                for (int i = 0; i < 7; i++)
                {
                    float z = Mathf.Lerp(z0, z1, i / 6f), low = Sill(z) - 0.012f, high = Mathf.Max(low + 0.012f, Mathf.Min(Sill(z) + 0.012f + (z - z0) * 0.62f, PillarAt(z).y + 0.004f));
                    plate[i] = new[] { V(e * 0.7665f, low, z), V(e * Mathf.Min(0.7665f, PillarAt(z).x + 0.030f), high, z) };
                }
                s.Sheet(dark, plate, inside);
                Vector3 foot = V(e * 0.758f, 0.957f, 1.850f), neck = DoorMirror(e) + DoorMirrorTurn(e) * V(e * -0.052f, -0.034f, 0.050f);
                s.Tube(dark, new[] { foot, Vector3.Lerp(foot, neck, 0.5f) + V(0f, -0.004f, 0.004f), neck }, 0.021f, 16);
                s.Place(DoorMirror(e), DoorMirrorTurn(e));
                // Housing, rim and glass all follow one outline, so they read as one part. Black, as on the car.
                Vector2[] shape = DoorOutline(e);
                s.Shell(dark, shape, 0f, 0.001f, 0.93f, 0.001f);
                s.Shell(dark, shape, 0.925f, 0.002f, 0.945f, -0.004f, 1.01f, -0.004f, 1.035f, 0.001f, 1.035f, 0.012f);
                s.Shell(gloss, shape, 1.035f, 0.011f, 1.065f, 0.015f, 1.075f, 0.026f, 1.06f, 0.044f, 1.00f, 0.063f, 0.88f, 0.079f, 0.68f, 0.091f, 0.38f, 0.098f, 0f, 0.100f);
                s.Place(Vector3.zero);
                // The car's own side, which a door mirror shows along its inner edge. Too low to be seen from the seat.
                s.Box(body, V(e * 0.885f, 0.600f, 0.33f), V(0.012f, 0.50f, 2.76f));
            }
        }

        // ---- mirrors
        /// <summary>Where the pillar's edge along the side window is, that far forward.</summary>
        static Vector3 PillarAt(float z)
        {
            for (int i = 0; i + 1 < PillarSide.Length; i++) if (z >= PillarSide[i + 1].z) return Vector3.Lerp(PillarSide[i + 1], PillarSide[i], (z - PillarSide[i + 1].z) / (PillarSide[i].z - PillarSide[i + 1].z));
            return PillarSide[PillarSide.Length - 1];
        }

        static readonly Vector3 InsideMirror = new Vector3(0f, 1.232f, 1.632f); static readonly Quaternion InsideMirrorTurn = Quaternion.Euler(6f, 18f, 0f);
        static Vector3 DoorMirror(int e) { return new Vector3(e * 0.915f, 1.012f, 1.775f); }
        static readonly Vector2[] InsideOutline = ShapeSink.Outline(0.230f, 0.064f, 0.024f);
        /// <summary>Rounded, and a little lower at the outer end.</summary>
        static Vector2[] DoorOutline(int e) { return ShapeSink.Outline(0.176f, 0.116f, 0.044f, e * 0.10f); }
        static Quaternion DoorMirrorTurn(int e) { return Quaternion.Euler(5f, e * 19f, 0f); }

        CockpitMirror[] mirrors; CockpitMirror reversing; int turn;

        void Mirrors()
        {
            // The inside one looks out through the rear window; the door mirrors look back along the car's sides.
            mirrors = new[]
            {
                new CockpitMirror("inside mirror", root, InsideMirror + InsideMirrorTurn * V(0f, 0f, -0.0135f), InsideMirrorTurn, Scaled(InsideOutline, 0.970f), 0.223f, 0.0621f, V(0f, 1.20f, -0.95f), Quaternion.Euler(2.5f, 180f, 0f), 46f, 640),
                new CockpitMirror("left mirror", root, DoorMirror(-1) + DoorMirrorTurn(-1) * V(0f, 0f, -0.0015f), DoorMirrorTurn(-1), Scaled(DoorOutline(-1), 0.95f), 0.168f, 0.122f, V(-1.00f, 1.05f, 1.72f), Quaternion.Euler(5f, 195f, 0f), 40f, 384),
                new CockpitMirror("right mirror", root, DoorMirror(1) + DoorMirrorTurn(1) * V(0f, 0f, -0.0015f), DoorMirrorTurn(1), Scaled(DoorOutline(1), 0.95f), 0.168f, 0.122f, V(1.00f, 1.05f, 1.72f), Quaternion.Euler(5f, 165f, 0f), 40f, 384),
            };
            // In reverse gear the upper half of the centre screen shows the street behind the car.
            reversing = new CockpitMirror("reversing camera", root, ScreenAt + ScreenTurn * V(0f, 0.049f, -0.0138f), ScreenTurn, ShapeSink.Outline(ScreenW, 0.108f, 0.005f), ScreenW, 0.108f, V(0f, 0.95f, -1.0f), Quaternion.Euler(20f, 180f, 0f), 100f, 512);
            reversing.Glass.SetActive(false);
        }

        static Vector2[] Scaled(Vector2[] o, float k) { var r = new Vector2[o.Length]; for (int i = 0; i < r.Length; i++) r[i] = o[i] * k; return r; }

        void LateUpdate()
        {
            if (!shown || mirrors == null) return;
            if (reversing.Glass.activeSelf) reversing.Draw();
            // On a phone one mirror a frame, in turn; on a computer all of them.
            int n = Application.isMobilePlatform ? 1 : mirrors.Length;
            for (int i = 0; i < n; i++) { mirrors[turn].Draw(); turn = (turn + 1) % mirrors.Length; }
        }

        void Steering()
        {
            Material leather = Mat(Leather, false, 0.22f, Grain.Leather), satin = Mat(Satin, false, 0.60f, Grain.Brushed), dark = Mat(Dark, false, 0.12f), gloss = Mat(GlossBlack, false, 0.7f), stitch = Mat(Stitch, false, 0.05f), print = Mat(PrintSoft, true), key = Mat(Panel, false, 0.35f);
            var column = Child("steering", root, WheelAt, WheelTip);
            var s = new ShapeSink();
            s.Round(dark, V(0f, -0.012f, 0.115f), V(0.115f, 0.10f, 0.19f), 0.03f);
            // Stalks: slim, with a turned ring near the end. Right for the wipers, left for the blinkers.
            s.Tube(leather, new[] { V(0.045f, 0.010f, 0.075f), V(0.120f, 0.022f, 0.068f), V(0.172f, 0.028f, 0.058f) }, 0.0068f, 12);
            s.Place(V(0.172f, 0.028f, 0.058f), Quaternion.LookRotation(V(-0.98f, -0.12f, 0.19f), Vector3.up)); Rings(s, satin, dark);
            s.Flush(column);
            stalk = Child("blinker stalk", column, V(0f, 0.01f, 0.075f), Quaternion.identity);
            s.Tube(leather, new[] { V(-0.045f, 0f, 0f), V(-0.120f, 0.012f, -0.007f), V(-0.172f, 0.018f, -0.017f) }, 0.0068f, 12);
            s.Place(V(-0.172f, 0.018f, -0.017f), Quaternion.LookRotation(V(0.98f, -0.12f, 0.19f), Vector3.up)); Rings(s, satin, dark);
            s.Flush(stalk);

            wheelSpin = Child("wheel", column, Vector3.zero, Quaternion.identity);
            const float R = 0.185f;
            s.Arc(leather, R, 0.0150f, 0f, 360f, 72, 14);
            for (int k = 0; k < 90; k++)   // the seam on the inside of the rim, stitched all the way round
            {
                float a = k * 4f; if (Mathf.Abs(Mathf.DeltaAngle(a, 0f)) < 9f || Mathf.Abs(Mathf.DeltaAngle(a, 180f)) < 9f || Mathf.Abs(Mathf.DeltaAngle(a, 270f)) < 11f) continue;
                bool grip = Mathf.Abs(Mathf.DeltaAngle(a, 17f)) < 24f || Mathf.Abs(Mathf.DeltaAngle(a, 163f)) < 24f; float r = a * Mathf.Deg2Rad;
                s.Place(V(Mathf.Cos(r), Mathf.Sin(r), 0f) * (R - (grip ? 0.0190f : 0.0148f)), Quaternion.Euler(0f, 0f, a + 12f)); s.Round(stitch, Vector3.zero, V(0.0013f, 0.0052f, 0.0014f), 0.0006f);
            }
            for (int e = -1; e <= 1; e += 2)
            {
                float c = e < 0 ? 163f : 17f; s.Place(Vector3.zero); s.Arc(leather, R - 0.001f, 0.0182f, c - 24f, c + 24f, 10, 12);   // thicker where the hands go, ten to two
                // A side spoke: a slim arm that narrows towards the rim, with a small glossy field of keys sunk into it. The field is
                // 48 x 27 mm, so that a thumb on the rim reaches all of it.
                Vector3 at = V(e * 0.1140f, 0.002f, 0.004f); Quaternion turn = Quaternion.Euler(0f, 0f, e * -3f); s.Place(at, turn);
                Vector2[] arm = ShapeSink.Outline(0.112f, 0.040f, 0.010f, e * -0.10f), field = ShapeSink.Outline(0.048f, 0.027f, 0.0085f, e * -0.06f);
                s.Shell(leather, arm, 0.97f, 0.014f, 1f, 0.004f, 0.985f, -0.0030f, 0.93f, -0.0052f, 0f, -0.0056f);
                s.Place(at + turn * V(e * -0.004f, 0f, 0f), turn);
                s.Shell(satin, field, 1.055f, -0.0040f, 1.045f, -0.0062f, 1.01f, -0.0068f, 0.985f, -0.0060f); s.Shell(gloss, field, 0.995f, -0.0056f, 0.97f, -0.0062f, 0f, -0.0064f);
                // Up, down, on, back and OK on a round pad, with one upright key on each side of it.
                Vector3 mid = at + turn * V(e * -0.004f, 0f, -0.0062f); s.Place(mid, turn);
                s.Turned(key, new[] { 0.0112f, 0.0005f, 0.0112f, -0.0008f, 0.0105f, -0.0015f, 0.0048f, -0.0010f }, 32); s.Turned(satin, new[] { 0.0048f, -0.0008f, 0.0048f, -0.0016f, 0.0043f, -0.0019f }, 24); s.Turned(key, new[] { 0.0043f, -0.0018f, 0f, -0.0021f }, 24);
                for (int k = 0; k < 4; k++)
                {
                    s.Place(mid + turn * (Quaternion.Euler(0f, 0f, k * 90f) * V(0f, 0.0078f, -0.0021f)), turn * Quaternion.Euler(0f, 0f, k * 90f));
                    s.Pen(print, new[] { new float[] { 0, 0, .5f, 1, 1, 0 } }, V(-0.0014f, -0.0007f, 0f), 0.0028f, 0.0014f, 0.0005f);
                }
                s.Place(mid, turn);
                for (int k = -1; k <= 1; k += 2) s.Round(key, V(k * 0.0168f, 0f, 0f), V(0.0072f, 0.0185f, 0.0026f), 0.0011f);
                s.Pen(print, e < 0 ? new[] { new float[] { 0, .5f, 1, .5f } } : new[] { new float[] { 0, .5f, 1, .5f }, new float[] { .5f, 0, .5f, 1 } }, V(-0.0168f - 0.0014f, -0.0014f, -0.0019f), 0.0028f, 0.0028f, 0.0005f);
                s.Pen(print, e < 0 ? new[] { Oval(.5f, .4f, .5f, .5f, 0f, 180f), new float[] { .5f, .4f, .75f, .8f } } : new[] { new float[] { 0, .35f, .3f, .35f, .6f, .05f, .6f, .95f, .3f, .65f, 0, .65f, 0, .35f }, Oval(.6f, .5f, .35f, .35f, -50f, 50f) }, V(0.0168f - 0.0018f, -0.0018f, -0.0019f), 0.0036f, 0.0036f, 0.0005f);   // the speed holder; the voice
                s.Place(Vector3.zero);
            }
            // The lower spoke: two metal arms with a gap between them.
            s.Place(V(0f, -0.004f, 0.004f)); s.Round(leather, V(0f, -0.118f, 0.008f), V(0.056f, 0.105f, 0.012f), 0.0055f);
            for (int e = -1; e <= 1; e += 2) Slab(s, satin, V(e * 0.034f, -0.052f, 0f), V(e * 0.0185f, -0.172f, -0.001f), 0.0125f, 0.009f);
            // The hub: a soft pad, wider at the top, with a seam round it.
            var pad = new Vector2[36]; Vector2[] box = ShapeSink.Outline(0.134f, 0.108f, 0.040f);
            for (int i = 0; i < pad.Length; i++) pad[i] = new Vector2(box[i].x * (1f + (box[i].y + 0.01f) * 2.4f), box[i].y - 0.010f);
            s.Place(V(0f, -0.004f, 0f)); s.Shell(leather, pad, 0.98f, 0.014f, 1.02f, 0.002f, 1.01f, -0.010f, 0.965f, -0.0185f, 0.86f, -0.0245f, 0.66f, -0.0285f, 0.36f, -0.0305f, 0f, -0.0312f);
            s.Shell(dark, Scaled(pad, 0.90f), 1.004f, -0.0218f, 1.002f, -0.0238f, 0.988f, -0.0246f, 0.984f, -0.0230f);
            s.Place(V(0f, -0.004f, -0.0312f));
            s.Turned(satin, new[] { 0.0185f, 0.002f, 0.0185f, -0.0015f, 0.0160f, -0.0022f, 0.0150f, -0.0012f }, 40); s.Turned(gloss, new[] { 0.0155f, -0.0008f, 0f, -0.0012f }, 32);
            s.Pen(satin, new[] { new float[] { 0, 0, 0, 1, .55f, 1, .86f, .86f, 1, .62f, 1, .38f, .86f, .14f, .55f, 0, 0, 0 } }, V(-0.0055f, -0.0065f, -0.0024f), 0.011f, 0.013f, 0.0024f);   // D for DriveSim
            s.Flush(wheelSpin);
        }

        /// <summary>The end of a stalk: a switch that turns, between two rings.</summary>
        static void Rings(ShapeSink s, Material ring, Material grip)
        {
            s.Turned(grip, new[] { 0f, -0.006f, 0.0070f, -0.005f, 0.0088f, 0f, 0.0090f, 0.022f, 0.0080f, 0.026f }, 20);
            s.Turned(ring, new[] { 0.0092f, 0.0055f, 0.0096f, 0.0065f, 0.0096f, 0.0085f, 0.0092f, 0.0095f }, 20); s.Turned(ring, new[] { 0.0092f, 0.0205f, 0.0096f, 0.0215f, 0.0096f, 0.0235f, 0.0082f, 0.0250f }, 20);
            s.Place(Vector3.zero);
        }

        /// <summary>A flat bar from a to b in the plane of the wheel.</summary>
        static void Slab(ShapeSink s, Material m, Vector3 a, Vector3 b, float w, float d)
        {
            Matrix4x4 was = s.At; Vector3 way = b - a;
            s.At = was * Matrix4x4.TRS((a + b) * 0.5f, Quaternion.Euler(0f, 0f, Mathf.Atan2(-way.x, way.y) * Mathf.Rad2Deg), Vector3.one);
            s.Round(m, Vector3.zero, V(w, way.magnitude, d), Mathf.Min(w, d) * 0.42f); s.At = was;
        }
    }
}
