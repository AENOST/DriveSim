// Arcade-realistic vehicle: kinematic bicycle for steering, friction-limited longitudinal dynamics.
// Fixed timestep only (no variable dt), so a run is a pure function of (track, seed, input stream).
using System;

namespace DriveSim.Sim
{
    public struct VehicleInput
    {
        public double Throttle, Brake, Steer;   // 0..1, 0..1, -1..1 (positive = left)
        /// <summary>Reverse gear (2026-12-11). The throttle then drives backwards, but only once the car has
        /// stopped rolling forwards - as in a real car, you stop before you change direction.</summary>
        public bool Reverse;
        /// <summary>The indicator, and whether the learner has switched the instructor's steering off. Neither moves the car:
        /// InstructorSteering reads them, and they are recorded so that a run replays (2026-12-23).</summary>
        public Indicator Signal; public bool NoSteeringHelp;
        public VehicleInput(double throttle, double brake, double steer) { Throttle = throttle; Brake = brake; Steer = steer; Reverse = false; Signal = Indicator.Off; NoSteeringHelp = false; }
        public VehicleInput(double throttle, double brake, double steer, bool reverse) { Throttle = throttle; Brake = brake; Steer = steer; Reverse = reverse; Signal = Indicator.Off; NoSteeringHelp = false; }
        public VehicleInput Clamped()
        {
            return new VehicleInput(Clamp(Throttle, 0, 1), Clamp(Brake, 0, 1), Clamp(Steer, -1, 1), Reverse) { Signal = Signal, NoSteeringHelp = NoSteeringHelp };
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
        /// <summary>Speed is signed: negative while reversing. Rules that ask "how fast" use its size.</summary>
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
        /// <summary>m/s^2 more when the driver is on neither pedal: the engine holds the car back. 0 = it just rolls, as every run
        /// before 2027-01-01 did; the game turns it on (Simulation.EnableEngineBraking).</summary>
        public double EngineDecel = 0;
        public double ReverseAccel = 1.5;        // m/s^2: reverse is a short, low gear
        public double ReverseMaxSpeed = 4.2;     // m/s, about 15 km/h
    }

    public static class VehicleModel
    {
        public static VehicleState Step(VehicleState s, VehicleInput raw, double friction, double dt, VehicleParams p)
        {
            var inp = raw.Clamped();
            double grip = friction * p.Gravity;                          // max longitudinal acceleration the tyres can transmit
            double v, a;
            if (!inp.Reverse && s.Speed >= 0)
            {
                // Forwards, exactly as before reverse existed (bit for bit: recorded runs replay unchanged).
                double drive = Math.Min(inp.Throttle * p.MaxAccel, grip);
                double brake = inp.Brake * grip;
                a = drive - brake - p.DragCoeff * s.Speed * s.Speed - (s.Speed > 0.01 ? p.RollingDecel : 0.0);
                // An automatic holds back less and less below 10 km/h: there it is about to creep, not stop.
                if (p.EngineDecel > 0 && inp.Throttle <= 0 && inp.Brake <= 0) a -= Math.Min(p.EngineDecel, grip) * Math.Min(1.0, s.Speed / (10 / 3.6));
                v = s.Speed + a * dt;
                if (v < 0) { v = 0; a = -s.Speed / dt; }                  // brakes stop the car, they do not reverse it
            }
            else
            {
                // Reverse gear, or rolling backwards. The gear only pulls when the car is standing or already going
                // its way; rolling the other way the throttle does nothing and the driver must brake to a stop.
                double dir = inp.Reverse ? -1 : 1;
                bool engaged = s.Speed * dir > -0.05;
                double drive = engaged ? Math.Min(inp.Throttle * (inp.Reverse ? p.ReverseAccel : p.MaxAccel), grip) : 0;
                if (inp.Reverse && -s.Speed >= p.ReverseMaxSpeed) drive = 0;
                double sp = Math.Abs(s.Speed);
                // Brakes, drag and rolling resistance act against the motion: they can stop the car, never turn it.
                double resist = inp.Brake * grip + p.DragCoeff * sp * sp + (sp > 0.01 ? p.RollingDecel : 0.0);
                v = s.Speed + dir * drive * dt;
                double m = v > 0 ? 1 : (v < 0 ? -1 : 0);
                if (m != 0) { double vr = v - m * resist * dt; v = vr * m < 0 ? 0 : vr; }
                a = (v - s.Speed) / dt;
            }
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
            double yawMax = grip / Math.Max(Math.Abs(v), 1.0);            // |v * yaw| <= mu * g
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
