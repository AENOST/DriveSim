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
    public enum Instruction { FollowRoad, TurnLeft, TurnRight, RoundaboutExit, Finish, Straight, StopHere }   // append only: the index is the name

    public sealed class LessonStep
    {
        public string Id;
        public Instruction Instruction;
        public int Exit;                 // RoundaboutExit only: 1 = first exit
        public double AnnounceM;         // say it when the learner is this close to the junction
        public string AnnounceZone;      // where the manoeuvre starts (the junction); the spoken distance is measured
                                         // to it. Null = measure to the target zone, which is right for "finish".
        public string TargetZone;        // the step is done when the ego enters this zone
        public string[] FailZones = new string[0];   // entering one of these while the step is open = wrong way
        public Junction Junction; public Move Move;  // a planned step's place in the network; null for finish and in authored lessons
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

        // Planned lessons only: what a new route after a missed turn needs (Reroute.cs). An authored lesson has no Options
        // and no new route: a wrong turn there is a missed step, as its file says.
        public PlanOptions Options;
        public string StartRoad; public Vec2? StartPos;   // a new route starts on this road, here; null = the track's own start
        public int PlannedJunctions;                      // in the plan the lesson began with
        public bool Short;                                // too little of the lesson can be driven from here to pass it
    }

    public sealed class LessonFormatException : Exception
    {
        public readonly List<string> Problems;
        public LessonFormatException(List<string> problems) : base("Invalid lesson: " + string.Join("; ", problems)) { Problems = problems; }
    }

    public static class LessonLoader
    {
        static readonly string[] Instructions = { "follow_road", "turn_left", "turn_right", "roundabout_exit", "finish", "straight", "stop_here" };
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
                object az;
                if (s.TryGetValue("announce_zone", out az))
                {
                    st.AnnounceZone = Json.Str(az, "announce_zone");
                    if (track != null && !track.Zones.ContainsKey(st.AnnounceZone)) problems.Add("step " + st.Id + ": unknown announce zone " + st.AnnounceZone);
                }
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
            else if (l.Steps[l.Steps.Count - 1].Instruction != Instruction.Finish && l.Steps[l.Steps.Count - 1].Instruction != Instruction.StopHere) problems.Add("the last step must be finish or stop_here");
            for (int i = 0; i + 1 < l.Steps.Count; i++)
                if (l.Steps[i].Instruction == Instruction.StopHere) problems.Add("step " + l.Steps[i].Id + ": stop_here ends the lesson, so it can only be the last step");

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

    public enum LineChannel { Direction, Remark }
    public enum LineTone { Info, Good, Bad }

    public enum LessonEventKind { Start, Instruction, StepDone, StepMissed, RuleFault, Finished, SpeedLimit, InstructorBrake, LaneWarning, Intro, Drive }   // append only. Intro (said before the lesson starts) and Drive (TwoLaps): StepId is the clip

    public struct LessonEvent
    {
        public double T;
        public LessonEventKind Kind;
        public string StepId;
        public Instruction Instruction; public int Exit; public int DistanceM;   // Instruction
        public string RuleId, RuleType, FactId; public Severity Severity; public double Kmh;   // RuleFault; SpeedLimit uses Kmh and FactId
        public int Points;               // points lost by this event (0 when none)
        public BrakeReason Brake;        // InstructorBrake: why (a pedestrian saved at speed is a RuleFault instead)
        public bool OffRoad;             // LaneWarning: off the road, not over the middle
        public bool Quiet;               // StepDone: the way was right, but "Bra." would cover the remark about a mistake just made
        public bool TimedOut;            // StepMissed because the run ran out of time
        public bool NotStopped;          // StepMissed because the car drove out of a stop_here zone without stopping
        public bool NewRoute;            // StepMissed, planned lesson: another way was taken, and there is a new route. Costs nothing
        public bool NoWayBack;           // Finished: not passed for that reason, so no score is said. StepMissed, planned lesson: another way was taken, and the lesson cannot be made whole from there
        public bool HitPedestrian;       // Finished early: the learner hit a pedestrian
        public bool Crashed;             // Finished early: a hard crash (Simulation.HardCrash)
        public LeftArea Left;            // Finished early: the car left the practice area
        public bool Passed; public int Score;   // Finished
    }

    /// <summary>Watches a Simulation and plays the instructor. Call Observe() once after construction and once
    /// after every Simulation.Step; it only ever reads the simulation, never steers it.</summary>
    public sealed class LessonRun
    {
        /// <summary>The plan being followed. A new object after a missed turn: whoever draws the route looks at this.</summary>
        public Lesson Lesson { get; private set; }
        public readonly Simulation Sim;
        public readonly List<LessonEvent> Events = new List<LessonEvent>();
        public int RouteLost, RulesLost; public bool CriticalFault;
        public int CurrentStep { get { return cur; } }
        public bool Done { get { return finished; } }
        public int Score { get { return Math.Max(0, 100 - RouteLost - RulesLost); } }
        public bool Passed { get { return passed; } }

        int cur, faultsSeen, brakesSeen, warningsSeen; double speedSaid = -1e9; bool announced, started, finished, passed, inStopZone, hitPedestrian;
        bool anyMissed;   // a step that counts against passing: a wrong turn with a new route does not
        /// <summary>Directions in the whole drive: those behind, on earlier routes too, and those still ahead.</summary>
        public int Directions { get { return before + Lesson.Steps.Count; } }
        /// <summary>Times another way was taken than the one asked for.</summary>
        public int WrongTurns;
        int before; RoadFinder roads; Rerouter.Driven driven; string road, elsewhere, leaving; double elsewhereS;
        const double SureS = 1.0;   // this long on a road that is not on the route before it is taken for one
        readonly List<Sign> limitSigns = new List<Sign>(); readonly bool[] inLimit; double lastLimit;

        public LessonRun(Lesson lesson, Simulation sim)
        {
            if (lesson.TrackId != sim.Track.Id) throw new ArgumentException("lesson " + lesson.Id + " runs on " + lesson.TrackId + ", not " + sim.Track.Id);
            Lesson = lesson; Sim = sim;
            foreach (var sg in sim.Track.Signs) if (sg.Type == "c31") limitSigns.Add(sg);
            inLimit = new bool[limitSigns.Count];
            // In a lesson the instructor decides when the drive is over, not the track's end zone: a planned route
            // may well pass through that zone on the way somewhere else. The time limit still applies.
            sim.StopAtEndZone = false;
            if (lesson.Options != null) { roads = new RoadFinder(sim.Track); road = lesson.StartRoad; }
        }

        /// <summary>Points a mistake this severe costs in this lesson.</summary>
        public int Cost(Severity s) { return s == Severity.Critical ? Lesson.CriticalPoints : s == Severity.Major ? Lesson.MajorPoints : Lesson.MinorPoints; }

        /// <summary>A mistake cost points in the last RemarkS seconds, about as long as its remark is on screen. Missing the blinker is
        /// judged at the very moment the turn is made, so without this "Bra." took its place at once (seen in Unity, 2026-12-25).</summary>
        bool JustFaulted { get { return Events.Exists(e => e.Kind == LessonEventKind.RuleFault && e.T >= Sim.Time - RemarkS); } }
        const double RemarkS = 4;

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
                int pts = Cost(f.Severity);
                RulesLost += pts;
                if (f.Severity == Severity.Critical) CriticalFault = true;
                if (f.RuleId == Simulation.HitPedestrian) hitPedestrian = true;
                Emit(new LessonEvent
                {
                    Kind = LessonEventKind.RuleFault, StepId = cur < Lesson.Steps.Count ? Lesson.Steps[cur].Id : null,
                    RuleId = f.RuleId, RuleType = spec != null ? spec.Type : f.RuleId, FactId = f.FactId,
                    Severity = f.Severity, Kmh = spec != null ? spec.Kmh : 0, Points = pts
                });
            }

            // Out of the lane: told first, and that costs nothing.
            for (; warningsSeen < Sim.LaneWarnings.Count; warningsSeen++)
                Emit(new LessonEvent { Kind = LessonEventKind.LaneWarning, OffRoad = Sim.LaneWarnings[warningsSeen].OffRoad, StepId = cur < Lesson.Steps.Count ? Lesson.Steps[cur].Id : null });

            // The instructor braked. For a person about to be hit there is a fault, and that has already said so.
            for (; brakesSeen < Sim.Interventions.Count; brakesSeen++)
            {
                var iv = Sim.Interventions[brakesSeen];
                if (iv.Faulted) { if (iv.Reason == BrakeReason.Speed) speedSaid = iv.T; continue; }
                // With the throttle held it brakes again and again: say why once in a while, not every time.
                if (iv.Reason == BrakeReason.Speed) { if (iv.T - speedSaid < 10) continue; speedSaid = iv.T; }
                Emit(new LessonEvent { Kind = LessonEventKind.InstructorBrake, Brake = iv.Reason, StepId = cur < Lesson.Steps.Count ? Lesson.Steps[cur].Id : null });
            }

            // Hitting a person ends the lesson there and then, failed (Kirill, 2026-12-10). A real driving test would
            // stop at that moment too; carrying on to collect "Bra." afterwards would teach the wrong thing.
            if (hitPedestrian)
            {
                EndNow(new LessonEvent { HitPedestrian = true });
                return;
            }
            // So does a hard crash, once the cars have come to rest. Until then the route is not judged either.
            if (Sim.HardCrash) { if (Sim.HardCrashOver || Sim.Done) EndNow(new LessonEvent { Crashed = true }); return; }

            // Out of the practice area: nothing more is judged. The instructor stops the car, and that is the end of the lesson,
            // not passed. No points for it, and no score shown: "100 poäng" beside "inte godkänd" would only confuse.
            if (Sim.Left != LeftArea.No)
            {
                if (!Sim.Done) return;
                EndNow(new LessonEvent { Left = Sim.Left });
                return;
            }

            // Speed-limit signs: said as the car passes the sign, which is where the limit starts. An announcement
            // 30 m early landed inside junction B, before the sign, and sounded like the limit applied there
            // (Kirill, 2026-12-09). Said once per new limit: 50 into 50 stays quiet.
            for (int i = 0; i < limitSigns.Count; i++)
            {
                var sg = limitSigns[i];
                string zone = null;
                foreach (var r in Sim.Track.Rules) if (r.Id == sg.RuleId) { zone = r.Zone; break; }
                bool near = zone != null && Sim.Track.Zones[zone].Contains(Sim.Ego.Pos);
                if (near && !inLimit[i] && sg.Kmh != lastLimit)
                {
                    lastLimit = sg.Kmh;
                    Emit(new LessonEvent { Kind = LessonEventKind.SpeedLimit, Kmh = sg.Kmh, FactId = sg.FactId, StepId = cur < Lesson.Steps.Count ? Lesson.Steps[cur].Id : null });
                }
                inLimit[i] = near;
            }

            // On a road with no way back and nowhere to stop for the finish: the lesson cannot be passed, but it is not cut off
            // while the car is moving. A U-turn gives a new route; standing still ends it.
            if (Lesson.Steps.Count == 0 && !Sim.Done)
            {
                string turned = Elsewhere();
                if (turned != null) NewRoute(null, turned);
                if (Lesson.Steps.Count == 0 && Math.Abs(Sim.Ego.Speed) > Simulation.StopSpeed) return;
            }

            // Then the route. Only the open step is checked, so a learner is never judged on a turn they have
            // not been told about yet.
            while (cur < Lesson.Steps.Count)
            {
                var step = Lesson.Steps[cur];
                var target = Sim.Track.Zones[step.TargetZone];
                var junction = step.AnnounceZone != null ? Sim.Track.Zones[step.AnnounceZone] : target;
                if (!announced)
                {
                    // "In 40 metres" means 40 metres to the junction, not to the zone that proves the turn was made -
                    // in a roundabout those can be 25 metres apart.
                    double d = junction.DistanceTo(Sim.Ego.Pos);
                    if (d <= step.AnnounceM || junction.Contains(Sim.Ego.Pos) || target.Contains(Sim.Ego.Pos))
                    {
                        announced = true;
                        Emit(new LessonEvent { Kind = LessonEventKind.Instruction, StepId = step.Id, Instruction = step.Instruction, Exit = step.Exit, DistanceM = RoundTo10(d) });
                    }
                }
                bool done = target.Contains(Sim.Ego.Pos);
                if (step.Instruction == Instruction.StopHere)
                {
                    // "Stanna här" is done only by stopping inside the zone - the same standstill as stopplikt.
                    // Rolling through and out the other side is a miss, and the instructor says why.
                    bool inside = done;
                    done = inside && Math.Abs(Sim.Ego.Speed) <= Simulation.StopSpeed;
                    if (!done && inside) { inStopZone = true; break; }
                    if (!done && inStopZone) { inStopZone = false; Miss(cur, false, true); cur++; announced = false; continue; }
                }
                if (done)
                {
                    Emit(new LessonEvent { Kind = LessonEventKind.StepDone, StepId = step.Id, Quiet = JustFaulted });
                    if (step.Move != null) road = step.Move.To;
                    cur++; announced = false; inStopZone = false; continue;
                }
                string wrong = null;
                foreach (var z in step.FailZones) if (Sim.Track.Zones[z].Contains(Sim.Ego.Pos)) { wrong = z; break; }
                if (roads != null)
                {
                    if (wrong != leaving) leaving = null;
                    string now = wrong == null || wrong == leaving ? Elsewhere() : RoadBehind(step, wrong);
                    if (now == null) break;
                    if (step.Move != null && now == step.Move.To)   // the right road, but round the zone that proves it
                    {
                        Emit(new LessonEvent { Kind = LessonEventKind.StepDone, StepId = step.Id, Quiet = JustFaulted });
                        road = now; cur++; announced = false; continue;
                    }
                    leaving = wrong; NewRoute(step, now);
                    if (Lesson.Steps.Count == 0 && !Sim.Done) return;   // see above
                    break;
                }
                if (wrong != null) { Miss(cur, false); cur++; announced = false; continue; }
                break;
            }

            if (cur >= Lesson.Steps.Count || Sim.Done)
            {
                for (int i = cur; i < Lesson.Steps.Count; i++) Miss(i, Sim.TimedOut);
                cur = Lesson.Steps.Count;
                finished = true;
                passed = !anyMissed && !Lesson.Short && !Sim.TimedOut && Score >= Lesson.PassMinScore && !(CriticalFault && Lesson.FailOnCritical);
                Emit(new LessonEvent { Kind = LessonEventKind.Finished, Passed = passed, Score = Score, NoWayBack = Lesson.Short });
            }
        }

        /// <summary>The road a wrong zone belongs to. A junction's own fail zone (all the way round) leads nowhere: still
        /// on the same road, with the same junction ahead.</summary>
        string RoadBehind(LessonStep step, string zone)
        {
            if (step.Junction != null) foreach (var m in step.Junction.Moves) if (m.From == step.Move.From && m.Zone == zone) return m.To;
            return road;
        }

        /// <summary>The road the car has been on for SureS, when that is not the one it should be on: a U-turn, or a turn
        /// that went round every zone. Null while all is well.</summary>
        string Elsewhere()
        {
            if (Sim.Tick % 10 != 0) return null;   // five times a second
            string at = Math.Abs(Sim.Ego.Speed) > 1 ? roads.At(Sim.Ego.Pos, Sim.Ego.Heading, road) : null;
            if (at == null || at == road) { elsewhere = null; return null; }
            if (at != elsewhere) { elsewhere = at; elsewhereS = Sim.Time; return null; }
            return Sim.Time - elsewhereS >= SureS ? at : null;
        }

        /// <summary>Another way than the one asked for. Driven safely that is no mistake in traffic, so it costs no points:
        /// the instructor finds a new route from here.</summary>
        void NewRoute(LessonStep step, string now)
        {
            if (!Lesson.Short) WrongTurns++;   // turning round where there was no way back is not another one
            // What the lesson is about and is already behind: up to the junction where the ways parted.
            var behind = new Lesson { StartRoad = Lesson.StartRoad, StartPos = Lesson.StartPos };
            for (int i = 0; i <= cur && i < Lesson.Steps.Count; i++) if (Lesson.Steps[i].Move != null) { behind.Steps.Add(Lesson.Steps[i]); if (i < cur) driven.Followed++; }
            if (Lesson.Options.MinFastM > 0) driven.FastM += RoutePlanner.FastMetres(Sim.Track, behind, Lesson.Options.FastKmh);
            if (Lesson.Options.MinSlowM > 0) driven.SlowM += RoutePlanner.SlowMetres(Sim.Track, behind, Lesson.Options.FastKmh);
            if (Lesson.Options.MinCrossings > 0) driven.Crossings += RoutePlanner.CrossingsOnWay(Sim.Track, behind);
            if (Lesson.Options.MinChildren > 0) driven.Children += RoutePlanner.ChildrenOnWay(Sim.Track, behind);

            var plan = Rerouter.From(Sim.Track, roads, Lesson, cur, now, Sim.Ego.Pos, driven, Sim.Track.TimeoutS - Sim.Time);
            bool lost = plan == null || plan.Short;
            Emit(new LessonEvent { Kind = LessonEventKind.StepMissed, StepId = step != null ? step.Id : null, NewRoute = !lost, NoWayBack = lost });
            before += Math.Min(cur + 1, Lesson.Steps.Count); cur = 0; announced = false; inStopZone = false; road = now; elsewhere = null;
            Lesson = plan ?? new Lesson { Id = Lesson.Id, TrackId = Lesson.TrackId, Options = Lesson.Options, PlannedJunctions = Lesson.PlannedJunctions, StartRoad = now, StartPos = Sim.Ego.Pos, Short = true,
                                          MissedStepPoints = Lesson.MissedStepPoints, MinorPoints = Lesson.MinorPoints, MajorPoints = Lesson.MajorPoints, CriticalPoints = Lesson.CriticalPoints, PassMinScore = Lesson.PassMinScore, FailOnCritical = Lesson.FailOnCritical };
        }

        /// <summary>The lesson ends here, not passed, for the reason marked in how.</summary>
        void EndNow(LessonEvent how)
        {
            cur = Lesson.Steps.Count; finished = true; passed = false;
            how.Kind = LessonEventKind.Finished; how.Passed = false; how.Score = Score; Emit(how);
        }

        void Miss(int i, bool timedOut, bool notStopped = false)
        {
            anyMissed = true;
            RouteLost += Lesson.MissedStepPoints;
            Emit(new LessonEvent { Kind = LessonEventKind.StepMissed, StepId = Lesson.Steps[i].Id, Points = Lesson.MissedStepPoints, TimedOut = timedOut, NotStopped = notStopped });
        }

        // An instructor says "in 40 metres", not "in 37.4". Under 15 m it is "here" (0).
        static int RoundTo10(double d) { return d < 15 ? 0 : (int)(Math.Round(d / 10.0) * 10); }
    }

    /// <summary>What the instructor says, in Swedish and English, and the key of the recorded clip for it.
    ///
    /// The voice is pre-generated audio (Kirill, 2026-12-09), so every line the instructor can speak has to exist
    /// as a file. That only works because the set is closed: distances are rounded to 10 m and capped, exit
    /// numbers and spoken speed limits come from short fixed lists, and the score is shown, not spoken.
    /// Phrases() enumerates the whole set; SimCore.Tests fails if packages/sim-contracts/voice/phrases.json has
    /// drifted from it, and VoiceProblems() rejects a track or lesson that would ask for a line outside it.</summary>
    public static class LessonText
    {
        public const int MaxAnnounceM = 200;
        public const int MaxExit = 6;
        public static readonly int[] SpokenLimitsKmh = { 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120 };
        static readonly string[] Names = { "follow_road", "turn_left", "turn_right", "roundabout_exit", "finish", "straight", "stop_here" };
        static readonly string[] OrdSv = { "första", "andra", "tredje", "fjärde", "femte", "sjätte" };
        static readonly string[] OrdEn = { "first", "second", "third", "fourth", "fifth", "sixth" };
        static readonly string[] FaultTypes = { "max_speed", "must_yield", "min_following_time", "must_stop", "collision", "must_yield_pedestrian", "hit_pedestrian", "must_stop_at_signal", "keep_right", "instructor_brake", Simulation.InstructorSpeedFault, Simulation.InstructorCarFault, Simulation.InstructorSteerFault, Simulation.SightFault, Simulation.DarkCrossingFault, Simulation.HiddenCrossingFault, Simulation.ChildrenFault, Simulation.BusFault, Simulation.SignalTurnFault, Simulation.SignalExitFault };

        public static string InstructionName(Instruction i) { return Names[(int)i]; }

        /// <summary>The on-screen line. Same as the spoken one, plus the points a mistake cost and the score on the verdict.</summary>
        public static string Say(LessonEvent e, string lang)
        {
            if (e.Quiet) return "";
            string s = Spoken(e, lang);
            if (e.Kind == LessonEventKind.Finished && !e.NoWayBack && e.Left == LeftArea.No) s += (lang != "en" ? " " + e.Score + " poäng." : " " + e.Score + " points.");
            if (e.Kind == LessonEventKind.RuleFault && e.Points > 0) s += (lang != "en" ? " −" + e.Points + " poäng." : " −" + e.Points + " points.");
            return s;
        }

        /// <summary>The line the recorded clip says. Never contains a number outside the closed set.</summary>
        public static string Spoken(LessonEvent e, string lang)
        {
            bool sv = lang != "en";
            switch (e.Kind)
            {
                case LessonEventKind.Start:
                    return sv ? "Då kör vi. Lyssna på mina instruktioner och följ trafikreglerna." : "Let's go. Listen to my directions and follow the traffic rules.";
                case LessonEventKind.Instruction: return Direction(e, sv);
                case LessonEventKind.StepDone: return sv ? "Bra." : "Good.";
                case LessonEventKind.StepMissed:
                    if (e.NewRoute) return sv ? "Ingen fara, jag hittar en ny väg. Kör vidare." : "No problem, I'll find a new way. Keep driving.";
                    if (e.NoWayBack) return sv ? "Härifrån kommer vi inte tillbaka. Vi får ta lektionen igen." : "We can't get back from here. We'll have to take the lesson again.";
                    if (e.TimedOut) return sv ? "Tiden tog slut innan vi kom fram." : "We ran out of time before we got there.";
                    if (e.NotStopped) return sv ? "Du stannade inte där jag sa." : "You didn't stop where I said.";
                    return sv ? "Det där var fel väg." : "That was the wrong way.";
                case LessonEventKind.RuleFault: return Fault(e, sv);
                case LessonEventKind.InstructorBrake:
                    if (e.Brake == BrakeReason.Pedestrian) return FaultLine(Simulation.InstructorBrakeFault, 0, sv);
                    if (e.Brake == BrakeReason.Vehicle) return FaultLine(Simulation.InstructorCarFault, 0, sv);
                    return FaultLine(e.Brake == BrakeReason.Lane ? Simulation.InstructorSteerFault : Simulation.InstructorSpeedFault, 0, sv);
                case LessonEventKind.LaneWarning:
                    if (e.OffRoad) return sv ? "Du är på väg av vägen. Styr tillbaka." : "You're leaving the road. Steer back.";
                    return sv ? "Håll dig i ditt körfält." : "Stay in your lane.";
                case LessonEventKind.SpeedLimit:
                    string lim = e.Kmh.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
                    return sv ? "Här gäller " + lim + " km/h." : "The speed limit here is " + lim + " km/h.";
                case LessonEventKind.Finished:
                    if (e.HitPedestrian) return sv ? "Du körde på en gående. Lektionen avbryts och är inte godkänd." : "You hit a pedestrian. The lesson stops here and is not passed.";
                    if (e.Crashed) return sv ? "Du krockade. Lektionen avbryts och är inte godkänd." : "You crashed. The lesson stops here and is not passed.";
                    if (e.Left == LeftArea.OffRoad) return sv ? "Du körde av vägen. Lektionen avbryts och är inte godkänd." : "You drove off the road. The lesson stops here and is not passed.";
                    if (e.Left == LeftArea.RoadEnd) return sv ? "Här slutar övningsområdet. Lektionen avbryts och är inte godkänd." : "The practice area ends here. The lesson stops here and is not passed.";
                    if (e.Passed) return sv ? "Bra kört. Övningslektionen är godkänd." : "Well driven. Practice lesson passed.";
                    return sv ? "Övningslektionen blev inte godkänd. Vi tar den igen." : "Practice lesson not passed. Let's do it again.";
            }
            return "";
        }

        /// <summary>File name (without extension) of the clip for this event, e.g. ins-roundabout_exit-1-d40. Dashes, not
        /// dots: Unity treats everything after a dot in an asset name as an extension.</summary>
        public static string Key(LessonEvent e)
        {
            switch (e.Kind)
            {
                case LessonEventKind.Start: return "start";
                case LessonEventKind.Intro: case LessonEventKind.Drive: return e.StepId;
                case LessonEventKind.Instruction:
                    return "ins-" + Names[(int)e.Instruction] + (e.Instruction == Instruction.RoundaboutExit ? "-" + e.Exit : "") + "-d" + e.DistanceM;
                case LessonEventKind.StepDone: return "done";
                case LessonEventKind.StepMissed: return e.NewRoute ? "route-new" : e.NoWayBack ? "route-no_way_back" : e.TimedOut ? "missed-timeout" : e.NotStopped ? "missed-no_stop" : "missed-wrong_way";
                case LessonEventKind.RuleFault:
                    string t = Array.IndexOf(FaultTypes, e.RuleType) >= 0 ? e.RuleType : "other";
                    if (t == Simulation.InstructorSpeedFault) return "brake-speed";
                    return "fault-" + t + (t == "max_speed" ? "-" + ((int)Math.Round(e.Kmh)).ToString(System.Globalization.CultureInfo.InvariantCulture) : "");
                case LessonEventKind.InstructorBrake: return e.Brake == BrakeReason.Pedestrian ? "fault-instructor_brake" : e.Brake == BrakeReason.Vehicle ? "fault-instructor_brake_car" : e.Brake == BrakeReason.Lane ? "fault-instructor_steer" : "brake-speed";
                case LessonEventKind.LaneWarning: return e.OffRoad ? "lane-off_road" : "lane-keep";
                case LessonEventKind.Finished: return e.HitPedestrian ? "finish-hit_pedestrian" : e.Crashed ? "finish-crash" : e.Left == LeftArea.OffRoad ? "finish-off_road" : e.Left == LeftArea.RoadEnd ? "finish-road_end" : e.Passed ? "finish-pass" : "finish-fail";
                case LessonEventKind.SpeedLimit: return "limit-" + ((int)Math.Round(e.Kmh)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return "";
        }

        /// <summary>
        /// How much a line matters if it arrives while another is being spoken. A newer line of the same or higher
        /// priority cuts the current one off: a direction must not wait behind "Bra." or behind an older direction,
        /// or it is heard after the junction (Kirill, 2026-12-09: "dialogen hinner inte byta").
        /// </summary>
        /// <summary>Where a line goes on screen. Directions (what to do next) and remarks (how it went) have their own
        /// places, so a "Bra." or a fault never covers the direction the learner is following (Kirill, 2026-12-10).</summary>
        public static LineChannel Channel(LessonEvent e)
        {
            switch (e.Kind)
            {
                case LessonEventKind.Start: case LessonEventKind.Instruction: case LessonEventKind.Finished: return LineChannel.Direction;
                default: return LineChannel.Remark;
            }
        }

        /// <summary>The direction on screen belongs to the route that was left: it goes away until the new route has one.</summary>
        public static bool EndsDirection(LessonEvent e) { return e.Kind == LessonEventKind.StepMissed && (e.NewRoute || e.NoWayBack); }

        /// <summary>The colour a remark is shown in: good (green), bad (red) or information (neutral).</summary>
        public static LineTone Tone(LessonEvent e)
        {
            switch (e.Kind)
            {
                case LessonEventKind.StepDone: return LineTone.Good;
                case LessonEventKind.StepMissed: return e.NewRoute || e.NoWayBack ? LineTone.Info : LineTone.Bad;
                case LessonEventKind.RuleFault: case LessonEventKind.InstructorBrake: return LineTone.Bad;
                case LessonEventKind.Finished: return e.Passed ? LineTone.Good : LineTone.Bad;
                default: return LineTone.Info;
            }
        }

        public static int Priority(LessonEvent e)
        {
            switch (e.Kind)
            {
                case LessonEventKind.Instruction: case LessonEventKind.Finished: case LessonEventKind.Drive: return 2;
                case LessonEventKind.RuleFault: case LessonEventKind.StepMissed: case LessonEventKind.SpeedLimit: case LessonEventKind.InstructorBrake: case LessonEventKind.LaneWarning: return 1;
                default: return 0;   // Start, StepDone, Intro
            }
        }

        /// <summary>Every clip the instructor can ask for, key -> spoken text, in key order.</summary>
        public static SortedDictionary<string, string> Phrases(string lang)
        {
            var all = new List<LessonEvent>();
            all.Add(new LessonEvent { Kind = LessonEventKind.Start });
            all.Add(new LessonEvent { Kind = LessonEventKind.StepDone });
            all.Add(new LessonEvent { Kind = LessonEventKind.StepMissed });
            all.Add(new LessonEvent { Kind = LessonEventKind.StepMissed, TimedOut = true });
            all.Add(new LessonEvent { Kind = LessonEventKind.StepMissed, NotStopped = true });
            all.Add(new LessonEvent { Kind = LessonEventKind.StepMissed, NewRoute = true }); all.Add(new LessonEvent { Kind = LessonEventKind.StepMissed, NoWayBack = true });
            all.Add(new LessonEvent { Kind = LessonEventKind.Finished, Passed = true });
            all.Add(new LessonEvent { Kind = LessonEventKind.Finished, Passed = false });
            all.Add(new LessonEvent { Kind = LessonEventKind.Finished, Passed = false, HitPedestrian = true });
            all.Add(new LessonEvent { Kind = LessonEventKind.Finished, Passed = false, Crashed = true });
            all.Add(new LessonEvent { Kind = LessonEventKind.Finished, Left = LeftArea.OffRoad }); all.Add(new LessonEvent { Kind = LessonEventKind.Finished, Left = LeftArea.RoadEnd });
            var dists = new List<int> { 0 };
            for (int d = 20; d <= MaxAnnounceM; d += 10) dists.Add(d);     // RoundTo10 never yields 10
            foreach (Instruction ins in Enum.GetValues(typeof(Instruction)))
                foreach (int d in dists)
                {
                    if (ins == Instruction.RoundaboutExit)
                        for (int x = 1; x <= MaxExit; x++) all.Add(new LessonEvent { Kind = LessonEventKind.Instruction, Instruction = ins, Exit = x, DistanceM = d });
                    else all.Add(new LessonEvent { Kind = LessonEventKind.Instruction, Instruction = ins, DistanceM = d });
                }
            foreach (string t in FaultTypes)
            {
                if (t == "max_speed") { foreach (int k in SpokenLimitsKmh) all.Add(new LessonEvent { Kind = LessonEventKind.RuleFault, RuleType = t, Kmh = k }); }
                else all.Add(new LessonEvent { Kind = LessonEventKind.RuleFault, RuleType = t });
            }
            all.Add(new LessonEvent { Kind = LessonEventKind.RuleFault, RuleType = "other" });
            all.Add(new LessonEvent { Kind = LessonEventKind.InstructorBrake, Brake = BrakeReason.Speed });
            all.Add(new LessonEvent { Kind = LessonEventKind.LaneWarning }); all.Add(new LessonEvent { Kind = LessonEventKind.LaneWarning, OffRoad = true });
            foreach (int k in SpokenLimitsKmh) all.Add(new LessonEvent { Kind = LessonEventKind.SpeedLimit, Kmh = k });
            var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var e in all) map[Key(e)] = Spoken(e, lang);
            foreach (string k in CarStart.Keys) map[k] = CarStart.Line(k, lang != "en");
            foreach (var k in ImpairedDrive.Keys) map[k] = ImpairedDrive.Line(k, lang != "en");
            return map;
        }

        /// <summary>Anything in this track or lesson that would make the instructor ask for a clip that does not exist.</summary>
        public static List<string> VoiceProblems(Track track, Lesson lesson)
        {
            var p = new List<string>();
            if (track != null)
                foreach (var r in track.Rules)
                    if (r.Type == "max_speed" && Array.IndexOf(SpokenLimitsKmh, (int)Math.Round(r.Kmh)) < 0)
                        p.Add("rule " + r.Id + ": " + r.Kmh + " km/h is not a spoken limit");
            if (lesson != null)
                foreach (var st in lesson.Steps)
                {
                    if (st.AnnounceM > MaxAnnounceM) p.Add("step " + st.Id + ": announce_m over " + MaxAnnounceM + " would be spoken as a distance with no clip");
                    if (st.Instruction == Instruction.RoundaboutExit && st.Exit > MaxExit) p.Add("step " + st.Id + ": exit " + st.Exit + " has no clip (max " + MaxExit + ")");
                }
            return p;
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
                case Instruction.Straight: act = sv ? "kör rakt fram i korsningen." : "go straight on at the junction."; break;
                case Instruction.StopHere: act = sv ? "stanna vid vägkanten." : "pull over and stop."; break;
                default: act = sv ? "följ vägen." : "follow the road."; break;
            }
            string s = lead + act;
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        static string Fault(LessonEvent e, bool sv) { return FaultLine(e.RuleType, e.Kmh, sv); }

        /// <summary>The instructor's short spoken remark for a fault (each has a voice clip). Feedback.Explain uses the
        /// same line as the headline of the longer explanation, so the two never disagree.</summary>
        public static string FaultLine(string ruleType, double limitKmh, bool sv)
        {
            string kmh = limitKmh.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            switch (ruleType)
            {
                case "max_speed": return sv ? "För fort. Här gäller " + kmh + " km/h." : "Too fast. The limit here is " + kmh + " km/h.";
                case Simulation.SightFault: return sv ? "Sänk farten. Du hinner inte stanna inom det du ser." : "Slow down. You can't stop within what you can see.";
                case Simulation.DarkCrossingFault: return sv ? "Sakta in före övergångsstället. I mörker syns gående sent." : "Slow down before the crossing. In the dark you see people late.";
                case Simulation.HiddenCrossingFault: return sv ? "Sakta in. Någon kan komma ut bakom skåpbilen." : "Slow down. Someone may step out from behind the van.";
                case Simulation.ChildrenFault: return sv ? "Sakta in. Barn vid vägen kan springa ut." : "Slow down. Children by the road may run out.";
                case Simulation.BusFault: return sv ? "Sakta in förbi bussen. Någon kan gå ut framför den." : "Slow down past the bus. Someone may step out in front of it.";
                case "must_yield": return sv ? "Du hade väjningsplikt där." : "You had to give way there.";
                case "min_following_time": return sv ? "Håll längre avstånd till bilen framför." : "Keep a longer distance to the car in front.";
                case "must_stop": return sv ? "Du har stopplikt här. Stanna helt vid linjen." : "There is a stop sign here. Come to a full stop at the line.";
                case "collision": return sv ? "Krock." : "Collision.";
                case "must_stop_at_signal": return sv ? "Stanna vid stopplinjen när det är rött, och vid gult om du hinner." : "Stop at the line on red, and on yellow if you can stop in time.";
                case "hit_pedestrian": return sv ? "Du körde på en gående!" : "You hit a pedestrian!";
                case "must_yield_pedestrian": return sv ? "Du måste släppa fram gående vid övergångsstället." : "Give way to people on the crossing or about to step onto it.";
                case "instructor_brake": return sv ? "Jag bromsade! Det var en gående framför bilen." : "I braked! There was a pedestrian in front of the car.";
                case Simulation.InstructorSpeedFault: return sv ? "Jag bromsar. Du kör för fort." : "I'm braking. You're going too fast.";
                case Simulation.InstructorCarFault: return sv ? "Jag bromsade! Du var på väg in i ett annat fordon." : "I braked! You were about to hit another vehicle.";
                case Simulation.InstructorSteerFault: return sv ? "Jag tar ratten och styr tillbaka bilen." : "I'm taking the wheel to steer us back.";
                case Simulation.SignalTurnFault: return sv ? "Blinka åt det håll du ska svänga, innan du svänger." : "Signal the way you're going to turn, before you turn.";
                case Simulation.SignalExitFault: return sv ? "Blinka höger innan du kör ut ur rondellen." : "Signal right before you leave the roundabout.";
                case "keep_right": return sv ? "Håll till höger. Du körde på fel sida av vägen." : "Keep right. You were on the wrong side of the road.";
            }
            return sv ? "Där bröt du mot en trafikregel." : "That broke a traffic rule.";
        }
    }
}
