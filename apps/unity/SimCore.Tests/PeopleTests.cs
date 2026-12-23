// People walking round the blocks (2026-12-23): on the pavement and nowhere else, unseen by the crossing rules, no
// change at all to the traffic - and still people, so hitting one counts.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    static partial class Program
    {
        static void PeopleRoundTheBlocks(string root, string name, int atLeast)
        {
            string file = Path.Combine(root, "packages/sim-contracts/tracks/track.town." + name + ".001.json");
            var t = TrackLoader.Parse(File.ReadAllText(file));
            var walkers = t.Pedestrians.FindAll(p => p.Loop != null);
            Ok(walkers.Count >= atLeast, "people " + name + ": " + walkers.Count + " people walk round " + t.WalkLoops.Count / 2 + " blocks");

            // The whole way round, and as far to either side of it as anybody walks, is off every road.
            double nearest = double.MaxValue; string at = "";
            foreach (var l in t.WalkLoops.Values)
                for (double s = 0; s < l.Length; s += 2)
                {
                    double h; Vec2 p = l.At(s, out h);
                    foreach (var c in t.Carriageways)
                    {
                        double d = (c.Line.IsRing ? Math.Abs(Vec2.Distance(p, c.Line.Center) - c.Line.Radius) : Vec2.Distance(p, c.Line.PointAt(c.Line.ProjectS(p)))) - c.Width / 2;
                        if (d < nearest) { nearest = d; at = l.Id + " beside " + c.Id; }
                    }
                }
            Ok(nearest > 1.3, "people " + name + ": the ways round the blocks keep to the pavement, closest " + nearest.ToString("0.00") + " m from a road (" + at + ")");

            var sim = new Simulation(t, 9); string bad = ""; int stood = 0;
            for (int i = 0; i < t.Pedestrians.Count; i += 3)
            {
                var p = t.Pedestrians[i]; if (p.Loop == null) continue;
                var prev = sim.PedestrianAt(i, 0); double top = p.SpeedKmh / 3.6 * 0.25 + 0.25; bool still = false;
                for (double u = 0.25; u < 240; u += 0.25)
                {
                    var st = sim.PedestrianAt(i, u); double d = Vec2.Distance(st.Pos, prev.Pos);
                    if (st.Active || !st.OnPavement) bad = " - " + p.Id + " counts as crossing";
                    if (d > top) bad = " - " + p.Id + " jumps " + d.ToString("0.00") + " m";
                    if (d < 1e-9) still = true;
                    prev = st;
                }
                if (still) stood++;
            }
            Ok(bad == "" && stood > 5, "people " + name + ": they walk on without a jump, some stop for a while, and none ever counts as crossing" + bad);

            double apart = 0; int pairs = 0;
            var first = new Dictionary<string, int>();
            for (int i = 0; i < t.Pedestrians.Count; i++)
            {
                string g = t.Pedestrians[i].Group; if (g == null) continue;
                int j; if (!first.TryGetValue(g, out j)) { first[g] = i; continue; }
                pairs++;
                for (double u = 0; u < 200; u += 5) apart = Math.Max(apart, Vec2.Distance(sim.PedestrianAt(i, u).Pos, sim.PedestrianAt(j, u).Pos));
            }
            Ok(pairs > 10 && apart < 1.0, "people " + name + ": " + pairs + " pairs walk side by side, never more than " + apart.ToString("0.0") + " m apart");

            // The same run with and without them: every car does exactly the same.
            var bare = TrackLoader.Parse(File.ReadAllText(file)); bare.Pedestrians.RemoveAll(p => p.Loop != null);
            t.EgoPos = bare.EgoPos = new Vec2(-150, -2.25); t.EgoHeadingRad = bare.EgoHeadingRad = 0;   // on Storgatan, in the middle of both towns
            var a = new Simulation(t, 21); var b = new Simulation(bare, 21); bool same = true;
            while (a.Time < 60)
            {
                a.Step(new VehicleInput(0, 0.3, 0)); b.Step(new VehicleInput(0, 0.3, 0));
                if (a.Faults.Count != b.Faults.Count || Vec2.Distance(a.Ego.Pos, b.Ego.Pos) > 0) same = false;
                for (int i = 0; i < a.Npcs.Length; i++) if (a.Npcs[i].S != b.Npcs[i].S || a.Npcs[i].Speed != b.Npcs[i].Speed) same = false;
                foreach (int i in a.NearbyWalkers) if (Vec2.Distance(a.Pedestrians[i].Pos, a.PedestrianAt(i, a.Time).Pos) > 1e-9) same = false;
            }
            Ok(same && a.NearbyWalkers.Count > 20 && a.NearbyWalkers.Count < walkers.Count, "people " + name + ": traffic and judging are the same with them as without; " + a.NearbyWalkers.Count + " are followed near the learner");

            // The learner's car standing where someone is about to walk: that is hitting a person.
            var on = TrackLoader.Parse(File.ReadAllText(file)); int who = on.Pedestrians.FindIndex(p => p.Loop != null);
            on.Npcs.Clear(); on.EgoPos = new Simulation(on, 3).PedestrianAt(who, 1.0).Pos; on.EgoSpeedMps = 0;
            var hit = new Simulation(on, 3); while (hit.Time < 2) hit.Step(new VehicleInput(0, 0, 0));
            Ok(hit.Faults.Exists(f => f.RuleId == Simulation.HitPedestrian), "people " + name + ": driving into someone on the pavement counts as hitting a pedestrian");
        }
    }
}
