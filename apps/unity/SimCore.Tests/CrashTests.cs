// A crash is a hit (Crash.cs): the cars never end up inside each other, the push is a believable one, a touch and a real
// crash end differently, nobody on foot is hit by a knocked car, and the traffic gets going again.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static Simulation Crashing(Track t, uint seed, IList<Obstacle> solids = null)
        {
            var s = new Simulation(t, seed) { StopAtEndZone = false }; if (solids != null) s.SetObstacles(solids);
            s.EnableCrashes(); return s;
        }

        static double Deepest(Simulation s) { double d = 0; for (int i = 0; i < s.Npcs.Length; i++) if (s.Npcs[i].Active && Vec2.Distance(s.Npcs[i].Pos, s.Ego.Pos) < 20) d = Math.Max(d, s.DepthIn(i)); return d; }
        static double Deg(double rad) { return Math.Abs(Math.IEEERemainder(rad, 2 * Math.PI)) * 180 / Math.PI; }
        static string F1(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        static void CrashTests(string root)
        {
            const string sg = "track.town.storgatan.001", kv = "track.mini.kvarteret.001";
            var road = LoadTrack(root, kv); road.Pedestrians.Clear(); road.Npcs.Clear(); road.Bumps.Clear();
            var spot = OpenRoad(road)[0]; Lane lane = spot.Key; double s0 = spot.Value;

            // ---- into the back of a standing car, at 5, 30 and 50 km/h; into a lorry; from the side; a scrape; head-on
            foreach (var c in new[] { ("a touch in a queue", "car", 4.5, 0.0, 0.0, 5.0), ("the back of a car", "car", 4.5, 0.0, 0.0, 30.0), ("the back of a car", "car", 4.5, 0.0, 0.0, 50.0),
                                      ("the back of a lorry", "lorry", 8.5, 0.0, 0.0, 50.0), ("the corner of a car", "car", 4.5, 1.1, 0.0, 40.0), ("the side of a car", "car", 4.5, 0.0, 80.0, 40.0), ("along a car", "car", 4.5, 1.7, 6.0, 40.0) })
            {
                string what = c.Item1; double len = c.Item3, left = c.Item4, askew = c.Item5, kmh = c.Item6;
                road.Npcs.Clear(); road.Npcs.Add(new NpcSpec { Id = "other", Kind = c.Item2, LengthM = len, Lane = lane.Id, S0 = s0 + 40, SpeedKmh = 0 });
                var s = Crashing(road, 1); var at = Placed(lane, s0 + 40 - len - 6 + (askew > 45 ? 3 : 0), kmh); double h0 = at.Heading, turn = askew * Math.PI / 180; Vec2 ahead = new Vec2(Math.Cos(h0), Math.Sin(h0)), n = new Vec2(-ahead.Y, ahead.X);
                if (askew > 45) { Vec2 to = s.Npcs[0].Pos + ahead * 1.35, dir = new Vec2(Math.Cos(h0 + turn), Math.Sin(h0 + turn)); at.Pos = to - dir * 9; }
                else at.Pos = at.Pos + n * left;
                at.Heading = h0 + (askew > 45 ? turn : -turn); s.Ego = at;
                double deep = 0, fastest = 0; Vec2 was = s.Npcs[0].Pos, met = at.Pos; int ended = 0;
                for (int k = 0; k < 50 * 12; k++)
                {
                    bool hit = s.Crashes.Count > 0;
                    s.Step(new VehicleInput(!hit && s.Ego.Speed * 3.6 < kmh ? 0.3 : 0, hit ? 1 : 0, 0)); deep = Math.Max(deep, Deepest(s));
                    if (!hit && s.Crashes.Count > 0) met = s.Ego.Pos;
                    if (hit) fastest = Math.Max(fastest, Math.Max(Math.Abs(s.Ego.Speed) * 3.6, s.Npcs[0].Speed * 3.6));
                    if (ended == 0 && s.HardCrashOver) ended = s.Tick;
                }
                double pushed = Vec2.Distance(was, s.Npcs[0].Pos), on = Vec2.Distance(met, s.Ego.Pos);
                string line = "crash: " + what + " at " + kmh + " km/h: impact " + (s.Crashes.Count > 0 ? F1(s.Crashes[0].ImpactKmh) : "-") + ", other car pushed " + F1(pushed) + " m and turned " + F1(Deg(s.Npcs[0].Heading - h0)) + "°, own car on " + F1(on) + " m and turned " + F1(Deg(s.Ego.Heading - at.Heading)) + "°, fastest after " + F1(fastest) + " km/h, inside " + deep.ToString("0.000") + " m, " + s.Crashes.Count + " hits";
                Ok(s.Crashes.Count > 0 && s.Collisions == 1 && s.Faults.FindAll(f => f.RuleId == "collision").Count == 1, line + " - one crash, points once");
                Ok(deep < 0.02, line + " - never inside each other");
                Ok(s.HardCrash == kmh > 10 && (ended > 0) == s.HardCrash, line + " - a hard crash ends the drive, a touch does not");
                Ok(pushed < 12 && on < 14 && fastest <= kmh + 1, line + " - sober");
                Ok(Math.Abs(s.Ego.Speed) <= Simulation.StopSpeed, line + " - at rest");
            }

            // ---- head-on
            {
                var other = (Lane)null; foreach (var l in road.Lanes.Values) if (l != lane && !l.IsRing && l.Points.Length == 2) { double q = l.ProjectS(lane.PointAt(s0 + 50)); if (Vec2.Distance(l.PointAt(q), lane.PointAt(s0 + 50)) < 5) other = l; }
                road.Npcs.Clear(); double q0 = other.ProjectS(lane.PointAt(s0 + 80)); road.Npcs.Add(new NpcSpec { Id = "oncoming", Lane = other.Id, S0 = q0, SpeedKmh = 40 });
                var s = Crashing(road, 1); s.Ego = Placed(other, other.ProjectS(lane.PointAt(s0)), 40); s.Ego.Heading += Math.PI; double deep = 0;
                for (int k = 0; k < 400; k++) { s.Step(new VehicleInput(s.HardCrash ? 0 : 0.1, 0, 0)); deep = Math.Max(deep, Deepest(s)); }
                Ok(s.HardCrash && s.Crashes[0].ImpactKmh > 70 && deep < 0.02 && Math.Abs(s.Ego.Speed) <= Simulation.StopSpeed && s.Npcs[0].Speed < 0.1, "crash: head-on, both 40 km/h: impact " + (s.Crashes.Count > 0 ? F1(s.Crashes[0].ImpactKmh) : "-") + " km/h, both stop, inside " + deep.ToString("0.000"));
            }

            // ---- a tree, a house, a post at a slant; hard ones end it, a touch does not
            foreach (var kind in new[] { "tree", "house", "slant" }) foreach (double kmh in new[] { 5.0, 40.0 })
            {
                road.Npcs.Clear(); var at = Placed(lane, s0, kmh); Vec2 h = new Vec2(Math.Cos(at.Heading), Math.Sin(at.Heading)), n = new Vec2(-h.Y, h.X), p = at.Pos + h * 12;
                var ob = kind == "tree" ? Obstacle.Circle(p + n * 0.6, 0.25) : kind == "house" ? Obstacle.Box(p + h * 4, n, 6, 4) : Obstacle.Box(p, h + n * 0.35, 8, 0.4);
                var s = Crashing(road, 1, new[] { ob }); s.Ego = at; bool inside = false;
                for (int k = 0; k < 50 * 10; k++) { s.Step(new VehicleInput(s.Crashes.Count > 0 ? 1 : s.Ego.Speed * 3.6 < kmh ? 0.3 : 0, 0, 0)); if (s.Overlaps(s.Ego, -0.02)) inside = true; }
                string line = "crash: a " + kind + " at " + kmh + " km/h, throttle held after: impact " + (s.Crashes.Count > 0 ? F1(s.Crashes[0].ImpactKmh) : "-") + ", " + s.Crashes.Count + " hits, turned " + F1(Deg(s.Ego.Heading - at.Heading)) + "°, now " + F1(s.Ego.Speed * 3.6) + " km/h";
                Ok(!inside && s.Collisions == 1 && s.HardCrash == (kmh > 10 && s.Crashes[0].ImpactKmh >= 10), line);
                if (kind != "slant" && kmh < 10) { for (int k = 0; k < 150; k++) s.Step(new VehicleInput(0.5, 0, 0, true)); Ok(s.Ego.Speed < -0.5 && !s.Overlaps(s.Ego, 0), "crash: and reverses away from the " + kind); }
            }

            // ---- run into from behind while standing still: no points, and the drive goes on
            {
                road.Npcs.Clear(); road.Npcs.Add(new NpcSpec { Id = "behind", Lane = lane.Id, S0 = s0, SpeedKmh = 25 });
                var s = Crashing(road, 1); s.Ego = Placed(lane, s0 + 40, 0); double deep = 0;
                for (int k = 0; k < 50 * 14; k++) { s.Step(new VehicleInput(0, 1, 0)); deep = Math.Max(deep, Deepest(s)); }
                Ok(s.Crashes.Count > 0 && s.Crashes[0].NotTheirs && s.Collisions == 0 && !s.HardCrash && deep < 0.02 && Vec2.Distance(s.Ego.Pos, lane.PointAt(s0 + 40)) > 0.5, "crash: run into from behind while standing: pushed on, no points, and it goes on (" + F1(Vec2.Distance(s.Ego.Pos, lane.PointAt(s0 + 40))) + " m)");
            }

            // ---- reckless drives through Storgatan with everybody about: full traffic, people, posts and houses. The other cars
            // get going again after a touch, and the same drive replays.
            {
                var gate = new object(); int hard = 0, touch = 0, drives = 0, hurt = 0, stuck = 0, notTheirs = 0, inside = 0, replay = 0, ends = 0, again = 0; double deep = 0, far = 0; string bad = "";
                Parallel.For(0, 240, d =>
                {
                    var t = LoadTrack(root, sg); var rng = new Rng((uint)(d * 131 + 7)); var spots = OpenRoad(t); var solids = new List<Obstacle>();
                    foreach (var c in t.Carriageways) if (!c.Line.IsRing) for (double q = 6; q < c.Line.Length - 6; q += 12)
                    {
                        Vec2 p = c.Line.PointAt(q), u = c.Line.PointAt(q + 1) - p, nrm = new Vec2(-u.Y, u.X);
                        foreach (int sd in new[] { -1, 1 }) foreach (var kind in new[] { 0, 1 })
                        {
                            Vec2 o = p + nrm * (sd * (kind == 0 ? 5.6 : 14)); bool onRoad = false; foreach (var c2 in t.Carriageways) if (c2.Near(o, kind == 0 ? 0.8 : 7)) onRoad = true;
                            if (!onRoad) solids.Add(kind == 0 ? Obstacle.Circle(o, 0.15) : Obstacle.Box(o, u, 5, 4));
                        }
                    }
                    var s = Crashing(t, (uint)d + 1, solids); s.EnableInstructorBrake(); int wait = 500 + (int)(rng.Next() * 2500); for (int k = 0; k < wait; k++) s.Step(new VehicleInput(0, 1, 0));
                    // Behind, or coming towards, a car that is on the road.
                    int who = -1; for (int k = 0; k < 400 && who < 0; k++) { int i = (int)(rng.Next() * s.Npcs.Length); if (s.Npcs[i].Active && (d % 3 != 0 || s.Npcs[i].Speed < 0.3) && s.Npcs[i].S > 30 && t.Lanes[s.NpcSpecOf(i).Lane].StraightFor(s.Npcs[i].S - 28, 40)) who = i; }
                    if (who < 0) return;
                    var way = t.Lanes[s.NpcSpecOf(who).Lane]; double kmh = d % 3 == 0 ? 4 + 5 * rng.Next() : 5 + 45 * rng.Next(); double sAt = s.Npcs[who].S - s.NpcSpecOf(who).LengthM - (d % 3 == 0 ? 4.5 : 8);
                    var place = Placed(way, Math.Max(0, sAt), kmh); foreach (var o in s.Npcs) if (o.Active && Vec2.Distance(o.Pos, place.Pos) < 7) return;
                    s.Ego = place; if (Deepest(s) > 0 || s.Overlaps(s.Ego, 0)) return;
                    double wheel = (rng.Next() - 0.5) * (d % 3 == 0 ? 0.1 : 0.3); bool wasHard = false; Vec2 hitAt = s.Ego.Pos; double deepHere = 0; int npc = -1; double npcS = 0; bool wentOn = false; int faults = 0, tick = 0;
                    for (int k = 0; k < 50 * 40; k++)
                    {
                        int before = s.Crashes.Count; var e0 = s.Ego;
                        s.Step(new VehicleInput(s.Ego.Speed * 3.6 < kmh && s.Crashes.Count == 0 ? 0.5 : 0, s.Crashes.Count > 0 ? 1 : 0, s.Crashes.Count > 0 ? 0 : wheel));
                        deepHere = Math.Max(deepHere, Deepest(s));
                        if (before == 0 && s.Crashes.Count > 0) { hitAt = s.Ego.Pos; npc = s.Crashes[0].Npc; tick = k; }
                        if (s.HardCrash && !wasHard) { wasHard = true; faults = s.Faults.Count; foreach (var f in s.Faults) if (f.RuleId == Simulation.HitPedestrian) faults = -1; }
                        if (wasHard)
                        {
                            for (int p = 0; p < s.Pedestrians.Length; p++) if ((s.Pedestrians[p].Active || s.Pedestrians[p].OnPavement) && s.DistanceToCar(s.Pedestrians[p].Pos) < 0.9 && Vec2.Distance(e0.Pos, s.Ego.Pos) > 1e-3) lock (gate) { hurt++; bad += " hurt" + d; }
                            if (s.HardCrashOver) { lock (gate) ends++; break; }
                        }
                    }
                    if (s.Crashes.Count == 0) { lock (gate) drives++; return; }
                    if (!wasHard && npc >= 0)
                    {
                        // The learner drives off; the other one must get going too, or have left.
                        npcS = s.Npcs[npc].S; string lane0 = s.NpcSpecOf(npc).Lane; var off = s.Ego; off.Pos = new Vec2(5000, 5000); off.Speed = 0; s.Ego = off;
                        for (int k = 0; k < 50 * 90 && !wentOn; k++) { s.Step(new VehicleInput(0, 1, 0)); wentOn = !s.Npcs[npc].Active || s.NpcSpecOf(npc).Lane != lane0 || s.Npcs[npc].S > npcS + 20; }
                    }
                    lock (gate)
                    {
                        drives++; if (wasHard) hard++; else touch++; if (s.Crashes.Exists(c => c.NotTheirs)) notTheirs++;
                        deep = Math.Max(deep, deepHere); if (deepHere > 0.05) { inside++; bad += " in" + d + ":" + deepHere.ToString("0.00"); }
                        if (wasHard) far = Math.Max(far, Vec2.Distance(hitAt, s.Ego.Pos));
                        if (!wasHard && npc >= 0) { if (wentOn) again++; else { stuck++; bad += " stuck" + d; } }
                        if (wasHard && s.Faults.Count != faults) { replay++; bad += " judged" + d; }
                    }
                });
                string line = "crash: " + drives + " reckless drives on Storgatan: " + hard + " hard (" + ends + " came to rest, at most " + F1(far) + " m on), " + touch + " light (" + again + " drove on, " + stuck + " stuck), " + notTheirs + " not the learner's, deepest " + deep.ToString("0.000") + " m, " + hurt + " people touched" + bad;
                Ok(drives > 100 && hard > 40 && touch > 10 && ends == hard && inside == 0 && stuck == 0 && hurt == 0 && replay == 0 && far < 15, line);
            }

            // ---- somebody who drives properly: nothing runs into them. (The test driver turns across somebody now and then, about
            // one drive in fifty: cars used to pass through each other there and nobody noticed. CRASH_POLITE=150 for more drives.)
            {
                int per = Environment.GetEnvironmentVariable("CRASH_POLITE") != null ? int.Parse(Environment.GetEnvironmentVariable("CRASH_POLITE")) : 16; var gate = new object(); int own = 0, hits = 0, drives = 0; string bad = "";
                var names = new[] { kv, "track.mini.rondelltre.001", sg };
                Parallel.For(0, per * names.Length, d =>
                {
                    var t = LoadTrack(root, names[d % names.Length]); uint seed = (uint)(d / names.Length) + 1; var plan = RoutePlanner.Plan(t, seed); if (plan == null) return; var path = Bots.NetworkPath(t, plan);
                    var sim = new Simulation(t, seed * 31); sim.EnableInstructorBrake(); sim.EnableInstructorSteering(); sim.EnableCrashes();
                    var run = new LessonRun(plan, sim); Bots.Polite(sim, path, x => { if (!run.Done) run.Observe(); }, 30000, plan.Steps[plan.Steps.Count - 1].TargetZone, path.LastLeg, x => run.Done);
                    lock (gate)
                    {
                        drives++; if (sim.Crashes.Count == 0) return;
                        var c = sim.Crashes[0]; var f = sim.Faults.Find(x => x.RuleId == "collision");
                        if (c.NotTheirs || f.SpeedKmh < 3) { hits++; bad += " " + t.Id + " seed " + seed + " at " + F1(c.T) + " s"; } else own++;
                    }
                });
                Ok(drives >= per * 2 && hits == 0 && own * 25 <= drives, "crash: " + drives + " careful drives: run into " + hits + " times, turned into somebody " + own + " times" + bad);
            }

            // ---- the lesson ends after a hard crash, once; and the same input gives the same drive
            {
                var t = LoadTrack(root, sg); LessonRun run = null; Simulation first = null;
                for (int go = 0; go < 2; go++)
                {
                    var p0 = new Simulation(t, 5); Vec2 h = new Vec2(Math.Cos(p0.Ego.Heading), Math.Sin(p0.Ego.Heading));
                    var s = new Simulation(t, 5); s.SetObstacles(new[] { Obstacle.Circle(p0.Ego.Pos + h * 30 + new Vec2(-h.Y, h.X) * 0.5, 0.2) }); s.EnableCrashes();
                    var l = new LessonRun(RoutePlanner.Plan(t, 3), s); l.Observe(); int at = 0;
                    if (go == 0) { for (int k = 0; k < 50 * 20 && !l.Done; k++) { s.Step(new VehicleInput(1, 0, 0)); l.Observe(); if (at == 0 && s.HardCrash) at = k; } run = l; first = s; }
                    else
                    {
                        int f = 0; var inp = new VehicleInput(); while (s.Tick < first.Tick) { while (f < first.Recorder.Frames.Count && first.Recorder.Frames[f].Tick == s.Tick) inp = first.Recorder.Frames[f++].Input; s.Step(inp); }
                        var plain = new Simulation(t, 5); plain.EnableCrashes();
                        Ok(s.StateHash == first.StateHash && new Simulation(t, 5).StateHash != plain.StateHash, "crash: the recorded input replays to the same crash, and only with crashes on");
                    }
                }
                var end = run.Events[run.Events.Count - 1];
                Ok(run.Done && !run.Passed && end.Kind == LessonEventKind.Finished && end.Crashed && run.Events.FindAll(e => e.Kind == LessonEventKind.StepMissed).Count == 0 && run.RulesLost == run.Cost(Severity.Critical) && Math.Abs(first.Ego.Speed) <= Simulation.StopSpeed,
                   "crash: a hard crash ends the lesson at rest, not passed, for the crash's points alone: " + LessonText.Say(end, "sv"));
                var sum = Summary.Of(first, run, true);   // seen in Unity, 2026-12-25: "du följde alla 6 anvisningar" after 100 metres
                Ok(sum.Title == "Lektionen avbruten – inte godkänd" && !sum.Strengths.Exists(x => x.StartsWith("Vägvisning")), "crash: the summary says the lesson was stopped, and praises no directions that were never given");
            }

            // ---- the lessons with two laps have no LessonRun: a hard crash still ends the drive, and is not measured as a stopping distance
            {
                var t = LoadTrack(root, sg); Vec2 called = new Vec2(); StopCalls c = null; Simulation s = null;
                for (int go = 0; go < 2; go++)
                {
                    s = new Simulation(t, 5); Vec2 h = new Vec2(Math.Cos(s.Ego.Heading), Math.Sin(s.Ego.Heading));
                    if (go == 1) s.SetObstacles(new[] { Obstacle.Circle(called + h * 14, 0.2) });
                    s.EnableCrashes(); s.StopAtEndZone = false; c = new StopCalls(s, 1, 1);
                    for (int k = 0; k < 50 * 30 && !s.Done && !c.Done; k++)
                    {
                        var i = new VehicleInput(s.Ego.Speed < 50 / 3.6 ? 1 : 0.1, 0, 0); s.Step(i);
                        if (c.Observe(i) == StopCallKind.StopNow) { called = s.Ego.Pos; if (go == 0) break; }
                    }
                }
                Ok(s.HardCrash && s.Done && !c.Results.Exists(r => r.Valid), "crash: with no route to judge the drive still ends, and the crash is no stopping distance (" + s.Crashes.Count + " hits, " + c.Results.Count + " stops)");
            }
        }
    }
}
