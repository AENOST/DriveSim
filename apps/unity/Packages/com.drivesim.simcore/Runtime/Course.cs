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
//
// After the course come the themes (Kirill, 2026-12-24: "today we're going in the fog. You have to adapt to the
// weather"): one subject each, "theme": true, open from the start and in any order. A theme takes its track and its
// conditions from a roadmap drive ("scenario": an id in scenarios.json) or states them itself, in the same words. One that
// compares two laps (alcohol, slippery road) has no points and is never recorded.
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
        /// <summary>What the teacher says before the learner drives off, one line at a time ("intro"). Empty when left out.</summary>
        public string[] IntroSv = new string[0], IntroEn = new string[0];
        public string[] Intro(bool sv) { return sv ? IntroSv : IntroEn; }
        /// <summary>The voice clip for a line of the intro, e.g. intro-c1-rondell-1. No dots, for the reason in LessonText.Key.</summary>
        public string IntroKey(int line) { return "intro-" + Id.Replace('.', '-') + "-" + (line + 1); }
        /// <summary>Open from the start, outside the order of the course.</summary>
        public bool Theme;
        /// <summary>What the lesson asks for beyond its track: where it starts, how far one sees, and so on. Never null.</summary>
        public Scenario Drive = new Scenario();
        /// <summary>Planned: the instructor plans a route. Compares: the same stretch twice, no route and no points.</summary>
        public bool Planned { get { return LessonFile == null && !Compares; } }
        public bool Compares { get { return Drive.Compares; } }
        public string Title(bool sv) { return sv ? TitleSv : TitleEn; }
        public string Goal(bool sv) { return sv ? GoalSv : GoalEn; }
    }

    /// <summary>Steps through the teacher's introduction. A line stays long enough to be read, and until its clip has been
    /// heard. Pressing the accelerator ends it: the learner is ready to drive.</summary>
    public sealed class LessonIntro
    {
        readonly string[] lines; double shown; bool gasUp;
        public int Line { get; private set; }
        public bool Done { get { return Line >= lines.Length; } }

        public LessonIntro(string[] lines) { this.lines = lines; }

        public static double ReadSeconds(string line) { return Math.Max(3.0, 1.2 + line.Length * 0.065); }
        public void Skip() { Line = lines.Length; }

        /// <summary>True when a new line has come up.</summary>
        public bool Step(double dt, bool speaking, bool gas)
        {
            if (Done) return false;
            if (!gas) gasUp = true;   // held since before the intro is not an answer to it
            else if (gasUp) { Skip(); return false; }
            shown += dt;
            if (speaking || shown < ReadSeconds(lines[Line])) return false;
            Line++; shown = 0;
            return !Done;
        }
    }

    public enum StepStatus { Locked, Open, Passed }

    public sealed class StepResult { public int Best, Attempts; public bool Passed; }

    public sealed class CourseFormatException : Exception { public CourseFormatException(string m) : base(m) { } }

    public sealed class Course
    {
        public readonly List<CourseStep> Steps = new List<CourseStep>();

        /// <summary>drives: scenarios.json, for the lessons that name a roadmap drive.</summary>
        public static Course Parse(string json, ScenarioList drives = null)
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
                    LessonFile = d.TryGetValue("lesson", out v) && v != null ? Json.Str(v, "lesson") : null,
                    TitleSv = Json.Str(Json.Get(title, "sv", "title"), "sv"), TitleEn = Json.Str(Json.Get(title, "en", "title"), "en"),
                    GoalSv = Json.Str(Json.Get(goal, "sv", "goal"), "sv"), GoalEn = Json.Str(Json.Get(goal, "en", "goal"), "en"),
                };
                string where = "lesson " + s.Id;
                s.Theme = d.TryGetValue("theme", out v) && Json.Bool(v, "theme");
                if (d.TryGetValue("scenario", out v))
                {
                    string sid = Json.Str(v, "scenario");
                    s.Drive = drives != null ? drives.Find(sid) : null;
                    if (s.Drive == null || !s.Drive.Ready) throw new CourseFormatException(where + ": no ready scenario " + sid);
                    foreach (var own in new[] { "track", "lesson", "weather", "time", "min_decisions", "max_decisions", "start" })
                        if (d.ContainsKey(own)) throw new CourseFormatException(where + ": " + own + " comes from the scenario");
                    s.TrackFile = s.Drive.TrackFile;
                }
                else
                {
                    s.TrackFile = Json.Str(Json.Get(d, "track", "lesson"), "track");
                    if (s.LessonFile != null) s.Drive.ReadLook(d, where); else s.Drive.ReadConditions(d, where);
                }
                s.MinDecisions = s.Drive.MinDecisions; s.MaxDecisions = s.Drive.MaxDecisions; s.Evening = s.Drive.Evening;
                s.Weather = s.Drive.Weather == "rain" ? Weather.Rain : s.Drive.Weather == "fog" ? Weather.Fog : Weather.Clear;
                if (d.TryGetValue("intro", out v) && v != null)
                {
                    var intro = Json.Obj(v, "intro");
                    s.IntroSv = Lines(intro, "sv", s.Id); s.IntroEn = Lines(intro, "en", s.Id);
                    if (s.IntroSv.Length != s.IntroEn.Length) throw new CourseFormatException("lesson " + s.Id + ": the intro needs the same number of lines in sv and en");
                }
                if (c.Steps.Exists(x => x.Id == s.Id)) throw new CourseFormatException("duplicate lesson id " + s.Id);
                c.Steps.Add(s);
            }
            if (c.Steps.Count == 0) throw new CourseFormatException("course: no lessons");
            return c;
        }

        static string[] Lines(Dictionary<string, object> intro, string lang, string id)
        {
            var a = Json.Arr(Json.Get(intro, lang, "intro of " + id), "intro." + lang);
            var lines = new string[a.Count];
            for (int i = 0; i < lines.Length; i++)
            {
                lines[i] = Json.Str(a[i], "intro." + lang);
                if (lines[i].Trim().Length == 0) throw new CourseFormatException("lesson " + id + ": empty intro line");
            }
            return lines;
        }

        /// <summary>The intro lines of every lesson, clip key -> text: the instructor's lines that are not in LessonText.</summary>
        public SortedDictionary<string, string> IntroPhrases(string lang)
        {
            var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var s in Steps) { var lines = s.Intro(lang != "en"); for (int i = 0; i < lines.Length; i++) map.Add(s.IntroKey(i), lines[i]); }
            return map;
        }

        public CourseStep Find(string id) { return Steps.Find(s => s.Id == id); }

        /// <summary>Locked until the lesson before it is passed; the first, and every theme, is always open. From the record only.</summary>
        public StepStatus Status(int i, CourseProgress p)
        {
            if (p.Passed(Steps[i].Id)) return StepStatus.Passed;
            return i == 0 || Steps[i].Theme || p.Passed(Steps[i - 1].Id) ? StepStatus.Open : StepStatus.Locked;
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
