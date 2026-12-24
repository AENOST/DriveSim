// Nobody leaves the practice area (Simulation.EnablePracticeArea): however they drive, and with the help with the wheel
// switched off, the car is stopped by the roads and the lesson ends. And nobody who drives normally ever meets it.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static readonly string[] CourseTracks = { "track.mini.rondell.001", "track.mini.rondelltre.001", "track.mini.kvarteret.001", "track.town.storgatan.001", "track.town.helastan.001" };

        static Simulation Fenced(Track t, uint seed, bool steering = true)
        {
            var s = Drive(t, seed, steering); s.EnablePracticeArea(); return s;
        }

        static Vec2 MiddleOf(VehicleState c) { return c.Pos + new Vec2(Math.Cos(c.Heading), Math.Sin(c.Heading)) * 1.35; }

        /// <summary>part: one of them only (--only-area 3), 0 for all.</summary>
        static void PracticeAreaTests(string root, int part = 0)
        {
            var gate = new object();

            // ---- off the road at any speed and angle, the wheel and the throttle held: over, and never far out
            if (part == 0 || part == 1)
                foreach (bool help in new[] { false, true })
                {
                    int drives = 0, ended = 0, back = 0; double most = 0, longest = 0; string bad = "";
                    foreach (var id in new[] { "track.mini.kvarteret.001", "track.town.helastan.001" })
                    {
                        var t = LoadTrack(root, id); t.Npcs.Clear(); t.Pedestrians.Clear(); var spots = OpenRoad(t);
                        foreach (double kmh in new[] { 15.0, 30, 50, 70, 100 }) foreach (double steer in new[] { -1, -0.5, -0.2, -0.08, 0.08, 0.2, 0.5, 1 })
                        {
                            var at = spots[drives * 7 % spots.Count]; var s = Fenced(t, 1); s.Ego = Placed(at.Key, at.Value, kmh); drives++; double off = 0, outS = 0; bool had = false;
                            for (int k = 0; k < 50 * 90 && !s.Done && !(had && !s.Steering); k++)
                            {
                                // Turned a while and then straight on, or a small turn would only go round in a ring.
                                double w = s.Time < 1.2 ? steer : 0;
                                s.Step(new VehicleInput(s.Ego.Speed * 3.6 < kmh ? 1 : 0, 0, w) { NoSteeringHelp = !help }); had |= s.Steering;
                                double o = s.OffRoads(MiddleOf(s.Ego)); off = Math.Max(off, o); if (o > 0) outS += Simulation.Dt;
                            }
                            most = Math.Max(most, off); longest = Math.Max(longest, outS);
                            if (s.Done && s.Left != LeftArea.No) { ended++; if (help) bad += " [" + kmh + " km/h, " + steer + ": " + off.ToString("0.0") + " m]"; }
                            else if (had) back++; else bad += " [" + id + " " + kmh + " " + steer + " still going, " + off.ToString("0.0") + " m]";
                        }
                    }
                    Ok(ended + back == drives && most <= Simulation.HardM + 3 && (help || ended == drives), "practice area: " + drives + " drives off the road at 15-100 km/h, help " + (help ? "on" : "off") + ": " + back + " steered back, " + ended + " ended; furthest " + most.ToString("0.0") + " m from the road" + bad);
                }

            // ---- anything at all: pedals, wheel and gear at random, for minutes. Nobody gets away from the roads.
            if (part == 0 || part == 2)
            {
                int drives = 0, ended = 0, running = 0; double most = 0; string bad = "";
                var tracks = new List<Track>(); foreach (var id in CourseTracks) { var t = LoadTrack(root, id); t.Npcs.Clear(); t.Pedestrians.Clear(); tracks.Add(t); }
                Parallel.For(0, 150, d =>
                {
                    var t = tracks[d % tracks.Count]; var rng = new Rng((uint)(d * 131 + 7)); var s = Fenced(t, 1); double off = 0, th = 0, br = 0, st = 0; bool rev = false; int until = 0;
                    if (d % 3 > 0) { var spots = OpenRoad(t); if (spots.Count > 0) { var at = spots[(int)(rng.Next() * spots.Count)]; s.Ego = Placed(at.Key, at.Value, 30); } }
                    for (int k = 0; k < 50 * 90 && !s.Done; k++)
                    {
                        if (k >= until) { until = k + 10 + (int)(rng.Next() * 150); double q = rng.Next(); th = q < 0.7 ? rng.Next() : 0; br = q > 0.9 ? rng.Next() : 0; st = (rng.Next() - 0.5) * (rng.Next() < 0.3 ? 2 : 0.3); if (Math.Abs(s.Ego.Speed) < 0.5) rev = rng.Next() < 0.4; }
                        s.Step(new VehicleInput(th, br, st, rev) { NoSteeringHelp = d % 2 == 0 }); off = Math.Max(off, s.OffRoads(MiddleOf(s.Ego)));
                    }
                    lock (gate) { drives++; most = Math.Max(most, off); if (s.Done && s.Left != LeftArea.No) ended++; else running++; if (off > Simulation.HardM + 3) bad += " [" + d + ": " + off.ToString("0.0") + "]"; }
                });
                Ok(most <= Simulation.HardM + 3 && ended > 20, "practice area: " + drives + " drives with random pedals and wheel: " + ended + " ended, " + running + " still by the roads after 90 s; furthest " + most.ToString("0.0") + " m from a road" + bad);
            }

            // ---- every road that ends at the edge: stopped before it; the finish before it can still be reached; and backing
            // up against it is held, not punished
            if (part == 0 || part == 3)
            {
                int ends = 0, stopped = 0, finishes = 0, fine = 0, backs = 0, held = 0; double nearest = 99; string bad = "";
                foreach (var id in CourseTracks)
                {
                    var t = LoadTrack(root, id); t.Npcs.Clear(); t.Pedestrians.Clear();
                    foreach (var road in t.Network.Roads.Values)
                    {
                        if (t.Network.MovesFrom(road.Id).Count > 0) continue;   // leads on
                        var l = t.Lanes[road.Lane]; double end = l.Length; ends++; Vec2 last = l.PointAt(end);
                        foreach (double kmh in new[] { 20.0, 50, 90 }) foreach (bool help in new[] { true, false })
                        {
                            var s = Fenced(t, 1); s.Ego = Placed(l, end - 100, kmh);
                            while (!s.Done && s.Time < 60) s.Step(new VehicleInput(s.Ego.Speed * 3.6 < kmh ? 1 : 0, 0, Hold(l, s.Ego)) { NoSteeringHelp = !help });
                            double gap = Vec2.Distance(s.Ego.Pos, last) - 3.6; nearest = Math.Min(nearest, gap);
                            if (s.Left != LeftArea.RoadEnd || gap < 0.5 || gap > 12 || Math.Abs(s.Ego.Speed) > 0.1) bad += " [" + id + " " + road.Id + " " + kmh + ": " + s.Left + " " + gap.ToString("0.0") + " m]"; else if (kmh == 50 && help) stopped++;
                        }
                        if (road.FinishZone != null)
                        {
                            // Firmly but not hard, from the road's own limit, to a stop well inside the finish zone.
                            var z = t.Zones[road.FinishZone]; finishes++; double from = l.ProjectS(z.Mid) - 90, limit, tol; if (from < 0) from = 0; t.SpeedLimitAt(l.PointAt(from + 60), out limit, out tol); if (limit < 1) limit = 50;
                            var s = Fenced(t, 1); s.Ego = Placed(l, from, limit); double stopAt = l.ProjectS(z.Mid) + 8; bool braking = false;
                            for (int k = 0; k < 50 * 40 && !s.Done && !(k > 50 && s.Ego.Speed < 0.05); k++) { double left = stopAt - l.ProjectS(s.Ego.Pos), need = s.Ego.Speed * s.Ego.Speed / (2 * Math.Max(0.5, left)); braking |= need >= 3; s.Step(new VehicleInput(!braking && s.Ego.Speed * 3.6 < limit ? 0.3 : 0, braking ? Math.Max(0.2, need / 7.85) : 0, Hold(l, s.Ego))); }
                            if (s.Left == LeftArea.No && z.Contains(s.Ego.Pos)) fine++; else bad += " [finish " + id + " " + road.Id + " " + s.Left + "]";
                        }
                    }
                    // Backwards from where the lesson starts.
                    var b = Fenced(t, 1); backs++; for (int k = 0; k < 50 * 10; k++) b.Step(new VehicleInput(1, 0, 0, true));
                    bool stands = b.Left == LeftArea.No && Math.Abs(b.Ego.Speed) < 0.1 && b.OffRoads(b.Ego.Pos - new Vec2(Math.Cos(b.Ego.Heading), Math.Sin(b.Ego.Heading)) * 0.9) <= 0; double was = b.DistanceM;
                    for (int k = 0; k < 50 * 4; k++) b.Step(new VehicleInput(0.5, 0, 0)); if (stands && b.Left == LeftArea.No && b.DistanceM > was + 5) held++; else bad += " [backing " + id + " " + b.Left + " " + b.Ego.Speed + "]";
                }
                Ok(stopped == ends && fine == finishes && held == backs && bad == "", "practice area: " + ends + " roads end at the edge: stopped before the end of " + stopped + " (nearest " + nearest.ToString("0.0") + " m), " + fine + " of " + finishes + " finishes there still reached, backing up held in " + held + " of " + backs + bad);
            }

            // ---- lessons driven as they should be, through every kind of junction: never noticed, and exactly the same drive
            if (part == 0 || part == 4)
            {
                int drives = 0, left = 0, differs = 0; string where = ""; var jobs = new List<KeyValuePair<string, uint>>();
                foreach (var id in CourseTracks) for (uint q = 1; q <= (id.Contains("helastan") ? 8u : 14u); q++) jobs.Add(new KeyValuePair<string, uint>(id, q));
                Parallel.ForEach(jobs, j =>
                {
                    var t = LoadTrack(root, j.Key); t.Npcs.Clear(); t.Pedestrians.Clear();
                    var plan = RoutePlanner.Plan(t, j.Value, new PlanOptions { MinJunctions = 3, Junctions = 5, AvoidEarlyDeadEnds = true }); var s = new Simulation[2];
                    for (int on = 0; on < 2; on++)
                    {
                        s[on] = on == 1 ? Fenced(t, j.Value) : Drive(t, j.Value, true); var np = Bots.NetworkPath(t, plan);
                        Bots.Polite(s[on], np, null, 15000, plan.Steps[plan.Steps.Count - 1].TargetZone, np.LastLeg);
                    }
                    lock (gate) { drives++; if (s[1].Left != LeftArea.No) { left++; where += " [" + j.Key + " " + j.Value + " " + s[1].Left + " at " + s[1].Ego.Pos.X.ToString("0") + "," + s[1].Ego.Pos.Y.ToString("0") + "]"; } if (s[0].Ego.Pos.X != s[1].Ego.Pos.X || s[0].Ego.Pos.Y != s[1].Ego.Pos.Y) differs++; }
                });
                Ok(left == 0 && differs == 0, "practice area: " + drives + " ordinary lessons on all five tracks: " + left + " ended by it, " + differs + " different" + where);
            }

            // ---- a slip onto the pavement and back is no reason to end anything; driving along on it is
            if (part == 0 || part == 5)
            {
                var t = LoadTrack(root, "track.mini.kvarteret.001"); t.Npcs.Clear(); t.Pedestrians.Clear(); var spots = OpenRoad(t); int slips = 0, kept = 0, along = 0, told = 0; double far = 0;
                for (int d = 0; d < 20; d++)
                {
                    var at = spots[d * 5 % spots.Count];
                    for (int kind = 0; kind < 2; kind++)
                    {
                        // 3.6 m to the right of the lane: the middle of the car about a metre and a half outside the road
                        var s = Fenced(t, 1); s.Ego = Placed(at.Key, at.Value, 30); double beside = 0, was = 0;
                        for (int k = 0; k < 50 * 12 && !s.Done; k++)
                        {
                            double go = at.Key.ProjectS(s.Ego.Pos) - at.Value; if (go > 105) break;
                            s.Step(new VehicleInput(s.Ego.Speed < 8.3 ? 0.3 : 0, 0, Hold(at.Key, s.Ego, go > 15 && (kind == 1 || go < 32) ? -3.6 : 0)) { NoSteeringHelp = true });
                            if (s.OffRoads(MiddleOf(s.Ego)) > 0) beside += s.DistanceM - was; was = s.DistanceM;
                        }
                        if (kind == 0) { if (beside > 0) slips++; if (s.Left == LeftArea.No) kept++; } else { if (s.Left == LeftArea.OffRoad && s.Done) along++; if (s.LaneWarnings.Count > 0) told++; far = Math.Max(far, beside); }
                    }
                }
                Ok(slips >= 15 && kept == 20 && along == 20 && told == 20, "practice area: 20 slips over the kerb, " + slips + " with the middle of the car off the road: " + kept + " drove on; of 20 driving along it " + told + " were told and " + along + " ended, after at most " + far.ToString("0") + " m");
            }

            // ---- the lesson: ended, not passed, no points of its own, said and summed up, and it replays
            if (part == 0 || part == 6)
            {
                var t = LoadTrack(root, "track.mini.kvarteret.001"); t.Npcs.Clear(); t.Pedestrians.Clear(); var plan = RoutePlanner.Plan(t, 1, new PlanOptions { MinJunctions = 3, Junctions = 5 });
                var start = t.EgoPos;
                foreach (var why in new[] { LeftArea.OffRoad, LeftArea.RoadEnd })
                {
                    var l = t.Lanes[t.Network.Roads["storgatan_e2"].Lane]; var p = Placed(l, l.Length - 60, 40); if (why == LeftArea.OffRoad) p = Placed(l, 20, 40);
                    t.EgoPos = p.Pos; t.EgoHeadingRad = p.Heading; t.EgoSpeedMps = p.Speed;
                    var s = Fenced(t, 1); var run = new LessonRun(plan, s); run.Observe();
                    while (!s.Done && s.Time < 30) { s.Step(new VehicleInput(0.05, 0, why == LeftArea.OffRoad ? -0.15 : 0) { NoSteeringHelp = true }); run.Observe(); }
                    var e = run.Events[run.Events.Count - 1]; var sum = Summary.Of(s, run, true); var rep = Scorer.Build(s);
                    Ok(run.Done && !run.Passed && !rep.Passed && !rep.Finished && s.Left == why && e.Kind == LessonEventKind.Finished && e.Left == why && !run.Events.Exists(x => x.Kind == LessonEventKind.StepMissed && x.Points > 0) && run.RouteLost == 0 && run.Score == 100 && !LessonText.Say(e, "sv").Contains("poäng") && !sum.Stats.Contains("poäng") && sum.Passed == false && sum.Practise[0].Contains(why == LeftArea.OffRoad ? "av vägen" : "kanten") && !sum.Strengths.Exists(x => x.StartsWith("Vägvisning")),
                       "practice area: " + why + " ends the lesson [" + LessonText.Say(e, "sv") + " / " + sum.Title + "]");
                    var again = Fenced(t, 1); int i = 0; var cur = new VehicleInput();
                    while (again.Tick < s.Tick) { while (i < s.Recorder.Frames.Count && s.Recorder.Frames[i].Tick <= again.Tick) cur = s.Recorder.Frames[i++].Input; again.Step(cur); }
                    Ok(again.StateHash == s.StateHash && again.Done && again.Left == why, "practice area: replays to the same end");
                }
            }
        }
    }
}
