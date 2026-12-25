// Input shaping for the touch controls (ADR-0014). Pure maths, no UnityEngine, so it is tested headless in
// SimCore.Tests like the rest of the sim. The Unity side only reads fingers and the accelerometer and hands
// the numbers here.
using System;

namespace DriveSim.Sim
{
    /// <summary>How the learner steers. Stored as an int in settings, so append only.</summary>
    public enum ControlScheme { Buttons = 0, Wheel = 1, Tilt = 2 }

    public static class InputShaping
    {
        /// <summary>Degrees the on-screen wheel turns to reach full lock. A real wheel turns ~540; a thumb cannot.</summary>
        public const double WheelFullLockDeg = 120;
        /// <summary>Phone tilt (accelerometer x, in g) that gives full lock, and the dead zone around level.</summary>
        public const double TiltFullLockG = 0.45, TiltDeadZoneG = 0.04;

        /// <summary>Wheel angle in degrees, counter-clockwise positive (screen y up), to sim steer (positive = left).</summary>
        public static double WheelSteer(double wheelDeg)
        {
            if (double.IsNaN(wheelDeg)) return 0;
            return Clamp(wheelDeg / WheelFullLockDeg);
        }

        /// <summary>
        /// Accelerometer x in g, landscape, positive when the right edge dips. Tilting right steers right, which is
        /// negative in the sim. The dead zone is removed rather than cut, so steering starts from zero at its edge
        /// instead of jumping.
        /// </summary>
        public static double TiltSteer(double accelX)
        {
            if (double.IsNaN(accelX)) return 0;
            double a = Math.Abs(accelX);
            if (a <= TiltDeadZoneG) return 0;
            double s = (a - TiltDeadZoneG) / (TiltFullLockG - TiltDeadZoneG);
            return -Math.Sign(accelX) * Math.Min(1, s);
        }

        /// <summary>
        /// Signed smallest angle from one finger direction to the next, in degrees, in (-180, 180]. The wheel sums
        /// these per frame, so a thumb can go past 180 without the wheel flipping to the other side.
        /// </summary>
        public static double DeltaDeg(double fromX, double fromY, double toX, double toY)
        {
            double a = Math.Atan2(fromY, fromX), b = Math.Atan2(toY, toX);
            double d = (b - a) * 180 / Math.PI;
            while (d <= -180) d += 360;
            while (d > 180) d -= 360;
            return d;
        }

        static double Clamp(double v) { return v < -1 ? -1 : (v > 1 ? 1 : v); }
    }

    public enum Indicator { Off = 0, Left = 1, Right = 2 }

    /// <summary>
    /// Blinker with a real car's self-cancel: it goes off once the wheels have turned that way and come back
    /// toward straight. What it is judged on is in Signalling.cs.
    /// </summary>
    public sealed class Blinker
    {
        /// <summary>Fraction of the steering input that must be passed for the turn to count, and the fraction that counts as back.</summary>
        public const double ArmAt = 0.35, CancelBelow = 0.10;

        /// <summary>And the car itself has turned this far (radians, about 20 degrees). The steering buttons are nothing or full
        /// lock, so without this one tap to stay in the lane switched the blinker off long before the turn (2026-12-25).</summary>
        public const double TurnedRad = 0.35;

        public Indicator State { get; private set; }
        /// <summary>With the heading known, the wheel must have been back this long: between two taps on a steering button it is
        /// back for a moment in the middle of the turn.</summary>
        public const double BackS = 0.7;
        bool armed; double back, from = double.NaN;   // where the car pointed, at its furthest from turning that way

        /// <summary>Press a stalk: the same side again switches it off, the other side switches over.</summary>
        public void Press(Indicator side)
        {
            State = State == side ? Indicator.Off : side;
            armed = false; back = 0; from = double.NaN;
        }

        /// <summary>
        /// Call once per sim step with the driver's steer input (-1..1, positive = left) - the steering-wheel
        /// position, not the road-wheel angle, because the sim narrows the road-wheel angle at speed and a
        /// roundabout at 30 km/h would then never arm the cancel. heading: where the car points (radians, left is more);
        /// NaN when that is not known, and then the wheel alone decides. dt: seconds since the last call.
        /// </summary>
        public void Observe(double steerFraction, double heading = double.NaN, double dt = 0)
        {
            if (State == Indicator.Off || double.IsNaN(steerFraction)) return;
            double toward = State == Indicator.Left ? steerFraction : -steerFraction;
            bool turned = true;
            if (!double.IsNaN(heading))
            {
                double h = State == Indicator.Left ? heading : -heading;
                if (double.IsNaN(from) || h < from) from = h;
                turned = h - from >= TurnedRad;
            }
            if (toward >= ArmAt && turned) armed = true;
            if (toward >= CancelBelow) { back = 0; return; }
            back += dt;
            if (armed && (double.IsNaN(heading) || back >= BackS)) { State = Indicator.Off; armed = false; }
        }
    }

    /// <summary>
    /// The brake pedal for an on/off control (a touch button, a keyboard key). Kirill, 2026-12-15: "every lesson I
    /// get a warning that I brake too hard". A button is either 0 or 1, and brake 1 is all the tyres' grip -
    /// about 7.8 m/s² on a dry road - while the sim counts anything past 4.5 m/s² as a harsh brake. So nobody
    /// could brake gently. Holding the button now presses the pedal in over RiseS to Comfort - firm, normal
    /// braking, under the harsh line on every surface the tracks allow (friction ≤ 1: 0.40 × 9.81 = 3.9 m/s²,
    /// plus rolling resistance and drag ≈ 4.2) - and holds it there. A real emergency stop is a double tap held
    /// down (or the emergency key): full brake at once, and it is still counted as harsh, because it was.
    /// An analogue input below Comfort (a gamepad trigger) passes through as it is.
    /// Pure input shaping: the sim and recorded runs are untouched.
    /// </summary>
    public sealed class BrakePedal
    {
        /// <summary>Pedal (fraction of grip) a held button settles at, and how long it takes to get there.</summary>
        public const double Comfort = 0.40, RiseS = 0.6;
        /// <summary>Release then press again within this time and hold: emergency brake.</summary>
        public const double DoubleTapS = 0.35;
        /// <summary>Letting go: the pedal comes up fast but not in a single tick.</summary>
        public const double ReleaseS = 0.15;

        public double Pressure { get; private set; }
        public bool Emergency { get; private set; }
        bool wasDown; double sinceRelease = double.PositiveInfinity;

        /// <summary>raw: the control's brake value 0..1. emergencyKey: a dedicated full-brake key held. dt in seconds.</summary>
        public double Step(double raw, bool emergencyKey, double dt)
        {
            if (double.IsNaN(raw) || raw < 0) raw = 0; if (raw > 1) raw = 1;
            if (dt <= 0 || double.IsNaN(dt)) return Pressure;
            bool down = raw > 0.01 || emergencyKey;
            if (down && !wasDown) Emergency = emergencyKey || sinceRelease <= DoubleTapS;
            if (emergencyKey) Emergency = true;
            if (!down) { Emergency = false; if (wasDown) sinceRelease = 0; else sinceRelease += dt; }
            wasDown = down;

            double target = !down ? 0 : (Emergency ? Math.Max(raw, emergencyKey ? 1 : 0) : Math.Min(raw, Comfort));
            if (Emergency && target >= Pressure) Pressure = target;                       // an emergency stop does not wait
            else if (target > Pressure) Pressure = Math.Min(target, Pressure + Comfort / RiseS * dt);
            else Pressure = Math.Max(target, Pressure - dt / ReleaseS);
            return Pressure;
        }
    }
}
