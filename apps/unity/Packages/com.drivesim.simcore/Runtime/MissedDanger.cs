// "What did you miss?" after a danger drive: the approach that went worst, seen again from above, beside the same approach at a
// speed that would have been enough. Only what was measured in the drive - the speed at the moment the danger was judged - and
// the stopping distances the verdict itself uses (Sight.StoppingM). FaultCoach draws it; nothing here decides a point.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public enum DangerKind { HiddenCrossing, Children, Bus }

    /// <summary>One time the learner came up to a danger, too fast or not.</summary>
    public sealed class DangerMoment
    {
        public DangerKind Kind; public double T, SpeedKmh;
        /// <summary>From the front of the car to the stripes or the children, and how much of it there was to stop in.</summary>
        public double ToM, HaveM;
        public bool TooFast;
        /// <summary>A child set off just then. With a van it is not known: nobody could see.</summary>
        public bool Ran;
        public double StopM { get { return Sight.StoppingM(SpeedKmh); } }
        /// <summary>A whole number of km/h that is enough.</summary>
        public double EnoughKmh { get { return Math.Floor(Sight.SafeKmh(HaveM)); } }
    }

    public static class MissedDanger
    {
        /// <summary>The time the car needed most metres more than it had; null when every approach was slow enough.</summary>
        public static DangerMoment Worst(Simulation sim)
        {
            DangerMoment worst = null;
            foreach (var d in sim.Dangers) if (d.TooFast && (worst == null || d.StopM - d.HaveM > worst.StopM - worst.HaveM)) worst = d;
            return worst;
        }

        /// <summary>How far the car has come t seconds after it could react: one second at the same speed, then even braking,
        /// so that it stops after exactly Sight.StoppingM.</summary>
        public static double TravelledM(double kmh, double t)
        {
            double v = kmh / 3.6, stop = Sight.StoppingM(kmh), reaction = Math.Min(v * ReactionS, stop);
            if (t <= 0 || v <= 0) return 0;
            if (t * v <= reaction) return t * v;
            double braking = stop - reaction, takes = 2 * braking / v, u = Math.Min(t - reaction / v, takes);
            return takes <= 0 ? stop : reaction + v * u - v * u * u / (2 * takes);
        }
        public const double ReactionS = 1.0;
        /// <summary>How long it takes to stand still.</summary>
        public static double StopsAfterS(double kmh) { double v = kmh / 3.6; return v <= 0 ? 0 : ReactionS + 2 * Math.Max(0, Sight.StoppingM(kmh) - v * ReactionS) / v; }

        public static string Headline(bool sv) { return sv ? "Vad missade du?" : "What did you miss?"; }

        /// <summary>One or two sentences, as the instructor would say it.</summary>
        public static string Say(DangerMoment d, bool sv)
        {
            string over = Math.Max(1, Math.Round(d.StopM - d.ToM)).ToString("0"), fast = d.SpeedKmh.ToString("0"); bool past = d.StopM > d.ToM + 0.5;
            if (d.Kind == DangerKind.HiddenCrossing)
                return sv ? "Först här syns den som är på väg ut bakom skåpbilen. I " + fast + " km/h hade du stannat ungefär " + over + " meter för sent."
                          : "Only here can you see someone coming out from behind the van. At " + fast + " km/h you would have stopped about " + over + " metres too late.";
            if (d.Kind == DangerKind.Bus)
                return (sv ? "Först här syns den som går ut framför bussen. I " + fast + " km/h hade du stannat ungefär " + over + " meter för sent."
                           : "Only here can you see someone stepping out in front of the bus. At " + fast + " km/h you would have stopped about " + over + " metres too late.")
                     + (d.Ran ? (sv ? " Den här gången gick någon ut." : " This time someone did step out.") : (sv ? " Den här gången gick ingen ut, men det kunde du inte veta." : " This time nobody stepped out, but you couldn't know that."));
            string ran = d.Ran ? (sv ? " Den här gången sprang ett barn ut." : " This time a child did run out.") : (sv ? " Den här gången sprang ingen ut, men det kunde du inte veta." : " This time nobody ran out, but you couldn't know that.");
            return (past ? (sv ? "Om ett barn springer ut här, stannar du ungefär " + over + " meter för sent i " + fast + " km/h." : "If a child runs out here, you stop about " + over + " metres too late at " + fast + " km/h.")
                         : (sv ? "Om ett barn springer ut här, stannar du alldeles för nära i " + fast + " km/h." : "If a child runs out here, you stop far too close at " + fast + " km/h.")) + ran;
        }

        /// <summary>The label on each of the two cars' roads.</summary>
        public static string Label(double kmh, bool own, bool sv)
        {
            string n = kmh.ToString("0") + " km/h", m = Sight.StoppingM(kmh).ToString("0");
            return own ? (sv ? "Du: " + n + ", ungefär " + m + " m att stanna" : "You: " + n + ", about " + m + " m to stop")
                       : (sv ? "I " + n + ": ungefär " + m + " m" : "At " + n + ": about " + m + " m");
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>Every danger the learner has come up to in a danger drive, in order.</summary>
        public readonly List<DangerMoment> Dangers = new List<DangerMoment>();
    }
}
