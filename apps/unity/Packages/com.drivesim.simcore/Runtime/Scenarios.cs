// Guided driving scenarios (ADR-0016): passing a roadmap level opens the scenario placed after it:
// the level in "after", or the area's chapter test when it names none.
//
// The same rules as packages/core/src/scenarios.js, tested against the same fixture
// (packages/sim-contracts/fixtures/scenario-status.json). Nothing is stored: the state is worked out every time
// from two records - the learner document's `levels` (theory, written by the web app) and the scenario progress
// (driving, a CourseProgress keyed by scenario id).
//
//   Planned   - not ready; can never be started, whatever the records say
//   Locked    - no recorded pass of the level it comes after; a recorded drive does not unlock it
//   Completed - unlocked and a graded drive was recorded as passed
//   Available - unlocked, not passed yet
//
// The game checks CanStart itself before a drive, so an old or edited menu cannot open a locked scenario.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public enum ScenarioStatus { Planned, Locked, Available, Completed }

    public sealed class Scenario
    {
        public string Id, Area, After, TrackFile, TitleSv, TitleEn, GoalSv, GoalEn;
        public bool Ready;
        public int MinDecisions, MaxDecisions;
        /// <summary>What it looks like: "clear", "rain" or "fog", as in course.json. Day unless Evening.</summary>
        public string Weather = "clear"; public bool Evening;
        /// <summary>Where the drive starts, when not where the track says (Track.StartOn).</summary>
        public string StartRoad; public double StartAtM;
        /// <summary>The way must have this many metres at this limit or higher (0 = does not matter).</summary>
        public double FastKmh, MinFastM;
        /// <summary>How far the driver sees, in metres, and the rule it is judged by (Sight.cs); 0 = not judged.</summary>
        public double SightM; public string SightFactId;

        /// <summary>In the dark: from how far someone without a reflector is seen, and the rule it is judged by; 0 = not judged.</summary>
        public double DarkSeenM; public string DarkFactId; public int MinCrossings;

        /// <summary>A drive that compares two laps, the second with this delay and blur (ImpairedDrive.cs). No route, no points,
        /// nothing recorded; null-like 0 on every other drive.</summary>
        public double DelayS, Blur; public int Stops;
        public bool Compares { get { return DelayS > 0; } }

        /// <summary>Puts the drive's own conditions on a freshly loaded track, before the Simulation is made.</summary>
        public void Prepare(Track t)
        {
            if (StartRoad != null) t.StartOn(StartRoad, StartAtM);
            t.SightM = SightM; t.SightFactId = SightFactId; t.DarkSeenM = DarkSeenM; t.DarkFactId = DarkFactId;
        }

        public PlanOptions Plan()
        {
            return new PlanOptions { MinJunctions = MinDecisions, Junctions = MaxDecisions, AvoidEarlyDeadEnds = true, FastKmh = FastKmh, MinFastM = MinFastM, MinCrossings = MinCrossings };
        }
        public readonly List<string> Facts = new List<string>();
    }

    public sealed class ScenarioList
    {
        public readonly List<Scenario> All = new List<Scenario>();

        public Scenario Find(string id) { return All.Find(s => s.Id == id); }

        /// <summary>The scenarios of a theory area, in roadmap order. Empty when the area has no driving exercise.</summary>
        public List<Scenario> ForArea(string area) { return All.FindAll(s => s.Area == area); }

        public static ScenarioList Parse(string json)
        {
            var list = new ScenarioList();
            Dictionary<string, object> root;
            try { root = Json.Obj(Json.Parse(json), "scenarios"); }
            catch (Exception e) { throw new CourseFormatException("scenarios: " + e.Message); }
            object v;
            if (!root.TryGetValue("schema", out v) || Json.Str(v, "schema") != "drivesim.scenarios/1") throw new CourseFormatException("scenarios: schema must be drivesim.scenarios/1");
            foreach (var o in Json.Arr(Json.Get(root, "scenarios", "scenarios"), "scenarios"))
            {
                var d = Json.Obj(o, "scenario");
                var title = Json.Obj(Json.Get(d, "title", "scenario"), "title");
                var goal = Json.Obj(Json.Get(d, "goal", "scenario"), "goal");
                var s = new Scenario
                {
                    Id = Json.Str(Json.Get(d, "id", "scenario"), "id"),
                    Area = Json.Str(Json.Get(d, "area", "scenario"), "area"),
                    Ready = Json.Str(Json.Get(d, "status", "scenario"), "status") == "ready",
                    TitleSv = Json.Str(Json.Get(title, "sv", "title"), "sv"), TitleEn = Json.Str(Json.Get(title, "en", "title"), "en"),
                    GoalSv = Json.Str(Json.Get(goal, "sv", "goal"), "sv"), GoalEn = Json.Str(Json.Get(goal, "en", "goal"), "en"),
                };
                if (d.TryGetValue("after", out v)) s.After = Json.Str(v, "after");
                foreach (var f in Json.Arr(Json.Get(d, "facts", "scenario " + s.Id), "facts")) s.Facts.Add(Json.Str(f, "fact"));
                if (s.Ready)
                {
                    s.TrackFile = Json.Str(Json.Get(d, "track", "scenario " + s.Id), "track");
                    if (d.TryGetValue("impaired", out v))
                    {
                        var im = Json.Obj(v, "impaired");
                        s.DelayS = Json.Num(Json.Get(im, "delay_s", "impaired"), "delay_s"); s.Blur = Json.Num(Json.Get(im, "blur", "impaired"), "blur"); s.Stops = (int)Json.Num(Json.Get(im, "stops", "impaired"), "stops");
                        if (s.DelayS <= 0 || s.DelayS > 2 || s.Blur < 0 || s.Blur > 1 || s.Stops < ImpairedDrive.MinStops) throw new CourseFormatException("scenario " + s.Id + ": impaired needs 0 < delay_s <= 2, blur 0-1 and at least " + ImpairedDrive.MinStops + " stops");
                    }
                    else {
                    s.MinDecisions = (int)Json.Num(Json.Get(d, "min_decisions", "scenario " + s.Id), "min_decisions");
                    s.MaxDecisions = (int)Json.Num(Json.Get(d, "max_decisions", "scenario " + s.Id), "max_decisions");
                    if (s.MinDecisions < 1 || s.MaxDecisions < s.MinDecisions) throw new CourseFormatException("scenario " + s.Id + ": need 1 <= min_decisions <= max_decisions");
                    }
                }
                string time = d.TryGetValue("time", out v) ? Json.Str(v, "time") : "day";
                if (d.TryGetValue("weather", out v)) s.Weather = Json.Str(v, "weather");
                if (s.Weather != "clear" && s.Weather != "rain" && s.Weather != "fog") throw new CourseFormatException("scenario " + s.Id + ": weather must be clear, rain or fog");
                if (time != "day" && time != "evening") throw new CourseFormatException("scenario " + s.Id + ": time must be day or evening");
                s.Evening = time == "evening";
                if (d.TryGetValue("start", out v))
                {
                    var st = Json.Obj(v, "start");
                    s.StartRoad = Json.Str(Json.Get(st, "road", "start"), "road"); s.StartAtM = Json.Num(Json.Get(st, "at_m", "start"), "at_m");
                }
                if (d.TryGetValue("fast_road", out v))
                {
                    var fr = Json.Obj(v, "fast_road");
                    s.FastKmh = Json.Num(Json.Get(fr, "kmh", "fast_road"), "kmh"); s.MinFastM = Json.Num(Json.Get(fr, "min_m", "fast_road"), "min_m");
                }
                if (d.TryGetValue("sight", out v))
                {
                    var si = Json.Obj(v, "sight");
                    s.SightM = Json.Num(Json.Get(si, "visibility_m", "sight"), "visibility_m"); s.SightFactId = Json.Str(Json.Get(si, "fact", "sight"), "fact");
                    if (s.SightM <= 0) throw new CourseFormatException("scenario " + s.Id + ": visibility_m must be above 0");
                }
                if (d.TryGetValue("dark_crossings", out v))
                {
                    var dc = Json.Obj(v, "dark_crossings");
                    s.DarkSeenM = Json.Num(Json.Get(dc, "seen_m", "dark_crossings"), "seen_m"); s.DarkFactId = Json.Str(Json.Get(dc, "fact", "dark_crossings"), "fact");
                    s.MinCrossings = (int)Json.Num(Json.Get(dc, "min", "dark_crossings"), "min");
                    if (s.DarkSeenM <= 0 || s.MinCrossings < 1 || !s.Evening) throw new CourseFormatException("scenario " + s.Id + ": dark_crossings needs seen_m above 0, min of at least 1 and time evening");
                }
                if (list.All.Exists(x => x.Id == s.Id)) throw new CourseFormatException("duplicate scenario id " + s.Id);
                list.All.Add(s);
            }
            return list;
        }
    }

    public static class ScenarioRules
    {
        /// <summary>The roadmap's chapter-test id for an area (packages/core/src/roadmap.js examId).</summary>
        public static string ExamId(string area) { return "rm." + area + ".exam"; }

        /// <summary>The roadmap level that opens a scenario.</summary>
        public static string OpensAfter(Scenario s) { return s.After ?? ExamId(s.Area); }

        /// <summary>The level ids in a learner document's `levels` object that carry a strict boolean `passed: true`.
        /// Anything malformed counts as not passed, so a broken record locks rather than unlocks.</summary>
        public static HashSet<string> PassedLevels(string levelsJson)
        {
            var passed = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(levelsJson)) return passed;
            try
            {
                var parsed = Json.Parse(levelsJson);
                if (!(parsed is Dictionary<string, object>)) return passed;
                foreach (var kv in (Dictionary<string, object>)parsed)
                {
                    var rec = kv.Value as Dictionary<string, object>;
                    object p;
                    if (rec != null && rec.TryGetValue("passed", out p) && p is bool && (bool)p) passed.Add(kv.Key);
                }
            }
            catch (Exception) { return new HashSet<string>(StringComparer.Ordinal); }
            return passed;
        }

        public static ScenarioStatus Status(Scenario s, ICollection<string> passedLevels, CourseProgress progress)
        {
            if (s == null || !s.Ready) return ScenarioStatus.Planned;
            if (passedLevels == null || !passedLevels.Contains(OpensAfter(s))) return ScenarioStatus.Locked;
            return progress != null && progress.Passed(s.Id) ? ScenarioStatus.Completed : ScenarioStatus.Available;
        }

        /// <summary>Whether a drive may start: ready and unlocked. A completed scenario may be driven again.</summary>
        public static bool CanStart(Scenario s, ICollection<string> passedLevels)
        {
            var st = Status(s, passedLevels, null);
            return st == ScenarioStatus.Available;
        }
    }
}
