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

    public struct VehicleState
    {
        public Vec2 Pos; public double Heading, Speed, Accel;   // rad, m/s, m/s^2 (last step, signed)
    }

    public sealed class VehicleParams
    {
        public double WheelBase = 2.7;           // m
        public double MaxSteerRad = 0.55;        // ~31 degrees at standstill
        public double SteerSpeedRef = 12;        // m/s: steering authority halves roughly here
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
            double delta = inp.Steer * p.MaxSteerRad / (1.0 + (v / p.SteerSpeedRef) * (v / p.SteerSpeedRef));
            double yaw = v / p.WheelBase * Math.Tan(delta);
            double yawMax = grip / Math.Max(v, 1.0);                      // v * yaw <= mu * g
            if (yaw > yawMax) yaw = yawMax; else if (yaw < -yawMax) yaw = -yawMax;
            double h = s.Heading + yaw * dt;
            var n = new VehicleState
            {
                Heading = h, Speed = v, Accel = a,
                Pos = new Vec2(s.Pos.X + v * Math.Cos(h) * dt, s.Pos.Y + v * Math.Sin(h) * dt)
            };
            return n;
        }
    }
}
