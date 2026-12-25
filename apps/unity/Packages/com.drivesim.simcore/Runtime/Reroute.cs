// A new route after a missed turn (Kirill, 2026-12-24: "if the user has missed a turn, make it so the route is like
// being updated"). Works like the navigator in a car: from the road the learner is actually on, the shortest legal way
// back to the rest of the planned route, or to its end.
//
// Two things a navigator does not care about, and a lesson does:
//   - What the lesson is for. A shorter way that cuts out what was planned (the number of junctions, so many metres
//     of fast road, so many crossings) is taken only when nothing better exists.
//   - Whether there is a way at all. Small tracks end at their edges. Then the learner is asked to stop on the road
//     they are on, and if too little of the lesson has been driven it is not passed (Lesson.Short).
//
// Only legal moves of the network are used, never a U-turn. A learner who makes one gets a route from there.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    /// <summary>Which road of the network a car is on. A road is a stretch of a lane: from the junction that leads into
    /// it to the junction it leads to.</summary>
    public sealed class RoadFinder
    {
        const double SideM = 2.2, TurnedDeg = 40;
        readonly Track t;
        readonly Dictionary<string, Vec2> span = new Dictionary<string, Vec2>();   // X from, Y to, along the road's lane

        public RoadFinder(Track track)
        {
            t = track;
            foreach (var r in t.Network.Roads.Values) span[r.Id] = new Vec2(0, t.Lanes[r.Lane].Length);
            foreach (var j in t.Network.Junctions)
                foreach (var m in j.Moves)
                {
                    Lane a = t.Lanes[t.Network.Roads[m.From].Lane], b = t.Lanes[t.Network.Roads[m.To].Lane];
                    span[m.From] = new Vec2(span[m.From].X, Math.Min(span[m.From].Y, a.ProjectS(t.Zones[j.AtZone].Mid)));
                    span[m.To] = new Vec2(Math.Max(span[m.To].X, b.ProjectS(t.Zones[m.Zone].Mid)), span[m.To].Y);
                }
        }

        /// <summary>Metres from p to the end of the road.</summary>
        public double Left(string road, Vec2 p) { return Math.Max(0, span[road].Y - t.Lanes[t.Network.Roads[road].Lane].ProjectS(p)); }
        public double Length(string road) { return Math.Max(0, span[road].Y - span[road].X); }

        /// <summary>The road the car drives along, in its lane and the right way, or null: in a junction, on the wrong
        /// side, off the road. `likely` is looked at first: it nearly always is that one.</summary>
        public string At(Vec2 p, double heading, string likely)
        {
            if (On(likely, p, heading)) return likely;
            foreach (var j in t.Network.Junctions) if (t.Zones[j.AtZone].Contains(p)) return null;
            foreach (var r in t.Network.Roads.Keys) if (On(r, p, heading)) return r;
            return null;
        }

        bool On(string road, Vec2 p, double heading) { double dir; return Along(road, p, heading, out dir); }

        /// <summary>Is the car on this road, and which way does the road go there (radians)?</summary>
        public bool Along(string road, Vec2 p, double heading, out double dir)
        {
            dir = double.NaN;
            Lane l = t.Lanes[t.Network.Roads[road].Lane]; if (l.IsRing) return false;
            Vec2 s = span[road];
            double at = l.ProjectS(p);
            if (at < s.X || at > s.Y || Vec2.Distance(l.PointAt(at), p) > SideM) return false;
            Vec2 d = l.PointAt(Math.Min(l.Length, at + 1)) - l.PointAt(Math.Max(0, at - 1));
            dir = Math.Atan2(d.Y, d.X);
            return Math.Abs(Math.IEEERemainder(heading - dir, 2 * Math.PI)) < TurnedDeg * Math.PI / 180;
        }
    }

    public static class Rerouter
    {
        const double StopRoomM = 25;      // out of a turn, this far short of the finish zone's middle leaves time to stop in it
        const double PaceMps = 6;         // town driving with its waiting, to judge whether there is time for a way

        /// <summary>What has been driven of the lesson so far, in the terms the plan was asked for.</summary>
        public struct Driven { public int Followed; public double FastM, SlowM; public int Crossings, Children; }

        sealed class Leg { public string Road; public Leg Before; public Junction Junction; public Move Move; public double M; }   // M: metres to the start of the road

        /// <summary>The rest of the lesson, from `road` at `pos`. `next` is the first step of the old plan that was not
        /// done. Null when no lesson can end from here at all.</summary>
        public static Lesson From(Track t, RoadFinder roads, Lesson old, int next, string road, Vec2 pos, Driven driven, double secondsLeft)
        {
            var opt = old.Options; int planned = Math.Max(old.PlannedJunctions, 0);
            var reach = Reach(t, roads, road, pos);

            // Back onto the old route at any of its roads still ahead, then on along it.
            var ways = new List<KeyValuePair<double, List<KeyValuePair<Junction, Move>>>>();
            var rest = new List<KeyValuePair<Junction, Move>>();
            for (int i = next; i < old.Steps.Count; i++) if (old.Steps[i].Move != null) rest.Add(new KeyValuePair<Junction, Move>(old.Steps[i].Junction, old.Steps[i].Move));
            for (int k = 0; k < rest.Count; k++)
            {
                Leg leg; if (!reach.TryGetValue(rest[k].Value.To, out leg)) continue;
                var way = Path(leg); double m = leg.M;
                for (int i = k + 1; i < rest.Count; i++) { way.Add(rest[i]); m += roads.Length(rest[i].Value.From); }
                ways.Add(new KeyValuePair<double, List<KeyValuePair<Junction, Move>>>(m, way));
            }
            Lesson best = Pick(t, old, road, pos, ways, driven, opt, planned, secondsLeft);
            if (best != null && !best.Short) return best;

            // No way back to it that keeps the lesson whole: end on any road that can be reached.
            foreach (var leg in reach.Values) ways.Add(new KeyValuePair<double, List<KeyValuePair<Junction, Move>>>(leg.M, Path(leg)));
            return Pick(t, old, road, pos, ways, driven, opt, planned, secondsLeft);
        }

        /// <summary>The shortest way that keeps all that was planned; else one that keeps what the lesson must have; else
        /// the shortest there is, marked Short.</summary>
        static Lesson Pick(Track t, Lesson old, string road, Vec2 pos, List<KeyValuePair<double, List<KeyValuePair<Junction, Move>>>> ways, Driven driven, PlanOptions opt, int planned, double secondsLeft)
        {
            ways.Sort((a, b) => a.Key != b.Key ? a.Key.CompareTo(b.Key) : a.Value.Count.CompareTo(b.Value.Count));
            int least = Math.Min(opt.MinJunctions, planned);
            Lesson enough = null, any = null;
            foreach (var w in ways)
            {
                string end = w.Value.Count > 0 ? w.Value[w.Value.Count - 1].Value.To : road;
                var fin = t.Network.Roads[end].FinishZone;
                if (fin == null) continue;
                if (w.Value.Count == 0)   // on this very road: only if the place to stop is still ahead
                {
                    Lane l = t.Lanes[t.Network.Roads[road].Lane];
                    if (l.ProjectS(t.Zones[fin].Mid) < l.ProjectS(pos) + StopRoomM) continue;
                }
                int followed = driven.Followed + w.Value.Count;
                bool whole = followed >= least, inTime = w.Key / PaceMps <= secondsLeft;
                if (!(whole && inTime) && any != null) continue;
                var plan = RoutePlanner.Build(t, old, w.Value, end, opt);
                plan.StartRoad = road; plan.StartPos = pos; plan.PlannedJunctions = planned;
                whole = whole && RoutePlanner.Fits(t, plan, opt, driven);
                plan.Short = !whole;
                if (whole && inTime && followed >= planned) return plan;
                if (whole && inTime && enough == null) enough = plan;
                if (any == null) any = plan;
            }
            return enough ?? any;
        }

        static List<KeyValuePair<Junction, Move>> Path(Leg leg)
        {
            var way = new List<KeyValuePair<Junction, Move>>();
            for (; leg.Before != null; leg = leg.Before) way.Add(new KeyValuePair<Junction, Move>(leg.Junction, leg.Move));
            way.Reverse();
            return way;
        }

        /// <summary>Every road that can be reached, by its shortest way.</summary>
        static Dictionary<string, Leg> Reach(Track t, RoadFinder roads, string from, Vec2 pos)
        {
            var moves = new Dictionary<string, List<KeyValuePair<Junction, Move>>>();
            foreach (var j in t.Network.Junctions)
                foreach (var m in j.Moves)
                {
                    List<KeyValuePair<Junction, Move>> l;
                    if (!moves.TryGetValue(m.From, out l)) moves[m.From] = l = new List<KeyValuePair<Junction, Move>>();
                    l.Add(new KeyValuePair<Junction, Move>(j, m));
                }
            var done = new Dictionary<string, Leg>(); var open = new List<Leg> { new Leg { Road = from } };
            while (open.Count > 0)
            {
                int at = 0; for (int i = 1; i < open.Count; i++) if (open[i].M < open[at].M) at = i;
                Leg leg = open[at]; open.RemoveAt(at);
                if (done.ContainsKey(leg.Road)) continue;
                done[leg.Road] = leg;
                List<KeyValuePair<Junction, Move>> on; if (!moves.TryGetValue(leg.Road, out on)) continue;
                double m = leg.M + (leg.Before == null ? roads.Left(from, pos) : roads.Length(leg.Road));
                foreach (var mv in on) if (!done.ContainsKey(mv.Value.To)) open.Add(new Leg { Road = mv.Value.To, Before = leg, Junction = mv.Key, Move = mv.Value, M = m });
            }
            return done;
        }
    }
}
