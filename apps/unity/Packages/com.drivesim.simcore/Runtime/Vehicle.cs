// Arcade-realistic vehicle: kinematic bicycle for steering, friction-limited longitudinal dynamics.
// Fixed timestep only (no variable dt), so a run is a pure function of (track, seed, input stream).
using System;

namespace DriveSim.Sim
{
    public struct VehicleInput
    {
        public double Throttle, Brake, Steer;   // 0..1, 0..1, -1..1 (positive = left)
        public VehicleInput(double throttle, double brake, double steer) { Throttle = throttle; Brake = brake; Steer = steer; }
        public VehicleInput Clamped()
        {
            return new VehicleInput(Clamp(Throttle, 0, 1), Clamp(Brake, 0, 1), Clamp(Steer, -1, 1));
        }
        static double Clamp(double v, double lo, double hi) { return double.IsNaN(v) ? 0 : (v < lo ? lo : (v > hi ? hi : v)); }
    }

    /// <summary>
    /// Pos is the REAR AXLE, not the middle of the car. That is the reference the kinematic bicycle model
    /// below integrates, and it is why a turn swings the nose out while the back wheels cut the corner.
    /// Anything drawing a car body from this has to place the rear axle on Pos, or the car will appear to
    /// pivot about its own middle. The front axle is Pos + WheelBase * (cos Heading, sin Heading).
    /// </summary>
    public struct VehicleState
    {
        public Vec2 Pos; public double Heading, Speed, Accel;   // rad, m/s, m/s^2 (last step, signed)
        public double SteerAngle;                               // rad, current road-wheel angle (positive = left)
    }

    public sealed class VehicleParams
    {
        public double WheelBase = 2.7;           // m
        public double MaxSteerRad = 0.55;        // ~31 degrees at standstill
        public double SteerSpeedRef = 12;        // m/s: steering authority halves roughly here
        // The wheels take time to move. Without this the angle tracks the input exactly, so a keyboard
        // (which is instantly -1 or 1) snaps to full lock in a single tick and the car darts sideways.
        public double SteerRateRadPerS = 1.6;    // winding on: centre to full lock in about a third of a second
        public double SteerReturnRateRadPerS = 2.6;  // letting go: the wheel self-centres faster than you turn it
        public double MaxAccel = 3.0;            // m/s^2 on full throttle (before friction cap)
        public double Gravity = 9.81;
        public double DragCoeff = 0.0004;        // 1/m
        public double RollingDecel = 0.15;       // m/s^2 coasting
    }

    public static class VehicleModel
    {
        public static VehicleState Step(VehicleState s, VehicleInput raw, double friction, double dt, VehicleParams p)
        {
            var inp = raw.Clamped();
            double grip = friction * p.Gravity;                          // max longitudinal acceleration the tyres can transmit
            double drive = Math.Min(inp.Throttle * p.MaxAccel, grip);
            double brake = inp.Brake * grip;
            double a = drive - brake - p.DragCoeff * s.Speed * s.Speed - (s.Speed > 0.01 ? p.RollingDecel : 0.0);
            double v = s.Speed + a * dt;
            if (v < 0) { v = 0; a = -s.Speed / dt; }                      // no reversing in v1
            // steering authority falls with speed; lateral grip caps the yaw rate (understeer on ice)
            double maxDelta = p.MaxSteerRad / (1.0 + (v / p.SteerSpeedRef) * (v / p.SteerSpeedRef));
            double target = inp.Steer * maxDelta;
            // Move the wheels toward where the driver is asking, at a finite rate, from where they already
            // are. This is what makes a turn something you lean into rather than something that snaps on.
            bool unwinding = Math.Abs(target) < Math.Abs(s.SteerAngle);
            double step = (unwinding ? p.SteerReturnRateRadPerS : p.SteerRateRadPerS) * dt;
            double delta = MoveToward(s.SteerAngle, target, step);
            // Speeding up shrinks the authority, so an angle held from slower may now be out of range.
            if (delta > maxDelta) delta = maxDelta; else if (delta < -maxDelta) delta = -maxDelta;
            double yaw = v / p.WheelBase * Math.Tan(delta);
            double yawMax = grip / Math.Max(v, 1.0);                      // v * yaw <= mu * g
            if (yaw > yawMax) yaw = yawMax; else if (yaw < -yawMax) yaw = -yawMax;
            double h = s.Heading + yaw * dt;
            var n = new VehicleState
            {
                Heading = h, Speed = v, Accel = a, SteerAngle = delta,
                Pos = new Vec2(s.Pos.X + v * Math.Cos(h) * dt, s.Pos.Y + v * Math.Sin(h) * dt)
            };
            return n;
        }

        static double MoveToward(double current, double target, double maxStep)
        {
            double d = target - current;
            if (d > maxStep) return current + maxStep;
            if (d < -maxStep) return current - maxStep;
            return target;
        }
    }
}
