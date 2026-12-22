// What you see from the driver's seat (Kirill, 2026-12-13): dashboard, a steering wheel that turns with the
// steering, a dial whose needle shows the speed, A-pillars, roof lining, door tops, mirror, and the bonnet in the
// car's own paint. Built in code (ShapeSink), no assets, like the rest of the car. Much more detailed since 2026-12-22
// (Kirill): shaped dashboard with stitching, vents, centre screen, console, doors, seats, and a cluster whose every
// light and needle shows something real - speed, how hard the car accelerates or brakes, blinkers, and D or R.
//
// While it shows, the car's outside body still casts its shadow but is not drawn: from inside, its panels would
// only get in the way. Visual only - the wheel and needle read the simulation, nothing here feeds it.
//
// Positions are in the car's frame: rear axle at the origin, +z forward, -x left (Swedish cars are left-hand
// drive), y up from the road. The driver's eyes are ChaseCamera.EyeLocal (-0.37, 1.17, 1.15).
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace DriveSim.Game
{
    public sealed class DriverCockpit : MonoBehaviour
    {
        public TrackRunner Runner;
        [Tooltip("Steering wheel turns per road-wheel turn. Around 15 in a small car.")]
        public float SteeringRatio = 15f;
        [Tooltip("The dial's scale, as the on-screen speedometer's.")]
        public float MaxKmh = 140f;   // the same scale as the on-screen speedometer

        [Tooltip("Full scale of the right-hand dial, in m/s2: accelerating to the right, braking to the left.")]
        public float MaxAccel = 6f;

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color SoftTop = new Color(0.075f, 0.085f, 0.10f), Panel = new Color(0.15f, 0.17f, 0.20f), Dark = new Color(0.05f, 0.055f, 0.065f);
        static readonly Color Lining = new Color(0.66f, 0.68f, 0.70f), Seat = new Color(0.30f, 0.32f, 0.35f), SeatSide = new Color(0.16f, 0.175f, 0.20f);
        static readonly Color Leather = new Color(0.085f, 0.09f, 0.10f), Stitch = new Color(0.55f, 0.60f, 0.66f), Carpet = new Color(0.10f, 0.105f, 0.115f);
        static readonly Color GlossBlack = new Color(0.02f, 0.022f, 0.028f), Satin = VisualLook.Alloy, MirrorGlass = new Color(0.40f, 0.50f, 0.62f);
        static readonly Color NeedleCol = new Color(1f, 0.36f, 0.20f), Print = new Color(0.90f, 0.93f, 0.96f), PrintDim = new Color(0.42f, 0.47f, 0.53f);
        static readonly Color Tile = new Color(0.10f, 0.16f, 0.23f), TileInk = new Color(0.45f, 0.72f, 0.95f);
        static readonly Color LampGreen = new Color(0.15f, 0.90f, 0.35f), LampOff = new Color(0.07f, 0.12f, 0.09f), BrakeArc = new Color(0.95f, 0.55f, 0.15f);
        // ---- END LOOK

        Transform root, wheelSpin, needlePivot, powerPivot, stalk;
        Renderer blinkL, blinkR; MeshFilter[] digits; GameObject gearD, gearR;
        static Mesh[] digitMesh;
        float accel, lastSpeed; int shownKmh = -1; double lastTime = -1;
        Color paint = VisualLook.LearnerPaint;
        readonly Dictionary<Renderer, ShadowCastingMode> hidden = new Dictionary<Renderer, ShadowCastingMode>();
        bool shown;

        public void Show(bool on)
        {
            if (on && root == null) Build();
            if (root != null) root.gameObject.SetActive(on);
            if (on == shown) return;
            shown = on;
            if (on)
            {
                hidden.Clear();
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    if (root != null && r.transform.IsChildOf(root)) continue;
                    hidden[r] = r.shadowCastingMode;
                    r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;   // its shadow stays on the road
                }
            }
            else
            {
                foreach (var kv in hidden) if (kv.Key != null) kv.Key.shadowCastingMode = kv.Value;
                hidden.Clear();
            }
        }

        void Update()
        {
            if (!shown || Runner == null || Runner.Sim == null) return;
            var ego = Runner.Sim.Ego;
            // Sim: positive steer is to the left. Seen from the seat, a left turn of the wheel is counter-clockwise.
            if (wheelSpin != null) wheelSpin.localRotation = Quaternion.Euler(0f, 0f, (float)(ego.SteerAngle * Mathf.Rad2Deg) * SteeringRatio);
            // The same eased speed as the on-screen dial when that is running, so the two never disagree.
            float kmh = Speedometer.HasShown ? Speedometer.ShownKmh : Mathf.Abs((float)ego.Speed) * 3.6f;
            if (needlePivot != null) needlePivot.localRotation = Quaternion.Euler(0f, 0f, DialDeg(kmh / MaxKmh));

            // How hard it speeds up or slows down, measured from the speed itself.
            double t = Runner.Sim.Time; float speed = Mathf.Abs((float)ego.Speed);
            if (t < lastTime || lastTime < 0) { lastTime = t; lastSpeed = speed; accel = 0f; }
            else if (t - lastTime > 1e-4)
            {
                float dt = (float)(t - lastTime);
                accel = Mathf.Lerp(accel, (speed - lastSpeed) / dt, 1f - Mathf.Exp(-dt / 0.15f));
                lastTime = t; lastSpeed = speed;
            }
            if (powerPivot != null) powerPivot.localRotation = Quaternion.Euler(0f, 0f, DialDeg(0.5f + 0.5f * Mathf.Clamp(accel / MaxAccel, -1f, 1f)));

            int whole = Speedometer.HasShown ? Speedometer.ShownFigure : Mathf.RoundToInt(kmh);
            if (whole != shownKmh && digits != null)
            {
                shownKmh = whole;
                digits[0].sharedMesh = whole >= 100 ? digitMesh[whole / 100 % 10] : null;
                digits[1].sharedMesh = whole >= 10 ? digitMesh[whole / 10 % 10] : null;
                digits[2].sharedMesh = digitMesh[whole % 10];
            }
            Indicator ind = Runner.Controls != null ? Runner.Controls.Indicator : Indicator.Off;
            bool flash = Mathf.Repeat(Time.time * 1.5f, 1f) < 0.5f;   // in step with the on-screen blinkers
            if (blinkL != null) blinkL.sharedMaterial = Mat(ind == Indicator.Left && flash ? LampGreen : LampOff, true);
            if (blinkR != null) blinkR.sharedMaterial = Mat(ind == Indicator.Right && flash ? LampGreen : LampOff, true);
            if (stalk != null) stalk.localRotation = Quaternion.Euler(0f, 0f, ind == Indicator.Left ? 9f : ind == Indicator.Right ? -9f : 0f);
            bool reverse = Runner.Controls != null && Runner.Controls.Reverse;
            if (gearD != null && gearD.activeSelf == reverse) { gearD.SetActive(!reverse); gearR.SetActive(reverse); }
        }

        void OnDestroy()
        {
            if (root != null) foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null && (digitMesh == null || System.Array.IndexOf(digitMesh, mf.sharedMesh) < 0)) Destroy(mf.sharedMesh);
        }

        /// <summary>A dial's needle angle for 0..1 of its scale: from lower left, over the top, to lower right.</summary>
        static float DialDeg(float k) { return Mathf.Lerp(125f, -125f, Mathf.Clamp01(k)); }

        // ---- building it. +z forward, so what faces the driver faces -z.

        void Build()
        {
            var body = GetComponentInChildren<CarBody>();
            if (body != null) paint = body.Paint;
            root = Child("Cockpit", transform, Vector3.zero, Quaternion.identity);
            var s = new ShapeSink();
            Dashboard(s); Centre(s); Doors(s); Roof(s); Seats(s); Outside(s);
            Cluster(s);
            s.Flush(root);
            Steering();
        }

        void Dashboard(ShapeSink s)
        {
            Material top = Mat(SoftTop, false, 0.06f), panel = Mat(Panel, false, 0.18f), satin = Mat(Satin, false, 0.55f), dark = Mat(Dark, false, 0.12f), stitch = Mat(Stitch, false, 0.05f);
            // The soft top: from the windscreen, level, then rolling over to the front edge.
            Vector3 left = new Vector3(-0.84f, 0f, 0f), wide = new Vector3(1.68f, 0f, 0f);
            s.Extrude(top, new[] { new Vector2(2.42f, 0.86f), new Vector2(2.42f, 0.915f), new Vector2(2.20f, 0.945f), new Vector2(1.98f, 0.95f), new Vector2(1.88f, 0.94f),
                new Vector2(1.825f, 0.918f), new Vector2(1.80f, 0.888f), new Vector2(1.805f, 0.868f), new Vector2(1.84f, 0.86f) }, Vector3.forward, Vector3.up, left, wide);
            // A band of satin trim under it, then the lower dash sloping away over the knees.
            s.Round(satin, new Vector3(0f, 0.858f, 1.825f), new Vector3(1.66f, 0.014f, 0.03f), 0.005f);
            s.Extrude(panel, new[] { new Vector2(2.42f, 0.85f), new Vector2(1.83f, 0.85f), new Vector2(1.812f, 0.83f), new Vector2(1.812f, 0.74f), new Vector2(1.83f, 0.68f),
                new Vector2(1.90f, 0.61f), new Vector2(2.05f, 0.56f), new Vector2(2.42f, 0.54f) }, Vector3.forward, Vector3.up, left, wide);
            for (int i = 0; i < 66; i++)   // stitching along the front edge
            {
                float x = -0.80f + i * 0.0246f;
                s.Place(new Vector3(x, 0.9225f, 1.828f), Quaternion.Euler(-28f, 0f, 0f)); s.Box(stitch, Vector3.zero, new Vector3(0.013f, 0.002f, 0.003f));
            }
            s.Place(Vector3.zero);
            for (int i = 0; i < 2; i++) s.Round(dark, new Vector3(i == 0 ? -0.42f : 0.42f, 0.931f, 2.27f), new Vector3(0.62f, 0.006f, 0.035f), 0.002f);   // demister slots
            Vent(s, new Vector3(-0.725f, 0.80f, 1.806f), 0.15f, 0.07f); Vent(s, new Vector3(0.725f, 0.80f, 1.806f), 0.15f, 0.07f);
            // Glovebox on the passenger's side.
            s.Round(dark, new Vector3(0.42f, 0.745f, 1.814f), new Vector3(0.436f, 0.126f, 0.01f), 0.004f);
            s.Round(panel, new Vector3(0.42f, 0.745f, 1.811f), new Vector3(0.43f, 0.12f, 0.016f), 0.006f);
            s.Round(satin, new Vector3(0.42f, 0.787f, 1.80f), new Vector3(0.09f, 0.014f, 0.012f), 0.005f);
            // Light switch and start button by the wheel.
            Knob(s, new Vector3(-0.60f, 0.79f, 1.808f), 0.022f); Knob(s, new Vector3(-0.145f, 0.80f, 1.808f), 0.016f);
            // Pedals and floor.
            s.Place(new Vector3(-0.42f, 0.42f, 2.02f), Quaternion.Euler(-35f, 0f, 0f));
            s.Round(satin, Vector3.zero, new Vector3(0.12f, 0.07f, 0.012f), 0.005f);
            for (int i = -1; i <= 1; i++) s.Box(dark, new Vector3(0f, i * 0.02f, -0.007f), new Vector3(0.10f, 0.008f, 0.004f));
            s.Place(new Vector3(-0.27f, 0.41f, 2.04f), Quaternion.Euler(-35f, 0f, 0f));
            s.Round(satin, Vector3.zero, new Vector3(0.05f, 0.14f, 0.012f), 0.005f);
            for (int i = -2; i <= 2; i++) s.Box(dark, new Vector3(0f, i * 0.024f, -0.007f), new Vector3(0.036f, 0.008f, 0.004f));
            s.Place(Vector3.zero);
            s.Box(Mat(Carpet, false, 0f), new Vector3(0f, 0.30f, 0.95f), new Vector3(1.66f, 0.04f, 2.7f));
            s.Box(Mat(Carpet, false, 0f), new Vector3(0f, 0.45f, 2.30f), new Vector3(1.66f, 0.40f, 0.05f));
        }

        void Vent(ShapeSink s, Vector3 at, float w, float h)
        {
            Material satin = Mat(Satin, false, 0.55f), dark = Mat(Dark, false, 0.12f), gloss = Mat(GlossBlack, false, 0.8f);
            s.Place(at);
            s.Round(satin, new Vector3(0f, 0f, 0.004f), new Vector3(w, h, 0.016f), 0.007f);
            s.Round(dark, new Vector3(0f, 0f, -0.001f), new Vector3(w - 0.012f, h - 0.012f, 0.012f), 0.005f);
            int n = Mathf.Max(3, Mathf.RoundToInt(h / 0.014f));
            for (int i = 0; i < n; i++)
            {
                float y = Mathf.Lerp(-h * 0.5f + 0.014f, h * 0.5f - 0.014f, i / (float)(n - 1));
                s.Place(at + new Vector3(0f, y, -0.008f), Quaternion.Euler(25f, 0f, 0f)); s.Box(gloss, Vector3.zero, new Vector3(w - 0.018f, 0.0025f, 0.012f));
            }
            s.Place(at); s.Round(satin, new Vector3(0f, 0f, -0.015f), new Vector3(0.012f, 0.018f, 0.010f), 0.003f);
            s.Place(Vector3.zero);
        }

        void Knob(ShapeSink s, Vector3 at, float r)
        {
            s.Place(at);
            s.Turned(Mat(Satin, false, 0.55f), new[] { r * 1.18f, 0.002f, r * 1.18f, -0.004f, r * 1.02f, -0.006f });
            s.Turned(Mat(Leather, false, 0.25f), new[] { r, -0.004f, r * 0.94f, -0.020f, r * 0.80f, -0.023f, 0f, -0.023f });
            s.Box(Mat(Print, true), new Vector3(0f, r * 0.6f, -0.0238f), new Vector3(0.0025f, r * 0.5f, 0.001f));
            s.Place(Vector3.zero);
        }

        void Centre(ShapeSink s)
        {
            Material panel = Mat(Panel, false, 0.18f), dark = Mat(Dark, false, 0.12f), gloss = Mat(GlossBlack, false, 0.8f), satin = Mat(Satin, false, 0.55f), leather = Mat(Leather, false, 0.22f);
            // The screen stands on the dash, turned a little to the driver. Four plain menu tiles: nothing on it pretends
            // to be a reading.
            Quaternion q = Quaternion.Euler(8f, -8f, 0f); Vector3 at = new Vector3(0.02f, 0.968f, 1.80f);
            s.Place(at, q);
            s.Round(gloss, Vector3.zero, new Vector3(0.27f, 0.155f, 0.018f), 0.008f);
            s.Round(satin, new Vector3(0f, 0f, 0.003f), new Vector3(0.276f, 0.161f, 0.014f), 0.006f);
            Material tile = Mat(Tile, true), ink = Mat(TileInk, true);
            float[][][] icons = {
                new[] { new float[] { .1f, .5f, .5f, .95f, .9f, .5f }, new float[] { .22f, .5f, .22f, .05f, .78f, .05f, .78f, .5f } },   // home
                new[] { new float[] { .3f, .1f, .3f, .9f, .85f, .75f, .85f, .1f }, new float[] { .12f, .1f, .3f, .1f }, new float[] { .66f, .1f, .85f, .1f } },   // music
                new[] { new float[] { .5f, .05f, .2f, .6f, .35f, .92f, .65f, .92f, .8f, .6f, .5f, .05f } },   // place
                new[] { new float[] { .1f, .25f, .9f, .25f }, new float[] { .1f, .5f, .9f, .5f }, new float[] { .1f, .75f, .9f, .75f } } };   // settings
            for (int i = 0; i < 4; i++)
            {
                float x = -0.093f + i * 0.062f;
                s.Box(tile, new Vector3(x, 0.008f, -0.0095f), new Vector3(0.052f, 0.075f, 0.0008f));
                s.Strokes(ink, icons[i], new Vector3(x - 0.014f, -0.006f, -0.0104f), 0.028f, 0.028f, 0.0028f);
            }
            s.Box(tile, new Vector3(0f, -0.054f, -0.0095f), new Vector3(0.238f, 0.016f, 0.0008f));
            s.Place(Vector3.zero);
            Vent(s, new Vector3(-0.055f, 0.822f, 1.806f), 0.10f, 0.045f); Vent(s, new Vector3(0.055f, 0.822f, 1.806f), 0.10f, 0.045f);
            // Climate panel: three knobs and a row of buttons.
            s.Round(gloss, new Vector3(0f, 0.744f, 1.808f), new Vector3(0.23f, 0.088f, 0.014f), 0.006f);
            for (int i = -1; i <= 1; i++) Knob(s, new Vector3(i * 0.072f, 0.754f, 1.802f), 0.020f);
            for (int i = 0; i < 6; i++) s.Round(leather, new Vector3(-0.0825f + i * 0.033f, 0.714f, 1.800f), new Vector3(0.027f, 0.012f, 0.008f), 0.003f);
            // The console between the seats.
            s.Extrude(panel, new[] { new Vector2(1.90f, 0.32f), new Vector2(1.90f, 0.70f), new Vector2(1.80f, 0.685f), new Vector2(1.66f, 0.62f), new Vector2(1.50f, 0.60f),
                new Vector2(0.62f, 0.60f), new Vector2(0.60f, 0.32f) }, Vector3.forward, Vector3.up, new Vector3(-0.115f, 0f, 0f), new Vector3(0.23f, 0f, 0f));
            s.Round(Mat(GlossBlack, false, 0.35f), new Vector3(0f, 0.603f, 1.36f), new Vector3(0.19f, 0.012f, 0.44f), 0.005f);
            for (int e = -1; e <= 1; e += 2) s.Round(satin, new Vector3(e * 0.099f, 0.604f, 1.36f), new Vector3(0.006f, 0.014f, 0.46f), 0.002f);
            s.Place(new Vector3(-0.01f, 0.61f, 1.47f), Quaternion.Euler(90f, 0f, 0f));   // gear lever: collar, stem, knob
            s.Turned(leather, new[] { 0.045f, 0f, 0.040f, -0.010f, 0.020f, -0.030f, 0f, -0.032f });
            s.Place(new Vector3(-0.01f, 0.61f, 1.47f), Quaternion.Euler(-10f, 0f, 0f));
            s.Tube(satin, new[] { new Vector3(0f, 0.02f, 0f), new Vector3(0f, 0.075f, 0f) }, 0.008f);
            s.Round(leather, new Vector3(0f, 0.095f, 0f), new Vector3(0.045f, 0.055f, 0.062f), 0.02f);
            s.Round(satin, new Vector3(0f, 0.1225f, 0f), new Vector3(0.026f, 0.004f, 0.036f), 0.0019f);
            for (int i = 0; i < 2; i++)   // cup holders
            {
                s.Place(new Vector3(0.03f, 0.609f, 1.305f - i * 0.095f), Quaternion.Euler(90f, 0f, 0f));
                s.Turned(satin, new[] { 0.042f, 0f, 0.042f, -0.004f, 0.036f, -0.004f }); s.Turned(dark, new[] { 0.037f, -0.002f, 0f, -0.002f });
            }
            s.Place(Vector3.zero);
            s.Round(satin, new Vector3(-0.06f, 0.611f, 1.30f), new Vector3(0.024f, 0.012f, 0.05f), 0.005f);   // parking brake
            s.Round(leather, new Vector3(0f, 0.635f, 0.88f), new Vector3(0.21f, 0.07f, 0.40f), 0.025f);         // armrest
        }

        void Doors(ShapeSink s)
        {
            Material panel = Mat(Panel, false, 0.18f), top = Mat(SoftTop, false, 0.06f), satin = Mat(Satin, false, 0.55f), dark = Mat(Dark, false, 0.12f), leather = Mat(Leather, false, 0.22f), fabric = Mat(Seat, false, 0.02f), stitch = Mat(Stitch, false, 0.05f);
            for (int e = -1; e <= 1; e += 2)
            {
                Vector3 across = new Vector3(e, 0f, 0f);
                for (int row = 0; row < 2; row++)
                {
                    float z0 = row == 0 ? 0.36f : -0.55f, len = row == 0 ? 1.52f : 0.84f; Vector3 from = new Vector3(0f, 0f, z0), along = new Vector3(0f, 0f, len);
                    // Lower panel, a fabric insert, then the soft window sill.
                    s.Extrude(panel, new[] { new Vector2(0.92f, 0.32f), new Vector2(0.80f, 0.33f), new Vector2(0.785f, 0.48f), new Vector2(0.80f, 0.66f), new Vector2(0.92f, 0.66f) }, across, Vector3.up, from, along);
                    s.Extrude(fabric, new[] { new Vector2(0.92f, 0.66f), new Vector2(0.808f, 0.66f), new Vector2(0.822f, 0.85f), new Vector2(0.92f, 0.85f) }, across, Vector3.up, from, along);
                    s.Extrude(top, new[] { new Vector2(0.92f, 0.85f), new Vector2(0.812f, 0.85f), new Vector2(0.804f, 0.88f), new Vector2(0.815f, 0.925f), new Vector2(0.845f, 0.945f), new Vector2(0.92f, 0.945f) }, across, Vector3.up, from, along);
                    float mid = z0 + len * 0.52f;
                    s.Round(leather, new Vector3(e * 0.785f, 0.665f, mid), new Vector3(0.085f, 0.05f, len * 0.50f), 0.02f);   // armrest
                    s.Round(satin, new Vector3(e * 0.812f, 0.848f, z0 + len * 0.5f), new Vector3(0.012f, 0.008f, len * 0.96f), 0.0035f);
                    s.Tube(satin, new[] { new Vector3(e * 0.825f, 0.795f, mid + 0.20f), new Vector3(e * 0.79f, 0.80f, mid + 0.215f), new Vector3(e * 0.785f, 0.80f, mid + 0.28f), new Vector3(e * 0.825f, 0.795f, mid + 0.30f) }, 0.007f);   // handle
                    int sw = row == 0 && e < 0 ? 4 : 1;   // window switches: four on the driver's door
                    for (int i = 0; i < sw; i++) s.Round(satin, new Vector3(e * (0.775f + (i % 2) * 0.024f), 0.692f, mid + 0.24f - (i / 2) * 0.036f), new Vector3(0.016f, 0.008f, 0.024f), 0.003f);
                    s.Place(new Vector3(e * 0.786f, 0.49f, z0 + len * 0.80f), Quaternion.Euler(0f, e * 90f, 0f));   // speaker
                    s.Turned(satin, new[] { 0.078f, 0.004f, 0.078f, -0.004f, 0.070f, -0.006f }); s.Turned(dark, new[] { 0.071f, -0.004f, 0.03f, -0.009f, 0f, -0.010f });
                    for (int r = 1; r <= 4; r++) { s.Place(new Vector3(e * (0.786f - 0.0085f), 0.49f, z0 + len * 0.80f), Quaternion.Euler(0f, e * 90f, 0f)); s.Arc(panel, r * 0.015f, 0.0014f, 0f, 360f, 20, 4); }
                    s.Place(Vector3.zero);
                    for (int i = 0; i < (int)(len / 0.026f) - 2; i++) s.Box(stitch, new Vector3(e * 0.8075f, 0.905f, z0 + 0.03f + i * 0.026f), new Vector3(0.003f, 0.002f, 0.013f));
                }
            }
        }

        void Roof(ShapeSink s)
        {
            Material lining = Mat(Lining, false, 0.02f), pillar = Mat(new Color(Lining.r * 0.80f, Lining.g * 0.80f, Lining.b * 0.80f), false, 0.04f), dark = Mat(Dark, false, 0.12f), satin = Mat(Satin, false, 0.55f), gloss = Mat(GlossBlack, false, 0.8f);
            // Slightly domed, as a pressed headliner is.
            s.Extrude(lining, new[] { new Vector2(-0.74f, 1.375f), new Vector2(-0.66f, 1.402f), new Vector2(-0.35f, 1.415f), new Vector2(0f, 1.419f), new Vector2(0.35f, 1.415f), new Vector2(0.66f, 1.402f), new Vector2(0.74f, 1.375f),
                new Vector2(0.74f, 1.44f), new Vector2(-0.74f, 1.44f) }, Vector3.right, Vector3.up, new Vector3(0f, 0f, -0.35f), new Vector3(0f, 0f, 2.22f));
            s.Round(lining, new Vector3(0f, 1.392f, 1.86f), new Vector3(1.40f, 0.05f, 0.07f), 0.02f);
            for (int e = -1; e <= 1; e += 2)
            {
                Beam(s, pillar, new Vector3(e * 0.80f, 0.92f, 2.33f), new Vector3(e * 0.70f, 1.40f, 1.86f), 0.065f, 0.05f);   // A
                Beam(s, dark, new Vector3(e * 0.832f, 0.93f, 2.34f), new Vector3(e * 0.732f, 1.40f, 1.87f), 0.012f, 0.07f);   // its window seal
                Beam(s, pillar, new Vector3(e * 0.82f, 0.90f, 0.31f), new Vector3(e * 0.70f, 1.40f, 0.29f), 0.055f, 0.11f);    // B
                Beam(s, pillar, new Vector3(e * 0.80f, 0.90f, -0.62f), new Vector3(e * 0.68f, 1.40f, -0.30f), 0.06f, 0.16f);   // C
                Beam(s, pillar, new Vector3(e * 0.715f, 1.385f, 1.88f), new Vector3(e * 0.715f, 1.385f, -0.32f), 0.055f, 0.05f); // roof rail
                // Sun visor with its hinge, and a grab handle over the door.
                s.Place(new Vector3(e * 0.36f, 1.383f, 1.735f), Quaternion.Euler(6f, 0f, 0f));
                s.Round(lining, Vector3.zero, new Vector3(0.38f, 0.018f, 0.155f), 0.008f);
                s.Round(pillar, new Vector3(0f, -0.0095f, 0f), new Vector3(0.10f, 0.003f, 0.06f), 0.0014f);
                s.Place(Vector3.zero);
                s.Tube(pillar, new[] { new Vector3(e * 0.685f, 1.365f, 1.24f), new Vector3(e * 0.665f, 1.335f, 1.21f), new Vector3(e * 0.665f, 1.335f, 1.05f), new Vector3(e * 0.685f, 1.365f, 1.02f) }, 0.010f);
                // Seat belt from the B-pillar down to the seat.
                s.Round(dark, new Vector3(e * 0.735f, 1.17f, 0.33f), new Vector3(0.02f, 0.06f, 0.05f), 0.008f);
                Beam(s, dark, new Vector3(e * 0.72f, 1.15f, 0.36f), new Vector3(e * 0.70f, 0.50f, 0.44f), 0.004f, 0.045f);
            }
            // Overhead console with two reading lights, and the mirror on its stem.
            s.Round(pillar, new Vector3(0f, 1.396f, 1.70f), new Vector3(0.17f, 0.03f, 0.20f), 0.012f);
            for (int e = -1; e <= 1; e += 2) s.Round(Mat(Print, false, 0.5f), new Vector3(e * 0.045f, 1.381f, 1.70f), new Vector3(0.05f, 0.006f, 0.03f), 0.0025f);
            s.Tube(dark, new[] { new Vector3(0f, 1.39f, 1.86f), new Vector3(0f, 1.33f, 1.83f), new Vector3(0f, 1.295f, 1.80f) }, 0.009f);
            s.Place(new Vector3(0f, 1.285f, 1.785f), Quaternion.Euler(4f, -14f, 0f));
            s.Round(gloss, Vector3.zero, new Vector3(0.255f, 0.075f, 0.030f), 0.013f);
            s.Round(Mat(MirrorGlass, false, 0.9f), new Vector3(0f, 0f, -0.0135f), new Vector3(0.238f, 0.060f, 0.006f), 0.0025f);
            s.Round(satin, new Vector3(0f, -0.041f, 0f), new Vector3(0.018f, 0.010f, 0.014f), 0.004f);
            s.Place(Vector3.zero);
        }

        static void Beam(ShapeSink s, Material m, Vector3 a, Vector3 b, float w, float d)
        {
            s.Place((a + b) * 0.5f, Quaternion.LookRotation(b - a, Vector3.forward));
            s.Round(m, Vector3.zero, new Vector3(w, d, Vector3.Distance(a, b)), Mathf.Min(w, d) * 0.35f);
            s.Place(Vector3.zero);
        }

        void Seats(ShapeSink s)
        {
            Material fabric = Mat(Seat, false, 0.02f), side = Mat(SeatSide, false, 0.15f), satin = Mat(Satin, false, 0.55f), dark = Mat(Dark, false, 0.12f), stitch = Mat(Stitch, false, 0.05f);
            for (int e = -1; e <= 1; e += 2)
            {
                float x = e * 0.40f;
                Vector3 hip = new Vector3(x, 0.50f, 1.12f);
                s.Place(hip, Quaternion.Euler(-6f, 0f, 0f));
                s.Round(fabric, new Vector3(0f, 0f, 0f), new Vector3(0.36f, 0.13f, 0.50f), 0.05f);
                for (int b = -1; b <= 1; b += 2) s.Round(side, new Vector3(b * 0.205f, 0.012f, 0f), new Vector3(0.10f, 0.16f, 0.50f), 0.045f);
                for (int i = 0; i < 4; i++) s.Box(stitch, new Vector3(0f, 0.0655f, -0.15f + i * 0.10f), new Vector3(0.30f, 0.0015f, 0.003f));
                s.Place(new Vector3(x, 0.55f, 0.84f), Quaternion.Euler(-16f, 0f, 0f));   // the back, leaning
                s.Round(fabric, new Vector3(0f, 0.29f, 0f), new Vector3(0.34f, 0.60f, 0.12f), 0.05f);
                for (int b = -1; b <= 1; b += 2) s.Round(side, new Vector3(b * 0.20f, 0.27f, 0.02f), new Vector3(0.11f, 0.56f, 0.15f), 0.05f);
                for (int i = 0; i < 4; i++) s.Box(stitch, new Vector3(0f, 0.12f + i * 0.11f, 0.0605f), new Vector3(0.28f, 0.003f, 0.0015f));
                for (int b = -1; b <= 1; b += 2) s.Tube(satin, new[] { new Vector3(b * 0.06f, 0.57f, 0f), new Vector3(b * 0.06f, 0.65f, 0.01f) }, 0.006f);
                s.Round(side, new Vector3(0f, 0.71f, 0.02f), new Vector3(0.25f, 0.15f, 0.09f), 0.04f);
            }
            s.Place(Vector3.zero);
            // Rear bench, its backrest, and the shelf behind it.
            s.Round(fabric, new Vector3(0f, 0.50f, 0.10f), new Vector3(1.36f, 0.15f, 0.48f), 0.05f);
            s.Place(new Vector3(0f, 0.54f, -0.16f), Quaternion.Euler(-18f, 0f, 0f));
            s.Round(fabric, new Vector3(0f, 0.27f, 0f), new Vector3(1.36f, 0.56f, 0.13f), 0.05f);
            for (int i = -1; i <= 1; i++) s.Round(side, new Vector3(i * 0.44f, 0.61f, 0.01f), new Vector3(0.24f, 0.13f, 0.08f), 0.035f);
            s.Place(Vector3.zero);
            s.Round(dark, new Vector3(0f, 0.90f, -0.62f), new Vector3(1.56f, 0.03f, 0.50f), 0.01f);
        }

        void Outside(ShapeSink s)
        {
            Material body = Mat(paint, false, 0.55f), dark = Mat(Dark, false, 0.12f), glass = Mat(MirrorGlass, false, 0.9f);
            // Bonnet and wings in the car's paint: crowned, with two creases running forward.
            s.Place(new Vector3(0f, 0.90f, 2.42f), Quaternion.Euler(4f, 0f, 0f));
            s.Extrude(body, new[] { new Vector2(-0.86f, -0.10f), new Vector2(-0.86f, -0.045f), new Vector2(-0.80f, -0.012f), new Vector2(-0.66f, 0.006f), new Vector2(-0.52f, 0.008f), new Vector2(-0.48f, 0.022f), new Vector2(-0.25f, 0.030f),
                new Vector2(0f, 0.033f), new Vector2(0.25f, 0.030f), new Vector2(0.48f, 0.022f), new Vector2(0.52f, 0.008f), new Vector2(0.66f, 0.006f), new Vector2(0.80f, -0.012f), new Vector2(0.86f, -0.045f), new Vector2(0.86f, -0.10f) },
                Vector3.right, Vector3.up, Vector3.zero, new Vector3(0f, 0f, 1.12f));
            for (int e = -1; e <= 1; e += 2) s.Box(dark, new Vector3(e * 0.70f, 0.0045f, 0.56f), new Vector3(0.005f, 0.004f, 1.11f));   // the gap between bonnet and wing
            s.Place(Vector3.zero);
            s.Round(dark, new Vector3(0f, 0.905f, 2.41f), new Vector3(1.62f, 0.03f, 0.10f), 0.01f);   // cowl under the windscreen
            for (int k = 0; k < 2; k++)   // wipers, parked
            {
                float x = k == 0 ? -0.62f : 0.02f;
                s.Tube(dark, new[] { new Vector3(x, 0.928f, 2.40f), new Vector3(x + 0.30f, 0.945f, 2.355f) }, 0.006f, 6);
                s.Tube(dark, new[] { new Vector3(x + 0.02f, 0.950f, 2.345f), new Vector3(x + 0.58f, 0.948f, 2.345f) }, 0.004f, 6);
            }
            for (int e = -1; e <= 1; e += 2)   // door mirrors
            {
                s.Tube(dark, new[] { new Vector3(e * 0.84f, 0.95f, 1.96f), new Vector3(e * 0.93f, 0.975f, 1.98f) }, 0.014f);
                s.Place(new Vector3(e * 1.00f, 1.01f, 1.98f), Quaternion.Euler(0f, e * 8f, 0f));
                s.Round(body, Vector3.zero, new Vector3(0.19f, 0.125f, 0.09f), 0.035f);
                s.Round(dark, new Vector3(0f, 0f, -0.040f), new Vector3(0.172f, 0.108f, 0.012f), 0.005f);
                s.Round(glass, new Vector3(0f, 0f, -0.044f), new Vector3(0.158f, 0.094f, 0.008f), 0.0035f);
                s.Place(Vector3.zero);
            }
        }

        void Cluster(ShapeSink s)
        {
            Material top = Mat(SoftTop, false, 0.06f), gloss = Mat(GlossBlack, false, 0.3f), satin = Mat(Satin, false, 0.55f), print = Mat(Print, true), dim = Mat(PrintDim, true);
            Vector3 at = new Vector3(-0.37f, 0.938f, 1.80f); Quaternion tip = Quaternion.Euler(14f, 0f, 0f);   // tipped back towards the driver's eyes
            // The hood: an arch over the dials.
            var arch = new List<Vector3>();
            for (int i = 0; i <= 14; i++) { float a = Mathf.PI * i / 14f; arch.Add(new Vector3(-0.37f + Mathf.Cos(a) * 0.175f, 0.905f + Mathf.Pow(Mathf.Max(0f, Mathf.Sin(a)), 0.5f) * 0.128f, 0f)); }
            for (int i = 0; i < 14; i++)
            {
                Vector3 a = arch[i], b = arch[i + 1]; float yaw = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
                s.Place((a + b) * 0.5f + new Vector3(0f, 0f, 1.845f), Quaternion.Euler(0f, 0f, yaw));
                s.Round(top, Vector3.zero, new Vector3(Vector3.Distance(a, b) + 0.012f, 0.014f, 0.16f), 0.005f);
            }
            s.Place(at, tip);
            s.Round(gloss, new Vector3(0f, 0f, 0.012f), new Vector3(0.335f, 0.135f, 0.012f), 0.005f);
            const float R = 0.054f, X = 0.098f;
            var digitShapes = TrackView.Digits;
            for (int d = -1; d <= 1; d += 2)
            {
                s.Place(at + tip * new Vector3(d * X, 0f, 0f), tip);
                s.Turned(satin, new[] { R * 1.09f, 0.004f, R * 1.09f, -0.005f, R * 1.03f, -0.006f, R, -0.001f }, 32);
                s.Turned(Mat(Dark, false, 0.12f), new[] { R, 0.002f, 0f, 0.002f }, 32);
                int marks = d < 0 ? Mathf.RoundToInt(MaxKmh / 10f) : 12;
                for (int k = 0; k <= marks; k++)
                {
                    float deg = DialDeg(k / (float)marks), rad = deg * Mathf.Deg2Rad; bool big = d < 0 ? k % 2 == 0 : k % 6 == 0;
                    Vector3 dir = new Vector3(-Mathf.Sin(rad), Mathf.Cos(rad), 0f);
                    Vector3 p0 = dir * (R * (big ? 0.80f : 0.87f)), p1 = dir * (R * 0.96f);
                    Line(s, d < 0 || k == 6 ? print : k < 6 ? Mat(BrakeArc, true) : Mat(LampGreen, true), p0, p1, big ? 0.0022f : 0.0012f);
                    if (d < 0 && k % 2 == 0) Number(s, print, digitShapes, k * 10, dir * (R * 0.62f), 0.0062f);
                }
            }
            s.Place(Vector3.zero);
            Transform speed = Child("speed", root, at + tip * new Vector3(-X, 0f, -0.004f), tip), power = Child("power", root, at + tip * new Vector3(X, 0f, -0.004f), tip);
            needlePivot = Needle(speed, R); powerPivot = Needle(power, R);
            // Between the dials: the speed in figures, the gear, and the blinkers above.
            if (digitMesh == null || digitMesh[0] == null)
            {
                digitMesh = new Mesh[10];
                for (int i = 0; i < 10; i++)
                {
                    var one = new ShapeSink(); var tmp = Child("digit", root, Vector3.zero, Quaternion.identity);
                    one.Strokes(print, digitShapes[i], Vector3.zero, 0.0125f, 0.024f, 0.0028f); one.Flush(tmp);
                    digitMesh[i] = tmp.GetComponentInChildren<MeshFilter>().sharedMesh; Destroy(tmp.gameObject);
                }
            }
            Transform mid = Child("figures", root, at + tip * new Vector3(0f, 0f, 0.0045f), tip);
            digits = new MeshFilter[3];
            for (int i = 0; i < 3; i++)
            {
                var g = Child("figure", mid, new Vector3(-0.0265f + i * 0.0185f, -0.006f, 0f), Quaternion.identity).gameObject;
                digits[i] = g.AddComponent<MeshFilter>(); var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = print; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            }
            gearD = Letter(mid, new[] { new float[] { 0, 0, 0, 1, .6f, 1, 1, .7f, 1, .3f, .6f, 0, 0, 0 } }, LampGreen);
            gearR = Letter(mid, new[] { new float[] { 0, 0, 0, 1, 1, 1, 1, .5f, 0, .5f }, new float[] { .4f, .5f, 1, 0 } }, BrakeArc); gearR.SetActive(false);
            blinkL = Arrow(mid, -1f); blinkR = Arrow(mid, 1f);
            Line2(s, dim, at, tip);
        }

        /// <summary>A thin rule under the figures, so they read as a display.</summary>
        static void Line2(ShapeSink s, Material m, Vector3 at, Quaternion tip) { s.Place(at + tip * new Vector3(0f, -0.014f, 0.0045f), tip); s.Box(m, Vector3.zero, new Vector3(0.055f, 0.0008f, 0.0008f)); s.Place(Vector3.zero); }

        static void Line(ShapeSink s, Material m, Vector3 a, Vector3 b, float w) { s.Strokes(m, new[] { new[] { a.x, a.y, b.x, b.y } }, Vector3.zero, 1f, 1f, w); }

        static void Number(ShapeSink s, Material m, float[][][] shapes, int n, Vector3 mid, float h)
        {
            string t = n.ToString(System.Globalization.CultureInfo.InvariantCulture); float w = h * 0.52f, gap = h * 0.30f, x = -(t.Length * w + (t.Length - 1) * gap) * 0.5f;
            foreach (char c in t) { s.Strokes(m, shapes[c - '0'], mid + new Vector3(x, -h * 0.5f, 0f), w, h, h * 0.13f); x += w + gap; }
        }

        Transform Needle(Transform dial, float r)
        {
            var hub = new ShapeSink(); hub.Turned(Mat(Leather, false, 0.25f), new[] { 0.009f, 0f, 0.008f, -0.006f, 0f, -0.007f }); hub.Flush(dial);
            var t = Child("needle", dial, new Vector3(0f, 0f, -0.002f), Quaternion.identity);
            var s = new ShapeSink(); s.Box(Mat(NeedleCol, true), new Vector3(0f, r * 0.40f, 0f), new Vector3(0.0028f, r * 0.96f, 0.0012f)); s.Flush(t);
            return t;
        }

        static GameObject Letter(Transform parent, float[][] shape, Color c)
        {
            var t = Child("gear", parent, Vector3.zero, Quaternion.identity);
            var s = new ShapeSink(); s.Strokes(Mat(c, true), shape, new Vector3(-0.0055f, -0.040f, 0f), 0.011f, 0.016f, 0.0024f); s.Flush(t);
            return t.gameObject;
        }

        static Renderer Arrow(Transform parent, float side)
        {
            var t = Child("blinker lamp", parent, new Vector3(side * 0.018f, 0.043f, 0f), Quaternion.identity);
            var s = new ShapeSink(); s.Strokes(Mat(LampOff, true), new[] { new float[] { side * -1f, 0f, side * 0.6f, 0f }, new float[] { 0f, 0.8f, side, 0f, 0f, -0.8f } }, Vector3.zero, 0.009f, 0.009f, 0.0032f); s.Flush(t);
            return t.GetComponentInChildren<Renderer>();
        }

        void Steering()
        {
            Material leather = Mat(Leather, false, 0.22f), satin = Mat(Satin, false, 0.55f), dark = Mat(Dark, false, 0.12f), gloss = Mat(GlossBlack, false, 0.8f), stitch = Mat(Stitch, false, 0.05f);
            // On a column, its plane tipped back about 22 degrees from upright.
            var column = Child("steering", root, new Vector3(-0.37f, 0.91f, 1.6f), Quaternion.Euler(22f, 0f, 0f));
            var s = new ShapeSink();
            s.Round(dark, new Vector3(0f, -0.012f, 0.115f), new Vector3(0.11f, 0.10f, 0.17f), 0.03f);
            s.Tube(leather, new[] { new Vector3(0.045f, 0.01f, 0.075f), new Vector3(0.13f, 0.02f, 0.070f), new Vector3(0.185f, 0.024f, 0.060f) }, 0.0075f);   // wipers
            s.Round(satin, new Vector3(0.187f, 0.0245f, 0.060f), new Vector3(0.018f, 0.018f, 0.018f), 0.006f);
            s.Flush(column);
            stalk = Child("blinker stalk", column, new Vector3(0f, 0.01f, 0.075f), Quaternion.identity);
            s.Tube(leather, new[] { new Vector3(-0.045f, 0f, 0f), new Vector3(-0.13f, 0.01f, -0.005f), new Vector3(-0.185f, 0.014f, -0.015f) }, 0.0075f);
            s.Round(satin, new Vector3(-0.187f, 0.0145f, -0.015f), new Vector3(0.018f, 0.018f, 0.018f), 0.006f);
            s.Flush(stalk);

            wheelSpin = Child("wheel", column, Vector3.zero, Quaternion.identity);
            const float R = 0.185f;
            s.Arc(leather, R, 0.0155f, 0f, 360f, 48, 12);
            for (int e = -1; e <= 1; e += 2)   // thicker where the hands go, ten to two
            {
                float c = e < 0 ? 163f : 17f; s.Arc(leather, R - 0.001f, 0.0182f, c - 24f, c + 24f, 10, 12);
                for (int k = 0; k < 12; k++) { float a = (c - 20f + k * 3.6f) * Mathf.Deg2Rad; s.Place(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * (R - 0.0185f), Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg)); s.Box(stitch, Vector3.zero, new Vector3(0.002f, 0.006f, 0.006f)); }
                s.Place(Vector3.zero);
                // Side spokes with a satin edge and four thumb buttons.
                s.Place(new Vector3(e * 0.112f, -0.004f, 0.006f), Quaternion.Euler(0f, 0f, e * -4f));
                s.Round(leather, Vector3.zero, new Vector3(0.13f, 0.046f, 0.020f), 0.009f);
                s.Round(satin, new Vector3(0f, -0.020f, -0.004f), new Vector3(0.115f, 0.006f, 0.016f), 0.0028f);
                s.Round(gloss, new Vector3(e * 0.002f, 0.002f, -0.010f), new Vector3(0.056f, 0.032f, 0.006f), 0.0028f);
                for (int b = 0; b < 4; b++) s.Round(leather, new Vector3((b % 2 == 0 ? -0.013f : 0.013f), b < 2 ? 0.009f : -0.005f, -0.0135f), new Vector3(0.021f, 0.010f, 0.005f), 0.002f);
                s.Place(Vector3.zero);
            }
            s.Round(leather, new Vector3(0f, -0.112f, 0.006f), new Vector3(0.060f, 0.13f, 0.018f), 0.008f);   // lower spoke
            s.Round(satin, new Vector3(0f, -0.118f, -0.003f), new Vector3(0.030f, 0.085f, 0.006f), 0.0028f);
            s.Round(leather, new Vector3(0f, -0.008f, -0.010f), new Vector3(0.130f, 0.105f, 0.040f), 0.018f);  // horn and airbag
            s.Place(new Vector3(0f, -0.004f, -0.0302f));
            s.Turned(satin, new[] { 0.0175f, 0.002f, 0.0175f, -0.0015f, 0.0145f, -0.002f }); s.Turned(gloss, new[] { 0.015f, -0.0008f, 0f, -0.0012f });
            s.Strokes(satin, new[] { new float[] { 0, 0, 0, 1, .6f, 1, 1, .7f, 1, .3f, .6f, 0, 0, 0 } }, new Vector3(-0.0055f, -0.0065f, -0.0024f), 0.011f, 0.013f, 0.0022f);   // D for DriveSim
            s.Flush(wheelSpin);
        }

        static Transform Child(string name, Transform parent, Vector3 pos, Quaternion rot)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false); t.localPosition = pos; t.localRotation = rot;
            return t;
        }

        static readonly Dictionary<long, Material> mats = new Dictionary<long, Material>();

        static Material Mat(Color c, bool unlit, float gloss = 0.25f)
        {
            long key = ((long)Mathf.RoundToInt(gloss * 100) << 32) | ((long)Mathf.RoundToInt(c.r * 255) << 24) | ((long)Mathf.RoundToInt(c.g * 255) << 16) | ((long)Mathf.RoundToInt(c.b * 255) << 8) | (unlit ? 1L : 0L);
            Material m;
            if (mats.TryGetValue(key, out m) && m != null) return m;
            bool srp = GraphicsSettings.currentRenderPipeline != null;
            Shader s = Shader.Find(unlit ? (srp ? "Universal Render Pipeline/Unlit" : "Unlit/Color") : (srp ? "Universal Render Pipeline/Lit" : "Standard"));
            m = new Material(s) { color = c };
            if (!unlit) VisualLook.Matte(m, gloss);
            mats[key] = m;
            return m;
        }
    }
}
