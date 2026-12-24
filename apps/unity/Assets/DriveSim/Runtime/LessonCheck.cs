// Plays the start of the lessons in a test player and takes pictures (PR 155, PR 161 and the car lights, PR 163). Not part of the game: copy it to
// Assets/DriveSim/Runtime of a TEST worktree and build the player there under another product name, so that it has settings of its own.
//   set LESSONCHECK=D:\...\out;all     (folder ; all, or phone for one picture of lesson 4 on a phone's screen)
// Writes the pictures and report.txt, then quits.
using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Text;
using DriveSim.Sim; using UnityEngine;
namespace DriveSim.Game
{
    public sealed class LessonCheck : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LESSONCHECK"))) return;
            var go = new GameObject("LessonCheck"); DontDestroyOnLoad(go); go.AddComponent<LessonCheck>();
        }

        string folder; TrackRunner run; ChaseCamera cam; readonly StringBuilder log = new StringBuilder(); readonly List<string> said = new List<string>(); string last = "";
        void Say(string s) { log.AppendLine(s); Debug.Log("[LessonCheck] " + s); File.WriteAllText(Path.Combine(folder, "report.txt"), log.ToString()); }
        void Check(bool ok, string what) { Say((ok ? "OK    " : "WRONG ") + what); }

        IEnumerator Start()
        {
            var a = Environment.GetEnvironmentVariable("LESSONCHECK").Split(';'); folder = a[0]; Directory.CreateDirectory(folder);
            Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            Application.logMessageReceived += (m, s, t) => { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { log.AppendLine("LOG " + t + ": " + m); } };
            run = FindAnyObjectByType<TrackRunner>(); cam = FindAnyObjectByType<ChaseCamera>();
            run.InstructorSaid += (e, text) => { if (e.Kind == LessonEventKind.Intro) { last = e.StepId; said.Add(e.StepId); Say("  " + Time.realtimeSinceStartup.ToString("0.0", CultureInfo.InvariantCulture) + " s  " + e.StepId + ": " + text); } };
            GameSettings.Language = "sv"; GameSettings.Text = true;
            yield return Ready();
            foreach (var s in run.Course.Steps) run.Progress.Record(s.Id, 80, true);   // in memory only: so that every lesson may be opened
            Say("Screen " + Screen.width + "x" + Screen.height + ", graphics " + GameSettings.Graphics + ", " + SystemInfo.graphicsDeviceName);

            if (a[1] == "phone")
            {
                GameUI.TestDpi = 315; GameUI.TestSafe = new Rect(68, 27, Screen.width - 136, Screen.height - 27); GameSettings.Graphics = GraphicsLevel.Medium;
                yield return Open("c4.storgatan", true); run.StartDriving(); yield return HoldAt("intro-c4-storgatan-2"); yield return Picture("phone-lesson4-line2"); Time.timeScale = 1f;
                run.SkipIntro(); yield return Drive(); yield return Picture("phone-lesson4-driving-medium");
                Application.Quit(); yield break;
            }

            // Lesson 1, clear day: the whole introduction, untouched after the first picture.
            yield return Open("c1.rondell", false); said.Clear(); run.StartDriving();
            Check(run.Introducing, "lesson 1 starts with an introduction"); yield return HoldAt("intro-c1-rondell-1"); yield return Picture("lesson1-line1"); Time.timeScale = 1f;
            float from = Time.realtimeSinceStartup; double worst = 0; while (run.Introducing && Time.realtimeSinceStartup - from < 60f) { worst = Math.Max(worst, Math.Abs(run.Sim.Ego.Speed)); yield return null; }
            Check(!run.Introducing && worst < 0.01, "the car stands still, and the drive starts by itself after " + (Time.realtimeSinceStartup - from).ToString("0.0", CultureInfo.InvariantCulture) + " s; lines: " + said.Count);
            yield return Drive(); yield return Picture("lesson1-clear-behind"); yield return Fps("lesson 1, clear day, from behind"); yield return Cars("lesson1-clear");
            Check(!run.Controls.LightsOn, "clear day: the lamp button starts off");
            run.Restart(); yield return Ready(); run.StartDriving(); yield return null; Check(!run.Introducing, "the same lesson again: no introduction");

            // Lesson 3, fog: pause in the middle of the introduction.
            yield return Open("c3.kvarteret", true); run.StartDriving(); yield return HoldAt("intro-c3-kvarteret-2"); Time.timeScale = 1f; string before = last;
            run.SetPaused(true); yield return new WaitForSecondsRealtime(8f); bool kept = run.Introducing && last == before; run.SetPaused(false);
            Check(kept, "a pause of 8 s holds the introduction at the same line"); yield return HoldAt("intro-c3-kvarteret-4"); Check(last == "intro-c3-kvarteret-4", "and it carries on to the last line"); yield return Picture("lesson3-line4-fog"); Time.timeScale = 1f;
            run.SkipIntro(); Check(!run.Introducing, "skipping starts the drive"); yield return Drive(); yield return Picture("lesson3-fog-driver"); View(false); yield return Drive(); yield return Picture("lesson3-fog-behind"); yield return Fps("lesson 3, fog, from behind");

            // Lesson 4, rain.
            yield return Open("c4.storgatan", true); run.StartDriving(); yield return HoldAt("intro-c4-storgatan-4"); yield return Picture("lesson4-line4-rain"); Time.timeScale = 1f;
            run.SkipIntro(); yield return Drive(); yield return Picture("lesson4-rain-driver"); yield return Fps("lesson 4, rain, driver's view"); View(false); yield return Drive(); yield return Picture("lesson4-rain-behind"); Check(run.Controls.LightsOn, "rain: the lamp button starts on");
            run.SetPaused(true); yield return new WaitForSecondsRealtime(0.5f); yield return Picture("pause-menu-without-weather"); run.SetPaused(false);

            // Lesson 5, evening; then lesson 1 again, which must be a clear day.
            yield return Open("c5.hela-stan", true); yield return Picture("lesson5-start-menu"); run.StartDriving(); run.SkipIntro(); yield return Drive(); yield return Picture("lesson5-evening-driver"); yield return Fps("lesson 5, evening, driver's view"); View(false); yield return Drive(); yield return Picture("lesson5-evening-behind");
            Check(run.Controls.LightsOn, "evening: the lamp button starts on"); yield return Cars("lesson5-evening"); Lamps(false); yield return new WaitForSecondsRealtime(0.5f); yield return Picture("lesson5-own-lights-off-behind"); View(true); yield return new WaitForSecondsRealtime(1f); yield return Picture("lesson5-own-lights-off-driver"); Lamps(true); yield return new WaitForSecondsRealtime(0.5f); yield return Picture("lesson5-own-lights-on-driver");
            yield return Open("c1.rondell", true); run.StartDriving(); Check(run.Introducing, "another lesson in between: the introduction comes again"); run.SkipIntro(); yield return Drive(); yield return Picture("lesson1-again-clear");
            Say("done"); Application.Quit();
        }

        IEnumerator Ready() { float until = Time.realtimeSinceStartup + 90f; while ((run.Sim == null || !run.Waiting) && Time.realtimeSinceStartup < until) yield return null; yield return new WaitForSecondsRealtime(3f); }
        IEnumerator Open(string id, bool driver)
        {
            var step = run.Course.Find(id); float t = Time.realtimeSinceStartup; run.Load(step); yield return null; while (run.Loading && Time.realtimeSinceStartup - t < 90f) yield return null; float took = Time.realtimeSinceStartup - t; yield return Ready(); View(driver);
            Vector4 w = Shader.GetGlobalVector("_DSWeather"); bool right = (w.y > 0f) == (step.Weather == Weather.Rain) && (w.z > 0f) == step.Evening;
            Check(run.Step == step && right, string.Format(CultureInfo.InvariantCulture, "{0} opened in {1:0.0} s: should be {2}{3}; the shaders have wet {4}, rain {5}, evening {6}", id, took, step.Weather, step.Evening ? ", evening" : "", w.x, w.y, w.z));
        }
        void Lamps(bool on) { typeof(TouchControls).GetProperty("LightsOn").GetSetMethod(true).Invoke(run.Controls, new object[] { on }); }

        /// <summary>The learner's car and the nearest other one with a body, from in front and from behind.</summary>
        IEnumerator Cars(string name)
        {
            var eye = Camera.main; if (cam != null) cam.enabled = false; CarBody mine = null, other = null; float best = 1e9f;
            foreach (var b in FindObjectsByType<CarBody>()) if (b.Controls != null) mine = b;
            foreach (var b in FindObjectsByType<CarBody>())
            {
                if (b == mine || mine == null || !b.isActiveAndEnabled || b.GetComponentInChildren<Renderer>() == null) continue;
                float d = (b.transform.position - mine.transform.position).sqrMagnitude; if (d < best) { best = d; other = b; }
            }
            foreach (var b in new[] { mine, other })
                foreach (int side in new[] { 1, -1 })
                {
                    if (b == null) { Say("WRONG no car to look at for " + name); continue; }
                    // The camera goes with the car: it may be driving.
                    float until = Time.realtimeSinceStartup + 0.6f;
                    while (Time.realtimeSinceStartup < until) { yield return null; Aim(eye, b, side); }
                    yield return new WaitForEndOfFrame(); var t = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(folder, name + (b == mine ? "-own" : "-other") + (side > 0 ? "-front" : "-rear") + ".jpg"), t.EncodeToJPG(88)); Destroy(t);
                }
            if (cam != null) cam.enabled = true;
        }
        static void Aim(Camera eye, CarBody b, int side)
        {
            Vector3 mid = b.transform.position + b.transform.forward * 1.3f + Vector3.up * 0.7f;
            eye.transform.position = mid + b.transform.forward * (side * 6.5f) + b.transform.right * 2.2f + Vector3.up * 0.9f; eye.transform.LookAt(mid);
        }
        void View(bool driver) { if (cam != null && (cam.View == CameraView.Driver) != driver) cam.Toggle(); }
        IEnumerator HoldAt(string line) { float until = Time.realtimeSinceStartup + 40f; while (last != line && Time.realtimeSinceStartup < until) yield return null; if (last != line) Say("WRONG never came: " + line); Time.timeScale = 0f; yield return new WaitForSecondsRealtime(1f); }
        IEnumerator Drive() { var ego = run.Sim.Ego; ego.Speed = 7; run.Sim.Ego = ego; yield return new WaitForSecondsRealtime(1.5f); }
        IEnumerator Fps(string what) { int f = Time.frameCount; float t = Time.realtimeSinceStartup; yield return new WaitForSecondsRealtime(8f); Say(string.Format(CultureInfo.InvariantCulture, "FPS {0}: {1:0}", what, (Time.frameCount - f) / (Time.realtimeSinceStartup - t))); }
        IEnumerator Picture(string name) { yield return new WaitForEndOfFrame(); var t = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(folder, name + ".jpg"), t.EncodeToJPG(88)); Destroy(t); }
    }
}
