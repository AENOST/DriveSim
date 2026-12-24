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
        /// <summary>The instructor is saying something right now. Set by VoicePlayer.</summary>
        public static bool TeacherTalks;

        // ---- LOOK: the Visual lane (Gemini) may change anything between here and END LOOK. Rules: docs/agents/figures.md
        static readonly Color Sleeve = new Color(0.23f, 0.31f, 0.27f), Cuff = new Color(0.19f, 0.26f, 0.225f), Jeans = new Color(0.20f, 0.25f, 0.34f), Belt = new Color(0.07f, 0.072f, 0.078f);
        const string InstructorBody = "instructor";   // the voice is a woman's (scripts/generate-voice.js)
        const float InstructorSize = 0.93f;
        const string LearnerBody = "learner"; const float LearnerSize = 0.92f;
        // ---- END LOOK

        const float GrabRoll = 48f, Rim = 0.185f, UpperArm = 0.29f, LowerArm = 0.262f;
        static readonly Vector3 GearKnob = new Vector3(-0.01f, 0.727f, 1.452f);
        // The steering wheel's middle and how it leans: the cabin's own, and the car's as seen from outside.
        static readonly Vector3 WheelAt = new Vector3(-0.37f, 0.91f, 1.60f); static readonly Quaternion WheelTip = Quaternion.Euler(22f, 0f, 0f);

        sealed class Arm { public HandShape.Hand Hand; public Transform Upper, Lower; public Vector3 Shoulder; public int Side; }
        readonly WheelHands holds = new WheelHands();
        Arm leftArm, rightArm; PedestrianFigure instructor, driver;
        Indicator lastInd; bool lastReverse, lastDrive, peopleReady; float flick = 9f, toLever = 9f;
        float taking, glance, glanceTo, glanceSpeed, nextGlance, rimHold, body;

        /// <summary>Whoever sits in the car, seen from inside and outside.</summary>
        void Board()
        {
            instructor = Take(InstructorBody, "instructor", InstructorSize); if (instructor != null) { teacherBelt = Buckle(instructor, Across, 1); for (int i = 0; i < 2; i++) { teacherHands[i] = new HandShape.Hand(crew, i == 1); teacherHands[i].Root.localScale = Vector3.one * 0.90f; } }
            driver = Take(LearnerBody, "learner", LearnerSize); if (driver != null) learnerBelt = Buckle(driver, AcrossLearner, -1);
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

        // The belts, in each figure's own measures at rest: from the shoulder at the door down to the hip at the buckle.
        static readonly Vector3[] Across = { new Vector3(0.140f, 1.376f, -0.062f), new Vector3(0.130f, 1.372f, -0.014f), new Vector3(0.112f, 1.338f, 0.028f), new Vector3(0.090f, 1.305f, 0.056f), new Vector3(0.070f, 1.272f, 0.088f), new Vector3(0.046f, 1.235f, 0.112f),
            new Vector3(0.002f, 1.168f, 0.124f), new Vector3(-0.043f, 1.098f, 0.124f), new Vector3(-0.088f, 1.028f, 0.122f), new Vector3(-0.118f, 0.982f, 0.113f) };
        static readonly Vector3 BeltPillar = new Vector3(0.690f, 1.13f, 0.905f), Buckled = new Vector3(0.248f, 0.635f, 1.245f);
        static readonly Vector3[] OverLap = { new Vector3(0.212f, 0.560f, 1.19f), Buckled, new Vector3(0.290f, 0.692f, 1.298f), new Vector3(0.380f, 0.702f, 1.312f), new Vector3(0.470f, 0.692f, 1.298f), new Vector3(0.520f, 0.655f, 1.255f), new Vector3(0.548f, 0.560f, 1.19f) };
        static readonly Vector3[] AcrossLearner = { new Vector3(-0.150f, 1.512f, -0.060f), new Vector3(-0.150f, 1.512f, -0.030f), new Vector3(-0.150f, 1.503f, 0.000f), new Vector3(-0.150f, 1.478f, 0.032f), new Vector3(-0.133f, 1.448f, 0.058f), new Vector3(-0.112f, 1.413f, 0.083f), new Vector3(-0.090f, 1.373f, 0.110f), new Vector3(-0.066f, 1.333f, 0.131f), new Vector3(-0.038f, 1.283f, 0.150f), new Vector3(-0.006f, 1.223f, 0.166f), new Vector3(0.028f, 1.153f, 0.169f), new Vector3(0.062f, 1.083f, 0.160f), new Vector3(0.092f, 1.023f, 0.152f), new Vector3(0.115f, 0.978f, 0.142f) };

        /// <summary>One seat belt. side: 1 for the right seat, -1 for the left one, where everything is the other way round.</summary>
        class SeatBelt { public Vector3[] Across; public int Side; public Transform Worn, Slack, Tail, Lap; }
        SeatBelt teacherBelt, learnerBelt;

        SeatBelt Buckle(PedestrianFigure who, Vector3[] across, int side)
        {
            Material web = Mat(Belt, false, 0.12f, Grain.Cloth); var s = new ShapeSink(); var b = new SeatBelt { Across = across, Side = side, Worn = who.Worn("seat belt") };
            for (int i = 0; i + 1 < across.Length; i++) { Vector3 d = (across[i + 1] - across[i]).normalized * 0.004f; Beam(s, web, across[i] - d, across[i + 1] + d, 0.044f, 0.004f); }
            s.Flush(b.Worn);
            b.Lap = Child("seat belt lap", crew, Vector3.zero, Quaternion.identity);
            for (int i = 0; i + 1 < OverLap.Length; i++) { Vector3 from = Seated(OverLap[i], side), to = Seated(OverLap[i + 1], side), d = (to - from).normalized * 0.005f; Beam(s, web, from - d, to + d, 0.044f, 0.004f); }
            s.Round(Mat(Dark, false, 0.2f), Seated(new Vector3(0.216f, 0.585f, 1.20f), side), new Vector3(0.030f, 0.085f, 0.055f), 0.008f);   // the buckle
            s.Flush(b.Lap);
            // From the pillar to the shoulder, and from the belly to the buckle: one metre long, stretched to fit.
            b.Slack = Child("seat belt slack", crew, Vector3.zero, Quaternion.identity); b.Tail = Child("seat belt tail", crew, Vector3.zero, Quaternion.identity);
            s.Box(web, new Vector3(0f, 0f, 0.5f), new Vector3(0.044f, 0.003f, 1f)); s.Flush(b.Slack);
            s.Box(web, new Vector3(0f, 0f, 0.5f), new Vector3(0.044f, 0.003f, 1f)); s.Flush(b.Tail);
            return b;
        }

        static void Wear(SeatBelt b, bool on) { b.Slack.gameObject.SetActive(on); b.Tail.gameObject.SetActive(on); b.Lap.gameObject.SetActive(on); }

        static Vector3 Seated(Vector3 p, int side) { return new Vector3(p.x * side, p.y, p.z); }

        void Fit(SeatBelt b)
        {
            Stretch(b.Slack, Seated(BeltPillar, b.Side), crew.InverseTransformPoint(b.Worn.TransformPoint(b.Across[0])), new Vector3(0.6f * b.Side, 1f, 0f));
            Stretch(b.Tail, crew.InverseTransformPoint(b.Worn.TransformPoint(b.Across[b.Across.Length - 1])), Seated(Buckled, b.Side), new Vector3(-0.35f * b.Side, 0.2f, 1f));
        }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * t * (t * (6f * t - 15f) + 10f); }

        void MoveArms(float wheel, Indicator ind, bool reverse)
        {
            float dt = Time.deltaTime;
            bool drive = Runner.CarStep == CarStartStep.Drive;
            if (!peopleReady) { lastInd = ind; lastReverse = reverse; lastDrive = drive; peopleReady = true; }
            if (ind != lastInd && ind != Indicator.Off) flick = 0f;
            if (reverse != lastReverse || (drive && !lastDrive)) toLever = 0f;   // R, or D when setting off
            lastInd = ind; lastReverse = reverse; lastDrive = drive; flick += dt; toLever += dt;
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
            Fit(learnerBelt);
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

        // ---- the instructor's movements. A person's parts never start and stop together: the eyes go first, then the hand, then the
        // back follows it. The body gives with the car, and nothing is ever quite still.
        readonly HandShape.Hand[] teacherHands = new HandShape.Hand[2];
        float letGoFor = 9f, lean, leanSpeed, roll, rollSpeed, turnIn, turnSpeed, talk, talkSpeed, lastSpeed, lastHeading, shift, shiftTo, nextShift; bool swayReady;

        /// <summary>How the car throws the people in it about: forwards when it brakes, outwards in a bend.</summary>
        void Sway(float dt)
        {
            var ego = Runner.Sim.Ego; float speed = (float)ego.Speed, heading = (float)ego.Heading;
            if (!swayReady || dt <= 0f || dt > 0.2f) { swayReady = true; lastSpeed = speed; lastHeading = heading; return; }
            float turned = Mathf.DeltaAngle(lastHeading * Mathf.Rad2Deg, heading * Mathf.Rad2Deg) * Mathf.Deg2Rad / dt, push = (speed - lastSpeed) / dt; lastSpeed = speed; lastHeading = heading;
            lean = Mathf.SmoothDamp(lean, Mathf.Clamp(push, -8f, 4f) * 0.9f, ref leanSpeed, 0.32f, 60f, dt);          // degrees
            roll = Mathf.SmoothDamp(roll, Mathf.Clamp(turned * speed, -5f, 5f) * 0.8f, ref rollSpeed, 0.38f, 60f, dt);   // a left turn throws to the right
            turnIn = Mathf.SmoothDamp(turnIn, Mathf.Clamp(-turned * Mathf.Rad2Deg * 0.9f, -32f, 32f), ref turnSpeed, 0.35f, 200f, dt);   // and one looks into it
        }

        /// <summary>Slow, uneven wandering between -1 and 1.</summary>
        static float Drift(float row, float often) { return Mathf.PerlinNoise(Time.time * often, row) * 2f - 1f; }

        void Instruct(float wheel, float dt)
        {
            Sway(dt);
            if (InstructorSteers) letGoFor = 0f; else letGoFor += dt;
            // Taking hold: the hand is there after 0.55 s, the back a little later. Letting go: the fingers first, then the arm, slower.
            float want = InstructorSteers ? 1f : 0f;
            taking = Mathf.MoveTowards(taking, want, letGoFor > 0f && letGoFor < 0.18f ? 0f : dt / (InstructorSteers ? 0.55f : 1.15f));
            body = Mathf.MoveTowards(body, want, dt / (InstructorSteers ? 0.80f : 1.40f));
            float take = Ease(taking), with = Ease(body), breath = Mathf.Sin(Time.time * 1.45f) + 0.25f * Mathf.Sin(Time.time * 0.61f);
            talk = Mathf.SmoothDamp(talk, TeacherTalks ? 1f : 0f, ref talkSpeed, 0.25f, 9f, Mathf.Max(dt, 1e-4f));
            if (Time.time >= nextGlance)
            {
                // Mostly the road; now and then the mirror, the learner, or the side street. More often the learner while talking.
                bool away = glanceTo == 0f; float which = Random.value - talk * 0.25f;
                glanceTo = !away ? 0f : which < 0.35f ? -46f - Random.value * 10f : which < 0.7f ? -20f - Random.value * 6f : 26f + Random.value * 14f;
                nextGlance = Time.time + (away ? Random.Range(0.6f, 1.5f) : Random.Range(2.2f, 6.5f));
            }
            if (Time.time >= nextShift) { shiftTo = Random.Range(-1f, 1f); nextShift = Time.time + Random.Range(6f, 15f); }   // sits a little differently
            shift = Mathf.MoveTowards(shift, shiftTo, dt * 0.55f);
            // A big glance is quicker than a small one is slow: about the same time for both, as heads do.
            glance = Mathf.SmoothDamp(glance, InstructorSteers ? -7f : glanceTo + (glanceTo == 0f ? turnIn : 0f), ref glanceSpeed, 0.13f, 420f, Mathf.Max(dt, 1e-4f));

            // The left hand takes the wheel low on their own side, under the learner's, where the arm comes straight to it, and goes with it as far as an arm does.
            rimHold = 20f * (float)System.Math.Tanh(wheel * 0.55f / 20f);
            holds.Right.Low = InstructorSteers || taking > 0f ? rimHold + 14f : -52f;   // the learner's hand makes room above it
            float at = -24f + rimHold, rad = at * Mathf.Deg2Rad; Vector3 outward = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f);
            float closed = Mathf.Clamp01((taking - 0.80f) / 0.20f), off = 1f - Ease(closed);
            Quaternion grab = WheelTip * Quaternion.Euler(0f, 0f, at - 180f) * Quaternion.Euler(0f, GrabRoll, 0f) * Quaternion.Euler(-HandShape.Slant, 0f, 0f);
            Vector3 rim = WheelAt + WheelTip * (outward * (Rim + 0.030f * off) + new Vector3(0f, 0f, -0.020f * off));
            // The hands lie on the thighs, palms down; a small lift while talking, and with every change of how one sits.
            float beat = talk * Mathf.Max(0f, Drift(3.7f, 0.9f)), stir = Mathf.Sin(Mathf.Clamp01(Mathf.Abs(shiftTo - shift)) * Mathf.PI) * 0.010f;
            Quaternion restLeft = Quaternion.LookRotation(new Vector3(0.30f, -0.16f + 0.5f * beat, 1f), new Vector3(1f, -0.10f - 0.5f * beat, -0.3f)), restRight = Quaternion.LookRotation(new Vector3(-0.28f, -0.16f, 1f), new Vector3(-1f, -0.10f, -0.28f));
            Vector3 lapLeft = new Vector3(0.300f + shift * 0.008f, 0.712f + breath * 0.0012f + stir + beat * 0.08f, 1.440f - beat * 0.03f), lapRight = new Vector3(0.485f + shift * 0.006f, 0.712f + breath * 0.0012f + stir * 0.6f, 1.425f);
            // Up and forward in an arc over the gear lever, the hand opening on the way and closing when it is there.
            Vector3 arc = new Vector3(0.02f, 0.085f, -0.045f) * Mathf.Sin(take * Mathf.PI);
            Put(teacherHands[0], Vector3.Lerp(lapLeft, rim, take) + arc, Quaternion.Slerp(restLeft, grab, Ease(taking * 1.15f)), taking > 0f ? closed * 0.97f : 0.12f + 0.10f * Drift(1.3f, 0.23f), Mathf.Sin(Mathf.Clamp01(taking / 0.85f) * Mathf.PI) * 0.55f);
            Put(teacherHands[1], lapRight, restRight, 0.16f + 0.10f * Drift(8.1f, 0.19f), 0f);
            instructor.Sit(new PedestrianFigure.Seated
            {
                Hips = new Vector3(0.38f + shift * 0.006f, 0.588f, 1.17f),
                Lean = Mathf.Lerp(20f + shift * 1.2f, 1f, with) + lean + breath * 0.40f,
                Twist = Mathf.Lerp(glance * 0.12f + shift * 1.5f, 24f, with), Tip = 10f * with + roll * -0.7f + Drift(5.5f, 0.17f) * 0.6f,
                LookTurn = glance + Drift(2.2f, 0.45f) * 1.8f,
                LookDown = 3f + 5f * Ease((-glance - 24f) / 28f) - lean * 0.6f + Drift(4.4f, 0.38f) * 1.3f + talk * Drift(6.6f, 1.7f) * 3.2f + 3f * with,
                LookTilt = roll * 0.5f + Drift(7.7f, 0.21f) * 1.6f + talk * Drift(9.9f, 0.7f) * 2.5f,
                LeftHand = teacherHands[0].WristAt, RightHand = teacherHands[1].WristAt,
                LeftOut = Vector3.Lerp(new Vector3(-0.75f, -0.75f, -0.4f), new Vector3(0.45f, -1f, 0.10f), take), RightOut = new Vector3(0.75f, -0.75f, -0.4f),
                LeftTurn = teacherHands[0].Root.localRotation, RightTurn = teacherHands[1].Root.localRotation
            });
            for (int i = 0; i < 2; i++) teacherHands[i].Follow(crew.InverseTransformPoint(instructor.ElbowNow(i)));
            Fit(teacherBelt);
        }

        static void Put(HandShape.Hand h, Vector3 at, Quaternion turn, float closed, float reach) { h.Root.localPosition = at; h.Root.localRotation = turn; h.Close(closed, reach); }

        static void Stretch(Transform t, Vector3 from, Vector3 to, Vector3 outward)
        {
            t.localPosition = from; t.localRotation = Quaternion.LookRotation(to - from, outward); t.localScale = new Vector3(1f, 1f, (to - from).magnitude);
        }
    }
}
