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
    public sealed class TrackRunner : MonoBehaviour
    {
        [Tooltip("File name under Assets/StreamingAssets/tracks, e.g. track.roundabout.yield.001.json")]
        public string TrackFile = "track.roundabout.yield.001.json";
        public uint Seed = 1;
        [Tooltip("Metres per Unity unit is 1:1; the sim is 2D (x, y) and y maps to Unity z.")]
        public Transform EgoView;
        public GameObject NpcPrefab;
        [Tooltip("Front wheel hubs, turned to the sim's current road-wheel angle. Cosmetic only.")]
        public Transform[] SteeredWheels;
        [Tooltip("On-screen controls. Empty = keyboard only.")]
        public TouchControls Controls;

        [Header("Lesson (ADR-0014)")]
        [Tooltip("File name under Assets/StreamingAssets/lessons. Empty = free drive, no instructor.")]
        public string LessonFile = "lesson.roundabout.exit.001.json";
        [Tooltip("Ignore LessonFile and let the instructor plan a route on the track's road network.")]
        public bool PlanRoute = false;
        [Tooltip("Seed for the planned route. 0 = a new route every run (the seed used is logged, so a run can be repeated).")]
        public uint RouteSeed = 0;
        [Tooltip("Ask the planner for at least this many decisions (junctions) before the finish.")]
        public int MinDecisions = 3;
        [Tooltip("sv or en. Overwritten from GameSettings on start and whenever the learner changes it.")] public string Language = "sv";
        [Tooltip("Print what the instructor says. Overwritten from GameSettings, like Language.")]
        public bool ShowInstructorText = true;

        /// <summary>Every line the instructor says, in order. A voice player subscribes here.</summary>
        public event Action<LessonEvent, string> InstructorSaid;
        /// <summary>Raised when the lesson starts over, so the voice can drop what it had queued.</summary>
        public event Action Restarted;

        Simulation sim;
        Track track;
        LessonRun lesson;
        int eventsSeen;
        // What the instructor said and when (Time.time). Lines fade out after LineSeconds so old directions do not
        // sit on screen while the learner is already doing the next thing - Kirill found the old text distracting.
        readonly List<KeyValuePair<string, float>> lines = new List<KeyValuePair<string, float>>();
        [Tooltip("Seconds an instructor line stays on screen before it fades. The verdict at the end stays.")]
        public float LineSeconds = 4f;
        GUIStyle lineStyle, oldLineStyle, scoreStyle;
        readonly List<Transform> npcViews = new List<Transform>();
        double accumulator;
        string error;

        public Simulation Sim { get { return sim; } }
        public bool Paused { get; private set; }
        /// <summary>Stopped from the menu. An aborted lesson is neither passed nor failed and produces no report.</summary>
        public bool Aborted { get; private set; }
        /// <summary>The lesson (or free drive) has ended by itself or been aborted.</summary>
        public bool Over { get { return Aborted || sim == null || sim.Done || (lesson != null && lesson.Done); } }
        float clock;   // lesson time on screen: stands still while paused, so a line does not fade behind the menu
        public RunReport Report { get; private set; }
        public LessonRun Lesson { get { return lesson; } }

        void Start()
        {
            ApplySettings();
            GameSettings.Changed += ApplySettings;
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
            if (Over) on = false;
            Paused = on;
            if (Controls != null) Controls.Suspended = on;
            AudioListener.pause = on;
        }

        /// <summary>Same track, a new planned route (when RouteSeed is 0), nothing carried over.</summary>
        public void Restart()
        {
            SetPaused(false);
            foreach (var v in npcViews) if (v != null) Destroy(v.gameObject);
            npcViews.Clear(); lines.Clear();
            sim = null; lesson = null; Report = null; error = null;
            eventsSeen = 0; accumulator = 0; clock = 0; Aborted = false;
            if (Restarted != null) Restarted();
            Begin();
        }

        public void Abort()
        {
            if (Over) return;
            SetPaused(false);
            Aborted = true;
            if (Restarted != null) Restarted();   // stop any line still waiting to be spoken
            lines.Clear();
            Debug.Log("Lesson aborted by the learner - not graded, no report.");
        }

        void Begin()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "tracks", TrackFile);
            try
            {
                // Android serves StreamingAssets through UnityWebRequest, not File IO - handle that before shipping.
                track = TrackLoader.Parse(File.ReadAllText(path));
            }
            catch (TrackFormatException ex) { error = ex.Message; Debug.LogError(error); return; }
            catch (IOException ex) { error = "Could not read " + path + ": " + ex.Message; Debug.LogError(error); return; }

            if (Controls != null) Controls.Language = Language;
            sim = new Simulation(track, Seed);
            if (NpcPrefab != null)
                foreach (var n in track.Npcs)
                {
                    var go = Instantiate(NpcPrefab, transform);
                    go.name = "npc:" + n.Id;
                    npcViews.Add(go.transform);
                }
            StartLesson();
            Draw();
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) SetPaused(!Paused);
            if (Paused || Over) return;
            clock += Time.deltaTime;
            // Fixed-step catch-up: the simulation must never see a variable dt, or replays stop matching.
            accumulator += Time.deltaTime;
            int guard = 0;
            while (accumulator >= Simulation.Dt && !sim.Done && guard++ < 10)
            {
                sim.Step(ReadInput());
                if (lesson != null) lesson.Observe();
                accumulator -= Simulation.Dt;
            }
            Speak();
            Draw();
            if ((sim.Done || (lesson != null && lesson.Done)) && Report == null && !Aborted)
            {
                Report = Scorer.Build(sim);
                Debug.Log("Run finished: " + Report.ToJson());
            }
        }

        void StartLesson()
        {
            if (PlanRoute)
            {
                uint seed = RouteSeed != 0 ? RouteSeed : (uint)UnityEngine.Random.Range(1, int.MaxValue);
                Lesson planned = track.Network != null ? RoutePlanner.Plan(track, seed, new PlanOptions { MinJunctions = MinDecisions }) : null;
                if (planned == null) { error = "This track has no road network a route can be planned on."; Debug.LogError(error); return; }
                Debug.Log("Planned route, seed " + seed + ": " + planned.Steps.Count + " steps");
                lesson = new LessonRun(planned, sim);
                lesson.Observe();
                Speak();
                return;
            }
            if (string.IsNullOrEmpty(LessonFile)) return;
            string path = Path.Combine(Application.streamingAssetsPath, "lessons", LessonFile);
            try
            {
                lesson = new LessonRun(LessonLoader.Parse(File.ReadAllText(path), track), sim);
                lesson.Observe();
            }
            catch (LessonFormatException ex) { error = ex.Message; Debug.LogError(error); lesson = null; }
            catch (IOException ex) { error = "Could not read " + path + ": " + ex.Message; Debug.LogError(error); lesson = null; }
            Speak();
        }

        // Turns new lesson events into lines. Several can land in one frame ("Bra." then the next direction), so the
        // one before the newest is kept too - smaller and dimmer - until it fades.
        void Speak()
        {
            if (lesson == null) return;
            for (; eventsSeen < lesson.Events.Count; eventsSeen++)
            {
                var e = lesson.Events[eventsSeen];
                string text = LessonText.Say(e, Language);
                if (string.IsNullOrEmpty(text)) continue;
                lines.Add(new KeyValuePair<string, float>(text, clock));
                if (lines.Count > 2) lines.RemoveAt(0);
                Debug.Log("[Instructor] " + text);
                if (InstructorSaid != null) InstructorSaid(e, text);
            }
        }

        VehicleInput ReadInput()
        {
            if (Controls != null) return Controls.Current;
            float steer = Input.GetAxisRaw("Horizontal") * -1f;        // sim: positive steer = left
            float v = Input.GetAxisRaw("Vertical");
            return new VehicleInput(Mathf.Max(0f, v), Mathf.Max(0f, -v), steer);
        }

        void Draw()
        {
            if (EgoView != null)
            {
                EgoView.position = new Vector3((float)sim.Ego.Pos.X, 0f, (float)sim.Ego.Pos.Y);
                EgoView.rotation = Quaternion.Euler(0f, 90f - (float)(sim.Ego.Heading * Mathf.Rad2Deg), 0f);
            }
            if (SteeredWheels != null)
            {
                // The sim's positive steer is to the left; Unity's positive yaw is to the right.
                float deg = -(float)(sim.Ego.SteerAngle * Mathf.Rad2Deg);
                for (int i = 0; i < SteeredWheels.Length; i++)
                    if (SteeredWheels[i] != null) SteeredWheels[i].localRotation = Quaternion.Euler(0f, deg, 0f);
            }
            for (int i = 0; i < npcViews.Count && i < sim.Npcs.Length; i++)
            {
                npcViews[i].gameObject.SetActive(sim.Npcs[i].Active);
                var to = new Vector3((float)sim.Npcs[i].Pos.X, 0f, (float)sim.Npcs[i].Pos.Y);
                // NpcState carries no heading, so point the car along the way it actually moved. Without
                // this an NPC slides round the roundabout sideways, which reads as broken rather than busy.
                Vector3 moved = to - npcViews[i].position;
                if (moved.sqrMagnitude > 1e-6f) npcViews[i].rotation = Quaternion.LookRotation(moved, Vector3.up);
                npcViews[i].position = to;
            }
        }

        // Full for LineSeconds, then a one-second fade. The final verdict never fades.
        float LineAlpha(float saidAt, bool verdict)
        {
            if (verdict) return 1f;
            float age = clock - saidAt;
            return Mathf.Clamp01(1f - (age - LineSeconds));
        }

        void OnGUI()
        {
            if (error != null) { GUI.Label(new Rect(10, 10, 900, 60), "Track error: " + error); return; }
            if (sim == null) return;
            GUI.Label(new Rect(10, 10, 400, 20), string.Format("{0:0} km/h   t {1:0.0}s   faults {2}", sim.Ego.Speed * 3.6, sim.Time, sim.Faults.Count));
            if (Report != null && lesson == null) GUI.Label(new Rect(10, 30, 600, 20), string.Format("Score {0} ({1})", Report.Score, Report.Passed ? "pass" : "fail"));
            if (lesson == null) return;
            if (Aborted)
            {
                if (lineStyle == null) lineStyle = new GUIStyle(GUI.skin.box) { fontSize = 22, wordWrap = true, alignment = TextAnchor.MiddleCenter };
                float aw = Mathf.Min(Screen.width - 40, 720);
                GUI.Box(new Rect((Screen.width - aw) / 2, Screen.height - 96, aw, 76),
                    Language != "en" ? "Lektionen avbröts. Den räknas inte som godkänd eller underkänd." : "Lesson stopped. It counts as neither passed nor failed.", lineStyle);
                return;
            }

            if (lineStyle == null)
            {
                lineStyle = new GUIStyle(GUI.skin.box) { fontSize = 22, wordWrap = true, alignment = TextAnchor.MiddleCenter };
                scoreStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.UpperRight };
            }
            bool sv = Language != "en";
            GUI.Label(new Rect(Screen.width - 360, 10, 350, 70), string.Format(sv ? "Poäng {0}\nRutt −{1}   Regler −{2}" : "Score {0}\nRoute −{1}   Rules −{2}",
                lesson.Score, lesson.RouteLost, lesson.RulesLost), scoreStyle);
            if (ShowInstructorText && lines.Count > 0)
            {
                if (oldLineStyle == null) oldLineStyle = new GUIStyle(lineStyle) { fontSize = 16 };
                float w = Mathf.Min(Screen.width - 40, 720), x = (Screen.width - w) / 2;
                Color keep = GUI.color;
                for (int i = 0; i < lines.Count; i++)
                {
                    bool newest = i == lines.Count - 1;
                    float alpha = LineAlpha(lines[i].Value, newest && lesson.Done);
                    if (alpha <= 0f) continue;
                    if (!newest) alpha *= 0.55f;
                    GUI.color = new Color(keep.r, keep.g, keep.b, keep.a * alpha);
                    if (newest) GUI.Box(new Rect(x, Screen.height - 96, w, 76), lines[i].Key, lineStyle);
                    else GUI.Box(new Rect(x + w * 0.1f, Screen.height - 132, w * 0.8f, 32), lines[i].Key, oldLineStyle);
                }
                GUI.color = keep;
            }
        }
    }
}
