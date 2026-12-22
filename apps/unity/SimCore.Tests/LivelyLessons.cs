// The course's first three lessons with traffic that differs per run, and people who choose where they walk
// (Kirill, 2026-12-22: "more active throughout the different lessons ... almost like a free will"). The game draws a
// new seed per lesson, so these run many: whatever the traffic does, a polite learner must be able to pass.
// Alone: dotnet SimCore.Tests.dll --only-lively
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using DriveSim.Sim;

namespace SimCore.Tests
{
    static partial class Program
    {
        static void LivelyLessons(string root)
        {
            string dir = Path.Combine(root, "packages/sim-contracts/tracks");
            foreach (var name in new[] { "rondell", "rondelltre", "kvarteret" })
            {
                var t = TrackLoader.Parse(File.ReadAllText(Path.Combine(dir, "track.mini." + name + ".001.json")));
                const int runs = 12; var said = new string[runs]; var gap = new double[runs]; var at = new string[runs]; var ways = new string[runs];
                Parallel.For(0, runs, r =>
                {
                    uint seed = (uint)r + 1;
                    var plan = RoutePlanner.Plan(t, seed, new PlanOptions { MinJunctions = 1, Junctions = 4, AvoidEarlyDeadEnds = true });
                    var s = new Simulation(t, seed * 7919u); var run = new LessonRun(plan, s); run.Observe();
                    var path = Bots.NetworkPath(t, plan);
                    Bots.Polite(s, path, x => { if (!run.Done) run.Observe(); }, 30000, plan.Steps[plan.Steps.Count - 1].TargetZone, path.LastLeg);
                    if (!run.Passed) said[r] = " seed " + seed + " score " + run.Score + " at t=" + s.Time.ToString("0");
                    // Traffic on its own, for the whole of the longest lesson: nobody hits anybody, cars take other ways.
                    var q = new Simulation(t, seed * 7919u); q.StopAtEndZone = false; gap[r] = double.MaxValue; var used = new HashSet<string>();
                    while (q.Time < 590)
                    {
                        q.Step(new VehicleInput(0, 1, 0)); if (q.Tick % 5 != 0) continue;
                        for (int a = 0; a < q.Npcs.Length; a++)
                        {
                            if (!q.Npcs[a].Active) continue;
                            if (q.NpcSpecOf(a) != t.Npcs[a]) used.Add(t.Npcs[a].Id + ">" + q.NpcSpecOf(a).Lane);
                            for (int b = a + 1; b < q.Npcs.Length; b++)
                            {
                                if (!q.Npcs[b].Active || q.NpcSpecOf(a).Lane == q.NpcSpecOf(b).Lane) continue;
                                double d = Vec2.Distance(q.Npcs[a].Pos, q.Npcs[b].Pos);
                                if (d < gap[r]) { gap[r] = d; at[r] = t.Npcs[a].Id + "/" + t.Npcs[b].Id + "@" + q.Time.ToString("0.0") + " seed " + seed; }
                            }
                        }
                    }
                    var l = new List<string>(used); l.Sort(); ways[r] = string.Join(",", l);
                });
                int worst = 0; for (int r = 1; r < runs; r++) if (gap[r] < gap[worst]) worst = r;
                Ok(string.Concat(said) == "", "lively " + name + ": a polite driver passes whatever the traffic does (" + runs + " seeds)" + string.Concat(said));
                Ok(gap[worst] > Simulation.CollisionDist, "lively " + name + ": no two road users drive into each other in 10 min (closest " + gap[worst].ToString("0.0") + " m, " + at[worst] + ")");
                Ok(Array.TrueForAll(ways, w => w.Split(',').Length >= 5) && new HashSet<string>(ways).Count == runs, "lively " + name + ": returning cars take other ways, differently in every run");
            }

            // People: each wait its own way and distance; some rounds they do not cross. Never a jump, never on the road
            // while not crossing, never standing at the kerb facing the road without then crossing.
            int people = 0, crossings = 0, stays = 0; string bad = ""; var reach = new HashSet<string>();
            foreach (var name in new[] { "storgatan", "helastan" })
            {
                var t = TrackLoader.Parse(File.ReadAllText(Path.Combine(dir, "track.town." + name + ".001.json")));
                var s = new Simulation(t, 5); var other = new Simulation(t, 6); bool differs = false;
                for (int i = 0; i < t.Pedestrians.Count; i++)
                {
                    var p = t.Pedestrians[i]; if (!p.RoamOn.HasValue) continue;
                    people++; const double dt = 0.25; double top = p.SpeedKmh / 3.6 * dt + 0.02; var prev = s.PedestrianAt(i, 0); double lastCross = double.NaN;
                    for (double u = dt; u < 600 && bad == ""; u += dt)
                    {
                        var st = s.PedestrianAt(i, u); string where = " - " + name + " " + p.Id + " t=" + u.ToString("0.00");
                        if (Vec2.Distance(st.Pos, prev.Pos) > top) bad = where + " jumps " + Vec2.Distance(st.Pos, prev.Pos).ToString("0.0") + " m";
                        if (st.Active && !prev.Active) { crossings++; if (u - lastCross > p.PeriodS * 1.5) stays++; lastCross = u; }
                        if (!st.Active)
                        {
                            bool kerb = Vec2.Distance(st.Pos, p.A) < 0.01 || Vec2.Distance(st.Pos, p.B) < 0.01;
                            if (kerb && !s.PedestrianAt(i, u + PedestrianSpec.KerbS + 0.05).Active && !s.PedestrianAt(i, u - 0.3).Active) bad = where + " stands at the kerb and does not cross";
                            if (((int)(u / dt)) % 8 == 0)
                            {
                                foreach (var c in t.Carriageways)
                                {
                                    double d = c.Line.IsRing ? Math.Abs(Vec2.Distance(st.Pos, c.Line.Center) - c.Line.Radius) : Vec2.Distance(st.Pos, c.Line.PointAt(c.Line.ProjectS(st.Pos)));
                                    if (d < c.Width / 2 + 0.5) bad = where + " wanders onto " + c.Id;
                                }
                                reach.Add(p.Id + Math.Round(Math.Min(Vec2.Distance(st.Pos, p.A), Vec2.Distance(st.Pos, p.B)) / 3));
                            }
                        }
                        if (Vec2.Distance(st.Pos, other.PedestrianAt(i, u).Pos) > 1) differs = true;
                        prev = st;
                    }
                }
                Ok(differs, "people: " + name + " - another run, other walks");
            }
            Ok(bad == "" && people >= 60, "people: " + people + " people at zebras wander freely along the pavement without jumping, stepping onto the road or standing at the kerb for nothing" + bad);
            Ok(crossings > people * 8 && stays > people, "people: they still cross (" + crossings + " crossings in 10 min), and sometimes decide not to (" + stays + " rounds left out)");
        }
    }
}
