// Scripted drivers used by the tests: pure pursuit steering + simple speed control.
using System;
using System.Collections.Generic;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static class Bots
    {
        /// <summary>Approach lane, around the ring from the entry (180 deg) to the exit (360 deg), then the exit lane.</summary>
        public static List<Vec2> RoundaboutPath(Track t)
        {
            var path = new List<Vec2>(t.Lanes["approach"].Points);
            var ring = t.Lanes["ring"];
            for (int deg = 195; deg <= 360; deg += 15) path.Add(ring.PointAt(deg * Math.PI / 180.0 * ring.Radius));
            path.AddRange(t.Lanes["exit_east"].Points);
            return path;
        }

        /// <summary>Approach, round the ring to the given exit (90 degrees per exit, counter-clockwise from the entry
        /// at 180), then out along that exit's lane.</summary>
        public static List<Vec2> ExitPath(Track t, int exit, string exitLane)
        {
            var path = new List<Vec2>(t.Lanes["approach"].Points);
            var ring = t.Lanes["ring"];
            for (int deg = 195; deg <= 180 + 90 * exit; deg += 15) path.Add(ring.PointAt(deg * Math.PI / 180.0 * ring.Radius));
            path.AddRange(t.Lanes[exitLane].Points);
            return path;
        }

        static double Wrap(double a) { while (a > Math.PI) a -= 2 * Math.PI; while (a < -Math.PI) a += 2 * Math.PI; return a; }

        /// <summary>Pure pursuit with monotonic progress: aim at the first waypoint at least `lookahead` metres
        /// ahead, never at one already passed (aiming behind turns the car around - it did, during development).</summary>
        public sealed class Follower
        {
            readonly List<Vec2> path; readonly double lookahead; int progress;
            public int Progress { get { return progress; } }
            public Follower(List<Vec2> p, double lookaheadM) { path = p; lookahead = lookaheadM; }

            public double Steer(Simulation sim)
            {
                int near = progress; double best = double.MaxValue;
                for (int i = progress; i < path.Count; i++) { double d = Vec2.Distance(sim.Ego.Pos, path[i]); if (d < best) { best = d; near = i; } }
                progress = near;
                int tgt = near;
                while (tgt < path.Count - 1 && Vec2.Distance(sim.Ego.Pos, path[tgt]) < lookahead) tgt++;
                if (tgt == near && near < path.Count - 1) tgt = near + 1;        // the nearest point is behind us
                Vec2 to = path[tgt] - sim.Ego.Pos;
                double err = Wrap(Math.Atan2(to.Y, to.X) - sim.Ego.Heading);
                return Math.Max(-1, Math.Min(1, 2.0 * err));
            }
        }

        public static VehicleInput Speed(double v, double target)
        {
            double e = target - v;
            return e >= 0 ? new VehicleInput(Math.Min(1, 0.6 * e), 0, 0) : new VehicleInput(0, Math.Min(1, -0.6 * e), 0);
        }

        /// <summary>Drives the whole path at a constant target speed, never looking at other traffic.</summary>
        public static Simulation Run(Track t, uint seed, double targetKmh, int maxTicks = 5000, Action<Simulation> onTick = null)
        {
            var sim = new Simulation(t, seed); var f = new Follower(RoundaboutPath(t), 8);
            while (!sim.Done && sim.Tick < maxTicks)
            {
                var c = Speed(sim.Ego.Speed, targetKmh / 3.6);
                sim.Step(new VehicleInput(c.Throttle, c.Brake, f.Steer(sim)));
                if (onTick != null) onTick(sim);
            }
            return sim;
        }

        /// <summary>Slows to a stop at the yield line, waits until the ring is clear (no one within 5 s of the conflict point), then goes.</summary>
        public static Simulation Careful(Track t, uint seed, double yieldLineX = -19.0, int maxTicks = 5000, Action<Simulation> onTick = null, List<Vec2> path = null, double ringKmh = 25)
        {
            var sim = new Simulation(t, seed); var f = new Follower(path ?? RoundaboutPath(t), 8);
            var ring = t.Lanes["ring"]; double sCp = ring.ProjectS(t.ConflictPoints["entry_conflict"]);
            bool go = false;
            while (!sim.Done && sim.Tick < maxTicks)
            {
                double v = sim.Ego.Speed, target = 30 / 3.6;
                double toLine = yieldLineX - sim.Ego.Pos.X;
                if (!go && toLine > -0.5)
                {
                    target = Math.Min(target, Math.Sqrt(Math.Max(0, 2 * 1.8 * Math.Max(0, toLine))));
                    bool clear = true;
                    foreach (var n in sim.Npcs)
                    {
                        if (!n.Active) continue;
                        double ahead = ((sCp - n.S) % ring.Length + ring.Length) % ring.Length;
                        if (ahead / Math.Max(n.Speed, 0.1) < 5.0) clear = false;
                    }
                    if (clear && toLine < 12) go = true;
                    if (!go && toLine < 1.0) target = 0;
                }
                if (go) target = ringKmh / 3.6;
                var c = Speed(v, target);
                if (!go && target == 0) c = new VehicleInput(0, 0.5, 0);
                sim.Step(new VehicleInput(c.Throttle, c.Brake, f.Steer(sim)));
                if (onTick != null) onTick(sim);
            }
            return sim;
        }
    
        /// <summary>A path with a target speed per point, densified to one point every 2 m.</summary>
        public sealed class RoutePath
        {
            public readonly List<Vec2> Points = new List<Vec2>(); public readonly List<double> Kmh = new List<double>();
            public RoutePath To(Vec2 p, double kmh)
            {
                if (Points.Count > 0)
                {
                    Vec2 a = Points[Points.Count - 1]; double d = Vec2.Distance(a, p); int n = (int)Math.Ceiling(d / 2.0);
                    for (int i = 1; i < n; i++) { Points.Add(a + (p - a) * ((double)i / n)); Kmh.Add(kmh); }
                }
                Points.Add(p); Kmh.Add(kmh); return this;
            }
            public RoutePath Arc(Vec2 centre, double r, double fromDeg, double toDeg, double kmh)
            {
                int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(toDeg - fromDeg) / 10.0));
                for (int i = 0; i <= n; i++)
                {
                    double a = (fromDeg + (toDeg - fromDeg) * i / n) * Math.PI / 180.0;
                    To(new Vec2(centre.X + r * Math.Cos(a), centre.Y + r * Math.Sin(a)), kmh);
                }
                return this;
            }
        }

        /// <summary>A driver who follows the path at its target speeds, slows ahead of tighter bits, and at every
        /// must_yield zone the path runs through stops short until the road user it must yield to is well clear.
        /// It knows the rules the track lists and nothing else - which is the point.</summary>
        public static void Polite(Simulation sim, RoutePath path, Action<Simulation> onTick, int maxTicks = 9000, string stopZone = null)
        {
            var f = new Follower(path.Points, 6);
            var yields = new List<RuleSpec>(); var cleared = new HashSet<string>();
            var stops = new List<RuleSpec>(); var stopped = new HashSet<string>();
            var crossings = new List<RuleSpec>(); var crossed = new HashSet<string>();
            var signals = new List<RuleSpec>(); var passed = new HashSet<string>();
            foreach (var r in sim.Track.Rules)
            {
                if (r.Type == "must_stop")
                {
                    var sz = sim.Track.Zones[r.Zone];
                    foreach (var p in path.Points) if (sz.DistanceTo(p) < 1.0) { stops.Add(r); break; }
                    continue;
                }
                if (r.Type == "must_stop_at_signal")
                {
                    var gz = sim.Track.Zones[r.Zone];
                    foreach (var p in path.Points) if (gz.DistanceTo(p) < 1.0) { signals.Add(r); break; }
                    continue;
                }
                if (r.Type == "must_yield_pedestrian")
                {
                    var xz = sim.Track.Zones[r.Zone];
                    foreach (var p in path.Points) if (xz.DistanceTo(p) < 1.0) { crossings.Add(r); break; }
                    continue;
                }
                if (r.Type != "must_yield") continue;
                var z = sim.Track.Zones[r.Zone];
                foreach (var p in path.Points) if (z.DistanceTo(p) < 1.0) { yields.Add(r); break; }
            }
            while (!sim.Done && sim.Tick < maxTicks)
            {
                double steer = f.Steer(sim);
                int at = f.Progress;
                double target = path.Kmh[at] / 3.6, dist = 0;
                for (int j = at + 1; j < path.Points.Count && dist < 35; j++)
                {
                    dist += Vec2.Distance(path.Points[j - 1], path.Points[j]);
                    target = Math.Min(target, Math.Sqrt(Math.Pow(path.Kmh[j] / 3.6, 2) + 2 * 1.5 * dist));
                }
                bool hold = false;
                foreach (var r in stops)
                {
                    if (stopped.Contains(r.Id)) continue;
                    var z = sim.Track.Zones[r.Zone];
                    if (z.Contains(sim.Ego.Pos))
                    {
                        hold = true;                                    // brake to a full stop inside the zone, then go
                        if (sim.Ego.Speed <= Simulation.StopSpeed) stopped.Add(r.Id);
                    }
                    else { double d = z.DistanceTo(sim.Ego.Pos); if (d < 30) target = Math.Min(target, Math.Max(1.5, Math.Sqrt(2 * 1.2 * d))); }
                }
                if (stopZone != null)
                {
                    // "Stanna vid vägkanten": brake into the zone and stay stopped.
                    var z = sim.Track.Zones[stopZone];
                    if (z.Contains(sim.Ego.Pos)) hold = true;
                    else { double d = z.DistanceTo(sim.Ego.Pos); if (d < 30) target = Math.Min(target, Math.Max(1.5, Math.Sqrt(2 * 1.2 * d))); }
                }
                foreach (var r in yields)
                {
                    if (cleared.Contains(r.Id)) continue;
                    var z = sim.Track.Zones[r.Zone];
                    if (z.Contains(sim.Ego.Pos)) { cleared.Add(r.Id); continue; }
                    double d = z.DistanceTo(sim.Ego.Pos);
                    if (d > 16 || Clear(sim, r)) continue;
                    target = Math.Min(target, Math.Sqrt(2 * 1.8 * Math.Max(0, d - 1.5)));
                    if (d < 2.0) hold = true;
                }
                foreach (var r in crossings)
                {
                    // A careful driver watches the kerb: is anyone on the crossing, or will be by the time I get there?
                    if (crossed.Contains(r.Id)) continue;
                    var z = sim.Track.Zones[r.Zone];
                    Vec2 front = sim.Ego.Pos + new Vec2(Math.Cos(sim.Ego.Heading), Math.Sin(sim.Ego.Heading)) * 3.6;
                    if (z.Contains(front)) { crossed.Add(r.Id); continue; }
                    double d = z.DistanceTo(front);
                    if (d > 30 || PedestriansClear(sim, r, d)) continue;
                    target = Math.Min(target, Math.Sqrt(2 * 1.8 * Math.Max(0, d - 1.5)));
                    if (d < 2.0) hold = true;
                }
                // Keep a safe distance to a car ahead on the same line (a careful NPC stopping at a light, say).
                for (int k = 0; k < sim.Npcs.Length; k++)
                {
                    if (!sim.Npcs[k].Active) continue;
                    Vec2 dv = sim.Npcs[k].Pos - sim.Ego.Pos;
                    double ch = Math.Cos(sim.Ego.Heading), sh = Math.Sin(sim.Ego.Heading);
                    double along = dv.X * ch + dv.Y * sh, side = Math.Abs(-dv.X * sh + dv.Y * ch);
                    if (along <= 0 || along > 40 || side > 2.2) continue;
                    double gap = along - 4.5;   // our front bumper to their rear bumper
                    target = Math.Min(target, Math.Sqrt(2 * 2.5 * Math.Max(0, gap - 2.5)));
                    if (gap < 3.0) hold = true;
                }
                foreach (var r in signals)
                {
                    // Go only if the light will be green from arrival until the car is through; otherwise stop at the line.
                    if (passed.Contains(r.Id)) continue;
                    var z = sim.Track.Zones[r.Zone];
                    Vec2 front = sim.Ego.Pos + new Vec2(Math.Cos(sim.Ego.Heading), Math.Sin(sim.Ego.Heading)) * 3.6;
                    if (z.Contains(front)) { passed.Add(r.Id); continue; }
                    double d = z.DistanceTo(front);
                    if (d > 40) continue;
                    var sig = sim.Track.Signals.Find(x => x.Id == r.Signal);
                    double v = Math.Max(sim.Ego.Speed, 3.0), arrive = sim.Time + d / v, through = arrive + 12.0 / v;
                    bool go = true;
                    for (double t = sim.Time; t <= through; t += 0.25) if (sig.At(t) != SignalLight.Green) { go = false; break; }
                    if (go) continue;
                    target = Math.Min(target, Math.Sqrt(2 * 1.8 * Math.Max(0, d - 1.0)));
                    if (d < 1.5) hold = true;
                }
                var c = hold ? new VehicleInput(0, 0.6, 0) : Speed(sim.Ego.Speed, target);
                sim.Step(new VehicleInput(c.Throttle, c.Brake, steer));
                if (onTick != null) onTick(sim);
            }
        }

        // Nobody in the walk zone from now until well after the car would have crossed it.
        static bool PedestriansClear(Simulation sim, RuleSpec r, double dist)
        {
            var walk = sim.Track.Zones[r.WalkZone];
            double v = Math.Max(sim.Ego.Speed, 2.0), until = sim.Time + (dist + 9) / v + 1.0;
            foreach (var p in sim.Track.Pedestrians)
                for (double t = sim.Time; t <= until; t += 0.25)
                {
                    var st = Simulation.PedestrianAt(p, t);
                    if (st.Active && walk.Contains(st.Pos)) return false;
                }
            return true;
        }

        static bool Clear(Simulation sim, RuleSpec r)
        {
            Vec2 cp = sim.Track.ConflictPoints[r.ConflictPoint];
            for (int i = 0; i < sim.Npcs.Length; i++)
            {
                var n = sim.Npcs[i];
                if (!n.Active) continue;
                // Cars on to_lane, and cars whose own (turning) lane still goes through the conflict point.
                var lane = sim.Track.Lanes[sim.Track.Npcs[i].Lane]; double sCp = lane.ProjectS(cp);
                if (sim.Track.Npcs[i].Lane != r.ToLane && Vec2.Distance(lane.PointAt(sCp), cp) > 2.0) continue;
                double ahead = sCp - n.S;
                if (lane.IsRing) ahead = ((ahead % lane.Length) + lane.Length) % lane.Length;
                if (ahead >= -2 && ahead / Math.Max(n.Speed, 0.1) < 5.5) return false;
            }
            return true;
        }

        /// <summary>The path a planned lesson on track.town.block.001 asks for, built from the zones its steps name.</summary>
        public static RoutePath TownPath(Lesson plan)
        {
            var p = new RoutePath().To(new Vec2(-150, 0), 40);
            int exit = 0;
            foreach (var st in plan.Steps)
            {
                switch (st.TargetZone)
                {
                    case "a_straight": p.To(new Vec2(-84, 0), 40).To(new Vec2(-12, 0), 40); break;
                    case "a_left": p.To(new Vec2(-96, 0), 15).Arc(new Vec2(-96, 9), 9, -90, 0, 15).To(new Vec2(-87, 80), 25); break;
                    case "a_right": p.To(new Vec2(-99, 0), 15).Arc(new Vec2(-99, -6), 6, 90, 0, 15).To(new Vec2(-93, -80), 25); break;
                    case "exit_s": exit = 1; goto case "ring";
                    case "exit_e": exit = 2; goto case "ring";
                    case "exit_n": exit = 3; goto case "ring";
                    case "ring":
                        for (int deg = 195; deg <= 180 + 90 * exit; deg += 15)
                            p.To(new Vec2(12 * Math.Cos(deg * Math.PI / 180), 12 * Math.Sin(deg * Math.PI / 180)), 20);
                        if (exit == 1) p.To(new Vec2(0, -80), 35);
                        else if (exit == 2) p.To(new Vec2(12, 0), 25).To(new Vec2(81, 0), 40);
                        else p.To(new Vec2(0, 80), 35);
                        break;
                    case "b_straight": p.To(new Vec2(168, 0), 40); break;
                    case "c_straight": p.To(new Vec2(186, 0), 25).To(new Vec2(250, 0), 40); break;
                    case "c_left": p.To(new Vec2(174, 0), 15).Arc(new Vec2(174, 9), 9, -90, 0, 15).To(new Vec2(183, 80), 25); break;
                    case "c_right": p.To(new Vec2(171, 0), 15).Arc(new Vec2(171, -6), 6, 90, 0, 15).To(new Vec2(177, -80), 25); break;
                    case "b_left": p.To(new Vec2(84, 0), 15).Arc(new Vec2(84, 9), 9, -90, 0, 15).To(new Vec2(93, 80), 25); break;
                    case "b_right": p.To(new Vec2(81, 0), 15).Arc(new Vec2(81, -6), 6, 90, 0, 15).To(new Vec2(87, -80), 25); break;
                }
            }
            return p;
        }

        /// <summary>The path a planned lesson on track.town.storgatan.001 asks for: right-hand lanes 1.75 m either side
        /// of each centre line, left turns swung close to the middle (TrF 3 kap. 26 §) and into the side road's right lane.</summary>
        public static RoutePath StorgatanPath(Lesson plan)
        {
            const double o = 1.75;
            var p = new RoutePath().To(new Vec2(-225, -o), 40);
            foreach (var st in plan.Steps)
            {
                double c = st.TargetZone.StartsWith("j1") ? -100 : st.TargetZone.StartsWith("j2") ? 60 : 170;
                if (st.TargetZone.EndsWith("_straight")) p.To(new Vec2(c + 20, -o), 40);
                else if (st.TargetZone.EndsWith("_left")) p.To(new Vec2(c + o - 7, -o), 15).Arc(new Vec2(c + o - 7, 7 - o), 7, -90, 0, 15).To(new Vec2(c + o, 110), 25);
                else if (st.TargetZone.EndsWith("_right")) p.To(new Vec2(c - o - 5, -o), 15).Arc(new Vec2(c - o - 5, -o - 5), 5, 90, 0, 12).To(new Vec2(c - o, -110), 25);
            }
            var last = plan.Steps[plan.Steps.Count - 1].TargetZone;
            if (last == "fin_se") p.To(new Vec2(270, -o), 35);
            return p;
        }
}
}
