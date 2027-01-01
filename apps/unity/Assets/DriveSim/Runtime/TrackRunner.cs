// Thin presentation layer: it owns no rules and no scoring. Every decision lives in SimCore (engine-free, unit-tested
// in apps/unity/SimCore.Tests); this component only feeds it input at a fixed rate and draws the result.
//
// Runs in the editor (first opened 2026-12-08). Input comes from TouchControls (on-screen pedals, steering and
// blinkers, plus the keyboard in the editor). Not yet built for a device.
using System;
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed partial class TrackRunner : MonoBehaviour
    {
        [Tooltip("File name under Assets/StreamingAssets/tracks, e.g. track.roundabout.yield.001.json")]
        public string TrackFile = "track.roundabout.yield.001.json";
        [Tooltip("Seed for the other road users and people. 0 = different every run (the seed used is logged, so a run can be repeated). Tracks only vary where they say so (vary_s, vary).")]
        public uint Seed = 0;
        [Tooltip("Metres per Unity unit is 1:1; the sim is 2D (x, y) and y maps to Unity z.")]
        public Transform EgoView;
        public GameObject NpcPrefab;
        [Tooltip("Front wheel hubs, turned to the sim's current road-wheel angle. Cosmetic only.")]
        public Transform[] SteeredWheels;
        [Tooltip("On-screen controls. Empty = keyboard only.")]
        public TouchControls Controls;

        [Tooltip("The instructor has a brake of their own (dubbelkommando): stops the car for people, and brakes when it is far too fast.")]
        public bool InstructorBrake = true;

        [Header("Lesson (ADR-0014)")]
        [Tooltip("File name under Assets/StreamingAssets/lessons. Empty = free drive, no instructor.")]
        public string LessonFile = "lesson.roundabout.exit.001.json";
        [Tooltip("Ignore LessonFile and let the instructor plan a route on the track's road network.")]
        public bool PlanRoute = false;
        [Tooltip("Seed for the planned route. 0 = a new route every run (the seed used is logged, so a run can be repeated).")]
        public uint RouteSeed = 0;
        [Tooltip("Ask the planner for at least this many decisions (junctions) before the finish.")]
        public int MinDecisions = 3;
        [Tooltip("At most this many decisions in a planned route.")]
        public int MaxDecisions = 5;
        [Tooltip("sv or en. Overwritten from GameSettings on start and whenever the learner changes it.")] public string Language = "sv";
        [Tooltip("Print what the instructor says. Overwritten from GameSettings, like Language.")]
        public bool ShowInstructorText = true;

        /// <summary>Every line the instructor says, in order. A voice player subscribes here.</summary>
        public event Action<LessonEvent, string> InstructorSaid;
        /// <summary>Raised when the lesson starts over, so the voice can drop what it had queued.</summary>
        public event Action Restarted;
        /// <summary>The learner's car hit something, or was hit, this frame: for the jolt and for a sound.</summary>
        public event Action<Crash> Crashed;
        int crashesSeen;

        /// <summary>The voice, when there is one: is it speaking, and does it have this clip (and is it switched on)?</summary>
        public Func<bool> VoiceSpeaking; public Func<string, bool> VoiceHas;

        // The teacher's introduction (Kirill, 2026-12-24): what today's lesson is about, before the car can move. The town
        // stands still meanwhile, so the traffic the lesson was made for is still there when the learner drives off.
        LessonIntro intro; string introduced; readonly List<string> introKeys = new List<string>();
        /// <summary>The teacher is saying what the lesson is about. Ends by itself, or with the accelerator, Enter or the button.</summary>
        public bool Introducing { get { return intro != null; } }

        Simulation sim;
        Track track;
        LessonRun lesson;
        int eventsSeen;
        // What the instructor said, split by LessonText.Channel: the direction being followed (bottom) and the latest
        // remark - "Bra.", a fault, a new limit (top) - so one never covers the other (Kirill, 2026-12-10). Each
        // fades after a few seconds of lesson time; the verdict at the end stays.
        string direction, remarkText; float directionAt, remarkAt; LineTone remarkTone; bool directionIsVerdict;
        [Tooltip("People and other cars further than this from the camera are not drawn (metres). The fog hides that far anyway.")]
        public float DrawDistance = 260f;
        [Tooltip("Seconds a direction stays on screen before it fades. The verdict at the end stays.")]
        public float LineSeconds = 4f;
        [Tooltip("Seconds a remark (Bra., a fault, a new limit) stays before it fades.")]
        public float RemarkSeconds = 3f;
        readonly List<Transform> npcViews = new List<Transform>(), parkedVans = new List<Transform>();
        readonly List<CarBody> npcBodies = new List<CarBody>();
        CarBody egoBody;
        readonly List<Renderer[]> signalLamps = new List<Renderer[]>();   // per signal: red, yellow, green, for each of its heads
        double accumulator;
        string error;

        // Smooth motion (Kirill, 2026-12-10: "hackar bilen lite under gång"). The sim steps at a fixed 50 Hz and the
        // screen runs at 60 Hz or more, so drawing the latest step alone shows some steps twice and skips others -
        // a judder you see most while speeding up or braking. Instead every frame draws the moment between the last
        // two steps that the screen is actually at. Visual only: the sim, its scoring and replays are untouched.
        VehicleState egoPrev; Vec2[] npcPrev; double[] npcPrevS, npcPrevV; float[] npcBrake; bool[] npcPrevOn; Lane[] npcLanes; float[] npcPull, npcMid; RollingPose[] npcPose; double[] npcPrevTurn; bool[] npcPrevLoose; bool havePrev;
        PeopleView people;   // everybody on foot
        /// <summary>The car where the screen shows it (between sim steps), and how fast it is turning, for CarFeel.</summary>
        public Vector3 EgoDrawPos { get; private set; }
        public float EgoYawRate { get; private set; }

        /// <summary>Null while loading: nothing on screen should draw a drive that is not ready.</summary>
        public Simulation Sim { get { return Loading ? null : sim; } }
        /// <summary>The road, the town and the traffic are being built, a little each frame (PauseMenu shows how far).</summary>
        public bool Loading { get; private set; }
        /// <summary>0 to 1: the share of the building steps that is done. Not a share of the time.</summary>
        public float LoadProgress { get; private set; }
        public bool Paused { get; private set; }
        /// <summary>Set up and drawn, but not started: the start menu is up (before every run, Kirill 2026-12-10).</summary>
        public bool Waiting { get; private set; }
        /// <summary>Steps in the planned route, for the start menu. 0 when there is no lesson.</summary>
        public int PlannedSteps { get { return lesson != null ? lesson.Lesson.Steps.Count : 0; } }
        /// <summary>Stopped from the menu. An aborted lesson is neither passed nor failed and produces no report.</summary>
        public bool Aborted { get; private set; }
        /// <summary>The lesson (or free drive) has ended by itself or been aborted.</summary>
        public bool Over { get { return !Waiting && !Loading && (Aborted || sim == null || sim.Done || (laps != null && laps.Done) || (lesson != null && lesson.Done)); } }
        float clock;   // lesson time on screen: stands still while paused, so a line does not fade behind the menu
        public RunReport Report { get; private set; }

        // ---- the course (2026-12-14): lessons in order, each opened by passing the one before
        /// <summary>The course from StreamingAssets/course/course.json, or null when there is none (then the
        /// scene's own track and lesson settings are used, as before).</summary>
        public Course Course { get; private set; }
        /// <summary>The course lesson being driven, or null outside the course.</summary>
        public CourseStep Step { get; private set; }
        /// <summary>The learner's record. Saved after every finished, graded drive of a course lesson.</summary>
        public CourseProgress Progress { get; private set; }
        /// <summary>Set when the drive just finished opened a lesson that was locked before it.</summary>
        public CourseStep JustOpened { get; private set; }
        public int StepIndex { get { return Course != null && Step != null ? Course.Steps.IndexOf(Step) : -1; } }
        public LessonRun Lesson { get { return lesson; } }

        // ---- a lesson that compares two laps (alcohol, slippery road; SimCore TwoLaps): no route, no points, no record
        TwoLaps laps;
        /// <summary>The same stretch twice instead of a route. Null in an ordinary lesson.</summary>
        public TwoLaps Laps { get { return laps; } }

        void Start()
        {
            // Added 2026-12-13. A scene built before then gets them here, so it does not need building again.
            if (GetComponent<Speedometer>() == null) gameObject.AddComponent<Speedometer>().Runner = this;
            if (GetComponent<Minimap>() == null) gameObject.AddComponent<Minimap>().Runner = this;
            if (GetComponent<FaultCoach>() == null) gameObject.AddComponent<FaultCoach>().Runner = this;
            if (UnityEngine.Object.FindAnyObjectByType<SceneLook>() == null) gameObject.AddComponent<SceneLook>();
            if (GetComponent<CarSound>() == null) gameObject.AddComponent<CarSound>().Runner = this;
            if (GetComponent<PhoneScreen>() == null) gameObject.AddComponent<PhoneScreen>().Runner = this;
            ApplySettings();
            GameSettings.Changed += ApplySettings;
            LoadCourse();
            Begin();
        }

        void OnDestroy() { GameSettings.Changed -= ApplySettings; AudioListener.pause = false; }

        void ApplySettings()
        {
            Language = GameSettings.Language;
            ShowInstructorText = GameSettings.Text;
            if (Controls != null) { Controls.Language = Language; if (Controls.Scheme != GameSettings.Scheme) Controls.SetScheme(GameSettings.Scheme); }
        }

        public void SetPaused(bool on)
        {
            if (Over || Waiting || Loading) on = false;
            Paused = on;
            if (Controls != null) Controls.Suspended = on;
            AudioListener.pause = on;
        }

        // A call, another app or the notification shade on a phone: the lesson pauses, and goes on only when the learner says so in
        // the pause menu. Without this the car drove on the moment they came back. Not on a computer, where the editor and the
        // test players lose the focus all the time.
        void OnApplicationPause(bool away) { if (away) LookedAway(); }
        void OnApplicationFocus(bool here) { if (!here) LookedAway(); }
        void LookedAway() { if (Application.isMobilePlatform && !Paused) SetPaused(true); }   // does nothing in a menu, while loading or when the lesson is over

        /// <summary>Same track, a new planned route (when RouteSeed is 0), nothing carried over.</summary>
        public void Restart()
        {
            if (Loading) return;
            SetPaused(false);
            foreach (var v in npcViews) if (v != null) Destroy(v.gameObject);
            foreach (var v in parkedVans) if (v != null) Destroy(v.gameObject);
            parkedVans.Clear(); npcViews.Clear(); npcBodies.Clear(); if (people != null) people.Clear(); people = null; havePrev = false;
            foreach (var lamps in signalLamps) for (int h = 0; h < lamps.Length; h += 3) if (lamps[h] != null) Destroy(lamps[h].transform.parent.gameObject); signalLamps.Clear(); direction = remarkText = null;
            BlurredSight.Set(0f);
            sim = null; lesson = null; laps = null; secondLap = null; Report = null; error = null; Waiting = false; JustOpened = null;
            eventsSeen = 0; crashesSeen = 0; accumulator = 0; clock = 0; Aborted = false;
            intro = null; ParkCar();
            if (Restarted != null) Restarted();
            Begin();
        }

        public void Abort()
        {
            if (Over) return;
            SetPaused(false);
            Aborted = true; intro = null; BlurredSight.Set(0f);
            if (Restarted != null) Restarted();   // stop any line still waiting to be spoken
            direction = remarkText = null;
            Debug.Log("Lesson aborted by the learner - not graded, no report.");
        }

        void LoadCourse()
        {
            Progress = GameSettings.Course;
            string path = Path.Combine(Application.streamingAssetsPath, "course", "course.json"), drives = Path.Combine(Application.streamingAssetsPath, "scenarios", "scenarios.json");
            try { Course = Course.Parse(GameFile.ReadAllText(path), ScenarioList.Parse(GameFile.ReadAllText(drives))); }
            catch (Exception e) { Course = null; Debug.LogWarning("No course (" + e.Message + "): driving the scene's own track and lesson."); return; }
            // Carry on where the learner was, if that lesson is still open; else the first open one.
            var chosen = Course.Find(GameSettings.CurrentLesson);
            int i = chosen != null ? Course.Steps.IndexOf(chosen) : -1;
            if (i < 0 || Course.Status(i, Progress) == StepStatus.Locked) i = Course.NextUp(Progress);
            ApplyStep(Course.Steps[i]);
        }

        /// <summary>Drive this course lesson: a new track (the road and town are rebuilt for it) or the same one,
        /// and the lesson starts over. A locked lesson is refused.</summary>
        public void Load(CourseStep s)
        {
            if (Course == null || s == null || Loading) return;
            int i = Course.Steps.IndexOf(s);
            if (i < 0 || Course.Status(i, Progress) == StepStatus.Locked) return;
            ApplyStep(s);
            Restart();
        }

        void ApplyStep(CourseStep s)
        {
            Step = s; JustOpened = null;
            GameSettings.CurrentLesson = s.Id;
            LookDirector.Lesson(s.Weather, s.Evening, (float)s.Drive.SightM);   // before the road and the town, never while driving
            TrackFile = s.TrackFile;
            if (s.Planned) { PlanRoute = true; MinDecisions = s.MinDecisions; MaxDecisions = s.MaxDecisions; RouteSeed = 0; }
            else { PlanRoute = false; LessonFile = s.LessonFile; }   // neither when it compares two laps
            // The road and the town are drawn from the same track file. Begin builds them again when it has changed.
            var view = UnityEngine.Object.FindAnyObjectByType<TrackView>();
            if (view != null && view.TrackFile != s.TrackFile) { view.TrackFile = s.TrackFile; viewStale = true; }
            var town = UnityEngine.Object.FindAnyObjectByType<TownDressing>();
            if (town != null && town.TrackFile != s.TrackFile) { town.TrackFile = s.TrackFile; townStale = true; }
        }

        /// <summary>Records a finished, graded course drive (never an aborted one) and notes a lesson it opened.</summary>
        void RecordCourse()
        {
            if (Course == null || Step == null || lesson == null || !lesson.Done || Aborted || sim.Left != LeftArea.No) return;   // cut short by leaving the area: its score says nothing about the lesson
            int i = Course.Steps.IndexOf(Step);
            bool nextWasLocked = i + 1 < Course.Steps.Count && Course.Status(i + 1, Progress) == StepStatus.Locked;
            Progress.Record(Step.Id, lesson.Score, lesson.Passed);
            GameSettings.Course = Progress;
            JustOpened = nextWasLocked && Course.Status(i + 1, Progress) != StepStatus.Locked ? Course.Steps[i + 1] : null;
        }

        bool viewStale, townStale;
        const double LoadSliceS = 0.025;   // of work a frame while loading: the loading screen still moves

        void Begin() { if (!Loading) StartCoroutine(Load()); }

        /// <summary>Runs LoadSteps a slice at a time, so the game never stands still (Kirill, 2026-12-24: the big town froze it
        /// for up to 12 seconds).</summary>
        System.Collections.IEnumerator Load()
        {
            Loading = true; LoadProgress = 0f;
            if (Controls != null) Controls.Suspended = true;
            yield return null;   // the loading screen first
            double began = Time.realtimeSinceStartupAsDouble, worst = 0; int frames = 0; bool more = true;
            for (var steps = LoadSteps(); more;)
            {
                double at = Time.realtimeSinceStartupAsDouble;
                do
                {
                    // An error must not leave the learner on the loading screen for ever.
                    try { more = steps.MoveNext(); }
                    catch (Exception e) { Debug.LogException(e, this); error = e.Message; more = false; }
                    if (!more || steps.Current < 0f) break;
                    LoadProgress = Mathf.Max(LoadProgress, steps.Current);
                } while (Time.realtimeSinceStartupAsDouble - at < LoadSliceS);
                worst = System.Math.Max(worst, Time.realtimeSinceStartupAsDouble - at); frames++;
                if (more) yield return null;
            }
            Loading = false;
            Debug.Log(string.Format("Loaded {0} in {1:0.0} s over {2} frames; the longest piece took {3:0} ms ({4})", TrackFile, Time.realtimeSinceStartupAsDouble - began, frames, worst * 1000, stages));
        }

        string stages; double stageAt;
        void Stage(string name) { double now = Time.realtimeSinceStartupAsDouble; if (name == null) stages = ""; else stages += (stages.Length > 0 ? ", " : "") + name + " " + (now - stageAt).ToString("0.0") + " s"; stageAt = now; }

        /// <summary>Everything between choosing a lesson and the start menu. Gives how far it has come, 0 to 1; a negative
        /// step means: carry on next frame.</summary>
        IEnumerator<float> LoadSteps()
        {
            Stage(null);
            for (var read = TrackFiles.Read(TrackFile); read.MoveNext();) yield return read.Current;
            // The file's track is shared and kept, so what this lesson asks for goes on a copy.
            try { track = TrackFiles.Get(TrackFile); if (Step != null) track = Step.Drive.On(track); }
            catch (TrackFormatException ex) { error = ex.Message; Debug.LogError(error); }
            catch (IOException ex) { error = "Could not read " + TrackFile + ": " + ex.Message; Debug.LogError(error); }
            if (error != null) yield break;
            Stage("track"); yield return 0.05f;

            // The town before the simulation, which takes its solid footprints.
            var view = UnityEngine.Object.FindAnyObjectByType<TrackView>();
            if (view != null && (viewStale || view.BuiltFor == null))
            {
                viewStale = false; Track t = TrackOf(view.TrackFile);
                if (t != null) for (var part = view.Build(t); part.MoveNext();) yield return 0.05f + 0.05f * part.Current;
            }
            Stage("road");
            var town = UnityEngine.Object.FindAnyObjectByType<TownDressing>();
            if (town != null && (townStale || town.BuiltFor == null))
            {
                townStale = false; Track t = TrackOf(town.TrackFile);
                if (t != null)
                {
                    for (var part = town.Build(t); part.MoveNext();) yield return 0.1f + 0.6f * part.Current;
                    town.AwaitSettle();
                }
            }
            Stage("town");

            if (Controls != null) Controls.Language = Language;
            // A different town every drive (Kirill, 2026-12-22): a fresh seed per run unless one is set.
            uint simSeed = Seed != 0 ? Seed : (uint)UnityEngine.Random.Range(1, int.MaxValue);
            if (Seed == 0) Debug.Log("Traffic seed " + simSeed + " (set TrackRunner.Seed to this to repeat the run)");
            // The trees, lamp posts and houses the town is dressed with are solid (Kirill, 2026-12-14).
            IList<Obstacle> solids = town != null && town.BuiltFor == track.Id && town.Solids.Count > 0 ? town.Solids : null;
            // A danger drive: children, vans before the crossings, buses letting people on and off.
            solids = DangerPlaces.Place(track, simSeed, solids);
            if (track.ParkedVans != null) foreach (var v in track.ParkedVans) Stand(v.Id, "van", HiddenPeople.VanLengthM, v.Mid, v.Heading);
            if (track.Buses != null) foreach (var b in track.Buses) Stand(b.Id, "bus", StandingBuses.LengthM, b.Mid, b.Heading);
            laps = Step != null && Step.Compares ? new TwoLaps(Step.Drive) : null;
            bool brakes = InstructorBrake;
            Func<Track, Simulation> makeOn = on =>
            {
                var made = new Simulation(on, simSeed);
                if (brakes) made.EnableInstructorBrake();
                made.EnableEngineBraking();
                made.EnableInstructorSteering();   // the learner's setting goes in with the controls (ReadInput). On the late lap too:
                                                   // the learner is meant to feel the delay, not to hit a tree
                made.EnablePracticeArea();         // always: no setting lets the car leave the roads (Kirill, 2026-12-24)
                if (solids != null) made.SetObstacles(solids);
                if (laps == null) made.EnableSignalCheck();   // blinkers cost points (Kirill, 2026-12-25); the two laps are about something else
                made.EnableCrashes();   // cars are solid: a crash is a hit (Kirill, 2026-12-24)
                return made;
            };
            Track first = track; Func<Simulation> make = () => makeOn(first);
#if !UNITY_WEBGL || UNITY_EDITOR   // plain C#, so it can be made on another thread; a web page has only one
            var making = System.Threading.Tasks.Task.Run(make);
            while (!making.IsCompleted) yield return -1f;
            sim = making.GetAwaiter().GetResult();   // an error comes out here, and Load shows it
#else
            sim = make();
#endif
            secondLap = null;
            if (laps != null)
            {
                // The second lap's town is made while the first is driven, so there is no wait between them.
                Track again = Step.Drive.On(track); secondLap = () => makeOn(again);
#if !UNITY_WEBGL || UNITY_EDITOR
                var ahead = System.Threading.Tasks.Task.Run(secondLap); secondLap = () => ahead.GetAwaiter().GetResult();
#endif
                BeginLap();
            }
            Stage("simulation"); yield return 0.72f;
            if (solids == null) Debug.Log("No dressed town for " + track.Id + ": nothing beside the road is solid on this drive.");
            if (NpcPrefab != null)
            {
                // Copies of the prefab without its body: hundreds of cars, of which a few dozen are ever near (CarBody.Update).
                var bare = Instantiate(NpcPrefab, transform); bare.name = "npc template"; bare.SetActive(false);
                var shell = bare.GetComponentInChildren<CarBody>(true); if (shell != null) shell.Strip();
                yield return -1f;   // Destroy takes effect at the end of the frame
                foreach (var n in track.Npcs)
                {
                    yield return 0.72f + 0.05f * npcViews.Count / track.Npcs.Count;
                    // Vans, lorries and buses have bodies of their own. (Older tracks carry no kind: anything long is a bus.)
                    string large = n.Kind == "van" || n.Kind == "lorry" ? n.Kind : n.Kind == "bus" || n.LengthM > 6 ? "bus" : null;
                    if (large != null)
                    {
                        var big = CarBody.BuildLarge(n.Id, large, (float)n.LengthM, transform);
                        npcViews.Add(big.transform.parent); npcBodies.Add(big);
                        continue;
                    }
                    var go = Instantiate(bare, transform);
                    // Other road users get a colour and body shape of their own, picked from the NPC id so they are the same every run.
                    var body = go.GetComponentInChildren<CarBody>(true);
                    if (body != null) { body.Paint = CarBody.TrafficColour(n.Id); body.Shape = CarBody.TrafficShape(n.Id); }
                    go.name = "npc:" + n.Id;
                    npcViews.Add(go.transform); npcBodies.Add(body);
                }
                Destroy(bare);
            }
            people = new PeopleView(track, transform, town != null && town.BuiltFor == track.Id ? town.Solids : null);
            npcPrev = new Vec2[track.Npcs.Count]; npcPrevOn = new bool[track.Npcs.Count]; npcPrevS = new double[track.Npcs.Count]; npcPrevV = new double[track.Npcs.Count]; npcBrake = new float[track.Npcs.Count];
            npcLanes = new Lane[track.Npcs.Count]; npcPull = new float[track.Npcs.Count]; npcMid = new float[track.Npcs.Count]; npcPose = new RollingPose[track.Npcs.Count]; npcPrevTurn = new double[track.Npcs.Count]; npcPrevLoose = new bool[track.Npcs.Count];
            for (int i = 0; i < track.Npcs.Count; i++) { Lane ln; npcLanes[i] = track.Lanes.TryGetValue(track.Npcs[i].Lane, out ln) ? ln : null; }
            havePrev = false;
            foreach (var sg in track.Signals) { signalLamps.Add(MakeSignal(sg)); yield return 0.77f; }
            StartLesson();
            Draw();
            Stage("traffic"); yield return 0.78f;
            if (town != null) for (var part = town.Settle(EgoDrawPos); part.MoveNext();) yield return 0.78f + 0.21f * part.Current;
            Stage("houses in view");
            // The cars in view get their bodies in their own Update, a few a frame.
            yield return -1f; yield return -1f;
            for (int k = 0; k < 120 && CarBody.StillBuilding; k++) yield return -1f;
            Stage("cars in view"); yield return 1f;
            // Wait at the start menu. Nothing moves and the instructor stays quiet until StartDriving().
            Waiting = true;
            keyReverse = false;
            if (Controls != null) { Controls.Suspended = true; Controls.ResetGear(); Controls.InstructorBraking = false; }   // every lesson starts in drive
        }

        /// <summary>A road or town may have a track file of its own in a scene without a course.</summary>
        static Track TrackOf(string file)
        {
            try { return TrackFiles.Get(file); }
            catch (Exception e) when (e is TrackFormatException || e is IOException) { Debug.LogError("Could not read " + file + ": " + e.Message); return null; }
        }

        Func<Simulation> secondLap;
        void BeginLap()
        {
            sim.StopAtEndZone = false;
            laps.Begin(sim, sim.Seed);
            BlurredSight.Set(laps.Lap == 1 ? (float)Step.Drive.Blur : 0f);
        }

        /// <summary>Back to where the stretch began, and the instructor says what is different now.</summary>
        void NextLap()
        {
            sim = secondLap(); track = sim.Track;
            BeginLap();
            havePrev = false; crashesSeen = 0; accumulator = 0; direction = remarkText = null;
            if (Controls != null) { Controls.ResetGear(); Controls.InstructorBraking = false; }
            keyReverse = false;
            Draw();
            introKeys.Clear(); introKeys.Add(laps.Opening); Introduce();
        }

        /// <summary>"Starta körlektionen": the instructor's first words, and the clock starts.</summary>
        public void StartDriving()
        {
            if (!Waiting) return;
            Waiting = false;
            if (Controls != null) Controls.Suspended = false;
            introKeys.Clear();
            if (WantsIntro()) { introduced = Step.Id; for (int i = 0; i < Step.Intro(true).Length; i++) introKeys.Add(Step.IntroKey(i)); }
            if (laps != null) introKeys.Add(laps.Opening);
            if (introKeys.Count > 0) Introduce(); else SetOff();
        }

        void Introduce()
        {
            var lines = new string[introKeys.Count]; for (int i = 0; i < lines.Length; i++) lines[i] = IntroLine(i, Language != "en");
            intro = new LessonIntro(lines); SayIntro();
        }

        /// <summary>A line of the lesson's own introduction, or what is said before a lap.</summary>
        string IntroLine(int i, bool sv)
        {
            for (int k = 0; k < Step.Intro(sv).Length; k++) if (Step.IntroKey(k) == introKeys[i]) return Step.Intro(sv)[k];
            return ImpairedDrive.Line(introKeys[i], sv);
        }

        /// <summary>Not when driving the same lesson again: the learner has just heard it. And not when there is no way to give it.</summary>
        bool WantsIntro()
        {
            return (lesson != null || laps != null) && Step != null && Step.Intro(true).Length > 0 && introduced != Step.Id
                && (ShowInstructorText || (VoiceHas != null && VoiceHas(Step.IntroKey(0))));
        }

        void SayIntro()
        {
            string text = IntroLine(intro.Line, Language != "en");
            Debug.Log("[Instructor] " + text);
            if (InstructorSaid != null) InstructorSaid(new LessonEvent { Kind = LessonEventKind.Intro, StepId = introKeys[intro.Line] }, text);
        }

        public void SkipIntro() { if (intro != null) { intro = null; SetOff(); } }

        /// <summary>The clock starts: at once, or after the teacher's introduction.</summary>
        void SetOff()
        {
            if (AskToStart()) return;   // comes back here once the learner has started the car and chosen D
            if (lesson != null) lesson.Observe();
            Speak();
        }

        // A vehicle signal, as TSFS 2014:30 wants it: the lower edge of the green lens 2.3 m up, 20 cm lenses, and at
        // least two signals for every approach, one of them on the left. That one hangs on the pole of the signal for the
        // oncoming traffic, across the junction. A third hangs across the junction on the right: at the stop line the
        // near signal is above the windscreen and the left one behind the pillar, so that is the one the driver reads.
        const float GreenLensY = 2.41f, LensM = 0.21f, LensStep = 0.30f;

        Renderer[] MakeSignal(TrafficSignal sg)
        {
            var at = new Vector3((float)sg.Pos.X, 0f, (float)sg.Pos.Y);
            float yaw = 90f - (float)sg.FacingDeg;
            var root = new GameObject("signal:" + sg.Id).transform;
            root.SetParent(transform, false);
            root.position = at; root.rotation = Quaternion.Euler(0f, yaw, 0f);
            SignalPole(root);
            var lamps = new List<Renderer>();
            lamps.AddRange(SignalHead(root, 0.17f));

            TrafficSignal across = null;
            foreach (var o in track.Signals)
            {
                double turn = System.Math.Abs(((o.FacingDeg - sg.FacingDeg) % 360 + 360) % 360 - 180);
                if (o != sg && turn < 20 && Vec2.Distance(o.Pos, sg.Pos) < 30) { across = o; break; }
            }
            var second = new GameObject("signal:" + sg.Id + " left").transform;
            second.SetParent(transform, false);
            second.rotation = root.rotation;
            if (across != null) second.position = new Vector3((float)across.Pos.X, 0f, (float)across.Pos.Y);
            else
            {
                // Nobody comes the other way: its own pole, straight across the street.
                Vec2 a = sg.LineA, b = sg.LineB; if (Vec2.Distance(sg.Pos, a) > Vec2.Distance(sg.Pos, b)) { var t = a; a = b; b = t; }
                Vec2 u = b - a; double l = System.Math.Max(0.1, u.Length); u = u * (1.0 / l);
                Vec2 q = sg.Pos + u * (((b - sg.Pos).X * u.X + (b - sg.Pos).Y * u.Y) + 1.1);
                second.position = new Vector3((float)q.X, 0f, (float)q.Y);
                SignalPole(second);
            }
            lamps.AddRange(SignalHead(second, 0.17f));

            // Across on the right, on the pole that stands there for the cross traffic, or on its own.
            double face = sg.FacingDeg * System.Math.PI / 180.0;
            Vec2 ahead = new Vec2(-System.Math.Cos(face), -System.Math.Sin(face));
            double far = 13;   // as far as across an ordinary junction: nearer, the inside mirror hides it
            if (across != null) { Vec2 d = across.Pos - sg.Pos; far = d.X * ahead.X + d.Y * ahead.Y; }
            Vec2 corner = sg.Pos + ahead * far;
            bool shared = false;
            foreach (var o in track.Signals) if (o != sg && Vec2.Distance(o.Pos, corner) < 3) { corner = o.Pos; shared = true; break; }
            var third = new GameObject("signal:" + sg.Id + " far right").transform;
            third.SetParent(transform, false);
            third.position = new Vector3((float)corner.X, 0f, (float)corner.Y); third.rotation = root.rotation;
            if (!shared) SignalPole(third);
            // Held further out, so it clears the heads facing the other streets.
            const float arm = 0.44f;
            for (int s = 0; s < 2; s++) Part(third, PrimitiveType.Cube, new Vector3(0f, GreenLensY + s * 2f * LensStep, arm * 0.5f), new Vector3(0.04f, 0.04f, arm), VisualLook.Graphite);
            lamps.AddRange(SignalHead(third, arm));
            return lamps.ToArray();
        }

        static void SignalPole(Transform root)
        {
            const float top = GreenLensY + 2f * LensStep + 0.3f;
            Part(root, PrimitiveType.Cylinder, new Vector3(0, top * 0.5f, 0), new Vector3(0.11f, top * 0.5f, 0.11f), new Color(0.35f, 0.41f, 0.47f));
        }

        /// <summary>Red over yellow over green in a black housing with a dark screen behind, in front of the pole. Two of
        /// them fit back to back on one pole.</summary>
        static Renderer[] SignalHead(Transform root, float forward)
        {
            float mid = GreenLensY + LensStep;
            Part(root, PrimitiveType.Cube, new Vector3(0, mid, forward - 0.07f), new Vector3(0.50f, 1.16f, 0.02f), VisualLook.Graphite);
            var housing = new GameObject("bevelled signal housing");
            housing.transform.SetParent(root, false);
            housing.transform.localPosition = new Vector3(0, mid, forward);
            housing.transform.localScale = new Vector3(0.32f, 0.98f, 0.18f);
            housing.AddComponent<MeshFilter>().sharedMesh = VisualLook.ChamferedBox;
            housing.AddComponent<MeshRenderer>().sharedMaterial = SignalHousing(VisualLook.Graphite);
            var lamps = new Renderer[3];
            for (int k = 0; k < 3; k++)
            {
                float y = GreenLensY + (2 - k) * LensStep;
                // A deep hood round each lens, so a driver at the line does not take the cross street's green for their own.
                Part(root, PrimitiveType.Cube, new Vector3(0, y + 0.122f, forward + 0.215f), new Vector3(0.25f, 0.014f, 0.25f), VisualLook.Graphite);
                for (int s = -1; s <= 1; s += 2)
                    Part(root, PrimitiveType.Cube, new Vector3(s * 0.12f, y, forward + 0.215f), new Vector3(0.014f, 0.24f, 0.25f), VisualLook.Graphite);
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(root, false);
                go.transform.localPosition = new Vector3(0, y, forward + 0.09f);
                go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                go.transform.localScale = new Vector3(LensM, 0.015f, LensM);
                lamps[k] = go.GetComponent<Renderer>();
                lamps[k].sharedMaterial = LampMat(LampOff[k]); lamps[k].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return lamps;
        }

        static readonly Color[] LampOn = { new Color(1f, 0.12f, 0.08f), new Color(1f, 0.75f, 0.05f), new Color(0.15f, 0.95f, 0.35f) };
        static readonly Color[] LampOff = { new Color(0.22f, 0.05f, 0.05f), new Color(0.22f, 0.17f, 0.04f), new Color(0.04f, 0.18f, 0.08f) };
        static readonly Dictionary<Color, Material> lampMats = new Dictionary<Color, Material>();
        static Material LampMat(Color c)
        {
            Material m;
            if (lampMats.TryGetValue(c, out m) && m != null) return m;
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader s = Shader.Find(srp ? "Universal Render Pipeline/Unlit" : "Unlit/Color");   // unlit: a lit lamp glows in shade
            m = c.maxColorComponent > 0.5f ? LookMat.Lamp(c, 2.3f, 0.7f, false) : null;   // a lit one shines, and scatters in its glass
            if (m == null) m = new Material(s) { color = c };
            lampMats[c] = m;
            return m;
        }

        static readonly Dictionary<Color, Material> signalHousing = new Dictionary<Color, Material>();
        static Material SignalHousing(Color c)
        {
            Material m;
            if (signalHousing.TryGetValue(c, out m) && m != null) return m;
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader s = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
            if (s == null) s = Shader.Find("Standard");
            m = new Material(s) { color = c, hideFlags = HideFlags.DontSave };
            VisualLook.Matte(m, 0.18f);
            signalHousing[c] = m;
            return m;
        }

        static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Color c)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = SignalHousing(c);
        }

        void Update()
        {
            if (Loading) return;
            if (Waiting) { if (Input.GetKeyDown(KeyCode.Return)) StartDriving(); return; }
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) SetPaused(!Paused);
            if (Paused || Over) return;
            clock += Time.deltaTime;
            if (intro != null)
            {
                bool gas = ReadControls().Throttle > 0.1 || Input.GetKeyDown(KeyCode.Return);
                if (intro.Step(Time.deltaTime, VoiceSpeaking != null && VoiceSpeaking(), gas)) SayIntro();
                if (intro.Done) SkipIntro();
                return;
            }
            if (StartingCar) { StepCarStart(); return; }
            // Fixed-step catch-up: the simulation must never see a variable dt, or replays stop matching.
            accumulator += Time.deltaTime;
            int guard = 0;
            while (accumulator >= Simulation.Dt && !sim.Done && (laps == null || !laps.LapOver) && guard++ < 10)
            {
                Remember();
                var hands = ReadInput();
                sim.Step(hands);
                if (lesson != null) lesson.Observe();
                if (laps != null) SayDrive(laps.Observe(hands));
                accumulator -= Simulation.Dt;
            }
            if (Controls != null) { Controls.InstructorBraking = sim.Braking != BrakeReason.None; Controls.Heading = sim.Ego.Heading; Controls.Speed = sim.Ego.Speed; }
            Speak();
            Draw();
            for (; crashesSeen < sim.Crashes.Count; crashesSeen++) if (Crashed != null) Crashed(sim.Crashes[crashesSeen]);
            if (laps != null)
            {
                if (laps.LapOver && !laps.Done && !sim.Done) NextLap();
                else if (Over) { BlurredSight.Set(0f); direction = null; }   // the end screen: FaultCoach
                return;
            }
            if ((sim.Done || (lesson != null && lesson.Done)) && Report == null && !Aborted)
            {
                Report = Scorer.Build(sim);
                Debug.Log("Run finished: " + Report.ToJson());
                RecordCourse();
            }
        }

        /// <summary>A van or a bus that stands still for the whole drive.</summary>
        void Stand(string id, string kind, double lengthM, Vec2 mid, double heading)
        {
            var body = CarBody.BuildLarge(id, kind, (float)lengthM, transform).transform.parent;
            // Its origin is 3.6 m behind its front, as for the traffic.
            double x = mid.X + Math.Cos(heading) * (lengthM / 2 - 3.6), y = mid.Y + Math.Sin(heading) * (lengthM / 2 - 3.6);
            body.position = new Vector3((float)x, 0f, (float)y); body.rotation = Quaternion.Euler(0f, 90f - (float)(heading * 180 / Math.PI), 0f);
            parkedVans.Add(body);
        }

        void StartLesson()
        {
            if (laps != null) return;   // no route
            if (PlanRoute)
            {
                uint seed = RouteSeed != 0 ? RouteSeed : (uint)UnityEngine.Random.Range(1, int.MaxValue);
                Lesson planned = track.Network != null ? RoutePlanner.PlanWithMost(track, seed, Step != null ? Step.Drive.Plan() : new PlanOptions { MinJunctions = MinDecisions, Junctions = Mathf.Max(MinDecisions, MaxDecisions), AvoidEarlyDeadEnds = true }) : null;
                if (planned == null) { error = "This track has no road network a route can be planned on."; Debug.LogError(error); return; }
                Debug.Log("Planned route, seed " + seed + ": " + planned.Steps.Count + " steps");
                if (Step != null && planned.Options.MinChildren < Step.Drive.MinChildren) Debug.LogWarning("Few places for this danger drive: the route has at least " + planned.Options.MinChildren);
                lesson = new LessonRun(planned, sim);   // first Observe (the intro) waits for StartDriving
                return;
            }
            if (string.IsNullOrEmpty(LessonFile)) return;
            string path = Path.Combine(Application.streamingAssetsPath, "lessons", LessonFile);
            try
            {
                lesson = new LessonRun(LessonLoader.Parse(GameFile.ReadAllText(path), track), sim);
            }
            catch (LessonFormatException ex) { error = ex.Message; Debug.LogError(error); lesson = null; }
            catch (IOException ex) { error = "Could not read " + path + ": " + ex.Message; Debug.LogError(error); lesson = null; }
        }

        /// <summary>"Stanna nu!" and "Kör vidare": the clip key from TwoLaps, or null.</summary>
        void SayDrive(string key)
        {
            if (key == null) return;
            string text = ImpairedDrive.Line(key, Language != "en");
            direction = text; directionAt = clock; directionIsVerdict = false;
            Debug.Log("[Instructor] " + text);
            if (InstructorSaid != null) InstructorSaid(new LessonEvent { Kind = LessonEventKind.Drive, StepId = key }, text);
        }

        // Turns new lesson events into lines. Several can land in one frame ("Bra." then the next direction); they go
        // to different places on screen, so both are readable.
        void Speak()
        {
            if (lesson == null) return;
            for (; eventsSeen < lesson.Events.Count; eventsSeen++)
            {
                var e = lesson.Events[eventsSeen];
                if (LessonText.EndsDirection(e)) direction = null;
                string text = LessonText.Say(e, Language);
                if (string.IsNullOrEmpty(text)) continue;
                if (LessonText.Channel(e) == LineChannel.Direction)
                { direction = text; directionAt = clock; directionIsVerdict = e.Kind == LessonEventKind.Finished; }
                else { remarkText = text; remarkAt = clock; remarkTone = LessonText.Tone(e); }
                Debug.Log("[Instructor] " + text);
                if (InstructorSaid != null) InstructorSaid(e, text);
            }
        }

        bool keyReverse;
        readonly BrakePedal keyPedal = new BrakePedal();

        VehicleInput ReadInput()
        {
            var i = ReadControls();
            i.NoSteeringHelp = !GameSettings.InstructorSteers;
            return i;
        }

        VehicleInput ReadControls()
        {
            if (Controls != null) return Controls.Current;
            float steer = Input.GetAxisRaw("Horizontal") * -1f;        // sim: positive steer = left
            float v = Input.GetAxisRaw("Vertical");
            if (Input.GetKeyDown(KeyCode.R)) keyReverse = !keyReverse;
            double brk = keyPedal.Step(Mathf.Max(0f, -v), Input.GetKey(KeyCode.Space), Time.deltaTime);   // see SimCore BrakePedal
            return new VehicleInput(Mathf.Max(0f, v), brk, steer, keyReverse);
        }

        void Remember()
        {
            egoPrev = sim.Ego;
            for (int i = 0; i < npcPrev.Length && i < sim.Npcs.Length; i++)
            {
                // Brake lights: slowing harder than lifting off the throttle does, or held at a standstill. They stay on a
                // moment after, so that they do not flicker while a driver follows another.
                double v = sim.Npcs[i].Speed;
                npcBrake[i] = v < 0.1 || (npcPrevV[i] - v) / Simulation.Dt > 0.7 ? 0.3f : npcBrake[i] - (float)Simulation.Dt;
                npcPull[i] = (float)((v - npcPrevV[i]) / Simulation.Dt);   // speeding up (+) or slowing down, for the body's pitch
                npcPrevV[i] = v;
                npcPrev[i] = sim.Npcs[i].Pos; npcPrevS[i] = sim.Npcs[i].S; npcPrevOn[i] = sim.Npcs[i].Active;
                npcPrevLoose[i] = sim.Npcs[i].Loose; npcPrevTurn[i] = sim.Npcs[i].Heading;
            }
            people.Remember(sim);
            havePrev = true;
        }

        static Vector3 Lerp(Vec2 a, Vec2 b, float k) { return new Vector3((float)(a.X + (b.X - a.X) * k), 0f, (float)(a.Y + (b.Y - a.Y) * k)); }

        void Draw()
        {
            // How far the screen is between the previous step and the latest one. While stopped (start menu,
            // pause, verdict) nothing steps, so draw the latest step as it is.
            bool running = havePrev && !Waiting && !Paused && !Over;
            float k = running ? Mathf.Clamp01((float)(accumulator / Simulation.Dt)) : 1f;
            VehicleState from = running ? egoPrev : sim.Ego;
            float hPrev = (float)(from.Heading * Mathf.Rad2Deg), hNow = (float)(sim.Ego.Heading * Mathf.Rad2Deg);
            EgoYawRate = running ? Mathf.DeltaAngle(hPrev, hNow) * Mathf.Deg2Rad / (float)Simulation.Dt : 0f;
            EgoDrawPos = Lerp(from.Pos, sim.Ego.Pos, k);
            if (EgoView != null)
            {
                EgoView.position = EgoDrawPos;
                EgoView.rotation = Quaternion.Euler(0f, 90f - Mathf.LerpAngle(hPrev, hNow, k), 0f);
            }
            if (egoBody == null && EgoView != null) egoBody = EgoView.GetComponentInChildren<CarBody>();
            if (egoBody != null)
            {
                float rolled = running ? (float)sim.Ego.Speed * Time.deltaTime : 0f;
                egoBody.Drive(-(float)(sim.Ego.SteerAngle * Mathf.Rad2Deg), rolled, 0f, 0f, 0f);
            }
            if (SteeredWheels != null)
            {
                // The sim's positive steer is to the left; Unity's positive yaw is to the right.
                float deg = -(float)(sim.Ego.SteerAngle * Mathf.Rad2Deg);
                for (int i = 0; i < SteeredWheels.Length; i++)
                    if (SteeredWheels[i] != null) SteeredWheels[i].localRotation = Quaternion.Euler(0f, deg, 0f);
            }
            for (int i = 0; i < signalLamps.Count && i < sim.Lights.Length; i++)
            {
                SignalLight l = sim.Lights[i];
                bool r = l == SignalLight.Red || l == SignalLight.RedYellow, y = l == SignalLight.Yellow || l == SignalLight.RedYellow, g = l == SignalLight.Green;
                for (int h = 0; h + 2 < signalLamps[i].Length; h += 3)   // every head of this signal shows the same
                {
                    signalLamps[i][h].sharedMaterial = LampMat(r ? LampOn[0] : LampOff[0]);
                    signalLamps[i][h + 1].sharedMaterial = LampMat(y ? LampOn[1] : LampOff[1]);
                    signalLamps[i][h + 2].sharedMaterial = LampMat(g ? LampOn[2] : LampOff[2]);
                }
            }
            // Far away (beyond the fog's thick part) people and cars are not drawn or animated: a big town has
            // hundreds of each, and the CPU cost of posing them is real on a phone.
            var cam = Camera.main; Vector3 eye = cam != null ? cam.transform.position : EgoView != null ? EgoView.position : Vector3.zero;
            float farSq = DrawDistance * DrawDistance;
            people.Draw(sim, running, k, eye, DrawDistance);
            for (int i = 0; i < npcViews.Count && i < sim.Npcs.Length; i++)
            {
                float ndx = (float)sim.Npcs[i].Pos.X - eye.x, ndz = (float)sim.Npcs[i].Pos.Y - eye.z;
                // A car that came back may be on another of its ways (NpcSpec.Alts): follow the lane it drives now. Before
                // the show test: one that came back out of sight kept its old way, and was drawn there (2026-12-22).
                bool newWay = false;
                if (npcLanes != null && i < npcLanes.Length)
                {
                    string way = sim.NpcSpecOf(i).Lane; Lane cur;
                    if ((npcLanes[i] == null || npcLanes[i].Id != way) && track.Lanes.TryGetValue(way, out cur)) { npcLanes[i] = cur; newWay = true; }
                }
                bool show = sim.Npcs[i].Active && ndx * ndx + ndz * ndz < farSq;
                if (npcViews[i].gameObject.activeSelf != show) npcViews[i].gameObject.SetActive(show);
                if (!show) continue;
                if (i < npcBodies.Count && npcBodies[i] != null) 
                {
                    npcBodies[i].Signal = sim.Npcs[i].Turn;   // they blink before they turn
                    npcBodies[i].Braking = npcBrake[i] > 0f;
                }
                if (sim.Npcs[i].Loose)
                {
                    // Knocked off its way by a crash: where the simulation has it, not on its lane.
                    bool smooth = running && npcPrevOn[i] && npcPrevLoose[i];
                    float now = (float)(sim.Npcs[i].Heading * Mathf.Rad2Deg), was = smooth ? (float)(npcPrevTurn[i] * Mathf.Rad2Deg) : now;
                    npcViews[i].position = Lerp(smooth ? npcPrev[i] : sim.Npcs[i].Pos, sim.Npcs[i].Pos, k);
                    npcViews[i].rotation = Quaternion.Euler(0f, 90f - Mathf.LerpAngle(was, now, k), 0f);
                    if (i < npcBodies.Count && npcBodies[i] != null) npcBodies[i].Drive(0f, running ? (float)sim.Npcs[i].Speed * Time.deltaTime : 0f, 0f, 0f, running ? Time.deltaTime : 0f);
                    continue;
                }
                bool fresh = newWay || !running || !npcPrevOn[i] || sim.Npcs[i].S < npcPrevS[i];   // just appeared or respawned
                var lane = npcLanes != null && i < npcLanes.Length ? npcLanes[i] : null;
                if (lane != null)
                {
                    // The body follows its path the way a real car does: the rear wheels never slide sideways, the nose
                    // swings a little wide and the front wheels steer (RollingPose; Kirill, 2026-12-14 "svänger också
                    // mjukt inte bara vrider sig om" and 2026-12-23 "more natural while turning").
                    double sNow = fresh ? sim.Npcs[i].S : npcPrevS[i] + (sim.Npcs[i].S - npcPrevS[i]) * k;
                    if (!lane.IsRing) sNow = System.Math.Min(sNow, lane.Length);
                    var body = i < npcBodies.Count ? npcBodies[i] : null;
                    float rear = body != null ? body.RearAxleZ : 0f, front = body != null ? body.FrontAxleZ : 2.7f;
                    float mid = (rear + front) * 0.5f;     // ahead of the simulation's point on the lane
                    npcPose[i].Follow(lane, sNow + mid, (front - rear) * 0.5f, fresh || npcMid[i] != mid);
                    npcMid[i] = mid;
                    var facing = Quaternion.Euler(0f, 90f - (float)npcPose[i].Heading * Mathf.Rad2Deg, 0f);
                    npcViews[i].rotation = facing;
                    npcViews[i].position = new Vector3((float)npcPose[i].Mid.X, 0f, (float)npcPose[i].Mid.Y) - facing * new Vector3(0f, 0f, mid);
                    if (body != null)
                    {
                        float v = (float)sim.Npcs[i].Speed;
                        body.Drive(-(float)npcPose[i].Steer * Mathf.Rad2Deg, (float)npcPose[i].Moved, -v * v * (float)npcPose[i].Curvature, fresh ? 0f : npcPull[i], running ? Time.deltaTime : 0f);
                    }
                    continue;
                }
                var to = fresh ? new Vector3((float)sim.Npcs[i].Pos.X, 0f, (float)sim.Npcs[i].Pos.Y) : Lerp(npcPrev[i], sim.Npcs[i].Pos, k);
                Vector3 step = new Vector3((float)(sim.Npcs[i].Pos.X - npcPrev[i].X), 0f, (float)(sim.Npcs[i].Pos.Y - npcPrev[i].Y));
                if (!fresh && step.sqrMagnitude > 1e-6f)
                    npcViews[i].rotation = Quaternion.Slerp(npcViews[i].rotation, Quaternion.LookRotation(step, Vector3.up), 1f - Mathf.Exp(-Time.deltaTime / 0.08f));
                npcViews[i].position = to;
            }
        }

        // Full for `seconds`, then a one-second fade.
        float Fade(float saidAt, float seconds) { return Mathf.Clamp01(1f - (clock - saidAt - seconds)); }

        /// <summary>Words on a card that always fit it: the card grows upwards to half as high again, then the letters shrink.</summary>
        static void CardLabel(Rect r, string text)
        {
            GUIStyle st = GameUI.CardText; var c = new GUIContent(text); int keep = st.fontSize;
            float most = r.height * 1.5f, need = st.CalcHeight(c, r.width);
            while (need > most && st.fontSize > 9) { st.fontSize--; need = st.CalcHeight(c, r.width); }
            float h = Mathf.Clamp(need, r.height, most);
            GUI.Label(new Rect(r.x, r.yMax - h, r.width, h), c, st);
            st.fontSize = keep;
        }

        void ScoreCard(float u, bool sv)
        {
            Rect sr = new Rect(GameUI.Safe.xMax - u * 4.2f - GameUI.Edge, GameUI.Safe.y + GameUI.Edge, u * 4.2f, u * 1.35f);
            GUI.Box(sr, GUIContent.none, GameUI.CardStyle);
            GUI.Label(new Rect(sr.x + u * 0.3f, sr.y + u * 0.08f, sr.width - u * 0.6f, u * 0.65f), (sv ? "Poäng " : "Score ") + lesson.Score, GameUI.Title);
            GUI.Label(new Rect(sr.x + u * 0.3f, sr.y + u * 0.7f, sr.width - u * 0.6f, u * 0.55f),
                string.Format(sv ? "Rutt −{0} · Regler −{1}" : "Route −{0} · Rules −{1}", lesson.RouteLost, lesson.RulesLost), GameUI.Muted_);
        }

        /// <summary>Why the instructor is braking: for whom, or for which limit.</summary>
        string BrakingWhy(bool sv)
        {
            if (sim.Braking == BrakeReason.Pedestrian) return sv ? "Läraren bromsar: gående" : "Instructor braking: pedestrian";
            if (sim.Braking == BrakeReason.Area) return sim.Left == LeftArea.OffRoad ? (sv ? "Läraren stannar bilen: av vägen" : "Instructor stopping the car: off the road") : sv ? "Läraren stannar bilen: vägen slutar" : "Instructor stopping the car: the road ends";
            if (sim.Braking == BrakeReason.Vehicle) return sv ? "Läraren bromsar: fordon framför" : "Instructor braking: vehicle ahead";
            if (sim.Braking != BrakeReason.Speed) return sv ? "Läraren bromsar" : "Instructor braking";
            string limit = sim.InstructorLimitKmh.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            return sv ? "Läraren bromsar: här gäller " + limit : "Instructor braking: the limit is " + limit;
        }

        void OnGUI()
        {
            if (error != null) { GUI.Label(new Rect(10, 10, 900, 60), "Track error: " + error, GameUI.Label); return; }
            if (sim == null || Loading) return;
            float u = GameUI.Unit;
            bool sv = Language != "en";
            // Speed: the Speedometer component draws it, at the bottom beside the instructor's words.
            // While the instructor's foot is on the brake or their hand on the wheel, say so - also with the instructor's words switched off, or
            // the car seems to brake by itself.
            bool braking = sim.Braking != BrakeReason.None;
            if (!Over && !Waiting && (braking || sim.Steering))
            {
                var bst = GameUI.Remark; bst.normal.background = GameUI.RemarkBackground(LineTone.Bad);
                float bw = Mathf.Min(Screen.width - 40f, u * (braking ? 8f : 5f));
                GUI.Label(new Rect((Screen.width - bw) / 2f, Screen.height * 0.2f + u * 1.35f, bw, u * 0.9f), sim.Steering ? (braking ? (sv ? "Läraren styr och bromsar" : "Instructor steering and braking") : (sv ? "Läraren styr" : "Instructor steering")) : BrakingWhy(sv), bst);
            }
            if (Report != null && lesson == null)
                GUI.Label(new Rect(10f, 10f + u * 4.0f, u * 4f, u * 0.65f), string.Format("Score {0} ({1})", Report.Score, Report.Passed ? "pass" : "fail"), GameUI.Pill);
            if (lesson == null && laps == null) return;

            // Between the pedals and the steering, never under them.
            Rect bottom = Speedometer.BesideIt(this, u * 1.9f);
            if (Aborted)
            {
                CardLabel(bottom, sv ? "Lektionen avbröts. Den räknas inte som godkänd eller underkänd." : "Lesson stopped. It counts as neither passed nor failed.");
                return;
            }

            // "Stanna nu!" in the middle of the view, also with the instructor's words switched off: the seconds count.
            if (laps != null && laps.Calling && !Over)
            {
                var st = GameUI.Remark; st.normal.background = GameUI.RemarkBackground(LineTone.Bad);
                GUI.Label(new Rect((Screen.width - u * 5f) / 2f, Screen.height * 0.2f, u * 5f, u * 1.2f), ImpairedDrive.Line("drive-stop_now", sv), st);
            }
            if (laps != null && Over) return;

            // Score, top right. None where there is nothing to win.
            if (lesson != null) ScoreCard(u, sv);

            if (intro != null)
            {
                if (ShowInstructorText || laps != null) CardLabel(bottom, IntroLine(intro.Line, sv));
                // Above the card, clear of the half as high again it may grow to.
                float iw = Mathf.Min(bottom.width, u * 4.2f);
                if (GUI.Button(new Rect(bottom.xMax - iw, bottom.yMax - bottom.height * 1.5f - u * 1.1f, iw, u * 0.95f), sv ? "Hoppa över" : "Skip", GameUI.Button)) SkipIntro();
                return;
            }
            // Also with the instructor's words switched off: the lesson waits for this.
            if (StartingCar) { if (carStart.Asking != null) CardLabel(bottom, CarStart.Line(carStart.Asking, sv)); return; }

            if (!ShowInstructorText && laps == null) return;
            Color keep = GUI.color;
            if (direction != null)
            {
                float a = directionIsVerdict ? 1f : Fade(directionAt, LineSeconds);
                if (a > 0f) { GUI.color = GameUI.Alpha(keep, keep.a * a); CardLabel(bottom, direction); }
            }
            if (remarkText != null)
            {
                float a = Fade(remarkAt, RemarkSeconds);
                if (a > 0f)
                {
                    GUI.color = GameUI.Alpha(keep, keep.a * a);
                    var st = GameUI.Remark;
                    st.normal.background = GameUI.RemarkBackground(remarkTone);
                    float rw = Mathf.Min(Screen.width - 40f, u * 7.5f);
                    GUI.Label(new Rect((Screen.width - rw) / 2f, Screen.height * 0.2f, rw, u * 1.2f), remarkText, st);
                }
            }
            GUI.color = keep;
        }
    }
}
