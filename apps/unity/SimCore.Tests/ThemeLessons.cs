// The themes after the course (course.json "theme": true): one subject each, open from the start. A scripted driver takes every one of them
// with the instructor's brake and steering on, as in the game. The rules of the fog, dark and alcohol drives have tests of
// their own; this is about the lessons as they are played. Alone: dotnet SimCore.Tests.dll --only-themes
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void ThemeLessons(string root)
        {
            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets");
            var course = CourseOf(root); var themes = course.Steps.FindAll(s => s.Theme); int main = course.Steps.Count - themes.Count;
            Ok(themes.Count >= 6 && course.Steps.FindIndex(s => s.Theme) == main, "themes: " + themes.Count + " lessons, after the course");

            // ---- open from the start, and no part of the course's order
            var p = new CourseProgress();
            Ok(themes.TrueForAll(s => course.Status(course.Steps.IndexOf(s), p) == StepStatus.Open) && course.NextUp(p) == 0, "themes: open from the start, and the course still begins with lesson 1");
            foreach (var s in themes) if (!s.Compares) p.Record(s.Id, 90, true);
            Ok(course.Status(1, p) == StepStatus.Locked, "themes: passing them opens nothing in the course");

            // ---- each brings its own conditions
            var fog = course.Find("t3.dimma"); var dark = course.Find("t4.morker"); var ice = course.Find("t5.halka"); var alcohol = course.Find("t6.alkohol");
            Ok(fog.Weather == Weather.Fog && fog.Drive.SightM == 40 && dark.Evening && dark.Drive.DarkSeenM == 20 && alcohol.Compares && alcohol.Drive.DelayS == 0.6 && !alcohol.Planned, "themes: fog, dark and alcohol are the roadmap's own drives");
            Ok(ice.Compares && ice.Drive.Friction < 0.4 && ice.Weather == Weather.Clear, "themes: the slippery road compares two laps too");
            int refused = 0; var drives = ScenarioList.Parse(File.ReadAllText(Path.Combine(sa, "scenarios/scenarios.json")));
            Func<string, string> one = own => "{\"schema\":\"drivesim.course/1\",\"lessons\":[{\"id\":\"a\"," + own + ",\"title\":{\"sv\":\"\",\"en\":\"\"},\"goal\":{\"sv\":\"\",\"en\":\"\"}}]}";
            foreach (var bad in new[] { "\"scenario\":\"sc.nope\"", "\"scenario\":\"sc.trafiksakerhet.halka\"", "\"scenario\":\"sc.trafikregler.dimma\",\"weather\":\"clear\"", "\"track\":\"t\",\"slippery\":{\"friction\":0.2,\"stops\":3}", "\"track\":\"t\",\"start\":{\"road\":\"r\",\"at_m\":1},\"slippery\":{\"friction\":0,\"stops\":3}" })
                try { Course.Parse(one(bad), drives); } catch (CourseFormatException) { refused++; }
            Ok(refused == 5, "themes: an unknown, planned or overruled roadmap drive and an impossible road are refused (" + refused + ")");

            // The game keeps the last track it read, and lesson 5, fog, slippery road and alcohol all drive the big town.
            var shared = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", ice.TrackFile))); string road = shared.Network.StartRoad; Vec2 at = shared.EgoPos; double grip = shared.Friction;
            var foggy = fog.Drive.On(shared); var icy = ice.Drive.On(shared); var second = new TwoLaps(ice.Drive); second.Begin(new Simulation(ice.Drive.On(shared), 1), 1); second.Begin(new Simulation(icy, 1), 1);
            Ok(foggy.SightM == 40 && foggy.Network.StartRoad != road && icy.Friction < grip && icy.SightM == 0 && shared.SightM == 0 && shared.Friction == grip && shared.Network.StartRoad == road && Vec2.Distance(shared.EgoPos, at) == 0,
               "themes: fog and ice stay in their own lesson, also when lessons share a track");

            // Kirill, 2026-12-15: "the traffic is one-sided". The hand-made sample tracks are for the tests, not for lessons.
            Ok(course.Steps.TrueForAll(s => !s.TrackFile.Contains("town.block") && !s.TrackFile.Contains("track.roundabout")), "themes: every lesson is on a road with traffic both ways");

            // ---- driven
            string log = "", failedAt = "";
            foreach (var st in themes)
            {
                Func<Track> load = () => { var x = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", st.TrackFile))); st.Drive.Prepare(x); return x; };
                if (st.Compares) { TwoLapsDriven(root, st, load, ref log); continue; }
                // The game draws a new seed every time: there has to be a way for all of them, and not the same one.
                var ways = new HashSet<string>(); int none = 0; var any = load();
                for (uint sd = 1; sd <= 200; sd++) { if (any.ChildrenFactId != null && sd % 10 == 1) { any = load(); ChildrenNear.Place(any, sd); } if (any.HiddenFactId != null && sd % 10 == 1) { any = load(); HiddenPeople.Park(any, sd); } if (any.BusFactId != null && sd % 10 == 1) { any = load(); StandingBuses.Place(any, sd); } var pl = RoutePlanner.Plan(any, sd * 40503u, st.Drive.Plan()); if (pl == null) none++; else ways.Add(string.Join(">", pl.Steps.ConvertAll(x => x.TargetZone))); }
                log += st.Id + ": " + ways.Count + " ways\n";
                Ok(none == 0 && ways.Count >= 5, "themes: " + st.Id + " finds a way for each of 200 seeds, " + ways.Count + " different" + (none > 0 ? ", none for " + none : ""));
                for (uint sd = 1; sd <= 3; sd++)
                {
                    var t = load(); if (t.ChildrenFactId != null) ChildrenNear.Place(t, sd); if (t.HiddenFactId != null) HiddenPeople.Park(t, sd); if (t.BusFactId != null) StandingBuses.Place(t, sd); var plan = RoutePlanner.Plan(t, sd * 2654435761u, st.Drive.Plan()); double timeout = t.TimeoutS;
                    var sim = new Simulation(t, sd); if (t.ParkedVans != null) sim.SetObstacles(HiddenPeople.Solids(t, null)); if (t.Buses != null) sim.SetObstacles(StandingBuses.Solids(t, null)); sim.EnableInstructorBrake(); sim.EnableInstructorSteering(); sim.EnablePracticeArea(); var run = new LessonRun(plan, sim); run.Observe();
                    var path = Bots.NetworkPath(t, plan);
                    for (int i = 0; i < path.Kmh.Count; i++)
                    {
                        if (st.Drive.SightM > 0) path.Kmh[i] = Math.Min(path.Kmh[i], Sight.SafeKmh(st.Drive.SightM) - 4);
                        if (st.Drive.DarkSeenM > 0 && t.Crossings.Exists(c => Vec2.Distance(path.Points[i], (c.A + c.B) * 0.5) < st.Drive.DarkSeenM + 12)) path.Kmh[i] = Math.Min(path.Kmh[i], Sight.SafeKmh(st.Drive.DarkSeenM) - 3);
                    }
                    if (t.ParkedVans != null) EasesPastVans(t, path);
                    Action<Simulation> minds = t.Children != null ? MindsChildren(t, path) : t.Buses != null ? MindsBuses(t, path) : x => { };
                    double doneAt = double.MaxValue;
                    Bots.Polite(sim, path, x => { minds(x); if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; } }, 60000, plan.Steps[plan.Steps.Count - 1].TargetZone, path.LastLeg, x => run.Done && x.Time > doneAt + 1);
                    string who = " [" + st.Id + " seed " + sd + ": " + run.Score + " points, passed " + run.Passed + ", " + (plan.Steps.Count - 1) + " decisions, " + RoutePlanner.CrossingsOnWay(t, plan) + " crossings, " + RoutePlanner.FastMetres(t, plan, 70).ToString("0") + " m at 70, " + RoutePlanner.SlowMetres(t, plan, 70).ToString("0") + " m slower, " + sim.Time.ToString("0") + " of " + timeout.ToString("0") + " s, instructor braked " + sim.Interventions.Count;
                    foreach (var f in sim.Faults) who += ", " + f.RuleId + "@" + f.T.ToString("0");
                    who += "]"; log += who + "\n";
                    if (!run.Passed || sim.Interventions.Count > 0 || sim.Time > timeout * 0.6) failedAt += who;
                    if (RoutePlanner.CrossingsOnWay(t, plan) < st.Drive.MinCrossings || (st.Drive.MinFastM > 0 && RoutePlanner.FastMetres(t, plan, st.Drive.FastKmh) < st.Drive.MinFastM) || (st.Drive.MinSlowM > 0 && RoutePlanner.SlowMetres(t, plan, st.Drive.FastKmh) < st.Drive.MinSlowM)) failedAt += " " + st.Id + ": the way is not about its subject";
                }
            }
            if (Environment.GetEnvironmentVariable("DRIVES_LOG") != null) Console.WriteLine(log);
            Ok(failedAt == "", "themes: a careful driver passes every one, without the instructor stepping in, and with time to spare" + failedAt);
        }

        static Course CourseOf(string root)
        {
            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets");
            return Course.Parse(File.ReadAllText(Path.Combine(sa, "course/course.json")), ScenarioList.Parse(File.ReadAllText(Path.Combine(sa, "scenarios/scenarios.json"))));
        }

        /// <summary>Both laps of a drive that compares, by someone who brakes 0.8 s after the call and drives at 60.</summary>
        static void TwoLapsDriven(string root, CourseStep st, Func<Track> load, ref string log)
        {
            string bad = ""; var laps = new TwoLaps(st.Drive); var said = new List<string>(); double most = 0;
            for (int lap = 0; lap < 2; lap++)
            {
                var t = load(); var s = new Simulation(t, 3); s.EnableInstructorBrake(); s.EnableInstructorSteering(); s.EnablePracticeArea(); s.StopAtEndZone = false;
                laps.Begin(s, 3); said.Add(laps.Opening);
                var lane = t.Lanes[t.Network.Roads[st.Drive.StartRoad].Lane]; var pts = new List<Vec2>(); for (double m = st.Drive.StartAtM; m < lane.Length; m += 2) pts.Add(lane.PointAt(m));
                var f = new Bots.Follower(pts, 14); double called = -1; bool standing = false;
                while (!laps.LapOver && s.Time < 300 && !s.Done)
                {
                    double steer = f.Steer(s); var c = Bots.Speed(s.Ego.Speed, 60 / 3.6);
                    var inp = laps.Calling && s.Time - called >= 0.8 ? new VehicleInput(0, 0.9, steer) : new VehicleInput(standing && Math.Abs(s.Ego.Speed) < 0.2 ? 0.6 : c.Throttle, 0, steer);
                    s.Step(inp); string line = laps.Observe(inp);
                    if (line == "drive-stop_now") { called = s.Time; standing = true; }
                    if (line != null) said.Add(line);
                }
                if (!laps.LapOver || s.Collisions > 0 || s.Interventions.Count > 0 || s.LaneWarnings.Count > 0) bad += " lap " + lap + ": over " + laps.LapOver + ", crashes " + s.Collisions + ", instructor " + s.Interventions.Count + "/" + s.LaneWarnings.Count;
                most = Math.Max(most, s.Time);
            }
            var book = FactBook.Parse(File.ReadAllText(Path.Combine(root, "apps/unity/Assets/StreamingAssets/facts/rule-facts.json")));
            foreach (bool sv in new[] { true, false })
            {
                string all = string.Join("\n", laps.Compare(book, sv)); log += all + "\n\n";
                if (all.Contains(sv ? "För få" : "Too few") || all.Contains(sv ? "poäng" : "points") || !all.Contains("TrF")) bad += " end screen: " + all;
            }
            if (st.Drive.Friction > 0)
            {
                var m = System.Text.RegularExpressions.Regex.Matches(string.Join("\n", laps.Compare(book, true)), "(\\d+) meter till stopp"); double dry = double.Parse(m[0].Groups[1].Value), wet = double.Parse(m[1].Groups[1].Value);
                Ok(wet > dry * 1.5, "themes: the slippery lap takes clearly longer to stop (" + dry + " and " + wet + " m)");
            }
            Ok(laps.Done && bad == "" && said.FindAll(x => x == "drive-stop_now").Count == 2 * st.Drive.Stops && said[0] == "drive-lap_sober" && said.TrueForAll(x => LessonText.Phrases("sv").ContainsKey(x)), "themes: " + st.Id + " runs both laps to the end screen, " + most.ToString("0") + " s a lap" + bad);
        }
    }
}
