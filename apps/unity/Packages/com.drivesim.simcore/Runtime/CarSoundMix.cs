// How loud and at what pitch every sound of the learner's own car is (Kirill, 2026-12-24: "car sound", "and also like
// blinkers, turning on some buttons"). Pure maths, no UnityEngine: CarSound.cs plays what this says, the unit tests check
// it, and the sound clips Kirill judged were rendered from this very code.
//
// The engine is a row of short recordings, each of a real engine held at one speed. Two neighbours are heard at a time,
// both played at the pitch of the revs the rev counter shows, and each exists twice: pulling and coasting. All loops of a
// view hold whole firings of the engine and start together, so neighbours stay in step and do not cancel each other out.
using System;

namespace DriveSim.Sim
{
    public struct CarSoundInput
    {
        public double Rpm, Load;          // Engine.cs
        public bool Running;
        public int Gear;
        public double SpeedMps, DecelMps2; // sizes, not signed; Decel only while a brake is pressed
        public bool Inside, Rain, TeacherTalks, Silent;   // Silent: a menu, the loading screen, the end
    }

    public sealed class CarSoundMix
    {
        /// <summary>The revs each recording was made at. The first of each row is the idle, which has no coasting twin.</summary>
        public static readonly int[] InsideRpm = { 750, 1340, 2050, 2700, 3450, 4150 }, OutsideRpm = { 880, 1200, 1850, 2600, 3500, 4600 };
        /// <summary>How much of the car's sound is left while the teacher speaks.</summary>
        public const double Ducked = 0.4;

        // Per recording: how loud (never above 1, all the loudspeaker allows), and at what speed to play it (1 = as recorded).
        public readonly double[] InOn = new double[6], InOff = new double[6], InPitch = new double[6];
        public readonly double[] OutOn = new double[6], OutOff = new double[6], OutPitch = new double[6];
        public double RoadIn, RoadOut, Wet, Wind, RainOn, Brake, Squeal, RoadPitch = 1;
        /// <summary>For the short sounds (starting, blinker, buttons): on or off with the car, lower under the teacher's voice.</summary>
        public double Effects;

        double inside = -1, duck = 1, on, alive, revs = Engine.IdleRpm, load, dip, brake, squeal, speed; int gear = 1;

        /// <summary>Straight to the values of this moment, without the soft start.</summary>
        public void Reset() { inside = -1; duck = 1; on = alive = load = dip = brake = squeal = speed = 0; revs = Engine.IdleRpm; }

        public void Step(CarSoundInput s, double dt)
        {
            if (!(dt > 0)) return; if (dt > 0.1) dt = 0.1;
            if (inside < 0) inside = s.Inside ? 1 : 0;
            Ease(ref inside, s.Inside ? 1 : 0, 0.06, dt);
            Ease(ref duck, s.TeacherTalks ? Ducked : 1, s.TeacherTalks ? 0.10 : 0.45, dt);
            Ease(ref on, s.Silent ? 0 : 1, s.Silent ? 0.25 : 0.10, dt);
            Ease(ref alive, s.Running ? 1 : 0, s.Running ? 0.25 : 0.08, dt);
            Ease(ref revs, Finite(s.Rpm), 0.03, dt);                       // the simulation steps less often than the picture
            Ease(ref load, Clamp01(s.Load), 0.05, dt);
            Ease(ref speed, Math.Abs(Finite(s.SpeedMps)), 0.05, dt);
            if (s.Gear != gear) { if (s.Running && speed > 1) dip = 1; gear = s.Gear; }   // the pull lets go for a moment as the gearbox changes
            Ease(ref dip, 0, 0.12, dt);

            double pull = Clamp01(load * (1 - 0.7 * dip)), master = on * duck;
            double high = Clamp01((revs - Engine.IdleRpm) / 3700);
            // Coasting it is a hum behind the road; pulling it comes forward, the more so the faster it turns.
            double engine = alive * master * (1 - 0.25 * dip);
            Row(InsideRpm, InOn, InOff, InPitch, engine * Math.Sqrt(inside) * (0.28 + 0.14 * high + pull * (0.17 + 0.41 * high)), pull);
            Row(OutsideRpm, OutOn, OutOff, OutPitch, engine * Math.Sqrt(1 - inside) * (0.25 + 0.11 * high + pull * (0.14 + 0.34 * high)), pull);

            double roll = Math.Pow(Math.Min(speed, 35) / 25, 1.3);          // 25 m/s = 90 km/h
            RoadIn = master * inside * 0.55 * roll; RoadOut = master * (1 - inside) * 0.38 * roll;
            RoadPitch = 0.80 + 0.35 * Clamp01(speed / 30);
            Wet = s.Rain ? master * (inside * 0.16 + (1 - inside) * 0.42) * roll : 0;
            double air = Math.Min(speed, 35) / 30; Wind = master * (inside * 0.38 + (1 - inside) * 0.27) * air * air;
            RainOn = s.Rain ? master * (inside * 0.20 + (1 - inside) * 0.13) : 0;

            double decel = Math.Max(0, Finite(s.DecelMps2));
            // Pads on discs: only just heard, and best at walking pace, when nothing covers it.
            Ease(ref brake, Clamp01(decel / 4) * Clamp01(speed / 0.8) * (0.35 + 0.65 * Clamp01(1 - speed / 12)), 0.05, dt);
            Brake = master * brake * (inside * 0.08 + (1 - inside) * 0.14);
            // Tyres cry out only near the limit of their grip: an emergency stop, not an ordinary firm one (BrakePedal.Comfort).
            Ease(ref squeal, Clamp01((decel - 5.5) / 2) * Clamp01((speed - 1) / 3) * (s.Rain ? 0.3 : 1), 0.05, dt);
            Squeal = master * squeal * (inside * 0.25 + (1 - inside) * 0.42);
            Effects = on * (0.5 + 0.5 * duck);
        }

        /// <summary>Two neighbours share the sound by how near the revs are to each; everything plays at the revs' own pitch.</summary>
        void Row(int[] at, double[] pulling, double[] coasting, double[] pitch, double level, double pull)
        {
            int k = 0; while (k < at.Length - 2 && revs >= at[k + 1]) k++;
            double x = Clamp01(Math.Log(Math.Max(revs, 1) / at[k]) / Math.Log((double)at[k + 1] / at[k]));
            for (int i = 0; i < at.Length; i++)
            {
                double g = level * (i == k ? Math.Cos(x * Math.PI / 2) : i == k + 1 ? Math.Sin(x * Math.PI / 2) : 0);
                pulling[i] = i == 0 ? g : g * pull; coasting[i] = i == 0 ? 0 : g * (1 - pull);
                pitch[i] = Math.Min(3, Math.Max(0.25, revs / at[i]));
            }
        }

        static void Ease(ref double v, double to, double tau, double dt) { v += (to - v) * (1 - Math.Exp(-dt / tau)); }
        static double Clamp01(double v) { return double.IsNaN(v) || v < 0 ? 0 : v > 1 ? 1 : v; }
        static double Finite(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? 0 : v; }
    }

    /// <summary>The indicator relay: a tick when the lamp lights and a tock when it goes out, at 1.5 Hz like every lamp
    /// drawing in the game, and the click of the stalk itself.</summary>
    public sealed class BlinkerSound
    {
        Indicator was; bool lit;
        public bool Tick { get; private set; }
        public bool Tock { get; private set; }
        public bool Stalk { get; private set; }

        /// <summary>The lamps' own clock: lit in the first half of every 2/3 of a second.</summary>
        public static bool Lit(double time) { double p = time * 1.5; return p - Math.Floor(p) < 0.5; }

        public void Step(Indicator now, double time)
        {
            Stalk = now != was; was = now;
            bool l = now != Indicator.Off && Lit(time);
            Tick = l && !lit; Tock = !l && lit && now != Indicator.Off; lit = l;
        }
    }
}
