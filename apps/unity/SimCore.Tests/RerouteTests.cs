// A new route after a missed turn (Reroute.cs): from wherever a wrong turn leads, the new route is legal, starts at the
// car, keeps what the lesson is about and costs nothing; where the track has no way back, the lesson says so.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static Lesson Take(Track t, Lesson plan, int at, Move wrong)
        {
            var l = new Lesson { Id = "wrong", TrackId = t.Id, StartRoad = plan.StartRoad, StartPos = plan.StartPos };
            for (int i = 0; i < at; i++) l.Steps.Add(plan.Steps[i]);
            l.Steps.Add(new LessonStep { Id = "wrong", TargetZone = wrong.Zone, Move = wrong });
            return l;
        }

        static void RerouteTests(string root, int part = 0)
        {
            var town = new PlanOptions { MinJunctions = 3, Junctions = 5, AvoidEarlyDeadEnds = true };
            var whole = new PlanOptions { MinJunctions = 5, Junctions = 9, AvoidEarlyDeadEnds = true };
            var kv = LoadTrack(root, "track.mini.kvarteret.001"); var sg = LoadTrack(root, "track.town.storgatan.001"); var hs = LoadTrack(root, "track.town.helastan.001");

            // ---- on paper: every wrong turn there is, at every junction of many plans
            if (part <= 1) foreach (var c in new[] { new KeyValuePair<Track, PlanOptions>(kv, new PlanOptions { MinJunctions = 2, Junctions = 4, AvoidEarlyDeadEnds = true }), new KeyValuePair<Track, PlanOptions>(sg, town), new KeyValuePair<Track, PlanOptions>(hs, whole),
                                      new KeyValuePair<Track, PlanOptions>(hs, new PlanOptions { MinJunctions = 3, Junctions = 6, AvoidEarlyDeadEnds = true, FastKmh = 70, MinFastM = 800 }), new KeyValuePair<Track, PlanOptions>(sg, new PlanOptions { MinJunctions = 4, Junctions = 7, AvoidEarlyDeadEnds = true, MinCrossings = 4 }) })
            {
                Track t = c.Key; var finder = new RoadFinder(t); string bad = ""; int turns = 0, full = 0, lost = 0, nowhere = 0; double longest = 0, slowest = 0; var clock = new System.Diagnostics.Stopwatch();
                for (uint sd = 1; sd <= 15; sd++)
                {
                    var plan = RoutePlanner.Plan(t, sd, c.Value);
                    for (int i = 0; i < plan.Steps.Count - 1; i++)
                        foreach (var m in plan.Steps[i].Junction.Moves)
                        {
                            var asked = plan.Steps[i].Move;
                            if (m.From != asked.From || m == asked) continue;
                            turns++;
                            Vec2 pos = t.Zones[m.Zone].Mid; var past = Take(t, plan, i, m);
                            var driven = new Rerouter.Driven { Followed = i, FastM = c.Value.MinFastM > 0 ? RoutePlanner.FastMetres(t, past, c.Value.FastKmh) : 0, Crossings = c.Value.MinCrossings > 0 ? RoutePlanner.CrossingsOnWay(t, past) : 0 };
                            clock.Restart(); var next = Rerouter.From(t, finder, plan, i, m.To, pos, driven, 1000); slowest = Math.Max(slowest, clock.Elapsed.TotalMilliseconds);
                            if (next == null) { nowhere++; continue; }
                            string at = m.To; int joints = 0;
                            foreach (var st in next.Steps) if (st.Move != null) { if (st.Move.From != at) bad = " - seed " + sd + " step " + i + ": a move from " + st.Move.From + " while on " + at; at = st.Move.To; joints++; }
                            if (next.Steps[next.Steps.Count - 1].TargetZone != t.Network.Roads[at].FinishZone) bad = " - ends somewhere else than its last road";
                            var line = RouteOutline.Of(t, next); double len = 0; for (int k = 1; k < line.Count; k++) len += Vec2.Distance(line[k - 1], line[k]);
                            if (Vec2.Distance(line[0], pos) > 0.01 || !t.Zones[next.Steps[next.Steps.Count - 1].TargetZone].Contains(line[line.Count - 1])) bad = " - seed " + sd + " step " + i + ": the line on the map does not go from the car to the finish";
                            bool keeps = i + joints >= Math.Min(c.Value.MinJunctions, plan.PlannedJunctions) && RoutePlanner.Fits(t, next, c.Value, driven);
                            if (keeps == next.Short) bad = " - Short is " + next.Short + " with " + (i + joints) + " junctions";
                            if (next.Short) lost++; else { longest = Math.Max(longest, len); if (i + joints >= plan.PlannedJunctions) full++; }
                        }
                }
                Console.WriteLine("  new route, " + t.Id + (c.Value.MinFastM > 0 ? ", fast road" : c.Value.MinCrossings > 0 ? ", crossings" : "") + ": " + turns + " wrong turns, " + full + " keep the whole plan, " + (turns - full - lost - nowhere) + " enough of it, " + lost + " cannot, " + nowhere + " with nowhere to stop; longest " + longest.ToString("0") + " m, slowest to work out " + slowest.ToString("0.0") + " ms");
                Ok(bad == "", "new route: legal, from the car to a finish, and it knows if the lesson still holds (" + t.Id + ")" + bad);
                Ok(t == kv || full > turns * 0.6, "new route: in a town nearly every wrong turn has a way that keeps the lesson (" + full + " of " + turns + ")");
            }

            // ---- on the road: a careful driver takes the wrong way once and then follows the new route
            string wrongs = ""; int drives = 0, nr = 1;
            foreach (var j in new[] { new KeyValuePair<Track, uint>(sg, 1), new KeyValuePair<Track, uint>(sg, 2), new KeyValuePair<Track, uint>(sg, 3), new KeyValuePair<Track, uint>(sg, 4), new KeyValuePair<Track, uint>(hs, 1), new KeyValuePair<Track, uint>(hs, 2) })
            {
                nr++; if (part != 0 && part != nr) continue;
                Track t = j.Key; var plan = RoutePlanner.Plan(t, j.Value, t == sg ? town : whole); int at = (int)(j.Value % 3);
                var asked = plan.Steps[at].Move; Move wrong = null;
                foreach (var m in plan.Steps[at].Junction.Moves) if (m.From == asked.From && m != asked && t.Network.MovesFrom(m.To).Count > 0 && (wrong == null || m.Turn == Turn.Straight)) wrong = m;
                if (wrong == null) continue;
                var s = new Simulation(t, t == hs ? 2u : 1u); s.EnableInstructorBrake(); s.EnableInstructorSteering();
                var run = new LessonRun(plan, s); run.Observe(); double doneAt = double.MaxValue;
                Action<Simulation> tick = x => { if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; } };
                Bots.Polite(s, Bots.NetworkPath(t, Take(t, plan, at, wrong)), tick, 45000, null, 0, x => run.Lesson != plan);
                var now = run.Lesson; if (now == plan) { wrongs += " " + t.Id + "/" + j.Value + ": no new route"; continue; }
                bool starts = Vec2.Distance(RouteOutline.Of(t, now)[0], s.Ego.Pos) < 0.5;
                var np = Bots.NetworkPath(t, now);
                Bots.Polite(s, np, tick, 60000, now.Steps[now.Steps.Count - 1].TargetZone, np.LastLeg, x => x.Time > doneAt + 1);
                drives++; Console.WriteLine("  new route, drive " + (nr - 1) + ": " + t.Id + ", wrong at " + t.Zones[wrong.Zone].Id + ", " + (now.Steps.Count - 1) + " junctions after it, " + s.Time.ToString("0") + " s, passed " + run.Passed);
                if (!run.Passed || run.RouteLost != 0 || run.WrongTurns != 1 || !starts || s.Interventions.Exists(x => x.Reason == BrakeReason.Lane) || s.LaneWarnings.Count > 0 || !run.Events.Exists(e => e.NewRoute))
                    wrongs += " " + t.Id + "/" + j.Value + ": score " + run.Score + " route " + run.RouteLost + " turns " + run.WrongTurns + " starts " + starts + " interventions " + s.Interventions.Count + " warnings " + s.LaneWarnings.Count + " t " + s.Time.ToString("0") + " passed " + run.Passed + " " + string.Join(",", s.Faults.ConvertAll(f => f.RuleId));
                var sum = Summary.Of(s, run, true);
                if (!sum.Practise.Exists(x => x.Contains("annan väg än jag sa 1 gång")) || sum.Strengths.Exists(x => x.StartsWith("Vägvisning"))) wrongs += " summary";
            }
            Ok(wrongs == "" && (part != 0 || drives >= 5), "new route: a careful driver who goes the wrong way once still passes, loses nothing for it, and the instructor never touches the wheel (" + drives + " drives)" + wrongs);

            if (part != 0 && part != 8) return;
            Ok(LessonText.EndsDirection(new LessonEvent { Kind = LessonEventKind.StepMissed, NewRoute = true }) && LessonText.EndsDirection(new LessonEvent { Kind = LessonEventKind.StepMissed, NoWayBack = true }) && !LessonText.EndsDirection(new LessonEvent { Kind = LessonEventKind.StepDone }) && !LessonText.EndsDirection(new LessonEvent { Kind = LessonEventKind.Instruction }), "new route: the direction of the route that was left goes off the screen, and nothing else takes it away");
            // ---- no way back: the small roundabout, the wrong exit
            {
                var t = LoadTrack(root, "track.mini.rondelltre.001"); var plan = RoutePlanner.Plan(t, 1, new PlanOptions { MinJunctions = 1, Junctions = 1, AvoidEarlyDeadEnds = true });
                Move wrong = null; foreach (var m in plan.Steps[0].Junction.Moves) if (m.From == plan.Steps[0].Move.From && m != plan.Steps[0].Move) wrong = m;
                var s = new Simulation(t, 1); var run = new LessonRun(plan, s); run.Observe(); double doneAt = double.MaxValue; var wp = Take(t, plan, 0, wrong); var np = Bots.NetworkPath(t, wp);
                Bots.Polite(s, np, x => { if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; } }, 30000, t.Network.Roads[wrong.To].FinishZone, np.LastLeg, x => x.Time > doneAt + 1);
                Ok(run.Done && !run.Passed && run.RouteLost == 0 && !s.TimedOut && run.Events.Exists(e => e.NoWayBack) && run.Events[run.Events.Count - 2].Kind == LessonEventKind.StepDone, "new route: with no way back the learner is told, stops at the roadside, loses no points, and takes the lesson again");
            }

            // ---- a U-turn, and a turn that goes round the zone that proves it
            {
                var plan = RoutePlanner.Plan(sg, 1, town); var s = new Simulation(sg, 1); var run = new LessonRun(plan, s); run.Observe();
                string here = plan.StartRoad, over = here.Replace("_e", "_w");   // the same street the other way
                Lane other = null; foreach (var r in sg.Network.Roads.Values) if (r.Id.StartsWith(over.Substring(0, over.Length - 1))) other = sg.Lanes[r.Lane];
                double at = other.ProjectS(s.Ego.Pos + new Vec2(60, 0)); Vec2 p = other.PointAt(at), d = other.PointAt(at + 1) - p;
                s.Ego = new VehicleState { Pos = p, Heading = Math.Atan2(d.Y, d.X), Speed = 5 };
                for (int i = 0; i < 150; i++) { s.Step(new VehicleInput(0.2, 0, 0)); run.Observe(); }
                Ok(run.WrongTurns == 1 && run.Lesson != plan && run.Lesson.StartRoad != here, "new route: after a U-turn too (on " + run.Lesson.StartRoad + " instead of " + here + ")");

                // Down a road that ends, past the place to stop: not cut off while driving; a U-turn gives a route; standing still ends it.
                foreach (bool turn in new[] { true, false })
                {
                    s = new Simulation(sg, 1); run = new LessonRun(plan, s); run.Observe();
                    Lane east = sg.Lanes[sg.Network.Roads["storgatan_e5"].Lane], west = sg.Lanes[sg.Network.Roads["storgatan_w0"].Lane];
                    double past = east.ProjectS(sg.Zones[sg.Network.Roads["storgatan_e5"].FinishZone].Mid) - 10; p = east.PointAt(past); d = east.PointAt(past + 1) - p;
                    s.Ego = new VehicleState { Pos = p, Heading = Math.Atan2(d.Y, d.X), Speed = 4 };
                    for (int i = 0; i < 100; i++) { s.Step(new VehicleInput(0.1, 0, 0)); run.Observe(); }
                    bool open = !run.Done && run.Events.Exists(e => e.NoWayBack) && run.Lesson.Steps.Count == 0;
                    if (turn)
                    {
                        at = west.ProjectS(p); Vec2 q = west.PointAt(at), g = west.PointAt(at + 1) - q; s.Ego = new VehicleState { Pos = q, Heading = Math.Atan2(g.Y, g.X), Speed = 5 };
                        for (int i = 0; i < 100; i++) { s.Step(new VehicleInput(0.2, 0, 0)); run.Observe(); }
                        Ok(open && !run.Done && !run.Lesson.Short && run.Lesson.Steps.Count > plan.PlannedJunctions && run.WrongTurns == 1 && run.RouteLost == 0, "new route: past the last place to stop on a dead end, a U-turn gives a route again (" + open + ", " + run.Lesson.Steps.Count + " steps)");
                    }
                    else
                    {
                        for (int i = 0; i < 300 && !run.Done; i++) { s.Step(new VehicleInput(0, 0.5, 0)); run.Observe(); }
                        var end = run.Events[run.Events.Count - 1];
                        Ok(open && run.Done && !run.Passed && run.RouteLost == 0 && !LessonText.Say(end, "sv").Contains("poäng"), "new route: and standing still there ends the lesson, not passed, without a score beside it (" + LessonText.Say(end, "sv") + ")");
                    }
                }

                s = new Simulation(sg, 1); run = new LessonRun(plan, s); run.Observe();
                var to = plan.Steps[0].Move; Lane l = sg.Lanes[sg.Network.Roads[to.To].Lane]; at = l.ProjectS(sg.Zones[to.Zone].Mid) + 25; p = l.PointAt(at); d = l.PointAt(at + 1) - p;
                s.Ego = new VehicleState { Pos = p, Heading = Math.Atan2(d.Y, d.X), Speed = 5 };
                for (int i = 0; i < 100; i++) { s.Step(new VehicleInput(0.2, 0, 0)); run.Observe(); }
                Ok(run.WrongTurns == 0 && run.CurrentStep == 1, "new route: on the right road past its zone, the turn counts as made");
            }
        }
    }
}
