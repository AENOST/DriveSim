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
        [Tooltip("sv or en")] public string Language = "sv";
        [Tooltip("Print what the instructor says. Voice will hang off InstructorSaid; both are meant to be switchable.")]
        public bool ShowInstructorText = true;

        /// <summary>Every line the instructor says, in order. A voice player subscribes here.</summary>
        public event Action<LessonEvent, string> InstructorSaid;

        Simulation sim;
        Track track;
        LessonRun lesson;
        int eventsSeen;
        readonly List<string> lines = new List<string>();
        GUIStyle lineStyle, scoreStyle;
        readonly List<Transform> npcViews = new List<Transform>();
        double accumulator;
        string error;

        public Simulation Sim { get { return sim; } }
        public RunReport Report { get; private set; }
        public LessonRun Lesson { get { return lesson; } }

        void Start()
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
            if (sim == null || sim.Done || (lesson != null && lesson.Done)) return;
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
            if ((sim.Done || (lesson != null && lesson.Done)) && Report == null)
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

        // Turns new lesson events into lines. Several can land in one frame ("Bra." then the next direction),
        // so the last two stay on screen rather than the second wiping the first before anyone reads it.
        void Speak()
        {
            if (lesson == null) return;
            for (; eventsSeen < lesson.Events.Count; eventsSeen++)
            {
                var e = lesson.Events[eventsSeen];
                string text = LessonText.Say(e, Language);
                if (string.IsNullOrEmpty(text)) continue;
                lines.Add(text);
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

        void OnGUI()
        {
            if (error != null) { GUI.Label(new Rect(10, 10, 900, 60), "Track error: " + error); return; }
            if (sim == null) return;
            GUI.Label(new Rect(10, 10, 400, 20), string.Format("{0:0} km/h   t {1:0.0}s   faults {2}", sim.Ego.Speed * 3.6, sim.Time, sim.Faults.Count));
            if (Report != null && lesson == null) GUI.Label(new Rect(10, 30, 600, 20), string.Format("Score {0} ({1})", Report.Score, Report.Passed ? "pass" : "fail"));
            if (lesson == null) return;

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
                float w = Mathf.Min(Screen.width - 40, 720);
                GUI.Box(new Rect((Screen.width - w) / 2, Screen.height - 120, w, 100), string.Join("\n", lines.ToArray()), lineStyle);
            }
        }
    }
}
