// Prototype of a danger drive: children playing by the side of the road, between the crossings. Now and then one of them
// runs out after a ball. The learner is judged on what a driver can do about it: come up to them at a speed at which the
// car still stops - the same whether a child runs or not, so there is no trick to learn, only the habit.
//
//   ChildrenNear.Place(track, seed, solids)   chooses the places; before the Simulation is made
//   Track.Children                            where they are; the children themselves are in Track.Pedestrians
//
// Everything about where they stand, how often one runs and from how far is judged is a teaching choice, never shown as a limit.
// The law says only "a sufficiently low speed" near children on or beside the road (rf.trafiksakerhet.anpassa-hastighet.barn).
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    /// <summary>What a child by the road does: faces a friend, and may run out as the learner comes. Also the grown-up in front of a
    /// standing bus (StandingBus.cs), who walks out and back the same way.</summary>
    public sealed class ChildSpec { public double Heading; public bool Runs, Adult; }

    public sealed class ChildrenSpot
    {
        public string Id;
        /// <summary>On the learner's lane, beside the children, and the way that lane goes (radians).</summary>
        public Vec2 InLane; public double Heading;
        /// <summary>The child who runs, as an index in Track.Pedestrians; -1 when nobody does.</summary>
        public int Runner = -1;
    }

    public static class ChildrenNear
    {
        /// <summary>How far the front of the car is from them when it is judged, and when a child who runs sets off.</summary>
        public const double JudgedM = 18;
        /// <summary>The car should be able to stop this far before them.</summary>
        public const double ShortM = 3;
        /// <summary>A child who runs goes this fast to the middle of the lane, and stands there this long (the ball).</summary>
        public const double RunKmh = 10, PauseS = 1.0;
        /// <summary>How far beside the edge of the road they stand.</summary>
        public const double OutM = 0.7;
        // How far they are from each other; how far it is between two places, to a crossing and to a junction.
        const double ApartM = 1.5, BetweenM = 60, CrossingM = 35, JunctionM = 25, OneInRuns = 0.35;

        public static double SafeKmh { get { return Sight.SafeKmh(JudgedM - ShortM); } }

        /// <summary>Puts two children at places spread over the town. The same seed, the same places.</summary>
        public static void Place(Track t, uint seed, IList<Obstacle> solids = null)
        {
            t.Children = new List<ChildrenSpot>(); t.Pedestrians = new List<PedestrianSpec>(t.Pedestrians);   // the drive's own list: the track is shared
            var rng = new Rng(seed ^ 0x2f6e2b1du); var pavements = new List<Vec2>(); var seen = new HashSet<WalkLoop>();
            foreach (var p in t.Pedestrians)
                if (p.Loop != null && seen.Add(p.Loop)) for (double s = 0; s < p.Loop.Length; s += 2) { double h; pavements.Add(p.Loop.At(s, out h)); }
            foreach (var c in t.Carriageways)
            {
                if (c.Rural) continue;
                for (int way = 0; way < 2; way++)
                {
                    double last = -BetweenM * rng.Next();   // so they are not at the same places every drive
                    for (double s = JunctionM; s < c.Line.Length - JunctionM; s += 5)
                    {
                        if (s - last < BetweenM) continue;
                        Vec2 along = c.Line.PointAt(s + 0.5) - c.Line.PointAt(s - 0.5); along = along * ((way == 0 ? 1 : -1) / along.Length);
                        Vec2 right = new Vec2(along.Y, -along.X), mid = c.Line.PointAt(s), kerb = mid + right * (c.Width / 2 + OutM);
                        if (DangerPlaces.TooEarly(t, seed, DangerKind.Children, mid + right * (c.Width / 4)) || !Room(t, mid + right * (c.Width / 4), along, kerb, pavements, solids)) continue;
                        last = s;
                        var spot = new ChildrenSpot { Id = "children_" + c.Id + "_" + way + "_" + s.ToString("0", System.Globalization.CultureInfo.InvariantCulture), InLane = mid + right * (c.Width / 4), Heading = Math.Atan2(along.Y, along.X) };
                        bool runs = rng.Next() < OneInRuns;
                        for (int k = 0; k < 2; k++)
                        {
                            Vec2 at = kerb + along * ((k == 0 ? -0.5 : 0.5) * ApartM), to = along * (k == 0 ? 1 : -1);
                            bool goes = runs && k == 0; if (goes) spot.Runner = t.Pedestrians.Count;
                            t.Pedestrians.Add(new PedestrianSpec
                            {
                                Id = spot.Id + "_" + k, A = at, B = goes ? at - right * (OutM + c.Width / 4) : at, SpeedKmh = RunKmh, PeriodS = 1,
                                Child = new ChildSpec { Heading = Math.Atan2(to.Y, to.X), Runs = goes },
                            });
                        }
                        t.Children.Add(spot);
                    }
                }
            }
        }

        static bool Room(Track t, Vec2 inLane, Vec2 along, Vec2 kerb, List<Vec2> pavements, IList<Obstacle> solids)
        {
            if (DangerPlaces.Taken(t, inLane)) return false;
            foreach (var c in t.Crossings) if (Vec2.Distance((c.A + c.B) * 0.5, inLane) < CrossingM) return false;
            if (!pavements.Exists(p => Vec2.Distance(p, kerb) < 3)) return false;
            bool straight = false;   // the learner's lane runs straight past them, and no other road is near
            foreach (var l in t.Lanes.Values)
                for (double s = 0; s + 1 <= l.Length; s += 1)
                {
                    Vec2 p = l.PointAt(s); if (Vec2.Distance(p, inLane) > JunctionM) continue;
                    Vec2 d = l.PointAt(s + 1) - p; double same = d.X * along.X + d.Y * along.Y;
                    if (Math.Abs(same) < 0.98) return false;
                    if (same > 0 && Vec2.Distance(p, inLane) < 0.8) straight = true;
                }
            if (!straight) return false;
            if (solids != null)
                foreach (var o in solids)
                    if (Vec2.Distance(o.Center, kerb) < ApartM / 2 + 0.6 + (o.IsBox ? Math.Sqrt(o.HalfLength * o.HalfLength + o.HalfWidth * o.HalfWidth) : o.Radius)) return false;
            return true;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>Fault id: too fast towards children by the road. Judged once each time the learner comes up to them.</summary>
        public const string ChildrenFault = "children_near";
        double[] toChildren, ranAt;   // per place; and per pedestrian, when a child set off (NaN: not yet)

        /// <summary>A child at time t. They run out once, stand there for a moment and run back. Until they set off nobody
        /// knows that they will, the instructor's brake included.</summary>
        PedestrianState ChildAt(int i, double t)
        {
            var p = Track.Pedestrians[i]; var st = new PedestrianState { Id = p.Id, Pos = p.A, Heading = p.Child.Heading };
            double u = ranAt == null ? double.NaN : t - ranAt[i], run = p.WalkS;
            if (!p.Child.Runs || !(u >= 0) || u >= 2 * run + ChildrenNear.PauseS) return st;
            bool back = u > run + ChildrenNear.PauseS; double k = back ? 1 - (u - run - ChildrenNear.PauseS) / run : Math.Min(1, u / run);
            Vec2 d = back ? p.A - p.B : p.B - p.A; st.Active = true; st.Pos = p.A + (p.B - p.A) * k; st.Heading = Math.Atan2(d.Y, d.X);
            return st;
        }

        void JudgeChildren()
        {
            var spots = Track.Children; if (spots == null) return;
            ReadyToRun();
            if (toChildren == null) { toChildren = new double[spots.Count]; for (int i = 0; i < toChildren.Length; i++) toChildren[i] = double.NaN; }
            Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)), front = Ego.Pos + h * CarFrontM;
            for (int i = 0; i < toChildren.Length; i++)
            {
                var c = spots[i]; Vec2 to = c.InLane - front, along = new Vec2(Math.Cos(c.Heading), Math.Sin(c.Heading));
                double ahead = Dot(to, along), side = Math.Abs(to.X * along.Y - to.Y * along.X);
                double d = ahead > 0 && ahead < 60 && side < 3 && Dot(h, along) > 0.9 ? ahead : double.NaN, was = toChildren[i];
                toChildren[i] = d;
                if (double.IsNaN(d) || double.IsNaN(was) || was <= ChildrenNear.JudgedM || d > ChildrenNear.JudgedM || Ego.Speed < 5 / 3.6) continue;
                Exp(ChildrenFault).Tested++;
                double kmh = Ego.Speed * 3.6;
                bool fast = kmh > ChildrenNear.SafeKmh + 2;
                if (fast) AddFault(ChildrenFault, Track.ChildrenFactId, Severity.Major, Sight.StoppingM(kmh));
                // Nobody runs in front of the other traffic: it does not look out for them.
                if (c.Runner >= 0 && double.IsNaN(ranAt[c.Runner]) && !TrafficNear(c.InLane)) ranAt[c.Runner] = Time;
                Dangers.Add(new DangerMoment { Kind = DangerKind.Children, T = Time, SpeedKmh = kmh, ToM = ChildrenNear.JudgedM, HaveM = ChildrenNear.JudgedM - ChildrenNear.ShortM, TooFast = fast, Ran = c.Runner >= 0 && ranAt[c.Runner] == Time });
            }
        }

        void ReadyToRun()
        {
            if (ranAt != null) return;
            ranAt = new double[Pedestrians.Length]; for (int i = 0; i < ranAt.Length; i++) ranAt[i] = double.NaN;
        }

        bool TrafficNear(Vec2 p)
        {
            foreach (var n in Npcs) if (n.Active && Vec2.Distance(n.Pos, p) < ChildrenNear.JudgedM) return true;
            return false;
        }
    }
}
