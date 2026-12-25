// Driving by what you can see (ADR-0016 6a): fog, and later darkness. The rule is TrF 3 kap. 14-15 §§ as the catalog states it -
// speed is adapted to what safety requires, whatever the sign allows - judged as the one thing that can be measured:
// can the car stop within the distance the driver sees?
//
//   Track.SightM          how far the driver sees, in metres. Set by the scenario before the drive; 0 = not judged.
//   Sight.StoppingM(v)    stopping distance, straight lines between Trafikverket's published figures
//   Sight.SafeKmh(m)      the fastest speed that stops within m metres
//
// How far one sees is a teaching choice, written in the scenario with a note. The stopping distances are sourced, and are
// deliberately not the car's own braking in the game, which is better than Trafikverket's figures.
using System;

namespace DriveSim.Sim
{
    public static class Sight
    {
        // rf.trafiksakerhet.stoppstracka.30kmh-17m, 50kmh-35m, 70kmh-56m, 100kmh-97m. Good tyres, road and weather.
        static readonly double[] Kmh = { 0, 30, 50, 70, 100 }, Metres = { 0, 17, 35, 56, 97 };

        public static double StoppingM(double kmh) { return Between(Math.Abs(kmh), Kmh, Metres); }
        public static double SafeKmh(double metres) { return Between(Math.Max(0, metres), Metres, Kmh); }

        // Beyond the last figure: on along the last line. Too short rather than too long, so nobody is faulted by a guess.
        static double Between(double x, double[] xs, double[] ys)
        {
            int i = 1; while (i < xs.Length - 1 && x > xs[i]) i++;
            return ys[i - 1] + (x - xs[i - 1]) * (ys[i] - ys[i - 1]) / (xs[i] - xs[i - 1]);
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>Fault id: too fast to stop within what the driver sees. Not a track rule: it belongs to the drive.</summary>
        public const string SightFault = "sight_distance";
        /// <summary>How long it is let pass, and how often it is said again while the driver keeps it up.</summary>
        public const double SightGraceS = 1.5, SightAgainS = 10;
        double sightOver, sightLast = -1e9;

        /// <summary>Fault id: too fast towards a zebra crossing in the dark (Track.DarkSeenM). Judged once per approach, as the front of
        /// the car comes that close: someone without a reflector on the crossing is seen first now, and the car has to stop in what is left.</summary>
        public const string DarkCrossingFault = "dark_crossing";
        double[] toCrossing;

        void JudgeDarkCrossings()
        {
            if (Track.DarkSeenM <= 0) return;
            if (toCrossing == null) { toCrossing = new double[Track.Crossings.Count]; for (int i = 0; i < toCrossing.Length; i++) toCrossing[i] = double.NaN; }
            Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)), front = Ego.Pos + h * 3.6;
            for (int i = 0; i < toCrossing.Length; i++)
            {
                var c = Track.Crossings[i]; Vec2 m = (c.A + c.B) * 0.5, to = m - front, across = c.B - c.A; double half = across.Length / 2;
                double ahead = to.X * h.X + to.Y * h.Y, side = Math.Abs(to.X * h.Y - to.Y * h.X), square = Math.Abs(h.X * across.X + h.Y * across.Y) / (2 * half);
                // On this street, driving across the crossing rather than along it.
                double d = ahead > 0 && ahead < 60 && side < half && square < 0.35 ? ahead - c.Width / 2 : double.NaN, was = toCrossing[i];
                toCrossing[i] = d;
                if (double.IsNaN(d) || double.IsNaN(was) || was <= Track.DarkSeenM || d > Track.DarkSeenM || Ego.Speed < 5 / 3.6) continue;
                Exp(DarkCrossingFault).Tested++;
                double kmh = Ego.Speed * 3.6;
                if (kmh > Sight.SafeKmh(Track.DarkSeenM) + 2) AddFault(DarkCrossingFault, Track.DarkFactId, Severity.Major, Sight.StoppingM(kmh));
            }
        }

        void JudgeSight()
        {
            JudgeDarkCrossings(); JudgeHiddenCrossings(); JudgeChildren(); JudgeBuses();
            if (Track.SightM <= 0) return;
            double kmh = Math.Abs(Ego.Speed) * 3.6, safe = Sight.SafeKmh(Track.SightM), limit, tol;
            // A test only where the sign would let the driver go faster than they can see.
            if (kmh > 5 && Track.SpeedLimitAt(Ego.Pos, out limit, out tol) && limit > safe) Exp(SightFault).Seconds += Dt;
            if (kmh <= safe + 1) { sightOver = 0; return; }
            sightOver += Dt;
            if (sightOver < SightGraceS || Time - sightLast < SightAgainS) return;
            sightLast = Time;
            AddFault(SightFault, Track.SightFactId, Severity.Major, Sight.StoppingM(kmh));
        }
    }
}
