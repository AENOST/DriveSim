// Prototype of a danger drive: buses standing at the side of the road to let people on and off. Now and then somebody steps out
// in front of one. The learner is judged on what a driver can do about it: pass so slowly that the car still stops once
// the road in front of the bus can be seen. The same whether somebody comes or not.
//
//   StandingBuses.Place(track, seed, solids)   chooses the places; on the drive's own track, before the Simulation is made
//   Track.Buses                                where they stand: the view draws them, and Solids() makes them solid
//
// The other traffic drives round them. A lane here is 4.5 m and a bus 2.5 m, so a car passes by moving 1.9 m to the left - its side is
// half a metre over the middle - while the oncoming lane moves half a metre away. Both fit at once, so nobody has to wait for
// anybody. It is done by bending the lanes themselves: whoever follows a lane, the view included, follows it round.
//
// Where they stand, how far in front people cross and how often are teaching choices, never shown as limits. The law says "a
// sufficiently low speed" near a bus that has stopped for its passengers (rf.trafiksakerhet.anpassa-hastighet.stannad-buss).
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public sealed class StandingBus
    {
        public string Id; public Vec2 Mid; public double Heading;
        /// <summary>Where the learner passes the people who cross in front of it: on the bent lane.</summary>
        public Vec2 InLane;
        /// <summary>Who steps out, as an index in Track.Pedestrians, or -1. Somebody stands there either way.</summary>
        public int Runner = -1;
    }

    public static class StandingBuses
    {
        public const double LengthM = 10, WidthM = 2.5;
        /// <summary>How far in front of the bus people cross.</summary>
        public const double GapM = 3;
        /// <summary>How far to the left the lane goes round it, and the oncoming one away from it.</summary>
        public const double AsideM = 1.9, AwayM = 0.5;
        // Bending out and back again, and what has to be free round it.
        const double RampM = 22, JunctionM = 38, CrossingM = 40, BetweenM = 120, WalkKmh = 5;
        // Across the road, from its right edge: where the person waits, where they are seen, and how far out they come.
        public const double WaitsM = -0.6;
        const double SeenAtM = 2.0, OutM = 3.4;
        // The driver's eye, from the middle of the car and behind its front.
        const double EyeLeftM = 0.4, EyeBackM = 2.0, OneInSteps = 0.4;

        /// <summary>Metres from the front of the car to the people's line when somebody by the corner of the bus comes into view.</summary>
        public static double SeenM(double laneM)
        {
            double eye = laneM / 2 + AsideM + EyeLeftM;
            return GapM * (eye - SeenAtM) / (WidthM - SeenAtM) - EyeBackM;
        }
        /// <summary>From setting off to being seen, in seconds, and LeadS more: a careful driver who needs a whole second to react
        /// has to be able to brake before the instructor does. The line of sight meets them about that much earlier too.</summary>
        public static double HiddenS { get { return (SeenAtM - WaitsM) / (WalkKmh / 3.6) + LeadS; } }
        const double LeadS = 0.4;
        public const double LaneM = 4.5;
        public static double SafeKmh { get { return Sight.SafeKmh(SeenM(LaneM)); } }

        public static void Place(Track t, uint seed, IList<Obstacle> solids = null)
        {
            t.Buses = new List<StandingBus>(); t.Pedestrians = new List<PedestrianSpec>(t.Pedestrians);
            var rng = new Rng(seed ^ 0x6b43a9b5u); bool mixed = t.ChildrenFactId != null || t.HiddenFactId != null;   // among other dangers: fewer, so that the others get room too
            foreach (var c in t.Carriageways)
            {
                if (c.Rural || c.Line.IsRing || Math.Abs(c.Width / 2 - LaneM) > 0.01) continue;
                for (int turn = 0, first = rng.Next() < 0.5 ? 0 : 1; turn < 2; turn++)
                {
                    int way = (first + turn) % 2;
                    for (double s = JunctionM + rng.Next() * 20; s < c.Line.Length - JunctionM; s += 4)
                    {
                        Vec2 along = c.Line.PointAt(s + 0.5) - c.Line.PointAt(s - 0.5); along = along * ((way == 0 ? 1 : -1) / along.Length);
                        Vec2 right = new Vec2(along.Y, -along.X), edge = c.Line.PointAt(s) + right * LaneM;
                        var bus = new StandingBus { Id = "bus_" + c.Id + "_" + way + "_" + s.ToString("0", System.Globalization.CultureInfo.InvariantCulture), Mid = edge - right * (WidthM / 2), Heading = Math.Atan2(along.Y, along.X) };
                        Vec2 line = edge + along * (LengthM / 2 + GapM); bus.InLane = line - right * (LaneM / 2 + AsideM);
                        Vec2 waits = line - right * WaitsM;
                        if (DangerPlaces.TooEarly(t, seed, DangerKind.Bus, bus.InLane) || !Room(t, bus, along, edge - right * (LaneM / 2), waits, solids)) continue;
                        if (mixed && rng.Next() < 0.3) { s += BetweenM; continue; }
                        bool steps = rng.Next() < OneInSteps; if (steps) bus.Runner = t.Pedestrians.Count;
                        t.Pedestrians.Add(new PedestrianSpec
                        {
                            Id = bus.Id + "_who", A = waits, B = steps ? line - right * OutM : waits, SpeedKmh = WalkKmh, PeriodS = 1,
                            Child = new ChildSpec { Heading = Math.Atan2(-right.Y, -right.X), Runs = steps, Adult = true },
                        });
                        t.Buses.Add(bus); s += BetweenM;
                    }
                }
            }
            if (t.Buses.Count > 0) BendLanes(t);
        }

        static bool Room(Track t, StandingBus bus, Vec2 along, Vec2 inLane, Vec2 waits, IList<Obstacle> solids)
        {
            foreach (var b in t.Buses) if (Vec2.Distance(b.Mid, bus.Mid) < BetweenM) return false;
            foreach (var c in t.Crossings) if (Vec2.Distance((c.A + c.B) * 0.5, inLane) < CrossingM) return false;
            bool straight = false;   // the lane runs straight past it all the way, and no other road is near
            foreach (var l in t.Lanes.Values)
                for (double s = 0; s + 1 <= l.Length; s += 1)
                {
                    Vec2 p = l.PointAt(s); if (Vec2.Distance(p, inLane) > JunctionM) continue;
                    Vec2 d = l.PointAt(s + 1) - p; double same = d.X * along.X + d.Y * along.Y;
                    if (Math.Abs(same) < 0.98) return false;
                    if (same > 0 && Vec2.Distance(p, inLane) < 0.8) straight = true;
                }
            if (!straight) return false;
            if (solids != null) foreach (var o in solids)
                if (Vec2.Distance(o.Center, waits) < 0.6 + (o.IsBox ? Math.Sqrt(o.HalfLength * o.HalfLength + o.HalfWidth * o.HalfWidth) : o.Radius)) return false;
            return true;
        }

        /// <summary>A point of a way that goes in direction d, moved round the buses beside it. Smooth, and the same for everybody.</summary>
        public static Vec2 Round(Track t, Vec2 p, Vec2 d)
        {
            if (t.Buses == null) return p;
            foreach (var b in t.Buses)
            {
                Vec2 along = new Vec2(Math.Cos(b.Heading), Math.Sin(b.Heading)), left = new Vec2(-along.Y, along.X), m = p - b.Mid;
                double u = m.X * along.X + m.Y * along.Y, v = m.X * left.X + m.Y * left.Y, dir = d.X * along.X + d.Y * along.Y;
                // Full from the back of the bus until past the people in front of it.
                double back = -LengthM / 2 - 2, front = LengthM / 2 + GapM + 2, past = u < back ? back - u : u > front ? u - front : 0;
                if (past >= RampM) continue;
                double own = LaneM / 2 - WidthM / 2, other = own + LaneM, k = 0.5 + 0.5 * Math.Cos(Math.PI * past / RampM);
                if (dir > 0 && Math.Abs(v - own) < 1) return p + left * (AsideM * k);
                if (dir < 0 && Math.Abs(v - other) < 1) return p + left * (AwayM * k);
            }
            return p;
        }

        static void BendLanes(Track t)
        {
            var bent = new Dictionary<string, Lane>();
            foreach (var kv in t.Lanes)
            {
                var l = kv.Value; bent[kv.Key] = l; if (l.IsRing) continue;
                var pts = new List<Vec2>(); bool any = false;
                for (int i = 1; i < l.Points.Length; i++)
                {
                    Vec2 a = l.Points[i - 1], d = l.Points[i] - a; double len = d.Length; if (len < 1e-9) { pts.Add(a); continue; }
                    d = d * (1 / len); int n = 1;
                    foreach (var b in t.Buses) if (Simulation.DistanceToSegment(b.Mid, a, l.Points[i]) < 8) n = Math.Max(n, (int)Math.Ceiling(len / 2));
                    for (int k = 0; k < n; k++) { Vec2 p = a + d * (len * k / n), q = Round(t, p, d); any |= Vec2.Distance(p, q) > 1e-9; pts.Add(q); }
                    if (i == l.Points.Length - 1) pts.Add(Round(t, l.Points[i], d));
                }
                if (any) bent[kv.Key] = Lane.Polyline(l.Id, l.SpeedLimitKmh, pts.ToArray());
            }
            t.Lanes = bent;
        }

        /// <summary>How fast the others pass here at most, km/h; no limit away from the buses.</summary>
        public static double OthersKmh(Track t, Vec2 p)
        {
            if (t.Buses != null)
                foreach (var b in t.Buses)
                {
                    Vec2 along = new Vec2(Math.Cos(b.Heading), Math.Sin(b.Heading)), m = p - b.InLane;
                    double u = m.X * along.X + m.Y * along.Y, v = Math.Abs(m.X * along.Y - m.Y * along.X);
                    if (v < 1 && u < 2 && u > -LengthM - GapM) return SafeKmh;
                }
            return double.PositiveInfinity;
        }

        /// <summary>The town's solid things and the buses, for Simulation.SetObstacles.</summary>
        public static List<Obstacle> Solids(Track t, IList<Obstacle> town)
        {
            var all = town != null ? new List<Obstacle>(town) : new List<Obstacle>();
            foreach (var b in t.Buses) all.Add(Obstacle.Box(b.Mid, new Vec2(Math.Cos(b.Heading), Math.Sin(b.Heading)), LengthM / 2, WidthM / 2));
            return all;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>Fault id: too fast past a bus that has stopped for its passengers. Judged once each time.</summary>
        public const string BusFault = "standing_bus";
        double[] toBus; bool[] stepsDecided;

        internal static double DistanceToSegment(Vec2 p, Vec2 a, Vec2 b) { return SegmentDistance(p, a, b); }

        void JudgeBuses()
        {
            var buses = Track.Buses; if (buses == null) return;
            ReadyToRun();
            if (toBus == null) { toBus = new double[buses.Count]; for (int i = 0; i < toBus.Length; i++) toBus[i] = double.NaN; stepsDecided = new bool[toBus.Length]; }
            double seen = StandingBuses.SeenM(StandingBuses.LaneM);
            Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)), front = Ego.Pos + h * CarFrontM;
            for (int i = 0; i < toBus.Length; i++)
            {
                var b = buses[i]; Vec2 to = b.InLane - front, along = new Vec2(Math.Cos(b.Heading), Math.Sin(b.Heading));
                double ahead = Dot(to, along), side = Math.Abs(to.X * along.Y - to.Y * along.X);
                double d = ahead > 0 && ahead < 60 && side < 3 && Dot(h, along) > 0.9 ? ahead : double.NaN, was = toBus[i];
                toBus[i] = d; if (double.IsNaN(d) || double.IsNaN(was)) continue;
                // They set off so that they come into view about when the learner could see them. Then or not at all: with other traffic near,
                // nobody steps out, because after it has passed there would be too little time left for the learner.
                if (b.Runner >= 0 && !stepsDecided[i] && d > seen && d - seen <= Ego.Speed * StandingBuses.HiddenS && Ego.Speed > 5 / 3.6)
                {
                    stepsDecided[i] = true; if (!TrafficNear(b.InLane)) ranAt[b.Runner] = Time;
                }
                if (was <= seen || d > seen || Ego.Speed < 5 / 3.6) continue;
                Exp(BusFault).Tested++;
                double kmh = Ego.Speed * 3.6; bool fast = kmh > StandingBuses.SafeKmh + 2;
                if (fast) AddFault(BusFault, Track.BusFactId, Severity.Major, Sight.StoppingM(kmh));
                Dangers.Add(new DangerMoment { Kind = DangerKind.Bus, T = Time, SpeedKmh = kmh, ToM = seen, HaveM = seen, TooFast = fast, Ran = b.Runner >= 0 && !double.IsNaN(ranAt[b.Runner]) });
            }
        }
    }
}
