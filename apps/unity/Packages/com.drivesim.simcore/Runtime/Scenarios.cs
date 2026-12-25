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
        /// <summary>And this many where it is lower ("then_slower_m").</summary>
        public double MinSlowM;
        /// <summary>How far the driver sees, in metres, and the rule it is judged by (Sight.cs); 0 = not judged.</summary>
        public double SightM; public string SightFactId;

        /// <summary>In the dark: from how far someone without a reflector is seen, and the rule it is judged by; 0 = not judged.</summary>
        public double DarkSeenM; public string DarkFactId; public int MinCrossings;
        /// <summary>Vans hide the crossings (HiddenPeople.cs), judged by this rule; null = no vans.</summary>
        public string HiddenFactId;
        /// <summary>Children by the road (ChildrenNear.cs), judged by this rule; null = none.</summary>
        public string ChildrenFactId; public int MinChildren;
        /// <summary>Buses standing at the side of the road (StandingBus.cs), judged by this rule; null = none.</summary>
        public string BusFactId;

        /// <summary>A drive that compares two laps, the second with this delay and blur, or on a road this slippery
        /// (ImpairedDrive.cs). No route, no points, nothing recorded; null-like 0 on every other drive.</summary>
        public double DelayS, Blur, Friction; public int Stops;
        public bool Compares { get { return DelayS > 0 || Friction > 0; } }

        /// <summary>Puts the drive's own conditions on a freshly loaded track, before the Simulation is made.</summary>
        public void Prepare(Track t)
        {
            if (StartRoad != null) t.StartOn(StartRoad, StartAtM);
            t.SightM = SightM; t.SightFactId = SightFactId; t.DarkSeenM = DarkSeenM; t.DarkFactId = DarkFactId; t.HiddenFactId = HiddenFactId; t.ChildrenFactId = ChildrenFactId; t.BusFactId = BusFactId;
        }

        /// <summary>The same on a copy: the track itself is not touched, so the next lesson on it is an ordinary one.</summary>
        public Track On(Track shared) { var t = shared.ForDrive(); Prepare(t); return t; }

        public PlanOptions Plan()
        {
            return new PlanOptions { MinJunctions = MinDecisions, Junctions = MaxDecisions, AvoidEarlyDeadEnds = true, FastKmh = FastKmh, MinFastM = MinFastM, MinSlowM = MinSlowM, MinCrossings = MinCrossings, MinChildren = MinChildren };
        }
        public readonly List<string> Facts = new List<string>();

        /// <summary>The weather and the time of day.</summary>
        public void ReadLook(Dictionary<string, object> d, string where)
        {
            object v;
            if (d.TryGetValue("weather", out v)) Weather = Json.Str(v, "weather");
            if (Weather != "clear" && Weather != "rain" && Weather != "fog") throw new CourseFormatException(where + ": weather must be clear, rain or fog");
            string time = d.TryGetValue("time", out v) ? Json.Str(v, "time") : "day";
            if (time != "day" && time != "evening") throw new CourseFormatException(where + ": time must be day or evening");
            Evening = time == "evening";
        }

        /// <summary>What a drive asks for beyond its track. The same words in scenarios.json and in course.json.</summary>
        public void ReadConditions(Dictionary<string, object> d, string where)
        {
            object v;
            ReadLook(d, where);
            if (d.TryGetValue("impaired", out v))
            {
                var im = Json.Obj(v, "impaired");
                DelayS = Json.Num(Json.Get(im, "delay_s", "impaired"), "delay_s"); Blur = Json.Num(Json.Get(im, "blur", "impaired"), "blur"); Stops = (int)Json.Num(Json.Get(im, "stops", "impaired"), "stops");
                if (DelayS <= 0 || DelayS > 2 || Blur < 0 || Blur > 1 || Stops < ImpairedDrive.MinStops) throw new CourseFormatException(where + ": impaired needs 0 < delay_s <= 2, blur 0-1 and at least " + ImpairedDrive.MinStops + " stops");
            }
            if (d.TryGetValue("slippery", out v))
            {
                var sl = Json.Obj(v, "slippery");
                Friction = Json.Num(Json.Get(sl, "friction", "slippery"), "friction"); Stops = (int)Json.Num(Json.Get(sl, "stops", "slippery"), "stops");
                if (DelayS > 0 || Friction <= 0 || Friction >= 1 || Stops < ImpairedDrive.MinStops) throw new CourseFormatException(where + ": slippery needs 0 < friction < 1, at least " + ImpairedDrive.MinStops + " stops, and no impaired beside it");
            }
            if (!Compares)
            {
                MinDecisions = (int)Json.Num(Json.Get(d, "min_decisions", where), "min_decisions");
                MaxDecisions = (int)Json.Num(Json.Get(d, "max_decisions", where), "max_decisions");
                if (MinDecisions < 1 || MaxDecisions < MinDecisions) throw new CourseFormatException(where + ": need 1 <= min_decisions <= max_decisions");
            }
            if (d.TryGetValue("start", out v))
            {
                var st = Json.Obj(v, "start");
                StartRoad = Json.Str(Json.Get(st, "road", "start"), "road"); StartAtM = Json.Num(Json.Get(st, "at_m", "start"), "at_m");
            }
            if (Compares && StartRoad == null) throw new CourseFormatException(where + ": a drive that compares two laps needs a start");
            if (d.TryGetValue("fast_road", out v))
            {
                var fr = Json.Obj(v, "fast_road");
                FastKmh = Json.Num(Json.Get(fr, "kmh", "fast_road"), "kmh"); MinFastM = Json.Num(Json.Get(fr, "min_m", "fast_road"), "min_m");
                object slower; if (fr.TryGetValue("then_slower_m", out slower)) MinSlowM = Json.Num(slower, "then_slower_m");
            }
            if (d.TryGetValue("min_crossings", out v)) MinCrossings = (int)Json.Num(v, "min_crossings");
            if (d.TryGetValue("sight", out v))
            {
                var si = Json.Obj(v, "sight");
                SightM = Json.Num(Json.Get(si, "visibility_m", "sight"), "visibility_m"); SightFactId = Json.Str(Json.Get(si, "fact", "sight"), "fact");
                if (SightM <= 0) throw new CourseFormatException(where + ": visibility_m must be above 0");
            }
            if (d.TryGetValue("hidden_crossings", out v))
            {
                var hc = Json.Obj(v, "hidden_crossings"); HiddenFactId = Json.Str(Json.Get(hc, "fact", "hidden_crossings"), "fact");
                MinChildren = (int)Json.Num(Json.Get(hc, "min", "hidden_crossings"), "min");
                if (MinChildren < 1) throw new CourseFormatException(where + ": hidden_crossings needs min of at least 1");
            }
            if (d.TryGetValue("children_near", out v))
            {
                var cn = Json.Obj(v, "children_near"); ChildrenFactId = Json.Str(Json.Get(cn, "fact", "children_near"), "fact");
                MinChildren = (int)Json.Num(Json.Get(cn, "min", "children_near"), "min");
                if (MinChildren < 1 || HiddenFactId != null) throw new CourseFormatException(where + ": children_near needs min of at least 1, and no hidden_crossings beside it");
            }
            if (d.TryGetValue("standing_buses", out v))
            {
                var sb = Json.Obj(v, "standing_buses"); BusFactId = Json.Str(Json.Get(sb, "fact", "standing_buses"), "fact");
                MinChildren = (int)Json.Num(Json.Get(sb, "min", "standing_buses"), "min");
                if (MinChildren < 1 || ChildrenFactId != null || HiddenFactId != null) throw new CourseFormatException(where + ": standing_buses needs min of at least 1, and no children_near or hidden_crossings beside it");
            }
            if (d.TryGetValue("dark_crossings", out v))
            {
                var dc = Json.Obj(v, "dark_crossings");
                DarkSeenM = Json.Num(Json.Get(dc, "seen_m", "dark_crossings"), "seen_m"); DarkFactId = Json.Str(Json.Get(dc, "fact", "dark_crossings"), "fact");
                MinCrossings = (int)Json.Num(Json.Get(dc, "min", "dark_crossings"), "min");
                if (DarkSeenM <= 0 || MinCrossings < 1 || !Evening) throw new CourseFormatException(where + ": dark_crossings needs seen_m above 0, min of at least 1 and time evening");
            }
        }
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
                    s.ReadConditions(d, "scenario " + s.Id);
                }
                else s.ReadLook(d, "scenario " + s.Id);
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
