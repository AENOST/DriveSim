// The dials and warning lamps in front of the driver (Kirill, 2026-12-23: "the gauges like much more realistic, so the
// learners won't have any questions about how a car actually works from inside"): a speedometer with the limit in force
// marked on it, a rev counter with its red zone, coolant temperature and fuel, the figure, the gear, and the lamps.
//
// Where each reading comes from. The speed, the limit, the blinkers, the headlamps and D or R are the simulation's own.
// Revs, gear number, temperature and fuel are worked out by Engine.cs, which is calculated from the speed and the
// accelerator: the simulation has no engine. The red and yellow warning lamps light for a moment when the car is
// started, as in a real car, so that you can see that they work, and then go out. They stay out: nothing in the
// simulation can break, and a lamp that lights without a reason would teach the wrong thing.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public sealed partial class DriverCockpit
    {
        /// <summary>The car's own dials and screen are in view, so the flat ones on top of the picture are not drawn.</summary>
        public static bool ShowsSpeed { get; private set; }
        public static bool ShowsMap { get; private set; }

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        // A real car's colours, and the reason to know them: red = stop, yellow = have it seen to, green = switched on.
        static readonly Color WarnRed = new Color(1f, 0.16f, 0.12f), WarnYellow = new Color(1f, 0.70f, 0.08f), PrintSoft = new Color(0.62f, 0.67f, 0.73f);
        // ---- END LOOK

        const float DialR = 0.060f, DialX = 0.108f, SmallR = 0.0185f, LampCheckS = 2.4f, MaxRpm = 7000f;
        static readonly Vector3 ClusterAt = new Vector3(-0.37f, 0.943f, 1.80f); static readonly Quaternion ClusterTip = Quaternion.Euler(14f, 0f, 0f);   // tipped back towards the driver's eyes

        // One engine as long as the game runs: started again for the next lesson it is still warm.
        static readonly Engine engine = new Engine();
        Transform speedNeedle, revNeedle, tempNeedle, fuelNeedle, limitMark, figures;
        Renderer blinkL, blinkR; readonly List<Renderer> figureInks = new List<Renderer>();
        MeshFilter[] digits; MeshFilter gearNo; GameObject gearD, gearR, headlamp;
        readonly List<GameObject> checkLamps = new List<GameObject>(), engineLamps = new List<GameObject>();
        static Mesh[] digitMesh;
        int shownKmh = -1; double lastTime = -1; float shownRpm, rpmSpeed;

        void Gauges(Indicator ind, bool reverse)
        {
            var sim = Runner.Sim; var ego = sim.Ego; double t = sim.Time;
            double gas = Runner.Controls == null || sim.Braking != BrakeReason.None ? 0 : Runner.Controls.Current.Throttle;
            if (lastTime < 0 || t < lastTime) { lastTime = 0; engine.Start(); }        // a new lesson: the key is turned
            if (t - lastTime > 1.5) { engine.Settle(ego.Speed, gas, reverse, t - lastTime); shownRpm = (float)engine.Rpm; }   // nobody was looking for a while
            else engine.Step(ego.Speed, gas, reverse, t - lastTime);
            lastTime = t;

            // The same eased speed as the on-screen dial, so the two never disagree.
            float kmh = Speedometer.HasShown ? Speedometer.ShownKmh : Mathf.Abs((float)ego.Speed) * 3.6f;
            int whole = Speedometer.HasShown ? Speedometer.ShownFigure : Mathf.RoundToInt(kmh);
            shownRpm = Mathf.SmoothDamp(shownRpm, (float)engine.Rpm, ref rpmSpeed, 0.05f);   // the simulation steps less often than the picture
            Turn(speedNeedle, DialDeg(kmh / MaxKmh)); Turn(revNeedle, DialDeg(shownRpm / MaxRpm));
            // Cold is at the left end, normal in the middle, too hot at the right end.
            Turn(tempNeedle, SmallDeg(Mathf.InverseLerp(50f, 130f, (float)engine.TempC))); Turn(fuelNeedle, SmallDeg((float)(engine.FuelL / Engine.TankL)));

            double limit, over; bool hasLimit = sim.Track.SpeedLimitAt(ego.Pos, out limit, out over);
            On(limitMark, hasLimit && limit <= MaxKmh); if (hasLimit) Turn(limitMark, DialDeg((float)limit / MaxKmh));
            ShowLimit(hasLimit ? (int)limit : 0);
            // Yellow above the limit, red where the simulation starts counting it as a fault: as the on-screen dial.
            Ink(figureInks, Mat(!hasLimit || whole <= limit + 0.5 ? Print : whole <= limit + over ? WarnYellow : WarnRed, true));
            if (whole != shownKmh) { shownKmh = whole; Figure(digits, whole); figures.localPosition = new Vector3((whole >= 100 ? 0f : whole >= 10 ? -0.5f : -1f) * FigureStep, 0f, 0f); }

            bool flash = Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f;   // in step with the on-screen blinkers
            On(blinkL, ind == Indicator.Left && flash); On(blinkR, ind == Indicator.Right && flash);
            On(headlamp, LookDirector.IsEvening);                     // when the car's headlamps are lit
            On(gearD, !reverse); On(gearR, reverse); On(gearNo, !reverse); gearNo.sharedMesh = digitMesh[engine.Gear];
            bool check = t < LampCheckS;
            foreach (var l in checkLamps) On(l, check);
            foreach (var l in engineLamps) On(l, !engine.Running);    // oil pressure and charging come with the engine
        }

        static void Turn(Transform t, float deg) { t.localRotation = Quaternion.Euler(0f, 0f, deg); }
        static void On(GameObject g, bool on) { if (g.activeSelf != on) g.SetActive(on); }
        static void On(Component c, bool on) { On(c.gameObject, on); }
        static void Ink(List<Renderer> all, Material m) { foreach (var r in all) if (r.sharedMaterial != m) r.sharedMaterial = m; }
        /// <summary>A whole number in up to three figures, the last one always in the last place.</summary>
        static void Figure(MeshFilter[] at, int n)
        {
            at[0].sharedMesh = n >= 100 ? digitMesh[n / 100 % 10] : null; at[1].sharedMesh = n >= 10 ? digitMesh[n / 10 % 10] : null; at[2].sharedMesh = digitMesh[n % 10];
        }

        /// <summary>A dial's needle angle for 0..1 of its scale: from lower left, over the top, to lower right.</summary>
        static float DialDeg(float k) { return Mathf.Lerp(125f, -125f, Mathf.Clamp01(k)); }
        static float SmallDeg(float k) { return Mathf.Lerp(62f, -62f, Mathf.Clamp01(k)); }
        static Vector3 Out(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0f); }

        // ---- building it

        const float FigureW = 0.0150f, FigureH = 0.0290f, FigureStep = 0.0215f;

        void Cluster(ShapeSink s)
        {
            Material top = Mat(SoftTop, false, 0.06f, Grain.Leather), gloss = Mat(GlossBlack, false, 0.3f), print = Mat(Print, true), dim = Mat(PrintSoft, true), red = Mat(WarnRed, true);
            Vector3 at = ClusterAt; Quaternion tip = ClusterTip;
            // The hood: an arch over the dials.
            var arch = new List<Vector3>();
            for (int i = 0; i <= 18; i++) { float a = Mathf.PI * i / 18f; arch.Add(new Vector3(-0.37f + Mathf.Cos(a) * 0.192f, 0.905f + Mathf.Pow(Mathf.Max(0f, Mathf.Sin(a)), 0.5f) * 0.137f, 0f)); }
            for (int i = 0; i < 18; i++)
            {
                Vector3 a = arch[i], b = arch[i + 1]; float yaw = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
                s.Place((a + b) * 0.5f + new Vector3(0f, 0f, 1.845f), Quaternion.Euler(0f, 0f, yaw));
                s.Round(top, Vector3.zero, new Vector3(Vector3.Distance(a, b) + 0.012f, 0.014f, 0.16f), 0.005f);
            }
            s.Place(at, tip); s.Round(gloss, new Vector3(0f, 0f, 0.012f), new Vector3(0.366f, 0.146f, 0.012f), 0.005f);

            // Left: speed, with fuel in the gap of its scale. Right: revs in thousands, with the coolant's temperature.
            Transform speed = Dial(s, -DialX), revs = Dial(s, DialX);
            int marks = Mathf.RoundToInt(MaxKmh / 5f);
            for (int k = 0; k <= marks; k++) Mark(s, print, DialDeg(k / (float)marks), k % 4 == 0 ? 0.80f : k % 2 == 0 ? 0.85f : 0.90f, k % 2 == 0 ? 0.0020f : 0.0010f);
            for (int k = 0; k <= marks; k += 4) Text(s, print, (k * 5).ToString(System.Globalization.CultureInfo.InvariantCulture), Out(DialDeg(k / (float)marks)) * (DialR * 0.64f), 0.0072f);
            Text(s, dim, "km/h", new Vector3(0f, DialR * 0.32f, 0f), 0.0056f);
            s.Place(at + tip * new Vector3(DialX, 0f, 0f), tip);
            for (int k = 0; k <= 28; k++) Mark(s, k >= 24 ? red : print, DialDeg(k / 28f), k % 4 == 0 ? 0.80f : k % 2 == 0 ? 0.85f : 0.90f, k % 2 == 0 ? 0.0020f : 0.0010f);
            Bow(s, red, Vector3.zero, DialR * 0.955f, DialDeg((float)Engine.RedRpm / MaxRpm), DialDeg(1f), 0.0036f);
            for (int k = 0; k <= 7; k++) Text(s, k >= 6 ? red : print, k.ToString(System.Globalization.CultureInfo.InvariantCulture), Out(DialDeg(k / 7f)) * (DialR * 0.64f), 0.0090f);
            Text(s, dim, "x1000", new Vector3(0f, DialR * 0.40f, 0f), 0.0050f); Text(s, dim, "r/min", new Vector3(0f, DialR * 0.27f, 0f), 0.0050f);

            Vector3 small = new Vector3(0f, -DialR * 0.60f, 0f);
            s.Place(at + tip * new Vector3(-DialX, 0f, 0f), tip); Small(s, small, "E", "F", 0f, 0.12f);
            s.Strokes(dim, new[] { new float[] { 0, 0, 0, 1, .6f, 1, .6f, 0, 0, 0 }, new float[] { 0, .55f, .6f, .55f }, new float[] { .6f, .45f, .8f, .45f, .8f, .1f, 1, .1f, 1, .75f, .8f, .95f } }, small + new Vector3(-0.0035f, -0.0125f, 0f), 0.007f, 0.0075f, 0.0009f);   // a petrol pump
            s.Place(at + tip * new Vector3(DialX, 0f, 0f), tip); Small(s, small, "C", "H", 0.88f, 1f);
            s.Strokes(dim, new[] { new float[] { .5f, .35f, .5f, 1 }, new float[] { .5f, .95f, .75f, .95f }, new float[] { .5f, .72f, .75f, .72f }, new float[] { 0, .1f, .25f, .2f, .5f, .1f, .75f, .2f, 1, .1f }, new float[] { .38f, .35f, .62f, .35f } }, small + new Vector3(-0.004f, -0.0125f, 0f), 0.008f, 0.0085f, 0.0010f);   // a thermometer in water
            s.Place(Vector3.zero);

            limitMark = Child("limit", speed, new Vector3(0f, 0f, 0.0008f), Quaternion.identity);
            var one = new ShapeSink(); one.Box(red, new Vector3(0f, DialR * 0.93f, 0f), new Vector3(0.0042f, DialR * 0.13f, 0.0008f)); one.Flush(limitMark);
            fuelNeedle = Needle(Child("fuel", speed, small, Quaternion.identity), SmallR * 1.02f, 0.0016f, 0.0032f); tempNeedle = Needle(Child("temperature", revs, small, Quaternion.identity), SmallR * 1.02f, 0.0016f, 0.0032f);
            speedNeedle = Needle(speed, DialR, 0.0030f, 0.0095f); revNeedle = Needle(revs, DialR, 0.0030f, 0.0095f);

            // Between the dials: the speed in figures and the gear, with the lamps above.
            if (digitMesh == null || digitMesh[0] == null)
            {
                digitMesh = new Mesh[10];
                for (int i = 0; i < 10; i++)
                {
                    var d = new ShapeSink(); var tmp = Child("digit", root, Vector3.zero, Quaternion.identity);
                    d.Strokes(print, Figures[i], new Vector3(-FigureW * 0.5f, -FigureH * 0.5f, 0f), FigureW, FigureH, 0.0034f); d.Flush(tmp);
                    digitMesh[i] = tmp.GetComponentInChildren<MeshFilter>().sharedMesh; Destroy(tmp.gameObject);
                }
            }
            Transform mid = Child("figures", root, at + tip * new Vector3(0f, 0f, 0.0045f), tip);
            figures = Child("speed", mid, Vector3.zero, Quaternion.identity);
            digits = new MeshFilter[3];
            for (int i = 0; i < 3; i++) { digits[i] = Glyph(figures, print, new Vector3((i - 1) * FigureStep, 0.004f, 0f), 1f); figureInks.Add(digits[i].GetComponent<Renderer>()); }
            s.Place(at + tip * new Vector3(0f, -0.0165f, 0.0045f), tip); s.Box(dim, Vector3.zero, new Vector3(0.060f, 0.0008f, 0.0008f)); s.Place(Vector3.zero);
            Material green = Mat(LampGreen, true), orange = Mat(BrakeArc, true), yellow = Mat(WarnYellow, true);
            gearD = Icon(mid, green, new Vector3(-0.007f, -0.029f, 0f), 0.011f, 0.016f, 0.0024f, new float[] { 0, 0, 0, 1, .6f, 1, 1, .7f, 1, .3f, .6f, 0, 0, 0 });
            gearR = Icon(mid, orange, new Vector3(0f, -0.029f, 0f), 0.011f, 0.016f, 0.0024f, new float[] { 0, 0, 0, 1, 1, 1, 1, .5f, 0, .5f }, new float[] { .4f, .5f, 1, 0 });
            gearNo = Glyph(mid, green, new Vector3(0.0085f, -0.029f, 0f), 0.016f / FigureH);

            // Filled arrows for the blinkers, the dipped headlamps, and the lamps a car tests when it starts.
            float y1 = 0.057f, y2 = 0.037f; const float L = 0.0135f, W = 0.0013f;
            blinkL = Arrow(mid, green, new Vector3(-0.029f, y1, 0f), -1f); blinkR = Arrow(mid, green, new Vector3(0.029f, y1, 0f), 1f);
            headlamp = Icon(mid, green, new Vector3(0f, y1, 0f), L * 1.15f, L * 0.85f, W, new float[] { .45f, 0, .45f, 1, .75f, .95f, .98f, .65f, .98f, .35f, .75f, .05f, .45f, 0 }, new float[] { .33f, .9f, 0, .75f }, new float[] { .33f, .63f, 0, .48f }, new float[] { .33f, .37f, 0, .22f }, new float[] { .33f, .1f, 0, -.05f });
            // Oil pressure: a can with a drop. Charging: a battery with its plus and minus.
            engineLamps.Add(Icon(mid, red, new Vector3(-0.049f, y1, 0f), L * 1.2f, L * 0.7f, W, new float[] { .12f, .1f, .12f, .6f, .55f, .6f, .68f, .42f, .98f, .75f, .72f, .1f, .12f, .1f }, new float[] { .12f, .5f, 0, .6f, 0, .8f }, new float[] { .35f, .6f, .35f, .85f }, new float[] { .22f, .87f, .48f, .87f }, new float[] { 1f, .42f, 1f, .25f }));
            engineLamps.Add(Icon(mid, red, new Vector3(0.049f, y1, 0f), L * 1.1f, L * 0.75f, W, new float[] { 0, 0, 0, .8f, 1, .8f, 1, 0, 0, 0 }, new float[] { .15f, .95f, .32f, .95f }, new float[] { .68f, .95f, .85f, .95f }, new float[] { .15f, .42f, .38f, .42f }, new float[] { .62f, .42f, .85f, .42f }, new float[] { .735f, .25f, .735f, .59f }));
            // The engine itself, the brakes, ABS and the seat belt.
            checkLamps.Add(Icon(mid, yellow, new Vector3(-0.036f, y2, 0f), L * 1.2f, L * 0.85f, W, new float[] { .2f, .2f, .2f, .7f, .4f, .7f, .5f, .8f, .75f, .8f, .75f, .6f, .88f, .6f, .88f, .75f, 1, .75f, 1, .15f, .88f, .15f, .88f, .3f, .75f, .3f, .65f, 0, .4f, 0, .3f, .2f, .2f, .2f }, new float[] { .35f, .98f, .7f, .98f }, new float[] { .53f, .8f, .53f, .98f }, new float[] { 0, .2f, 0, .7f }, new float[] { 0, .45f, .2f, .45f }));
            var ring = Ring(.5f, .5f, .36f, 0f, 360f); var l = Ring(.5f, .5f, .54f, 120f, 240f); var r = Ring(.5f, .5f, .54f, -60f, 60f);
            checkLamps.Add(Icon(mid, red, new Vector3(0.036f, y2, 0f), L, L, W, ring, l, r, new float[] { .5f, .70f, .5f, .45f }, new float[] { .5f, .33f, .5f, .29f }));
            checkLamps.Add(Icon(mid, yellow, new Vector3(-0.012f, y2, 0f), L, L, W * 0.85f, ring, l, r, new float[] { .24f, .38f, .31f, .62f, .38f, .38f }, new float[] { .26f, .46f, .36f, .46f }, new float[] { .44f, .38f, .44f, .62f, .55f, .58f, .44f, .5f, .56f, .44f, .44f, .38f }, new float[] { .73f, .60f, .63f, .60f, .63f, .5f, .73f, .5f, .73f, .4f, .62f, .4f }));
            checkLamps.Add(Icon(mid, red, new Vector3(0.012f, y2, 0f), L * 0.9f, L, W, Ring(.5f, .84f, .15f, 0f, 360f), new float[] { .2f, 0, .2f, .45f, .35f, .6f, .65f, .6f, .8f, .45f, .8f, 0 }, new float[] { .32f, .55f, .8f, .05f }));
        }

        /// <summary>A dial's rim and face, x beside the middle of the cluster. Leaves the sink placed on the face.</summary>
        Transform Dial(ShapeSink s, float x)
        {
            Material satin = Mat(Satin, false, 0.55f, Grain.Brushed); const float R = DialR;
            Vector3 at = ClusterAt + ClusterTip * new Vector3(x, 0f, 0f);
            s.Place(at, ClusterTip);
            s.Turned(satin, new[] { R * 1.09f, 0.004f, R * 1.09f, -0.005f, R * 1.03f, -0.006f, R, -0.001f }, 48);
            s.Turned(Mat(Dark, false, 0.12f), new[] { R, 0.002f, 0f, 0.002f }, 48);
            if (x > 0f) s.Place(ClusterAt + ClusterTip * new Vector3(-x, 0f, 0f), ClusterTip);   // the speed's scale is drawn first
            return Child("dial", root, at + ClusterTip * new Vector3(0f, 0f, -0.004f), ClusterTip);
        }

        static void Mark(ShapeSink s, Material m, float deg, float from, float w)
        {
            Vector3 d = Out(deg) * DialR, a = d * from, b = d * 0.955f; s.Strokes(m, new[] { new[] { a.x, a.y, b.x, b.y } }, Vector3.zero, 1f, 1f, w);
        }

        /// <summary>A band along part of a circle, between two needle angles.</summary>
        static void Bow(ShapeSink s, Material m, Vector3 mid, float r, float from, float to, float w)
        {
            const int N = 14; var p = new float[N * 2 + 2];
            for (int i = 0; i <= N; i++) { Vector3 q = mid + Out(Mathf.Lerp(from, to, i / (float)N)) * r; p[i * 2] = q.x; p[i * 2 + 1] = q.y; }
            s.Strokes(m, new[] { p }, Vector3.zero, 1f, 1f, w);
        }

        /// <summary>A small gauge: a scale over the top with a letter at each end, and a red part.</summary>
        static void Small(ShapeSink s, Vector3 mid, string left, string right, float redFrom, float redTo)
        {
            Material print = Mat(Print, true), red = Mat(WarnRed, true);
            Bow(s, Mat(PrintSoft, true), mid, SmallR, SmallDeg(0f), SmallDeg(1f), 0.0008f);
            Bow(s, red, mid, SmallR, SmallDeg(redFrom), SmallDeg(redTo), 0.0020f);
            for (int k = 0; k <= 4; k++) { Vector3 d = Out(SmallDeg(k / 4f)), a = mid + d * SmallR * (k % 2 == 0 ? 0.78f : 0.86f), b = mid + d * SmallR; s.Strokes(print, new[] { new[] { a.x, a.y, b.x, b.y } }, Vector3.zero, 1f, 1f, 0.0010f); }
            Text(s, print, left, mid + new Vector3(-SmallR * 0.80f, -0.0005f, 0f), 0.0056f); Text(s, print, right, mid + new Vector3(SmallR * 0.80f, -0.0005f, 0f), 0.0056f);
        }

        // Figures with round bowls, as printed on a dial, and the letters the dials need: lines in a unit box.
        static readonly float[][][] Figures =
        {
            new[] { Oval(.5f, .5f, .5f, .5f, 0f, 360f) }, new[] { new float[] { .15f, .78f, .58f, 1, .58f, 0 } },
            new[] { Join(Oval(.5f, .72f, .48f, .28f, 165f, -35f), 0, 0, 1, 0) }, new[] { Oval(.48f, .75f, .42f, .25f, 150f, -90f), Oval(.48f, .26f, .50f, .26f, 90f, -150f) },
            new[] { new float[] { .74f, 0, .74f, 1, 0, .28f, 1, .28f } }, new[] { new float[] { .92f, 1, .16f, 1, .08f, .54f }, Oval(.48f, .32f, .50f, .32f, 135f, -150f) },
            new[] { Oval(.5f, .31f, .48f, .31f, 0f, 360f), new float[] { .03f, .36f, .20f, .72f, .62f, 1 } }, new[] { new float[] { 0, 1, 1, 1, .34f, 0 } },
            new[] { Oval(.5f, .76f, .41f, .24f, 0f, 360f), Oval(.5f, .27f, .5f, .27f, 0f, 360f) }, new[] { Oval(.5f, .69f, .48f, .31f, 0f, 360f), new float[] { .97f, .64f, .80f, .28f, .38f, 0 } },
        };
        static float[] Join(float[] a, params float[] b) { var r = new float[a.Length + b.Length]; a.CopyTo(r, 0); b.CopyTo(r, a.Length); return r; }

        static readonly Dictionary<char, float[][]> Letters = new Dictionary<char, float[][]>
        {
            { 'k', new[] { new float[] { 0, 1, 0, 0 }, new float[] { .9f, .65f, 0, .28f }, new float[] { .35f, .42f, 1, 0 } } }, { 'm', new[] { new float[] { 0, 0, 0, .65f, 1, .65f, 1, 0 }, new float[] { .5f, .65f, .5f, 0 } } },
            { '/', new[] { new float[] { .1f, -.1f, .9f, 1 } } }, { 'h', new[] { new float[] { 0, 1, 0, 0 }, new float[] { 0, .62f, 1, .62f, 1, 0 } } }, { 'x', new[] { new float[] { 0, 0, 1, .65f }, new float[] { 0, .65f, 1, 0 } } },
            { 'r', new[] { new float[] { .2f, 0, .2f, .65f, .9f, .65f } } }, { 'i', new[] { new float[] { .5f, 0, .5f, .65f }, new float[] { .5f, .88f, .5f, .95f } } }, { 'n', new[] { new float[] { 0, 0, 0, .65f, 1, .65f, 1, 0 } } },
            { 'C', new[] { new float[] { 1, 1, 0, 1, 0, 0, 1, 0 } } }, { 'H', new[] { new float[] { 0, 0, 0, 1 }, new float[] { 1, 0, 1, 1 }, new float[] { 0, .5f, 1, .5f } } },
            { 'E', new[] { new float[] { 1, 1, 0, 1, 0, 0, 1, 0 }, new float[] { 0, .5f, .8f, .5f } } }, { 'F', new[] { new float[] { 1, 1, 0, 1, 0, 0 }, new float[] { 0, .5f, .8f, .5f } } },
        };

        static void Text(ShapeSink s, Material m, string t, Vector3 mid, float h)
        {
            float w = h * 0.54f, gap = h * 0.32f, x = -(t.Length * w + (t.Length - 1) * gap) * 0.5f;
            foreach (char c in t) { s.Strokes(m, c >= '0' && c <= '9' ? Figures[c - '0'] : Letters[c], mid + new Vector3(x, -h * 0.5f, 0f), w, h, h * 0.15f); x += w + gap; }
        }

        static float[] Ring(float x, float y, float r, float from, float to) { return Oval(x, y, r, r, from, to); }
        static float[] Oval(float x, float y, float rx, float ry, float from, float to)
        {
            int n = Mathf.Max(4, Mathf.RoundToInt(Mathf.Abs(to - from) / 18f)); var p = new float[n * 2 + 2];
            for (int i = 0; i <= n; i++) { float a = Mathf.Lerp(from, to, i / (float)n) * Mathf.Deg2Rad; p[i * 2] = x + Mathf.Cos(a) * rx; p[i * 2 + 1] = y + Mathf.Sin(a) * ry; }
            return p;
        }

        Transform Needle(Transform dial, float r, float w, float hubR)
        {
            var hub = new ShapeSink(); hub.Turned(Mat(Leather, false, 0.25f, Grain.Leather), new[] { hubR, 0f, hubR * 0.9f, -0.004f, 0f, -0.005f }); hub.Flush(dial);
            var t = Child("needle", dial, new Vector3(0f, 0f, -0.0015f), Quaternion.identity);
            var s = new ShapeSink(); Material m = Mat(NeedleCol, true);
            // Tapered: broad at the hub, fine at the tip.
            for (int i = 0; i < 4; i++) s.Box(m, new Vector3(0f, r * (0.10f + i * 0.20f), 0f), new Vector3(w * (1.15f - i * 0.22f), r * 0.205f, 0.0010f));
            s.Flush(t);
            return t;
        }

        /// <summary>A sign lit from behind, w x h with its middle at mid.</summary>
        static GameObject Icon(Transform parent, Material m, Vector3 mid, float w, float h, float line, params float[][] shape)
        {
            var t = Child("lamp", parent, mid, Quaternion.identity);
            var s = new ShapeSink(); s.Strokes(m, shape, new Vector3(-w * 0.5f, -h * 0.5f, 0f), w, h, line); s.Flush(t);
            return t.gameObject;
        }

        static Renderer Arrow(Transform parent, Material m, Vector3 mid, float side)
        {
            // Filled by drawing its lines close together.
            var lines = new List<float[]>(); for (int i = -2; i <= 2; i++) lines.Add(new float[] { side * -0.9f, i * 0.11f, side * 0.2f, i * 0.11f });
            for (int i = 0; i <= 14; i++) { float k = i / 14f; lines.Add(new float[] { side * Mathf.Lerp(0.1f, 0.9f, k), -(1f - k) * 0.85f, side * Mathf.Lerp(0.1f, 0.9f, k), (1f - k) * 0.85f }); }
            var t = Child("blinker lamp", parent, mid, Quaternion.identity);
            var s = new ShapeSink(); s.Strokes(m, lines.ToArray(), Vector3.zero, 0.0085f, 0.0075f, 0.0010f); s.Flush(t);
            return t.GetComponentInChildren<Renderer>();
        }

        static MeshFilter Glyph(Transform parent, Material m, Vector3 mid, float size)
        {
            var t = Child("figure", parent, mid, Quaternion.identity); t.localScale = new Vector3(size, size, 1f);
            var f = t.gameObject.AddComponent<MeshFilter>(); var r = t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return f;
        }
    }
}
