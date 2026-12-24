// The fog drive (ADR-0016 6a, Sight.cs): 40 m of sight on the 70 road. Someone who slows down for the fog passes and is
// told so; someone who drives by the sign does not. The stopping distances are the catalog's.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void FogDrive(string root)
        {
            // ---- the figures are the published ones, and the two ways of asking agree
            Func<string, double> fact = id =>
            {
                string at = "\"rf.trafiksakerhet.stoppstracka." + id + "\"", all = File.ReadAllText(Path.Combine(root, "packages/rule-catalog/data/facts/trafiksakerhet.json"));
                if (all.IndexOf(at, StringComparison.Ordinal) < 0) return double.NaN;
                return double.Parse(id.Substring(id.IndexOf('-') + 1).TrimEnd('m'), System.Globalization.CultureInfo.InvariantCulture);
            };
            foreach (var x in new[] { new KeyValuePair<double, string>(30, "30kmh-17m"), new KeyValuePair<double, string>(50, "50kmh-35m"), new KeyValuePair<double, string>(70, "70kmh-56m"), new KeyValuePair<double, string>(100, "100kmh-97m") })
                Near(Sight.StoppingM(x.Key), fact(x.Value), 1e-9, "sight: the catalog's stopping distance at " + x.Key + " km/h");
            bool back = true; for (double v = 0; v <= 110; v += 0.5) if (Math.Abs(Sight.SafeKmh(Sight.StoppingM(v)) - v) > 1e-6) back = false;
            Ok(back, "sight: the safe speed is the stopping distance read backwards");

            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets");
            var fog = ScenarioList.Parse(File.ReadAllText(Path.Combine(sa, "scenarios/scenarios.json"))).Find("sc.trafikregler.dimma");
            Ok(fog != null && fog.Ready && fog.Weather == "fog" && !fog.Evening && fog.SightM == 40, "fog: a day drive in fog with 40 m of sight");
            Func<Track> load = () => { var x = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", fog.TrackFile))); fog.Prepare(x); return x; };
            var t = load();
            double k, tol, safe = Sight.SafeKmh(fog.SightM);
            Ok(safe > 50 && safe < 60 && t.SpeedLimitAt(t.EgoPos, out k, out tol) && k == 70, "fog: it starts on the 70 road, where 40 m of sight is enough for " + safe.ToString("0") + " km/h");

            // ---- every route has its stretch of 70, and they differ
            var routes = new HashSet<string>(); double least = double.MaxValue; int most = 0;
            for (uint sd = 1; sd <= 60; sd++)
            {
                var pl = RoutePlanner.Plan(t, sd * 2654435761u, fog.Plan());
                if (pl == null) { least = 0; break; }
                least = Math.Min(least, RoutePlanner.FastMetres(t, pl, 70)); most = Math.Max(most, pl.Steps.Count - 1);
                routes.Add(string.Join(">", pl.Steps.ConvertAll(x => x.TargetZone)));
            }
            Ok(least >= fog.MinFastM && most <= fog.MaxDecisions && routes.Count >= 5, "fog: 60 plans, " + routes.Count + " different, at least " + least.ToString("0") + " m at 70 in each");

            // ---- a driver who slows for the fog, and one who drives by the sign
            string bad = "", log = ""; double longest = 0; int sawStrength = 0, sawPractice = 0; double npcFast = 0;
            for (uint sd = 1; sd <= 4; sd++)
                foreach (bool slows in new[] { true, false })
                {
                    var tr = load(); var plan = RoutePlanner.Plan(tr, sd * 2654435761u, fog.Plan());
                    var sim = new Simulation(tr, sd); sim.EnableInstructorBrake(); var run = new LessonRun(plan, sim); run.Observe();
                    var path = Bots.NetworkPath(tr, plan);
                    if (slows) for (int i = 0; i < path.Kmh.Count; i++) path.Kmh[i] = Math.Min(path.Kmh[i], safe - 4);
                    double doneAt = double.MaxValue;
                    Bots.Polite(sim, path, x =>
                    {
                        if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; }
                        if (x.Tick % 50 == 0) for (int i = 0; i < x.Npcs.Length; i++) if (x.Npcs[i].Active && tr.Npcs[i].FollowLimits) npcFast = Math.Max(npcFast, x.Npcs[i].Speed * 3.6);
                    }, 45000, plan.Steps[plan.Steps.Count - 1].TargetZone, path.LastLeg, x => run.Done && x.Time > doneAt + 1);
                    int sight = sim.Faults.FindAll(f => f.RuleId == Simulation.SightFault).Count;
                    longest = Math.Max(longest, sim.Time);
                    var sum = Summary.Of(sim, run, true);
                    string who = " [seed " + sd + (slows ? " slows" : " by the sign") + ": " + sight + " sight faults, " + run.Score + " points, passed " + run.Passed + ", " + sim.Time.ToString("0") + " s";
                    foreach (var f in sim.Faults) if (f.RuleId != Simulation.SightFault) who += ", " + f.RuleId;
                    log += who + "]\n";
                    if (slows ? sight != 0 || !run.Passed : sight < 3 || run.Passed) bad += who + "]";
                    if (slows && sum.Strengths.Exists(x => x.StartsWith("Sikt"))) sawStrength++;
                    if (!slows && sum.Practise.Exists(x => x.StartsWith("Sikt"))) sawPractice++;
                    if (!slows && sd == 1)
                    {
                        var f = sim.Faults.Find(x => x.RuleId == Simulation.SightFault);
                        var ex = Feedback.Explain(f, tr, FactBook.Parse(File.ReadAllText(Path.Combine(sa, "facts/rule-facts.json"))), true);
                        Ok(ex.Rule != null && ex.WhatHappened != null && ex.WhatHappened.Contains("meter för att stanna") && ex.Headline.StartsWith("Sänk farten"), "fog: the instructor explains it with the rule - " + ex.WhatHappened);
                    }
                }
            if (Environment.GetEnvironmentVariable("DRIVES_LOG") != null) Console.WriteLine(log);
            Ok(bad == "", "fog: slowing down passes, driving by the sign does not" + bad);
            Ok(sawStrength == 4 && sawPractice == 4, "fog: the summary says which it was (" + sawStrength + ", " + sawPractice + ")");
            Ok(npcFast > 40 && npcFast <= safe, "fog: the others keep to what they can see too, " + npcFast.ToString("0") + " km/h at most");
            Ok(longest < 420, "fog: a drive takes minutes, not a quarter of an hour (" + longest.ToString("0") + " s)");

            // ---- the same road without fog judges nothing about sight
            var clear = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", fog.TrackFile))); clear.StartOn(fog.StartRoad, fog.StartAtM);
            var cs = new Simulation(clear, 1); while (cs.Time < 25) cs.Step(new VehicleInput(cs.Ego.Speed < 66 / 3.6 ? 1 : 0, 0, 0));
            Ok(cs.Ego.Speed > 55 / 3.6 && !cs.Faults.Exists(f => f.RuleId == Simulation.SightFault), "fog: 66 km/h on a clear day is no fault");
        }
    }
}
