// How other road users look while they turn (Kirill, 2026-12-23: "make so that npc cars move more natural while
// turning"): the ways they drive have no corners in them, they slow down before a bend and pull away gently after it,
// and the body drawn on that way never slides sideways, jerks round or swings out of its lane.
// Alone: dotnet SimCore.Tests.dll --only-turning
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    static partial class Program
    {
        static void Turning(string root)
        {
            var hs = TrackLoader.Parse(File.ReadAllText(Path.Combine(root, "packages/sim-contracts/tracks/track.town.helastan.001.json")));
            // Half wheelbases: car, van, lorry, bus. The lorry and the bus only meet roundabouts, but must round those too.
            foreach (var body in new[] { ("car", 1.35, 1.0), ("van", 1.72, 1.2), ("lorry", 2.90, 2.2), ("bus", 2.98, 2.3) })
            {
                double hb = body.Item2, slip = 0, jerk = 0, wide = 0, steer = 0; string at = "";
                foreach (var lane in hs.Lanes.Values)
                {
                    if (lane.IsRing || !lane.Id.StartsWith("r_")) continue;
                    if (hb > 2 && lane.Id != "r_bus" && lane.Id != "r_bus2" && !hs.Npcs.Exists(n => n.Kind == "lorry" && n.Lane == lane.Id)) continue;
                    var pose = new RollingPose(); pose.Follow(lane, 5, hb, true); double k0 = pose.Curvature;
                    const double ds = 0.18;   // a frame at 40 km/h and 60 pictures a second
                    for (double s = 5 + ds; s < lane.Length - 5; s += ds)
                    {
                        // Dead straight here and for a while: nothing to see, on to the next bend.
                        if (s > 20 && lane.StraightFor(s - 15, 40)) { s += 20; pose.Follow(lane, s, hb, true); k0 = pose.Curvature; continue; }
                        double h0 = pose.Heading;
                        Vec2 rear0 = pose.Mid - new Vec2(Math.Cos(pose.Heading), Math.Sin(pose.Heading)) * hb;
                        pose.Follow(lane, s, hb, false);
                        Vec2 f = new Vec2(Math.Cos(pose.Heading), Math.Sin(pose.Heading)), rear = pose.Mid - f * hb, front = pose.Mid + f * hb, d = rear - rear0;
                        Vec2 way = new Vec2(Math.Cos((pose.Heading + h0) / 2), Math.Sin((pose.Heading + h0) / 2));   // over the step
                        slip = Math.Max(slip, Math.Abs(d.X * way.Y - d.Y * way.X) / ds);
                        jerk = Math.Max(jerk, Math.Abs(pose.Curvature - k0) / ds); k0 = pose.Curvature;
                        steer = Math.Max(steer, Math.Abs(pose.Steer));
                        double off = Math.Max(Vec2.Distance(front, lane.PointAt(lane.ProjectS(front))), Vec2.Distance(rear, lane.PointAt(lane.ProjectS(rear))));
                        if (off > wide) { wide = off; at = lane.Id + "@" + s.ToString("0"); }
                    }
                }
                Ok(slip < 0.06, "turning: a " + body.Item1 + "'s rear wheels roll, they do not slide (at most " + (slip * 100).ToString("0.0") + " cm a metre)");
                Ok(jerk < 0.13 && steer < RollingPose.MaxSteer, "turning: a " + body.Item1 + " turns in and straightens up gradually (" + jerk.ToString("0.000") + " /m², front wheels up to " + (steer * 57.3).ToString("0") + " degrees)");
                Ok(wide < body.Item3, "turning: a " + body.Item1 + "'s axles keep to its way (at most " + wide.ToString("0.00") + " m off, " + at + ")");
            }

            // The speed through a turn, one car alone on its way: down before the bend, at the bend's own speed in it, up after.
            var spec = hs.Npcs.Find(n => n.Kind == null || n.Kind == "" || n.Kind == "car" ? n.RespawnS > 0 && Bend(hs.Lanes[n.Lane]) > 150 : false);
            hs.Npcs.RemoveAll(n => n != spec); spec.StartS = 0; spec.VaryS = 0; spec.SpawnT = 0; hs.Pedestrians.Clear();
            var sim = new Simulation(hs, 3); sim.StopAtEndZone = false; var lane1 = hs.Lanes[spec.Lane]; double bend = Bend(lane1);
            double before = 0, inBend = double.MaxValue, after = 0, onset = 0, v0 = 0, a0 = 0;
            while (sim.Time < 200 && sim.Npcs[0].S < bend + 120)
            {
                sim.Step(new VehicleInput(0, 1, 0)); var c = sim.Npcs[0]; if (!c.Active) continue;
                double a = (c.Speed - v0) / Simulation.Dt; v0 = c.Speed;
                if (c.S > bend - 70 && c.S < bend - 40) before = Math.Max(before, c.Speed);
                if (Math.Abs(c.S - bend) < 6) inBend = Math.Min(inBend, c.Speed);
                if (c.S > bend + 60) after = Math.Max(after, c.Speed);
                if (c.S > bend && a > 0 && a0 >= 0) onset = Math.Max(onset, (a - a0) / Simulation.Dt);
                a0 = a;
            }
            // The indicator in a plain turn: on before it, and on until the car is nearly straight again.
            double unturned = 0; int turns = 0;
            foreach (var l in hs.Lanes.Values)
            {
                if (l.IsRing || turns >= 60) continue;
                var now = Indicator.Off;
                for (double s = 5; s < l.Length - 45; s += 0.5)
                {
                    var next = Simulation.TurnAhead(l, s, now);
                    if (now != Indicator.Off && next == Indicator.Off)
                    {
                        Vec2 a = l.PointAt(s + 0.5) - l.PointAt(s), b = l.PointAt(s + 10.5) - l.PointAt(s + 10); turns++;
                        unturned = Math.Max(unturned, Math.Abs(Math.Atan2(a.X * b.Y - a.Y * b.X, a.X * b.X + a.Y * b.Y)));
                    }
                    now = next;
                }
            }
            Ok(turns >= 60 && unturned < 0.25, "turning: the indicator goes off when the car is nearly straight again (at most " + (unturned * 57.3).ToString("0") + " degrees left to turn, " + turns + " turns)");
            Ok(before > 8 && inBend < 4.6 && inBend > 2 && after > 8, "turning: slow in, faster out (" + (before * 3.6).ToString("0") + " km/h before, " + (inBend * 3.6).ToString("0") + " in the bend, " + (after * 3.6).ToString("0") + " after)");
            Ok(onset < 6, "turning: the throttle is squeezed, not stamped on (" + onset.ToString("0.0") + " m/s³)");
        }

        /// <summary>Where along the lane its first real bend is sharpest (heading turned most over 4 m), or -1.</summary>
        static double Bend(Lane lane)
        {
            double best = 0.6, at = -1;
            for (double s = 100; s < lane.Length - 200; s += 1)
            {
                Vec2 a = lane.PointAt(s - 2) - lane.PointAt(s - 4), b = lane.PointAt(s + 4) - lane.PointAt(s + 2);
                double t = Math.Abs(Math.Atan2(a.X * b.Y - a.Y * b.X, a.X * b.X + a.Y * b.Y));
                if (t > best) { best = t; at = s; }
                if (at > 0 && s > at + 20) break;
            }
            return at;
        }
    }
}
