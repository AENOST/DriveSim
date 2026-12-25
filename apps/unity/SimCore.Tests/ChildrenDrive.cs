// The danger drive with children by the road (ChildrenNear.cs). A driver who eases off when they see them passes, also when a
// child runs out; one who keeps to the sign is told, and the instructor's brake keeps the child safe.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        /// <summary>A careful driver: slow past the children, and braking one second after a child sets off.</summary>
        static Action<Simulation> MindsChildren(Track t, Bots.RoutePath path, bool eases = true)
        {
            if (eases)
                for (int i = 0; i < path.Points.Count; i++)
                    foreach (var c in t.Children) if (Vec2.Distance(path.Points[i], c.InLane) < ChildrenNear.JudgedM + 12) path.Kmh[i] = Math.Min(path.Kmh[i], ChildrenNear.SafeKmh - 3);
            var usual = path.Kmh.ToArray(); double since = double.NaN;
            return sim =>
            {
                bool out_ = t.Children.Exists(c => c.Runner >= 0 && sim.Pedestrians[c.Runner].Active);
                if (!out_) { if (!double.IsNaN(since)) for (int i = 0; i < usual.Length; i++) path.Kmh[i] = usual[i]; since = double.NaN; return; }
                if (double.IsNaN(since)) since = sim.Time;
                if (sim.Time - since >= 1.0) for (int i = 0; i < usual.Length; i++) path.Kmh[i] = 0;
            };
        }

        static void ChildrenDrive(string root)
        {
            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets"); var st = CourseOf(root).Find("t8.barn");
            var shared = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", st.TrackFile))); int before = shared.Pedestrians.Count;
            Func<uint, Track> load = sd => { var x = st.Drive.On(shared); ChildrenNear.Place(x, sd); return x; };

            // ---- the places
            var places = new HashSet<string>(); int fewest = int.MaxValue, most = 0, runners = 0, all = 0; string wrong = "";
            for (uint sd = 1; sd <= 20; sd++)
            {
                var x = load(sd); fewest = Math.Min(fewest, x.Children.Count); most = Math.Max(most, x.Children.Count); all += x.Children.Count;
                foreach (var c in x.Children) { places.Add(c.Id); if (c.Runner >= 0) runners++; }
            }
            double share = (double)runners / all;
            Ok(shared.Children == null && shared.Pedestrians.Count == before && fewest >= 6, "children: " + fewest + " to " + most + " places a drive, of " + places.Count + ", and none left on the shared track");
            Ok(share > 0.2 && share < 0.5, "children: somebody runs at " + (share * 100).ToString("0") + " % of them");
            Ok(ChildrenNear.SafeKmh > 20 && ChildrenNear.SafeKmh < 35, "children: enough to come up to them at " + ChildrenNear.SafeKmh.ToString("0") + " km/h");
            var t = load(1);
            foreach (var p in t.Pedestrians)
            {
                if (p.Child == null) continue; double left; Vec2 tan;
                foreach (var c in t.Carriageways) if (c.Offset(p.A, out left, out tan)) wrong += " " + p.Id;
            }
            Ok(wrong == "", "children: they play beside the road, never on it" + wrong);

            // ---- what did you miss: the car on the end screen stops where the verdict says, and the slower one in time
            var m = new DangerMoment { SpeedKmh = 40, ToM = 18, HaveM = 15 }; double last = 0; bool on = true;
            for (double s = 0; s < 8; s += 0.05) { double x = MissedDanger.TravelledM(40, s); on &= x >= last - 1e-9; last = x; }
            Ok(on && Math.Abs(last - Sight.StoppingM(40)) < 1e-6 && Math.Abs(MissedDanger.TravelledM(40, 0.5) - 40 / 3.6 / 2) < 1e-6 && Math.Abs(MissedDanger.TravelledM(40, MissedDanger.StopsAfterS(40)) - last) < 1e-6
               && Sight.StoppingM(m.EnoughKmh) <= m.HaveM && MissedDanger.Say(m, true).Contains("8 meter för sent"), "children: the replay stops where the verdict says - " + MissedDanger.Say(m, true));

            // ---- driven
            string bad = "", hit = "", log = ""; int leastMet = int.MaxValue, caught = 0, tooFast = 0, met = 0, ran = 0, ranFast = 0, saved = 0, strengths = 0, practise = 0; bool explained = false;
            var book = FactBook.Parse(File.ReadAllText(Path.Combine(sa, "facts/rule-facts.json")));
            for (uint sd = 1; sd <= 6; sd++)
                foreach (bool eases in new[] { true, false })
                {
                    var tr = load(sd); var plan = RoutePlanner.Plan(tr, sd * 2654435761u, st.Drive.Plan());
                    var sim = new Simulation(tr, sd); sim.EnableInstructorBrake(); sim.EnableInstructorSteering(); sim.EnablePracticeArea(); sim.EnableCrashes();
                    var run = new LessonRun(plan, sim); run.Observe(); var path = Bots.NetworkPath(tr, plan);
                    if (!eases) for (int i = 0; i < path.Kmh.Count; i++) if (path.Kmh[i] >= 36) path.Kmh[i] = 40;
                    var minds = eases ? MindsChildren(tr, path) : x => { };   // the other one does not even see the child: the instructor has to
                    double doneAt = double.MaxValue; var went = new HashSet<int>();
                    Bots.Polite(sim, path, x =>
                    {
                        minds(x); foreach (var c in tr.Children) if (c.Runner >= 0 && x.Pedestrians[c.Runner].Active) went.Add(c.Runner);
                        if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; }
                    }, 45000, plan.Steps[plan.Steps.Count - 1].TargetZone, path.LastLeg, x => run.Done && x.Time > doneAt + 1);
                    var hits = sim.Faults.FindAll(f => f.RuleId == Simulation.ChildrenFault); Simulation.Exposure e; sim.Tested.TryGetValue(Simulation.ChildrenFault, out e); int n = e != null ? e.Tested : 0;
                    string who = " [seed " + sd + (eases ? " eases off" : " by the sign") + ": " + hits.Count + " of " + n + " too fast, " + went.Count + " ran, " + (sim.Faults.Count - hits.Count) + " other faults, " + run.Score + " points, passed " + run.Passed + ", crashes " + sim.Collisions + ", instructor " + sim.Interventions.Count + ", " + sim.Time.ToString("0") + " s]"; log += who + "\n";
                    leastMet = Math.Min(leastMet, n);
                    if (sim.Collisions > 0) hit += who;
                    if (eases && (hits.Count > 0 || !run.Passed || sim.Interventions.Count > 0)) bad += who;
                    if (eases) ran += went.Count; else { ranFast += went.Count; if (went.Count > 0 && sim.Interventions.Count > 0) saved++; met += n; tooFast += hits.Count; if (hits.Count > 0) caught++; }
                    if ((MissedDanger.Worst(sim) != null) != (hits.Count > 0) || sim.Dangers.Count != n || (eases && sim.Dangers.FindAll(x => x.Ran).Count != went.Count)) bad += " [the replay does not match the drive, seed " + sd + "]";
                    var sum = Summary.Of(sim, run, true);
                    if (eases && (n < 2 || sum.Strengths.Exists(x => x.StartsWith("Barn vid")))) strengths++;
                    if (!eases && sum.Practise.Exists(x => x.StartsWith("Barn vid"))) practise++;
                    if (hits.Count > 0 && !explained) { explained = true; var ex = Feedback.Explain(hits[0], tr, book, true); Ok(ex.Rule != null && ex.WhatHappened.Contains("barnen"), "children: the instructor explains it with the rule - " + ex.WhatHappened); }
                }
            if (Environment.GetEnvironmentVariable("DRIVES_LOG") != null) Console.WriteLine(log);
            Ok(hit == "" && ran > 0 && ranFast > 0, "children: nobody is hit, though " + ran + " and " + ranFast + " ran out (the instructor braked in " + saved + " of the fast drives)" + hit);
            Ok(leastMet >= 2, "children: every drive meets them, at least " + leastMet + " times");
            Ok(bad == "", "children: easing off, with a second to react, passes without a fault or the instructor's brake" + bad);
            Ok(caught >= 5 && tooFast >= 8, "children: keeping to the sign is caught (" + tooFast + " of " + met + " times, in " + caught + " of 6 drives)");
            Ok(strengths == 6 && practise == caught && explained, "children: the summary says which it was (" + strengths + ", " + practise + ")");
        }
    }
}
