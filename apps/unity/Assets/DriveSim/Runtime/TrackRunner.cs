// Thin presentation layer: it owns no rules and no scoring. Every decision lives in SimCore (engine-free, unit-tested
// in apps/unity/SimCore.Tests); this component only feeds it input at a fixed rate and draws the result.
//
// NOT YET OPENED IN THE UNITY EDITOR - see apps/unity/README.md. Treat it as a starting point, not working code.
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

        Simulation sim;
        Track track;
        readonly List<Transform> npcViews = new List<Transform>();
        double accumulator;
        string error;

        public Simulation Sim { get { return sim; } }
        public RunReport Report { get; private set; }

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

            sim = new Simulation(track, Seed);
            if (NpcPrefab != null)
                foreach (var n in track.Npcs)
                {
                    var go = Instantiate(NpcPrefab, transform);
                    go.name = "npc:" + n.Id;
                    npcViews.Add(go.transform);
                }
            Draw();
        }

        void Update()
        {
            if (sim == null || sim.Done) return;
            // Fixed-step catch-up: the simulation must never see a variable dt, or replays stop matching.
            accumulator += Time.deltaTime;
            int guard = 0;
            while (accumulator >= Simulation.Dt && !sim.Done && guard++ < 10)
            {
                sim.Step(ReadInput());
                accumulator -= Simulation.Dt;
            }
            Draw();
            if (sim.Done && Report == null)
            {
                Report = Scorer.Build(sim);
                Debug.Log("Run finished: " + Report.ToJson());
            }
        }

        static VehicleInput ReadInput()
        {
            // Placeholder: keyboard in the editor. Replace with the touch wheel / pedals before any device build.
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
            if (Report != null) GUI.Label(new Rect(10, 30, 600, 20), string.Format("Score {0} ({1})", Report.Score, Report.Passed ? "pass" : "fail"));
        }
    }
}
