// The dashboard's engine (Engine.cs): it must behave as a real car's does, and must not touch how the car drives.
// Alone: dotnet SimCore.Tests.dll --only-engine
using System;
using DriveSim.Sim;

namespace SimCore.Tests
{
    static partial class Program
    {
        /// <summary>Half gas (2027-01-02): a finger held still must give a speed held still.</summary>
        static void GasPedalTests()
        {
            const double dt = 1.0 / 60; string bad = ""; double before = 0;
            foreach (double height in new[] { 0.0, 0.2, 0.4, 0.462, 0.6, 0.75, 0.9 })
                foreach (double from in new[] { 0.0, 90 })
                {
                    var p = new VehicleParams { EngineDecel = Simulation.EngineBrakingDecel }; var g = new GasPedal(); var c = new VehicleState { Speed = from / 3.6 };
                    double want = GasPedal.SettlesKmh(Math.Max(0.02, height)), lo = 999, hi = 0, most = 0;
                    for (int k = 0; k < 60 * 120; k++)
                    {
                        double t = g.Step(height, 0, c.Speed, false, dt); most = Math.Max(most, t); c = VehicleModel.Step(c, new VehicleInput(t, 0, 0), 0.8, dt, p);
                        if (k > 60 * 90) { lo = Math.Min(lo, c.Speed * 3.6); hi = Math.Max(hi, c.Speed * 3.6); }
                    }
                    if (Math.Abs(lo - want) > 1.5 || Math.Abs(hi - want) > 1.5) bad += " " + height + " from " + from + ": " + lo.ToString("0.0") + "-" + hi.ToString("0.0") + ", not " + want.ToString("0.0");
                    if (from == 0) { if (want <= before) bad += " " + height + " is no faster"; before = want; }
                }
            Ok(bad == "", "gas pedal: a finger held still settles at one speed, higher up is faster" + bad);
            Ok(Math.Abs(GasPedal.SettlesKmh(0.462) - 50) < 0.5, "gas pedal: 50 km/h is near the middle");
            var full = new GasPedal(); double last = 0; for (int k = 0; k < 60; k++) last = full.Step(1, 0, 20, false, dt);
            Ok(last == 1, "gas pedal: the top is all the gas there is");
            Ok(full.Step(-1, 0, 20, false, dt) == 0, "gas pedal: finger off, no gas at once");
            var tap = new GasPedal(); double push = 0; for (int k = 0; k < 9; k++) push += tap.Step(-1, 1, 14, false, dt) * 3 * dt * 3.6;
            Ok(push > 0.05 && push < 0.5, "gas pedal: a short tap on a key is a small push (" + push.ToString("0.00") + " km/h)");
            for (int k = 0; k < 60; k++) last = tap.Step(-1, 1, 14, false, dt);
            Ok(last == 1, "gas pedal: a key held down is full gas, as before");
            var back = new GasPedal(); for (int k = 0; k < 60; k++) last = back.Step(0.5, 0, -2, true, dt);
            Ok(last == 0.5, "gas pedal: in reverse the height is the gas");
            Ok(new GasPedal().Step(double.NaN, double.NaN, 5, false, dt) == 0, "gas pedal: nonsense in, no gas out");
        }

        static void EngineTests()
        {
            GasPedalTests();
            const double dt = 0.02; var vp = new VehicleParams();

            // Lifting off the gas (2027-01-01): off unless asked for, calm when on, and never more than a light brake.
            Func<double, double, double, double> from50 = (hold, gas, seconds) =>
            {
                var p = new VehicleParams { EngineDecel = hold }; var c = new VehicleState { Speed = 50 / 3.6 };
                for (double t = 0; t < seconds; t += dt) c = VehicleModel.Step(c, new VehicleInput(gas, 0, 0), 0.8, dt, p);
                return c.Speed * 3.6;
            };
            double hb = Simulation.EngineBrakingDecel;
            Ok(from50(0, 0, 10) > 41, "gas: without it the car just rolls, as before (" + from50(0, 0, 10).ToString("0") + " km/h after 10 s)");
            Ok(from50(hb, 0, 10) > 28 && from50(hb, 0, 10) < 36, "gas: lifting off slows from 50 to about 30 in 10 s (" + from50(hb, 0, 10).ToString("0") + ")");
            Ok(from50(hb, 0.2, 10) == from50(0, 0.2, 10), "gas: with a foot on the pedal nothing is different");
            Ok(from50(hb, 0, 60) >= 0 && from50(hb, 0, 60) < 1, "gas: it rolls to a stop and never backwards");
            var e = new Engine(); e.Start();
            Ok(e.Rpm == 0 && !e.Running, "engine: stands still before the key is turned");
            double top = 0; for (int i = 0; i < 100; i++) { e.Step(0, 0, false, dt); top = Math.Max(top, e.Rpm); }
            for (int i = 0; i < 100; i++) e.Step(0, 0, false, dt);
            Ok(top > 1150 && e.Running, "engine: revs up as it starts (" + top.ToString("0") + ")");
            Ok(e.Rpm > 950 && e.Rpm < 1100, "engine: a cold engine idles a little fast (" + e.Rpm.ToString("0") + ")");

            // Warming up: half throttle now and then, as in town.
            double warmAt = -1;
            for (int i = 0; i < 50 * 900; i++) { e.Step(11, i % 500 < 150 ? 1 : 0, false, dt); if (warmAt < 0 && e.TempC >= Engine.WarmC) warmAt = i * dt; }
            Ok(warmAt > 120 && warmAt < 600, "engine: warm after some minutes in town, not at once (" + warmAt.ToString("0") + " s)");
            Ok(e.TempC == Engine.WarmC, "engine: the thermostat holds it there");
            for (int i = 0; i < 300; i++) e.Step(0, 0, false, dt);
            Near(e.Rpm, Engine.IdleRpm, 15, "engine: idles at 800 when warm");

            // Full throttle from standing to 100 km/h with the real car model.
            var s = new VehicleState(); int ups = 0, downs = 0, last = 1; double max = 0, before = 0; bool drops = true;
            while (s.Speed < 100 / 3.6)
            {
                s = VehicleModel.Step(s, new VehicleInput(1, 0, 0), 0.8, dt, vp); double r0 = e.Rpm; e.Step(s.Speed, 1, false, dt);
                if (e.Gear > last) { ups++; before = r0; } else if (e.Gear < last) downs++;
                last = e.Gear; max = Math.Max(max, e.Rpm);
                if (before > 0 && e.Rpm < before - 500) before = 0;
            }
            for (int i = 0; i < 40; i++) e.Step(s.Speed, 1, false, dt);
            drops = before == 0 || e.Rpm < before - 500;
            Ok(ups >= 2 && downs == 0, "engine: accelerating changes up through the gears and never down (" + ups + " up, " + downs + " down)");
            Ok(drops, "engine: the revs drop when it changes up");
            Ok(max > 3300 && max < Engine.RedRpm, "engine: full throttle revs well up but stays out of the red (" + max.ToString("0") + ")");

            // Steady speeds: what a real small car shows, and no hunting between two gears.
            foreach (var c in new[] { (30.0, 1100.0, 2400.0), (50.0, 1200.0, 2400.0), (70.0, 1400.0, 2400.0), (90.0, 1700.0, 2500.0), (110.0, 2100.0, 2800.0) })
            {
                var q = new Engine(); q.Settle(c.Item1 / 3.6, 0.2, false); int changes = 0, g = q.Gear;
                for (int i = 0; i < 50 * 60; i++) { q.Step(c.Item1 / 3.6, i % 100 < 20 ? 1 : 0, false, dt); if (q.Gear != g) { changes++; g = q.Gear; } }
                Ok(q.Rpm > c.Item2 && q.Rpm < c.Item3, "engine: " + c.Item1 + " km/h turns at a normal " + q.Rpm.ToString("0") + " in gear " + q.Gear);
                Ok(changes <= 2, "engine: holding " + c.Item1 + " km/h with a button does not hunt between gears (" + changes + " changes)");
            }

            // Kick down, and braking to a stop.
            var k = new Engine(); k.Settle(50 / 3.6, 0, false); int g0 = k.Gear; double was = k.Rpm;
            for (int i = 0; i < 100; i++) k.Step(50 / 3.6, 1, false, dt);
            Ok(k.Gear < g0 && k.Rpm > was + 400, "engine: full throttle at 50 changes down for power");
            double v = 50 / 3.6, low = 1e9; while (v > 0) { v = Math.Max(0, v - 3.5 * dt); k.Step(v, 0, false, dt); low = Math.Min(low, k.Rpm); }
            for (int i = 0; i < 50; i++) k.Step(0, 0, false, dt);
            Ok(low > 750 && k.Gear == 1, "engine: braking to a stop never stalls it and ends in first (" + low.ToString("0") + ")");

            k.Step(-3, 0.5, true, 1); Ok(k.Gear == 1 && k.Rpm > 1000 && k.Rpm < 3000, "engine: reversing revs a little");
            var f = new Engine(); f.Settle(70 / 3.6, 0.25, false); double l0 = f.FuelL; for (int i = 0; i < 50 * 3600; i++) f.Step(70 / 3.6, 0.2, false, dt);
            double per100 = (l0 - f.FuelL) / 0.7; Ok(per100 > 3.5 && per100 < 9, "engine: uses about what a small car does (" + per100.ToString("0.0") + " l/100 km)");
            k.Step(double.NaN, double.NaN, false, dt); k.Step(5, double.NaN, false, dt); Ok(!double.IsNaN(k.Rpm), "engine: survives nonsense input");
        }
    }
}
