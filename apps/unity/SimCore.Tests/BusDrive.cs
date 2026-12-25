// The danger drive with standing buses (StandingBus.cs). First the other traffic, which has to get round them; then the learner.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static double BodyWidth(NpcSpec n) { return n.Kind == "bus" ? 2.5 : n.Kind == "lorry" ? 2.4 : n.Kind == "van" ? 2.0 : 1.8; }

        /// <summary>The traffic alone for a while: how near anybody comes to a bus, how often two going opposite ways touch beside one, and how far they all get.</summary>
        static void WatchBuses(Track t, uint seed, List<StandingBus> buses, double seconds, ref double nearest, ref int touches, ref int past, ref double driven, ref double slowest)
        {
            var sim = new Simulation(t, seed); var beside = new HashSet<string>(); var since = new Dictionary<string, double>();
            for (int k = 0; k < seconds / Simulation.Dt; k++)
            {
                sim.Step(new VehicleInput(0, 1, 0));
                if (k % 5 != 0) continue;
                foreach (var n in sim.Npcs) if (n.Active) driven += n.Speed * 5 * Simulation.Dt;
                foreach (var b in buses)
                {
                    Vec2 along = new Vec2(Math.Cos(b.Heading), Math.Sin(b.Heading)), left = new Vec2(-along.Y, along.X);
                    var here = new List<double[]>();
                    for (int i = 0; i < sim.Npcs.Length; i++)
                    {
                        var n = sim.Npcs[i]; if (!n.Active) continue; Vec2 m = n.Pos - b.Mid; if (m.Length > 33) continue;   // no further: cross traffic in the next junction is not oncoming
                       
                        var sp = t.Npcs[i]; double u = Dot2(m, along), v = Dot2(m, left); var lane = t.Lanes[sp.Lane]; if (sp.Alts.Count > 0 && Vec2.Distance(lane.PointAt(n.S), n.Pos) > 1) foreach (var a in sp.Alts) if (Vec2.Distance(t.Lanes[a.Lane].PointAt(n.S), n.Pos) < 0.5) lane = t.Lanes[a.Lane];
                        Vec2 d = lane.PointAt(n.S + 0.5) - lane.PointAt(n.S - 0.5); double dir = Dot2(d, along) > 0 ? 1 : -1, w = BodyWidth(sp) / 2;
                        double front = u + dir * 3.6, rear = front - dir * sp.LengthM, lo = Math.Min(front, rear), hi = Math.Max(front, rear);
                        here.Add(new[] { lo, hi, v, w, dir, n.Speed });
                        if (hi > -StandingBuses.LengthM / 2 && lo < StandingBuses.LengthM / 2 && Math.Abs(v) < 5)
                        {
                            nearest = Math.Min(nearest, Math.Abs(v) - w - StandingBuses.WidthM / 2);
                            if (dir > 0 && beside.Add(b.Id + "/" + i + "/" + (int)(sim.Time / 60))) past++;
                            string key = b.Id + "/" + i; double from; if (n.Speed < 0.3) { if (!since.TryGetValue(key, out from)) since[key] = sim.Time; else slowest = Math.Max(slowest, sim.Time - from); } else since.Remove(key);
                        }
                    }
                    for (int i = 0; i < here.Count; i++) for (int j = i + 1; j < here.Count; j++)
                    {
                        double[] p = here[i], q = here[j]; if (p[4] == q[4] || Math.Abs(p[2]) > 8 || Math.Abs(q[2]) > 8) continue;
                        if (p[0] < q[1] && q[0] < p[1] && Math.Abs(p[2] - q[2]) < p[3] + q[3]) touches++;
                    }
                }
            }
        }
        static double Dot2(Vec2 a, Vec2 b) { return a.X * b.X + a.Y * b.Y; }

        static void BusTraffic(string root)
        {
            string file = Path.Combine(root, "apps/unity/Assets/StreamingAssets/tracks/track.town.storgatan.001.json");
            double nearest = 99, driven = 0, free = 0, stood = 0, n1 = 99, s1 = 0; int touches = 0, past = 0, t1 = 0, p1 = 0, fewest = 99, most = 0; string far = "";
            for (uint sd = 1; sd <= 3; sd++)
            {
                var plain = TrackLoader.Parse(File.ReadAllText(file)); var t = TrackLoader.Parse(File.ReadAllText(file)).ForDrive(); var before = t.Lanes; StandingBuses.Place(t, sd);
                fewest = Math.Min(fewest, t.Buses.Count); most = Math.Max(most, t.Buses.Count);
                foreach (var kv in before) { double grew = t.Lanes[kv.Key].Length - kv.Value.Length; if (grew < -1e-6 || grew > 0.35 * t.Buses.Count) far += " " + kv.Key + " +" + grew.ToString("0.0") + " m"; }
                WatchBuses(t, sd, t.Buses, 240, ref nearest, ref touches, ref past, ref driven, ref stood);
                WatchBuses(plain, sd, t.Buses, 240, ref n1, ref t1, ref p1, ref free, ref s1);
            }
            Console.WriteLine("  standing buses: " + fewest + " to " + most + " a drive, " + past + " passes, nearest " + nearest.ToString("0.00") + " m (" + n1.ToString("0.00") + " without bending), " + touches + " touches (" + t1 + " without), driven " + (driven / free * 100).ToString("0") + " % of an empty street, longest stop beside one " + stood.ToString("0") + " s");
            Ok(fewest >= 4 && far == "", "bus: " + fewest + " to " + most + " buses a drive, and the lanes are hardly longer" + far);
            Ok(past >= 100 && nearest > 0.2 && touches == 0, "bus: the others get round them - " + past + " passes, never nearer than " + nearest.ToString("0.00") + " m, nobody touches the oncoming traffic (" + touches + ")");
            Ok(driven > 0.85 * free, "bus: the town keeps moving, " + (driven / free * 100).ToString("0") + " % as far as without buses");
        }

        /// <summary>A careful driver: slow past the buses, and braking one second after somebody comes into view.</summary>
        static Action<Simulation> MindsBuses(Track t, Bots.RoutePath path)
        {
            for (int i = 0; i < path.Points.Count; i++)
                foreach (var b in t.Buses)
                {
                    Vec2 m = path.Points[i] - b.InLane, along = new Vec2(Math.Cos(b.Heading), Math.Sin(b.Heading)); double u = Dot2(m, along);
                    if (u > -StandingBuses.SeenM(StandingBuses.LaneM) - 10 && u < 1 && m.Length - Math.Abs(u) < 1 && Math.Abs(m.X * along.Y - m.Y * along.X) < 1.5) path.Kmh[i] = Math.Min(path.Kmh[i], StandingBuses.SafeKmh - 2);
                }
            var usual = path.Kmh.ToArray(); double since = double.NaN;
            return sim =>
            {
                bool seen = t.Buses.Exists(b => b.Runner >= 0 && sim.Pedestrians[b.Runner].Active && Vec2.Distance(sim.Pedestrians[b.Runner].Pos, t.Pedestrians[b.Runner].A) > 2.7);
                if (!seen) { if (!double.IsNaN(since)) for (int i = 0; i < usual.Length; i++) path.Kmh[i] = usual[i]; since = double.NaN; return; }
                if (double.IsNaN(since)) since = sim.Time;
                if (sim.Time - since >= 1.0) for (int i = 0; i < usual.Length; i++) path.Kmh[i] = 0;
            };
        }

        static void BusDrive(string root)
        {
            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets"); var st = CourseOf(root).Find("t9.buss");
            var shared = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", st.TrackFile))); var lanes = shared.Lanes; int before = shared.Pedestrians.Count;
            Func<uint, Track> load = sd => { var x = st.Drive.On(shared); StandingBuses.Place(x, sd); return x; };
            load(1); Ok(shared.Buses == null && shared.Lanes == lanes && shared.Pedestrians.Count == before, "bus: nothing is left on the shared track, its lanes run straight");
            Ok(StandingBuses.SafeKmh > 15 && StandingBuses.SafeKmh < 30, "bus: seen from " + StandingBuses.SeenM(StandingBuses.LaneM).ToString("0.0") + " m, enough at " + StandingBuses.SafeKmh.ToString("0") + " km/h");
            string bad = "", hit = "", log = ""; int leastMet = 99, caught = 0, tooFast = 0, met = 0, ran = 0, ranFast = 0, strengths = 0, practise = 0; bool explained = false;
            var book = FactBook.Parse(File.ReadAllText(Path.Combine(sa, "facts/rule-facts.json")));
            foreach (uint sd in new uint[] { 1, 2, 3, 4, 5, 6, 15 })   // 15: a car passed just as somebody should have set off (2026-12-25)
                foreach (bool eases in new[] { true, false })
                {
                    var tr = load(sd); var plan = RoutePlanner.Plan(tr, sd * 2654435761u, st.Drive.Plan());
                    var sim = new Simulation(tr, sd); sim.EnableInstructorBrake(); sim.EnableInstructorSteering(); sim.EnablePracticeArea(); sim.SetObstacles(StandingBuses.Solids(tr, null)); sim.EnableCrashes();
                    var run = new LessonRun(plan, sim); run.Observe(); var path = Bots.NetworkPath(tr, plan);
                    if (!eases) for (int i = 0; i < path.Kmh.Count; i++) if (path.Kmh[i] >= 36) path.Kmh[i] = 40;
                    var minds = eases ? MindsBuses(tr, path) : x => { };
                    double doneAt = double.MaxValue; var went = new HashSet<int>();
                    Bots.Polite(sim, path, x =>
                    {
                        minds(x); foreach (var b in tr.Buses) if (b.Runner >= 0 && x.Pedestrians[b.Runner].Active) went.Add(b.Runner);
                        if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; }
                    }, 45000, plan.Steps[plan.Steps.Count - 1].TargetZone, path.LastLeg, x => run.Done && x.Time > doneAt + 1);
                    var hits = sim.Faults.FindAll(f => f.RuleId == Simulation.BusFault); Simulation.Exposure e; sim.Tested.TryGetValue(Simulation.BusFault, out e); int n = e != null ? e.Tested : 0;
                    string who = " [seed " + sd + (eases ? " eases off" : " by the sign") + ": " + hits.Count + " of " + n + " too fast, " + went.Count + " stepped out, other faults " + string.Join(",", sim.Faults.FindAll(f => f.RuleId != Simulation.BusFault).ConvertAll(f => f.RuleId + "@" + f.T.ToString("0"))) + ", " + run.Score + " points, passed " + run.Passed + ", crashes " + sim.Collisions + ", instructor " + sim.Interventions.Count + ", " + sim.Time.ToString("0") + " s at " + sim.Ego.Pos.X.ToString("0") + "," + sim.Ego.Pos.Y.ToString("0") + " v " + (sim.Ego.Speed*3.6).ToString("0") + "]"; log += who + "\n";
                    leastMet = Math.Min(leastMet, n); if (sim.Collisions > 0) hit += who;
                    if (eases && (hits.Count > 0 || !run.Passed || sim.Interventions.Count > 0)) bad += who;
                    if (eases) ran += went.Count; else { ranFast += went.Count; met += n; tooFast += hits.Count; if (hits.Count > 0) caught++; }
                    if ((MissedDanger.Worst(sim) != null) != (hits.Count > 0) || sim.Dangers.Count != n) bad += " [the replay does not match the drive, seed " + sd + "]";
                    var sum = Summary.Of(sim, run, true);
                    if (eases && (n < 2 || sum.Strengths.Exists(x => x.StartsWith("Stannad buss")))) strengths++;
                    if (!eases && sum.Practise.Exists(x => x.StartsWith("Stannad buss"))) practise++;
                    if (hits.Count > 0 && !explained) { explained = true; var ex = Feedback.Explain(hits[0], tr, book, true); Ok(ex.Rule != null && ex.WhatHappened.Contains("bussen"), "bus: the instructor explains it with the rule - " + ex.WhatHappened); }
                }
            if (Environment.GetEnvironmentVariable("DRIVES_LOG") != null) Console.WriteLine(log);
            Ok(hit == "" && ran > 0 && ranFast > 0, "bus: nobody is hit and no bus is touched, though " + ran + " and " + ranFast + " stepped out" + hit);
            Ok(leastMet >= 2, "bus: every drive passes at least " + leastMet + " buses");
            Ok(bad == "", "bus: passing slowly, with a second to react, passes without a fault or the instructor's brake" + bad);
            Ok(caught >= 5 && tooFast >= 8, "bus: keeping to the sign is caught (" + tooFast + " of " + met + " times, in " + caught + " of 7 drives)");
            Ok(strengths == 7 && practise == caught && explained, "bus: the summary says which it was (" + strengths + ", " + practise + ")");
        }
    }
}
