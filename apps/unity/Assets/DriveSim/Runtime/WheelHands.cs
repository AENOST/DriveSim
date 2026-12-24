// Where a driver's two hands are on the steering wheel (Kirill, 2026-12-24: hands you can see when you steer). They hold
// at a quarter to three and go round with the wheel; a hand that has come as far as an arm comfortably does lets go
// and takes a new hold further back, while the other one keeps the wheel - so they never cross, the way it is taught.
// When the wheel is straight again they find their way home. Plain numbers, no Unity objects: DriverCockpit.People
// draws what this says.
//
// Angles are degrees round the wheel as the driver sees it, counter-clockwise from three o'clock, and stay where they
// are when the wheel turns.
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class WheelHands
    {
        public sealed class Hand
        {
            public float Home, Low, High;
            /// <summary>Where on the rim it is, or, on its way to a new hold, where it is going from and to.</summary>
            public float At, From, To;
            /// <summary>0..1 on the way to a new hold; 1 = holding.</summary>
            public float Way = 1f;
            // How fast the rim went when it let go, and goes now: it leaves with the wheel and lands with it, never with a jerk.
            internal float Leaving, Landing, Grip = 1f;
            public bool Holds { get { return Way >= 1f; } }
            /// <summary>Where it is now.</summary>
            public float Now
            {
                get
                {
                    if (Holds) return At;
                    float t = Way, u = 1f - t;
                    return From * (1f + 2f * t) * u * u + To * t * t * (3f - 2f * t) + Leaving * t * u * u - Landing * t * t * u;
                }
            }
            /// <summary>How far off the rim it is, 0..1: leaves and lands softly.</summary>
            public float Lift { get { if (Holds) return 0f; float s = Mathf.Sin(Way * Mathf.PI); return s * s; } }
            internal void Go(float to, float speed) { From = At; To = to; Way = 0f; Leaving = Landing = speed; }
        }

        public readonly Hand Left = new Hand { Home = 171f, Low = 118f, High = 232f, At = 171f };
        public readonly Hand Right = new Hand { Home = 9f, Low = -52f, High = 62f, At = 9f };
        const float NewHold = 0.50f, Slack = 16f;   // seconds; how much further than comfortable a hand goes while it waits
        const float Most = 135f;   // the most speed a hand takes with it from the wheel, degrees per new hold
        const float Early = 16f;   // it lets go this much before its limit, since it swings on a little
        float wheel, still, steady; bool primed;
        /// <summary>The highest the right hand may hold: lower while the instructor holds the wheel above it.</summary>
        public float RightMost = 62f;

        /// <summary>wheel: how far the steering wheel is turned, degrees, positive to the left. busy: the hand is doing
        /// something else (the gear lever), so the other one must not let go.</summary>
        public void Step(float wheelNow, float dt, bool leftBusy, bool rightBusy)
        {
            if (!primed || Mathf.Abs(wheelNow - wheel) > 200f) { wheel = wheelNow; primed = true; }
            if (dt <= 0f) return;
            float turned = wheelNow - wheel; wheel = wheelNow;
            still = Mathf.Abs(wheelNow) < 14f && Mathf.Abs(turned) < 40f * dt ? still + dt : 0f;
            steady = Mathf.Abs(turned) < 25f * dt ? steady + dt : 0f;
            Right.High = Mathf.MoveTowards(Right.High, RightMost, 90f * dt);
            One(Left, Right, turned, dt, rightBusy); One(Right, Left, turned, dt, leftBusy);
        }

        void One(Hand h, Hand other, float turned, float dt, bool otherBusy)
        {
            float speed = Mathf.Clamp(turned / dt * NewHold, -Most, Most);
            if (!h.Holds)
            {
                h.Landing = speed; h.Way = Mathf.Min(1f, h.Way + dt / NewHold);
                if (h.Holds) { h.At = h.To; h.Grip = 1f; }
                return;
            }
            // Beyond what an arm can do the rim slides through the hand: more and more, not all at once.
            float beyond = turned > 0f ? h.At - h.High : h.Low - h.At;
            h.Grip = Mathf.MoveTowards(h.Grip, 1f - Mathf.Clamp01(beyond / Slack), 10f * dt);
            h.At += turned * h.Grip;
            if (otherBusy || !other.Holds) return;   // one hand always keeps the wheel
            if (turned > 0f && beyond > -Early) h.Go(h.Low + Early + 2f, speed * h.Grip);
            else if (turned < 0f && beyond > -Early) h.Go(h.High - Early - 2f, speed * h.Grip);
            // Straight again, or round a long bend with the wheel held: back to where the dials are free to be seen.
            else if (still > 0.35f && Mathf.Abs(h.At - h.Home) > 12f || steady > 0.8f && Mathf.Abs(h.At - h.Home) > 28f || h.At > h.High) h.Go(h.Home, speed * h.Grip);
        }
    }

    /// <summary>A steering wheel turned by arms: it follows what it is told, but gathers speed and slows down softly and never
    /// spins faster than hands can. For the eye only; the car itself answers at once.</summary>
    public sealed class SoftWheel
    {
        const float Quick = 7f, Fastest = 270f;   // how eagerly it follows (1/s), degrees a second
        const float Lock = 270f;                    // it nears this at full lock: three quarters of a turn, so that hands need not hurry
        public float At { get; private set; }
        float speed; bool primed;

        public float Step(float to, float dt)
        {
            to = Lock * (float)System.Math.Tanh(to / Lock);   // true for the small turns of ordinary driving, held back in the big ones
            if (!primed) { At = to; speed = 0f; primed = true; }
            if (dt <= 0f) return At;
            // A spring that never overshoots, solved exactly, so it looks the same at 30 and at 240 pictures a second.
            float reach = Fastest * 2f / Quick, off = Mathf.Clamp(At - to, -reach, reach); to = At - off;
            float e = Mathf.Exp(-Quick * dt), j = (speed + Quick * off) * dt;
            At = to + (off + j) * e; speed = (speed - Quick * j) * e;
            return At;
        }

        /// <summary>Start afresh, without a turn, where the wheel is told to be next.</summary>
        public void Reset() { primed = false; }
    }
}
