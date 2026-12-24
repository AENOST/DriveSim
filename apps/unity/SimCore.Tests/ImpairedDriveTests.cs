// Alcohol and driving (ImpairedDrive.cs): the delay is exactly what the scenario says, the calls come by surprise on a stretch that
// has room for them, the comparison shows only what was measured, and there are no points anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void ImpairedDriveTests(string root)
        {
            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets");
            var sc = ScenarioList.Parse(File.ReadAllText(Path.Combine(sa, "scenarios/scenarios.json"))).Find("sc.personliga.paverkad");
            Ok(sc != null && sc.Ready && sc.Compares && sc.DelayS == 0.6 && sc.MinDecisions == 0, "alcohol: a drive that compares, with no route to pass");
            var t = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", sc.TrackFile))); sc.Prepare(t);
            var lane = t.Lanes[t.Network.Roads[sc.StartRoad].Lane]; double junction = double.MaxValue;
            foreach (var mv in t.Network.MovesFrom(sc.StartRoad)) junction = Math.Min(junction, lane.ProjectS(t.Zones[mv.Key.AtZone].Mid));

            // ---- the delay, to the tick
            var a = new Simulation(t, 1); a.Impair(0.6); int first = -1;
            for (int i = 0; i < 60 && first < 0; i++) { a.Step(new VehicleInput(1, 0, 0)); if (a.Ego.Speed > 0) first = i; }
            Ok(first == 30, "alcohol: the car moves 0.6 s after the pedal (" + first + " steps)");
            bool lateCall = false; try { a.Impair(0.1); } catch (InvalidOperationException) { lateCall = true; }
            Ok(lateCall, "alcohol: the delay cannot change during a drive");

            // ---- the same person on both laps: brakes 0.8 s after the call, drives at 65
            Func<uint, double, StopCalls> lap = (seed, delay) =>
            {
                var s = new Simulation(t, seed); s.EnableInstructorBrake(); if (delay > 0) s.Impair(delay);
                var calls = new StopCalls(s, seed * 31 + (delay > 0 ? 7u : 0u), sc.Stops, ImpairedDrive.StretchM(t)); var pts = new List<Vec2>();
                for (double m = sc.StartAtM; m < lane.Length; m += 2) pts.Add(lane.PointAt(m));
                var f = new Bots.Follower(pts, 14); double called = -1;
                while (!calls.Done && s.Time < 180 && !s.Done)
                {
                    var c = Bots.Speed(s.Ego.Speed, 65 / 3.6); double steer = f.Steer(s);
                    var inp = calls.Calling && s.Time - called >= 0.8 ? new VehicleInput(0, 0.7, steer) : new VehicleInput(c.Throttle, 0, steer);
                    if (!calls.Calling && called >= 0 && Math.Abs(s.Ego.Speed) < 0.2) inp = new VehicleInput(0.6, 0, steer);
                    s.Step(inp);
                    if (calls.Observe(inp) == StopCallKind.StopNow) called = s.Time;
                }
                if (s.Collisions > 0) lapNotes += " crash:seed" + seed;
                double end = lane.ProjectS(s.Ego.Pos); farthest = Math.Max(farthest, end);
                if (!calls.Done) lapNotes += " unfinished:seed" + seed;
                return calls;
            };
            lapNotes = ""; farthest = 0; string wrong = ""; double extra = 0; int pairs = 0; List<StopResult> s1 = null, s2 = null; var gaps = new HashSet<string>();
            for (uint sd = 1; sd <= 4; sd++)
            {
                var sober = lap(sd, 0); var slow = lap(sd, sc.DelayS); s1 = sober.Results; s2 = slow.Results;
                foreach (var set in new[] { s1, s2 }) foreach (var r in set) { if (!r.Valid || r.SpeedKmh < StopCalls.MinKmh || r.Metres <= r.MetresBeforeBraking) wrong += " seed" + sd; gaps.Add(r.SpeedKmh.ToString("0.00")); }
                foreach (var r in s2) foreach (var q in s1) { extra += (r.MetresBeforeBraking / (r.SpeedKmh / 3.6)) - (q.MetresBeforeBraking / (q.SpeedKmh / 3.6)); pairs++; }
            }
            Ok(lapNotes == "" && wrong == "", "alcohol: every lap gives three measured stops and no crash" + lapNotes + wrong);
            Ok(farthest < junction - 20, "alcohol: both laps fit before the junction (" + farthest.ToString("0") + " of " + junction.ToString("0") + " m)");
            Near(extra / Math.Max(1, pairs), sc.DelayS, 0.08, "alcohol: the delay is all that differs, in seconds before the car brakes");

            var slowpoke = new Simulation(t, 1); var never = new StopCalls(slowpoke, 1, sc.Stops, 30); var said = StopCallKind.None;
            while (!never.Done && slowpoke.Time < 60) { var i = new VehicleInput(slowpoke.Ego.Speed < 8 ? 0.5 : 0, 0, 0); slowpoke.Step(i); said = never.Observe(i); }
            Ok(said == StopCallKind.LapDone && never.Results.Count == 0, "alcohol: someone who never gets up to speed is not measured, and the lap still ends");

            // ---- the end screen
            var book = FactBook.Parse(File.ReadAllText(Path.Combine(sa, "facts/rule-facts.json")));
            foreach (bool sv in new[] { true, false })
            {
                var lines = ImpairedDrive.Compare(s1, s2, sc.DelayS, book, sv); string all = string.Join("\n", lines);
                if (Environment.GetEnvironmentVariable("DRIVES_LOG") != null) Console.WriteLine(all + "\n");
                Ok(lines.Count == 6 && all.Contains(sv ? "0,2 promille" : "0.2 per mille") && !all.Contains(sv ? "poäng" : "points") && all.Contains(sv ? "ingen viss promillehalt" : "any particular alcohol level"),
                   "alcohol: the end screen compares, quotes the law and gives no points (" + (sv ? "sv" : "en") + ")");
            }
            var none = ImpairedDrive.Compare(new List<StopResult>(), s2, sc.DelayS, book, true);
            Ok(none[0].StartsWith("För få") && !string.Join("", none).Contains("meter till stopp"), "alcohol: too few stops, no comparison and no number");
            Ok(ImpairedDrive.Compare(s2, s1, sc.DelayS, book, true).Exists(x => x.Contains("inte längre")), "alcohol: when the second lap was not longer, it says so");
        }
        static string lapNotes = ""; static double farthest;
    }
}
