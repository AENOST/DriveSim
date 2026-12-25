// How the car sounds (CarSoundMix.cs): the maths behind it, not whether it is a nice sound - nobody but a person can say that.
// Alone: dotnet SimCore.Tests.dll --only-sound
using System;
using DriveSim.Sim;

namespace SimCore.Tests
{
    static partial class Program
    {
        static double Sum(params double[][] rows) { double t = 0; foreach (var r in rows) foreach (double v in r) t += v * v; return Math.Sqrt(t); }

        static CarSoundMix Settled(CarSoundInput s, double seconds = 5) { var m = new CarSoundMix(); for (int i = 0; i < seconds * 60; i++) m.Step(s, 1 / 60.0); return m; }

        static void CarSoundTests()
        {
            Func<double, double, CarSoundInput> run = (rpm, load) => new CarSoundInput { Rpm = rpm, Load = load, Running = true, Gear = 2, SpeedMps = 10, Inside = true };

            // The pitch is the rev counter's, whichever recording is playing.
            bool pitch = true, two = true, steps = true, bounded = true; double before = -1;
            for (double rpm = 700; rpm <= 6500; rpm += 25)
            {
                var m = Settled(run(rpm, 0.6), 2); int heard = 0;
                for (int i = 0; i < 6; i++)
                {
                    double g = m.InOn[i] + m.InOff[i]; if (g > 1e-6) { heard++; pitch &= Math.Abs(m.InPitch[i] * CarSoundMix.InsideRpm[i] - rpm) < 1; }
                    bounded &= g >= 0 && g <= 1;
                }
                two &= heard >= 1 && heard <= 2;
                double level = Sum(m.InOn, m.InOff); if (before > 0) steps &= Math.Abs(level / before - 1) < 0.06; before = level;
            }
            Ok(pitch, "sound: the engine's pitch is what the rev counter shows");
            Ok(two, "sound: one or two engine recordings at a time");
            Ok(steps, "sound: no jump in loudness anywhere from idle to red");
            Ok(bounded, "sound: levels stay within bounds");

            Ok(Sum(Settled(run(3000, 1)).InOn) > 1.4 * Sum(Settled(run(3000, 0)).InOff), "sound: louder with the foot down than coasting");
            Ok(Sum(Settled(run(3000, 0)).InOn) < 1e-3, "sound: coasting, only the coasting recordings are heard");
            Ok(Sum(Settled(run(4000, 1)).InOn) > 1.3 * Sum(Settled(run(1500, 1)).InOn), "sound: louder at high revs");

            var s = run(2000, 0.5); s.Inside = false; var o = Settled(s);
            Ok(Sum(o.InOn, o.InOff) < 1e-3 && Sum(o.OutOn, o.OutOff) > 0.05 && o.RoadIn < 1e-3, "sound: from outside, only the outside is heard");

            s = run(2000, 0.5); double plain = Sum(Settled(s).InOn), road = Settled(s).RoadIn; s.TeacherTalks = true; var t = Settled(s);
            Near(Sum(t.InOn) / plain, CarSoundMix.Ducked, 0.01, "sound: the engine goes down while the teacher speaks");
            Near(t.RoadIn / road, CarSoundMix.Ducked, 0.01, "sound: so does the road");
            Ok(t.Effects > CarSoundMix.Ducked, "sound: the blinker is still heard then");

            s.Silent = true; var q = Settled(s); Ok(Sum(q.InOn, q.InOff) + q.RoadIn + q.Wind + q.Effects < 1e-4, "sound: silent in menus");
            s = run(0, 0); s.Running = false; s.SpeedMps = 0; q = Settled(s); Ok(Sum(q.InOn, q.InOff) + q.RoadIn + q.Wind < 1e-6, "sound: nothing before the key is turned");

            s = run(1500, 0.2); s.SpeedMps = 30 / 3.6; var slow = Settled(s); s.SpeedMps = 90 / 3.6; var fast = Settled(s);
            Ok(fast.RoadIn > 3 * slow.RoadIn && fast.Wind > 6 * slow.Wind, "sound: road and wind grow with speed");
            s.Rain = true; var wet = Settled(s); Ok(wet.RainOn > 0 && wet.Wet > 0 && fast.RainOn == 0 && fast.Wet == 0, "sound: rain only in the rain");

            // A held brake button is firm, normal braking (BrakePedal.Comfort): the tyres must not cry out for that.
            s = run(1500, 0); s.DecelMps2 = 4.2; Ok(Settled(s).Squeal < 1e-6 && Settled(s).Brake > 0, "sound: ordinary braking does not squeal");
            s.DecelMps2 = 7.8; Ok(Settled(s).Squeal > 0.1, "sound: an emergency stop does"); s.SpeedMps = 0; Ok(Settled(s).Squeal < 1e-3, "sound: and not when standing");

            s = run(double.NaN, double.NaN); s.SpeedMps = double.NaN; s.DecelMps2 = double.PositiveInfinity; var bad = Settled(s);
            Ok(!double.IsNaN(Sum(bad.InOn, bad.InOff) + bad.RoadIn + bad.Squeal + bad.Brake), "sound: a bad number does not stay in the mix");

            // The relay: tick and tock with the lamps, whenever the stalk is moved.
            var b = new BlinkerSound(); int ticks = 0, tocks = 0, clicks = 0; bool inStep = true;
            for (int i = 0; i < 60 * 12; i++)
            {
                double at = i / 60.0; b.Step(at > 1.1 && at < 9.1 ? Indicator.Left : Indicator.Off, at);
                if (b.Tick) { ticks++; inStep &= BlinkerSound.Lit(at); } if (b.Tock) { tocks++; inStep &= !BlinkerSound.Lit(at); } if (b.Stalk) clicks++;
            }
            Ok(inStep && ticks == 12 && Math.Abs(ticks - tocks) <= 1, "sound: the blinker ticks and tocks with the lamps (" + ticks + ", " + tocks + ")");
            Ok(clicks == 2, "sound: the stalk clicks on and off");
        }
    }
}
