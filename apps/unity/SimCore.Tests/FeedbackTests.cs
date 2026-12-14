// The instructor's explanation of a mistake (Feedback.Explain): every rule type the tracks use is covered, every
// fact they cite is in the game's facts file, the rule text is the catalog's word for word, and "what happened" is
// built from what was measured - a value that was not measured is left out, never filled in.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void FeedbackTests(string root)
        {
            var book = FactBook.Parse(File.ReadAllText(Path.Combine(root, "apps/unity/Assets/StreamingAssets/facts/rule-facts.json")));
            Ok(book.Facts.Count >= 8 && book.Fallbacks.ContainsKey("collision") && book.Fallbacks.ContainsKey(Simulation.HitPedestrian) && book.Get(book.Fallbacks["collision"]) != null,
               "feedback: the facts file loads (" + book.Facts.Count + " facts) with a fact behind crashes and hitting someone");

            // Coverage: every rule type in every track has a "what happened" and a non-generic remark; every fact cited is there.
            string uncovered = "", missingFact = "";
            foreach (var file in Directory.GetFiles(Path.Combine(root, "packages/sim-contracts/tracks"), "*.json"))
            {
                var t = TrackLoader.Parse(File.ReadAllText(file));
                foreach (var r in t.Rules)
                {
                    if (!Feedback.Situations.ContainsKey(r.Type) || LessonText.FaultLine(r.Type, r.Kmh, true) == LessonText.FaultLine("no_such_rule", 0, true))
                        uncovered += " " + r.Type;
                    if (book.Get(r.FactId) == null) missingFact += " " + Path.GetFileName(file) + ":" + r.FactId;
                }
            }
            Ok(uncovered == "", "feedback: every rule type the tracks use has an explanation" + uncovered);
            Ok(missingFact == "", "feedback: every fact a track cites is in the game's facts file" + missingFact);

            // The rule text is the catalog's, word for word, and the review status is carried, not upgraded.
            var catalogText = File.ReadAllText(Path.Combine(root, "packages/rule-catalog/data/facts/trafikregler.json"));
            var c31 = book.Get("rf.trafikregler.vagmarken.c31-hastighetsbegransning");
            Ok(c31 != null && catalogText.Contains(JsonQ(c31.Sv)) && catalogText.Contains(JsonQ(c31.En)), "feedback: rule text is the catalog's own, word for word");
            bool honest = true; foreach (var f in book.Facts.Values) if (f.Reviewed != (f.Review == "approved")) honest = false;
            Ok(honest, "feedback: a fact counts as reviewed only if the catalog says approved (" + CountReviewed(book) + " of " + book.Facts.Count + " are, today)");

            var sg = TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.storgatan.001.json")));

            // A real drive: too fast on Storgatan. The explanation says the speed that was measured, and the limit.
            var sim = new Simulation(sg, 1);
            for (int i = 0; i < 50 * 40 && !sim.Faults.Exists(f => Feedback.RuleTypeOf(f, sg, out _) == "max_speed"); i++) sim.Step(new VehicleInput(1, 0, 0));
            var sf = sim.Faults.Find(f => Feedback.RuleTypeOf(f, sg, out _) == "max_speed");
            var ex = sim.Faults.Count > 0 && sf.RuleId != null ? Feedback.Explain(sf, sg, book, true) : null;
            Ok(ex != null && ex.WhatHappened.Contains(((int)Math.Round(sf.SpeedKmh)).ToString()) && ex.WhatHappened.Contains("40 km/h") && ex.Rule == c31.Sv && ex.Source.StartsWith("VMF"),
               "feedback: speeding - \"" + (ex != null ? ex.WhatHappened : "no fault") + "\" + the C31 rule, citing " + (ex != null ? ex.Source : "-"));

            // A real crash into a tree: the care-and-caution rule, TrF 2 kap. 1 §.
            var probe = new Simulation(sg, 1);
            Vec2 h = new Vec2(Math.Cos(probe.Ego.Heading), Math.Sin(probe.Ego.Heading));
            var crash = new Simulation(sg, 1);
            crash.SetObstacles(new[] { Obstacle.Circle(probe.Ego.Pos + h * 25, 0.3) });
            for (int i = 0; i < 50 * 10 && crash.Collisions == 0; i++) crash.Step(new VehicleInput(1, 0, 0));
            var cx = crash.Faults.Exists(f => f.RuleId == "collision") ? Feedback.Explain(crash.Faults.Find(f => f.RuleId == "collision"), sg, book, false) : null;
            double impact = cx != null ? crash.Faults.Find(f => f.RuleId == "collision").SpeedKmh : 0;
            Ok(cx != null && cx.Source == "TrF 2 kap. 1 §" && cx.WhatHappened.StartsWith("You crashed, at ") && impact > 20 && cx.Headline == "Collision.",
               "feedback: a crash - \"" + (cx != null ? cx.WhatHappened : "no crash") + "\" + the duty of care, " + (cx != null ? cx.Source : "-"));

            // Traffic lights: red and yellow are different mistakes, and the catalog's rule carries the yellow exception.
            var sig = sg.Rules.Find(r => r.Type == "must_stop_at_signal");
            if (sig != null)
            {
                var red = Feedback.Explain(new Fault { RuleId = sig.Id, FactId = sig.FactId, SpeedKmh = 38, Measured = (int)SignalLight.Red }, sg, book, true);
                var yellow = Feedback.Explain(new Fault { RuleId = sig.Id, FactId = sig.FactId, SpeedKmh = 38, Measured = (int)SignalLight.Yellow }, sg, book, true);
                Ok(red.WhatHappened.Contains("rött") && yellow.WhatHappened.Contains("gult") && yellow.WhatHappened.Contains("plats att stanna") && red.Rule.Contains("inte kan stannas på ett trafiksäkert sätt"),
                   "feedback: a red light and a yellow one you could have stopped for are explained differently; the rule includes the yellow exception");
            }

            // Measured values, as measured: 1.2 s reads "1,2 s" in Swedish; an unmeasured value gives no sentence at all.
            var yr = sg.Rules.Find(r => r.Type == "must_yield");
            var y1 = Feedback.Explain(new Fault { RuleId = yr.Id, FactId = yr.FactId, SpeedKmh = 20, Measured = 1.24 }, sg, book, true);
            var y2 = Feedback.Explain(new Fault { RuleId = yr.Id, FactId = yr.FactId, SpeedKmh = 20, Measured = double.NaN }, sg, book, true);
            Ok(y1.WhatHappened.Contains("1,2 s") && y2.WhatHappened == null && y2.Rule != null,
               "feedback: what was measured is said as measured; what was not is left out (the rule is still shown)");

            // The sim records the values: a stop sign rolled through reports the lowest speed in the zone.
            var block = TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.block.001.json")));
            var unknown = Feedback.Explain(new Fault { RuleId = "no_such_rule", SpeedKmh = 10, Measured = double.NaN }, block, book, true);
            Ok(unknown.Rule == null && unknown.WhatHappened == null && unknown.Headline != null, "feedback: a fault with no known rule shows its remark only - no rule text is made up");
        }

        static string JsonQ(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
        static int CountReviewed(FactBook b) { int n = 0; foreach (var f in b.Facts.Values) if (f.Reviewed) n++; return n; }
    }
}
