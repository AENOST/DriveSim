// The road network (ADR-0014): lanes joined into roads and junctions, so an instructor can plan a route instead
// of reading a hand-written list. A road is one direction of travel; a junction lists which moves are legal
// from which road, what the instructor calls each one, and the zone that proves the move was made.
//
// Only what the map says is legal is ever offered. A move the network does not list cannot be planned, so the
// instructor cannot send a learner the wrong way down a road that is not there.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public enum Turn { Left, Right, Straight, Exit }

    public sealed class Road
    {
        public string Id, Lane;
        public string FinishZone;        // null = a lesson cannot end on this road
    }

    public sealed class Move
    {
        public string From, To;
        public Turn Turn; public int Exit;
        public string Zone;              // entering it means the move was made
    }

    public sealed class Junction
    {
        public string Id, Kind;          // "junction" or "roundabout"
        public string AtZone;            // covers the junction itself; the instructor's distances are measured to it
        public List<Move> Moves = new List<Move>();
        public string[] FailZones = new string[0];   // wrong whichever move was asked for, e.g. going all the way round
    }

    public sealed class RoadNetwork
    {
        public string StartRoad;
        public Dictionary<string, Road> Roads = new Dictionary<string, Road>();
        public List<Junction> Junctions = new List<Junction>();

        static readonly string[] Turns = { "left", "right", "straight", "exit" };
        static readonly string[] Kinds = { "junction", "roundabout" };

        /// <summary>The moves available from a road, with the junction they belong to.</summary>
        public List<KeyValuePair<Junction, Move>> MovesFrom(string road)
        {
            var list = new List<KeyValuePair<Junction, Move>>();
            foreach (var j in Junctions) foreach (var m in j.Moves) if (m.From == road) list.Add(new KeyValuePair<Junction, Move>(j, m));
            return list;
        }

        internal static RoadNetwork Build(Dictionary<string, object> o, Track t, List<string> problems)
        {
            var n = new RoadNetwork();
            foreach (var ro in Json.Arr(Json.Get(o, "roads", "network"), "roads"))
            {
                var r = Json.Obj(ro, "road");
                var road = new Road { Id = Json.Str(Json.Get(r, "id", "road"), "road.id"), Lane = Json.Str(Json.Get(r, "lane", "road"), "road.lane") };
                if (n.Roads.ContainsKey(road.Id)) { problems.Add("duplicate road " + road.Id); continue; }
                if (!t.Lanes.ContainsKey(road.Lane)) problems.Add("road " + road.Id + ": unknown lane " + road.Lane);
                object fz;
                if (r.TryGetValue("finish_zone", out fz))
                {
                    road.FinishZone = Json.Str(fz, "finish_zone");
                    if (!t.Zones.ContainsKey(road.FinishZone)) problems.Add("road " + road.Id + ": unknown finish zone " + road.FinishZone);
                }
                n.Roads[road.Id] = road;
            }
            n.StartRoad = Json.Str(Json.Get(o, "start_road", "network"), "start_road");
            if (!n.Roads.ContainsKey(n.StartRoad)) problems.Add("start_road " + n.StartRoad + " does not exist");

            var jids = new HashSet<string>();
            foreach (var jo in Json.Arr(Json.Get(o, "junctions", "network"), "junctions"))
            {
                var jd = Json.Obj(jo, "junction");
                var j = new Junction { Id = Json.Str(Json.Get(jd, "id", "junction"), "junction.id"), Kind = Json.Str(Json.Get(jd, "kind", "junction"), "kind") };
                if (!jids.Add(j.Id)) problems.Add("duplicate junction " + j.Id);
                if (Array.IndexOf(Kinds, j.Kind) < 0) problems.Add("junction " + j.Id + ": kind must be junction or roundabout");
                j.AtZone = Json.Str(Json.Get(jd, "at_zone", "junction " + j.Id), "at_zone");
                if (!t.Zones.ContainsKey(j.AtZone)) problems.Add("junction " + j.Id + ": unknown at_zone " + j.AtZone);
                foreach (var mo in Json.Arr(Json.Get(jd, "moves", "junction " + j.Id), "moves"))
                {
                    var md = Json.Obj(mo, "move");
                    var m = new Move { From = Json.Str(Json.Get(md, "from", "move"), "from"), To = Json.Str(Json.Get(md, "to", "move"), "to"), Zone = Json.Str(Json.Get(md, "zone", "move"), "zone") };
                    string what = "junction " + j.Id + " move " + m.From + "->" + m.To;
                    int k = Array.IndexOf(Turns, Json.Str(Json.Get(md, "turn", what), "turn"));
                    if (k < 0) { problems.Add(what + ": turn must be left, right, straight or exit"); continue; }
                    m.Turn = (Turn)k;
                    if (m.Turn == Turn.Exit)
                    {
                        m.Exit = (int)Json.Num(Json.Get(md, "exit", what), "exit");
                        if (m.Exit < 1) problems.Add(what + ": exit must be >= 1");
                        if (j.Kind != "roundabout") problems.Add(what + ": numbered exits belong to roundabouts");
                    }
                    else if (j.Kind == "roundabout") problems.Add(what + ": a roundabout's moves are numbered exits");
                    if (!n.Roads.ContainsKey(m.From)) problems.Add(what + ": unknown road " + m.From);
                    if (!n.Roads.ContainsKey(m.To)) problems.Add(what + ": unknown road " + m.To);
                    if (!t.Zones.ContainsKey(m.Zone)) problems.Add(what + ": unknown zone " + m.Zone);
                    j.Moves.Add(m);
                }
                if (j.Moves.Count == 0) problems.Add("junction " + j.Id + " has no moves");
                object fzs;
                if (jd.TryGetValue("fail_zones", out fzs))
                {
                    var arr = Json.Arr(fzs, "fail_zones");
                    j.FailZones = new string[arr.Count];
                    for (int i = 0; i < arr.Count; i++)
                    {
                        j.FailZones[i] = Json.Str(arr[i], "fail_zones[" + i + "]");
                        if (!t.Zones.ContainsKey(j.FailZones[i])) problems.Add("junction " + j.Id + ": unknown fail zone " + j.FailZones[i]);
                    }
                }
                // Two moves off one road at one junction that look the same to the learner would make an
                // instruction ambiguous - "take the second exit" has to mean one thing.
                var said = new HashSet<string>();
                foreach (var m in j.Moves)
                    if (!said.Add(m.From + "|" + m.Turn + "|" + m.Exit)) problems.Add("junction " + j.Id + ": two moves from " + m.From + " would be announced the same way");
                n.Junctions.Add(j);
            }
            return n;
        }
    }

    /// <summary>Settings a planned lesson is built with. Defaults are the values Kirill approved on 2026-12-09.</summary>
    public sealed class PlanOptions
    {
        public int Junctions = 4;                   // how many decisions, at most
        public int MinJunctions = 1;                // try other walks (same seed, so still deterministic) to get at least this many
        public double AnnounceTurnM = 60, AnnounceRoundaboutM = 45, AnnounceFinishM = 40;
        public int MissedStepPoints = 10, MinorPoints = 5, MajorPoints = 10, CriticalPoints = 25;
        public int PassMinScore = 75; public bool FailOnCritical = true;
        /// <summary>End with "stanna vid vägkanten" (a full stop inside the finish zone) instead of just reaching it.</summary>
        public bool StopAtFinish = true;
        /// <summary>Until MinJunctions decisions are made, only pick moves onto roads that lead on to another junction
        /// (when there are any), so a walk does not end at the edge of the map after one turn. Off by default: older
        /// tracks keep their lessons for a given seed.</summary>
        public bool AvoidEarlyDeadEnds = false;
        /// <summary>At least this many metres of the way where the limit is FastKmh or more (0 = does not matter). For a
        /// drive that is about such a road.</summary>
        public double FastKmh = 0, MinFastM = 0;
        /// <summary>And at least this many where it is lower, for a drive about coming off such a road.</summary>
        public double MinSlowM = 0;
        /// <summary>At least this many zebra crossings on the way (0 = does not matter).</summary>
        public int MinCrossings = 0;
        /// <summary>At least this many places with children by the road (or standing buses, or vans before a crossing), in the learner's own direction.</summary>
        public int MinChildren = 0;
        /// <summary>And of at least this many kinds, on the first plan. A new route after a wrong turn asks only for the number.</summary>
        public int MinKinds = 0;
    }

    public static class RoutePlanner
    {
        /// <summary>A seeded walk through the network: same track and seed, same lesson. Each step's fail zones are
        /// the other moves from the same road at the same junction, plus the junction's own fail zones, so the
        /// instructor judges exactly the choice they just asked for. Returns null if the track has no network or
        /// the walk cannot reach a road that a lesson may end on.</summary>
        public static Lesson Plan(Track t, uint seed, PlanOptions opt = null)
        {
            if (t.Network == null) return null;
            opt = opt ?? new PlanOptions();
            var rng = new Rng(seed);
            Lesson best = null;
            // A dead-end branch early on makes a one-instruction lesson. Walk again with the same RNG stream until a
            // walk is long enough; the result is still a pure function of track and seed.
            // A drive that asks much of its way may need more tries than that before one fits at all.
            for (int attempt = 0; attempt < 64 || (best == null && attempt < 2000); attempt++)
            {
                var l = Walk(t, rng, opt, seed);
                if (l == null || !Fits(t, l, opt)) continue;
                if (opt.MinKinds > 1) { int kinds; ChildrenOnWay(t, l, out kinds); if (kinds < opt.MinKinds) continue; }
                if (best == null || l.Steps.Count > best.Steps.Count) best = l;
                if (l.Steps.Count - 1 >= opt.MinJunctions) return l;
            }
            return best;
        }

        /// <summary>The same, but where trees and houses left too few places for what a danger drive asks (MinChildren), as many as a way can
        /// have. The plan keeps the number it got, so a new route after a wrong turn asks for no more either.</summary>
        public static Lesson PlanWithMost(Track t, uint seed, PlanOptions opt)
        {
            for (; ; )
            {
                var l = Plan(t, seed, opt); if (l != null || opt.MinChildren <= 0) return l;
                if (opt.MinKinds > 1) opt.MinKinds--; else opt.MinChildren--;
            }
        }

        /// <summary>Does the way have what the lesson is about? With what has been driven of it already, on a new route.</summary>
        public static bool Fits(Track t, Lesson l, PlanOptions opt, Rerouter.Driven driven = default(Rerouter.Driven))
        {
            return (opt.MinFastM <= 0 || driven.FastM + FastMetres(t, l, opt.FastKmh) >= opt.MinFastM)
                && (opt.MinSlowM <= 0 || driven.SlowM + SlowMetres(t, l, opt.FastKmh) >= opt.MinSlowM)
                && (opt.MinCrossings <= 0 || driven.Crossings + CrossingsOnWay(t, l) >= opt.MinCrossings)
                && (opt.MinChildren <= 0 || driven.Children + ChildrenOnWay(t, l) >= opt.MinChildren);
        }

        /// <summary>How many metres of the planned way have this limit or a higher one.</summary>
        public static double FastMetres(Track t, Lesson plan, double kmh) { return Metres(t, plan, k => k >= kmh); }
        /// <summary>How many have a lower one.</summary>
        public static double SlowMetres(Track t, Lesson plan, double kmh) { return Metres(t, plan, k => k < kmh); }

        static double Metres(Track t, Lesson plan, Func<double, bool> limit)
        {
            var way = RouteOutline.Of(t, plan); double m = 0, k, tol;
            for (int i = 1; i < way.Count; i++) if (t.SpeedLimitAt(way[i], out k, out tol) && limit(k)) m += Vec2.Distance(way[i - 1], way[i]);
            return m;
        }

        /// <summary>How many zebra crossings the planned way goes over.</summary>
        public static int CrossingsOnWay(Track t, Lesson plan)
        {
            var way = RouteOutline.Of(t, plan, 2); int n = 0;
            foreach (var c in t.Crossings) { Vec2 m = (c.A + c.B) * 0.5; if (way.Exists(p => Vec2.Distance(p, m) < (c.B - c.A).Length / 2)) n++; }
            return n;
        }

        /// <summary>How many places with children, standing buses, or vans before a crossing, the planned way comes up to, on their side of the road.</summary>
        public static int ChildrenOnWay(Track t, Lesson plan) { int kinds; return ChildrenOnWay(t, plan, out kinds); }

        /// <summary>And of how many kinds they are.</summary>
        public static int ChildrenOnWay(Track t, Lesson plan, out int kinds)
        {
            kinds = 0; if (t.Children == null && t.Buses == null && t.ParkedVans == null) return 0;
            var way = RouteOutline.Of(t, plan, 2); int children = 0, buses = 0, vans = 0;
            if (t.Children != null) foreach (var c in t.Children) if (Passes(way, c.InLane, c.Heading)) children++;
            if (t.Buses != null) foreach (var b in t.Buses) if (Passes(way, b.InLane, b.Heading)) buses++;
            if (t.ParkedVans != null) foreach (var v in t.ParkedVans) if (Passes(way, v.InLane, v.Heading)) vans++;
            kinds = Math.Min(1, children) + Math.Min(1, buses) + Math.Min(1, vans);
            return children + buses + vans;
        }

        static bool Passes(List<Vec2> way, Vec2 at, double heading)
        {
            for (int i = 1; i < way.Count; i++)
            {
                Vec2 d = way[i] - way[i - 1];
                if (Vec2.Distance(way[i], at) < 3 && d.X * Math.Cos(heading) + d.Y * Math.Sin(heading) > 0.9 * d.Length) return true;
            }
            return false;
        }

        static Lesson Walk(Track t, Rng rng, PlanOptions opt, uint seed)
        {
            var way = new List<KeyValuePair<Junction, Move>>();
            string road = t.Network.StartRoad;
            for (int i = 0; i < opt.Junctions; i++)
            {
                var moves = t.Network.MovesFrom(road);
                if (moves.Count == 0) break;
                if (opt.AvoidEarlyDeadEnds && i < opt.MinJunctions - 1)
                {
                    var onward = moves.FindAll(mv => t.Network.MovesFrom(mv.Value.To).Count > 0);
                    if (onward.Count > 0) moves = onward;
                }
                var pick = moves[(int)(rng.Next() * moves.Count)];
                way.Add(pick); road = pick.Value.To;
            }
            if (t.Network.Roads[road].FinishZone == null) return null;
            var l = Build(t, null, way, road, opt);
            l.Id = "lesson.planned." + seed; l.StartRoad = t.Network.StartRoad; l.PlannedJunctions = way.Count;
            return l;
        }

        /// <summary>The lesson that drives these moves and ends on road `end`. `old`: the plan it takes over from.</summary>
        internal static Lesson Build(Track t, Lesson old, List<KeyValuePair<Junction, Move>> way, string end, PlanOptions opt)
        {
            var l = new Lesson
            {
                Id = old != null ? old.Id : null, Version = 1, Kind = "general", TrackId = t.Id, Options = opt,
                MissedStepPoints = opt.MissedStepPoints, MinorPoints = opt.MinorPoints, MajorPoints = opt.MajorPoints,
                CriticalPoints = opt.CriticalPoints, PassMinScore = opt.PassMinScore, FailOnCritical = opt.FailOnCritical
            };
            foreach (var pick in way)
            {
                var m = pick.Value; var fail = new List<string>(pick.Key.FailZones);
                foreach (var other in pick.Key.Moves) if (other.From == m.From && other != m) fail.Add(other.Zone);
                l.Steps.Add(new LessonStep
                {
                    Id = "j" + (l.Steps.Count + 1) + "." + pick.Key.Id,
                    Instruction = m.Turn == Turn.Exit ? Instruction.RoundaboutExit : m.Turn == Turn.Left ? Instruction.TurnLeft : m.Turn == Turn.Right ? Instruction.TurnRight : Instruction.Straight,
                    Exit = m.Exit,
                    AnnounceM = pick.Key.Kind == "roundabout" ? opt.AnnounceRoundaboutM : opt.AnnounceTurnM,
                    AnnounceZone = pick.Key.AtZone,
                    TargetZone = m.Zone, FailZones = fail.ToArray(), Junction = pick.Key, Move = m
                });
            }
            l.Steps.Add(new LessonStep { Id = "finish", Instruction = opt.StopAtFinish ? Instruction.StopHere : Instruction.Finish, AnnounceM = opt.AnnounceFinishM, TargetZone = t.Network.Roads[end].FinishZone });
            return l;
        }
    }

    /// <summary>The way a planned lesson goes, as a line to draw on a map (the minimap, 2026-12-14: "se på förhand var
    /// körskoleläraren vill att man kör"). Along each road from where the learner joins it to the junction where the
    /// next move is made, then on, and along the last road to the middle of its finish zone. It follows the roads'
    /// lanes, so it is where the learner will actually drive; through a junction it cuts the corner.</summary>
    public static class RouteOutline
    {
        public static List<Vec2> Of(Track t, Lesson plan, double stepM = 8)
        {
            var pts = new List<Vec2>();
            if (t.Network == null || plan == null) return pts;
            string road = plan.StartRoad ?? t.Network.StartRoad;
            Vec2 at = plan.StartPos ?? t.EgoPos;   // a new route starts where the car was then
            pts.Add(at);
            foreach (var st in plan.Steps)
            {
                Lane lane = t.Lanes[t.Network.Roads[road].Lane];
                if (st.Id == "finish")
                {
                    Zone fz; if (st.TargetZone != null && t.Zones.TryGetValue(st.TargetZone, out fz)) { Along(lane, at, fz.Mid, stepM, pts); pts.Add(fz.Mid); }
                    break;
                }
                KeyValuePair<Junction, Move> hit = default(KeyValuePair<Junction, Move>); bool found = false;
                foreach (var kv in t.Network.MovesFrom(road)) if (kv.Value.Zone == st.TargetZone) { hit = kv; found = true; }
                if (!found) break;   // a plan that does not fit the network: draw what is known, invent nothing
                Vec2 j = t.Zones[hit.Key.AtZone].Mid;
                Along(lane, at, j, stepM, pts);
                pts.Add(j);   // through the middle of the junction
                road = hit.Value.To; at = j;
            }
            return pts;
        }

        static void Along(Lane lane, Vec2 from, Vec2 to, double stepM, List<Vec2> pts)
        {
            double a = lane.ProjectS(from), b = lane.ProjectS(to);
            if (lane.IsRing || b <= a) return;
            for (double s = a + stepM; s < b; s += stepM) pts.Add(lane.PointAt(s));
            pts.Add(lane.PointAt(b));
        }
    }
}
