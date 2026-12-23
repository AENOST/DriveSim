// How a person moves, as joint angles: a walk with the shape of a real one, standing, looking about, and being about to
// cross (Kirill, 2026-12-23: "make the pedestrians more realistic"). Only numbers, no scene objects: PedestrianFigure
// turns them into joint rotations, whichever body is being moved.
//
// The leg curves follow the usual textbook picture of level walking over one stride, from one heel strike to the next:
// the heel lands with a nearly straight leg, the knee gives a little under the weight, the foot rolls over and pushes
// off with the toes, and the knee bends most while the leg swings through. Angles in degrees.
using UnityEngine;

namespace DriveSim.Game
{
    public struct BodyPose
    {
        // Legs: thigh forward +, knee bent +, toes up +.
        public float HipL, HipR, KneeL, KneeR, AnkleL, AnkleR;
        // Arms: upper arm forward +, elbow bent +.
        public float ArmL, ArmR, ElbowL, ElbowR;
        // Trunk: turn right +, lean forward +, tip to the right +.
        public float HipsTurn, HipsTip, ChestTurn, Lean, ChestTip, HeadTurn, HeadNod;
        /// <summary>Metres the body moves over the standing leg, to the right.</summary>
        public float Sway;
    }

    /// <summary>What sets one person's way of moving apart from the next one's.</summary>
    public struct MotionStyle
    {
        public float ArmSwing, Elbow, Lean, HipSway, Tempo, Seed;
        public bool Phone;   // walks looking at a phone, except when crossing

        public static MotionStyle Of(System.Func<int, int> pick, bool old, bool child)
        {
            return new MotionStyle
            {
                ArmSwing = (0.65f + pick(50) * 0.01f) * (old ? 0.6f : child ? 1.15f : 1f), Elbow = 8f + pick(14),
                Lean = old ? 7f + pick(3) : pick(4), HipSway = 0.7f + pick(60) * 0.01f, Tempo = 0.95f + pick(11) * 0.01f,
                Seed = pick(1000) * 0.0137f, Phone = !old && !child && pick(12) == 0,
            };
        }
    }

    public static class PeopleMotion
    {
        // Twelve evenly spaced moments of a stride, starting where this leg's heel lands. The foot leaves the ground at 0.62.
        static readonly float[] Hip = { 28f, 25f, 17f, 8f, -1f, -8f, -10f, -3f, 12f, 25f, 31f, 30f };
        static readonly float[] Knee = { 4f, 14f, 17f, 12f, 6f, 6f, 16f, 40f, 60f, 56f, 32f, 8f };
        static readonly float[] Ankle = { 0f, -6f, 0f, 4f, 7f, 10f, 4f, -16f, -10f, -1f, 2f, 1f };

        /// <summary>A smooth closed curve through the twelve values (Catmull-Rom).</summary>
        static float Curve(float[] v, float at)
        {
            at = Mathf.Repeat(at, 1f) * v.Length; int i = (int)at % v.Length; float t = at - Mathf.Floor(at); int n = v.Length;
            float a = v[(i + n - 1) % n], b = v[i], c = v[(i + 1) % n], d = v[(i + 2) % n];
            return b + 0.5f * t * (c - a + t * (2f * a - 5f * b + 4f * c - d + t * (3f * (b - c) + d - a)));
        }

        public static float HipAt(float phase) { return Curve(Hip, phase); }
        public static float KneeAt(float phase) { return Curve(Knee, phase); }
        public static float AnkleAt(float phase) { return Curve(Ankle, phase); }

        /// <summary>phase: strides walked. walk: 0 standing, 1 walking. reach: how long the steps are, 1 = a relaxed
        /// 4.5 km/h. clock: seconds, for breathing and shifting weight. look, nod: where the head is turned, degrees.</summary>
        public static BodyPose At(float phase, float walk, float reach, float clock, float look, float nod, float phone, MotionStyle m)
        {
            float turn = phase * 2f * Mathf.PI, stand = 1f - walk, legs = walk * reach;
            float left = Mathf.Cos(turn);   // 1 when the left heel lands, -1 when the right one does
            // Standing: the weight rests on one leg, and now and then moves to the other.
            float rest = Mathf.Clamp(Mathf.Sin(clock * 0.31f + m.Seed * 9f) * 2.2f, -1f, 1f) * stand;
            var p = new BodyPose
            {
                HipL = Curve(Hip, phase) * legs + Mathf.Max(0f, rest) * 6f, HipR = Curve(Hip, phase + 0.5f) * legs + Mathf.Max(0f, -rest) * 6f,
                KneeL = Curve(Knee, phase) * Mathf.Lerp(walk, legs, 0.5f) + 2f * stand + Mathf.Max(0f, rest) * 11f,
                KneeR = Curve(Knee, phase + 0.5f) * Mathf.Lerp(walk, legs, 0.5f) + 2f * stand + Mathf.Max(0f, -rest) * 11f,
                AnkleL = Curve(Ankle, phase) * walk + Mathf.Max(0f, rest) * 5f, AnkleR = Curve(Ankle, phase + 0.5f) * walk + Mathf.Max(0f, -rest) * 5f,
                HipsTurn = left * 4.5f * legs, HipsTip = Mathf.Sin(turn) * -2.6f * m.HipSway * walk + rest * 2f,
                // Over the leg that carries: the left one from its heel strike until the right heel lands.
                Sway = -Mathf.Sin(turn) * 0.018f * m.HipSway * walk + rest * 0.02f,
                Lean = (2f + m.Lean * 0.6f) * walk + m.Lean * 0.5f * stand + Mathf.Sin(clock * 1.5f + m.Seed) * 0.5f,
            };
            p.ChestTurn = -left * 7f * legs * m.ArmSwing;
            p.ChestTip = -p.HipsTip * 0.8f;
            // Arms go with the opposite leg, a little later than it, further forward than back; the elbow gives on the way forward.
            float swing = Mathf.Cos(turn + 0.25f) * 19f * legs * m.ArmSwing, idle = Mathf.Sin(clock * 0.8f + m.Seed * 3f) * 1.2f * stand;
            p.ArmL = -swing + 3f * walk + idle; p.ArmR = swing + 3f * walk - idle;
            p.ElbowL = m.Elbow * (0.6f + 0.4f * walk) + Mathf.Max(0f, -swing) * 0.7f; p.ElbowR = m.Elbow * (0.6f + 0.4f * walk) + Mathf.Max(0f, swing) * 0.7f;
            if (phone > 0f) { p.ArmR = Mathf.Lerp(p.ArmR, 24f, phone); p.ElbowR = Mathf.Lerp(p.ElbowR, 98f, phone); nod += 24f * phone; }
            // The head stays level and looks where it wants to, whatever the shoulders do under it; far round, they help.
            p.ChestTurn += look * 0.2f;
            p.HeadTurn = look - p.ChestTurn - p.HipsTurn; p.HeadNod = nod - p.Lean * 0.8f;
            return p;
        }
    }
}
