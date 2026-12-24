// The dials and warning lamps in front of the driver (Kirill, 2026-12-23: "the gauges like much more realistic, so the
// learners won't have any questions about how a car actually works from inside"): a speedometer with the limit in force
// marked on it, a rev counter with its red zone, coolant temperature and fuel, the figure, the gear, and the lamps.
//
// The speedometer is the on-screen one (Speedometer.cs) built into the car (Kirill, 2026-12-24: "duplicate this speedometer"):
// the same scale, colours, needle, figures and limit sign, each part as big for its dial. Change one and change the other. The
// rev counter is made as its twin, with the gear where the speed stands and a band of light that follows the needle.
//
// Where each reading comes from. The speed, the limit, the blinkers, the headlamps and D or R are the simulation's own.
// Revs, gear number, temperature and fuel are worked out by Engine.cs, which is calculated from the speed and the
// accelerator: the simulation has no engine. Until the learner has pressed the start button everything is dark, and the
// gear reads P until D is chosen (TrackRunner.StartCar.cs). The red and yellow warning lamps light for a moment when the car is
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
        static readonly Color Face = Color.Lerp(GameUI.Bg, GameUI.Card, 0.2f);   // the on-screen dial's; its other colours are GameUI's own
        // ---- END LOOK

        const float DialR = 0.070f, DialX = 0.098f, SmallR = 0.0165f, LampCheckS = 2.4f, MaxRpm = 7000f;
        static readonly Vector3 ClusterAt = new Vector3(-0.37f, 0.951f, 1.80f); static readonly Quaternion ClusterTip = Quaternion.Euler(14f, 0f, 0f);   // tipped back towards the driver's eyes

        // One engine as long as the game runs: started again for the next lesson it is still warm.
        static readonly Engine engine = new Engine();
        Transform speedNeedle, revNeedle, tempNeedle, fuelNeedle, limitMark, figures;
        Renderer blinkL, blinkR; readonly List<Renderer> figureInks = new List<Renderer>(); Renderer speedInk, revInk; Mesh sweep; int[] sweepAll; int sweepShown = -1;
        MeshFilter[] digits; MeshFilter gearNo; GameObject gearP, gearD, gearR, headlamp, asleep;
        readonly List<GameObject> checkLamps = new List<GameObject>(), engineLamps = new List<GameObject>();
        static Mesh[] digitMesh;
        int shownKmh = -1; double lastTime = -1; float shownRpm, rpmSpeed;

        /// <summary>The engine is off, or the next lesson is being made: black dials and a black screen, whatever they showed last.</summary>
        void Sleep()
        {
            On(asleep, true); On(limitSign, false); On(blinkL, false); On(blinkR, false); On(headlamp, false);
            if (mapMaterial != null) { Vector4 v = mapMaterial.GetVector("_Scale"); v.w = 0f; mapMaterial.SetVector("_Scale", v); }
        }

        void Gauges(Indicator ind, bool reverse)
        {
            var sim = Runner.Sim; var ego = sim.Ego; double t = Runner.EngineSeconds;
            bool lit = t >= 0, drive = Runner.CarStep == CarStartStep.Drive;   // lit: the start button has been pressed
            double gas = Runner.Controls == null || sim.Braking != BrakeReason.None ? 0 : Runner.Controls.Current.Throttle;
            if (!lit) { engine.Start(); lastTime = -1; shownRpm = rpmSpeed = 0f; }
            else
            {
                if (lastTime < 0 || t < lastTime) { lastTime = 0; engine.Start(); }        // the start button is pressed
                if (t - lastTime > 1.5) { engine.Settle(ego.Speed, gas, reverse, t - lastTime); shownRpm = (float)engine.Rpm; }   // nobody was looking for a while
                else engine.Step(ego.Speed, gas, reverse, t - lastTime);
                lastTime = t;
            }

            if (lit) On(asleep, false); else Sleep();

            // The same eased speed as the on-screen dial, so the two never disagree.
            float kmh = Speedometer.HasShown ? Speedometer.ShownKmh : Mathf.Abs((float)ego.Speed) * 3.6f;
            int whole = Speedometer.HasShown ? Speedometer.ShownFigure : Mathf.RoundToInt(kmh);
            shownRpm = Mathf.SmoothDamp(shownRpm, (float)engine.Rpm, ref rpmSpeed, 0.05f);   // the simulation steps less often than the picture
            Turn(speedNeedle, DialDeg(kmh / MaxKmh)); Turn(revNeedle, DialDeg(shownRpm / MaxRpm));
            // Cold is at the left end, normal in the middle, too hot at the right end.
            Turn(tempNeedle, SmallDeg(lit ? Mathf.InverseLerp(50f, 130f, (float)engine.TempC) : 0f)); Turn(fuelNeedle, SmallDeg(lit ? (float)(engine.FuelL / Engine.TankL) : 0f));

            double limit, over; bool hasLimit = sim.Track.SpeedLimitAt(ego.Pos, out limit, out over);
            On(limitMark, lit && hasLimit && limit <= MaxKmh); if (hasLimit) Turn(limitMark, DialDeg((float)limit / MaxKmh));
            ShowLimit(lit && hasLimit ? (int)limit : 0); On(figures, lit);
            // Yellow above the limit, red where the simulation starts counting it as a fault: as the on-screen dial.
            Color state = !hasLimit || whole <= limit + 0.5 ? GameUI.Ink : whole <= limit + over ? GameUI.Yellow : GameUI.Bad;
            Ink(figureInks, Mat(state, true)); Ink(speedInk, Mat(state == GameUI.Ink ? GameUI.Accent : state, true));
            Ink(revInk, Mat(shownRpm < Engine.RedRpm ? GameUI.Accent : GameUI.Bad, true)); Sweep(shownRpm / MaxRpm);
            if (whole != shownKmh) { shownKmh = whole; Figure(digits, whole); figures.localPosition = new Vector3((whole >= 100 ? 0f : whole >= 10 ? -0.5f : -1f) * FigureStep, 0f, 0f); }

            bool flash = Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f;   // in step with the on-screen blinkers
            On(blinkL, lit && ind == Indicator.Left && flash); On(blinkR, lit && ind == Indicator.Right && flash);
            On(headlamp, lit && (Runner.Controls != null ? Runner.Controls.LightsOn : LookDirector.IsEvening));                // when the car's headlamps are lit
            On(gearP, lit && !drive); On(gearD, drive && !reverse); On(gearR, drive && reverse); On(gearNo, drive && !reverse); gearNo.sharedMesh = digitMesh[engine.Gear];
            bool check = lit && t < LampCheckS;
            foreach (var l in checkLamps) On(l, check);
            foreach (var l in engineLamps) On(l, lit && !engine.Running);    // oil pressure and charging come with the engine
        }

        GameObject limitSign; MeshFilter[] limitDigits; int shownLimit = -1;

        /// <summary>The limit in force, as the Swedish C31 sign: yellow, red ring, black figures. As the on-screen dial's.</summary>
        void LimitSign(Transform parent, Vector3 at)
        {
            const float R = 0.0235f; Transform sign = Child("limit sign", parent, at, Quaternion.identity); limitSign = sign.gameObject;
            var s = new ShapeSink();
            s.Turned(Mat(new Color(0.85f, 0.85f, 0.85f), true), new[] { R, 0f, R * 0.94f, 0f }, 48);
            s.Turned(Mat(new Color(0.84f, 0f, 0.11f), true), new[] { R * 0.94f, 0f, R * 0.80f, 0f }, 48); s.Turned(Mat(new Color(0.98f, 0.80f, 0.10f), true), new[] { R * 0.80f, 0f, 0f, 0f }, 48);
            s.Flush(sign);
            limitDigits = new MeshFilter[3]; Material black = Mat(new Color(0.07f, 0.07f, 0.08f), true);
            for (int i = 0; i < 3; i++) limitDigits[i] = Glyph(sign, black, Vector3.zero, 1f);
            limitSign.SetActive(false);
        }

        void ShowLimit(int kmh)
        {
            On(limitSign, kmh > 0);
            if (kmh == shownLimit || kmh <= 0) return;
            shownLimit = kmh; Figure(limitDigits, kmh);
            float size = kmh >= 100 ? 0.58f : 0.76f, step = FigureStep * size, shift = kmh >= 100 ? 0f : kmh >= 10 ? -0.5f : -1f;
            for (int i = 0; i < 3; i++) { limitDigits[i].transform.localPosition = new Vector3((i - 1 + shift) * step, 0f, -0.0014f); limitDigits[i].transform.localScale = new Vector3(size, size, 1f); }
        }

        static void Turn(Transform t, float deg) { t.localRotation = Quaternion.Euler(0f, 0f, deg); }
        static void On(GameObject g, bool on) { if (g.activeSelf != on) g.SetActive(on); }
        static void On(Component c, bool on) { On(c.gameObject, on); }
        static void Ink(List<Renderer> all, Material m) { foreach (var r in all) Ink(r, m); }
        static void Ink(Renderer r, Material m) { if (r.sharedMaterial != m) r.sharedMaterial = m; }
        /// <summary>A whole number in up to three figures, the last one always in the last place.</summary>
        static void Figure(MeshFilter[] at, int n)
        {
            at[0].sharedMesh = n >= 100 ? digitMesh[n / 100 % 10] : null; at[1].sharedMesh = n >= 10 ? digitMesh[n / 10 % 10] : null; at[2].sharedMesh = digitMesh[n % 10];
        }

        /// <summary>A dial's needle angle for 0..1 of its scale: from lower left, over the top, to lower right.</summary>
        static float DialDeg(float k) { return Mathf.Lerp(135f, -135f, Mathf.Clamp01(k)); }
        static float SmallDeg(float k) { return Mathf.Lerp(62f, -62f, Mathf.Clamp01(k)); }
        static Vector3 Out(float deg) { float a = deg * Mathf.Deg2Rad; return new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0f); }

        // ---- building it

        const float FigureW = 0.0118f, FigureH = 0.0205f, FigureStep = 0.0166f, FigureY = -0.35f * DialR, UnitY = -0.66f * DialR, FigureLine = 0.0036f, BandR = 0.957f, BandW = 0.050f * DialR;

        void Cluster(ShapeSink s)
        {
            Material top = Mat(SoftTop, false, 0.06f, Grain.Leather), gloss = Mat(GlossBlack, false, 0.3f), print = Mat(Print, true), dim = Mat(PrintSoft, true), red = Mat(WarnRed, true);
            Vector3 at = ClusterAt; Quaternion tip = ClusterTip;
            // The hood: an arch over the dials.
            var arch = new List<Vector3>();
            for (int i = 0; i <= 18; i++) { float a = Mathf.PI * i / 18f; arch.Add(new Vector3(-0.37f + Mathf.Cos(a) * 0.200f, 0.905f + Mathf.Pow(Mathf.Max(0f, Mathf.Sin(a)), 0.42f) * 0.160f, 0f)); }
            for (int i = 0; i < 18; i++)
            {
                Vector3 a = arch[i], b = arch[i + 1]; float yaw = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
                s.Place((a + b) * 0.5f + new Vector3(0f, 0f, 1.845f), Quaternion.Euler(0f, 0f, yaw));
                s.Round(top, Vector3.zero, new Vector3(Vector3.Distance(a, b) + 0.012f, 0.014f, 0.16f), 0.005f);
            }
            s.Place(at, tip); s.Round(gloss, new Vector3(0f, 0f, 0.012f), new Vector3(0.374f, 0.168f, 0.012f), 0.005f);

            // Left: speed. Right: revs in thousands. Both as the on-screen dial: long marks with short ones between, figures inside.
            Material ink = Mat(GameUI.Ink, true), muted = Mat(GameUI.Muted, true), bad = Mat(GameUI.Bad, true), line = Mat(GameUI.Line, true);
            Transform speed = Dial(s, -DialX), revs = Dial(s, DialX);
            int marks = Mathf.RoundToInt(MaxKmh / 5f);
            for (int k = 0; k <= marks; k++) Mark(s, k % 2 == 0 ? ink : muted, DialDeg(k / (float)marks), k % 2 == 0);
            for (int k = 0; k <= marks; k += 4) Text(s, muted, (k * 5).ToString(System.Globalization.CultureInfo.InvariantCulture), Out(DialDeg(k / (float)marks)) * (DialR * 0.61f), 0.0078f);
            Text(s, muted, "km/h", new Vector3(0f, UnitY, 0f), 0.0078f);
            s.Place(at + tip * new Vector3(DialX, 0f, 0f), tip);
            float redAt = (float)Engine.RedRpm / MaxRpm;
            for (int k = 0; k <= 28; k++) if (k % 2 == 0) Mark(s, k >= 24 ? bad : k % 4 == 0 ? ink : muted, DialDeg(k / 28f), k % 4 == 0);
            Bow(s, line, Vector3.zero, DialR * BandR, DialDeg(0f), DialDeg(redAt), BandW); Bow(s, bad, Vector3.zero, DialR * BandR, DialDeg(redAt), DialDeg(1f), BandW);
            for (int k = 0; k <= 7; k++) Text(s, k >= 6 ? bad : ink, k.ToString(System.Globalization.CultureInfo.InvariantCulture), Out(DialDeg(k / 7f)) * (DialR * 0.60f), 0.0112f);
            Text(s, muted, "x1000", new Vector3(0f, UnitY, 0f), 0.0066f); Text(s, muted, "r/min", new Vector3(0f, UnitY - 0.0098f, 0f), 0.0066f);
            s.Place(Vector3.zero);

            limitMark = Child("limit", speed, new Vector3(0f, 0f, 0.0008f), Quaternion.identity);
            var one = new ShapeSink(); one.Box(bad, new Vector3(0f, DialR * 0.87f, 0f), new Vector3(DialR * 0.07f, DialR * 0.20f, 0.0008f)); one.Flush(limitMark);
            speedNeedle = BigNeedle(speed, out speedInk); revNeedle = BigNeedle(revs, out revInk);
            MakeSweep(revs);

            // The figures, and between the dials the limit sign, the small gauges and the lamps.
            if (digitMesh == null || digitMesh[0] == null)
            {
                digitMesh = new Mesh[10];
                for (int i = 0; i < 10; i++)
                {
                    var d = new ShapeSink(); var tmp = Child("digit", root, Vector3.zero, Quaternion.identity);
                    d.Pen(print, Figures[i], new Vector3(-FigureW * 0.5f, -FigureH * 0.5f, 0f), FigureW, FigureH, FigureLine); d.Flush(tmp);
                    digitMesh[i] = tmp.GetComponentInChildren<MeshFilter>().sharedMesh; Destroy(tmp.gameObject);
                }
            }
            Transform mid = Child("figures", root, at + tip * new Vector3(0f, 0f, 0.0030f), tip);
            figures = Child("speed", speed, Vector3.zero, Quaternion.identity);
            digits = new MeshFilter[3];
            for (int i = 0; i < 3; i++) { digits[i] = Glyph(figures, ink, new Vector3((i - 1) * FigureStep, FigureY, 0f), 1f); figureInks.Add(digits[i].GetComponent<Renderer>()); }
            Material green = Mat(LampGreen, true), orange = Mat(BrakeArc, true), yellow = Mat(WarnYellow, true);
            // The gear stands in the rev counter where the speed stands in the speedometer.
            gearP = Icon(revs, ink, new Vector3(0f, FigureY, 0f), FigureW, FigureH, FigureLine, new float[] { 0, 0, 0, 1, .7f, 1, .96f, .88f, .96f, .60f, .7f, .47f, 0, .47f });
            gearD = Icon(revs, ink, new Vector3(-0.0086f, FigureY, 0f), FigureW, FigureH, FigureLine, new float[] { 0, 0, 0, 1, .55f, 1, .86f, .86f, 1, .62f, 1, .38f, .86f, .14f, .55f, 0, 0, 0 });
            gearR = Icon(revs, orange, new Vector3(0f, FigureY, 0f), FigureW, FigureH, FigureLine, new float[] { 0, 0, 0, 1, .7f, 1, .96f, .88f, .96f, .60f, .7f, .47f, 0, .47f }, new float[] { .5f, .47f, 1, 0 });
            gearNo = Glyph(revs, ink, new Vector3(0.0086f, FigureY, 0f), 1f);
            LimitSign(mid, new Vector3(0f, 0.040f, 0f));

            // Under the sign the coolant's temperature and the fuel.
            Vector3 heat = new Vector3(0f, -0.004f, 0f), fuel = new Vector3(0f, -0.037f, 0f);
            s.Place(at + tip * new Vector3(0f, 0f, 0.0045f), tip); Small(s, heat, "C", "H", 0.88f, 1f); Small(s, fuel, "E", "F", 0f, 0.12f);
            s.Pen(dim, new[] { new float[] { .5f, .35f, .5f, 1 }, new float[] { .5f, .95f, .75f, .95f }, new float[] { .5f, .72f, .75f, .72f }, new float[] { 0, .1f, .25f, .2f, .5f, .1f, .75f, .2f, 1, .1f }, new float[] { .38f, .35f, .62f, .35f } }, heat + new Vector3(-0.004f, -0.0125f, 0f), 0.008f, 0.0085f, 0.0010f);   // a thermometer in water
            s.Pen(dim, new[] { new float[] { 0, 0, 0, 1, .6f, 1, .6f, 0, 0, 0 }, new float[] { 0, .55f, .6f, .55f }, new float[] { .6f, .45f, .8f, .45f, .8f, .1f, 1, .1f, 1, .75f, .8f, .95f } }, fuel + new Vector3(-0.0035f, -0.0125f, 0f), 0.007f, 0.0075f, 0.0009f);   // a petrol pump
            s.Place(Vector3.zero);
            tempNeedle = Needle(Child("temperature", mid, heat + new Vector3(0f, 0f, -0.0012f), Quaternion.identity), SmallR * 1.02f, 0.0016f, 0.0030f); fuelNeedle = Needle(Child("fuel", mid, fuel + new Vector3(0f, 0f, -0.0012f), Quaternion.identity), SmallR * 1.02f, 0.0016f, 0.0030f);

            // Black glass over the dials while the engine is off, as when a car's display is dark.
            asleep = Child("asleep", root, at + tip * new Vector3(0f, 0f, -0.0095f), tip).gameObject;
            var dark = new ShapeSink();
            for (int side = -1; side <= 1; side += 2) { dark.Place(new Vector3(side * DialX, 0f, 0f)); dark.Turned(gloss, new[] { DialR * 1.01f, 0f, 0f, 0f }, 96); }
            dark.Place(Vector3.zero); dark.Round(gloss, new Vector3(0f, -0.022f, 0f), new Vector3(0.044f, 0.078f, 0.001f), 0.0004f);
            dark.Flush(asleep.transform);

            // Above the sign the blinkers and the dipped headlamps. The lamps a car tests when it starts are in the dials, where
            // nothing is to be seen once they are out.
            float y1 = 0.069f, y2 = 0.026f; const float L = 0.0135f, W = 0.0013f, X = 0.0185f;
            blinkL = Arrow(mid, green, new Vector3(-0.029f, y1, 0f), -1f); blinkR = Arrow(mid, green, new Vector3(0.029f, y1, 0f), 1f);
            headlamp = Icon(mid, green, new Vector3(-0.047f, y1, 0f), L * 1.1f, L * 0.8f, W, new float[] { .45f, 0, .45f, 1, .75f, .95f, .98f, .65f, .98f, .35f, .75f, .05f, .45f, 0 }, new float[] { .33f, .9f, 0, .75f }, new float[] { .33f, .63f, 0, .48f }, new float[] { .33f, .37f, 0, .22f }, new float[] { .33f, .1f, 0, -.05f });
            // Oil pressure: a can with a drop. Charging: a battery with its plus and minus.
            engineLamps.Add(Icon(revs, red, new Vector3(-X, y2, 0f), L * 1.2f, L * 0.7f, W, new float[] { .12f, .1f, .12f, .6f, .55f, .6f, .68f, .42f, .98f, .75f, .72f, .1f, .12f, .1f }, new float[] { .12f, .5f, 0, .6f, 0, .8f }, new float[] { .35f, .6f, .35f, .85f }, new float[] { .22f, .87f, .48f, .87f }, new float[] { 1f, .42f, 1f, .25f }));
            engineLamps.Add(Icon(revs, red, new Vector3(X, y2, 0f), L * 1.1f, L * 0.75f, W, new float[] { 0, 0, 0, .8f, 1, .8f, 1, 0, 0, 0 }, new float[] { .15f, .95f, .32f, .95f }, new float[] { .68f, .95f, .85f, .95f }, new float[] { .15f, .42f, .38f, .42f }, new float[] { .62f, .42f, .85f, .42f }, new float[] { .735f, .25f, .735f, .59f }));
            // The engine itself, the brakes, ABS and the seat belt.
            checkLamps.Add(Icon(revs, yellow, new Vector3(0f, y2, 0f), L * 1.2f, L * 0.85f, W, new float[] { .2f, .2f, .2f, .7f, .4f, .7f, .5f, .8f, .75f, .8f, .75f, .6f, .88f, .6f, .88f, .75f, 1, .75f, 1, .15f, .88f, .15f, .88f, .3f, .75f, .3f, .65f, 0, .4f, 0, .3f, .2f, .2f, .2f }, new float[] { .35f, .98f, .7f, .98f }, new float[] { .53f, .8f, .53f, .98f }, new float[] { 0, .2f, 0, .7f }, new float[] { 0, .45f, .2f, .45f }));
            var ring = Ring(.5f, .5f, .36f, 0f, 360f); var l = Ring(.5f, .5f, .54f, 120f, 240f); var r = Ring(.5f, .5f, .54f, -60f, 60f);
            checkLamps.Add(Icon(speed, red, new Vector3(-X, y2, 0f), L, L, W, ring, l, r, new float[] { .5f, .70f, .5f, .45f }, new float[] { .5f, .33f, .5f, .29f }));
            checkLamps.Add(Icon(speed, yellow, new Vector3(0f, y2, 0f), L, L, W * 0.85f, ring, l, r, new float[] { .24f, .38f, .31f, .62f, .38f, .38f }, new float[] { .26f, .46f, .36f, .46f }, new float[] { .44f, .38f, .44f, .62f, .55f, .58f, .44f, .5f, .56f, .44f, .44f, .38f }, new float[] { .73f, .60f, .63f, .60f, .63f, .5f, .73f, .5f, .73f, .4f, .62f, .4f }));
            checkLamps.Add(Icon(speed, red, new Vector3(X, y2, 0f), L * 0.9f, L, W, Ring(.5f, .84f, .15f, 0f, 360f), new float[] { .2f, 0, .2f, .45f, .35f, .6f, .65f, .6f, .8f, .45f, .8f, 0 }, new float[] { .32f, .55f, .8f, .05f }));
        }

        /// <summary>A dial's rim and face, x beside the middle of the cluster. Leaves the sink placed on the face.</summary>
        Transform Dial(ShapeSink s, float x)
        {
            Material satin = Mat(Satin, false, 0.55f, Grain.Brushed); const float R = DialR;
            Vector3 at = ClusterAt + ClusterTip * new Vector3(x, 0f, 0f);
            s.Place(at, ClusterTip);
            s.Turned(satin, new[] { R * 1.08f, 0.004f, R * 1.08f, -0.004f, R * 1.04f, -0.006f, R * 1.015f, -0.001f }, 120);
            s.Turned(Mat(GameUI.LineStrong, true), new[] { R * 1.02f, 0.0016f, R * 0.985f, 0.0016f }, 120); s.Turned(Mat(Face, true), new[] { R * 0.99f, 0.002f, 0f, 0.002f }, 120);
            if (x > 0f) s.Place(ClusterAt + ClusterTip * new Vector3(-x, 0f, 0f), ClusterTip);   // the speed's scale is drawn first
            return Child("dial", root, at + ClusterTip * new Vector3(0f, 0f, -0.004f), ClusterTip);
        }

        /// <summary>One line of a dial's scale, as Speedometer.Face draws them.</summary>
        static void Mark(ShapeSink s, Material m, float deg, bool major)
        {
            Vector3 d = Out(deg) * DialR; s.Taper(m, d * (major ? 0.77f : 0.84f), d * 0.93f, DialR * (major ? 0.044f : 0.026f), DialR * (major ? 0.044f : 0.026f));
        }

        /// <summary>The on-screen dial's needle and hub: tapered to a point, lit in the colour of how the speed is.</summary>
        Transform BigNeedle(Transform dial, out Renderer ink)
        {
            var t = Child("needle", dial, new Vector3(0f, 0f, -0.0010f), Quaternion.identity);
            var s = new ShapeSink(); s.Taper(Mat(GameUI.Accent, true), new Vector3(0f, -DialR * 0.08f, 0f), new Vector3(0f, DialR * 0.86f, 0f), DialR * 0.09f, DialR * 0.014f); s.Flush(t);
            ink = t.GetComponentInChildren<Renderer>();
            s.Turned(Mat(GameUI.Card, true), new[] { DialR * 0.12f, -0.0026f, 0f, -0.0032f }, 48); s.Flush(dial);
            return t;
        }

        /// <summary>The light that follows the rev needle along the edge: one mesh, of which only the part up to the needle is drawn.</summary>
        void MakeSweep(Transform dial)
        {
            const int N = 140; var v = new Vector3[N * 2 + 2]; var n = new Vector3[v.Length]; sweepAll = new int[N * 6];
            for (int i = 0; i <= N; i++)
            {
                Vector3 d = Out(DialDeg(i / (float)N)) * DialR; v[i * 2] = d * BandR - d.normalized * (BandW * 0.5f); v[i * 2 + 1] = d * BandR + d.normalized * (BandW * 0.5f); n[i * 2] = n[i * 2 + 1] = Vector3.back;
                if (i < N) { int a = i * 2; new[] { a, a + 1, a + 3, a, a + 3, a + 2 }.CopyTo(sweepAll, i * 6); }
            }
            sweep = new Mesh { name = "rev band", hideFlags = HideFlags.DontSave }; sweep.MarkDynamic(); sweep.vertices = v; sweep.normals = n; sweep.triangles = sweepAll; sweep.RecalculateBounds();
            var t = Child("band", dial, new Vector3(0f, 0f, 0.0018f), Quaternion.identity); t.gameObject.AddComponent<MeshFilter>().sharedMesh = sweep;
            var r = t.gameObject.AddComponent<MeshRenderer>(); r.sharedMaterial = Mat(GameUI.Accent, true); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            sweepShown = -1;
        }

        void Sweep(float k)
        {
            int n = Mathf.RoundToInt(Mathf.Clamp01(k) * sweepAll.Length / 6); if (n == sweepShown) return;
            sweepShown = n; sweep.SetTriangles(sweepAll, 0, n * 6, 0, false);
        }

        /// <summary>A band along part of a circle, between two needle angles.</summary>
        static void Bow(ShapeSink s, Material m, Vector3 mid, float r, float from, float to, float w)
        {
            int N = Mathf.Max(8, Mathf.CeilToInt(Mathf.Abs(to - from) / 3f));
            for (int i = 0; i < N; i++)
            {
                Vector3 a = mid + Out(Mathf.Lerp(from, to, i / (float)N)) * r, b = mid + Out(Mathf.Lerp(from, to, (i + 1f) / N)) * r, da = (a - mid).normalized * (w * 0.5f), db = (b - mid).normalized * (w * 0.5f);
                s.Flat(m, a - da, a + da, b + db, b - db);
            }
        }

        /// <summary>A small gauge: a scale over the top with a letter at each end, and a red part.</summary>
        static void Small(ShapeSink s, Vector3 mid, string left, string right, float redFrom, float redTo)
        {
            Material print = Mat(Print, true), red = Mat(WarnRed, true);
            Bow(s, Mat(PrintSoft, true), mid, SmallR, SmallDeg(0f), SmallDeg(1f), 0.0008f);
            Bow(s, red, mid, SmallR, SmallDeg(redFrom), SmallDeg(redTo), 0.0020f);
            for (int k = 0; k <= 4; k++) { Vector3 d = Out(SmallDeg(k / 4f)), a = mid + d * SmallR * (k % 2 == 0 ? 0.78f : 0.86f), b = mid + d * SmallR; s.Pen(print, new[] { new[] { a.x, a.y, b.x, b.y } }, Vector3.zero, 1f, 1f, 0.0010f); }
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
            { 'k', new[] { new float[] { 0, 1, 0, 0 }, new float[] { .9f, .65f, 0, .28f }, new float[] { .35f, .42f, 1, 0 } } }, { 'm', new[] { new float[] { -.05f, .65f, -.05f, 0 }, Join(Oval(.225f, .45f, .275f, .20f, 180f, 0f), .5f, 0), Join(Oval(.775f, .45f, .275f, .20f, 180f, 0f), 1.05f, 0) } },
            { '/', new[] { new float[] { .1f, -.1f, .9f, 1 } } }, { 'h', new[] { new float[] { 0, 1, 0, 0 }, Join(Oval(.5f, .40f, .5f, .25f, 180f, 0f), 1, 0) } }, { 'x', new[] { new float[] { 0, 0, 1, .65f }, new float[] { 0, .65f, 1, 0 } } },
            { 'r', new[] { new float[] { .2f, 0, .2f, .65f }, Oval(.72f, .38f, .52f, .27f, 180f, 75f) } }, { 'i', new[] { new float[] { .5f, 0, .5f, .65f }, new float[] { .5f, .88f, .5f, .95f } } }, { 'n', new[] { new float[] { 0, 0, 0, .65f }, Join(Oval(.5f, .40f, .5f, .25f, 180f, 0f), 1, 0) } },
            { 'C', new[] { Oval(.55f, .5f, .55f, .5f, 48f, 312f) } }, { 'H', new[] { new float[] { 0, 0, 0, 1 }, new float[] { 1, 0, 1, 1 }, new float[] { 0, .5f, 1, .5f } } },
            { 'E', new[] { new float[] { 1, 1, 0, 1, 0, 0, 1, 0 }, new float[] { 0, .5f, .8f, .5f } } }, { 'F', new[] { new float[] { 1, 1, 0, 1, 0, 0 }, new float[] { 0, .5f, .8f, .5f } } },
        };

        static void Text(ShapeSink s, Material m, string t, Vector3 mid, float h)
        {
            float w = h * 0.54f, gap = h * 0.32f, x = -(t.Length * w + (t.Length - 1) * gap) * 0.5f;
            foreach (char c in t) { s.Pen(m, c >= '0' && c <= '9' ? Figures[c - '0'] : Letters[c], mid + new Vector3(x, -h * 0.5f, 0f), w, h, h * 0.15f); x += w + gap; }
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
            var s = new ShapeSink(); s.Pen(m, shape, new Vector3(-w * 0.5f, -h * 0.5f, 0f), w, h, line); s.Flush(t);
            return t.gameObject;
        }

        static Renderer Arrow(Transform parent, Material m, Vector3 mid, float side)
        {
            var t = Child("blinker lamp", parent, mid, Quaternion.identity); var s = new ShapeSink();
            s.Taper(m, new Vector3(side * 0.0008f, 0f, 0f), new Vector3(side * 0.0080f, 0f, 0f), 0.0135f, 0f); s.Taper(m, new Vector3(side * -0.0078f, 0f, 0f), new Vector3(side * 0.0010f, 0f, 0f), 0.0044f, 0.0044f); s.Flush(t);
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
