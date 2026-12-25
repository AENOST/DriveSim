// Prototype of a danger drive: vans parked just before zebra crossings, so that somebody about to step out is hidden.
// The learner is judged on what a driver can do about it: come up to the crossing at a speed at which the car still
// stops once the edge of the road by the crossing can be seen. Judged the same whether somebody comes or not - who
// walks there is the town's own people, different every drive - so there is no trick to learn, only the habit.
//
//   HiddenPeople.Park(track, seed, solids)   chooses the vans; before the Simulation is made
//   Track.ParkedVans                         where they stand: the view draws them, and Solids() makes them solid
//
// How far one sees past a van is geometry (SeenM). Where the vans stand is a teaching choice: nearer than the 10 m the law
// keeps free (rf.trafikregler.parkering.overgangsstalle-10m), as badly parked cars do, and the instructor says so.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public sealed class ParkedVan
    {
        public string Id; public Crossing At;
        /// <summary>The middle of the van, and the way it and the learner's lane point (radians).</summary>
        public Vec2 Mid; public double Heading;
        /// <summary>Beside the van, in the middle of the learner's lane.</summary>
        public Vec2 InLane;
        /// <summary>Metres from the front of the learner's car to the stripes when the edge of the road by the crossing comes into view.</summary>
        public double SeenM;
    }

    public static class HiddenPeople
    {
        public const double VanLengthM = 5.2, VanWidthM = 2.0;
        /// <summary>From the front of the van to the stripes.</summary>
        public const double GapM = 6;
        /// <summary>How far the van stands out on the road; the rest of it is on the pavement.</summary>
        const double OnRoadM = 0.85;
        // The driver's eye, from the lane's middle and behind the front of the car, and somebody half a metre from the road.
        const double EyeLeftM = 0.4, EyeBackM = 2.0, PersonOutM = 0.5;

        /// <summary>Parks a van before most of the crossings, where there is room for one. The same seed, the same vans.</summary>
        public static void Park(Track t, uint seed, IList<Obstacle> solids = null)
        {
            t.ParkedVans = new List<ParkedVan>();
            var rng = new Rng(seed ^ 0x51ed270bu);
            foreach (var c in t.Crossings)
                for (int way = 0; way < 2; way++)
                {
                    bool wanted = rng.Next() < 0.8;   // drawn for every place, so one that is full does not move the others
                    Vec2 a = way == 0 ? c.A : c.B, b = way == 0 ? c.B : c.A, m = (a + b) * 0.5;
                    double half = Vec2.Distance(a, b) / 2; Vec2 left = (b - a) * (1 / (2 * half)), along = new Vec2(left.Y, -left.X);
                    double back = c.Width / 2 + GapM + VanLengthM / 2;
                    var van = new ParkedVan
                    {
                        Id = "van_" + c.Id + "_" + way, At = c, Heading = Math.Atan2(along.Y, along.X),
                        Mid = m - along * back - left * (half - OnRoadM + VanWidthM / 2), SeenM = SeenFrom(half, c.Width),
                        InLane = m - along * back - left * (half / 2),
                    };
                    if (wanted && !DangerPlaces.TooEarly(t, seed, DangerKind.HiddenCrossing, van.InLane) && Room(t, van, m, along, left, half, solids)) t.ParkedVans.Add(van);
                }
        }

        /// <summary>The line of sight past the van's front corner to somebody at the edge of the road, in the middle of the crossing.</summary>
        static double SeenFrom(double half, double width)
        {
            double eye = half / 2 - EyeLeftM, corner = half - OnRoadM, person = half + PersonOutM, gap = GapM + width / 2;
            double eyeToPerson = gap * (person - eye) / (person - corner);
            return eyeToPerson - EyeBackM - width / 2;
        }

        static bool Room(Track t, ParkedVan van, Vec2 m, Vec2 along, Vec2 left, double half, IList<Obstacle> solids)
        {
            if (t.Buses != null && t.Buses.Exists(b => Vec2.Distance(b.InLane, van.InLane) < DangerPlaces.ApartM)) return false;
            // The learner's lane has to run straight past it, and nothing else may cross there: no van in a junction or by a drive.
            Vec2 inLane = van.Mid + left * ((half - OnRoadM + VanWidthM / 2) - half / 2); bool straight = false;
            foreach (var l in t.Lanes.Values)
                for (double s = 0; s + 1 <= l.Length; s += 1)
                {
                    Vec2 p = l.PointAt(s); if (Vec2.Distance(p, inLane) > 14) continue;
                    Vec2 d = l.PointAt(s + 1) - p; double same = d.X * along.X + d.Y * along.Y;
                    if (Math.Abs(same) < 0.98) return false;
                    if (same > 0 && Vec2.Distance(p, inLane) < 0.8) straight = true;
                }
            if (!straight) return false;
            if (solids != null)
                foreach (var o in solids)
                {
                    Vec2 d = o.Center - van.Mid; double u = Math.Abs(d.X * along.X + d.Y * along.Y), v = Math.Abs(d.X * left.X + d.Y * left.Y), r = 0.3;
                    if (!o.IsBox) r += o.Radius;
                    else   // the box's reach along each of the van's axes
                    {
                        double ca = Math.Abs(o.Axis.X * along.X + o.Axis.Y * along.Y), sa = Math.Abs(o.Axis.X * left.X + o.Axis.Y * left.Y);
                        u -= o.HalfLength * ca + o.HalfWidth * sa; v -= o.HalfLength * sa + o.HalfWidth * ca;
                    }
                    if (u < VanLengthM / 2 + r && v < VanWidthM / 2 + r) return false;
                }
            return true;
        }

        /// <summary>The town's solid things and the vans, for Simulation.SetObstacles.</summary>
        public static List<Obstacle> Solids(Track t, IList<Obstacle> town)
        {
            var all = town != null ? new List<Obstacle>(town) : new List<Obstacle>();
            foreach (var v in t.ParkedVans) all.Add(Obstacle.Box(v.Mid, new Vec2(Math.Cos(v.Heading), Math.Sin(v.Heading)), VanLengthM / 2, VanWidthM / 2));
            return all;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>Fault id: too fast past a van that hides a crossing. Judged once per approach, as the road's edge comes into view.</summary>
        public const string HiddenCrossingFault = "hidden_crossing";
        double[] toHidden;

        void JudgeHiddenCrossings()
        {
            var vans = Track.ParkedVans; if (vans == null) return;
            if (toHidden == null) { toHidden = new double[vans.Count]; for (int i = 0; i < toHidden.Length; i++) toHidden[i] = double.NaN; }
            Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)), front = Ego.Pos + h * CarFrontM;
            for (int i = 0; i < toHidden.Length; i++)
            {
                var v = vans[i]; Vec2 to = (v.At.A + v.At.B) * 0.5 - front, along = new Vec2(Math.Cos(v.Heading), Math.Sin(v.Heading));
                double ahead = to.X * along.X + to.Y * along.Y, side = Math.Abs(to.X * along.Y - to.Y * along.X);
                double d = ahead > 0 && ahead < 60 && side < Vec2.Distance(v.At.A, v.At.B) / 2 && Dot(h, along) > 0.9 ? ahead - v.At.Width / 2 : double.NaN, was = toHidden[i];
                toHidden[i] = d;
                if (double.IsNaN(d) || double.IsNaN(was) || was <= v.SeenM || d > v.SeenM || Ego.Speed < 5 / 3.6) continue;
                Exp(HiddenCrossingFault).Tested++;
                double kmh = Ego.Speed * 3.6;
                bool fast = kmh > Sight.SafeKmh(v.SeenM) + 2;
                Dangers.Add(new DangerMoment { Kind = DangerKind.HiddenCrossing, T = Time, SpeedKmh = kmh, ToM = v.SeenM, HaveM = v.SeenM, TooFast = fast });
                if (fast) AddFault(HiddenCrossingFault, Track.HiddenFactId, Severity.Major, Sight.StoppingM(kmh));
            }
        }
    }
}
