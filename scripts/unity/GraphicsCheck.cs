// Test player only: copy to Assets/DriveSim/Runtime of a TEST worktree, build under another product name.
//   set GRAPHICSCHECK=E:\...\out     writes pictures and report.txt, then quits.
using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Text; using System.Reflection;
using DriveSim.Sim; using UnityEngine;
namespace DriveSim.Game
{
    public sealed class GraphicsCheck : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin() { if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GRAPHICSCHECK"))) return; var go = new GameObject("GraphicsCheck"); DontDestroyOnLoad(go); go.AddComponent<GraphicsCheck>(); }
        string folder; TrackRunner run; ChaseCamera cam; readonly StringBuilder log = new StringBuilder(); double keep = -1;
        void Say(string s) { log.AppendLine(s); File.WriteAllText(Path.Combine(folder, "report.txt"), log.ToString()); }

        IEnumerator Start()
        {
            folder = Environment.GetEnvironmentVariable("GRAPHICSCHECK"); Directory.CreateDirectory(folder);
            Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Application.logMessageReceived += (m, s, t) => { if (t != LogType.Log) { log.AppendLine("LOG " + t + ": " + m); } };
            run = FindAnyObjectByType<TrackRunner>(); cam = FindAnyObjectByType<ChaseCamera>(); GameSettings.Graphics = GraphicsLevel.Full;
            yield return Ready(); foreach (var s in run.Course.Steps) run.Progress.Record(s.Id, 80, true);
            Say("Screen " + Screen.width + "x" + Screen.height + ", " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsMemorySize + " MB");
            foreach (var n in new[] { "Body", "CarShadow", "LampCone", "Grass", "Post", "Surface" }) { var s = Resources.Load<Shader>("DriveSim/Look/" + n); Say((s != null && s.isSupported ? "OK    " : "WRONG ") + "shader " + n); }
            foreach (var n in new[] { "asphalt", "paving", "setts", "grass" }) Say((Resources.Load<Texture2D>("DriveSim/CC0/Ground/" + n + "_relief") != null ? "OK    " : "WRONG ") + "picture " + n);

            // Evening in the town.
            yield return Open("c5.hela-stan"); run.StartDriving(); run.SkipIntro(); run.SkipCarStart(); View(true); yield return Drive(7); yield return Pair("evening-driver"); yield return Fps("evening driver");
            View(false); yield return Drive(7); yield return Pair("evening-behind"); yield return People("evening-people"); yield return Cars("evening");

            // The same place by day: the lesson's own weather is put aside for the test.
            FindAnyObjectByType<LookDirector>().Apply(Weather.Clear, false, GraphicsLevel.Full); yield return new WaitForSecondsRealtime(1f);
            yield return Drive(7); yield return Pair("day-behind"); yield return Cars("day"); yield return People("day-people"); View(true); yield return Drive(7); yield return Pair("day-driver");
            yield return Fps("day driver, new"); Old(true); yield return Fps("day driver, without ground shadows, blur and 8192"); Old(false);

            // Grass: the country road and a garden, with the camera put there by hand.
            yield return Grass("grass-field", new Vector3(-1318f, 1.3f, 420f), new Vector3(-1308f, 0.5f, 440f)); yield return Grass("grass-garden", new Vector3(-1318f, 1.3f, 4f), new Vector3(-1308f, 0.2f, 16f));
            yield return Grass("grass-close", new Vector3(-1311f, 0.7f, 424f), new Vector3(-1308.5f, 0.1f, 427f));

            // Fast. The car is held at the speed; steering is not needed for so short a time.
            foreach (int kmh in new[] { 50, 90 }) { foreach (bool seat in new[] { true, false }) { View(seat); keep = kmh / 3.6; yield return new WaitForSecondsRealtime(1.2f); yield return Picture("speed-" + kmh + (seat ? "-driver" : "-behind")); keep = -1; yield return Open("c5.hela-stan"); run.StartDriving(); run.SkipIntro(); run.SkipCarStart(); } }

            foreach (var g in new[] { GraphicsLevel.Medium, GraphicsLevel.Simple }) { GameSettings.Graphics = g; View(true); yield return Drive(7); yield return Picture("evening-" + g); yield return Fps("evening " + g); View(false); yield return Drive(7); yield return Picture("evening-behind-" + g); }
            GameSettings.Graphics = GraphicsLevel.Full; yield return Open("c4.storgatan"); run.StartDriving(); run.SkipIntro(); run.SkipCarStart(); View(false); yield return Drive(7); yield return Picture("rain-behind"); yield return Fps("rain behind");
            Say("done"); Application.Quit();
        }

        void Update() { if (keep >= 0 && run != null && run.Sim != null) { var e = run.Sim.Ego; e.Speed = keep; run.Sim.Ego = e; } }
        readonly List<GameObject> hidden = new List<GameObject>(); Light sun; int fine;
        void Old(bool on)
        {
            if (on) { foreach (var t in Resources.FindObjectsOfTypeAll<MeshRenderer>()) if (t.name == "ground shadow" || t.name == "Lamp cones") { t.gameObject.SetActive(false); hidden.Add(t.gameObject); } }
            else { foreach (var g in hidden) if (g != null) g.SetActive(true); hidden.Clear(); }
            if (sun == null) foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Directional) sun = l;
            if (on) { fine = sun.shadowCustomResolution; sun.shadowCustomResolution = -1; QualitySettings.shadowCascade4Split = new Vector3(0.067f, 0.2f, 0.467f); } else { sun.shadowCustomResolution = fine; QualitySettings.shadowCascade4Split = new Vector3(0.055f, 0.15f, 0.38f); }
        }
        IEnumerator Pair(string name) { float ts = Time.timeScale; Time.timeScale = 0f; yield return null; yield return null; yield return Picture(name); Old(true); yield return null; yield return null; yield return Picture(name + "-old-shadows"); Old(false); Time.timeScale = ts; }
        IEnumerator Ready() { float until = Time.realtimeSinceStartup + 90f; while ((run.Sim == null || !run.Waiting) && Time.realtimeSinceStartup < until) yield return null; yield return new WaitForSecondsRealtime(3f); }
        IEnumerator Open(string id) { var step = run.Course.Find(id); float t = Time.realtimeSinceStartup; run.Load(step); yield return null; while (run.Loading && Time.realtimeSinceStartup - t < 90f) yield return null; yield return Ready(); }
        void View(bool driver) { if (cam != null && (cam.View == CameraView.Driver) != driver) cam.Toggle(); }
        IEnumerator Drive(double v) { var ego = run.Sim.Ego; ego.Speed = v; run.Sim.Ego = ego; yield return new WaitForSecondsRealtime(1.5f); }
        IEnumerator Fps(string what) { int f = Time.frameCount; float t = Time.realtimeSinceStartup, worst = 0; while (Time.realtimeSinceStartup - t < 6f) { yield return null; worst = Mathf.Max(worst, Time.unscaledDeltaTime); } Say(string.Format(CultureInfo.InvariantCulture, "FPS {0}: {1:0}, longest frame {2:0} ms", what, (Time.frameCount - f) / (Time.realtimeSinceStartup - t), worst * 1000)); }
        IEnumerator Picture(string name) { yield return new WaitForEndOfFrame(); var t = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(folder, name + ".jpg"), t.EncodeToJPG(90)); Destroy(t); }
        IEnumerator Look(string name, Func<Vector3> eye, Func<Vector3> at) { var c = Camera.main; cam.enabled = false; float until = Time.realtimeSinceStartup + 0.6f; while (Time.realtimeSinceStartup < until) { yield return null; c.transform.position = eye(); c.transform.LookAt(at()); } yield return Picture(name); cam.enabled = true; }
        static T Hidden<T>() where T : Component { foreach (var t in Resources.FindObjectsOfTypeAll<T>()) if (t.gameObject.scene.IsValid()) return t; return null; }
        readonly List<Behaviour> hud = new List<Behaviour>();
        void Hud(bool on) { if (on) { foreach (var b in hud) if (b != null) b.enabled = true; hud.Clear(); } else foreach (var b in new Behaviour[] { FindAnyObjectByType<FaultCoach>(), FindAnyObjectByType<Minimap>(), FindAnyObjectByType<Speedometer>(), FindAnyObjectByType<TouchControls>() }) if (b != null && b.enabled) { b.enabled = false; hud.Add(b); } }
        IEnumerator Grass(string name, Vector3 eye, Vector3 at)
        {
            keep = 0; Hud(false); var c = Camera.main; cam.enabled = false; c.transform.position = eye; c.transform.LookAt(at); yield return new WaitForSecondsRealtime(3f); yield return Picture(name); yield return Fps(name + " with grass");
            var g = Hidden<TownGrass>(); if (g == null) Say("WRONG no grass"); else { Say(name + ": squares " + g.transform.childCount); foreach (Transform t in g.transform) t.gameObject.SetActive(false); yield return Picture(name + "-without"); yield return Fps(name + " without grass"); foreach (Transform t in g.transform) t.gameObject.SetActive(true); }
            cam.enabled = true; keep = -1; Hud(true); yield return null;
        }
        IEnumerator Cars(string name)
        {
            CarBody mine = null, other = null; float best = 1e9f; foreach (var b in FindObjectsByType<CarBody>()) if (b.Controls != null) mine = b;
            foreach (var b in FindObjectsByType<CarBody>()) { if (b == mine || b.GetComponentInChildren<Renderer>() == null) continue; float d = (b.transform.position - mine.transform.position).sqrMagnitude; if (d < best) { best = d; other = b; } }
            foreach (var b in new[] { mine, other }) { if (b == null) continue; var t = b.transform; yield return Look(name + (b == mine ? "-own" : "-other"), () => t.position + t.forward * 6.6f + t.right * 3.2f + Vector3.up * 1.3f, () => t.position + t.forward * 1.3f + Vector3.up * 0.55f); }
            var w = mine.transform; yield return Look(name + "-tyre", () => w.position + w.right * 2.3f + w.forward * 0.9f + Vector3.up * 0.45f, () => w.position + w.right * 0.7f + Vector3.up * 0.25f);
        }
        IEnumerator People(string name)
        {
            PedestrianFigure near = null; float best = 1e9f; var c = Camera.main.transform.position; foreach (var p in Resources.FindObjectsOfTypeAll<PedestrianFigure>()) if (p.gameObject.scene.IsValid() && p.gameObject.activeInHierarchy && p.GetComponentInParent<TrackRunner>() == null && !(run.EgoView != null && p.transform.IsChildOf(run.EgoView))) { float d = (p.transform.position - c).sqrMagnitude; if (d > 9f && d < best && p.transform.parent != null && p.GetComponentInParent<CarBody>() == null) { best = d; near = p; } }
            if (near == null) { Say("WRONG nobody near"); yield break; } var t = near.transform; yield return Look(name, () => t.position + t.forward * 2.6f + t.right * 0.9f + Vector3.up * 1.4f, () => t.position + Vector3.up * 1.0f);
        }
    }
}
