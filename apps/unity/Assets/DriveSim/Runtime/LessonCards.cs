// The lesson menu over the whole screen (Kirill, 2027-01-02: bigger pictures and less text): the chosen lesson large
// on the left with its goal and the button, every lesson as a picture on the right. A press on a picture only chooses;
// nothing starts before "Kör". PauseMenu decides what happens next, this only draws and answers what was pressed.
//
// The pictures are the game's own, one per lesson (Resources/DriveSim/LessonPictures). A lesson without one gets a plain card.
using System.Collections.Generic;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class LessonCards
    {
        static readonly Dictionary<string, string> Pictures = new Dictionary<string, string>
        {
            { "c1.rondell", "street" }, { "c2.rondell-avfarter", "town" }, { "c3.kvarteret", "townfog" }, { "c4.storgatan", "rain" },
            { "c5.hela-stan", "city" }, { "t1.gaende", "crossing" }, { "t2.landsvag", "country" }, { "t3.dimma", "fog" }, { "t4.morker", "dark" },
            { "t5.halka", "trees" }, { "t6.alkohol", "blurred" }, { "t7.skymt", "hidden" }, { "t8.barn", "children" }, { "t9.buss", "bus" }, { "t10.blandat", "spot" },
        };

        /// <summary>What the learner pressed: the lesson to drive, or back to the main menu.</summary>
        public CourseStep Drive { get; private set; }
        public bool Back { get; private set; }

        CourseStep chosen; Vector2 scroll;

        /// <summary>The menu is opened: the next lesson to pass is chosen, or the one already loaded when all are.</summary>
        public void Open() { chosen = null; scroll = Vector2.zero; }

        public void Draw(TrackRunner runner, bool sv)
        {
            Drive = null; Back = false;
            var course = runner.Course; var progress = runner.Progress;
            float u = Mathf.Round(GameUI.Unit);
            if (chosen == null) chosen = Next(course, progress) ?? runner.Step ?? course.Steps[0];

            GameUI.Backdrop(1f);
            Rect all = GameUI.Page(32f, 18f);
            float head = u * 1.25f, gap = u * 0.3f;

            int passed = 0, inOrder = 0;
            for (int i = 0; i < course.Steps.Count; i++)
                if (!course.Steps[i].Theme) { inOrder++; if (course.Status(i, progress) == StepStatus.Passed) passed++; }
            GUI.Label(new Rect(all.x, all.y, all.width - u * 3.4f, u * 0.65f), sv ? "Körlektioner" : "Driving lessons", GameUI.Title);
            GUI.Label(new Rect(all.x, all.y + u * 0.62f, all.width - u * 3.4f, u * 0.4f), string.Format(sv ? "{0} av {1} godkända" : "{0} of {1} passed", passed, inOrder), GameUI.Muted_);
            if (GUI.Button(new Rect(all.xMax - u * 3f, all.y, u * 3f, u * 0.95f), sv ? "Tillbaka" : "Back", GameUI.Button)) Back = true;

            float top = all.y + head, high = all.yMax - top, left = Mathf.Min(all.width * 0.43f, u * 14f);
            Large(new Rect(all.x, top, left, Mathf.Min(high, left * 1.05f)), course, progress, sv, u);

            Rect view = new Rect(all.x + left + gap, top, all.width - left - gap, high);
            float w = view.width - u * 0.35f, total = List(course, progress, sv, u, w, false);   // room for the bar
            GameUI.FingerScroll(ref scroll);
            scroll.y = Mathf.Clamp(scroll.y, 0f, Mathf.Max(0f, total - view.height));
            scroll = GUI.BeginScrollView(view, scroll, new Rect(0f, 0f, w, total));
            List(course, progress, sv, u, w, true);
            GUI.EndScrollView();
        }

        /// <summary>The first lesson in the course's order that is open and not passed yet.</summary>
        static CourseStep Next(Course course, CourseProgress progress)
        {
            for (int i = 0; i < course.Steps.Count; i++)
                if (!course.Steps[i].Theme && course.Status(i, progress) == StepStatus.Open) return course.Steps[i];
            return null;
        }

        void Large(Rect r, Course course, CourseProgress progress, bool sv, float u)
        {
            int i = course.Steps.IndexOf(chosen); var status = course.Status(i, progress); bool locked = status == StepStatus.Locked;
            float pad = u * 0.35f, w = r.width - 2f * pad, button = u * 1.05f;
            string name = (chosen.Theme ? "" : (i + 1) + ". ") + chosen.Title(sv), state = State(course, progress, i, sv);
            float stateH = GameUI.Muted_.CalcHeight(new GUIContent(state), w), goalH = GameUI.Small.CalcHeight(new GUIContent(chosen.Goal(sv)), w), nameH = GameUI.Title.CalcHeight(new GUIContent(name), w);
            float words = nameH + goalH + stateH + button + u * 0.55f;
            Picture(r, chosen, locked, words + pad * 2f, 14f);
            GameUI.Outline(r, GameUI.Accent, 14, 3);
            float y = r.yMax - pad - words;
            GUI.Label(new Rect(r.x + pad, y, w, nameH), name, GameUI.Title); y += nameH + u * 0.05f;
            GUI.Label(new Rect(r.x + pad, y, w, goalH), chosen.Goal(sv), GameUI.Small); y += goalH + u * 0.15f;
            GUI.Label(new Rect(r.x + pad, y, w, stateH), state, GameUI.Muted_);
            bool enabled = GUI.enabled; GUI.enabled = enabled && !locked;
            if (GameUI.BigButton(new Rect(r.x + pad, r.yMax - pad - button, w, button), locked ? (sv ? "Låst" : "Locked") : sv ? "Kör" : "Drive")) Drive = chosen;
            GUI.enabled = enabled;
        }

        /// <summary>Every lesson, two in a row, the themes under their own heading. Measures only when draw is false.</summary>
        float List(Course course, CourseProgress progress, bool sv, float u, float w, bool draw)
        {
            float gap = u * 0.22f, cw = (w - gap) / 2f, ch = Mathf.Min(u * 2.9f, cw * 0.72f), y = 0f; int column = 0;
            for (int i = 0; i < course.Steps.Count; i++)
            {
                var s = course.Steps[i];
                if (s.Theme && i > 0 && !course.Steps[i - 1].Theme)
                {
                    if (column == 1) { y += ch + gap; column = 0; }
                    if (draw) GUI.Label(new Rect(0f, y, w, u * 0.7f), sv ? "Teman: kör i vilken ordning du vill" : "Themes: drive them in any order", GameUI.Label);
                    y += u * 0.75f;
                }
                if (draw) Small(new Rect(column * (cw + gap), y, cw, ch), course, progress, i, sv, u);
                if (++column == 2) { column = 0; y += ch + gap; }
            }
            return column == 1 ? y + ch : y - gap;
        }

        void Small(Rect r, Course course, CourseProgress progress, int i, bool sv, float u)
        {
            var s = course.Steps[i]; var status = course.Status(i, progress); bool locked = status == StepStatus.Locked;
            float pad = u * 0.2f, w = r.width - 2f * pad;
            string name = (s.Theme ? "" : (i + 1) + ". ") + s.Title(sv);
            string state = locked ? (sv ? "Låst" : "Locked") : status == StepStatus.Passed ? (sv ? "Godkänd" : "Passed") : s.Compares ? (sv ? "Inga poäng" : "No points") : sv ? "Öppen" : "Open";
            float nameH = GameUI.SmallHead.CalcHeight(new GUIContent(name), w), stateH = u * 0.36f;
            Picture(r, s, locked, nameH + stateH + pad * 2f, 12f);
            GameUI.Outline(r, s == chosen ? GameUI.Accent : GameUI.Line, 12, s == chosen ? 3 : 1);
            GUI.Label(new Rect(r.x + pad, r.yMax - pad - stateH - nameH, w, nameH), name, GameUI.SmallHead);
            GUI.Label(new Rect(r.x + pad, r.yMax - pad - stateH, w, stateH), state, GameUI.Muted_);
            if (status == StepStatus.Passed) GUI.DrawTexture(new Rect(r.xMax - pad - u * 0.55f, r.y + pad, u * 0.55f, u * 0.55f), GameUI.Mark(true));
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) chosen = s;
        }

        /// <summary>The lesson's picture filling the card, dark at the bottom where the words are.</summary>
        static void Picture(Rect r, CourseStep s, bool locked, float words, float round)
        {
            string file; Texture2D t = Pictures.TryGetValue(s.Id, out file) ? Resources.Load<Texture2D>("DriveSim/LessonPictures/" + file) : null;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, GameUI.Card, 0f, round);
            // The picture ends behind the words, so that what it shows is above them. Solid there, then fading out.
            float solid = Mathf.Round(Mathf.Min(r.height, words)), fade = Mathf.Round(Mathf.Min(r.height - solid, words * 0.35f)), high = r.height - Mathf.Round(solid * 0.6f);
            if (t != null) GUI.DrawTexture(new Rect(r.x, r.y, r.width, high), t, ScaleMode.ScaleAndCrop, true, 0f, locked ? new Color(0.45f, 0.48f, 0.55f, 1f) : Color.white, new Vector4(0f, 0f, 0f, 0f), new Vector4(round, round, 0f, 0f));
            GameUI.Shade(new Rect(r.x, r.yMax - solid - fade, r.width, solid + fade), fade, round);
        }

        /// <summary>From the learner's record. A score is shown only for a lesson that was driven, never a 0 for one that was not.</summary>
        static string State(Course course, CourseProgress progress, int i, bool sv)
        {
            var s = course.Steps[i]; var status = course.Status(i, progress); var r = progress.Get(s.Id);
            string state = status == StepStatus.Locked
                ? string.Format(sv ? "Låst. Klara \"{0}\" först." : "Locked. Pass \"{0}\" first.", course.Steps[i - 1].Title(sv))
                : status == StepStatus.Passed ? (sv ? "Godkänd" : "Passed") : s.Compares ? (sv ? "Öppen · inga poäng" : "Open · no points") : (sv ? "Öppen" : "Open");
            if (r != null && r.Attempts > 0) state += string.Format(sv ? " · bästa {0} poäng · {1} försök" : r.Attempts == 1 ? " · best {0} · {1} try" : " · best {0} · {1} tries", r.Best, r.Attempts);
            return state;
        }
    }
}
