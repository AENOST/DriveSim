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
    /// toward straight. Not scored yet - ADR-0014 needs a sourced fact before indicator use costs points.
    /// </summary>
    public sealed class Blinker
    {
        /// <summary>Fraction of the steering input that must be passed for the turn to count, and the fraction that counts as back.</summary>
        public const double ArmAt = 0.35, CancelBelow = 0.10;

        public Indicator State { get; private set; }
        bool armed;

        /// <summary>Press a stalk: the same side again switches it off, the other side switches over.</summary>
        public void Press(Indicator side)
        {
            State = State == side ? Indicator.Off : side;
            armed = false;
        }

        /// <summary>
        /// Call once per sim step with the driver's steer input (-1..1, positive = left) - the steering-wheel
        /// position, not the road-wheel angle, because the sim narrows the road-wheel angle at speed and a
        /// roundabout at 30 km/h would then never arm the cancel.
        /// </summary>
        public void Observe(double steerFraction)
        {
            if (State == Indicator.Off || double.IsNaN(steerFraction)) return;
            double toward = State == Indicator.Left ? steerFraction : -steerFraction;
            if (toward >= ArmAt) armed = true;
            else if (armed && toward < CancelBelow) { State = Indicator.Off; armed = false; }
        }
    }
}
