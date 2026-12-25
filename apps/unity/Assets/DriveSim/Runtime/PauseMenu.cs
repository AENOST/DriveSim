// Every menu around a driving lesson (ADR-0014). Kept under its first name, PauseMenu, so the component's id in
// scenes does not change; it now holds four screens:
//   - start: before every run, "Starta körlektionen" or "Gå till huvudmenyn" (Kirill, 2026-12-10)
//   - main menu: new lesson, settings. Inside the app it will lead back to the app; today it is the game's own.
//   - pause: the corner button stops the car; language, voice, volume, text, steering; resume, restart, stop
//   - end: after the verdict, drive again, the next lesson if this one opened it, or go to the main menu
//   - lessons: the course in order - passed, open or locked, from the learner's record (2026-12-14)
// Settings are saved on the device (GameSettings). Look: GameUI, the web app's dark palette. IMGUI buttons take
// touches on phones because Unity turns the first finger into mouse events; not yet tried on a device.
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class PauseMenu : MonoBehaviour
    {
        public TrackRunner Runner;

        enum Screen_ { Start, Main, Settings, Lessons }
        Vector2 lessonsScroll;
        Screen_ waitingScreen = Screen_.Start;
        float unit;
        GUIStyle centred, body;
        /// <summary>Follows the unit: a window can change size while the game runs.</summary>
        GUIStyle Centred { get { if (centred == null) centred = new GUIStyle(GameUI.Label) { alignment = TextAnchor.MiddleCenter }; centred.fontSize = GameUI.Label.fontSize; return centred; } }

        void OnGUI()
        {
            if (Runner == null) return;
            bool released = Event.current.type == EventType.MouseUp;   // asked first: a button uses the event up
            Menus();
            if (released && GUI.changed) CarSound.MenuClick();
        }

        void Menus()
        {
            unit = GameUI.Unit;
            float x0 = GameUI.Safe.x + GameUI.Edge, y0 = GameUI.Safe.y + GameUI.Edge;
            bool sv = GameSettings.Language != "en";
            if (body == null) body = new GUIStyle(GameUI.Label) { wordWrap = true };
            body.fontSize = GameUI.Label.fontSize;

            if (Runner.Loading) { LoadingScreen(sv); return; }
            if (Runner.Waiting)
            {
                Dim();
                if (waitingScreen == Screen_.Main) MainMenu(sv);
                else if (waitingScreen == Screen_.Settings) SettingsScreen(sv);
                else if (waitingScreen == Screen_.Lessons) LessonsScreen(sv);
                else StartMenu(sv);
                return;
            }
            if (Runner.Over)
            {
                // The verdict is on screen (TrackRunner); from here, drive again or leave.
                if (GUI.Button(new Rect(x0, y0, unit * 2.6f, unit * 0.75f), sv ? "Kör igen" : "Drive again", GameUI.Selected))
                { waitingScreen = Screen_.Start; Runner.Restart(); }
                if (GUI.Button(new Rect(x0, y0 + unit * 0.85f, unit * 2.6f, unit * 0.75f), sv ? "Huvudmenyn" : "Main menu", GameUI.Button))
                { waitingScreen = Screen_.Main; Runner.Restart(); }
                // Passed and the next lesson is open: offer it. "Ny lektion upplåst" only when this drive opened it.
                var next = NextOpen();
                if (next != null && !Runner.Aborted && (Runner.Laps != null || (Runner.Lesson != null && Runner.Lesson.Passed)))
                {
                    string label = (Runner.JustOpened == next ? (sv ? "Upplåst! Nästa: " : "Unlocked! Next: ") : (sv ? "Nästa: " : "Next: ")) + next.Title(sv);
                    if (GUI.Button(new Rect(x0, y0 + unit * 1.7f, unit * 4.6f, unit * 0.75f), label, GameUI.Selected))
                    { waitingScreen = Screen_.Start; Runner.Load(next); }
                }
                return;
            }
            if (!Runner.Paused)
            {
                if (GameUI.RoadButton(new Rect(x0, y0, unit * 2.0f, unit * 0.75f), sv ? "II  Paus" : "II  Pause")) Runner.SetPaused(true);
                return;
            }

            Dim();
            ShowButtons();
            Card(11.5f, 13.5f);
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

        /// <summary>Covers the half-built town. The bar shows building steps done, so it moves only when something was built.</summary>
        void LoadingScreen(bool sv)
        {
            GUI.depth = -100;   // over the controls
            Color keep = GUI.color; float w = Mathf.Min(Screen.width - 40f, unit * 8f), h = Mathf.Max(6f, unit * 0.16f), x = (Screen.width - w) / 2f, y = Screen.height * 0.55f;
            GUI.color = GameUI.Bg; GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = GameUI.Line; GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = GameUI.Accent; GUI.DrawTexture(new Rect(x, y, w * Mathf.Clamp01(Runner.LoadProgress), h), Texture2D.whiteTexture);
            GUI.color = keep;
            GUI.Label(new Rect(x, y - unit * 1.5f, w, unit * 0.7f), Runner.Step != null ? Runner.Step.Title(sv) : "DriveSim", GameUI.Title);
            GUI.Label(new Rect(x, y - unit * 0.75f, w, unit * 0.5f), sv ? "Bygger vägar, hus och trafik ..." : "Building roads, houses and traffic ...", GameUI.Muted_);
        }

        void StartMenu(bool sv)
        {
            Card(10f, 7.4f);
            var step = Runner.Step;
            if (step != null)
            {
                GUILayout.Label(step.Theme ? (sv ? "Tema: " : "Theme: ") + step.Title(sv)
                    : string.Format(sv ? "Lektion {0} av {1}: {2}" : "Lesson {0} of {1}: {2}", Runner.StepIndex + 1, Runner.Course.Steps.FindAll(x => !x.Theme).Count, step.Title(sv)), GameUI.Title);
                GUILayout.Label(step.Goal(sv), body);
                if (step.Weather == DriveSim.Sim.Weather.Rain)
                    GUILayout.Label(sv ? "Regnet syns bara: bilen bromsar som på torr väg här. På riktigt blir bromssträckan längre." : "The rain is only for show: the car brakes as on a dry road here. For real, stopping takes longer.", GameUI.Muted_);
            }
            else GUILayout.Label(sv ? "Körlektion" : "Driving lesson", GameUI.Title);
            if (Runner.Laps != null)
                GUILayout.Label(sv ? "Inga poäng och inget att klara. Du jämför bara dina egna inbromsningar." : "No points and nothing to pass. You only compare your own stops.", body);
            else GUILayout.Label(sv
                ? "Följ instruktörens anvisningar och trafikreglerna. Fel ger minuspoäng; godkänt från 75 poäng. Kör du på någon eller av vägen avbryts lektionen."
                : "Follow the instructor's directions and the traffic rules. Mistakes cost points; 75 passes. Hitting someone or driving off the road ends the lesson.", body);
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
            if (Runner.Course != null)
            {
                if (GUILayout.Button(sv ? "Körlektioner" : "Driving lessons", GameUI.Selected)) waitingScreen = Screen_.Lessons;
                if (Runner.Step != null && GUILayout.Button((sv ? "Fortsätt: " : "Carry on: ") + Runner.Step.Title(sv), GameUI.Button)) waitingScreen = Screen_.Start;
            }
            else if (GUILayout.Button(sv ? "Ny körlektion" : "New driving lesson", GameUI.Selected)) waitingScreen = Screen_.Start;
            if (GUILayout.Button(sv ? "Inställningar" : "Settings", GameUI.Button)) waitingScreen = Screen_.Settings;
            GUILayout.FlexibleSpace();
            // Honest about what this is today: the game runs on its own; inside the app this screen leads back there.
            GUILayout.Label(sv ? "När spelet ligger i appen tar huvudmenyn dig tillbaka till appen." : "Once the game sits in the app, the main menu takes you back to it.", GameUI.Muted_);
            GUILayout.EndArea();
        }

        // The course, in order. Each lesson's state comes from the learner's record (Course.Status), and a score is
        // shown only for a lesson that was actually driven - never a 0 for one that was not.
        void LessonsScreen(bool sv)
        {
            var course = Runner.Course; var p = Runner.Progress;
            Card(12f, 11f);
            GUILayout.Label(sv ? "Körlektioner" : "Driving lessons", GameUI.Title);
            int passed = 0, inOrder = course.Steps.FindAll(x => !x.Theme).Count; for (int i = 0; i < course.Steps.Count; i++) if (!course.Steps[i].Theme && course.Status(i, p) == StepStatus.Passed) passed++;
            GUILayout.Label(string.Format(sv ? "{0} av {1} godkända. Klara en lektion för att låsa upp nästa." : "{0} of {1} passed. Pass a lesson to unlock the next.", passed, inOrder), GameUI.Muted_);
            FingerScroll(ref lessonsScroll);
            lessonsScroll = GUILayout.BeginScrollView(lessonsScroll);
            for (int i = 0; i < course.Steps.Count; i++)
            {
                var s = course.Steps[i]; var st = course.Status(i, p); var r = p.Get(s.Id);
                if (s.Theme && !course.Steps[i - 1].Theme)
                {
                    GUILayout.Space(unit * 0.3f);
                    GUILayout.Label(sv ? "Teman" : "Themes", GameUI.Title);
                    GUILayout.Label(sv ? "Ett ämne i taget. Kör dem i vilken ordning du vill." : "One subject at a time. Drive them in any order.", GameUI.Muted_);
                }
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical();
                GUILayout.Label((s.Theme ? "" : (i + 1) + ". ") + s.Title(sv) + (st == StepStatus.Passed ? "  ✓" : ""), GameUI.Label);
                GUILayout.Label(s.Goal(sv), GameUI.Muted_);
                string state = st == StepStatus.Locked
                    ? string.Format(sv ? "Låst – klara \"{0}\" först." : "Locked - pass \"{0}\" first.", course.Steps[i - 1].Title(sv))
                    : st == StepStatus.Passed ? (sv ? "Godkänd" : "Passed") : s.Compares ? (sv ? "Öppen · inga poäng" : "Open · no points") : (sv ? "Öppen" : "Open");
                if (r != null && r.Attempts > 0) state += string.Format(sv ? " · bästa {0} poäng · {1} försök" : " · best {0} · {1} tries", r.Best, r.Attempts);
                GUILayout.Label(state, GameUI.Muted_);
                GUILayout.EndVertical();
                GUI.enabled = st != StepStatus.Locked;
                if (GUILayout.Button(st == StepStatus.Locked ? (sv ? "Låst" : "Locked") : (sv ? "Kör" : "Drive"), s == Runner.Step ? GameUI.Selected : GameUI.Button, GUILayout.Width(unit * 1.8f)))
                { waitingScreen = Screen_.Start; Runner.Load(s); }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                GUILayout.Space(unit * 0.2f);
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button(sv ? "Tillbaka" : "Back", GameUI.Button)) waitingScreen = Screen_.Main;
            GUILayout.EndArea();
        }

        CourseStep NextOpen()
        {
            var c = Runner.Course; int i = Runner.StepIndex;
            if (c == null || i < 0 || i + 1 >= c.Steps.Count) return null;
            return c.Status(i + 1, Runner.Progress) == StepStatus.Locked ? null : c.Steps[i + 1];
        }

        void SettingsScreen(bool sv)
        {
            ShowButtons();
            Card(11.5f, 12.5f);
            GUILayout.Label(sv ? "Inställningar" : "Settings", GameUI.Title);
            SettingsRows(sv);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(sv ? "Tillbaka" : "Back", GameUI.Selected)) waitingScreen = Screen_.Main;
            GUILayout.EndArea();
        }

        Vector2 settingsScroll;
        void SettingsRows(bool sv)
        {
            FingerScroll(ref settingsScroll);
            settingsScroll = GUILayout.BeginScrollView(settingsScroll);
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
            Row(sv ? "Röstvolym" : "Voice level", () =>
            {
                float vol = GameSettings.Volume;
                if (GUILayout.Button("−", GameUI.Button, GUILayout.Width(unit))) GameSettings.Volume = vol - 0.1f;
                GUILayout.Label(Mathf.RoundToInt(vol * 100f) + " %", Centred, GUILayout.Width(unit * 1.4f), GUILayout.Height(unit * 0.95f));
                if (GUILayout.Button("+", GameUI.Button, GUILayout.Width(unit))) GameSettings.Volume = vol + 0.1f;
            });
            Row(sv ? "Bilens ljud" : "Car sounds", () =>
            {
                float car = GameSettings.CarVolume;
                if (GUILayout.Button("−", GameUI.Button, GUILayout.Width(unit))) GameSettings.CarVolume = car - 0.1f;
                GUILayout.Label(car < 0.05f ? (sv ? "Av" : "Off") : Mathf.RoundToInt(car * 100f) + " %", Centred, GUILayout.Width(unit * 1.4f), GUILayout.Height(unit * 0.95f));
                if (GUILayout.Button("+", GameUI.Button, GUILayout.Width(unit))) GameSettings.CarVolume = car + 0.1f;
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
            // The size follows the screen by itself; this is only for taste.
            Row(sv ? "Knappar" : "Buttons", () =>
            {
                float t = GameSettings.SeeThrough;
                if (GUILayout.Button("−", GameUI.Button, GUILayout.Width(unit))) GameSettings.SeeThrough = t - 0.1f;
                GUILayout.Label(string.Format(sv ? "{0} % genomskinliga" : "{0} % see-through", Mathf.RoundToInt(t * 100f)), Centred, GUILayout.Width(unit * 3.6f), GUILayout.Height(unit * 0.95f));
                if (GUILayout.Button("+", GameUI.Button, GUILayout.Width(unit))) GameSettings.SeeThrough = t + 0.1f;
            });
            Row(sv ? "Knappstorlek" : "Button size", () =>
            {
                var b = GameSettings.Buttons;
                if (Choice(sv ? "Mindre" : "Smaller", b == ButtonSize.Small)) GameSettings.Buttons = ButtonSize.Small;
                if (Choice(sv ? "Normal" : "Normal", b == ButtonSize.Normal)) GameSettings.Buttons = ButtonSize.Normal;
                if (Choice(sv ? "Större" : "Larger", b == ButtonSize.Large)) GameSettings.Buttons = ButtonSize.Large;
            });
            Row(sv ? "Rätthjälp" : "Lane help", () =>
            {
                bool h = GameSettings.InstructorSteers;
                if (Choice(sv ? "På" : "On", h)) GameSettings.InstructorSteers = true;
                if (Choice(sv ? "Av" : "Off", !h)) GameSettings.InstructorSteers = false;
            });
            GUILayout.Label(sv ? "På: läraren tar ratten om bilen lämnar körfältet och du inte styr tillbaka. Det kostar poäng." : "On: the instructor takes the wheel if the car leaves its lane and you don't steer back. It costs points.", GameUI.Muted_);
            Row(sv ? "Grafik" : "Graphics", () =>
            {
                var g = GameSettings.Graphics;
                if (Choice(sv ? "Enkel" : "Simple", g == GraphicsLevel.Simple)) GameSettings.Graphics = GraphicsLevel.Simple;
                if (Choice(sv ? "Mellan" : "Medium", g == GraphicsLevel.Medium)) GameSettings.Graphics = GraphicsLevel.Medium;
                if (Choice(sv ? "Full" : "Full", g == GraphicsLevel.Full)) GameSettings.Graphics = GraphicsLevel.Full;
            });
            // Both off means the learner gets no directions at all. Allowed - it is their choice - but said.
            if (!GameSettings.Voice && !GameSettings.Text)
                GUILayout.Label(sv ? "Med både röst och text av får du inga instruktioner." : "With voice and text both off you get no directions.", GameUI.Muted_);
            GUILayout.EndScrollView();
        }

        // ---- pieces

        void Dim()
        {
            Color keep = GUI.color;
            GUI.color = GameUI.Alpha(GameUI.Bg, 0.6f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = keep;
        }

        // The driving buttons behind the settings card, so a change of size or see-through shows while you choose.
        void ShowButtons() { if (Runner.Controls != null) Runner.Controls.Draw(); }

        // A finger anywhere on a list drags it: the scroll bar alone is too thin for a thumb. The press then no longer
        // counts as a press on the button it began on. A mouse has its wheel and the bar.
        float dragged;
        void FingerScroll(ref Vector2 scroll)
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown) dragged = 0f;
            if (e.type != EventType.MouseDrag || Input.touchCount == 0) return;
            dragged += Mathf.Abs(e.delta.y);
            if (dragged < unit * 0.25f) return;
            GUIUtility.hotControl = 0;
            scroll.y = Mathf.Max(0f, scroll.y - e.delta.y);
        }

        void Card(float wUnits, float hUnits)
        {
            float w = Mathf.Min(Screen.width - 40f, unit * wUnits), h = Mathf.Min(Screen.height - 40f, unit * hUnits);
            GUILayout.BeginArea(new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h), GameUI.CardStyle);
        }

        void Row(string name, System.Action controls)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, GameUI.Label, GUILayout.Width(unit * 2.5f), GUILayout.Height(unit * 0.95f));
            controls();
            GUILayout.EndHorizontal();
            GUILayout.Space(unit * 0.12f);
        }

        // A button that shows whether it is the current choice. Returns true when pressed.
        bool Choice(string text, bool selected)
        {
            return GUILayout.Button(text, selected ? GameUI.Selected : GameUI.Button);   // the chosen one is blue, like the app
        }
    }
}
