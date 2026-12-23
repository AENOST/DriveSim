// The driving course: lessons in order, each unlocked by passing the one before (Kirill, 2026-12-14: "complete
// Lesson 1 -> Lesson 2 unlocked -> ..."; "the system should be easy to extend later").
//
// The lessons are data (StreamingAssets/course/course.json): which track, an authored lesson file or a route the
// instructor plans with so many decisions, and what the lesson trains. Adding a lesson is adding an entry there.
//
// What the learner has done is a record per lesson - best score, passed, attempts - and nothing else. Whether a
// lesson is locked, open or passed is worked out from that record every time (Status), never stored, the same
// rule as the web app's roadmap: a stored "unlocked" flag could disagree with what was actually passed. Records
// merge by max-best / OR-passed / max-attempts, so playing on two devices can never lose a pass.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DriveSim.Sim
{
    /// <summary>What it looks like out there. It belongs to the lesson, never to the learner's settings (Kirill, 2026-12-24). Only a
    /// look so far: rain does not change the grip.</summary>
    public enum Weather { Clear = 0, Rain = 1, Fog = 2 }

    public sealed class CourseStep
    {
        public string Id, TrackFile, LessonFile;   // LessonFile: an authored lesson; null = the instructor plans a route
        public string TitleSv, TitleEn, GoalSv, GoalEn;
        public int MinDecisions, MaxDecisions;
        public Weather Weather; public bool Evening;   // "weather": clear (when left out), rain or fog; "time": day (when left out) or evening
        public bool Planned { get { return LessonFile == null; } }
        public string Title(bool sv) { return sv ? TitleSv : TitleEn; }
        public string Goal(bool sv) { return sv ? GoalSv : GoalEn; }
    }

    public enum StepStatus { Locked, Open, Passed }

    public sealed class StepResult { public int Best, Attempts; public bool Passed; }

    public sealed class CourseFormatException : Exception { public CourseFormatException(string m) : base(m) { } }

    public sealed class Course
    {
        public readonly List<CourseStep> Steps = new List<CourseStep>();

        public static Course Parse(string json)
        {
            var c = new Course();
            Dictionary<string, object> root;
            try { root = Json.Obj(Json.Parse(json), "course"); }
            catch (Exception e) { throw new CourseFormatException("course: " + e.Message); }
            object v;
            if (!root.TryGetValue("schema", out v) || Json.Str(v, "schema") != "drivesim.course/1") throw new CourseFormatException("course: schema must be drivesim.course/1");
            foreach (var o in Json.Arr(Json.Get(root, "lessons", "course"), "lessons"))
            {
                var d = Json.Obj(o, "lesson");
                var title = Json.Obj(Json.Get(d, "title", "lesson"), "title");
                var goal = Json.Obj(Json.Get(d, "goal", "lesson"), "goal");
                var s = new CourseStep
                {
                    Id = Json.Str(Json.Get(d, "id", "lesson"), "id"),
                    TrackFile = Json.Str(Json.Get(d, "track", "lesson"), "track"),
                    LessonFile = d.TryGetValue("lesson", out v) && v != null ? Json.Str(v, "lesson") : null,
                    TitleSv = Json.Str(Json.Get(title, "sv", "title"), "sv"), TitleEn = Json.Str(Json.Get(title, "en", "title"), "en"),
                    GoalSv = Json.Str(Json.Get(goal, "sv", "goal"), "sv"), GoalEn = Json.Str(Json.Get(goal, "en", "goal"), "en"),
                };
                if (s.Planned)
                {
                    s.MinDecisions = (int)Json.Num(Json.Get(d, "min_decisions", "lesson " + s.Id), "min_decisions");
                    s.MaxDecisions = (int)Json.Num(Json.Get(d, "max_decisions", "lesson " + s.Id), "max_decisions");
                    if (s.MinDecisions < 1 || s.MaxDecisions < s.MinDecisions) throw new CourseFormatException("lesson " + s.Id + ": need 1 <= min_decisions <= max_decisions");
                }
                string weather = d.TryGetValue("weather", out v) && v != null ? Json.Str(v, "weather") : "clear", time = d.TryGetValue("time", out v) && v != null ? Json.Str(v, "time") : "day";
                if (weather == "rain") s.Weather = Weather.Rain; else if (weather == "fog") s.Weather = Weather.Fog;
                else if (weather != "clear") throw new CourseFormatException("lesson " + s.Id + ": weather must be clear, rain or fog");
                if (time != "day" && time != "evening") throw new CourseFormatException("lesson " + s.Id + ": time must be day or evening");
                s.Evening = time == "evening";
                if (c.Steps.Exists(x => x.Id == s.Id)) throw new CourseFormatException("duplicate lesson id " + s.Id);
                c.Steps.Add(s);
            }
            if (c.Steps.Count == 0) throw new CourseFormatException("course: no lessons");
            return c;
        }

        public CourseStep Find(string id) { return Steps.Find(s => s.Id == id); }

        /// <summary>Locked until the lesson before it is passed; the first is always open. From the record only.</summary>
        public StepStatus Status(int i, CourseProgress p)
        {
            if (p.Passed(Steps[i].Id)) return StepStatus.Passed;
            return i == 0 || p.Passed(Steps[i - 1].Id) ? StepStatus.Open : StepStatus.Locked;
        }

        /// <summary>Where to carry on: the first open lesson not yet passed, else the last one.</summary>
        public int NextUp(CourseProgress p)
        {
            for (int i = 0; i < Steps.Count; i++) if (Status(i, p) == StepStatus.Open) return i;
            return Steps.Count - 1;
        }
    }

    public sealed class CourseProgress
    {
        public readonly Dictionary<string, StepResult> Results = new Dictionary<string, StepResult>();

        public bool Passed(string id) { StepResult r; return Results.TryGetValue(id, out r) && r.Passed; }
        public StepResult Get(string id) { StepResult r; return Results.TryGetValue(id, out r) ? r : null; }

        /// <summary>A finished, graded drive of a lesson. An aborted drive is not recorded at all.</summary>
        public void Record(string id, int score, bool passed)
        {
            StepResult r;
            if (!Results.TryGetValue(id, out r)) Results[id] = r = new StepResult();
            r.Best = Math.Max(r.Best, Math.Max(0, Math.Min(100, score)));
            r.Passed = r.Passed || passed;
            r.Attempts++;
        }

        /// <summary>Commutative and idempotent: the higher best, a pass on either side, the higher attempt count.</summary>
        public static CourseProgress Merge(CourseProgress a, CourseProgress b)
        {
            var m = new CourseProgress();
            foreach (var src in new[] { a, b })
                foreach (var kv in src.Results)
                {
                    StepResult r;
                    if (!m.Results.TryGetValue(kv.Key, out r)) m.Results[kv.Key] = r = new StepResult();
                    r.Best = Math.Max(r.Best, kv.Value.Best); r.Passed = r.Passed || kv.Value.Passed; r.Attempts = Math.Max(r.Attempts, kv.Value.Attempts);
                }
            return m;
        }

        public string ToJson()
        {
            var sb = new StringBuilder("{\"v\":1,\"results\":{");
            bool first = true;
            var keys = new List<string>(Results.Keys); keys.Sort(StringComparer.Ordinal);
            foreach (var k in keys)
            {
                var r = Results[k];
                if (!first) sb.Append(','); first = false;
                sb.Append(Json.Write(k)).Append(":{\"best\":").Append(r.Best.ToString(CultureInfo.InvariantCulture))
                  .Append(",\"passed\":").Append(r.Passed ? "true" : "false").Append(",\"attempts\":").Append(r.Attempts.ToString(CultureInfo.InvariantCulture)).Append('}');
            }
            return sb.Append("}}").ToString();
        }

        /// <summary>Reads a saved record. Anything malformed is dropped entry by entry; a broken save starts empty
        /// rather than inventing progress.</summary>
        public static CourseProgress Parse(string json)
        {
            var p = new CourseProgress();
            if (string.IsNullOrEmpty(json)) return p;
            try
            {
                var root = Json.Obj(Json.Parse(json), "progress");
                foreach (var kv in Json.Obj(Json.Get(root, "results", "progress"), "results"))
                {
                    try
                    {
                        var d = Json.Obj(kv.Value, "result");
                        p.Results[kv.Key] = new StepResult
                        {
                            Best = Math.Max(0, Math.Min(100, (int)Json.Num(Json.Get(d, "best", "result"), "best"))),
                            Passed = Json.Bool(Json.Get(d, "passed", "result"), "passed"),
                            Attempts = Math.Max(0, (int)Json.Num(Json.Get(d, "attempts", "result"), "attempts")),
                        };
                    }
                    catch (Exception) { /* one bad entry: skip it */ }
                }
            }
            catch (Exception) { return new CourseProgress(); }
            return p;
        }
    }
}
