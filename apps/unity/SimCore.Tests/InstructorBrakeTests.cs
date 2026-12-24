// The instructor's own brake (Simulation.EnableInstructorBrake): no reckless driver can hit anyone or keep speeding,
// a polite driver never notices it, and a run with it still replays exactly.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static Track LoadTrack(string root, string id) { return TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/" + id + ".json"))); }

        /// <summary>Somebody driving at a crossing with the throttle down, over and over, at different moments: along
        /// every lane that passes someone's way across, from a standstill 25-60 m before it. Returns the drives.</summary>
        static List<Simulation> Reckless(Track t, bool instructor, int drives, uint seed, bool swerve, List<bool> walkedInto = null)
        {
            var spots = new List<KeyValuePair<Lane, double>>();
            foreach (var p in t.Pedestrians)
                foreach (var l in t.Lanes.Values)
                {
                    Vec2 mid = (p.A + p.B) * 0.5; double s = l.ProjectS(mid);
                    if (!l.IsRing && s > 65 && l.StraightFor(s - 62, 66) && Vec2.Distance(l.PointAt(s), mid) < 4) spots.Add(new KeyValuePair<Lane, double>(l, s));
                }
            var rng = new Rng(seed); var all = new List<Simulation>();
            for (int d = 0; d < drives; d++)
            {
                var at = spots[(int)(rng.Next() * spots.Count)]; double from = at.Value - 25 - 35 * rng.Next();
                var sim = new Simulation(t, seed + (uint)d) { StopAtEndZone = false };
                if (instructor) sim.EnableInstructorBrake();
                for (int k = (int)(rng.Next() * 50 * 40); k > 0; k--) sim.Step(new VehicleInput(0, 1, 0));
                Vec2 a = at.Key.PointAt(from), b = at.Key.PointAt(from + 2);
                sim.Ego = new VehicleState { Pos = a, Heading = Math.Atan2(b.Y - a.Y, b.X - a.X) };
                double steer = 0; bool into = false;
                for (int k = 0; k < 50 * 14 && !sim.Done; k++)
                {
                    if (swerve && k % 20 == 0) steer = (rng.Next() - 0.5) * 0.5;
                    sim.Step(new VehicleInput(1, 0, steer));
                    foreach (var p in sim.Pedestrians) if (p.Active && Vec2.Distance(p.Pos, sim.Ego.Pos) < 6 && sim.DistanceToCar(p.Pos) < 1.0) into = true;
                }
                all.Add(sim); if (walkedInto != null) walkedInto.Add(into);
            }
            return all;
        }

        static void InstructorBrakeTests(string root)
        {
            const string sg = "track.town.storgatan.001";
            var empty = LoadTrack(root, sg); empty.Npcs.Clear();   // only the people: the other cars are not what is tested

            // ---- people
            int into = 0, hitWithout = 0, hitWith = 0, braked = 0, unsaid = 0;
            foreach (bool swerve in new[] { false, true })
            {
                foreach (var s in Reckless(empty, false, 150, 11, swerve)) if (s.Faults.Exists(f => f.RuleId == Simulation.HitPedestrian)) hitWithout++;
                var walked = new List<bool>();
                foreach (var s in Reckless(empty, true, 150, 11, swerve, walked))
                {
                    if (s.Faults.Exists(f => f.RuleId == Simulation.HitPedestrian)) hitWith++;
                    var iv = s.Interventions.FindAll(x => x.Reason == BrakeReason.Pedestrian); if (iv.Count > 0) braked++;
                    if (iv.FindAll(x => x.Faulted).Count != s.Faults.FindAll(f => f.RuleId == Simulation.InstructorBrakeFault).Count) unsaid++;
                }
                if (!swerve) into += walked.FindAll(x => x).Count;   // swerving, it can end up stopped on a pavement people use
            }
            Ok(hitWithout >= 20 && hitWith == 0 && braked >= hitWithout && unsaid == 0 && into == 0,
               "instructor brake: 300 drives at crossings with the throttle down hit " + hitWithout + " people without the instructor and " + hitWith + " with (braked in " + braked + "; someone walked into the car in " + into + ")");

            // Someone reaches the middle of the lane from 2 s before to 3 s after the car would, throttle down: nobody is
            // hit, nobody walks into the car stopped in their way, and it drives on afterwards.
            {
                string bad = ""; int stood = 0;
                for (double late = -2; late <= 3.01; late += 0.25)
                {
                    var t = LoadTrack(root, sg); t.Npcs.Clear(); t.Pedestrians.RemoveRange(1, t.Pedestrians.Count - 1);
                    var p = t.Pedestrians[0]; p.RoamOn = null; p.RoamBack = null; p.Vary = false; p.SpawnT = 5.6 + late - p.WalkS / 2;
                    Vec2 ab = (p.B - p.A) * (1 / (p.B - p.A).Length), way = new Vec2(-ab.Y, ab.X), mid = (p.A + p.B) * 0.5;
                    var s = new Simulation(t, 1) { StopAtEndZone = false }; s.EnableInstructorBrake();
                    s.Ego = new VehicleState { Pos = mid - way * 45, Heading = Math.Atan2(way.Y, way.X) };
                    var walk = t.Zones[t.Rules.Find(r => r.Type == "must_yield_pedestrian" && t.Zones[r.WalkZone].Contains(mid)).WalkZone];
                    bool stands = false, passed = false, leftEarly = false; double worst = 99, stoodS = 0, noseAt = 99;
                    while (s.Time < 40 && !passed)
                    {
                        s.Step(new VehicleInput(1, 0, 0));
                        if (s.Pedestrians[0].Active) worst = Math.Min(worst, s.DistanceToCar(s.Pedestrians[0].Pos));
                        if (s.Pedestrians[0].Active && s.Ego.Speed < 0.1 && s.Time > 3) { stands = true; stoodS += Simulation.Dt; Vec2 q = mid - s.Ego.Pos; noseAt = Math.Min(noseAt, q.X * way.X + q.Y * way.Y - 3.6); }
                        if (stands && s.Ego.Speed > 0.5 && s.Pedestrians[0].Active && walk.Contains(s.Pedestrians[0].Pos)) leftEarly = true;
                        Vec2 d = s.Ego.Pos - mid; if (d.X * way.X + d.Y * way.Y > 10) passed = true;
                    }
                    if (stands) stood++;
                    if (late >= -1 && late <= 1 && !stands) bad += " " + late.ToString("0.00") + "s:did not stop";
                    if (leftEarly) bad += " " + late.ToString("0.00") + "s:set off with someone on the crossing";
                    // Saved: one fault for it, not a give-way fault as well.
                    if (s.Faults.Exists(f => f.RuleId == Simulation.InstructorBrakeFault) && s.Faults.Exists(f => { RuleSpec _; return Feedback.RuleTypeOf(f, t, out _) == "must_yield_pedestrian"; })) bad += " " + late.ToString("0.00") + "s:two faults";
                    if (late == 0 && noseAt < 2.5) bad += " stopped " + noseAt.ToString("0.0") + " m from where they walk";
                    if (late == 0 && stoodS < 1.5) bad += " let go after " + stoodS.ToString("0.0") + " s";
                    if (!passed || worst < 1.1 || s.Faults.Exists(f => f.RuleId == Simulation.HitPedestrian)) bad += " " + late.ToString("0.00") + "s:" + worst.ToString("0.00") + "m" + (passed ? "" : " stuck");
                }
                Ok(bad == "" && stood >= 3, "instructor brake: whenever someone crosses, the car stays clear of them and then drives on (stood waiting in " + stood + " of 21)" + bad);
            }

            // ---- people on the pavement. Off the road at them with the throttle down: nobody is hit. Past them on the road, a
            // little to and fro in the lane: the instructor does nothing.
            {
                var t = LoadTrack(root, sg); t.Npcs.Clear(); t.Pedestrians.RemoveAll(p => p.Loop == null);
                var streets = new List<Lane>(); foreach (var l in t.Lanes.Values) if (!l.IsRing && l.Length > 120) streets.Add(l);
                var rng = new Rng(5); int without = 0, with = 0, saves = 0, bothered = 0, near = 0;
                for (int d = 0; d < 120; d++)
                {
                    var l = streets[(int)(rng.Next() * streets.Count)]; double from = 5 + rng.Next() * (l.Length - 90), off = 0.03 + 0.09 * rng.Next(); uint seed = (uint)(900 + d);
                    Vec2 a = l.PointAt(from), b = l.PointAt(from + 2);
                    for (int kind = 0; kind < 3; kind++)
                    {
                        var s = new Simulation(t, seed) { StopAtEndZone = false }; if (kind > 0) s.EnableInstructorBrake();
                        s.Ego = new VehicleState { Pos = a, Heading = Math.Atan2(b.Y - a.Y, b.X - a.X), Speed = 9 };
                        for (int k = 0; k < 50 * 7; k++)
                        {
                            if (kind < 2) { s.Step(new VehicleInput(0.6, 0, off)); continue; }
                            double at = l.ProjectS(s.Ego.Pos); if (at > l.Length - 14) break;
                            Vec2 to = l.PointAt(at + 7) - s.Ego.Pos; double turn = Math.IEEERemainder(Math.Atan2(to.Y, to.X) - s.Ego.Heading, 2 * Math.PI);
                            s.Step(new VehicleInput(s.Ego.Speed < 9 ? 0.4 : 0, 0, Math.Max(-1, Math.Min(1, turn * 1.6 + 0.03 * Math.Sin(k * 0.05)))));
                            if (k % 25 == 0) foreach (int i in s.NearbyWalkers) if (Vec2.Distance(s.Pedestrians[i].Pos, s.Ego.Pos) < 8) { near++; break; }
                        }
                        bool hit = s.Faults.Exists(f => f.RuleId == Simulation.HitPedestrian), stepped = s.Interventions.Exists(x => x.Reason == BrakeReason.Pedestrian);
                        if (kind == 0 && hit) without++; if (kind == 1) { if (hit) with++; if (stepped) saves++; } if (kind == 2 && stepped) bothered++;
                    }
                }
                Ok(without >= 3 && with == 0 && saves >= without && bothered == 0 && near > 100, "instructor brake: 120 drives off the road hit " + without + " people on the pavement without the instructor, " + with + " with (braked in " + saves + "); braked in " + bothered + " of 120 drives past them on the road");
            }

            // Steered by keys, full lock in short taps: whole lessons driven politely, everybody out (Kirill, 2026-12-24: the
            // teacher stopped a car doing 40 with nobody on the crossing). Braking for somebody who is not crossing is only
            // right if the car would have touched them - checked by driving the same lesson without the instructor.
            {
                var t = LoadTrack(root, sg); t.Npcs.Clear(); int stops = 0, needless = 0; string which = "";
                for (uint r = 1; r <= 15; r++)
                {
                    var plan = RoutePlanner.Plan(t, r, new PlanOptions { MinJunctions = 3, Junctions = 5 });
                    Simulation on = null; double alone = 99, at = -1;
                    for (int kind = 0; kind < 2; kind++)
                    {
                        if (kind == 1 && at < 0) break;
                        var s = new Simulation(t, r) { StopAtEndZone = false }; if (kind == 0) { s.EnableInstructorBrake(); on = s; }
                        var run = new LessonRun(plan, s);
                        Bots.Polite(s, Bots.NetworkPath(t, plan), x =>
                        {
                            run.Observe();
                            if (kind == 1 && Math.Abs(x.Time - at) < 3) foreach (var p in x.Pedestrians) if (Vec2.Distance(p.Pos, x.Ego.Pos) < 8) alone = Math.Min(alone, x.DistanceToCar(p.Pos));
                        }, 30000, null, 0, x => run.Done || (kind == 1 && x.Time > at + 3), true);
                        if (kind == 0) { var iv = s.Interventions.FindAll(x => x.Reason == BrakeReason.Pedestrian); stops += iv.Count; if (iv.Count > 0) at = iv[0].T; if (iv.Count > 1) needless += iv.Count - 1; }
                    }
                    if (at >= 0 && alone > 1.4) { needless++; which += " route " + r + ": " + alone.ToString("0.0") + " m"; }
                }
                Ok(needless == 0 && stops <= 4, "instructor brake: 15 lessons steered by short taps on the keys: braked " + stops + " times for people, " + needless + " of them for nothing" + which);
            }

            // Wild taps, throttle down, along streets with people on both pavements: still nobody is hit.
            {
                var t = LoadTrack(root, sg); t.Npcs.Clear(); int without = 0, with = 0; var rng = new Rng(8);
                var streets = new List<Lane>(); foreach (var l in t.Lanes.Values) if (!l.IsRing && l.Length > 120) streets.Add(l);
                for (int d = 0; d < 200; d++)
                {
                    var l = streets[(int)(rng.Next() * streets.Count)]; double from = 5 + rng.Next() * (l.Length - 60); uint taps = (uint)(rng.Next() * 1e6);
                    Vec2 a = l.PointAt(from), b = l.PointAt(from + 2);
                    for (int kind = 0; kind < 2; kind++)
                    {
                        var s = new Simulation(t, (uint)(3000 + d)) { StopAtEndZone = false }; if (kind == 1) s.EnableInstructorBrake();
                        s.Ego = new VehicleState { Pos = a, Heading = Math.Atan2(b.Y - a.Y, b.X - a.X), Speed = 9 };
                        var tr = new Rng(taps); double key = 0;
                        for (int k = 0; k < 50 * 10; k++) { if (k % 8 == 0) { double u = tr.Next(); key = u < 0.25 ? 1 : u < 0.5 ? -1 : 0; } s.Step(new VehicleInput(1, 0, key)); }
                        if (s.Faults.Exists(f => f.RuleId == Simulation.HitPedestrian)) { if (kind == 0) without++; else with++; }
                    }
                }
                Ok(without >= 5 && with == 0, "instructor brake: 200 drives with wild taps on the keys hit " + without + " people without the instructor, " + with + " with");
            }

            // Every road of every lesson: the limit the instructor goes by is the one its lane is signed for.
            {
                string bad = ""; int points = 0;
                foreach (string id in new[] { "track.mini.rondell.001", "track.mini.rondelltre.001", "track.mini.kvarteret.001", sg, "track.town.helastan.001" })
                {
                    var t = LoadTrack(root, id);
                    foreach (var road in t.Network.Roads.Values)
                    {
                        var l = t.Lanes[road.Lane];
                        for (double at = 12; at < l.Length - 12; at += 2)
                        {
                            double k, tol; Vec2 p = l.PointAt(at); points++;
                            if (!t.SpeedLimitAt(p, out k, out tol) || k == l.SpeedLimitKmh) continue;
                            // Another limit is right only where a street of that limit crosses.
                            bool crossing = false;
                            foreach (var o in t.Lanes.Values) if (o != l && !o.IsRing && o.SpeedLimitKmh == k && Vec2.Distance(o.PointAt(o.ProjectS(p)), p) < 12) { crossing = true; break; }
                            if (!crossing && bad.Length < 300) bad += " " + id + " " + road.Lane + " at " + at.ToString("0") + ": " + k + " for " + l.SpeedLimitKmh;
                        }
                    }
                    foreach (var sign in t.Signs)
                    {
                        if (sign.Type != "c31") continue;
                        var rule = t.Rules.Find(r => r.Id == sign.RuleId);
                        if (rule == null || rule.Kmh != sign.Kmh) bad += " sign " + sign.Id;
                    }
                }
                Ok(bad == "" && points > 5000, "speed limits: signs, streets and the instructor agree at " + points + " places in the five lessons" + bad);
            }

            // From a 40 street onto a 30 one still doing 40, then easing off to 30: the instructor leaves that alone.
            // Staying at 40 it does not.
            foreach (bool eases in new[] { true, false })
            {
                var t = LoadTrack(root, sg); t.Npcs.Clear(); t.Pedestrians.Clear();
                var s = new Simulation(t, 1) { StopAtEndZone = false }; s.EnableInstructorBrake();
                s.Ego = new VehicleState { Pos = new Vec2(62.25, 1), Heading = Math.PI / 2, Speed = 40 / 3.6 };
                while (s.Time < 9) s.Step(new VehicleInput(s.Ego.Speed * 3.6 < (eases && s.Time > 1.2 ? 29 : 40) ? 0.6 : 0, eases && s.Time > 1.2 && s.Ego.Speed * 3.6 > 31 ? 0.2 : 0, 0));
                int n30 = s.Interventions.FindAll(x => x.Reason == BrakeReason.Speed).Count;
                Ok(eases ? n30 == 0 : n30 >= 1 && s.Interventions[0].T > 1.5, "instructor brake: 40 past the 30 sign, " + (eases ? "then slowing down gently: left alone" : "and staying there: braked after " + (n30 > 0 ? s.Interventions[0].T.ToString("0.0") : "-") + " s"));
            }

            // ---- speed: the throttle held down on a long street
            {
                var t = LoadTrack(root, sg); t.Npcs.Clear(); t.Pedestrians.Clear();
                Lane road = null; double at = 0;
                foreach (var l in t.Lanes.Values) for (double q = 0; q + 180 < l.Length && road == null; q += 10) if (!l.IsRing && l.StraightFor(q, 170)) { road = l; at = q; }
                double topWith = 0, topWithout = 0; int gentle = 0, brakes = 0; double limit = 0, tol;
                foreach (bool on in new[] { false, true })
                {
                    var s = new Simulation(t, 1) { StopAtEndZone = false }; if (on) s.EnableInstructorBrake();
                    Vec2 a = road.PointAt(at), b = road.PointAt(at + 2);
                    s.Ego = new VehicleState { Pos = a, Heading = Math.Atan2(b.Y - a.Y, b.X - a.X) };
                    t.SpeedLimitAt(a, out limit, out tol);
                    for (int i = 0; i < 50 * 20; i++) { s.Step(new VehicleInput(1, 0, 0)); if (on) topWith = Math.Max(topWith, s.Ego.Speed * 3.6); else topWithout = Math.Max(topWithout, s.Ego.Speed * 3.6); }
                    if (on) brakes = s.Interventions.Count;
                    if (on && !s.Interventions.TrueForAll(x => x.Reason == BrakeReason.Speed && x.SpeedKmh > Simulation.SpeedCeiling(x.LimitKmh))) brakes = -1;
                    if (on && s.HarshBrakes > 0) brakes = -2;
                    // A little too fast is the learner's own mistake.
                    var g = new Simulation(t, 1) { StopAtEndZone = false }; if (on) g.EnableInstructorBrake();
                    g.Ego = new VehicleState { Pos = a, Heading = Math.Atan2(b.Y - a.Y, b.X - a.X) };
                    for (int i = 0; i < 50 * 14; i++) g.Step(new VehicleInput(g.Ego.Speed * 3.6 < limit + 7 ? 1 : 0, 0, 0));
                    if (on) gentle = g.Interventions.Count * 100 + g.Faults.FindAll(f => t.Rules.Exists(r => r.Id == f.RuleId && r.Type == "max_speed")).Count;
                }
                Ok(topWithout > 140 && topWith < Simulation.SpeedCeiling(limit) + 13 && brakes >= 1,
                   "instructor brake: throttle down for 20 s in a " + limit + " zone reaches " + topWithout.ToString("0") + " km/h alone, " + topWith.ToString("0") + " with the instructor (braked " + brakes + " times)");
                Ok(gentle >= 1 && gentle < 100, "instructor brake: 7 km/h over is a speeding fault, not braked away (" + gentle + ")");
            }

            Ok(Simulation.SpeedCeiling(30) == 35 && Simulation.SpeedCeiling(40) == 50 && Simulation.SpeedCeiling(70) == 84, "instructor brake: brakes above 35 in a 30 zone, 50 in a 40, 84 in a 70");

            // ---- a polite lesson: exactly the same drive. In one of these (route 4) the bot itself clips somebody
            // while turning - it only watches the crossings - and that is the one the instructor stops.
            {
                int brakes = 0, differs = 0, saved = 0, hits = 0; var gate = new object();
                System.Threading.Tasks.Parallel.For(1, 9, seed =>
                {
                    var t = LoadTrack(root, sg);
                    var plan = RoutePlanner.Plan(t, (uint)seed, new PlanOptions { MinJunctions = 3, Junctions = 5, AvoidEarlyDeadEnds = true });
                    var s = new Simulation[2];
                    for (int on = 0; on < 2; on++)
                    {
                        s[on] = new Simulation(t, (uint)seed) { StopAtEndZone = false }; if (on == 1) s[on].EnableInstructorBrake();
                        var np = Bots.NetworkPath(t, plan);
                        Bots.Polite(s[on], np, null, 9000, plan.Steps[plan.Steps.Count - 1].TargetZone, np.LastLeg);
                    }
                    bool hit = s[0].Faults.Exists(f => f.RuleId == Simulation.HitPedestrian);
                    lock (gate)
                    {
                        if (s[1].Faults.Exists(f => f.RuleId == Simulation.HitPedestrian)) hits++;
                        if (hit) { if (s[1].Interventions.Count > 0) saved++; }
                        else
                        {
                            brakes += s[1].Interventions.Count;
                            if (s[0].Ego.Pos.X != s[1].Ego.Pos.X || s[0].Ego.Pos.Y != s[1].Ego.Pos.Y || s[0].Ego.Speed != s[1].Ego.Speed) differs++;
                        }
                    }
                });
                Ok(brakes == 0 && differs == 0 && hits == 0, "instructor brake: polite drives through Storgatan are not braked and end exactly as before (" + brakes + " brakes, " + differs + " different, " + saved + " where the bot would have hit someone, " + hits + " hit)");
            }

            // ---- replay, and what the lesson says about it
            {
                Simulation saved = null;
                var t = LoadTrack(root, sg); t.Npcs.Clear(); t.Pedestrians.RemoveRange(1, t.Pedestrians.Count - 1);
                var p = t.Pedestrians[0]; p.RoamOn = null; p.RoamBack = null; p.Vary = false; p.SpawnT = Math.Max(0, 5.6 - p.WalkS / 2);
                Vec2 ab = (p.B - p.A) * (1 / (p.B - p.A).Length), way = new Vec2(-ab.Y, ab.X);
                t.EgoPos = (p.A + p.B) * 0.5 - way * 45; t.EgoHeadingRad = Math.Atan2(way.Y, way.X); t.EgoSpeedMps = 0;
                var plan = RoutePlanner.Plan(LoadTrack(root, sg), 1, new PlanOptions { MinJunctions = 3, Junctions = 5 });
                saved = new Simulation(t, 1); saved.EnableInstructorBrake();
                var run = new LessonRun(plan, saved); run.Observe();
                while (saved.Time < 20 && !run.Done) { saved.Step(new VehicleInput(1, 0, 0)); run.Observe(); }
                var f = saved.Faults.Find(x => x.RuleId == Simulation.InstructorBrakeFault);
                Ok(f.RuleId != null && run.CriticalFault && run.Events.FindAll(e => e.RuleType == Simulation.InstructorBrakeFault).Count == 1 && !run.Events.Exists(e => e.HitPedestrian),
                   "instructor brake: saving someone is one critical fault, so the lesson cannot be passed, but it goes on");
                var book = FactBook.Parse(File.ReadAllText(Path.Combine(root, "apps/unity/Assets/StreamingAssets/facts/rule-facts.json")));
                var ex = Feedback.Explain(f, t, book, true); var sum = Summary.Of(saved, run, true);
                Ok(ex.WhatHappened.Contains("läraren bromsade") && ex.Rule != null && sum.Practise.Exists(x => x.StartsWith("Läraren bromsade för en gående 1 gång")) && !sum.Strengths.Exists(x => x.StartsWith("Övergångsställen")),
                   "instructor brake: explained afterwards, and never praised as the learner's own [" + ex.WhatHappened + "]");
                var again = new Simulation(t, 1) { StopAtEndZone = false }; again.EnableInstructorBrake();
                var without = new Simulation(t, 1) { StopAtEndZone = false };
                int i = 0; var cur = new VehicleInput();
                while (again.Tick < saved.Tick) { while (i < saved.Recorder.Frames.Count && saved.Recorder.Frames[i].Tick <= again.Tick) cur = saved.Recorder.Frames[i++].Input; again.Step(cur); without.Step(cur); }
                Ok(again.StateHash == saved.StateHash && without.StateHash != saved.StateHash, "instructor brake: the learner's recorded input replays to the same run, and only with the instructor on");
            }
            foreach (var lang in new[] { "sv", "en" })
            {
                var said = LessonText.Phrases(lang);
                Ok(said.ContainsKey("brake-speed") && said.ContainsKey("fault-instructor_brake"), "instructor brake: its lines are in the voice set (" + lang + ")");
            }
        }
    }
}
