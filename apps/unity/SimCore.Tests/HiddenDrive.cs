// The danger drive (HiddenPeople.cs): vans hide the zebra crossings. A driver who eases off before each van passes and is told so;
// one who keeps to the sign is told what they could not have stopped for.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        /// <summary>A careful driver: from a little before each van until the crossing, at a speed that stops from where it is seen.</summary>
        static void EasesPastVans(Track t, Bots.RoutePath path)
        {
            for (int i = 0; i < path.Points.Count; i++)
                foreach (var v in t.ParkedVans)
                    if (Vec2.Distance(path.Points[i], (v.At.A + v.At.B) * 0.5) < v.SeenM + v.At.Width / 2 + 8) path.Kmh[i] = Math.Min(path.Kmh[i], Sight.SafeKmh(v.SeenM) - 3);
        }

        static void HiddenDrive(string root)
        {
            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets"); var st = CourseOf(root).Find("t7.skymt");
            var shared = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", st.TrackFile)));
            Func<uint, Track> load = sd => { var x = st.Drive.On(shared); HiddenPeople.Park(x, sd); return x; };

            // ---- the vans
            var places = new HashSet<string>(); int fewest = int.MaxValue, most = 0; string wrong = "";
            for (uint sd = 1; sd <= 40; sd++)
            {
                var x = load(sd); fewest = Math.Min(fewest, x.ParkedVans.Count); most = Math.Max(most, x.ParkedVans.Count);
                foreach (var v in x.ParkedVans) places.Add(v.Id);
            }
            var t = load(1); double seen = t.ParkedVans[0].SeenM, safe = Sight.SafeKmh(seen);
            Ok(shared.ParkedVans == null && fewest >= 6, "hidden: " + fewest + " to " + most + " vans a drive, in " + places.Count + " places, and none left on the shared track");
            Ok(safe > 20 && safe < 35, "hidden: the road's edge is seen from " + seen.ToString("0.0") + " m, enough from " + safe.ToString("0") + " km/h");
            foreach (var v in t.ParkedVans)
            {
                Vec2 along = new Vec2(Math.Cos(v.Heading), Math.Sin(v.Heading)), side = new Vec2(-along.Y, along.X);
                foreach (var l in t.Lanes.Values)
                    for (double s = 0; s < l.Length; s += 1)
                    {
                        // Room for a bus (2.5 m) in every lane beside it.
                        Vec2 d = l.PointAt(s) - v.Mid; if (Math.Abs(d.X * along.X + d.Y * along.Y) < 3 && Math.Abs(d.X * side.X + d.Y * side.Y) < 1 + 1.25) { wrong += " " + v.Id; break; }
                    }
            }
            Ok(wrong == "", "hidden: every van leaves the lanes free" + wrong);
            var tree = new[] { Obstacle.Circle(t.ParkedVans[0].Mid, 0.3) }; var other = st.Drive.On(shared); HiddenPeople.Park(other, 1, tree);
            Ok(other.ParkedVans.Count == t.ParkedVans.Count - 1 && other.ParkedVans[0].Id == t.ParkedVans[1].Id, "hidden: no van where a tree stands, and the others stay put");

            // ---- every route passes some, also where houses and trees left few (in Unity 16 routes of 40 passed none, 2026-12-25)
            var clock = new System.Diagnostics.Stopwatch(); double slowest = 0; string few = "";
            foreach (int leave in new[] { 99, 6, 3 })
            {
                int none = 0, least = 99; double all = 0;
                for (uint sd = 1; sd <= 40; sd++)
                {
                    var x = load(sd); var rng = new Rng(sd); while (x.ParkedVans.Count > leave) x.ParkedVans.RemoveAt((int)(rng.Next() * x.ParkedVans.Count));
                    clock.Restart(); var way = RoutePlanner.PlanWithMost(x, sd * 2654435761u, st.Drive.Plan()); slowest = Math.Max(slowest, clock.Elapsed.TotalSeconds);
                    int n = way == null ? 0 : RoutePlanner.ChildrenOnWay(x, way); all += n; least = Math.Min(least, n); if (n == 0) none++;
                    if (way != null && n < way.Options.MinChildren) few += " seed " + sd + " promises more than it has";
                }
                Console.WriteLine("  hidden: " + (leave == 99 ? "all" : leave.ToString()) + " vans left: " + none + " of 40 routes pass none, least " + least + ", on average " + (all / 40).ToString("0.0"));
                if (none > 0 || (leave == 99 && least < st.Drive.MinChildren)) few += " " + leave + " vans: " + none + " routes with none, least " + least;
            }
            Console.WriteLine("  hidden: slowest plan " + slowest.ToString("0.00") + " s");
            Ok(few == "", "hidden: every route passes at least " + st.Drive.MinChildren + " vans, and at least one where only three stand" + few);

            // ---- driven
            string bad = "", log = ""; int caught = 0, tooFast = 0, met = 0, strengths = 0, practise = 0; bool explained = false; var book = FactBook.Parse(File.ReadAllText(Path.Combine(sa, "facts/rule-facts.json")));
            for (uint sd = 1; sd <= 5; sd++)
                foreach (bool eases in new[] { true, false })
                {
                    var tr = load(sd); var plan = RoutePlanner.Plan(tr, sd * 2654435761u, st.Drive.Plan());
                    var sim = new Simulation(tr, sd); sim.EnableInstructorBrake(); sim.EnableInstructorSteering(); sim.EnablePracticeArea(); sim.SetObstacles(HiddenPeople.Solids(tr, null)); sim.EnableCrashes();
                    var run = new LessonRun(plan, sim); run.Observe(); var path = Bots.NetworkPath(tr, plan); if (eases) EasesPastVans(tr, path);
                    else for (int i = 0; i < path.Kmh.Count; i++) if (path.Kmh[i] >= 36) path.Kmh[i] = 40; else if (path.Kmh[i] == 26) path.Kmh[i] = 30;   // still slows for people it sees; what differs is the empty-looking crossing
                    double doneAt = double.MaxValue;
                    Bots.Polite(sim, path, x => { if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; } }, 45000, plan.Steps[plan.Steps.Count - 1].TargetZone, path.LastLeg, x => run.Done && x.Time > doneAt + 1);
                    var hits = sim.Faults.FindAll(f => f.RuleId == Simulation.HiddenCrossingFault); Simulation.Exposure e; sim.Tested.TryGetValue(Simulation.HiddenCrossingFault, out e); int n = e != null ? e.Tested : 0;
                    string who = " [seed " + sd + (eases ? " eases off" : " by the sign") + ": " + hits.Count + " of " + n + " too fast, " + (sim.Faults.Count - hits.Count) + " other faults, " + run.Score + " points, passed " + run.Passed + ", crashes " + sim.Collisions + ", instructor " + sim.Interventions.Count + ", " + sim.Time.ToString("0") + " s]"; log += who + "\n";
                    if (sim.Collisions > 0 || (eases && (hits.Count > 0 || !run.Passed || sim.Interventions.Count > 0))) bad += who;
                    if (!eases) { met += n; tooFast += hits.Count; if (hits.Count > 0) caught++; }
                    if ((MissedDanger.Worst(sim) != null) != (hits.Count > 0) || sim.Dangers.Count != n) bad += " [the replay does not match the faults, seed " + sd + "]";
                    var sum = Summary.Of(sim, run, true);
                    if (eases && (n < 2 || sum.Strengths.Exists(x => x.StartsWith("Dold fara")))) strengths++;
                    if (!eases && sum.Practise.Exists(x => x.StartsWith("Dold fara"))) practise++;
                    if (hits.Count > 0 && !explained) { explained = true; var ex = Feedback.Explain(hits[0], tr, book, true); Ok(ex.Rule != null && ex.WhatHappened.Contains("skåpbilen"), "hidden: the instructor explains it with the rule - " + ex.WhatHappened); }
                }
            if (Environment.GetEnvironmentVariable("DRIVES_LOG") != null) Console.WriteLine(log);
            Ok(bad == "", "hidden: easing off passes without a fault, and nobody drives into a van" + bad);
            Ok(caught >= 4 && tooFast >= 6, "hidden: keeping to the sign is caught (" + tooFast + " of " + met + " crossings, in " + caught + " of 5 drives)");
            Ok(strengths == 5 && practise == caught && explained, "hidden: the summary says which it was (" + strengths + ", " + practise + ")");
        }
    }
}
