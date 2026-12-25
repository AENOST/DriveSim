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
            var course = CourseOf(root);
            Ok(course.Steps.Count >= 5 && course.Steps[0].Id == "c1.rondell", "course: " + course.Steps.Count + " lessons load, starting with the roundabout");

            // Weather belongs to the lesson: a clear day when left out, and a misspelt one is refused, not guessed.
            Func<string, string> one = extra => "{\"schema\":\"drivesim.course/1\",\"lessons\":[{\"id\":\"a\",\"track\":\"t\",\"lesson\":\"l\",\"title\":{\"sv\":\"\",\"en\":\"\"},\"goal\":{\"sv\":\"\",\"en\":\"\"}" + extra + "}]}";
            var plain = Course.Parse(one("")).Steps[0]; var wet = Course.Parse(one(",\"weather\":\"rain\",\"time\":\"evening\"")).Steps[0]; int refused = 0;
            foreach (var bad in new[] { ",\"weather\":\"snow\"", ",\"time\":\"night\"" }) try { Course.Parse(one(bad)); } catch (CourseFormatException) { refused++; }
            Ok(plain.Weather == Weather.Clear && !plain.Evening && wet.Weather == Weather.Rain && wet.Evening && refused == 2, "course: a lesson brings its own weather and time of day");

            // The teacher's introduction: every lesson has one, and it speaks of the weather the lesson really has.
            string off = "";
            foreach (var st in course.Steps)
            {
                string all = string.Join(" ", st.IntroSv).ToLowerInvariant();
                foreach (var lang in new[] { st.IntroSv, st.IntroEn }) foreach (var line in lang) if (line.Length > 90) off += " too long for a phone: " + line;
                if (st.IntroSv.Length < 2 || all.Contains("dimma") != (st.Weather == Weather.Fog) || all.Contains("regnar") != (st.Weather == Weather.Rain) || all.Contains("kväll") != st.Evening) off += " " + st.Id;
            }
            Ok(off == "", "intro: every lesson has one that matches its weather and time of day" + off);
            Ok(plain.IntroSv.Length == 0 && course.IntroPhrases("sv")["intro-c1-rondell-1"] == course.Steps[0].IntroSv[0], "intro: may be left out, and each line has a clip name");
            bool uneven = false;
            try { Course.Parse(one(",\"intro\":{\"sv\":[\"a\",\"b\"],\"en\":[\"a\"]}")); } catch (CourseFormatException) { uneven = true; }
            Ok(uneven, "intro: a line missing in one language is refused");
            var talk = new LessonIntro(new[] { "ett", "två" }); int news = 0; double took = 0;
            while (!talk.Done && took < 60) { if (talk.Step(0.02, took < 5, false)) news++; took += 0.02; }
            Ok(news == 1 && took > 7.9 && took < 8.2, "intro: a line waits for its clip and for the reader, then the drive starts by itself (" + took.ToString("0.0") + " s)");
            var eager = new LessonIntro(new[] { "ett", "två" });
            eager.Step(0.02, true, true); bool held = eager.Done; eager.Step(0.02, true, false); eager.Step(0.02, true, true);
            Ok(!held && eager.Done, "intro: pressing the accelerator ends it, a pedal held since before does not");

            // The learner starts the car: brake, start button, D. Nothing goes on by itself or in the wrong order.
            var car = new CarStart();
            for (int i = 0; i < 500; i++) car.Do(0.02, false, false, i % 50 == 0);
            Ok(car.Step == CarStartStep.Off && car.Asking == CarStart.AskStart, "start: the car waits for the learner, and D does nothing with the engine off");
            bool told = car.Do(0.02, false, true, false), again = car.Do(0.02, false, true, false);
            Ok(told && !again && car.Step == CarStartStep.Off && car.Asking == CarStart.AskBrake, "start: without the brake it does not start, and the instructor says why, once");
            car.Do(0.02, true, false, false); car.Do(0.02, false, true, false);
            Ok(car.FootOnBrake && car.Step == CarStartStep.Cranking && car.Asking == null, "start: a press on the brake holds, so one finger can press start next");
            double crank = 0; while (!car.Do(0.02, false, false, true) && crank < 5) crank += 0.02;
            Ok(car.Step == CarStartStep.Park && car.Asking == CarStart.AskGear && crank < 1.5, "start: D is asked for once the engine runs (" + crank.ToString("0.0") + " s), not before");
            car.Do(0.02, false, false, true);
            Ok(car.Step == CarStartStep.Drive && car.Asking == null && !car.FootOnBrake, "start: D, and the drive can begin");

            // Every lesson is real: its track loads, an authored lesson fits its track, a planned one plans within its range.
            string broken = "";
            foreach (var st in course.Steps)
            {
                try
                {
                    var t = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", st.TrackFile)));
                    st.Drive.Prepare(t); if (t.ChildrenFactId != null) ChildrenNear.Place(t, 1); if (t.HiddenFactId != null) HiddenPeople.Park(t, 1); if (t.BusFactId != null) StandingBuses.Place(t, 1);   // the route is planned past them
                    if (st.Compares) { if (ImpairedDrive.StretchM(t, st.Drive.Friction) < 500) broken += " " + st.Id + ":too short a stretch"; }
                    else if (!st.Planned)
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
                            var plan = RoutePlanner.Plan(t, sd, st.Drive.Plan());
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
                if (!st.Planned || st.Theme || st.TrackFile.Contains("helastan")) continue;   // the themes: ThemeLessons
                var t = TrackLoader.Parse(File.ReadAllText(Path.Combine(sa, "tracks", st.TrackFile)));
                bool block = st.TrackFile.Contains("town.block");
                if (t.Carriageways.Count == 0 && !block) continue;   // a roundabout-only track: see above
                for (uint sd = 1; sd <= 3; sd++)
                {
                    var plan = RoutePlanner.Plan(t, sd, st.Drive.Plan());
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
