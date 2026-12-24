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
            public bool Holds { get { return Way >= 1f; } }
            /// <summary>Where it is now, with the way to a new hold made soft at both ends.</summary>
            public float Now { get { return Holds ? At : Mathf.Lerp(From, To, Way * Way * (3f - 2f * Way)); } }
            /// <summary>How far off the rim it is, 0..1.</summary>
            public float Lift { get { return Holds ? 0f : Mathf.Sin(Way * Mathf.PI); } }
            internal void Go(float to) { From = At; To = to; Way = 0f; }
        }

        public readonly Hand Left = new Hand { Home = 171f, Low = 118f, High = 232f, At = 171f };
        public readonly Hand Right = new Hand { Home = 9f, Low = -52f, High = 62f, At = 9f };
        const float NewHold = 0.30f, Slack = 9f;   // seconds; how much further than comfortable a hand goes while it waits
        float wheel, still, steady; bool primed;
        /// <summary>The highest the right hand may hold: lower while the instructor holds the wheel above it.</summary>
        public float RightMost = 62f;

        /// <summary>wheel: how far the steering wheel is turned, degrees, positive to the left. busy: the hand is doing
        /// something else (the gear lever), so the other one must not let go.</summary>
        public void Step(float wheelNow, float dt, bool leftBusy, bool rightBusy)
        {
            if (!primed || Mathf.Abs(wheelNow - wheel) > 200f) { wheel = wheelNow; primed = true; }
            float turned = wheelNow - wheel; wheel = wheelNow;
            if (dt <= 0f) return;
            still = Mathf.Abs(wheelNow) < 14f && Mathf.Abs(turned) < 40f * dt ? still + dt : 0f;
            steady = Mathf.Abs(turned) < 25f * dt ? steady + dt : 0f;
            Right.High = RightMost;
            One(Left, Right, turned, dt, rightBusy); One(Right, Left, turned, dt, leftBusy);
        }

        void One(Hand h, Hand other, float turned, float dt, bool otherBusy)
        {
            if (!h.Holds)
            {
                h.Way = Mathf.Min(1f, h.Way + dt / NewHold);
                if (h.Holds) h.At = h.To;
                return;
            }
            // Beyond what an arm can do the rim slides through the hand.
            h.At = Mathf.Clamp(h.At + turned, Mathf.Min(h.At, h.Low - Slack), Mathf.Max(h.At, h.High + Slack));
            if (otherBusy || !other.Holds) return;   // one hand always keeps the wheel
            if (turned > 0f && h.At > h.High) h.Go(h.Low + 14f);
            else if (turned < 0f && h.At < h.Low) h.Go(h.High - 14f);
            // Straight again, or round a long bend with the wheel held: back to where the dials are free to be seen.
            else if (still > 0.25f && Mathf.Abs(h.At - h.Home) > 12f || steady > 0.7f && Mathf.Abs(h.At - h.Home) > 28f || h.At > h.High) h.Go(h.Home);
        }
    }
}
