// The learner's own indicator (Signalling.cs): whoever signals as the rule says never loses a point, whoever does not is told
// once per turn, and driving into a roundabout is never judged.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        enum Signals { Right, None, WrongSide, Late, LeftOnTheWayIn }

        /// <summary>A careful driver with a real stalk, which cancels itself. Returns the simulation; turns and exits are what the way had.</summary>
        static Simulation SignalDrive(Track t, uint seed, PlanOptions opt, Signals how, bool keys, out LessonRun lesson, out int turns, out int exits, Lesson driven = null, bool judged = true)
        {
            var plan = RoutePlanner.Plan(t, seed * 2654435761u, opt); var way = driven ?? plan;
            var s = new Simulation(t, seed); s.EnableInstructorBrake(); s.EnableInstructorSteering(); if (judged) s.EnableSignalCheck();
            var run = new LessonRun(plan, s); run.Observe(); lesson = run;
            turns = exits = 0; foreach (var st in way.Steps) if (st.Move != null) { if (st.Move.Turn == Turn.Exit) exits++; else if (st.Move.Turn != Turn.Straight) turns++; }
            var stalk = new Blinker(); double straight = 0; int at = 0; bool pressed = false, entered = false; double doneAt = double.MaxValue;
            Func<double, Indicator> signal = steer =>
            {
                stalk.Observe(steer, s.Ego.Heading, Simulation.Dt);
                while (at < way.Steps.Count && way.Steps[at].Move != null && t.Zones[way.Steps[at].Move.Zone].Contains(s.Ego.Pos))
                { at++; pressed = entered = false; if (how != Signals.Right && stalk.State != Indicator.Off) stalk.Press(stalk.State); }
                var m = at < way.Steps.Count ? way.Steps[at].Move : null; if (m == null || m.Turn == Turn.Straight || how == Signals.None) return stalk.State;
                Vec2 mid = t.Zones[way.Steps[at].Junction.AtZone].Mid; double d = Vec2.Distance(mid, s.Ego.Pos);
                Indicator side = m.Turn == Turn.Left ? Indicator.Left : Indicator.Right;
                if (how == Signals.WrongSide) side = side == Indicator.Left ? Indicator.Right : Indicator.Left;
                bool now;
                if (m.Turn == Turn.Exit)
                {
                    if (how == Signals.LeftOnTheWayIn && !entered && d < 30) { entered = true; stalk.Press(Indicator.Left); }
                    // The first exit: already on the way in. The others: once past the exit before.
                    Vec2 o = t.Zones[m.Zone].Mid - mid, c = s.Ego.Pos - mid; double left = Math.Atan2(o.Y, o.X) - Math.Atan2(c.Y, c.X); while (left < 0) left += 2 * Math.PI;
                    now = m.Exit == 1 && how != Signals.LeftOnTheWayIn ? d < 32 : d < 14 && left < 1.3;
                    if (how == Signals.Late) now = d > 16.5 && left < 0.5;
                }
                else { if (d > 20) straight = s.Ego.Heading; now = how == Signals.Late ? d < 20 && Math.Abs(Math.IEEERemainder(s.Ego.Heading - straight, 2 * Math.PI)) > 0.35 : d < 35; }
                if (now && !pressed) { pressed = true; if (stalk.State != side) stalk.Press(side); }
                return stalk.State;
            };
            var path = Bots.NetworkPath(t, way);
            Bots.Polite(s, path, x => { if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; } }, 60000, way.Steps[way.Steps.Count - 1].TargetZone, path.LastLeg, x => x.Time > doneAt + 0.5, keys, signal);
            return s;
        }

        static void SignallingTests(string root, int part = 0)
        {
            Func<int, int, PlanOptions> plan = (a, b) => new PlanOptions { MinJunctions = a, Junctions = b, AvoidEarlyDeadEnds = true };
            var jobs = new List<KeyValuePair<Track, PlanOptions>>
            {
                new KeyValuePair<Track, PlanOptions>(LoadTrack(root, "track.mini.rondell.001"), plan(1, 1)), new KeyValuePair<Track, PlanOptions>(LoadTrack(root, "track.mini.rondelltre.001"), plan(1, 1)),
                new KeyValuePair<Track, PlanOptions>(LoadTrack(root, "track.mini.kvarteret.001"), plan(2, 4)), new KeyValuePair<Track, PlanOptions>(LoadTrack(root, "track.town.storgatan.001"), plan(3, 5)),
                new KeyValuePair<Track, PlanOptions>(LoadTrack(root, "track.town.helastan.001"), plan(5, 9)),
            };
            foreach (Signals how in Enum.GetValues(typeof(Signals)))
            {
                if (part != 0 && part != (int)how + 1) continue;
                string bad = ""; int allTurns = 0, allExits = 0, told = 0; var exitsSeen = new HashSet<int>();
                foreach (var j in jobs)
                    for (uint seed = 1; seed <= (j.Key.Id.Contains("helastan") ? 1u : j.Key.Id.Contains("storgatan") ? 3u : 6u); seed++)
                    {
                        LessonRun run; int turns, exits; bool keys = seed % 2 == 0;
                        var s = SignalDrive(j.Key, seed, j.Value, how, keys, out run, out turns, out exits);
                        var turn = s.Faults.FindAll(f => f.RuleId == Simulation.SignalTurnFault); var exit = s.Faults.FindAll(f => f.RuleId == Simulation.SignalExitFault);
                        Simulation.Exposure et, ee; s.Tested.TryGetValue(Simulation.SignalTurnFault, out et); s.Tested.TryGetValue(Simulation.SignalExitFault, out ee);
                        allTurns += turns; allExits += exits; told += turn.Count + exit.Count;
                        foreach (var st in run.Lesson.Steps) if (st.Move != null && st.Move.Turn == Turn.Exit) exitsSeen.Add(st.Move.Exit);
                        string who = " [" + j.Key.Id + " seed " + seed + (keys ? " keys" : "") + ": " + turns + " turns, " + exits + " exits, judged " + (et == null ? 0 : et.Tested) + " and " + (ee == null ? 0 : ee.Tested) + ", faults";
                        foreach (var f in s.Faults) who += " " + f.RuleId + "=" + f.Measured + "@" + f.T.ToString("0"); who += "]";
                        if (!run.Done || (et == null ? 0 : et.Tested) != turns || (ee == null ? 0 : ee.Tested) != exits) { bad += who; continue; }
                        bool good = how == Signals.Right || how == Signals.LeftOnTheWayIn;
                        if (good ? turn.Count + exit.Count > 0 : turn.Count != turns || exit.Count != exits) { bad += who; continue; }
                        double want = how == Signals.None ? 0 : how == Signals.WrongSide ? 1 : 2;
                        if (!good && s.Faults.Exists(f => (f.RuleId == Simulation.SignalTurnFault || f.RuleId == Simulation.SignalExitFault) && f.Measured != want)) bad += who;
                        // What stands on screen when a turn has just cost points is why, not "Bra." - and a clean turn still gets it.
                        for (int k = 0; k < run.Events.Count; k++)
                        {
                            var e = run.Events[k]; if (e.Kind != LessonEventKind.StepDone) continue;
                            bool after = run.Events.Exists(f => f.Kind == LessonEventKind.RuleFault && f.T <= e.T && f.T >= e.T - 4);
                            if (after != (LessonText.Say(e, "sv") == "")) bad += who + " the wrong remark at " + e.T.ToString("0");
                        }
                        if (!good && !run.Events.Exists(e => e.Kind == LessonEventKind.StepDone && e.Quiet)) bad += who + " \"Bra.\" over the remark";
                        var sum = Summary.Of(s, run, true);
                        if (good && turns >= 2 && !sum.Strengths.Exists(x => x.StartsWith("Blinkers"))) bad += who + " no strength";
                        if (!good && turns > 0 && !sum.Practise.Exists(x => x.StartsWith("Blinkers"))) bad += who + " no advice";
                    }
                Console.WriteLine("  signalling, " + how + ": " + allTurns + " turns, " + allExits + " roundabouts (exits " + string.Join(",", exitsSeen) + "), " + told + " faults");
                Ok(bad == "" && allTurns > 15 && allExits > 10, "signalling, driver " + how + ": each turn and exit judged once and rightly" + bad);
            }
            if (part != 0 && part != 6) return;
            // Another way than the one asked for, signalled for: nothing to say. And watching changes nothing in the drive.
            {
                var t = jobs[3].Key; LessonRun run; int a, b; var p = RoutePlanner.Plan(t, 2654435761u, jobs[3].Value); int at = p.Steps.FindIndex(x => x.Junction != null && x.Junction.Moves.Exists(m => m.From == x.Move.From && m != x.Move && m.Turn != Turn.Straight));
                var way = Take(t, p, at, p.Steps[at].Junction.Moves.Find(m => m.From == p.Steps[at].Move.From && m != p.Steps[at].Move && m.Turn != Turn.Straight));
                way.Steps[at].Junction = p.Steps[at].Junction; way.Steps.Add(new LessonStep { Id = "finish", TargetZone = t.Network.Roads[way.Steps[at].Move.To].FinishZone });
                var s = SignalDrive(t, 1, jobs[3].Value, Signals.Right, false, out run, out a, out b, way);
                Ok(run.WrongTurns >= 1 && a + b > 0 && !s.Faults.Exists(f => f.RuleId.StartsWith("signal_")), "signalling: a wrong way with the right signal is no signalling fault");
                var on = SignalDrive(t, 2, jobs[3].Value, Signals.None, false, out run, out a, out b); int lost = run.RulesLost, sf = on.Faults.FindAll(f => f.RuleId.StartsWith("signal_")).Count;
                Ok(sf > 0 && lost >= sf * 5 && run.Events.Exists(e => (e.RuleType == Simulation.SignalTurnFault || e.RuleType == Simulation.SignalExitFault) && LessonText.Say(e, "sv").EndsWith("−5 poäng.")), "signalling: a forgotten signal costs 5 points, and the instructor says so");
                var off = SignalDrive(t, 2, jobs[3].Value, Signals.None, false, out run, out a, out b, null, false);
                Ok(off.StateHash == on.StateHash && !off.Faults.Exists(f => f.RuleId.StartsWith("signal_")), "signalling: it only watches, and is off unless asked for");
                var book = FactBook.Parse(File.ReadAllText(Path.Combine(root, "apps/unity/Assets/StreamingAssets/facts/rule-facts.json")));
                foreach (var id in new[] { Simulation.SignalTurnFault, Simulation.SignalExitFault }) foreach (bool sv in new[] { true, false }) for (int k = 0; k < 3; k++)
                { var e = Feedback.Explain(new Fault { RuleId = id, Measured = k }, t, book, sv); Ok(e.Rule != null && e.Source != "" && !string.IsNullOrEmpty(e.WhatHappened), "signalling: " + id + " " + k + " is explained with its rule and source"); }
            }
        }
    }
}
