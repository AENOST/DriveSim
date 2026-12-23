// "Hela stan" (2026-12-13): the whole town around Storgatan, four times the area. The same promises as Storgatan's
// grid, checked on the big one: it loads, every junction is reachable and fair, lessons vary across the town, a
// polite driver passes every planned lesson, other road users never drive into each other, and one simulated
// second still costs well under a real one.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void HelaStanCountryRoad(Track hs)
        {
            // The country road all the way round: 70 everywhere along it, also where it crosses a town street (whose
            // 40 stops short of the crossing), and drawn as a country road.
            var rural = hs.Carriageways.FindAll(c => c.Rural);
            bool all70 = true; string where = "";
            foreach (var c in rural)
                for (double s = 0; s <= c.Line.Length; s += 5)
                {
                    var p = c.Line.PointAt(s); double k, tol;
                    // Its own lanes run 2.25 m either side of the centre line; check both.
                    foreach (var off in new[] { -2.25, 2.25 })
                    {
                        var q = c.Line.PointAt(Math.Min(c.Line.Length, s + 0.5)); var d = q - p; double l = d.Length; if (l < 1e-9) continue;
                        var at = p + new Vec2(-d.Y / l, d.X / l) * off;
                        bool inRound = hs.Network.Junctions.Exists(j => j.Kind == "roundabout" && hs.Zones[j.AtZone].Contains(at));
                        if (inRound) continue;
                        if (!hs.SpeedLimitAt(at, out k, out tol) || k != 70) { all70 = false; if (where == "") where = " - " + k + " at (" + at.X.ToString("0") + "," + at.Y.ToString("0") + ")"; }
                    }
                }
            int corners = hs.Network.Junctions.FindAll(j => j.Id.StartsWith("m") && j.Kind == "roundabout").Count;
            Ok(rural.Count >= 4 && corners == 4, "country road: round the town, " + rural.Count + " stretches, a roundabout at each of the 4 corners (where a motorway can join)");
            Ok(all70, "country road: 70 all the way along, also where it crosses a town street" + where);
            var a30s = hs.Signs.FindAll(x => x.Type == "a30");
            Ok(a30s.Count == 8 && a30s.TrueForAll(x => x.DistanceM >= 150 && x.FactId == "rf.trafikregler.vagmarken.a30-cirkulationsplats"),
               "country road: an A30 roundabout warning with a T2 distance plate before each corner roundabout (" + a30s.Count + ")");
            Ok(hs.Signs.FindAll(x => x.Type == "c31" && x.Kmh == 70).Count >= 12 && hs.Signs.FindAll(x => x.Type == "c31" && x.Kmh == 40).Count >= 12,
               "country road: signed 70 out onto it and 40 back into town at every crossing");
        }

        static void HelaStanFlows(Track hs)
        {
            // Nobody inside a roundabout gives way to a car waiting to enter it: that locked two of them up for good
            // after about five minutes (found on Kirill's PC, 2026-12-22). A give-way point may lie on a ring only as
            // the entry (it gives way to the ring, or to the learner on it).
            string inRing = "";
            foreach (var n in hs.Npcs)
                foreach (var y in n.Yields)
                    foreach (var j in hs.Network.Junctions)
                        if (j.Kind == "roundabout" && hs.Zones.ContainsKey(j.AtZone) && Vec2.Distance(hs.Zones[j.AtZone].Mid, y.At) < 14 && y.To != "ego" && !y.To.EndsWith("_ring"))
                            inRing = " - " + n.Id + " to " + y.To + " in " + j.Id;
            Ok(inRing == "", "hela stan: no one gives way inside a roundabout to a car waiting to enter it" + inRing);

            // And the whole town still flows after seven minutes: no car stands still for two minutes.
            var s = new Simulation(hs, 7919u) { StopAtEndZone = false }; s.Ego.Pos = new Vec2(5000, 5000);
            var since = new double[s.Npcs.Length]; double longest = 0; string who = "";
            while (s.Time < 420)
            {
                double before = s.Time;
                s.Step(new VehicleInput(0, 1, 0));
                if (s.Time == before) break;
                for (int i = 0; i < since.Length; i++)
                {
                    if (!s.Npcs[i].Active || s.Npcs[i].Speed > 0.1) since[i] = s.Time;
                    else if (s.Time - since[i] > longest) { longest = s.Time - since[i]; who = s.Npcs[i].Id + " at t=" + s.Time.ToString("0"); }
                }
            }
            Ok(s.Time > 419 && longest < 120, "hela stan: traffic still flows after seven minutes, longest standstill " + longest.ToString("0") + " s (" + who + ")");

            // The quick lane lookups give exactly what measuring every segment gives.
            var rng = new Rng(5u); bool same = true, straight = true;
            foreach (var lane in hs.Lanes.Values)
            {
                if (lane.IsRing) continue;
                for (int k = 0; k < 12; k++)
                {
                    var at = lane.PointAt(rng.Next() * lane.Length) + new Vec2((rng.Next() - 0.5) * 200, (rng.Next() - 0.5) * 200);
                    double best = double.MaxValue, along = 0, cum = 0;
                    for (int i = 1; i < lane.Points.Length; i++)
                    {
                        Vec2 a = lane.Points[i - 1], ab = lane.Points[i] - a; double l2 = ab.X * ab.X + ab.Y * ab.Y;
                        double f = l2 <= 0 ? 0 : Math.Max(0, Math.Min(1, ((at.X - a.X) * ab.X + (at.Y - a.Y) * ab.Y) / l2));
                        double d = Vec2.Distance(at, a + ab * f);
                        if (d < best) { best = d; along = cum + f * Math.Sqrt(l2); }
                        cum += Math.Sqrt(l2);
                    }
                    if (Math.Abs(lane.ProjectS(at) - along) > 1e-6) same = false;
                    double s0 = rng.Next() * Math.Max(0, lane.Length - 40);
                    if (lane.StraightFor(s0, 36) && lane.Length > s0 + 36)
                    {
                        Vec2 p0 = lane.PointAt(s0), p1 = lane.PointAt(s0 + 36);
                        if (Vec2.Distance(lane.PointAt(s0 + 18), (p0 + p1) * 0.5) > 1e-3) straight = false;
                    }
                }
            }
            Ok(same, "hela stan: nearest point on a lane is the same as measuring every segment");
            Ok(straight, "hela stan: a stretch called straight is straight");
        }

        static void HelaStanPeople(Track hs)
        {
            // People waiting at a zebra stroll along the pavement and come back; nobody stands at the kerb longer than
            // the moment (KerbS) before stepping out (Kirill, 2026-12-14: standing there "skapar oro").
            int strollers = 0; string standing = "";
            foreach (var p in hs.Pedestrians)
            {
                if (!p.StrollA.HasValue && !p.StrollB.HasValue) continue;
                strollers++;
                for (double t = 0; t < 400 && standing == ""; t += 0.25)
                {
                    var st = Simulation.PedestrianAt(p, t);
                    if (st.Active) continue;
                    bool atA = Vec2.Distance(st.Pos, p.A) < 0.01 && p.StrollA.HasValue, atB = Vec2.Distance(st.Pos, p.B) < 0.01 && p.StrollB.HasValue;
                    if ((atA || atB) && !Simulation.PedestrianAt(p, t + PedestrianSpec.KerbS + 0.05).Active && !Simulation.PedestrianAt(p, t - 0.3).Active)
                        standing = " - " + p.Id + " at t=" + t;
                }
            }
            Ok(strollers >= 40 && standing == "", "people: " + strollers + " people at zebras stroll while they wait and stand at the kerb only the second before crossing" + standing);
            // Strolls and pavement walks stay off every road.
            string onRoad = "";
            foreach (var p in hs.Pedestrians)
            {
                var pts = new List<Vec2>();
                if (p.StrollA.HasValue) pts.Add(p.StrollA.Value); if (p.StrollB.HasValue) pts.Add(p.StrollB.Value);
                if (p.Id.StartsWith("walk_")) { pts.Add(p.A); pts.Add(p.B); pts.Add((p.A + p.B) * 0.5); }
                foreach (var q in pts)
                    foreach (var c in hs.Carriageways)
                    {
                        double d = Vec2.Distance(q, c.Line.PointAt(c.Line.ProjectS(q)));
                        if (c.Line.IsRing) d = Math.Abs(Vec2.Distance(q, c.Line.Center) - c.Line.Radius);
                        if (d < c.Width / 2 + 0.5 && onRoad == "") onRoad = " - " + p.Id + " at (" + q.X.ToString("0.0") + "," + q.Y.ToString("0.0") + ") on " + c.Id;
                    }
            }
            Ok(onRoad == "", "people: strolls and pavement walks stay on the pavement, off every road" + onRoad);
            int walkers = hs.Pedestrians.FindAll(p => p.Id.StartsWith("walk_") || p.Loop != null).Count;
            Ok(walkers >= 2000, "people: " + walkers + " people walking the pavements");
        }

        static void RouteOutlines(Track hs)
        {
            // The minimap's route: from where the learner starts, along the planned way, through every junction the
            // instructor will name, to the finish.
            var opts = new PlanOptions { MinJunctions = 5, Junctions = 9, AvoidEarlyDeadEnds = true };
            string bad = "";
            for (uint sd = 1; sd <= 30 && bad == ""; sd++)
            {
                var plan = RoutePlanner.Plan(hs, sd, opts);
                var line = RouteOutline.Of(hs, plan);
                var fin = plan.Steps[plan.Steps.Count - 1];
                bool starts = line.Count > 2 && Vec2.Distance(line[0], hs.EgoPos) < 1e-9;
                bool ends = hs.Zones[fin.TargetZone].Contains(line[line.Count - 1]);
                bool throughAll = true;
                foreach (var st in plan.Steps)
                {
                    if (st.Id == "finish") continue;
                    Junction jn = hs.Network.Junctions.Find(j => j.Moves.Exists(m => m.Zone == st.TargetZone));
                    if (jn == null || !line.Exists(q => Vec2.Distance(q, hs.Zones[jn.AtZone].Mid) < 1e-6)) throughAll = false;
                }
                double gap = 0; for (int k = 1; k < line.Count; k++) gap = Math.Max(gap, Vec2.Distance(line[k - 1], line[k]));
                if (!(starts && ends && throughAll && gap < 60)) bad = " - seed " + sd + ": starts " + starts + ", ends " + ends + ", through every junction " + throughAll + ", longest step " + gap.ToString("0") + " m";
            }
            Ok(bad == "", "minimap: the drawn route starts at the car, passes every junction the instructor will name and ends in the finish zone (30 plans)" + bad);
        }

        static void HelaStanBusyAllDrive(Track hs)
        {
            // Denser, varied traffic that stays (Kirill, 2026-12-21: "a lot more populated and more realistic").
            int vans = hs.Npcs.FindAll(x => x.Kind == "van").Count, lorries = hs.Npcs.FindAll(x => x.Kind == "lorry").Count;
            Ok(hs.Npcs.Count >= 500 && vans >= 40 && lorries >= 8, "hela stan: " + hs.Npcs.Count + " road users - " + vans + " vans, " + lorries + " lorries, the rest cars and buses");
            Ok(hs.Npcs.TrueForAll(x => x.MarginKmh >= 0) && hs.Npcs.ConvertAll(x => x.MarginKmh).FindAll(m => m != 2).Count > 100, "hela stan: drivers differ in how far under the limit they keep, none over it");
            // Before respawning, the town emptied once the last timetabled car (t = 300 s) had driven out; a lesson can
            // run 1200 s. Leave the learner parked at the start and count who is driving, early and late.
            var s = new Simulation(hs, 7); var idle = new VehicleInput();
            int early = 0, late = 0, lateMin = int.MaxValue; double nearEgo = double.MaxValue; var wasOn = new bool[hs.Npcs.Count];
            while (s.Time < 720)
            {
                s.Step(idle);
                if (s.Tick % 25 != 0) continue;
                int active = 0;
                for (int k = 0; k < s.Npcs.Length; k++)
                {
                    if (s.Npcs[k].Active) active++;
                    // A car that just appeared, other than at the very start: never right next to the learner.
                    if (s.Npcs[k].Active && !wasOn[k] && s.Time > 1) nearEgo = Math.Min(nearEgo, Vec2.Distance(s.Npcs[k].Pos, s.Ego.Pos));
                    wasOn[k] = s.Npcs[k].Active;
                }
                if (early == 0 && s.Time >= 300) early = active;
                if (s.Time >= 600) { late = Math.Max(late, active); lateMin = Math.Min(lateMin, active); }
            }
            Console.WriteLine("  hela stan, learner parked: " + early + " road users driving at 300 s, " + lateMin + "-" + late + " between 600 and 720 s; a returning car appeared " + nearEgo.ToString("0") + " m from the learner at the closest");
            Ok(early >= 250 && lateMin >= 0.8 * early, "hela stan: still busy late in a long drive - " + early + " driving at 300 s, " + lateMin + "-" + late + " between 600 and 720 s");
            // Runs differ (Kirill, 2026-12-22: "more active ... almost like a free will"): two seeds put the town's
            // drivers and people in different places 40 s in; the same seed puts them in the same places.
            Func<uint, string> snapshot = seed =>
            {
                var r = new Simulation(hs, seed);
                while (r.Time < 40) r.Step(idle);
                var sb = new System.Text.StringBuilder();
                foreach (var x in r.Npcs) sb.Append(x.Active ? x.Pos.X.ToString("0") + "," + x.Pos.Y.ToString("0") + ";" : "-;");
                foreach (var x in r.Pedestrians) sb.Append(x.Pos.X.ToString("0") + "," + x.Pos.Y.ToString("0") + ";");
                return sb.ToString();
            };
            string a1 = snapshot(11), a2 = snapshot(11), b1 = snapshot(12);
            Ok(a1 == a2 && a1 != b1, "hela stan: every run is a different town to drive through, and a run replays exactly from its seed");
            Ok(hs.Npcs.FindAll(x => x.FollowS != 2.0).Count > 300 && hs.Pedestrians.TrueForAll(x => x.Vary), "hela stan: drivers keep their own gaps and pace; people start somewhere different each run");
            Ok(nearEgo > 20, "hela stan: a car coming back never appears next to the learner (closest " + nearEgo.ToString("0") + " m)");
        }

        static void HelaStan(string root)
        {
            string path = Path.Combine(root, "packages/sim-contracts/tracks/track.town.helastan.001.json");
            var hs = TrackLoader.Parse(File.ReadAllText(path));
            var sg = TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.storgatan.001.json")));

            // Size: really bigger. Extent of every carriageway, and the counts.
            double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue;
            Action<Track, Action<double, double>> each = (t, f) => { foreach (var l in t.Lanes.Values) for (double s = 0; s <= l.Length; s += 20) { var p = l.PointAt(s); f(p.X, p.Y); } };
            each(hs, (x, y) => { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); });
            double area = (x1 - x0) * (y1 - y0);
            double sx0 = double.MaxValue, sx1 = double.MinValue, sy0 = double.MaxValue, sy1 = double.MinValue;
            each(sg, (x, y) => { sx0 = Math.Min(sx0, x); sx1 = Math.Max(sx1, x); sy0 = Math.Min(sy0, y); sy1 = Math.Max(sy1, y); });
            double sgArea = (sx1 - sx0) * (sy1 - sy0);
            Ok(area >= 3.5 * sgArea, "hela stan: at least 3.5 times Storgatan's area (" + ((x1 - x0) / 1000).ToString("0.00") + " x " + ((y1 - y0) / 1000).ToString("0.00") + " km, " + (area / sgArea).ToString("0.0") + "x)");
            int rbt = hs.Network.Junctions.FindAll(x => x.Kind == "roundabout").Count;
            Ok(hs.Network.Junctions.Count >= 150 && rbt == 10 && hs.Signals.Count == 28, "hela stan: " + hs.Network.Junctions.Count + " junctions, " + rbt + " roundabouts, " + hs.Signals.Count / 4 + " sets of lights");
            Ok(hs.Npcs.Count >= 300 && hs.Pedestrians.Count >= 300 && hs.Crossings.Count >= 35, "hela stan: busy - " + hs.Npcs.Count + " road users, " + hs.Pedestrians.Count + " people, " + hs.Crossings.Count + " zebras");
            Ok(hs.Npcs.FindAll(x => x.Kind == "bus").Count == 6 && hs.Npcs.TrueForAll(x => x.Kind == "bus" || x.Stops.Count == 0), "hela stan: two bus lines, three buses each");
            HelaStanBusyAllDrive(hs);
            bool limits = hs.Rules.TrueForAll(r => r.Type != "max_speed" || r.Kmh == 40 || r.Kmh == 30 || r.Kmh == 70);
            Ok(limits && hs.Signs.Exists(x => x.Type == "c31" && x.Kmh == 30) && hs.Bumps.Count >= 13, "hela stan: 40 in town, 30 on the residential streets, signed, with bumps (" + hs.Bumps.Count + ")");
            HelaStanCountryRoad(hs);
            HelaStanFlows(hs);
            HelaStanPeople(hs);
            // Storgatan's centre is still where it was: the same light at J1, the same roundabouts.
            Ok(hs.Signals.Exists(x => x.Id == "sig_j1_e" && Math.Abs(x.Pos.X - sg.Signals.Find(y => y.Id == "sig_j1_e").Pos.X) < 1e-9)
               && hs.Network.Junctions.Exists(x => x.Id == "r1") && hs.Network.Junctions.Exists(x => x.Id == "r2"), "hela stan: Storgatan's centre is inside it, unchanged (J1's lights, R1, R2)");

            // The speedometer's limit: what the rules say, where they say it - lowest wins, nothing where nothing applies.
            {
                double k, tol;
                Ok(sg.SpeedLimitAt(new Vec2(-395, -2.25), out k, out tol) && k == 40 && tol == 3, "speed limit: 40 on Storgatan where the lesson starts, tolerance 3");
                Ok(sg.SpeedLimitAt(new Vec2(62.25, 80), out k, out tol) && k == 30, "speed limit: 30 on the school street");
                Ok(!sg.SpeedLimitAt(new Vec2(0, 1000), out k, out tol) && k == 0, "speed limit: none off the streets - nothing is shown rather than a guess");
                // At a junction where a 40 street meets a 30 street's zone the lower one is the one in force.
                var both = sg.Rules.FindAll(r => r.Type == "max_speed" && sg.Zones[r.Zone].Contains(new Vec2(-200, 80)));
                Ok(both.Count >= 1 && sg.SpeedLimitAt(new Vec2(-200, 80), out k, out tol) && k == both.ConvertAll(r => r.Kmh).Find(x => x == 30), "speed limit: on Lindvägen, 30");
                Ok(hs.SpeedLimitAt(new Vec2(-895, -2.25), out k, out tol) && k == 40 && hs.SpeedLimitAt(new Vec2(-660, 240), out k, out tol) && k == 30, "speed limit: hela stan, 40 at the start, 30 on Rosengatan");
            }

            // Lessons vary across the whole town.
            var routes = new HashSet<string>(); var used = new HashSet<string>(); var ends = new HashSet<string>();
            // Longer lessons than Storgatan's 3-5 decisions: with 5-9 a lesson reaches over a kilometre into town and
            // most of its junctions get used; with 3-5 it never leaves the west end. The scene builder uses the same.
            var opts = new PlanOptions { MinJunctions = 5, Junctions = 9, AvoidEarlyDeadEnds = true };
            for (uint sd = 1; sd <= 200; sd++)
            {
                var plan = RoutePlanner.Plan(hs, sd * 2654435761u, opts);
                routes.Add(string.Join(">", plan.Steps.ConvertAll(x => x.TargetZone)));
                foreach (var x in plan.Steps) if (x.TargetZone.Contains("_to_")) used.Add(x.TargetZone.Substring(0, x.TargetZone.IndexOf("_to_")));
                ends.Add(plan.Steps[plan.Steps.Count - 1].TargetZone);
            }
            Ok(routes.Count >= 150 && used.Count >= 40 && ends.Count >= 40, "hela stan: lessons vary - " + routes.Count + " routes in 200, " + used.Count + " junctions used, " + ends.Count + " places to stop");
            Ok(LessonText.VoiceProblems(hs, RoutePlanner.Plan(hs, 1, opts)).Count == 0, "hela stan: lessons only ask for lines with clips");
            RouteOutlines(hs);

            // A polite driver passes every planned lesson; other road users never touch. Timed, for phones.
            int drives = 0, passes = 0; var fails = new List<string>();
            double npcGap = double.MaxValue; string gapAt = ""; long steps = 0; var watch = new Stopwatch();
            int maxActive = 0; double fastest = 0; string overLimit = "";
            for (uint sd = 1; sd <= 12; sd++)   // 12, not Storgatan's 30: a lesson here is longer, and CI time is shared
            {
                var plan = RoutePlanner.Plan(hs, sd, opts);
                var s = new Simulation(hs, 1); var run = new LessonRun(plan, s); run.Observe();
                var npath = Bots.NetworkPath(hs, plan);
                double doneAt = double.MaxValue;
                watch.Start();
                Bots.Polite(s, npath, x =>
                {
                    steps++;
                    if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; }
                    if (x.Tick % 5 != 0) return;
                    int active = 0;
                    for (int a = 0; a < x.Npcs.Length; a++)
                    {
                        if (!x.Npcs[a].Active) continue;
                        active++;
                        for (int b = a + 1; b < x.Npcs.Length; b++)
                        {
                            if (!x.Npcs[b].Active || x.NpcSpecOf(a).Lane == x.NpcSpecOf(b).Lane) continue;
                            double d = Vec2.Distance(x.Npcs[a].Pos, x.Npcs[b].Pos);
                            if (d < npcGap) { npcGap = d; gapAt = hs.Npcs[a].Id + "/" + hs.Npcs[b].Id + "@" + x.Time.ToString("0.0") + " (" + x.Npcs[a].Pos.X.ToString("0") + "," + x.Npcs[a].Pos.Y.ToString("0") + ") seed " + sd; }
                        }
                    }
                    maxActive = Math.Max(maxActive, active);
                    if (x.Tick % 25 == 0)
                        for (int a = 0; a < x.Npcs.Length; a++)
                        {
                            if (!x.Npcs[a].Active || !hs.Npcs[a].FollowLimits) continue;
                            fastest = Math.Max(fastest, x.Npcs[a].Speed);
                            double lk, lt;
                            if (overLimit == "" && hs.SpeedLimitAt(x.Npcs[a].Pos, out lk, out lt) && x.Npcs[a].Speed * 3.6 > lk + 0.5)
                                overLimit = " | " + hs.Npcs[a].Id + " at " + (x.Npcs[a].Speed * 3.6).ToString("0.0") + " in " + lk + " (" + x.Npcs[a].Pos.X.ToString("0") + "," + x.Npcs[a].Pos.Y.ToString("0") + ")";
                        }
                }, 45000, plan.Steps[plan.Steps.Count - 1].TargetZone, npath.LastLeg, x => run.Done && x.Time > doneAt + 5);   // the lesson is over: stop, as a learner would, rather than park in the lane for minutes
                watch.Stop();
                drives++;
                if (run.Passed && run.RouteLost == 0 && run.RulesLost == 0) passes++;
                else fails.Add(sd + ":" + string.Join(">", plan.Steps.ConvertAll(x => x.TargetZone)) + " score " + run.Score + " t=" + s.Time.ToString("0") + " at " + s.Ego.Pos.X.ToString("0.0") + "," + s.Ego.Pos.Y.ToString("0.0") + " ["
                    + string.Join(",", run.Events.FindAll(e => e.Kind == LessonEventKind.RuleFault || e.Kind == LessonEventKind.StepMissed).ConvertAll(e => e.Kind + ":" + (e.RuleId ?? e.StepId))) + "]");
            }
            Ok(passes == drives, "hela stan: a polite driver passes every planned lesson (" + passes + "/" + drives + ") " + string.Join(" | ", fails));
            Ok(fastest > 60 / 3.6 && overLimit == "", "hela stan: other drivers keep to the signs - up to " + (fastest * 3.6).ToString("0") + " km/h on the country road, never over a limit" + overLimit);
            Ok(npcGap > Simulation.CollisionDist, "hela stan: no two other road users ever drive into each other (closest " + npcGap.ToString("0.0") + " m, " + gapAt + ")");
            double msPerSimSecond = watch.Elapsed.TotalMilliseconds / Math.Max(1, steps) * (1 / Simulation.Dt);
            Console.WriteLine("  hela stan: " + steps + " steps, " + msPerSimSecond.ToString("0.0") + " ms of CPU per simulated second on this machine (budget 1000), up to " + maxActive + " road users driving at once");
            Ok(msPerSimSecond < 250, "hela stan: one simulated second costs under a quarter of a real one here (" + msPerSimSecond.ToString("0.0") + " ms), leaving room for a phone");
        }
    }
}
