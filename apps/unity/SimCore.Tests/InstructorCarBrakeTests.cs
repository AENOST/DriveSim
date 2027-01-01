// The instructor's brake for other vehicles (InstructorCarBrake.cs): it saves the car at ordinary speeds, cannot at far too
// high ones, costs points once, and is never noticed by somebody who drives properly.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        /// <summary>Straight at one vehicle in the same lane. Gives the smallest gap between the bumpers in m (below 0: into it), and
        /// the difference in speed at the moment they met.</summary>
        static double AtVehicle(string root, double kmh, double friction, double theirKmh, double secondsAway, bool instructor, VehicleInput pedals, double length, out Simulation sim, out double impactKmh, bool engine = false)
        {
            var t = LoadTrack(root, "track.town.storgatan.001"); t.Npcs.Clear(); t.Pedestrians.Clear(); t.Friction = friction;
            string road = null; double at = 0;
            foreach (var l in t.Lanes) for (double q = 0; q + 210 < l.Value.Length && road == null; q += 10) if (!l.Value.IsRing && l.Value.StraightFor(q, 200)) { road = l.Key; at = q + 5; }
            var lane = t.Lanes[road]; double gap = Math.Max(3, secondsAway * (kmh - theirKmh) / 3.6);
            t.Npcs.Add(new NpcSpec { Id = "other", Lane = road, S0 = at + 4.5 + gap + (length - 4.5), SpeedKmh = theirKmh, LengthM = length });
            var s = sim = new Simulation(t, 1) { StopAtEndZone = false }; if (instructor) s.EnableInstructorBrake(); if (engine) s.EnableEngineBraking();
            Vec2 a = lane.PointAt(at), b = lane.PointAt(at + 2);
            s.Ego = new VehicleState { Pos = a, Heading = Math.Atan2(b.Y - a.Y, b.X - a.X), Speed = kmh / 3.6 };
            double least = 99; impactKmh = 0;
            while (s.Time < (engine ? 15 : 9))   // the engine brings it to rest slowly
            {
                s.Step(pedals);
                double g = s.Npcs[0].S - lane.ProjectS(s.Ego.Pos) - length;
                if (g < 0 && least >= 0) impactKmh = (s.Ego.Speed - s.Npcs[0].Speed) * 3.6;
                least = Math.Min(least, g); if (least < 0) break;
            }
            return least;
        }

        /// <summary>Metres between the learner's body and that of the nearest vehicle; 0 when they overlap.</summary>
        static double BodyGap(Simulation s)
        {
            double least = 99; Vec2 h = new Vec2(Math.Cos(s.Ego.Heading), Math.Sin(s.Ego.Heading)), n = new Vec2(-h.Y, h.X);
            for (int i = 0; i < s.Npcs.Length; i++)
            {
                if (!s.Npcs[i].Active || Vec2.Distance(s.Npcs[i].Pos, s.Ego.Pos) > 16) continue;
                var spec = s.NpcSpecOf(i); var pose = new RollingPose();
                pose.Follow(s.Track.Lanes[spec.Lane], s.Npcs[i].S + 3.6 - spec.LengthM / 2, spec.LengthM > 6 ? spec.LengthM * 0.28 : 1.35, true);
                Vec2 g = new Vec2(Math.Cos(pose.Heading), Math.Sin(pose.Heading)); double wide = spec.LengthM > 6 || spec.Kind == "lorry" ? 1.25 : spec.Kind == "van" ? 1.0 : 0.9;
                for (double u = -0.9; u <= 3.61; u += 0.25)
                    for (double v = -0.9; v <= 0.91; v += 0.225)
                    {
                        Vec2 d = s.Ego.Pos + h * u + n * v - pose.Mid;
                        double x = Math.Max(0, Math.Abs(d.X * g.X + d.Y * g.Y) - spec.LengthM / 2), y = Math.Max(0, Math.Abs(d.X * g.Y - d.Y * g.X) - wide);
                        least = Math.Min(least, Math.Sqrt(x * x + y * y));
                    }
            }
            return least;
        }

        static void InstructorCarBrakeTests(string root, int part = 0)
        {
            const string sg = "track.town.storgatan.001";
            Simulation s; double hit; var foot = new VehicleInput(1, 0, 0); var none = new VehicleInput(0, 0, 0);

            // ---- a standing car, foot down or coasting; dry and slippery; also a bus and a car that is driving slowly
            if (part == 0 || part == 1)
            {
                string bad = "", table = ""; int saved = 0;
                foreach (double mu in new[] { 0.8, 0.4 })
                    foreach (double kmh in new[] { 15.0, 30, 50, 60, 70 })
                    {
                        if (mu < 0.5 && kmh > 40) continue;
                        foreach (var pedals in new[] { foot, none })
                            foreach (double length in new[] { 4.5, 10.0 })
                                foreach (double theirs in new[] { 0.0, 10 })
                                {
                                    if (theirs >= kmh - 5) continue;
                                    double alone = AtVehicle(root, kmh, mu, theirs, 3, false, pedals, length, out s, out hit);
                                    double with = AtVehicle(root, kmh, mu, theirs, 3, true, pedals, length, out s, out hit);
                                    string what = " " + kmh + " km/h grip " + mu + (pedals.Throttle > 0 ? " foot down" : "") + (length > 6 ? " bus" : "") + (theirs > 0 ? " moving" : "");
                                    bool rolls = alone >= 0;   // coasting, it may never get there
                                    if (rolls && pedals.Throttle > 0) bad += what + ": no crash without the instructor";
                                    if (with < 0.2) bad += what + ": " + with.ToString("0.00") + " m"; else saved++;
                                    // As in the game, where the engine brakes too: it may creep close at walking pace, never touch.
                                    Simulation own; double hitOwn;
                                    if (pedals.Throttle <= 0 && AtVehicle(root, kmh, mu, theirs, 3, true, pedals, length, out own, out hitOwn, true) < 0.05) bad += what + ": touched with engine braking";
                                    int cars = s.Interventions.FindAll(x => x.Reason == BrakeReason.Vehicle).Count, faults = s.Faults.FindAll(f => f.RuleId == Simulation.InstructorCarFault).Count;
                                    if (!rolls && cars == 0) bad += what + ": did not brake";
                                    if (faults > 1) bad += what + ": " + faults + " faults";
                                    if (length < 6 && theirs == 0 && pedals.Throttle > 0) table += " " + kmh + "/" + mu + ":" + with.ToString("0.0") + "m";
                                }
                    }
                Ok(bad == "" && saved > 40, "instructor brake, cars: straight at a vehicle, the car stops short every time (" + saved + ")" + table + bad);
            }

            // ---- far too fast: braked, and crashed all the same, more slowly than without. One fault less: the crash is the fault.
            if (part == 0 || part == 1)
            {
                string bad = "", table = "";
                foreach (var c in new[] { new[] { 120, 0.8 }, new[] { 140, 0.8 }, new[] { 80, 0.4 }, new[] { 60, 0.25 } })
                {
                    double alone, with; AtVehicle(root, c[0], c[1], 0, 1.8, false, foot, 4.5, out s, out alone);
                    double gap = AtVehicle(root, c[0], c[1], 0, 1.8, true, foot, 4.5, out s, out with);
                    table += " " + c[0] + "/" + c[1] + ": " + alone.ToString("0") + "->" + with.ToString("0");
                    if (gap >= 0 || with < 5) bad += " " + c[0] + "/" + c[1] + ": no crash";
                    if (with > alone * 0.85) bad += " " + c[0] + "/" + c[1] + ": hardly slower";
                    if (!s.Interventions.Exists(x => x.Reason == BrakeReason.Vehicle && !x.Faulted)) bad += " " + c[0] + "/" + c[1] + ": no brake, or charged for it";
                }
                Ok(bad == "", "instructor brake, cars: far too fast it is not enough, only a softer crash, km/h at the hit:" + table + bad);
            }

            // ---- braking in time, or following at a distance: nothing happens
            if (part == 0 || part == 1)
            {
                string bad = "";
                foreach (double kmh in new[] { 30.0, 50, 70 })
                {
                    AtVehicle(root, kmh, 0.8, 0, 3.2, true, new VehicleInput(0, 0.55, 0), 4.5, out s, out hit); if (s.Interventions.Exists(x => x.Reason == BrakeReason.Vehicle)) bad += " braking at " + kmh;
                    AtVehicle(root, kmh, 0.8, kmh - 1, 60, true, none, 4.5, out s, out hit); if (s.Interventions.Exists(x => x.Reason == BrakeReason.Vehicle)) bad += " following at " + kmh;
                }
                Ok(bad == "", "instructor brake, cars: a learner who brakes in time or follows at a distance is left alone" + bad);
            }

            // ---- careful drives among the other cars, by wheel and by short taps on the keys: left alone
            if (part == 0 || part == 2)
            {
                int brakes = 0, drives = 0, right = 0; string which = ""; var gate = new object(); var jobs = new List<KeyValuePair<string, uint>>();
                foreach (string id in new[] { "track.mini.rondell.001", "track.mini.rondelltre.001", "track.mini.kvarteret.001", sg }) for (uint r = 1; r <= 24; r++) jobs.Add(new KeyValuePair<string, uint>(id, r));
                System.Threading.Tasks.Parallel.ForEach(jobs, job =>
                {
                    var t = LoadTrack(root, job.Key); Lesson plan;
                    try { plan = RoutePlanner.Plan(t, job.Value, new PlanOptions { MinJunctions = 1, Junctions = 4 }); } catch (Exception) { return; }
                    foreach (bool keys in new[] { false, true })
                    {
                        var d = new Simulation(t, job.Value + 40) { StopAtEndZone = false }; d.EnableInstructorBrake(); var run = new LessonRun(plan, d);
                        Bots.Polite(d, Bots.NetworkPath(t, plan), x => run.Observe(), 15000, null, 0, x => run.Done, keys);
                        // Braked: was it right? The same drive without the instructor shows what would have happened.
                        var first = d.Interventions.Find(x => x.Reason == BrakeReason.Vehicle);
                        if (first.Reason == BrakeReason.Vehicle)
                        {
                            var o = new Simulation(t, job.Value + 40) { StopAtEndZone = false }; var alone = new LessonRun(plan, o); double gap = 99;
                            Bots.Polite(o, Bots.NetworkPath(t, plan), x => { alone.Observe(); if (Math.Abs(x.Time - first.T) < 3) gap = Math.Min(gap, BodyGap(x)); }, 15000, null, 0, x => alone.Done || x.Time > first.T + 3, keys);
                            if (gap < 0.1) { lock (gate) { drives++; right++; } continue; }
                        }
                        lock (gate) { drives++; foreach (var iv in d.Interventions) if (iv.Reason == BrakeReason.Vehicle) { brakes++; which += " " + job.Key + "/" + job.Value + (keys ? "k" : "") + " at " + iv.T.ToString("0.0") + " s, " + iv.SpeedKmh.ToString("0") + " km/h"; } }
                    }
                });
                Ok(brakes == 0 && right <= 2 && drives >= 150, "instructor brake, cars: " + drives + " careful drives among the traffic, braked for nothing " + brakes + " times, and " + right + " times where the bot would have scraped somebody" + which);
            }

            // ---- a driver who sees no other car at all, in the traffic of Storgatan: fewer crashes, and it does not get stuck
            if (part == 0 || part == 3)
            {
                int[] crashes = new int[2]; double[] km = new double[2]; var gate = new object();
                System.Threading.Tasks.Parallel.For(1, 25, seed =>
                {
                    var t = LoadTrack(root, sg); t.Pedestrians.Clear();
                    var plan = RoutePlanner.Plan(t, (uint)seed, new PlanOptions { MinJunctions = 3, Junctions = 5 }); var path = Bots.NetworkPath(t, plan);
                    for (int on = 0; on < 2; on++)
                    {
                        var d = new Simulation(t, (uint)seed) { StopAtEndZone = false }; if (on == 1) d.EnableInstructorBrake();
                        var f = new Bots.Follower(path.Points, 6);
                        while (d.Time < 100 && f.Progress < path.Points.Count - 3)
                        {
                            double steer = f.Steer(d), top = Math.Min(path.Kmh[f.Progress], path.Kmh[Math.Min(path.Kmh.Count - 1, f.Progress + 4)]) / 3.6;
                            d.Step(new VehicleInput(d.Ego.Speed < top ? 0.7 : 0, d.Ego.Speed > top + 1 ? 0.4 : 0, steer));
                        }
                        lock (gate) { crashes[on] += d.Faults.FindAll(x => x.RuleId == "collision").Count; km[on] += d.DistanceM / 1000; }
                    }
                });
                Ok(crashes[0] >= 10 && crashes[1] * 3 <= crashes[0] && km[1] > km[0] * 0.5, "instructor brake, cars: 24 drives blind to other cars: " + crashes[0] + " crashes without the instructor, " + crashes[1] + " with (" + km[0].ToString("0.0") + " and " + km[1].ToString("0.0") + " km)");
            }

            // ---- replay, and what is said about it
            if (part == 0 || part == 1)
            {
                AtVehicle(root, 50, 0.8, 0, 3, true, foot, 4.5, out s, out hit);
                var f = s.Faults.Find(x => x.RuleId == Simulation.InstructorCarFault);
                var book = FactBook.Parse(File.ReadAllText(Path.Combine(root, "apps/unity/Assets/StreamingAssets/facts/rule-facts.json")));
                var ex = Feedback.Explain(f, s.Track, book, true); var sum = Summary.Of(s, null, true);
                Ok(f.RuleId != null && f.Severity == Severity.Major && ex.Rule != null && ex.WhatHappened.Contains("läraren bromsade") && sum.Practise.Exists(x => x.StartsWith("Läraren bromsade för ett annat fordon 1 gång")),
                   "instructor brake, cars: one major fault, explained afterwards [" + ex.WhatHappened + "]");
                Simulation again; AtVehicle(root, 50, 0.8, 0, 3, true, foot, 4.5, out again, out hit);
                Ok(again.StateHash == s.StateHash && s.Ego.Speed < 0.1, "instructor brake, cars: the same drive ends the same, and the car is held while the foot stays down");
                foreach (var lang in new[] { "sv", "en" }) Ok(LessonText.Phrases(lang).ContainsKey("fault-instructor_brake_car"), "instructor brake, cars: its line is in the voice set (" + lang + ")");
            }
        }
    }
}
