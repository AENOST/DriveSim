// The instructor explains a mistake (Kirill, 2026-12-14: feedback that feels "like an instructor rather than just a
// game"; "every mistake should become a learning opportunity").
//
// While driving, the instructor only says the short remark (TrackRunner, voiced) - a long explanation in the middle
// of a junction would be a distraction. Once the car has stood still for a moment after a mistake, this card says
// what happened, the rule and where the rule comes from, the way an instructor explains at the roadside. When the
// drive is over, the instructor sums up (SimCore Summary.Of): what went well - only what the drive actually tested
// - and what to practise, then every mistake with its explanation.
//
// What it shows comes from SimCore Feedback.Explain: the measured values of the fault, and the rule text word for
// word from the rule catalog (StreamingAssets/facts/rule-facts.json, written by scripts/build-unity-facts.js). If
// a rule has not been reviewed by a person yet, the card says so. This component only draws; it decides nothing.
using System.Collections.Generic;
using System.IO;
using DriveSim.Sim;
using UnityEngine;

namespace DriveSim.Game
{
    public sealed class FaultCoach : MonoBehaviour
    {
        public TrackRunner Runner;
        [Tooltip("Seconds the car must stand still after a mistake before the explanation shows.")]
        public float StillFor = 1.0f;

        FactBook book; bool bookTried;
        readonly List<Explanation> explained = new List<Explanation>();
        Simulation explainedFor; string explainedLang;
        int acknowledged;             // explanations up to here have been seen at the roadside (or dismissed)
        float stillSince = -1f; bool cardShowing; float cardSince;
        Vector2 scroll;
        LessonSummary summary; Simulation summaryFor; string summaryLang;

        void LoadFacts()
        {
            bookTried = true;
            string path = Path.Combine(Application.streamingAssetsPath, "facts", "rule-facts.json");
            try { book = FactBook.Parse(File.ReadAllText(path)); }   // Android: StreamingAssets needs UnityWebRequest - same open point as tracks
            catch (System.Exception e) { book = null; Debug.LogWarning("Rule facts not loaded (" + path + "): " + e.Message + ". Mistakes are explained without the rule text."); }
        }

        void Update()
        {
            if (Runner == null || Runner.Sim == null) return;
            if (!bookTried) LoadFacts();
            var sim = Runner.Sim;
            bool sv = Runner.Language != "en";
            if (explainedFor != sim || explainedLang != Runner.Language)
            {
                // A new drive, or the language changed: explain again from the faults themselves.
                if (explainedFor != sim) { acknowledged = 0; cardShowing = false; }
                explained.Clear(); explainedFor = sim; explainedLang = Runner.Language;
            }
            for (int k = explained.Count; k < sim.Faults.Count; k++)
            {
                var x = Feedback.Explain(sim.Faults[k], sim.Track, book, sv);
                // What it cost, beside what it was (Kirill, 2026-12-23).
                int cost = Runner.Lesson != null ? Runner.Lesson.Cost(x.Severity) : 0;
                if (cost > 0) x.Headline += (sv ? "  −" + cost + " poäng" : "  −" + cost + " points");
                explained.Add(x);
            }

            // The roadside card: the latest mistake not yet explained, once the car has stood still for a moment.
            float kmh = Mathf.Abs((float)sim.Ego.Speed) * 3.6f;
            if (Runner.Over || Runner.Paused) { cardShowing = false; stillSince = -1f; return; }
            if (kmh < 1f) { if (stillSince < 0f) stillSince = Time.unscaledTime; }
            else stillSince = -1f;
            if (!cardShowing && acknowledged < explained.Count && stillSince >= 0f && Time.unscaledTime - stillSince >= StillFor)
            { cardShowing = true; cardSince = Time.unscaledTime; }
            if (cardShowing && kmh > 3f) { cardShowing = false; acknowledged = explained.Count; }   // drove on: seen
        }

        void OnGUI()
        {
            if (Runner == null || Runner.Sim == null) return;
            bool sv = Runner.Language != "en";
            float u = GameUI.Unit;
            if (Runner.Over && !Runner.Aborted) { EndList(sv, u); return; }
            if (!cardShowing || explained.Count == 0) return;

            var e = explained[explained.Count - 1];
            float w = Mathf.Min(Screen.width - 40f, u * 11f), pad = u * 0.35f, inner = w - 2 * pad;
            float h = pad + Height(e, inner, sv, u) + u * 0.95f + pad;
            Rect card = new Rect((Screen.width - w) / 2f, Screen.height * 0.32f, w, h);
            GUI.Box(card, GUIContent.none, GameUI.CardStyle);
            float y = card.y + pad;
            y = Draw(e, card.x + pad, y, inner, sv, u);
            if (GUI.Button(new Rect(card.xMax - pad - u * 2.6f, y + u * 0.15f, u * 2.6f, u * 0.7f), sv ? "Uppfattat" : "Got it", GameUI.Selected))
            { cardShowing = false; acknowledged = explained.Count; }
        }

        void EndList(bool sv, float u)
        {
            var sim = Runner.Sim;
            if (summaryFor != sim || summaryLang != Runner.Language || summary == null)
            { summary = Summary.Of(sim, Runner.Lesson, sv); summaryFor = sim; summaryLang = Runner.Language; scroll = Vector2.zero; }

            float w = Mathf.Min(Screen.width - 40f, u * 12f), pad = u * 0.35f, inner = w - 2 * pad - u * 0.4f;
            float top = GameUI.Safe.y + GameUI.Edge + u * 2.6f, bottom = GameUI.Safe.yMax - u * 1.9f - GameUI.Edge * 2f;   // under the end buttons (PauseMenu: three rows)
            Rect panel = new Rect((Screen.width - w) / 2f, top, w, Mathf.Max(u * 3f, bottom - top));
            GUI.Box(panel, GUIContent.none, GameUI.CardStyle);
            Rect view = new Rect(panel.x + pad, panel.y + pad, panel.width - 2 * pad, panel.height - 2 * pad);
            float total = Summarise(sv, u, inner, false);
            scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, inner, total));
            Summarise(sv, u, inner, true);
            GUI.EndScrollView();
        }

        /// <summary>The summary, top to bottom; measures only when draw is false. Returns the height used.</summary>
        float Summarise(bool sv, float u, float w, bool draw)
        {
            float y = 0f;
            if (Runner.Laps != null) return TwoLapsCompared(sv, u, w, draw);
            y = Text(summary.Title, GameUI.Title, y, w, draw);
            y = Text(summary.Stats, GameUI.Muted_, y, w, draw) + u * 0.3f;

            y = Text(sv ? "Bra" : "Went well", GameUI.Title, y, w, draw);
            if (summary.Strengths.Count == 0)
                y = Text(sv ? "Den här körningen testade för lite för att säga något säkert om det." : "This drive did not test enough to say anything sure about that.", GameUI.Muted_, y, w, draw);
            foreach (var line in summary.Strengths) y = Text("✓  " + line, GameUI.CardText, y, w, draw);
            y += u * 0.3f;

            if (summary.Practise.Count > 0)
            {
                y = Text(sv ? "Öva på" : "To practise", GameUI.Title, y, w, draw);
                foreach (var line in summary.Practise) y = Text("•  " + line, GameUI.CardText, y, w, draw);
                y += u * 0.3f;
            }

            if (explained.Count > 0)
            {
                y = Text(sv ? "Vad hände – och regeln" : "What happened - and the rule", GameUI.Title, y, w, draw) + u * 0.1f;
                foreach (var e in explained) y = (draw ? Draw(e, 0f, y, w, sv, u) : y + Height(e, w, sv, u)) + u * 0.45f;
            }
            return y;
        }

        /// <summary>The end of a lesson that compares two laps: what was measured and the law. No points and no verdict.</summary>
        float TwoLapsCompared(bool sv, float u, float w, bool draw)
        {
            if (compared == null || comparedFor != Runner.Laps || comparedSv != sv) { compared = Runner.Laps.Compare(book, sv); comparedFor = Runner.Laps; comparedSv = sv; }
            float y = Text(Runner.Step.Title(sv), GameUI.Title, 0f, w, draw);
            y = Text(sv ? "Inga poäng i den här lektionen." : "No points in this lesson.", GameUI.Muted_, y, w, draw) + u * 0.3f;
            if (Runner.Sim != null && Runner.Sim.Left != LeftArea.No)
                y = Text(Runner.Sim.Left == LeftArea.OffRoad ? (sv ? "Du körde av vägen. Lektionen avbröts." : "You drove off the road. The lesson was stopped.") : (sv ? "Här slutar övningsområdet. Lektionen avbröts." : "The practice area ends here. The lesson was stopped."), GameUI.CardText, y, w, draw) + u * 0.2f;
            if (Runner.Sim != null && Runner.Sim.HardCrash)
                y = Text(sv ? "Du krockade. Lektionen avbröts." : "You crashed. The lesson was stopped.", GameUI.CardText, y, w, draw) + u * 0.2f;
            foreach (var line in compared) y = Text(line, GameUI.CardText, y, w, draw) + u * 0.2f;
            return y;
        }
        List<string> compared; TwoLaps comparedFor; bool comparedSv;

        static float Text(string text, GUIStyle style, float y, float w, bool draw)
        {
            float h = style.CalcHeight(new GUIContent(text), w);
            if (draw) GUI.Label(new Rect(0f, y, w, h), text, style);
            return y + h;
        }

        // ---- one explanation: remark, what happened, the rule, the source

        float Height(Explanation e, float w, bool sv, float u)
        {
            float h = GameUI.Title.CalcHeight(new GUIContent(e.Headline), w);
            if (e.WhatHappened != null) h += GameUI.CardText.CalcHeight(new GUIContent(e.WhatHappened), w) + u * 0.1f;
            if (e.Rule != null) h += GameUI.CardText.CalcHeight(new GUIContent(RuleLine(e, sv)), w) + u * 0.1f + GameUI.Muted_.CalcHeight(new GUIContent(SourceLine(e, sv)), w);
            return h;
        }

        float Draw(Explanation e, float x, float y, float w, bool sv, float u)
        {
            float h = GameUI.Title.CalcHeight(new GUIContent(e.Headline), w);
            GUI.Label(new Rect(x, y, w, h), e.Headline, GameUI.Title); y += h;
            if (e.WhatHappened != null)
            {
                h = GameUI.CardText.CalcHeight(new GUIContent(e.WhatHappened), w);
                GUI.Label(new Rect(x, y + u * 0.1f, w, h), e.WhatHappened, GameUI.CardText); y += h + u * 0.1f;
            }
            if (e.Rule != null)
            {
                string rule = RuleLine(e, sv);
                h = GameUI.CardText.CalcHeight(new GUIContent(rule), w);
                GUI.Label(new Rect(x, y + u * 0.1f, w, h), rule, GameUI.CardText); y += h + u * 0.1f;
                string src = SourceLine(e, sv);
                h = GameUI.Muted_.CalcHeight(new GUIContent(src), w);
                GUI.Label(new Rect(x, y, w, h), src, GameUI.Muted_); y += h;
            }
            return y;
        }

        static string RuleLine(Explanation e, bool sv) { return (sv ? "Regeln: " : "The rule: ") + e.Rule; }

        static string SourceLine(Explanation e, bool sv)
        {
            string s = (sv ? "Källa: " : "Source: ") + e.Source;
            if (!e.Reviewed) s += sv ? " · regeltexten är inte granskad av en människa än" : " · not yet reviewed by a person";
            return s;
        }
    }
}
