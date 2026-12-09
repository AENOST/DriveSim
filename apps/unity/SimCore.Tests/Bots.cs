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
    }
}
