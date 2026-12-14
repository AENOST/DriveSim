// The lesson summary (Summary.Of): strengths only with evidence from the drive, things to practise only for
// recorded mistakes, counts as recorded, worst first.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void SummaryTests(string root)
        {
            // Every rule type any track uses has a topic; no topic calls anything a strength without evidence.
            string noTopic = "", freeStrength = "";
            foreach (var file in Directory.GetFiles(Path.Combine(root, "packages/sim-contracts/tracks"), "*.json"))
                foreach (var r in TrackLoader.Parse(File.ReadAllText(file)).Rules)
                    if (!Summary.Topics.Exists(t => t.RuleType == r.Type) && !noTopic.Contains(" " + r.Type)) noTopic += " " + r.Type;
            foreach (var t in Summary.Topics)
                foreach (var rule in new RuleSpec[] { null, new RuleSpec { Type = t.RuleType, MinS = 2 } })
                    if (t.Strength(new Summary.Evidence { Rule = rule }, true) != null) freeStrength += " " + t.RuleType;
            Ok(noTopic == "", "summary: every rule type the tracks use has a topic" + noTopic);
            Ok(freeStrength == "", "summary: no topic calls something a strength when the drive never tested it" + freeStrength);

            var sg = TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.storgatan.001.json")));

            // A drive that has not started: nothing to praise, nothing to practise.
            var idle = Summary.Of(new Simulation(sg, 1), null, true);
            Ok(idle.Strengths.Count == 0 && idle.Practise.Count == 0 && idle.Title == "Körningen klar" && idle.Stats.StartsWith("0,0 km"),
               "summary: a drive that never moved says nothing about strengths or mistakes (" + idle.Stats + ")");

            // Recorded mistakes, counted as recorded and worst first; a rule with a mistake is never also a strength.
            var mixed = new Simulation(sg, 1);
            var speed = sg.Rules.Find(r => r.Type == "max_speed");
            for (int i = 0; i < 3; i++) mixed.Faults.Add(new Fault { RuleId = speed.Id, FactId = speed.FactId, SpeedKmh = 50 });
            mixed.Faults.Add(new Fault { RuleId = "collision", SpeedKmh = 20 });
            mixed.Tested["max_speed"] = new Simulation.Exposure { Seconds = 600 };
            var ms = Summary.Of(mixed, null, true);
            Ok(ms.Practise.Count == 2 && ms.Practise[0].StartsWith("Krockar: 1 gång.") && ms.Practise[1].StartsWith("Hastighet: för fort 3 gånger.")
               && !ms.Strengths.Exists(x => x.StartsWith("Hastighet")),
               "summary: mistakes are counted as recorded, the crash first, and speeding is not a strength after speeding [" + string.Join(" | ", ms.Practise) + "]");

            // A real lesson in Hela stan, driven politely: it passes, there is nothing to practise, and each strength
            // states exactly what the drive counted.
            var hs = TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.helastan.001.json")));
            var opts = new PlanOptions { MinJunctions = 5, Junctions = 9, AvoidEarlyDeadEnds = true };
            var plan = RoutePlanner.Plan(hs, 3, opts);
            var sim = new Simulation(hs, 1); var run = new LessonRun(plan, sim); run.Observe();
            double doneAt = double.MaxValue;
            var np = Bots.NetworkPath(hs, plan);
            Bots.Polite(sim, np, x => { if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; } },
                        60000, plan.Steps[plan.Steps.Count - 1].TargetZone, np.LastLeg, x => x.Time > doneAt + 2);
            var sum = Summary.Of(sim, run, true);
            string mismatch = "";
            foreach (var line in sum.Strengths)
            {
                Simulation.Exposure e;
                if (line.StartsWith("Trafikljus") && !(sim.Tested.TryGetValue("must_stop_at_signal", out e) && e.Tested >= 2 && line.Contains(e.Tested + " korsningar"))) mismatch += " lights";
                if (line.StartsWith("Väjningsplikt") && !(sim.Tested.TryGetValue("must_yield", out e) && e.Tested >= 2 && line.Contains(e.Tested + " situationer"))) mismatch += " yield";
                if (line.StartsWith("Övergångsställen") && !(sim.Tested.TryGetValue("must_yield_pedestrian", out e) && e.Tested >= 1)) mismatch += " zebra";
                if (line.StartsWith("Hastighet") && !(sim.Tested.TryGetValue("max_speed", out e) && e.Seconds >= 60)) mismatch += " speed";
                if (line.StartsWith("Vägvisning") && !line.Contains(plan.Steps.Count + " anvisningar")) mismatch += " directions";
            }
            // The test bot keeps every rule but brakes late and hard; the summary may say so - that was measured.
            bool onlyBraking = sum.Practise.TrueForAll(x => x.StartsWith("Inbromsningar: " + sim.HarshBrakes + " "));
            Ok(run.Passed && sum.Passed == true && sum.Title == "Lektionen klar – godkänd" && onlyBraking && sum.Strengths.Count >= 2 && mismatch == "",
               "summary: a polite lesson passes with no rule to practise (at most its " + sim.HarshBrakes + " measured hard brakes), and each strength is what the drive counted" + mismatch + " [" + string.Join(" | ", sum.Strengths) + "] " + sum.Stats
               + (sum.Practise.Count > 0 ? " - practise: " + string.Join(" | ", sum.Practise) : "") + (run.Passed ? "" : " - not passed, score " + run.Score));
            Ok(sim.DistanceM > 300 && sum.Stats.Contains(" km · ") && sum.Stats.EndsWith(run.Score + " poäng"), "summary: distance, time and score are the drive's own (" + sum.Stats + ")");
        }
    }
}
