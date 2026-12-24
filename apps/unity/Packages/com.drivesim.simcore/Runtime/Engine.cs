// What the engine under the bonnet would be doing, for the dashboard's gauges (Kirill, 2026-12-23: "the RPMs should be
// looking realistic", "so the learners won't have any questions about how a car actually works from inside").
//
// The car in the simulation has no engine: Vehicle.cs moves it by a plain acceleration, and nothing here changes that.
// This works backwards from what the simulation does know - the speed, the accelerator and the direction - to the revs,
// gear, temperature and fuel of a small petrol car with a six-speed automatic. So the figures are calculated, not
// measured, but they hang together as they do in a real car: revs follow the wheels through the gear, drop when the gearbox
// changes up, rise when it changes down for power, and never fall below idle, because the converter slips.
using System;

namespace DriveSim.Sim
{
    public sealed class Engine
    {
        public const double IdleRpm = 800, RedRpm = 6000, MaxRpm = 7000, WarmC = 90, OutsideC = 15, TankL = 50;
        /// <summary>From the key being turned until the engine runs by itself.</summary>
        public const double CrankS = 0.8;

        // Engine turns per wheel turn, with the final drive; a wheel rolls 2.01 m a turn.
        static readonly double[] Ratio = { 14.6, 7.9, 5.35, 3.95, 3.15, 2.65 };
        const double ReverseRatio = 13.8, WheelRollM = 2.01;

        /// <summary>1 to 6. What is engaged while going forwards.</summary>
        public int Gear { get; private set; }
        public double Rpm { get; private set; }
        /// <summary>The coolant. Cold when the game starts, then held at WarmC by the thermostat.</summary>
        public double TempC { get; private set; }
        public double FuelL { get; private set; }
        public bool Running { get { return sinceStart >= CrankS; } }
        /// <summary>How hard it is working, 0..1: the accelerator as the gearbox sees it. For the sound (CarSoundMix).</summary>
        public double Load { get { return load; } }

        double load, sinceShift, sinceStart;

        public Engine() { TempC = OutsideC; FuelL = TankL * 0.75; Gear = 1; }

        /// <summary>The key is turned. The coolant and the tank are as they were.</summary>
        public void Start() { Rpm = 0; Gear = 1; load = 0; sinceShift = 10; sinceStart = 0; }

        /// <summary>Straight to how it would be at this speed, for when nobody has watched the gauges for `away` seconds.</summary>
        public void Settle(double speed, double throttle, bool reverse, double away = 0)
        {
            if (away > 0) { TempC = Math.Min(WarmC, TempC + 0.2 * away); FuelL = Math.Max(0, FuelL - 0.0009 * away); }   // as in town traffic
            sinceStart = 100; load = Clamp01(throttle); Gear = 1; sinceShift = 10;
            while (Gear < Ratio.Length && !reverse && RpmIn(Gear, speed) > UpAt(load)) Gear++;
            Rpm = Target(speed, reverse);
        }

        /// <summary>speed in m/s (its size counts), throttle 0..1, dt in seconds.</summary>
        public void Step(double speed, double throttle, bool reverse, double dt)
        {
            if (!(dt > 0) || double.IsNaN(speed)) return;
            dt = Math.Min(dt, 1);
            for (int n = (int)Math.Ceiling(dt / 0.02), i = 0; i < n; i++) Small(speed, Clamp01(throttle), reverse, dt / n);
        }

        void Small(double speed, double throttle, bool reverse, double dt)
        {
            sinceStart += dt; sinceShift += dt;
            // A foot on and off a button is not a foot on a pedal: the gearbox sees it evened out.
            load += (throttle - load) * (1 - Math.Exp(-dt / (throttle > load ? 0.28 : 1.2)));
            if (reverse || Math.Abs(speed) < 0.3) Gear = 1;
            else if (sinceShift > 0.9)
            {
                double now = RpmIn(Gear, speed);
                if (Gear < Ratio.Length && now > UpAt(load)) { Gear++; sinceShift = 0; }
                else if (Gear > 1 && now < DownAt(load)) { Gear--; sinceShift = 0; }
            }
            double want = !Running ? 230 : sinceStart < CrankS + 0.35 ? 1450 : Target(speed, reverse);   // the starter motor, then it catches
            Rpm += (want - Rpm) * (1 - Math.Exp(-dt / (sinceShift < 0.4 ? 0.10 : 0.16)));

            if (!Running) return;
            double heat = 0.10 + 0.55 * load * Rpm / 2500;                                             // degrees a second
            TempC = Math.Min(WarmC, TempC + heat * dt);
            bool cut = throttle <= 0 && Rpm > 1300;                                                    // rolling in gear uses no fuel
            if (!cut) FuelL = Math.Max(0, FuelL - Rpm * (0.0010 + 0.0060 * load) / 3600 * dt);          // litres an hour / 3600
        }

        double Idle { get { return IdleRpm + 250 * Clamp01((60 - TempC) / 45); } }   // a cold engine idles faster

        double Target(double speed, bool reverse)
        {
            double wheels = reverse ? Math.Abs(speed) / WheelRollM * 60 * ReverseRatio : RpmIn(Gear, speed);
            // The converter: standing still, the accelerator revs the engine a little against it; at speed it hardly slips.
            double slip = load * 1300 * Clamp01(1 - wheels / 3000);
            return Math.Min(MaxRpm, Math.Max(wheels + slip, Idle + load * 1300));
        }

        static double RpmIn(int gear, double speed) { return Math.Abs(speed) / WheelRollM * 60 * Ratio[gear - 1]; }
        static double UpAt(double load) { return 2200 + 2300 * load; }
        static double DownAt(double load) { return 1000 + 1000 * load; }
        static double Clamp01(double v) { return double.IsNaN(v) || v < 0 ? 0 : v > 1 ? 1 : v; }
    }
}
