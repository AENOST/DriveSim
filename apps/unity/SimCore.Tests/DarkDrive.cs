// The drive in the dark (ADR-0016 6a, Sight.cs): someone without a reflector is seen from about 20 m, so every zebra is come up to
// at a speed that stops in 20 m. A driver who eases off passes and is told so; one who keeps to the sign is not ready to stop.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void DarkDrive(string root)
        {
            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets");
            var dark = ScenarioList.Parse(File.ReadAllText(Path.Combine(sa, "scenarios/scenarios.json"))).Find("sc.trafiksakerhet.morker");
            Ok(dark != null && dark.Ready && dark.Evening && dark.DarkSeenM == 20, "dark: an evening drive, people seen from 20 m");
            Func<Track> load = () => { var x = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", dark.TrackFile))); dark.Prepare(x); return x; };
            var t = load(); double safe = Sight.SafeKmh(dark.DarkSeenM);
            Ok(safe > 30 && safe < 40, "dark: 20 m is enough from " + safe.ToString("0.0") + " km/h, less than the 40 of the street");

            var routes = new HashSet<string>(); int fewest = int.MaxValue;
            for (uint sd = 1; sd <= 60; sd++)
            {
                var pl = RoutePlanner.Plan(t, sd * 2654435761u, dark.Plan());
                fewest = Math.Min(fewest, RoutePlanner.CrossingsOnWay(t, pl)); routes.Add(string.Join(">", pl.Steps.ConvertAll(x => x.TargetZone)));
            }
            Ok(fewest >= dark.MinCrossings && routes.Count >= 5, "dark: 60 plans, " + routes.Count + " different, at least " + fewest + " crossings in each");

            string bad = "", log = ""; int strengths = 0, practise = 0, tooFast = 0, met2 = 0, seedsCaught = 0; bool explained = false;
            for (uint sd = 1; sd <= 4; sd++)
                foreach (bool eases in new[] { true, false })
                {
                    var tr = load(); var plan = RoutePlanner.Plan(tr, sd * 2654435761u, dark.Plan());
                    var sim = new Simulation(tr, sd); sim.EnableInstructorBrake(); var run = new LessonRun(plan, sim); run.Observe();
                    var path = Bots.NetworkPath(tr, plan);
                    // The scripted driver is polite either way: it slows for people it sees. What differs is the empty-looking crossing.
                    if (!eases) for (int i = 0; i < path.Kmh.Count; i++) if (path.Kmh[i] >= 36) path.Kmh[i] = 40;
                    if (eases)
                        for (int i = 0; i < path.Points.Count; i++)
                            if (tr.Crossings.Exists(c => Vec2.Distance(path.Points[i], (c.A + c.B) * 0.5) < dark.DarkSeenM + 12)) path.Kmh[i] = Math.Min(path.Kmh[i], safe - 3);
                    double doneAt = double.MaxValue;
                    Bots.Polite(sim, path, x => { if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; } }, 45000, plan.Steps[plan.Steps.Count - 1].TargetZone, path.LastLeg, x => run.Done && x.Time > doneAt + 1);
                    var hits = sim.Faults.FindAll(f => f.RuleId == Simulation.DarkCrossingFault); int others = sim.Faults.Count - hits.Count;
                    Simulation.Exposure met; sim.Tested.TryGetValue(Simulation.DarkCrossingFault, out met); int n = met != null ? met.Tested : 0;
                    string who = " [seed " + sd + (eases ? " eases off" : " by the sign") + ": " + hits.Count + " of " + n + " crossings too fast, " + others + " other faults, " + run.Score + " points, passed " + run.Passed + ", " + sim.Time.ToString("0") + " s]";
                    log += who + "\n";
                    if (n < 1 || (eases && (hits.Count != 0 || !run.Passed))) bad += who;
                    if (!eases) { tooFast += hits.Count; met2 += n; if (hits.Count > 0) seedsCaught++; }
                    var sum = Summary.Of(sim, run, true);
                    if (eases && (n < 2 || sum.Strengths.Exists(x => x.StartsWith("Mörker")))) strengths++;
                    if (!eases && sum.Practise.Exists(x => x.StartsWith("Mörker"))) practise++;
                    if (hits.Count > 0 && !explained)
                    {
                        explained = true;
                        var ex = Feedback.Explain(hits[0], tr, FactBook.Parse(File.ReadAllText(Path.Combine(sa, "facts/rule-facts.json"))), true);
                        Ok(ex.Rule != null && ex.WhatHappened.Contains("utan reflex"), "dark: the instructor explains it with the rule - " + ex.WhatHappened);
                    }
                }
            if (Environment.GetEnvironmentVariable("DRIVES_LOG") != null) Console.WriteLine(log);
            Ok(bad == "", "dark: easing off passes without a fault" + bad);
            Ok(seedsCaught >= 3 && tooFast >= 5, "dark: keeping to the sign is caught (" + tooFast + " of " + met2 + " crossings, in " + seedsCaught + " of 4 drives)");
            Ok(strengths == 4 && practise == seedsCaught && explained, "dark: the summary says which it was (" + strengths + ", " + practise + ")");
        }
    }
}
