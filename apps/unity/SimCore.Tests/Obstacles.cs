// Solid things beside the road (Kirill, 2026-12-14: trees "ska inte vara genomskinliga"): the 3D town hands the
// simulation the footprints of trees, lamp posts and houses, and the car stops against them instead of passing
// through. Checked here without Unity: a tree and a house straight ahead of the start.
using System;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void Obstacles(string root)
        {
            var t = TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.storgatan.001.json")));
            var probe = new Simulation(t, 1);
            Vec2 h = new Vec2(Math.Cos(probe.Ego.Heading), Math.Sin(probe.Ego.Heading)), n = new Vec2(-h.Y, h.X);
            Vec2 nose = probe.Ego.Pos + h * 3.6;

            foreach (var box in new[] { false, true })
            {
                string what = box ? "a house" : "a tree";
                var at = nose + h * 25;
                var ob = box ? Obstacle.Box(at + h * 4, n, 6, 4) : Obstacle.Circle(at, 0.3);
                double face = box ? 25 : 25 - 0.3;   // metres from the nose to where the obstacle starts
                var sim = new Simulation(t, 1);
                sim.SetObstacles(new[] { ob });
                bool everInside = false; double maxV = 0;
                for (int i = 0; i < 50 * 15 && !sim.Done; i++)
                {
                    sim.Step(new VehicleInput(1, 0, 0));
                    if (sim.Overlaps(sim.Ego, 0)) everInside = true;
                    maxV = Math.Max(maxV, sim.Ego.Speed);
                }
                double went = (sim.Ego.Pos - probe.Ego.Pos).X * h.X + (sim.Ego.Pos - probe.Ego.Pos).Y * h.Y;
                Ok(!everInside, "obstacles: the car never ends a step inside " + what);
                Ok(maxV > 5 && Math.Abs(went - face) < 0.6 && Math.Abs(sim.Ego.Speed) < 1e-9,
                   "obstacles: full throttle at " + what + " 25 m ahead stops the car against it (" + went.ToString("0.0") + " m, now " + sim.Ego.Speed.ToString("0.0") + " m/s)");
                Ok(sim.Collisions == 1 && sim.Faults.FindAll(f => f.RuleId == "collision").Count == 1,
                   "obstacles: running into " + what + " is one crash, not one per step of pushing against it");
                for (int i = 0; i < 50 * 3; i++) sim.Step(new VehicleInput(0.5, 0, 0, true));
                double back = (sim.Ego.Pos - probe.Ego.Pos).X * h.X + (sim.Ego.Pos - probe.Ego.Pos).Y * h.Y;
                Ok(back < went - 1 && !sim.Overlaps(sim.Ego, 0), "obstacles: and the learner can reverse away from " + what);
            }

            // Nothing in the way: the same as no list at all, bit for bit. With a list, the hash says so.
            var a = new Simulation(t, 7); var b = new Simulation(t, 7); var c = new Simulation(t, 7);
            b.SetObstacles(new Obstacle[0]);
            c.SetObstacles(new[] { Obstacle.Circle(new Vec2(9999, 9999), 0.3) });
            for (int i = 0; i < 300; i++) { var inp = new VehicleInput(0.6, 0, 0.05); a.Step(inp); b.Step(inp); c.Step(inp); }
            Ok(a.StateHash == b.StateHash, "obstacles: an empty list changes nothing - older runs replay bit for bit");
            Ok(a.StateHash != c.StateHash && a.Ego.Pos.X == c.Ego.Pos.X, "obstacles: a run with obstacles has its own hash even where none was touched, so a replay without them cannot pass for it");
            bool threw = false; try { a.SetObstacles(new[] { Obstacle.Circle(new Vec2(0, 0), 1) }); } catch (InvalidOperationException) { threw = true; }
            Ok(threw, "obstacles: they cannot be added part way through a drive");
        }
    }
}
