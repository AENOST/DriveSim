// Who is in the car (Kirill, 2026-12-24: "add the instructor inside the cockpit? And my own hand as well, so you can see when
// you steer"): the learner's own arms and hands on the wheel, and the instructor in the passenger seat.
//
// The hands go where WheelHands says, with the wheel; the left one stretches its fingers to the stalk when the blinker
// is set, the right one goes to the gear lever and back when the car is put in reverse. The instructor sits as people
// sit, looks at the road, now and then at the mirror or at the learner, and takes hold of the wheel when
// InstructorSteers is true. Seen from outside there is a whole learner too, at the wheel (Kirill, the same day: "make the
// characters seeable"), and it is the same instructor. Nobody here feeds the simulation: they show what it already does.
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class DriverCockpit
    {
        /// <summary>The instructor has taken the wheel. Follows the simulation, see Update.</summary>
        public bool InstructorSteers;

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color Sleeve = new Color(0.23f, 0.31f, 0.27f), Cuff = new Color(0.19f, 0.26f, 0.225f), Jeans = new Color(0.20f, 0.25f, 0.34f), Belt = new Color(0.07f, 0.072f, 0.078f);
        const string InstructorBody = "woman-e";   // the voice is a woman's (scripts/generate-voice.js)
        const float InstructorSize = 0.93f;
        const string LearnerBody = "man-h"; const float LearnerSize = 0.92f;
        // ---- END LOOK

        const float Rim = 0.185f, UpperArm = 0.29f, LowerArm = 0.262f;
        static readonly Vector3 GearKnob = new Vector3(-0.01f, 0.727f, 1.452f);
        // The steering wheel's middle and how it leans: the cabin's own, and the car's as seen from outside.
        static readonly Vector3 WheelAt = new Vector3(-0.37f, 0.91f, 1.60f); static readonly Quaternion WheelTip = Quaternion.Euler(22f, 0f, 0f);

        sealed class Arm { public HandShape.Hand Hand; public Transform Upper, Lower; public Vector3 Shoulder; public int Side; }
        readonly WheelHands holds = new WheelHands();
        Arm leftArm, rightArm; PedestrianFigure instructor, driver;
        Indicator lastInd; bool lastReverse, peopleReady; float flick = 9f, toLever = 9f;
        float taking, glance, glanceTo, glanceSpeed, nextGlance, rimHold;

        /// <summary>Whoever sits in the car, seen from inside and outside.</summary>
        void Board()
        {
            instructor = Take(InstructorBody, "instructor", InstructorSize); if (instructor != null) Buckle();
            driver = Take(LearnerBody, "learner", LearnerSize);
        }

        PedestrianFigure Take(string body, string name, float size)
        {
            int look = PedestrianFigure.LookNamed(body); if (look < 0) return null;
            var f = PedestrianFigure.Build(look, crew); f.name = name; f.TakeSeat(size);
            return f;
        }

        void OwnBody() { leftArm = MakeArm(-1); rightArm = MakeArm(1); Lap(); }

        Arm MakeArm(int side)
        {
            var a = new Arm { Side = side, Shoulder = new Vector3(-0.37f + side * 0.185f, 0.905f, 1.04f), Hand = new HandShape.Hand(root, side > 0) };
            a.Upper = Child("upper arm", root, Vector3.zero, Quaternion.identity); a.Lower = Child("forearm", root, Vector3.zero, Quaternion.identity);
            Material cloth = Mat(Sleeve, false, 0.03f, Grain.Cloth), cuff = Mat(Cuff, false, 0.03f, Grain.Cloth);
            var s = new ShapeSink();
            // Both run along +z from the joint nearer the body. Cloth gathers in soft folds towards the elbow and the cuff.
            s.Sleeve(cloth, UpperArm, 0.062f, 0.0515f, 1f, 1f, 1f, 5, 0.0022f); s.Flush(a.Upper);
            s.Sleeve(cloth, LowerArm - 0.034f, 0.0515f, 0.0365f, 1f, 0f, 0.92f, 7, 0.0019f);
            s.Place(new Vector3(0f, 0f, LowerArm - 0.062f)); s.Sleeve(cuff, 0.045f, 0.0355f, 0.0345f, 0f, 0f, 0.88f, 0, 0f); s.Flush(a.Lower);
            return a;
        }

        /// <summary>The learner's own legs, seen when they look down at the pedals.</summary>
        void Lap()
        {
            var s = new ShapeSink(); Material cloth = Mat(Jeans, false, 0.03f, Grain.Cloth), shoe = Mat(Dark, false, 0.2f, Grain.Leather);
            for (int e = -1; e <= 1; e += 2)
            {
                Vector3 hip = new Vector3(-0.38f + e * 0.085f, 0.585f, 1.14f), knee = new Vector3(-0.375f + e * 0.125f, 0.650f, 1.55f), foot = new Vector3(e < 0 ? -0.54f : -0.285f, 0.375f, 1.92f);
                s.Place(hip, Quaternion.LookRotation(knee - hip, Vector3.up)); s.Sleeve(cloth, (knee - hip).magnitude, 0.084f, 0.064f, 1f, 1f, 1f, 3, 0.002f);
                s.Place(knee, Quaternion.LookRotation(foot - knee, Vector3.up)); s.Sleeve(cloth, (foot - knee).magnitude - 0.03f, 0.064f, 0.050f, 1f, 0f, 1f, 4, 0.002f);
                s.Place(foot + new Vector3(0f, -0.015f, 0.045f), Quaternion.Euler(-24f, 0f, 0f)); s.Round(shoe, Vector3.zero, new Vector3(0.094f, 0.075f, 0.26f), 0.034f);
            }
            s.Place(Vector3.zero);
            s.Flush(root);
        }

        // The belt across the instructor, in the figure's own measures at rest: over the right shoulder, down to the left hip.
        static readonly Vector3[] Across = { new Vector3(0.137f, 1.408f, -0.050f), new Vector3(0.122f, 1.385f, 0.014f), new Vector3(0.092f, 1.325f, 0.068f), new Vector3(0.070f, 1.290f, 0.094f), new Vector3(0.048f, 1.255f, 0.130f),
            new Vector3(0.002f, 1.185f, 0.143f), new Vector3(-0.043f, 1.115f, 0.144f), new Vector3(-0.088f, 1.045f, 0.131f), new Vector3(-0.118f, 1.000f, 0.118f) };
        static readonly Vector3 BeltPillar = new Vector3(0.690f, 1.13f, 0.905f), Buckled = new Vector3(0.248f, 0.635f, 1.245f);
        static readonly Vector3[] OverLap = { new Vector3(0.212f, 0.560f, 1.19f), Buckled, new Vector3(0.290f, 0.692f, 1.298f), new Vector3(0.380f, 0.702f, 1.312f), new Vector3(0.470f, 0.692f, 1.298f), new Vector3(0.520f, 0.655f, 1.255f), new Vector3(0.548f, 0.560f, 1.19f) };
        Transform worn, slack, tail;

        void Buckle()
        {
            Material web = Mat(Belt, false, 0.12f, Grain.Cloth); var s = new ShapeSink();
            worn = instructor.Worn("seat belt");
            for (int i = 0; i + 1 < Across.Length; i++) { Vector3 d = (Across[i + 1] - Across[i]).normalized * 0.004f; Beam(s, web, Across[i] - d, Across[i + 1] + d, 0.044f, 0.004f); }
            s.Flush(worn);
            for (int i = 0; i + 1 < OverLap.Length; i++) { Vector3 d = (OverLap[i + 1] - OverLap[i]).normalized * 0.005f; Beam(s, web, OverLap[i] - d, OverLap[i + 1] + d, 0.044f, 0.004f); }
            s.Round(Mat(Dark, false, 0.2f), new Vector3(0.216f, 0.585f, 1.20f), new Vector3(0.030f, 0.085f, 0.055f), 0.008f);   // the buckle
            s.Flush(crew);
            // From the pillar to the shoulder, and from the belly to the buckle: one metre long, stretched to fit.
            slack = Child("seat belt slack", crew, Vector3.zero, Quaternion.identity); tail = Child("seat belt tail", crew, Vector3.zero, Quaternion.identity);
            s.Box(web, new Vector3(0f, 0f, 0.5f), new Vector3(0.044f, 0.003f, 1f)); s.Flush(slack);
            s.Box(web, new Vector3(0f, 0f, 0.5f), new Vector3(0.044f, 0.003f, 1f)); s.Flush(tail);
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * t * (t * (6f * t - 15f) + 10f); }

        void MoveArms(float wheel, Indicator ind, bool reverse)
        {
            float dt = Time.deltaTime;
            if (!peopleReady) { lastInd = ind; lastReverse = reverse; peopleReady = true; }
            if (ind != lastInd && ind != Indicator.Off) flick = 0f;
            if (reverse != lastReverse) toLever = 0f;
            lastInd = ind; lastReverse = reverse; flick += dt; toLever += dt;
            // To the lever in half a second, a moment there, and back.
            float lever = Ease(toLever / 0.55f) * (1f - Ease((toLever - 0.90f) / 0.60f)), stretch = Ease(flick / 0.22f) * (1f - Ease((flick - 0.32f) / 0.34f));
            holds.Step(wheel, dt, false, lever > 0f);
            Place(leftArm, holds.Left, 0f, stretch); Place(rightArm, holds.Right, lever, 0f);
        }

        /// <summary>Every picture, from inside and outside.</summary>
        void Ride(float wheel)
        {
            float dt = Time.deltaTime;
            if (instructor != null) Instruct(wheel, dt);
            if (driver != null && !shown) Drive(wheel);
        }

        /// <summary>The learner as seen from outside: at a quarter to three, the arms going a little way with the wheel, eyes where it turns.</summary>
        void Drive(float wheel)
        {
            float go = 26f * (float)System.Math.Tanh(wheel / 60f), breath = Mathf.Sin(Time.time * 1.4f + 1f);
            driver.Sit(new PedestrianFigure.Seated
            {
                Hips = new Vector3(-0.38f, 0.580f, 1.17f), Lean = 21f + breath * 0.3f,
                LookTurn = -0.55f * go, LookDown = 3f,
                LeftHand = OnRim(180f + go, -1), RightHand = OnRim(go, 1),
                LeftTurn = Holding(go, -1), RightTurn = Holding(go, 1)
            });
        }

        static Vector3 OnRim(float deg, int side)
        {
            float a = deg * Mathf.Deg2Rad; return WheelAt + WheelTip * new Vector3(Mathf.Cos(a) * (Rim + 0.02f), Mathf.Sin(a) * (Rim + 0.02f), -0.055f);
        }

        static Quaternion Holding(float go, int side) { return WheelTip * Quaternion.Euler(0f, 0f, go) * Quaternion.LookRotation(new Vector3(-side * 0.35f, 0.25f, 1f), new Vector3(side, 0.15f, 0f)); }

        void Place(Arm a, WheelHands.Hand on, float lever, float stretch)
        {
            // Round the rim: the hand's own upright is 9 o'clock for the left hand and 3 o'clock for the right one.
            float at = on.Now, turned = a.Side < 0 ? at - 180f : at, rad = at * Mathf.Deg2Rad;
            Vector3 outward = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f);
            Quaternion around = Quaternion.Euler(0f, 0f, turned);
            // It rolls round the rim so that the wrist faces the arm it hangs on, and as far as a wrist goes.
            Vector3 toArm = Quaternion.Inverse(WheelTip * around) * (a.Shoulder + new Vector3(a.Side * 0.05f, -0.10f, 0f) - (WheelAt + WheelTip * (outward * Rim)));
            float roll = Mathf.Clamp(Mathf.Atan2(-toArm.x, -toArm.z) * Mathf.Rad2Deg, -38f, 38f) * 0.8f;
            Quaternion turn = WheelTip * around * Quaternion.Euler(0f, roll, 0f) * Quaternion.Euler(-HandShape.Slant, 0f, 0f);
            Vector3 place = WheelAt + WheelTip * (outward * (Rim + 0.022f * on.Lift) + new Vector3(0f, 0f, -0.048f * on.Lift));
            if (stretch > 0f) { place += WheelTip * new Vector3(-0.012f, 0f, 0.004f) * stretch; }
            float closed = 1f - 0.85f * on.Lift;
            if (lever > 0f)
            {
                // Palm down over the knob, coming in from above it.
                Quaternion over = Quaternion.LookRotation(new Vector3(0.12f, -0.10f, 1f), new Vector3(-1f, 0f, 0.12f));
                turn = Quaternion.Slerp(turn, over, lever); place = Vector3.Lerp(place, GearKnob, lever) + new Vector3(0f, 0.05f, -0.05f) * Mathf.Sin(lever * Mathf.PI);
                closed = Mathf.Lerp(closed, 0.55f, lever) - 0.35f * Mathf.Sin(lever * Mathf.PI);
            }
            a.Hand.Root.localPosition = place; a.Hand.Root.localRotation = turn;
            a.Hand.Close(Mathf.Min(closed, 1f - 0.9f * stretch), stretch);

            // The arm: from a shoulder that gives a little when the hand is far away.
            Vector3 wrist = a.Hand.WristAt, rest = WheelAt + new Vector3(a.Side * Rim, 0f, -0.07f), shoulder = a.Shoulder + (wrist - rest) * 0.14f, way = wrist - shoulder; float far = way.magnitude - (UpperArm + LowerArm) * 0.985f;
            if (far > 0f) shoulder += way.normalized * far;
            Vector3 elbow = PedestrianFigure.Elbow(shoulder, wrist, UpperArm, LowerArm, new Vector3(a.Side * 0.75f, -1f, -0.1f));
            a.Upper.localPosition = shoulder; a.Upper.localRotation = Quaternion.LookRotation(elbow - shoulder, Vector3.up);
            a.Lower.localPosition = elbow; a.Lower.localRotation = Quaternion.LookRotation(wrist - elbow, turn * Vector3.left);
            a.Hand.Follow(elbow);
        }

        void Instruct(float wheel, float dt)
        {
            taking = Mathf.MoveTowards(taking, InstructorSteers ? 1f : 0f, dt / (InstructorSteers ? 0.6f : 1.1f));
            float take = Ease(taking), breath = Mathf.Sin(Time.time * 1.5f);
            if (Time.time >= nextGlance)
            {
                // Mostly the road; now and then the mirror, the learner, or the side street.
                bool away = glanceTo == 0f; float which = Random.value;
                glanceTo = !away ? 0f : which < 0.4f ? -24f : which < 0.7f ? -52f : 34f;
                nextGlance = Time.time + (away ? Random.Range(0.7f, 1.6f) : Random.Range(2.5f, 7f));
            }
            glance = Mathf.SmoothDamp(glance, InstructorSteers ? -9f : glanceTo, ref glanceSpeed, 0.16f, 400f, Mathf.Max(dt, 1e-4f));

            // Their hand takes the wheel high on their own side, above the learner's, and goes a little way with it.
            holds.RightMost = InstructorSteers || taking > 0f ? 14f : 62f;
            rimHold = 7f + 19f * (float)System.Math.Tanh((wheel * 0.5f - 7f) / 19f);   // slides more the further it turns
            float at = (44f + rimHold) * Mathf.Deg2Rad; Vector3 outward = new Vector3(Mathf.Cos(at), Mathf.Sin(at), 0f);
            Vector3 rim = WheelAt + WheelTip * (outward * (Rim + 0.006f) + new Vector3(0f, 0f, -0.020f));
            Quaternion grab = Quaternion.LookRotation(new Vector3(-0.62f, -0.12f, 0.78f), new Vector3(0.10f, 0.92f, 0.30f));
            Vector3 lapLeft = new Vector3(0.295f, 0.700f + breath * 0.0015f, 1.425f), lapRight = new Vector3(0.485f, 0.704f + breath * 0.0015f, 1.405f);
            instructor.Sit(new PedestrianFigure.Seated
            {
                Hips = new Vector3(0.38f, 0.588f, 1.17f), Lean = Mathf.Lerp(21f, 0f, take) + breath * 0.35f, Twist = 24f * take, Tip = 17f * take,
                LookTurn = glance, LookDown = 3f + 6f * Ease((-glance - 24f) / 28f),
                LeftHand = Vector3.Lerp(lapLeft, rim - grab * Vector3.forward * 0.072f + grab * Vector3.up * 0.020f, take) + new Vector3(0f, 0.06f, 0f) * Mathf.Sin(take * Mathf.PI),
                RightHand = lapRight,
                LeftTurn = Quaternion.Slerp(Quaternion.LookRotation(new Vector3(0.22f, -0.10f, 1f), Vector3.up), grab, take), RightTurn = Quaternion.LookRotation(new Vector3(-0.20f, -0.10f, 1f), Vector3.up)
            });
            Stretch(slack, BeltPillar, crew.InverseTransformPoint(worn.TransformPoint(Across[0])), new Vector3(0.6f, 1f, 0f));
            Stretch(tail, crew.InverseTransformPoint(worn.TransformPoint(Across[Across.Length - 1])), Buckled, new Vector3(-0.35f, 0.2f, 1f));
        }

        static void Stretch(Transform t, Vector3 from, Vector3 to, Vector3 outward)
        {
            t.localPosition = from; t.localRotation = Quaternion.LookRotation(to - from, outward); t.localScale = new Vector3(1f, 1f, (to - from).magnitude);
        }
    }
}
