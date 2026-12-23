// The driving course (Course.cs): every lesson in course.json can be loaded and driven, a lesson opens only when
// the one before is passed - worked out from the record, never stored - and the record merges like the web
// app's roadmap levels (max best, OR passed, max attempts).
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;

namespace SimCore.Tests
{
    public static partial class Program
    {
        static void CourseTests(string root)
        {
            string sa = Path.Combine(root, "apps/unity/Assets/StreamingAssets");
            var course = Course.Parse(File.ReadAllText(Path.Combine(sa, "course/course.json")));
            Ok(course.Steps.Count >= 5 && course.Steps[0].Id == "c1.rondell", "course: " + course.Steps.Count + " lessons load, starting with the roundabout");

            // Weather belongs to the lesson: a clear day when left out, and a misspelt one is refused, not guessed.
            Func<string, string> one = extra => "{\"schema\":\"drivesim.course/1\",\"lessons\":[{\"id\":\"a\",\"track\":\"t\",\"lesson\":\"l\",\"title\":{\"sv\":\"\",\"en\":\"\"},\"goal\":{\"sv\":\"\",\"en\":\"\"}" + extra + "}]}";
            var plain = Course.Parse(one("")).Steps[0]; var wet = Course.Parse(one(",\"weather\":\"rain\",\"time\":\"evening\"")).Steps[0]; int refused = 0;
            foreach (var bad in new[] { ",\"weather\":\"snow\"", ",\"time\":\"night\"" }) try { Course.Parse(one(bad)); } catch (CourseFormatException) { refused++; }
            Ok(plain.Weather == Weather.Clear && !plain.Evening && wet.Weather == Weather.Rain && wet.Evening && refused == 2, "course: a lesson brings its own weather and time of day");

            // Every lesson is real: its track loads, an authored lesson fits its track, a planned one plans within its range.
            string broken = "";
            foreach (var st in course.Steps)
            {
                try
                {
                    var t = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", st.TrackFile)));
                    if (!st.Planned)
                    {
                        string mine = File.ReadAllText(Path.Combine(sa, "lessons", st.LessonFile));
                        string contract = Path.Combine(root, "packages/sim-contracts/lessons", st.LessonFile);
                        if (File.Exists(contract) && File.ReadAllText(contract) != mine) broken += " " + st.Id + ":lesson differs from sim-contracts";
                        LessonLoader.Parse(mine, t);
                    }
                    else
                    {
                        if (t.Network == null) { broken += " " + st.Id + ":no network"; continue; }
                        for (uint sd = 1; sd <= 5; sd++)
                        {
                            var plan = RoutePlanner.Plan(t, sd, new PlanOptions { MinJunctions = st.MinDecisions, Junctions = st.MaxDecisions, AvoidEarlyDeadEnds = true });
                            int moves = plan.Steps.FindAll(x => x.Id != "finish").Count;
                            if (moves < 1 || moves > st.MaxDecisions) broken += " " + st.Id + ":seed" + sd + " has " + moves + " decisions";
                        }
                    }
                }
                catch (Exception e) { broken += " " + st.Id + ":" + e.Message; }
            }
            Ok(broken == "", "course: every lesson's track loads and its lesson fits it" + broken);

            // A polite driver passes the planned lessons on the town tracks. The roundabouts are driven exit by exit in
            // the "planned lesson" tests and Hela stan in HelaStan (12 lessons); this covers the block and Storgatan.
            string failed = ""; int drives = 0;
            foreach (var st in course.Steps)
            {
                if (!st.Planned || st.TrackFile.Contains("helastan")) continue;
                var t = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", st.TrackFile)));
                bool block = st.TrackFile.Contains("town.block");
                if (t.Carriageways.Count == 0 && !block) continue;   // a roundabout-only track: see above
                for (uint sd = 1; sd <= 3; sd++)
                {
                    var plan = RoutePlanner.Plan(t, sd, new PlanOptions { MinJunctions = st.MinDecisions, Junctions = st.MaxDecisions, AvoidEarlyDeadEnds = true });
                    var sim = new Simulation(t, 1); var run = new LessonRun(plan, sim); run.Observe();
                    var np = block ? Bots.TownPath(plan) : Bots.NetworkPath(t, plan); double doneAt = double.MaxValue;
                    Bots.Polite(sim, np, x => { if (!run.Done) { run.Observe(); if (run.Done) doneAt = x.Time; } },
                                30000, plan.Steps[plan.Steps.Count - 1].TargetZone, np.LastLeg, x => x.Time > doneAt + 1);
                    drives++;
                    if (!run.Passed) failed += " " + st.Id + "/seed" + sd + " score " + run.Score;
                }
            }
            Ok(failed == "" && drives == 12, "course: a polite driver passes every planned lesson (" + drives + " drives)" + failed);

            // Unlocking, from the record only.
            var p = new CourseProgress();
            Func<string> statuses = () => string.Join(",", course.Steps.ConvertAll(s => course.Status(course.Steps.IndexOf(s), p).ToString()));
            Ok(statuses().StartsWith("Open,Locked,Locked") && course.NextUp(p) == 0, "course: at the start only the first lesson is open");
            p.Record("c1.rondell", 60, false);
            Ok(statuses().StartsWith("Open,Locked") && p.Get("c1.rondell").Best == 60 && p.Get("c1.rondell").Attempts == 1, "course: a failed drive is recorded but opens nothing");
            p.Record("c1.rondell", 90, true);
            Ok(statuses().StartsWith("Passed,Open,Locked") && course.NextUp(p) == 1, "course: passing a lesson opens the next one, and that is where to carry on");
            p.Record("c1.rondell", 40, false);
            Ok(p.Passed("c1.rondell") && p.Get("c1.rondell").Best == 90 && p.Get("c1.rondell").Attempts == 3, "course: a worse drive later never takes a pass or a best score away");
            p.Record("c2.rondell-avfarter", 250, true);
            Ok(p.Get("c2.rondell-avfarter").Best == 100, "course: a score is kept within 0-100");

            // Merging two devices, and saving.
            var phone = new CourseProgress(); phone.Record("c1.rondell", 70, false); phone.Record("c1.rondell", 70, false);
            var laptop = new CourseProgress(); laptop.Record("c1.rondell", 95, true); laptop.Record("c3.kvarteret", 50, false);
            var m1 = CourseProgress.Merge(phone, laptop); var m2 = CourseProgress.Merge(laptop, phone);
            Ok(m1.ToJson() == m2.ToJson() && CourseProgress.Merge(m1, phone).ToJson() == m1.ToJson()
               && m1.Get("c1.rondell").Best == 95 && m1.Passed("c1.rondell") && m1.Get("c1.rondell").Attempts == 2,
               "course: merging records is commutative and idempotent, keeping the best, the pass and the most attempts");
            Ok(CourseProgress.Parse(m1.ToJson()).ToJson() == m1.ToJson(), "course: a record survives being saved and read back");
            var hurt = CourseProgress.Parse("{\"v\":1,\"results\":{\"c1.rondell\":{\"best\":80,\"passed\":true,\"attempts\":2},\"c2.x\":{\"best\":\"lots\"}}}");
            Ok(hurt.Passed("c1.rondell") && hurt.Get("c2.x") == null && CourseProgress.Parse("not json").Results.Count == 0 && CourseProgress.Parse(null).Results.Count == 0,
               "course: a damaged save keeps what is readable and drops the rest - it never invents progress");
            bool threw = false; try { Course.Parse("{\"schema\":\"drivesim.course/1\",\"lessons\":[{\"id\":\"a\",\"track\":\"t\",\"title\":{\"sv\":\"a\",\"en\":\"a\"},\"goal\":{\"sv\":\"a\",\"en\":\"a\"},\"min_decisions\":3,\"max_decisions\":2}]}"); } catch (CourseFormatException) { threw = true; }
            Ok(threw, "course: a lesson asking for fewer decisions at most than at least is refused");
        }
    }
}
