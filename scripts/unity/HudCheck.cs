// Pictures of the speedometer and the buttons on other screens, from a test player on a computer. Not part of the game:
// copy it to Assets/DriveSim/Runtime of a TEST worktree, build the player there, and start it once per picture:
//   set HUDCHECK=D:\...\phone.png;420;90;0.2;1;drive     (file ; dpi ; notch in pixels ; see-through ; size 0-2 ; drive, seat or menu)
//   game.exe -screen-fullscreen 0 -screen-width 2400 -screen-height 1080
// If the monitor is smaller, use 1800x810 with dpi 315 and notch 68: the same phone, three quarters of the pixels.
// It writes the picture and a .txt beside it with the screen Unity really gave, then quits. The settings it changes are
// put back.
using System; using System.Collections; using System.Globalization; using System.IO;
using UnityEngine;
namespace DriveSim.Game
{
    public sealed class HudCheck : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HUDCHECK"))) return;
            var go = new GameObject("HudCheck"); DontDestroyOnLoad(go); go.AddComponent<HudCheck>();
        }
        IEnumerator Start()
        {
            var a = Environment.GetEnvironmentVariable("HUDCHECK").Split(';'); var c = CultureInfo.InvariantCulture;
            float notch = float.Parse(a[2], c), see = GameSettings.SeeThrough; var size = GameSettings.Buttons; var view = GameSettings.View;
            GameUI.TestDpi = float.Parse(a[1], c);
            if (notch > 0f) GameUI.TestSafe = new Rect(notch, notch * 0.4f, Screen.width - 2f * notch, Screen.height - notch * 0.4f);
            GameSettings.SeeThrough = float.Parse(a[3], c); GameSettings.Buttons = (ButtonSize)int.Parse(a[4], c);
            var cam = FindAnyObjectByType<ChaseCamera>();
            if (cam != null && (cam.View == CameraView.Driver) != (a[5] == "seat")) cam.Toggle();
            var run = FindAnyObjectByType<TrackRunner>();
            float until = Time.realtimeSinceStartup + 60f;
            while ((run.Sim == null || !run.Waiting) && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSecondsRealtime(3f);
            run.StartDriving(); run.SkipIntro(); run.SkipCarStart();
            var ego = run.Sim.Ego; ego.Speed = 11; run.Sim.Ego = ego;
            yield return new WaitForSecondsRealtime(1.5f);
            if (a[5] == "menu") { run.SetPaused(true); yield return new WaitForSecondsRealtime(0.5f); }
            yield return new WaitForEndOfFrame();
            var t = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(a[0], t.EncodeToPNG());
            File.WriteAllText(a[0] + ".txt", string.Format(c, "{0}x{1}, Unity's own dpi {2}, unit {3:0}, speedometer {4:0} px", Screen.width, Screen.height, Screen.dpi, GameUI.Unit, Speedometer.Area.height));
            GameSettings.SeeThrough = see; GameSettings.Buttons = size; GameSettings.View = view;
            Application.Quit();
        }
    }
}
