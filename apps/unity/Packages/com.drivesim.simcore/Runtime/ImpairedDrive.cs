// Alcohol and driving (ADR-0016 6a). Not a lesson and not a challenge: no points, no pass, nothing recorded, nothing to win.
//
// The learner drives the same stretch twice. The first time the car does what they do. The second time everything they do
// reaches the car late (Simulation.Impair), and the screen blurs. On each lap the instructor calls "Stanna nu!" a few times
// without warning, and what is measured is how far the car went from the call until it stood still. At the end both are
// shown side by side: only what this learner did, never a figure for "a drunk driver". The delay and the blur are teaching
// choices, written in the scenario with a note: no source in the catalog gives a number for them, and the screen says so.
//
// Use: one Simulation per lap (same track, Scenario.Prepare; the second also Impair), one StopCalls per lap, Observe(input) after
// every Step with the learner's own input, and ImpairedDrive.Compare at the end.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public sealed partial class Simulation
    {
        VehicleInput[] late; int lateAt;
        /// <summary>Seconds from what the learner does until the car does it. 0 on an ordinary drive.</summary>
        public double DelayS { get; private set; }

        /// <summary>Everything the learner does reaches the car this much later. Call once, before the first Step. Mixed into
        /// StateHash: a replay without it shows up as a different hash. The instructor's own brake is not delayed.</summary>
        public void Impair(double delayS)
        {
            if (Tick != 0) throw new InvalidOperationException("Impair must be called before the first step");
            if (delayS < 0 || delayS > 2) throw new ArgumentOutOfRangeException("delayS");
            int n = (int)Math.Round(delayS / Dt);
            late = n > 0 ? new VehicleInput[n] : null; lateAt = 0; DelayS = n * Dt;
            if (n > 0) Mix(1000 + n);
        }

        VehicleInput Late(VehicleInput now)
        {
            if (late == null) return now;
            var then = late[lateAt]; late[lateAt] = now; lateAt = (lateAt + 1) % late.Length;
            return then;
        }
    }

    /// <summary>One "Stanna nu!": what was measured, or Valid = false when it says nothing about the learner (they never
    /// stopped, or the instructor braked).</summary>
    public struct StopResult { public bool Valid; public double SpeedKmh, Metres, MetresBeforeBraking; }

    public enum StopCallKind { None, StopNow, DriveOn, LapDone }

    public sealed class StopCalls
    {
        public const double MinKmh = 45, SteadyS = 1.5, SpreadS = 3, StandS = 1.5, GiveUpS = 12;
        public readonly List<StopResult> Results = new List<StopResult>();
        public bool Done { get; private set; }
        /// <summary>The instructor has called and the car has not stood still yet.</summary>
        public bool Calling { get; private set; }

        readonly Simulation sim; readonly Rng rng; readonly int count; readonly double maxMetres;
        double wait, steady, calledAt, from, stoodAt = -1, bit = double.NaN; bool spoiled; StopResult now;

        public StopCalls(Simulation sim, uint seed, int count = 3, double maxMetres = double.PositiveInfinity)
        {
            this.sim = sim; this.count = count; this.maxMetres = maxMetres; rng = new Rng(seed); NextWait();
        }

        void NextWait() { wait = SteadyS + rng.Next() * SpreadS; steady = 0; }

        /// <summary>Once after every Step, with what the learner did. Returns what the instructor says now, if anything.</summary>
        public StopCallKind Observe(VehicleInput learner)
        {
            if (Done) return StopCallKind.None;
            double kmh = Math.Abs(sim.Ego.Speed) * 3.6;
            if (!Calling && stoodAt < 0)
            {
                // No room left for another stop before the junction: the lap ends with what there is.
                if (sim.DistanceM > maxMetres) { Done = true; return StopCallKind.LapDone; }
                steady = kmh >= MinKmh ? steady + Simulation.Dt : 0;
                // A call to someone already braking measures nothing: it waits until they are off the brake and the car is too.
                if (steady < wait || learner.Brake > 0.02 || sim.Braking != BrakeReason.None || sim.Ego.Accel < -0.6) return StopCallKind.None;
                Calling = true; calledAt = sim.Time; from = sim.DistanceM; spoiled = false; bit = double.NaN;
                now = new StopResult { SpeedKmh = kmh };
                return StopCallKind.StopNow;
            }
            if (Calling)
            {
                if (sim.Braking != BrakeReason.None) spoiled = true;
                if (double.IsNaN(bit) && sim.Ego.Accel < -1.5) bit = sim.DistanceM - from;   // the car has begun to brake
                bool stood = Math.Abs(sim.Ego.Speed) <= Simulation.StopSpeed, gaveUp = sim.Time - calledAt > GiveUpS;
                if (!stood && !gaveUp) return StopCallKind.None;
                now.Metres = sim.DistanceM - from; now.MetresBeforeBraking = bit;
                now.Valid = stood && !spoiled && !double.IsNaN(bit);
                Results.Add(now); Calling = false; stoodAt = sim.Time;
                return StopCallKind.None;
            }
            if (sim.Time - stoodAt < StandS) return StopCallKind.None;
            stoodAt = -1; NextWait();
            if (Results.Count < count) return StopCallKind.DriveOn;
            Done = true; return StopCallKind.LapDone;
        }
    }

    public static class ImpairedDrive
    {
        /// <summary>Fewer valid stops than this on either lap, and there is no comparison to show.</summary>
        public const int MinStops = 2;
        /// <summary>Room for the last call before the stretch ends: 56 m from 70 km/h (Trafikverket), the delay, and some to spare.</summary>
        const double RoomM = 90;

        /// <summary>How far a lap may go before the last call: from the start to the first junction, less room to stop.</summary>
        public static double StretchM(Track t)
        {
            var lane = t.Lanes[t.Network.Roads[t.Network.StartRoad].Lane]; double at = lane.ProjectS(t.EgoPos), end = lane.Length;
            foreach (var mv in t.Network.MovesFrom(t.Network.StartRoad)) { double s = lane.ProjectS(t.Zones[mv.Key.AtZone].Mid); if (s > at) end = Math.Min(end, s); }
            return end - at - RoomM;
        }

        /// <summary>What the instructor says, by clip key. Listed with the other phrases (LessonText.Phrases).</summary>
        public static readonly string[] Keys = { "drive-stop_now", "drive-go_on", "drive-lap_sober", "drive-lap_late" };
        public static string Line(string key, bool sv)
        {
            switch (key)
            {
                case "drive-stop_now": return sv ? "Stanna nu!" : "Stop now!";
                case "drive-go_on": return sv ? "Bra. Kör vidare." : "Good. Drive on.";
                case "drive-lap_sober": return sv ? "Kör rakt fram. Jag säger till när du ska stanna." : "Drive straight on. I'll tell you when to stop.";
                case "drive-lap_late": return sv ? "Samma sträcka igen. Nu reagerar bilen för sent på allt du gör." : "The same stretch again. Now the car reacts too late to everything you do.";
            }
            return "";
        }

        static bool Average(List<StopResult> r, out double kmh, out double metres, out double before)
        {
            int n = 0; kmh = metres = before = 0;
            foreach (var x in r) if (x.Valid) { n++; kmh += x.SpeedKmh; metres += x.Metres; before += x.MetresBeforeBraking; }
            if (n < MinStops) return false;
            kmh /= n; metres /= n; before /= n; return true;
        }

        static string N(double v) { return Math.Round(v).ToString("0", System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>The end screen: what this learner did on the two laps, then the law from the catalog. Never a verdict and never points.</summary>
        public static List<string> Compare(List<StopResult> sober, List<StopResult> late, double delayS, FactBook book, bool sv)
        {
            var o = new List<string>(); double v1, m1, b1, v2, m2, b2;
            if (!Average(sober, out v1, out m1, out b1) || !Average(late, out v2, out m2, out b2))
                o.Add(sv ? "För få inbromsningar för att jämföra. Kör gärna sträckan igen." : "Too few stops to compare. You are welcome to drive it again.");
            else
            {
                o.Add(sv ? "Nykter: " + N(m1) + " meter till stopp, från " + N(v1) + " km/h i snitt." : "Sober: " + N(m1) + " metres to a stop, from " + N(v1) + " km/h on average.");
                o.Add(sv ? "Med fördröjning: " + N(m2) + " meter till stopp, från " + N(v2) + " km/h i snitt." : "With the delay: " + N(m2) + " metres to a stop, from " + N(v2) + " km/h on average.");
                o.Add(sv ? "Innan bilen började bromsa rullade du " + N(b1) + " meter första gången och " + N(b2) + " meter andra gången." : "Before the car began to brake you rolled " + N(b1) + " metres the first time and " + N(b2) + " metres the second.");
                if (N(m2) == N(m1) || m2 < m1)
                    o.Add(sv ? "Den här gången blev sträckan inte längre. Du visste att ett stopp skulle komma. Det vet du inte i trafiken." : "This time the distance was not longer. You knew a stop was coming. In traffic you don't.");
            }
            string d = delayS.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); if (sv) d = d.Replace('.', ',');
            o.Add(sv ? "Fördröjningen (" + d + " s) och suddigheten har vi valt för att visa faran. De motsvarar ingen viss promillehalt." : "We chose the delay (" + d + " s) and the blur to show the danger. They do not correspond to any particular alcohol level.");
            foreach (var id in new[] { "rf.personliga.alkohol-droger.rattfylleri-0-2", "rf.personliga.trotthet.ej-fora" })
            {
                var f = book != null ? book.Get(id) : null;
                if (f != null) o.Add(f.Statement(sv) + " (" + f.Source + ")");
            }
            return o;
        }
    }
}
