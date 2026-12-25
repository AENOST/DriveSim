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
                // Only the next stretch: a route that comes back the same way later must not be mistaken for here.
                for (int i = progress; i < path.Count && i < progress + 40; i++) { double d = Vec2.Distance(sim.Ego.Pos, path[i]); if (d < best) { best = d; near = i; } }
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
            /// <summary>Index of the first point of the final leg (NetworkPath sets it).</summary>
            public int LastLeg;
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
        /// <summary>The same wish to steer, from somebody on a keyboard or the two buttons: nothing or full lock, in taps.</summary>
        public static double Keys(double wish, double now)
        {
            if (now != 0 && wish * now > 0.05) return now;      // down until the car points right
            return Math.Abs(wish) > 0.15 ? Math.Sign(wish) : 0;
        }

        public static void Polite(Simulation sim, RoutePath path, Action<Simulation> onTick, int maxTicks = 9000, string stopZone = null, int stopFromPoint = 0, Func<Simulation, bool> until = null, bool keys = false, Func<double, Indicator> signal = null)
        {
            var f = new Follower(path.Points, 6); double key = 0;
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
                    if (Applies(sim.Track.Zones[r.Zone], r, path.Points)) signals.Add(r);
                    continue;
                }
                if (r.Type == "must_yield_pedestrian")
                {
                    var xz = sim.Track.Zones[r.Zone];
                    foreach (var p in path.Points) if (xz.DistanceTo(p) < 1.0) { crossings.Add(r); break; }
                    continue;
                }
                if (r.Type != "must_yield") continue;
                if (Applies(sim.Track.Zones[r.Zone], r, path.Points)) yields.Add(r);
            }
            // A long route can come back through a junction it has already driven (round a block and back through
            // the same lights). What was settled there - a light passed, a give-way cleared - is forgotten once the
            // car is well away, so the second visit is judged afresh (2026-12-13; Storgatan's short lessons never
            // came back, the whole town's do).
            Action<HashSet<string>, List<RuleSpec>> forgetFar = (done, list) =>
            {
                if (done.Count == 0) return;
                foreach (var r in list) if (done.Contains(r.Id) && sim.Track.Zones[r.Zone].DistanceTo(sim.Ego.Pos) > 50) done.Remove(r.Id);
            };
            while (!sim.Done && sim.Tick < maxTicks && (until == null || !until(sim)))
            {
                if (sim.Tick % 25 == 0) { forgetFar(cleared, yields); forgetFar(passed, signals); forgetFar(crossed, crossings); forgetFar(stopped, stops); }
                double steer = f.Steer(sim);
                if (keys) steer = key = Keys(steer, key);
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
                // Only from stopFromPoint on: a route can pass its finish road earlier (round a block and back).
                if (stopZone != null && f.Progress >= stopFromPoint)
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
                    // The light of another way into this junction, on a route that comes through it twice: not mine now.
                    var z = sim.Track.Zones[r.Zone];
                    if (!double.IsNaN(r.HeadingDeg) && z.DistanceTo(sim.Ego.Pos) < 45 && !Applies(z, r, Ahead(path, at, 60))) continue;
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
                sim.Step(new VehicleInput(c.Throttle, c.Brake, steer) { Signal = signal != null ? signal(steer) : Indicator.Off });
                if (onTick != null) onTick(sim);
            }
        }

        /// <summary>The path from here on, this many metres of it.</summary>
        static List<Vec2> Ahead(RoutePath path, int at, double metres)
        {
            var pts = new List<Vec2>();
            for (int j = Math.Max(0, at - 1); j < path.Points.Count && metres > 0; j++) { pts.Add(path.Points[j]); if (j > 0) metres -= Vec2.Distance(path.Points[j - 1], path.Points[j]); }
            return pts;
        }

        /// <summary>Does the path run through the rule's zone - and, for a rule with a heading, while pointing that
        /// rule's way? (The sim judges such a rule only then; a driver crossing the junction another way ignores it.)</summary>
        static bool Applies(Zone z, RuleSpec r, List<Vec2> pts)
        {
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                if (z.DistanceTo(pts[i]) >= 1.0) continue;
                if (double.IsNaN(r.HeadingDeg)) return true;
                Vec2 d = pts[i + 1] - pts[i];
                double h = Math.Atan2(d.Y, d.X) * 180 / Math.PI - r.HeadingDeg;
                h = ((h % 360) + 540) % 360 - 180;
                if (Math.Abs(h) <= r.HeadingTolDeg) return true;
            }
            return false;
        }

        // Nobody in the walk zone from now until well after the car would have crossed it.
        static bool PedestriansClear(Simulation sim, RuleSpec r, double dist)
        {
            var walk = sim.Track.Zones[r.WalkZone];
            double v = Math.Max(sim.Ego.Speed, 2.0), until = sim.Time + (dist + 9) / v + 1.0;
            for (int i = 0; i < sim.Track.Pedestrians.Count; i++)
                for (double t = sim.Time; t <= until; t += 0.25)
                {
                    var st = sim.PedestrianAt(i, t);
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
                var lane = sim.Track.Lanes[sim.NpcSpecOf(i).Lane]; double sCp = lane.ProjectS(cp);
                if (sim.NpcSpecOf(i).Lane != r.ToLane && Vec2.Distance(lane.PointAt(sCp), cp) > 2.0) continue;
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

        /// <summary>The path a planned lesson asks for on a grid of straight two-way streets (track.town.storgatan.001):
        /// along each road's lane, rounding each corner with a 5.5 m (right) or 7 m (left) arc, at a little under
        /// the street's limit, and on to the middle of the finish zone.</summary>
        public static RoutePath NetworkPath(Track t, Lesson plan) { return RoundBuses(t, StraightPath(t, plan)); }

        /// <summary>The same way, but round the buses that stand beside it, as the lanes go.</summary>
        static RoutePath RoundBuses(Track t, RoutePath p)
        {
            if (t.Buses == null) return p;
            for (int i = 0; i < p.Points.Count; i++)
            {
                Vec2 d = p.Points[Math.Min(i + 1, p.Points.Count - 1)] - p.Points[Math.Max(0, i - 1)]; if (d.Length < 1e-9) continue;
                p.Points[i] = StandingBuses.Round(t, p.Points[i], d * (1 / d.Length));
            }
            return p;
        }

        static RoutePath StraightPath(Track t, Lesson plan)
        {
            var p = new RoutePath();
            string road = plan.StartRoad ?? t.Network.StartRoad;
            Func<string, Lane> laneOf = r => t.Lanes[t.Network.Roads[r].Lane];
            Func<Lane, double> kmh = l => (l.SpeedLimitKmh > 0 ? l.SpeedLimitKmh : 40) - 4;
            Vec2 at = plan.StartPos ?? t.EgoPos; p.To(at, kmh(laneOf(road)));
            foreach (var st in plan.Steps)
            {
                if (st.Id == "finish") break;
                Move mv = null;
                foreach (var kv in t.Network.MovesFrom(road)) if (kv.Value.Zone == st.TargetZone) mv = kv.Value;
                if (mv == null) throw new InvalidOperationException("no move into " + st.TargetZone + " from " + road);
                Lane a = laneOf(road), b = laneOf(mv.To);
                Vec2 da = a.PointAt(a.Length) - a.PointAt(0), db = b.PointAt(b.Length) - b.PointAt(0);
                da = da * (1 / da.Length); db = db * (1 / db.Length);
                Junction jn = null; foreach (var jj in t.Network.Junctions) if (jj.Moves.Contains(mv)) jn = jj;
                if (jn != null && jn.Kind == "roundabout")
                {
                    // Into the ring, counter-clockwise round to the exit, out: the same geometry the town's cars use.
                    Carriageway ring = t.Carriageways.Find(c => c.Line.IsRing && Vec2.Distance(c.Line.Center, t.Zones[jn.AtZone].Mid) < 1);
                    Vec2 c0 = ring.Line.Center; double R = ring.Line.Radius, outR = R + ring.Width / 2;
                    Func<Lane, double> off = l => { Vec2 q = l.PointAt(0), dl = l.PointAt(l.Length) - q; dl = dl * (1 / dl.Length); return (q - c0).X * dl.Y - (q - c0).Y * dl.X; };
                    double oa = off(a), ob = off(b);   // how far right of the centre each lane runs
                    Vec2 ra = new Vec2(da.Y, -da.X), rb = new Vec2(db.Y, -db.X);
                    double kk = Math.Sqrt(R * R - oa * oa), kb = Math.Sqrt(R * R - ob * ob);
                    Vec2 pin = c0 - da * kk + ra * oa, pout = c0 + db * kb + rb * ob;
                    p.To(c0 - da * (outR + 12) + ra * oa, kmh(a)).To(c0 - da * (outR + 4) + ra * oa, 18).To(pin, 15);
                    double a1 = Math.Atan2(pin.Y - c0.Y, pin.X - c0.X), a2 = Math.Atan2(pout.Y - c0.Y, pout.X - c0.X);
                    while (a2 <= a1 + 0.2) a2 += 2 * Math.PI;
                    p.Arc(c0, R, a1 * 180 / Math.PI, a2 * 180 / Math.PI, 17);
                    p.To(c0 + db * (outR + 6) + rb * ob, 20);
                    road = mv.To; continue;
                }
                double cross = da.X * db.Y - da.Y * db.X;
                if (Math.Abs(cross) > 0.5)
                {
                    // Corner = where the two lane lines meet.
                    Vec2 a0 = a.PointAt(0), b0 = b.PointAt(0);
                    double tt = ((b0.X - a0.X) * db.Y - (b0.Y - a0.Y) * db.X) / (da.X * db.Y - da.Y * db.X);
                    Vec2 corner = a0 + da * tt;
                    double r = cross > 0 ? 7.0 : 5.5, v = cross > 0 ? 18 : 15;
                    Vec2 t1 = corner + da * (-r), centre = t1 + db * r;
                    p.To(t1 + da * (-30), kmh(a)).To(t1 + da * (-12), 22).To(t1, v);   // room to slow down
                    double a1 = Math.Atan2(t1.Y - centre.Y, t1.X - centre.X) * 180 / Math.PI;
                    double a2 = a1 + (cross > 0 ? 90 : -90);
                    p.Arc(centre, r, a1, a2, v);
                    at = corner + db * r;
                }
                road = mv.To;
            }
            // On along the last road to the finish zone (or to the end of the lane).
            Lane last = laneOf(road);
            var fz = t.Network.Roads[road].FinishZone;
            Vec2 end = last.PointAt(last.Length);
            if (fz != null) { var z = t.Zones[fz]; end = last.PointAt(Math.Min(last.Length, last.ProjectS(z.Mid) + 25)); }
            p.LastLeg = p.Points.Count;   // the stop zone counts only from here: the route may pass it earlier
            p.To(end, kmh(last));
            return p;
        }
}
}
