// Pause button and settings menu for the driving lesson (ADR-0014). Kirill's choices, 2026-12-09: a pause button in
// the corner that stops the car and opens the menu; language, voice on/off, text on/off, voice volume and steering;
// restart and abort. Settings are saved on the device (GameSettings).
//
// Look: GameUI, the web app's dark palette (2026-12-10). IMGUI buttons take
// touches on phones because Unity turns the first finger into mouse events, but that is not yet tried on a device.
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class PauseMenu : MonoBehaviour
    {
        public TrackRunner Runner;

        float unit;
        GUIStyle centred;

        void OnGUI()
        {
            if (Runner == null) return;
            unit = GameUI.Unit;
            GUIStyle title = GameUI.Title, label = GameUI.Label, button = GameUI.Button, hint = GameUI.Muted_;
            bool sv = GameSettings.Language != "en";

            if (Runner.Over)
            {
                // When the lesson is over, by itself or aborted, the only thing left to do is drive again.
                if (GUI.Button(new Rect(10f, 10f, unit * 2.6f, unit * 0.75f), sv ? "Kör igen" : "Drive again", GameUI.Selected)) Runner.Restart();
                return;
            }
            if (!Runner.Paused)
            {
                if (GUI.Button(new Rect(10f, 10f, unit * 2.0f, unit * 0.75f), sv ? "II  Paus" : "II  Pause", GameUI.Pill)) Runner.SetPaused(true);
                return;
            }

            // Dim the scene behind the menu so it reads as stopped.
            Color keep = GUI.color;
            GUI.color = GameUI.Alpha(GameUI.Bg, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = keep;

            float w = Mathf.Min(Screen.width - 40f, unit * 11f), h = Mathf.Min(Screen.height - 40f, unit * 9.6f);
            GUILayout.BeginArea(new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h), GameUI.CardStyle);
            GUILayout.Label(sv ? "Paus" : "Paused", title);

            Row(sv ? "Språk" : "Language", () =>
            {
                if (Choice("Svenska", sv)) GameSettings.Language = "sv";
                if (Choice("English", !sv)) GameSettings.Language = "en";
            });
            Row(sv ? "Röst" : "Voice", () =>
            {
                bool v = GameSettings.Voice;
                if (Choice(sv ? "På" : "On", v)) GameSettings.Voice = true;
                if (Choice(sv ? "Av" : "Off", !v)) GameSettings.Voice = false;
            });
            Row(sv ? "Volym" : "Volume", () =>
            {
                float vol = GameSettings.Volume;
                if (GUILayout.Button("−", button, GUILayout.Width(unit))) GameSettings.Volume = vol - 0.1f;
                GUILayout.Label(Mathf.RoundToInt(vol * 100f) + " %", (centred ?? (centred = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter })), GUILayout.Width(unit * 1.4f), GUILayout.Height(unit * 0.95f));
                if (GUILayout.Button("+", button, GUILayout.Width(unit))) GameSettings.Volume = vol + 0.1f;
            });
            Row(sv ? "Text" : "Text", () =>
            {
                bool t = GameSettings.Text;
                if (Choice(sv ? "På" : "On", t)) GameSettings.Text = true;
                if (Choice(sv ? "Av" : "Off", !t)) GameSettings.Text = false;
            });
            Row(sv ? "Styrning" : "Steering", () =>
            {
                var s = GameSettings.Scheme;
                if (Choice(sv ? "Knappar" : "Buttons", s == ControlScheme.Buttons)) GameSettings.Scheme = ControlScheme.Buttons;
                if (Choice(sv ? "Ratt" : "Wheel", s == ControlScheme.Wheel)) GameSettings.Scheme = ControlScheme.Wheel;
                if (Choice(sv ? "Luta" : "Tilt", s == ControlScheme.Tilt)) GameSettings.Scheme = ControlScheme.Tilt;
            });

            // Both off means the learner gets no directions at all. Allowed - it is their choice - but said.
            if (!GameSettings.Voice && !GameSettings.Text)
                GUILayout.Label(sv ? "Med både röst och text av får du inga instruktioner." : "With voice and text both off you get no directions.", hint);

            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(sv ? "Fortsätt" : "Resume", GameUI.Selected)) Runner.SetPaused(false);
            if (GUILayout.Button(sv ? "Starta om" : "Restart", button)) Runner.Restart();
            if (GUILayout.Button(sv ? "Avbryt lektionen" : "Stop lesson", button)) Runner.Abort();
            GUILayout.EndHorizontal();
            GUILayout.Label(sv ? "En avbruten lektion räknas varken som godkänd eller underkänd." : "A stopped lesson counts as neither passed nor failed.", hint);
            GUILayout.EndArea();
        }

        void Row(string name, System.Action controls)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, GameUI.Label, GUILayout.Width(unit * 2.2f), GUILayout.Height(unit * 0.95f));
            controls();
            GUILayout.EndHorizontal();
            GUILayout.Space(unit * 0.12f);
        }

        // A button that shows whether it is the current choice. Returns true when pressed.
        bool Choice(string text, bool selected)
        {
            return GUILayout.Button(text, selected ? GameUI.Selected : GameUI.Button);   // the chosen one is yellow, like the app
        }

    }
}
