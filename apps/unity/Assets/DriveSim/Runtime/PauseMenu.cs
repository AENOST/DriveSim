// Every menu around a driving lesson (ADR-0014). Kept under its first name, PauseMenu, so the component's id in
// scenes does not change; it now holds four screens:
//   - start: before every run, "Starta körlektionen" or "Gå till huvudmenyn" (Kirill, 2026-12-10)
//   - main menu: new lesson, settings. Inside the app it will lead back to the app; today it is the game's own.
//   - pause: the corner button stops the car; language, voice, volume, text, steering; resume, restart, stop
//   - end: after the verdict, drive again or go to the main menu
// Settings are saved on the device (GameSettings). Look: GameUI, the web app's dark palette. IMGUI buttons take
// touches on phones because Unity turns the first finger into mouse events; not yet tried on a device.
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class PauseMenu : MonoBehaviour
    {
        public TrackRunner Runner;

        enum Screen_ { Start, Main, Settings }
        Screen_ waitingScreen = Screen_.Start;
        float unit;
        GUIStyle centred, body;

        void OnGUI()
        {
            if (Runner == null) return;
            unit = GameUI.Unit;
            bool sv = GameSettings.Language != "en";
            if (body == null) body = new GUIStyle(GameUI.Label) { wordWrap = true };
            body.fontSize = GameUI.Label.fontSize;

            if (Runner.Waiting)
            {
                Dim();
                if (waitingScreen == Screen_.Main) MainMenu(sv);
                else if (waitingScreen == Screen_.Settings) SettingsScreen(sv);
                else StartMenu(sv);
                return;
            }
            if (Runner.Over)
            {
                // The verdict is on screen (TrackRunner); from here, drive again or leave.
                if (GUI.Button(new Rect(10f, 10f, unit * 2.6f, unit * 0.75f), sv ? "Kör igen" : "Drive again", GameUI.Selected))
                { waitingScreen = Screen_.Start; Runner.Restart(); }
                if (GUI.Button(new Rect(10f, 10f + unit * 0.85f, unit * 2.6f, unit * 0.75f), sv ? "Huvudmenyn" : "Main menu", GameUI.Button))
                { waitingScreen = Screen_.Main; Runner.Restart(); }
                return;
            }
            if (!Runner.Paused)
            {
                if (GUI.Button(new Rect(10f, 10f, unit * 2.0f, unit * 0.75f), sv ? "II  Paus" : "II  Pause", GameUI.Pill)) Runner.SetPaused(true);
                return;
            }

            Dim();
            Card(11f, 9.6f);
            GUILayout.Label(sv ? "Paus" : "Paused", GameUI.Title);
            SettingsRows(sv);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(sv ? "Fortsätt" : "Resume", GameUI.Selected)) Runner.SetPaused(false);
            if (GUILayout.Button(sv ? "Starta om" : "Restart", GameUI.Button)) { waitingScreen = Screen_.Start; Runner.Restart(); }
            if (GUILayout.Button(sv ? "Avbryt lektionen" : "Stop lesson", GameUI.Button)) Runner.Abort();
            GUILayout.EndHorizontal();
            GUILayout.Label(sv ? "En avbruten lektion räknas varken som godkänd eller underkänd." : "A stopped lesson counts as neither passed nor failed.", GameUI.Muted_);
            GUILayout.EndArea();
        }

        // ---- screens

        void StartMenu(bool sv)
        {
            Card(10f, 6.4f);
            GUILayout.Label(sv ? "Körlektion" : "Driving lesson", GameUI.Title);
            GUILayout.Label(sv
                ? "Följ instruktörens anvisningar och trafikreglerna. Fel ger minuspoäng; godkänt från 75 poäng. Kör du på någon avbryts lektionen."
                : "Follow the instructor's directions and the traffic rules. Mistakes cost points; 75 passes. Hitting someone ends the lesson.", body);
            if (Runner.PlannedSteps > 0)
                GUILayout.Label(string.Format(sv ? "Den här rutten har {0} moment." : "This route has {0} steps.", Runner.PlannedSteps), GameUI.Muted_);
            GUILayout.Label(sv ? "Övningslektion, inget riktigt prov." : "A practice lesson, not a real test.", GameUI.Muted_);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(sv ? "Starta körlektionen" : "Start the lesson", GameUI.Selected)) Runner.StartDriving();
            if (GUILayout.Button(sv ? "Gå till huvudmenyn" : "Go to the main menu", GameUI.Button)) waitingScreen = Screen_.Main;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void MainMenu(bool sv)
        {
            Card(9f, 6.4f);
            GUILayout.Label("DriveSim", GameUI.Title);
            GUILayout.Label(sv ? "Körlektioner i en liten svensk stad." : "Driving lessons in a small Swedish town.", GameUI.Muted_);
            GUILayout.Space(unit * 0.3f);
            if (GUILayout.Button(sv ? "Ny körlektion" : "New driving lesson", GameUI.Selected)) waitingScreen = Screen_.Start;
            if (GUILayout.Button(sv ? "Inställningar" : "Settings", GameUI.Button)) waitingScreen = Screen_.Settings;
            GUILayout.FlexibleSpace();
            // Honest about what this is today: the game runs on its own; inside the app this screen leads back there.
            GUILayout.Label(sv ? "När spelet ligger i appen tar huvudmenyn dig tillbaka till appen." : "Once the game sits in the app, the main menu takes you back to it.", GameUI.Muted_);
            GUILayout.EndArea();
        }

        void SettingsScreen(bool sv)
        {
            Card(11f, 8.6f);
            GUILayout.Label(sv ? "Inställningar" : "Settings", GameUI.Title);
            SettingsRows(sv);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(sv ? "Tillbaka" : "Back", GameUI.Selected)) waitingScreen = Screen_.Main;
            GUILayout.EndArea();
        }

        void SettingsRows(bool sv)
        {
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
                if (GUILayout.Button("−", GameUI.Button, GUILayout.Width(unit))) GameSettings.Volume = vol - 0.1f;
                GUILayout.Label(Mathf.RoundToInt(vol * 100f) + " %", centred ?? (centred = new GUIStyle(GameUI.Label) { alignment = TextAnchor.MiddleCenter }), GUILayout.Width(unit * 1.4f), GUILayout.Height(unit * 0.95f));
                if (GUILayout.Button("+", GameUI.Button, GUILayout.Width(unit))) GameSettings.Volume = vol + 0.1f;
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
                GUILayout.Label(sv ? "Med både röst och text av får du inga instruktioner." : "With voice and text both off you get no directions.", GameUI.Muted_);
        }

        // ---- pieces

        void Dim()
        {
            Color keep = GUI.color;
            GUI.color = GameUI.Alpha(GameUI.Bg, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = keep;
        }

        void Card(float wUnits, float hUnits)
        {
            float w = Mathf.Min(Screen.width - 40f, unit * wUnits), h = Mathf.Min(Screen.height - 40f, unit * hUnits);
            GUILayout.BeginArea(new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h), GameUI.CardStyle);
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
