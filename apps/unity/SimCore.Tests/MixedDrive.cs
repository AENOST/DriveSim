// The danger drive that mixes vans, children and buses, and does not say which (DangerPlaces.cs).
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        /// <summary>A careful driver in any of the danger drives: slow past every place, and braking one second after somebody comes into view.</summary>
        static Action<Simulation> MindsDangers(Track t, Bots.RoutePath path)
        {
            if (t.ParkedVans != null) EasesPastVans(t, path);
            // These set the speeds first and keep them, so only the last one's own braking would know them all: brake here instead.
            if (t.Children != null) MindsChildren(t, path); if (t.Buses != null) MindsBuses(t, path);
            var usual = path.Kmh.ToArray(); double since = double.NaN;
            return sim =>
            {
                bool seen = (t.Children != null && t.Children.Exists(c => c.Runner >= 0 && sim.Pedestrians[c.Runner].Active))
                         || (t.Buses != null && t.Buses.Exists(b => b.Runner >= 0 && sim.Pedestrians[b.Runner].Active && Vec2.Distance(sim.Pedestrians[b.Runner].Pos, t.Pedestrians[b.Runner].A) > 2.7));
                if (!seen) { if (!double.IsNaN(since)) for (int i = 0; i < usual.Length; i++) path.Kmh[i] = usual[i]; since = double.NaN; return; }
                if (double.IsNaN(since)) since = sim.Time;
                if (sim.Time - since >= 1.0) for (int i = 0; i < usual.Length; i++) path.Kmh[i] = 0;
            };
        }

        static void MixedDrive(string root)
        {
            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets"); var st = CourseOf(root).Find("t10.blandat");
            var shared = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", st.TrackFile)));
            string near = "", few = ""; int all3 = 0, least = 99, most = 0; var firsts = new Dictionary<string, int>(); double slowest = 0; var clock = new System.Diagnostics.Stopwatch();
            for (uint sd = 1; sd <= 40; sd++)
            {
                var t = st.Drive.On(shared); DangerPlaces.Place(t, sd);
                var spots = new List<KeyValuePair<string, Vec2>>();
                foreach (var b in t.Buses) spots.Add(new KeyValuePair<string, Vec2>("bus", b.InLane)); foreach (var v in t.ParkedVans) spots.Add(new KeyValuePair<string, Vec2>("van", v.InLane)); foreach (var c in t.Children) spots.Add(new KeyValuePair<string, Vec2>("children", c.InLane));
                foreach (var a in spots) foreach (var b in spots) if (a.Key != b.Key && Vec2.Distance(a.Value, b.Value) < DangerPlaces.ApartM - 1e-9) near += " " + sd + ":" + a.Key + "/" + b.Key;
                clock.Restart(); var plan = RoutePlanner.PlanWithMost(t, sd * 2654435761u, st.Drive.Plan()); slowest = Math.Max(slowest, clock.Elapsed.TotalSeconds);
                int kinds = 0, n = plan == null ? 0 : RoutePlanner.ChildrenOnWay(t, plan, out kinds); least = Math.Min(least, n); most = Math.Max(most, n); if (kinds == 3) all3++; if (kinds < 2) few += " " + sd;
                // What the learner meets first must not be the same every time.
                string first = "none"; if (plan != null) foreach (var p in RouteOutline.Of(t, plan, 2)) { var hit = spots.Find(x => Vec2.Distance(x.Value, p) < 3); if (hit.Key != null) { first = hit.Key; break; } }
                int was; firsts.TryGetValue(first, out was); firsts[first] = was + 1;
            }
            string order = ""; foreach (var kv in firsts) order += (order == "" ? "" : ", ") + kv.Key + " " + kv.Value;
            Console.WriteLine("  mixed: " + least + " to " + most + " places on the way, all three kinds in " + all3 + " of 40, met first: " + order + "; slowest plan " + slowest.ToString("0.00") + " s");
            Ok(near == "", "mixed: places of different kinds are at least " + DangerPlaces.ApartM + " m apart" + near);
            Ok(few == "" && least >= 3 && all3 >= 30, "mixed: every route has at least two kinds and " + least + " places, all three kinds in " + all3 + " of 40" + few);
            bool even = firsts.Count == 3 && !firsts.ContainsKey("none"); foreach (var kv in firsts) if (kv.Value < 8 || kv.Value > 20) even = false;
            Ok(even, "mixed: no kind comes first most of the time (" + order + ")");

            string bad = "", log = "", hitWho = ""; int caught = 0, kindsCaught = 0; var kindsFast = new HashSet<DangerKind>();
            // Not seed 2: its test driver turns left in front of a car that is just setting off, far from any of the dangers. The instructor
            // brakes for a car in about one ordinary drive in twelve with this driver.
            foreach (uint sd in new uint[] { 3, 4, 5, 6, 7 })
                foreach (bool eases in new[] { true, false })
                {
                    var t = st.Drive.On(shared); var solids = DangerPlaces.Place(t, sd); var plan = RoutePlanner.PlanWithMost(t, sd * 2654435761u, st.Drive.Plan());
                    var sim = new Simulation(t, sd); sim.EnableInstructorBrake(); sim.EnableInstructorSteering(); sim.EnablePracticeArea(); sim.SetObstacles(solids); sim.EnableCrashes();
                    var run = new LessonRun(plan, sim); run.Observe(); var path = Bots.NetworkPath(t, plan);
                    if (!eases) for (int i = 0; i < path.Kmh.Count; i++) if (path.Kmh[i] >= 36) path.Kmh[i] = 40; else if (path.Kmh[i] == 26) path.Kmh[i] = 30;
                    var minds = eases ? MindsDangers(t, path) : x => { }; double doneAt = double.MaxValue;
                    Bots.Polite(sim, path, x => { minds(x); if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; } }, 45000, plan.Steps[plan.Steps.Count - 1].TargetZone, path.LastLeg, x => run.Done && x.Time > doneAt + 1);
                    var fast = sim.Dangers.FindAll(d => d.TooFast); foreach (var d in fast) kindsFast.Add(d.Kind);
                    string who = " [seed " + sd + (eases ? " eases off" : " by the sign") + ": " + fast.Count + " of " + sim.Dangers.Count + " too fast, met " + string.Join(" ", sim.Dangers.ConvertAll(d => d.Kind.ToString())) + ", faults " + string.Join(",", sim.Faults.ConvertAll(f => f.RuleId)) + ", passed " + run.Passed + ", crashes " + sim.Collisions + ", instructor " + sim.Interventions.Count + ", " + sim.Time.ToString("0") + " s]"; log += who + "\n";
                    if (sim.Collisions > 0) hitWho += who;
                    if (eases && (fast.Count > 0 || !run.Passed || sim.Interventions.Count > 0 || sim.Dangers.Count == 0)) bad += who;
                    if (!eases && fast.Count > 0) caught++;
                }
            kindsCaught = kindsFast.Count; if (Environment.GetEnvironmentVariable("DRIVES_LOG") != null) Console.WriteLine(log);
            Ok(hitWho == "", "mixed: nobody is hit and nothing is touched" + hitWho);
            Ok(bad == "", "mixed: a careful driver passes without a fault or the instructor" + bad);
            Ok(caught == 5 && kindsCaught == 3, "mixed: keeping to the sign is caught in " + caught + " of 5 drives, for " + kindsCaught + " kinds");
        }
    }
}
