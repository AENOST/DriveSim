// Driving-lesson mode (ADR-0014): an instructor gives directions on a map, and the learner is judged on two
// separate tallies - following the route, and obeying the traffic rules while doing it.
//
// The instructor only EMITS events. Speaking them, printing them, or both is Unity's business, so the whole
// lesson outcome stays deterministic and testable here, without a Unity licence.
//
// The pass threshold and the point values are design choices, not measurements of driving ability. Nothing
// produced here may be presented as a driving-test verdict.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public enum Instruction { FollowRoad, TurnLeft, TurnRight, RoundaboutExit, Finish }

    public sealed class LessonStep
    {
        public string Id;
        public Instruction Instruction;
        public int Exit;                 // RoundaboutExit only: 1 = first exit
        public double AnnounceM;         // say it when the learner is this close to the target
        public string TargetZone;        // the step is done when the ego enters this zone
        public string[] FailZones = new string[0];   // entering one of these while the step is open = wrong way
    }

    public sealed class Lesson
    {
        public string Id; public int Version;
        public string Kind;              // "area" or "general"
        public string TrackId;
        public List<LessonStep> Steps = new List<LessonStep>();
        public int MissedStepPoints = 10, MinorPoints = 5, MajorPoints = 10, CriticalPoints = 25;
        public int PassMinScore = 75;
        public bool FailOnCritical = true;
    }

    public sealed class LessonFormatException : Exception
    {
        public readonly List<string> Problems;
        public LessonFormatException(List<string> problems) : base("Invalid lesson: " + string.Join("; ", problems)) { Problems = problems; }
    }

    public static class LessonLoader
    {
        static readonly string[] Instructions = { "follow_road", "turn_left", "turn_right", "roundabout_exit", "finish" };
        static readonly string[] Kinds = { "area", "general" };

        /// <summary>Parses a lesson and checks every zone it names exists on the track it claims to run on.</summary>
        public static Lesson Parse(string json, Track track)
        {
            var problems = new List<string>();
            Lesson l = null;
            try { l = Build(Json.Parse(json), track, problems); }
            catch (JsonException ex) { problems.Add(ex.Message); }
            if (problems.Count > 0 || l == null) throw new LessonFormatException(problems);
            return l;
        }

        static Lesson Build(object root, Track track, List<string> problems)
        {
            var r = Json.Obj(root, "lesson");
            var l = new Lesson();
            if (Json.Str(Json.Get(r, "schema", "lesson"), "schema") != "drivesim.lesson/1") problems.Add("schema must be drivesim.lesson/1");
            l.Id = Json.Str(Json.Get(r, "id", "lesson"), "id");
            l.Version = (int)Json.Num(Json.Get(r, "version", "lesson"), "version");
            if (l.Version < 1) problems.Add("version must be >= 1");
            l.Kind = Json.Str(Json.Get(r, "kind", "lesson"), "kind");
            if (Array.IndexOf(Kinds, l.Kind) < 0) problems.Add("kind must be area or general");
            l.TrackId = Json.Str(Json.Get(r, "track", "lesson"), "track");
            if (track != null && l.TrackId != track.Id) problems.Add("lesson runs on " + l.TrackId + ", not on " + track.Id);

            var ids = new HashSet<string>();
            foreach (var so in Json.Arr(Json.Get(r, "steps", "lesson"), "steps"))
            {
                var s = Json.Obj(so, "step");
                var st = new LessonStep();
                st.Id = Json.Str(Json.Get(s, "id", "step"), "step.id");
                if (!ids.Add(st.Id)) problems.Add("duplicate step " + st.Id);
                string ins = Json.Str(Json.Get(s, "instruction", "step " + st.Id), "instruction");
                int k = Array.IndexOf(Instructions, ins);
                if (k < 0) { problems.Add("step " + st.Id + ": unknown instruction " + ins); continue; }
                st.Instruction = (Instruction)k;
                if (st.Instruction == Instruction.RoundaboutExit)
                {
                    st.Exit = (int)Json.Num(Json.Get(s, "exit", "step " + st.Id), "exit");
                    if (st.Exit < 1) problems.Add("step " + st.Id + ": exit must be >= 1");
                }
                st.AnnounceM = Json.Num(Json.Get(s, "announce_m", "step " + st.Id), "announce_m");
                if (st.AnnounceM < 0) problems.Add("step " + st.Id + ": announce_m must be >= 0");
                st.TargetZone = Json.Str(Json.Get(s, "target_zone", "step " + st.Id), "target_zone");
                if (track != null && !track.Zones.ContainsKey(st.TargetZone)) problems.Add("step " + st.Id + ": unknown zone " + st.TargetZone);
                object fz;
                if (s.TryGetValue("fail_zones", out fz))
                {
                    var arr = Json.Arr(fz, "fail_zones");
                    st.FailZones = new string[arr.Count];
                    for (int i = 0; i < arr.Count; i++)
                    {
                        st.FailZones[i] = Json.Str(arr[i], "fail_zones[" + i + "]");
                        if (track != null && !track.Zones.ContainsKey(st.FailZones[i])) problems.Add("step " + st.Id + ": unknown fail zone " + st.FailZones[i]);
                    }
                }
                l.Steps.Add(st);
            }
            if (l.Steps.Count == 0) problems.Add("a lesson needs at least one step");
            else if (l.Steps[l.Steps.Count - 1].Instruction != Instruction.Finish) problems.Add("the last step must be finish");

            var pen = Json.Obj(Json.Get(r, "penalties", "lesson"), "penalties");
            l.MissedStepPoints = Points(pen, "missed_step", problems);
            l.MinorPoints = Points(pen, "minor", problems);
            l.MajorPoints = Points(pen, "major", problems);
            l.CriticalPoints = Points(pen, "critical", problems);

            var pass = Json.Obj(Json.Get(r, "pass", "lesson"), "pass");
            l.PassMinScore = (int)Json.Num(Json.Get(pass, "min_score", "pass"), "min_score");
            if (l.PassMinScore < 0 || l.PassMinScore > 100) problems.Add("pass.min_score must be 0-100");
            l.FailOnCritical = Json.Bool(Json.Get(pass, "fail_on_critical", "pass"), "fail_on_critical");
            return l;
        }

        static int Points(Dictionary<string, object> pen, string key, List<string> problems)
        {
            double v = Json.Num(Json.Get(pen, key, "penalties"), key);
            if (v < 0 || v > 100 || v != Math.Floor(v)) problems.Add("penalties." + key + " must be a whole number 0-100");
            return (int)v;
        }
    }

    public enum LessonEventKind { Start, Instruction, StepDone, StepMissed, RuleFault, Finished }

    public struct LessonEvent
    {
        public double T;
        public LessonEventKind Kind;
        public string StepId;
        public Instruction Instruction; public int Exit; public int DistanceM;   // Instruction
        public string RuleId, RuleType, FactId; public Severity Severity; public double Kmh;   // RuleFault
        public int Points;               // points lost by this event (0 when none)
        public bool TimedOut;            // StepMissed because the run ran out of time
        public bool Passed; public int Score;   // Finished
    }

    /// <summary>Watches a Simulation and plays the instructor. Call Observe() once after construction and once
    /// after every Simulation.Step; it only ever reads the simulation, never steers it.</summary>
    public sealed class LessonRun
    {
        public readonly Lesson Lesson; public readonly Simulation Sim;
        public readonly List<LessonEvent> Events = new List<LessonEvent>();
        public int RouteLost, RulesLost; public bool CriticalFault;
        public int CurrentStep { get { return cur; } }
        public bool Done { get { return finished; } }
        public int Score { get { return Math.Max(0, 100 - RouteLost - RulesLost); } }
        public bool Passed { get { return passed; } }

        int cur, faultsSeen; bool announced, started, finished, passed;
        readonly bool[] missed;

        public LessonRun(Lesson lesson, Simulation sim)
        {
            if (lesson.TrackId != sim.Track.Id) throw new ArgumentException("lesson " + lesson.Id + " runs on " + lesson.TrackId + ", not " + sim.Track.Id);
            Lesson = lesson; Sim = sim; missed = new bool[lesson.Steps.Count];
        }

        void Emit(LessonEvent e) { e.T = Sim.Time; Events.Add(e); }

        public void Observe()
        {
            if (finished) return;
            if (!started) { started = true; Emit(new LessonEvent { Kind = LessonEventKind.Start }); }

            // Rule faults first: they happened during the step that just ran.
            for (; faultsSeen < Sim.Faults.Count; faultsSeen++)
            {
                var f = Sim.Faults[faultsSeen];
                RuleSpec spec = null;
                foreach (var r in Sim.Track.Rules) if (r.Id == f.RuleId) { spec = r; break; }
                int pts = f.Severity == Severity.Critical ? Lesson.CriticalPoints : f.Severity == Severity.Major ? Lesson.MajorPoints : Lesson.MinorPoints;
                RulesLost += pts;
                if (f.Severity == Severity.Critical) CriticalFault = true;
                Emit(new LessonEvent
                {
                    Kind = LessonEventKind.RuleFault, StepId = cur < Lesson.Steps.Count ? Lesson.Steps[cur].Id : null,
                    RuleId = f.RuleId, RuleType = spec != null ? spec.Type : f.RuleId, FactId = f.FactId,
                    Severity = f.Severity, Kmh = spec != null ? spec.Kmh : 0, Points = pts
                });
            }

            // Then the route. Only the open step is checked, so a learner is never judged on a turn they have
            // not been told about yet.
            while (cur < Lesson.Steps.Count)
            {
                var step = Lesson.Steps[cur];
                var target = Sim.Track.Zones[step.TargetZone];
                if (!announced)
                {
                    double d = target.DistanceTo(Sim.Ego.Pos);
                    if (d <= step.AnnounceM || target.Contains(Sim.Ego.Pos))
                    {
                        announced = true;
                        Emit(new LessonEvent { Kind = LessonEventKind.Instruction, StepId = step.Id, Instruction = step.Instruction, Exit = step.Exit, DistanceM = RoundTo10(d) });
                    }
                }
                if (target.Contains(Sim.Ego.Pos))
                {
                    Emit(new LessonEvent { Kind = LessonEventKind.StepDone, StepId = step.Id });
                    cur++; announced = false; continue;
                }
                bool wrong = false;
                foreach (var z in step.FailZones) if (Sim.Track.Zones[z].Contains(Sim.Ego.Pos)) { wrong = true; break; }
                if (wrong) { Miss(cur, false); cur++; announced = false; continue; }
                break;
            }

            if (cur >= Lesson.Steps.Count || Sim.Done)
            {
                for (int i = cur; i < Lesson.Steps.Count; i++) Miss(i, Sim.TimedOut);
                cur = Lesson.Steps.Count;
                finished = true;
                bool allDone = true; foreach (bool m in missed) if (m) { allDone = false; break; }
                passed = allDone && !Sim.TimedOut && Score >= Lesson.PassMinScore && !(CriticalFault && Lesson.FailOnCritical);
                Emit(new LessonEvent { Kind = LessonEventKind.Finished, Passed = passed, Score = Score });
            }
        }

        void Miss(int i, bool timedOut)
        {
            missed[i] = true;
            RouteLost += Lesson.MissedStepPoints;
            Emit(new LessonEvent { Kind = LessonEventKind.StepMissed, StepId = Lesson.Steps[i].Id, Points = Lesson.MissedStepPoints, TimedOut = timedOut });
        }

        // An instructor says "in 40 metres", not "in 37.4". Under 15 m it is "here" (0).
        static int RoundTo10(double d) { return d < 15 ? 0 : (int)(Math.Round(d / 10.0) * 10); }
    }

    /// <summary>What the instructor says, in Swedish and English. One sentence per event; empty means silent.</summary>
    public static class LessonText
    {
        static readonly string[] OrdSv = { "första", "andra", "tredje", "fjärde", "femte", "sjätte" };
        static readonly string[] OrdEn = { "first", "second", "third", "fourth", "fifth", "sixth" };

        public static string Say(LessonEvent e, string lang)
        {
            bool sv = lang != "en";
            switch (e.Kind)
            {
                case LessonEventKind.Start:
                    return sv ? "Då kör vi. Lyssna på mina instruktioner och följ trafikreglerna." : "Let's go. Listen to my directions and follow the traffic rules.";
                case LessonEventKind.Instruction: return Direction(e, sv);
                case LessonEventKind.StepDone: return sv ? "Bra." : "Good.";
                case LessonEventKind.StepMissed:
                    if (e.TimedOut) return sv ? "Tiden tog slut innan vi kom fram." : "We ran out of time before we got there.";
                    return sv ? "Det där var fel väg." : "That was the wrong way.";
                case LessonEventKind.RuleFault: return Fault(e, sv);
                case LessonEventKind.Finished:
                    if (e.Passed) return sv ? "Bra kört. Övningslektionen är godkänd, " + e.Score + " poäng." : "Well driven. Practice lesson passed, " + e.Score + " points.";
                    return sv ? "Övningslektionen blev inte godkänd, " + e.Score + " poäng. Vi tar den igen." : "Practice lesson not passed, " + e.Score + " points. Let's do it again.";
            }
            return "";
        }

        static string Direction(LessonEvent e, bool sv)
        {
            string lead = e.DistanceM > 0 ? (sv ? "Om " + e.DistanceM + " meter, " : "In " + e.DistanceM + " metres, ") : "";
            string act;
            switch (e.Instruction)
            {
                case Instruction.TurnLeft: act = sv ? "sväng vänster." : "turn left."; break;
                case Instruction.TurnRight: act = sv ? "sväng höger." : "turn right."; break;
                case Instruction.RoundaboutExit:
                    int k = Math.Max(1, Math.Min(e.Exit, OrdSv.Length)) - 1;
                    act = sv ? "i rondellen, ta " + OrdSv[k] + " avfarten." : "at the roundabout, take the " + OrdEn[k] + " exit.";
                    break;
                case Instruction.Finish: act = sv ? "kör fram till målet." : "drive on to the finish."; break;
                default: act = sv ? "följ vägen." : "follow the road."; break;
            }
            string s = lead + act;
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        static string Fault(LessonEvent e, bool sv)
        {
            switch (e.RuleType)
            {
                case "max_speed":
                    return sv ? "För fort. Här gäller " + e.Kmh.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " km/h."
                              : "Too fast. The limit here is " + e.Kmh.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " km/h.";
                case "must_yield":
                    return sv ? "Du hade väjningsplikt där." : "You had to give way there.";
                case "min_following_time":
                    return sv ? "Håll längre avstånd till bilen framför." : "Keep a longer distance to the car in front.";
                case "collision":
                    return sv ? "Krock." : "Collision.";
            }
            return sv ? "Där bröt du mot en trafikregel." : "That broke a traffic rule.";
        }
    }
}
