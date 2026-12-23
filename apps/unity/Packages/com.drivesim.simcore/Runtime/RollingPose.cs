// How a vehicle's body follows its path (2026-12-23, Kirill: "make so that npc cars move more natural while turning").
// The middle of the body is on the path, where the simulation has it, and the rear wheels only ever roll the way they
// point: they never slide sideways. That alone gives the rest of what a real car does - the nose swings a little wide,
// the rear wheels cut a little inside, a long vehicle more of both, and the body turns in and straightens up gradually
// even where the path itself has a corner. Drawing only: the simulation, its scoring and its replays do not use it.
using System;

namespace DriveSim.Sim
{
    public struct RollingPose
    {
        /// <summary>Which way the body points, radians, counter-clockwise from +x like every heading here.</summary>
        public double Heading;
        /// <summary>How far the front wheels are turned, radians, positive to the left.</summary>
        public double Steer;
        /// <summary>How sharply the body is turning, radians per metre driven, positive to the left.</summary>
        public double Curvature;
        /// <summary>Where the middle between the axles is.</summary>
        public Vec2 Mid;
        /// <summary>Metres rolled since the last call; 0 when it started over.</summary>
        public double Moved;
        double s; bool on;

        const double StepM = 0.25, LookM = 0.6, SteerM = 0.5;
        public const double MaxSteer = 0.72;   // 41 degrees, about full lock

        /// <summary>Drive on until the middle between the axles, 2 * halfBase apart, is at position to on the lane (past its
        /// end, straight on). A jump (just appeared, back in view, another lane) starts over from a few lengths back, so the pose is right at once.</summary>
        public void Follow(Lane lane, double to, double halfBase, bool restart)
        {
            double ds = to - s;
            if (lane.IsRing && ds < -lane.Length / 2) ds += lane.Length;
            bool over = restart || !on || ds < -0.05 || ds > 4;
            if (over)
            {
                ds = lane.IsRing ? 6 * halfBase : Math.Min(Math.Max(0, to), 6 * halfBase);
                Heading = Tangent(lane, to - ds); on = true;
            }
            if (ds > 0)
            {
                int n = Math.Max(1, (int)Math.Ceiling(ds / StepM)); double h = ds / n;
                for (int k = 1; k <= n; k++)
                    // The middle moves along the path; what of that is across the body turns it about the rear axle.
                    // Solved over the step, not stepped, so a long step cannot overshoot.
                    Heading += Turned(Slip(lane, to - ds + k * h), h / halfBase);
            }
            s = to; Moved = over ? 0 : Math.Max(0, ds); Mid = At(lane, to);
            double slip = Math.Max(-1.1, Math.Min(1.1, Slip(lane, to)));
            Curvature = Math.Sin(slip) / halfBase;
            // Hands take a moment: the wheels come round over half a metre or so, also where an older track's bend is
            // drawn with a few straight pieces.
            double steer = Math.Max(-MaxSteer, Math.Min(MaxSteer, Math.Atan(2 * Math.Tan(slip))));
            Steer = over ? steer : Steer + (steer - Steer) * (1 - Math.Exp(-Moved / SteerM));
        }

        // Exact turn over x half-wheelbases for the slip e in front of it: d(slip)/dx = -sin(slip).
        static double Turned(double e, double x) { return e - 2 * Math.Atan(Math.Tan(e / 2) * Math.Exp(-x)); }

        double Slip(Lane lane, double at)
        {
            double d = Tangent(lane, at) - Heading;
            while (d > Math.PI) d -= 2 * Math.PI; while (d < -Math.PI) d += 2 * Math.PI;
            return Math.Max(-3.0, Math.Min(3.0, d));
        }

        // A point on the lane, and straight on beyond either end of it.
        static Vec2 At(Lane lane, double at)
        {
            if (lane.IsRing) return lane.PointAt((at % lane.Length + lane.Length) % lane.Length);
            if (at >= 0 && at <= lane.Length) return lane.PointAt(at);
            double end = at < 0 ? 0 : lane.Length, inner = at < 0 ? Math.Min(1, lane.Length) : Math.Max(0, lane.Length - 1);
            Vec2 e = lane.PointAt(end), d = e - lane.PointAt(inner);
            return d.Length < 1e-9 ? e : e + d * (Math.Abs(at - end) / d.Length);
        }

        static double Tangent(Lane lane, double at)
        {
            Vec2 d = At(lane, at + LookM) - At(lane, at - LookM);
            return Math.Atan2(d.Y, d.X);
        }
    }
}
