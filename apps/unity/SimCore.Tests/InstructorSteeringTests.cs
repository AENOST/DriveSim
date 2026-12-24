// The instructor's hand on the wheel (Simulation.EnableInstructorSteering): a car that leaves its lane is brought back,
// a driver who does nothing wrong never notices it, and it never steers into anything it can see coming.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static Simulation Drive(Track t, uint seed, bool steering, IList<Obstacle> solids = null)
        {
            var s = new Simulation(t, seed) { StopAtEndZone = false }; if (solids != null) s.SetObstacles(solids);
            s.EnableInstructorBrake(); if (steering) s.EnableInstructorSteering();
            return s;
        }

        /// <summary>Metres left of the middle of the lane (2.25 m right of the road's), and radians turned left of it.</summary>
        static void InLane(Lane l, VehicleState car, out double dev, out double turn)
        {
            Vec2 m = car.Pos + new Vec2(Math.Cos(car.Heading), Math.Sin(car.Heading)) * 1.35; double s = l.ProjectS(m);
            Vec2 a = l.PointAt(Math.Max(0, s - 0.5)), b = l.PointAt(Math.Min(l.Length, s + 0.5)), d = (b - a) * (1 / Vec2.Distance(a, b)), r = m - l.PointAt(s);
            dev = d.X * r.Y - d.Y * r.X; turn = Math.IEEERemainder(car.Heading - Math.Atan2(d.Y, d.X), 2 * Math.PI);
        }

        /// <summary>Places on an open stretch: 110 m of straight lane with no other road near it.</summary>
        static List<KeyValuePair<Lane, double>> OpenRoad(Track t)
        {
            var spots = new List<KeyValuePair<Lane, double>>();
            foreach (var l in t.Lanes.Values)
            {
                if (l.IsRing || l.Points.Length != 2) continue;
                for (double s = 5; s + 115 < l.Length; s += 10)
                {
                    bool open = true;
                    for (double q = s; q <= s + 110 && open; q += 10) { int n = 0; foreach (var c in t.Carriageways) if (c.Near(l.PointAt(q), 12)) n++; open = n == 1; }
                    if (open) spots.Add(new KeyValuePair<Lane, double>(l, s));
                }
            }
            return spots;
        }

        static VehicleState Placed(Lane l, double s, double kmh)
        {
            Vec2 a = l.PointAt(s), b = l.PointAt(s + 2);
            return new VehicleState { Pos = a, Heading = Math.Atan2(b.Y - a.Y, b.X - a.X), Speed = kmh / 3.6 };
        }

        /// <summary>A driver who holds the lane, wandering a little.</summary>
        static double Hold(Lane l, VehicleState car, double toLeft = 0)
        {
            double dev, turn; InLane(l, car, out dev, out turn);
            return Math.Max(-1, Math.Min(1, -(dev - toLeft) * 0.12 - turn * 1.4));
        }

        /// <summary>part: one of them only (--only-steering 3), 0 for all.</summary>
        static void InstructorSteeringTests(string root, int part = 0)
        {
            const string sg = "track.town.storgatan.001", hs = "track.town.helastan.001", kv = "track.mini.kvarteret.001";

            // ---- drifting out of the lane on an open road, both ways, 30-70 km/h; the hands stay where they were until the
            // instructor has the wheel, then let go.
            if (part == 0 || part == 1)
            {
                int drives = 0, warned = 0, took = 0, first = 0, home = 0, farWithout = 0, harsh = 0, charges = 0; double worst = 0, slowest = 0; string bad = "";
                foreach (var id in new[] { kv, hs })
                {
                    var t = LoadTrack(root, id); t.Npcs.Clear(); t.Pedestrians.Clear();
                    var spots = OpenRoad(t); var rng = new Rng(3);
                    for (int d = 0; d < 80; d++)
                    {
                        var at = spots[(int)(rng.Next() * spots.Count)]; double limit, tol; t.SpeedLimitAt(at.Key.PointAt(at.Value), out limit, out tol); if (limit < 1) limit = 40;
                        double steer = (0.02 + 0.2 * rng.Next()) * (d % 2 == 0 ? 1 : -1);
                        for (int on = 0; on < 2; on++)
                        {
                            var s = Drive(t, 1, on == 1); s.Ego = Placed(at.Key, at.Value, limit); double tookAt = -1, back = -1, most = 0, lat = 0;
                            for (int k = 0; k < 50 * 9; k++)
                            {
                                if (s.Steering && tookAt < 0) tookAt = s.Time;
                                if (back >= 0 && !s.Steering && at.Key.ProjectS(s.Ego.Pos) > at.Value + 105) break;   // the end of the open road
                                double dev, turn, h = s.Ego.Heading;
                                s.Step(new VehicleInput(s.Ego.Speed * 3.6 < limit ? 0.3 : 0, 0, tookAt < 0 ? steer : s.Steering ? 0 : Hold(at.Key, s.Ego)));
                                InLane(at.Key, s.Ego, out dev, out turn); most = Math.Max(most, Math.Abs(dev));
                                if (s.Steering) lat = Math.Max(lat, Math.Abs(s.Ego.Heading - h) / Simulation.Dt * s.Ego.Speed);
                                if (tookAt >= 0 && back < 0 && Math.Abs(dev) < 0.5) back = s.Time - tookAt;
                            }
                            if (on == 0) { if (most > 4) farWithout++; continue; }
                            drives++; if (s.LaneWarnings.Count > 0) warned++; if (tookAt >= 0) took++;
                            if (tookAt >= 0 && s.LaneWarnings.Count > 0 && s.LaneWarnings[0].T <= tookAt - 0.18) first++;
                            if (back >= 0 && !s.Steering) home++; slowest = Math.Max(slowest, back);
                            worst = Math.Max(worst, most); if (lat > 4.5) harsh++;
                            charges += s.Faults.FindAll(f => f.RuleId == Simulation.InstructorSteerFault || f.RuleId.Contains("keep_right")).Count;
                            if (tookAt < 0 || back < 0 || s.Steering) bad += " [" + id.Substring(6, 9) + " " + limit + " " + steer.ToString("0.00") + " took " + tookAt.ToString("0.0") + " back " + back.ToString("0.0") + " most " + most.ToString("0.0") + "]";
                        }
                    }
                }
                Ok(farWithout == drives && warned == drives && took == drives && first == drives && home == drives && harsh == 0 && charges == drives,
                   "instructor steering: " + drives + " drifts off the lane: told first in " + first + ", taken back in " + home + " (furthest " + worst.ToString("0.0") + " m, slowest " + slowest.ToString("0.0") + " s, " + harsh + " harsh), " + charges + " charges; without it " + farWithout + " ended over 4 m out" + bad);
            }

            // ---- told, and put right by the learner: nothing is taken and nothing is charged
            if (part == 0 || part == 2)
            {
                var t = LoadTrack(root, kv); t.Npcs.Clear(); t.Pedestrians.Clear(); var spots = OpenRoad(t); int said = 0, took = 0, lost = 0;
                for (int d = 0; d < 40; d++)
                {
                    var at = spots[d * 7 % spots.Count]; var s = Drive(t, 1, true); s.Ego = Placed(at.Key, at.Value, 35); double heard = -1;
                    for (int k = 0; k < 50 * 9; k++)
                    {
                        if (heard < 0 && s.LaneWarnings.Count > 0) heard = s.Time;
                        s.Step(new VehicleInput(s.Ego.Speed < 9.7 ? 0.3 : 0, 0, heard >= 0 && s.Time > heard + 0.7 ? Hold(at.Key, s.Ego) : d % 2 == 0 ? 0.03 : -0.03));
                    }
                    if (heard >= 0) said++; took += s.Interventions.Count; lost += s.Faults.Count;
                }
                Ok(said == 40 && took == 0 && lost == 0, "instructor steering: corrected within 0.7 s of being told in " + said + " drives: taken " + took + " times, " + lost + " faults");
            }

            // ---- polite drivers: lessons with turns, crossings and roundabouts. Exactly the same drive as without it.
            if (part == 0 || part == 3)
            {
                int told = 0, took = 0, differs = 0, drives = 0; string where = ""; var gate = new object(); var jobs = new List<KeyValuePair<string, uint>>();
                foreach (var id in new[] { kv, "track.mini.rondell.001", "track.mini.rondelltre.001" }) for (uint q = 1; q <= 16; q++) jobs.Add(new KeyValuePair<string, uint>(id, q));
                for (uint q = 1; q <= 10; q++) jobs.Add(new KeyValuePair<string, uint>(sg, q));
                Parallel.ForEach(jobs, j =>
                {
                    var t = LoadTrack(root, j.Key); var plan = RoutePlanner.Plan(t, j.Value, new PlanOptions { MinJunctions = 3, Junctions = 5, AvoidEarlyDeadEnds = true });
                    var s = new Simulation[2];
                    for (int on = 0; on < 2; on++)
                    {
                        s[on] = Drive(t, j.Value, on == 1); var np = Bots.NetworkPath(t, plan);
                        Bots.Polite(s[on], np, null, 9000, plan.Steps[plan.Steps.Count - 1].TargetZone, np.LastLeg);
                    }
                    lock (gate)
                    {
                        drives++; told += s[1].LaneWarnings.Count; int n = s[1].Interventions.FindAll(x => x.Reason == BrakeReason.Lane).Count; took += n;
                        if (s[1].LaneWarnings.Count + n > 0) where += " [" + j.Key + " " + j.Value + " at " + s[1].LaneWarnings[0].T.ToString("0.0") + "s]";
                        if (s[0].Ego.Pos.X != s[1].Ego.Pos.X || s[0].Ego.Pos.Y != s[1].Ego.Pos.Y) differs++;
                    }
                });
                Ok(told == 0 && took == 0 && differs == 0, "instructor steering: " + drives + " polite lessons through junctions and roundabouts: told " + told + ", taken " + took + ", " + differs + " different" + where);
            }

            // ---- on purpose: a signalled move left on an empty road, round a standing vehicle, and pulling over.
            if (part == 0 || part == 4)
            {
                var t = LoadTrack(root, kv); t.Pedestrians.Clear(); var spots = OpenRoad(t); var npc = t.Npcs[0];
                int[] took = new int[4]; string[] name = { "signalled", "not signalled", "round a standing car", "pulling over" }; int crash = 0;
                for (int kind = 0; kind < 4; kind++)
                    for (int d = 0; d < 20; d++)
                    {
                        var at = spots[d * 5 % spots.Count]; t.Npcs.Clear();
                        if (kind == 2) t.Npcs.Add(new NpcSpec { Id = "still", Lane = at.Key.Id, S0 = at.Value + 50, SpeedKmh = 0 });
                        var s = Drive(t, 1, true); s.Ego = Placed(at.Key, at.Value, 30);
                        for (int k = 0; k < 50 * 12; k++)
                        {
                            double go = at.Key.ProjectS(s.Ego.Pos) - at.Value; if (go > 105) break;
                            bool out_ = go > 22 && go < 62; double want = kind == 3 ? (go > 22 ? -1.75 : 0) : out_ ? 3.6 : 0;
                            bool stop = kind == 3 && go > 50;
                            s.Step(new VehicleInput(!stop && s.Ego.Speed < 8.3 ? 0.3 : 0, stop ? 0.3 : 0, Hold(at.Key, s.Ego, want)) { Signal = kind == 0 && go > 12 && go < 66 ? Indicator.Left : kind == 3 && go > 12 ? Indicator.Right : Indicator.Off });
                        }
                        if (s.Interventions.Count + s.LaneWarnings.Count > 0) took[kind]++; crash += s.Collisions;
                    }
                string line = ""; for (int k = 0; k < 4; k++) line += (k > 0 ? ", " : "") + name[k] + " " + took[k];
                Ok(took[0] == 0 && took[1] == 20 && took[2] == 0 && took[3] == 0 && crash == 0, "instructor steering: steps in, of 20 each: " + line + "; crashes " + crash);
            }

            // ---- in full traffic, with people about and solid things beside the road: drifting drivers crash less with it, nobody
            // is hit, and the instructor's own steering never meets a car or a house.
            if (part == 0 || part == 5)
            {
                var gate = new object(); int drives = 0, crashOff = 0, crashOn = 0, own = 0, hit = 0, took = 0, stuck = 0; string bad = "";
                Parallel.For(0, 120, d =>
                {
                    var t = LoadTrack(root, sg); var spots = OpenRoad(t); var rng = new Rng((uint)(d * 977 + 5));
                    var solids = new List<Obstacle>();
                    foreach (var c in t.Carriageways) if (!c.Line.IsRing)
                        for (double q = 6; q < c.Line.Length - 6; q += 12)
                        {
                            Vec2 p = c.Line.PointAt(q), u = c.Line.PointAt(q + 1) - p, nrm = new Vec2(-u.Y, u.X);
                            foreach (int side in new[] { -1, 1 }) foreach (var kind in new[] { 0, 1 })
                            {
                                Vec2 o = p + nrm * (side * (kind == 0 ? 5.6 : 14)); bool road = false;
                                foreach (var c2 in t.Carriageways) if (c2.Near(o, kind == 0 ? 0.8 : 7)) road = true;
                                if (!road) solids.Add(kind == 0 ? Obstacle.Circle(o, 0.15) : Obstacle.Box(o, u, 5, 4));
                            }
                        }
                    var at = spots[(int)(rng.Next() * spots.Count)]; double steer = (0.02 + 0.18 * rng.Next()) * (d % 2 == 0 ? 1 : -1); int wait = (int)(rng.Next() * 2000);
                    for (int on = 0; on < 2; on++)
                    {
                        var s = Drive(t, (uint)d + 1, on == 1, solids); for (int k = 0; k < wait; k++) s.Step(new VehicleInput(0, 1, 0));
                        s.Ego = Placed(at.Key, at.Value, 38); bool near = false;
                        foreach (var n in s.Npcs) if (n.Active && Vec2.Distance(n.Pos, s.Ego.Pos) < 14) near = true;
                        if (near) return;   // set down on top of somebody
                        int before = s.Collisions; bool hadWheel = false; int crashes = 0, mine = 0;
                        for (int k = 0; k < 50 * 10; k++)
                        {
                            bool w = s.Steering; int c = s.Collisions;
                            s.Step(new VehicleInput(s.Ego.Speed < 10.5 ? 0.4 : 0, 0, hadWheel ? (s.Steering ? 0 : Hold(at.Key, s.Ego)) : steer));
                            if (s.Steering) hadWheel = true;
                            if (s.Collisions > c) { crashes++; if (w) mine++; }
                        }
                        lock (gate)
                        {
                            if (on == 0) { if (crashes > 0) crashOff++; continue; }
                            drives++; if (crashes > 0) { crashOn++; if (mine > 0) { own++; bad += " [" + d + "]"; } } if (hadWheel) took++;
                            if (s.Faults.Exists(f => f.RuleId == Simulation.HitPedestrian)) hit++;
                            double dev, turn; InLane(at.Key, s.Ego, out dev, out turn); if (Math.Abs(dev) > 1.35 && !hadWheel) stuck++;
                        }
                    }
                });
                Ok(drives >= 60 && own == 0 && hit == 0 && crashOn * 3 <= crashOff, "instructor steering: " + drives + " drifting drives in Storgatan's traffic with posts and houses: " + crashOff + " crashed without it, " + crashOn + " with (" + own + " with the instructor at the wheel), " + hit + " people hit, taken in " + took + bad);
            }

            // ---- the wheel wrenched round and held, on an open road: brought back or stopped, however hard it was
            if (part == 0 || part == 6)
            {
                var t = LoadTrack(root, kv); t.Npcs.Clear(); t.Pedestrians.Clear(); var spots = OpenRoad(t); double furthest = 0; int back = 0, drives = 0, free = 0; string bad = "";
                foreach (double steer in new[] { -1, -0.6, -0.4, 0.4, 0.6, 1 }) foreach (double kmh in new[] { 20, 30, 40, 55 }) foreach (bool letGo in new[] { true, false })
                {
                    var at = spots[drives * 3 % spots.Count]; var s = Drive(t, 1, true); s.Ego = Placed(at.Key, at.Value, kmh); drives++; double most = 0, dev = 0, turn = 0, held = 0; bool had = false;
                    for (int k = 0; k < 50 * 20 && !(had && !s.Steering); k++)
                    {
                        s.Step(new VehicleInput(s.Ego.Speed * 3.6 < kmh ? 0.4 : 0, 0, had && letGo ? 0 : steer)); had |= s.Steering;
                        InLane(at.Key, s.Ego, out dev, out turn); if (s.Steering) { held += Simulation.Dt; most = Math.Max(most, Math.Abs(dev)); }
                    }
                    if (had && !s.Steering) free++;
                    // Back in a lane of this road: its own, or the other one when it had turned right round.
                    if (had && (Math.Abs(dev) < 1.35 && Math.Abs(turn) < 0.35 || Math.Abs(dev - 4.5) < 1 && Math.Abs(turn) > 2.9)) back++; else bad += " [" + steer + " at " + kmh + (letGo ? "" : " held") + ": dev " + dev.ToString("0.0") + " turn " + turn.ToString("0.0") + " after " + held.ToString("0.0") + " s]";
                    furthest = Math.Max(furthest, most);
                }
                Ok(back == drives && free == drives, "instructor steering: " + drives + " hard swerves at 20-55 km/h: " + back + " back in lane, wheel handed back in " + free + ", furthest " + furthest.ToString("0.0") + " m out" + bad);
            }

            // ---- straight on into the middle of a roundabout, and straight on where the learner should have turned
            if (part == 0 || part == 6)
            {
                var t = LoadTrack(root, "track.mini.rondell.001"); t.Npcs.Clear(); t.Pedestrians.Clear(); string res = ""; int ok = 0, all = 0;
                foreach (var name in new[] { "vagen_e", "tvargatan_n" }) foreach (double kmh in new[] { 15.0, 20, 30, 40, 50 })
                {
                    var l = t.Lanes[name]; double c = l.ProjectS(new Vec2(0, 0)); var s = Drive(t, 1, true); s.Ego = Placed(l, c - 45, kmh); double inner = 99, still = 0; bool had = false; all++;
                    for (int k = 0; k < 50 * 14 && still < 1; k++) { s.Step(new VehicleInput(s.Ego.Speed * 3.6 < kmh ? 0.4 : 0, 0, 0)); had |= s.Steering; foreach (double u in new[] { -0.9, 3.6 }) foreach (double w in new[] { -0.9, 0, 0.9 }) { double ch = Math.Cos(s.Ego.Heading), sh = Math.Sin(s.Ego.Heading); inner = Math.Min(inner, new Vec2(s.Ego.Pos.X + ch * u - sh * w, s.Ego.Pos.Y + sh * u + ch * w).Length); } if (s.Ego.Speed < 0.1 && k > 50) still += Simulation.Dt; if (had && !s.Steering) break; }
                    bool road = t.Carriageways.Exists(x => x.Near(s.Ego.Pos, 0)); if (had && road && inner >= 8.5 && s.LaneWarnings.Count > 0) ok++; res += " " + kmh + ":" + (had ? "" : "not ") + "taken, " + inner.ToString("0.0") + " m from the middle" + (road ? "" : ", left off the road");
                }
                Ok(ok == all, "instructor steering: straight at the roundabout's island: told, kept off it (8.5 m) and brought round in " + ok + " of " + all + " (" + res.Trim() + ")");
            }

            // ---- the big town, and learners who steer badly: late, wide and wandering, but inside the lane outside junctions
            if (part == 0 || part == 7)
            {
                int told = 0, took = 0, drives = 0; string where = ""; var gate = new object(); var jobs = new List<KeyValuePair<string, uint>>();
                foreach (var id in new[] { kv, "track.mini.rondell.001", "track.mini.rondelltre.001" }) for (uint q = 21; q <= 40; q++) jobs.Add(new KeyValuePair<string, uint>(id, q));
                for (uint q = 1; q <= 6; q++) jobs.Add(new KeyValuePair<string, uint>(hs, q));
                Parallel.ForEach(jobs, j =>
                {
                    var t = LoadTrack(root, j.Key); t.Npcs.Clear(); t.Pedestrians.Clear();
                    var plan = RoutePlanner.Plan(t, j.Value, new PlanOptions { MinJunctions = 3, Junctions = 5, AvoidEarlyDeadEnds = true }); var np = Bots.NetworkPath(t, plan);
                    var s = Drive(t, j.Value, true); var f = new Bots.Follower(np.Points, 8); double steer = 0;
                    while (s.Tick < 50 * 150 && f.Progress < np.Points.Count - 6)
                    {
                        steer += (f.Steer(s) - steer) * 0.09;   // about a fifth of a second behind
                        double go = 99, ahead = 0;   // slowing in good time, 2 m/s²
                        for (int q = f.Progress; q < np.Points.Count && ahead < 90; q++) { if (q > f.Progress) ahead += Vec2.Distance(np.Points[q - 1], np.Points[q]); go = Math.Min(go, Math.Sqrt(Math.Pow(np.Kmh[q] / 3.6, 2) + 4 * ahead)); }
                        var c = Bots.Speed(s.Ego.Speed, go);
                        s.Step(new VehicleInput(c.Throttle, c.Brake, steer + (j.Key == hs ? 0 : 0.05 * Math.Sin(s.Time * 1.3))));
                    }
                    lock (gate)
                    {
                        drives++; told += s.LaneWarnings.Count; int n = s.Interventions.FindAll(x => x.Reason == BrakeReason.Lane).Count; took += n;
                        if (s.LaneWarnings.Count > 0) where += " [" + j.Key + " " + j.Value + " at " + s.LaneWarnings[0].T.ToString("0.0") + "s" + (s.LaneWarnings[0].OffRoad ? " road" : "") + "]";
                    }
                });
                Ok(told == 0 && took == 0, "instructor steering: " + drives + " lessons by slow, wandering hands, six in the big town: told " + told + ", taken " + took + where);
            }

            // ---- points, words, the setting, and replay
            if (part == 0 || part == 8)
            {
                var t = LoadTrack(root, kv); t.Npcs.Clear(); t.Pedestrians.Clear(); var at = OpenRoad(t)[3];
                var place = Placed(at.Key, at.Value, 36); t.EgoPos = place.Pos; t.EgoHeadingRad = place.Heading; t.EgoSpeedMps = place.Speed;
                var plan = RoutePlanner.Plan(LoadTrack(root, kv), 1, new PlanOptions { MinJunctions = 3, Junctions = 5 });
                Func<bool, double, LessonRun> lesson = (help, steer) =>
                {
                    var s = Drive(t, 1, true); var run = new LessonRun(plan, s); run.Observe(); bool had = false;
                    for (int k = 0; k < 50 * 8 && !run.Done; k++) { s.Step(new VehicleInput(0.1, 0, had ? 0 : steer) { NoSteeringHelp = !help }); had |= s.Steering; run.Observe(); }
                    return run;
                };
                foreach (double steer in new[] { 0.05, -0.05 })
                {
                    var run = lesson(true, steer); var ev = run.Events.Find(e => e.Kind == LessonEventKind.RuleFault); int warn = run.Events.FindIndex(e => e.Kind == LessonEventKind.LaneWarning), take = run.Events.FindIndex(e => e.Kind == LessonEventKind.RuleFault);
                    Ok(run.RulesLost == run.Lesson.MajorPoints && !run.CriticalFault && warn >= 0 && take > warn && run.Events[warn].OffRoad == steer < 0 && LessonText.Say(ev, "sv").Contains("−" + run.Lesson.MajorPoints + " poäng") && !LessonText.Spoken(ev, "sv").Contains("poäng"),
                       "instructor steering: one mistake, one charge of " + run.RulesLost + " points, said on screen [" + LessonText.Say(run.Events[warn], "sv") + " / " + LessonText.Say(ev, "sv") + "]");
                    var book = FactBook.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(root, "apps/unity/Assets/StreamingAssets/facts/rule-facts.json")));
                    var ex = Feedback.Explain(run.Sim.Faults[0], t, book, true); var sum = Summary.Of(run.Sim, run, true);
                    Ok(ex.WhatHappened.Contains(steer < 0 ? "av vägen" : "fel sida") && ex.Rule != null && sum.Practise.Exists(x => x.StartsWith("Läraren tog ratten 1 gång")) && !sum.Strengths.Exists(x => x.StartsWith("Placering")), "instructor steering: explained afterwards [" + ex.WhatHappened + "]");
                    var off = lesson(false, steer);
                    Ok(off.Sim.Interventions.Count == 0 && off.Sim.LaneWarnings.Count == 0 && off.Sim.Faults.Count == (steer > 0 ? 1 : 0), "instructor steering: switched off, it neither speaks nor steers (" + off.Sim.Faults.Count + " ordinary faults)");
                    var again = Drive(t, 1, true); int i = 0; var cur = new VehicleInput();
                    while (again.Tick < run.Sim.Tick) { while (i < run.Sim.Recorder.Frames.Count && run.Sim.Recorder.Frames[i].Tick <= again.Tick) cur = run.Sim.Recorder.Frames[i++].Input; again.Step(cur); }
                    Ok(again.StateHash == run.Sim.StateHash && off.Sim.StateHash != run.Sim.StateHash, "instructor steering: the recorded input replays to the same run");
                }
                // The throttle held far over the limit: each time the instructor brakes costs, but the speeding fault that came with
                // it does not cost as well.
                var fast = Drive(t, 1, false); int thisTime = 0, seen = 0, twice = 0; double lim, slack;
                while (fast.Time < 14)
                {
                    fast.Step(new VehicleInput(1, 0, Hold(at.Key, fast.Ego)));
                    if (t.SpeedLimitAt(fast.Ego.Pos, out lim, out slack) && fast.Ego.Speed * 3.6 <= lim) thisTime = 0;
                    for (; seen < fast.Faults.Count; seen++) if (++thisTime > 1) twice++;
                }
                int speeding = fast.Faults.FindAll(f => t.Rules.Exists(r => r.Id == f.RuleId && r.Type == "max_speed")).Count, braked = fast.Faults.FindAll(f => f.RuleId == Simulation.InstructorSpeedFault).Count, iv = fast.Interventions.Count;
                Ok(iv >= 2 && speeding >= 1 && braked >= 1 && speeding + braked <= iv && twice == 0, "instructor brake: held throttle for 14 s: braked " + iv + " times, charged " + speeding + " speeding + " + braked + " for braking, " + twice + " twice for the same speeding");
            }
        }
    }
}
