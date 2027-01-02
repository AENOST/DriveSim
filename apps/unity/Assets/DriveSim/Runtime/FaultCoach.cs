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
        /// <summary>The end review on the screen, or nothing: a finger there reads on, and does not turn the camera.</summary>
        public static Rect Area { get; private set; }
        LessonSummary summary; Simulation summaryFor; string summaryLang;

        void LoadFacts()
        {
            bookTried = true;
            string path = Path.Combine(Application.streamingAssetsPath, "facts", "rule-facts.json");
            try { book = FactBook.Parse(GameFile.ReadAllText(path)); }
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
            Area = default(Rect);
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

            // Over the whole screen (Kirill, 2027-01-02): the verdict and what to do next on the left, what happened on the right.
            GUI.depth = EndDepth;
            GameUI.Backdrop(0.97f);
            Area = new Rect(0f, 0f, Screen.width, Screen.height);
            Rect all = EndPage, left = new Rect(all.x, all.y, u * EndLeftUnits, EndButtons.y - all.y - u * 0.8f);
            Verdict(left, sv, u);

            Rect view = new Rect(left.xMax + u * 0.5f, all.y, all.xMax - left.xMax - u * 0.5f, all.height);
            float inner = view.width - u * 0.4f, total = Summarise(sv, u, inner, false);
            GameUI.FingerScroll(ref scroll);
            scroll.y = Mathf.Clamp(scroll.y, 0f, Mathf.Max(0f, total - view.height));
            scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, inner, total));
            Summarise(sv, u, inner, true);
            GUI.EndScrollView();
        }

        /// <summary>In front of the car's controls and dials, behind the buttons PauseMenu draws on it.</summary>
        public const int EndDepth = -50;
        const float EndLeftUnits = 5.8f;
        static Rect EndPage { get { return GameUI.Page(32f, 18f); } }
        /// <summary>Where PauseMenu puts "next lesson", "drive again" and "main menu".</summary>
        public static Rect EndButtons { get { Rect r = EndPage; float u = GameUI.Unit; return new Rect(r.x, r.yMax - u * 2.2f, u * EndLeftUnits, u * 2.2f); } }

        /// <summary>The points as a ring, the verdict and how far. Without the ring where there are no points.</summary>
        void Verdict(Rect r, bool sv, float u)
        {
            var lesson = Runner.Lesson; bool good = summary.Passed == true;
            GUIStyle head = GameUI.CentredTitle;
            string title = Runner.Laps != null ? Runner.Step.Title(sv) : summary.Title, under = Runner.Laps != null ? (sv ? "Inga poäng i den här lektionen." : "No points in this lesson.") : summary.Stats;
            float titleH = head.CalcHeight(new GUIContent(title), r.width), underH = GameUI.CentredMuted.CalcHeight(new GUIContent(under), r.width);
            float ring = lesson == null ? 0f : Mathf.Max(u * 1.6f, Mathf.Min(u * 3.6f, r.height - titleH - underH - u * 0.3f)), y = r.y;
            if (lesson != null)
            {
                Rect c = new Rect(r.x + (r.width - ring) / 2f, y, ring, ring);
                GUI.DrawTexture(c, GameUI.Ring(lesson.Score, good));
                int keep = head.fontSize; head.fontSize = Mathf.RoundToInt(ring * 0.3f);
                GUI.Label(new Rect(c.x, c.y + ring * 0.24f, ring, ring * 0.36f), lesson.Score.ToString(), head);
                head.fontSize = keep;
                GUI.Label(new Rect(c.x, c.y + ring * 0.57f, ring, ring * 0.16f), sv ? "poäng" : "points", GameUI.CentredMuted);
                y += ring + u * 0.15f;
            }
            Color ink = head.normal.textColor; if (good) head.normal.textColor = GameUI.OkInk;
            GUI.Label(new Rect(r.x, y, r.width, titleH), title, head); head.normal.textColor = ink;
            GUI.Label(new Rect(r.x, y + titleH + u * 0.05f, r.width, underH), under, GameUI.CentredMuted);
        }

        /// <summary>The summary, top to bottom; measures only when draw is false. Returns the height used.</summary>
        float Summarise(bool sv, float u, float w, bool draw)
        {
            float y = 0f;
            if (Runner.Laps != null) return TwoLapsCompared(sv, u, w, draw);
            y = Missed(sv, u, y, w, draw);   // first, the moving picture before the words: a phone shows little at a time

            // Side by side: what went well in green, what to practise in red (Kirill, 2026-12-24).
            float gap = u * 0.3f, half = (w - gap) / 2f;
            string noGood = sv ? "Den här körningen testade för lite för att säga något säkert om det." : "This drive did not test enough to say anything sure about that.";
            string noBad = explained.Count > 0 ? (sv ? "Se felen här under." : "See the mistakes below.") : (sv ? "Inga fel noterades." : "No mistakes were recorded.");
            float h = Mathf.Max(Column(true, summary.Strengths, noGood, 0f, y, half, 0f, sv, u), Column(false, summary.Practise, noBad, 0f, y, half, 0f, sv, u));
            if (draw)
            {
                Column(true, summary.Strengths, noGood, 0f, y, half, h, sv, u);
                Column(false, summary.Practise, noBad, half + gap, y, half, h, sv, u);
            }
            y += h + u * 0.35f;

            if (explained.Count > 0)
            {
                y = Text(sv ? "Vad hände – och regeln" : "What happened - and the rule", GameUI.SmallHead, y, w, draw) + u * 0.15f;
                float pad = u * 0.25f;
                foreach (var e in explained)
                {
                    float box = Height(e, w - 2f * pad, sv, u, true) + 2f * pad;
                    if (draw)
                    {
                        GUI.Box(new Rect(0f, y, w, box), GUIContent.none, Panel(GameUI.Bad));
                        Draw(e, pad, y + pad, w - 2f * pad, sv, u, true);
                    }
                    y += box + u * 0.2f;
                }
            }
            return y;
        }

        // ---- "What did you miss?" (danger drives): the worst approach from above, over and over: the learner's own speed on the
        // upper road, a speed that is enough on the lower one.
        const float RoadM = 9f, CarM = 4.5f, CarWideM = 1.8f, HoldS = 1.6f;
        float missedFrom = -1f; DangerMoment missedOf;

        float Missed(bool sv, float u, float y, float w, bool draw)
        {
            var d = MissedDanger.Worst(Runner.Sim); if (d == null) return y;
            y = Text(MissedDanger.Headline(sv), GameUI.SmallHead, y, w, draw) + u * 0.1f;
            if (draw && missedOf != d) { missedOf = d; missedFrom = Time.unscaledTime; }
            float t = Time.unscaledTime - missedFrom, round = HoldS + (float)MissedDanger.StopsAfterS(d.SpeedKmh) + HoldS;
            t = t % round - HoldS;
            // The same scale on both roads: from behind the car to where the faster one stops.
            float from = -(float)d.ToM - CarM - 2f, to = Mathf.Max((float)(d.StopM - d.ToM) + 4f, 7f), perM = w / (to - from);
            y = Road(d, d.SpeedKmh, true, t, sv, u, y, w, from, perM, draw);
            y = Road(d, d.EnoughKmh, false, t, sv, u, y + u * 0.12f, w, from, perM, draw);
            y = Text(MissedDanger.Say(d, sv), GameUI.Small, y + u * 0.15f, w, draw);
            return y + u * 0.35f;
        }

        /// <summary>One road with one car, driving to the right. x = 0 is the stripes' near edge, or the children.</summary>
        float Road(DangerMoment d, double kmh, bool own, float t, bool sv, float u, float y, float w, float from, float perM, bool draw)
        {
            y = Line(MissedDanger.Label(kmh, own, sv), GameUI.Small, own ? GameUI.BadInk : GameUI.OkInk, 0f, y, w, draw) + u * 0.05f;
            // The road's own half and the pavement below it is enough, and keeps it low on a phone.
            bool bus = d.Kind == DangerKind.Bus;   // and round a bus, a metre of the other half
            float lane = (RoadM / 2f + (bus ? 1.1f : 0f)) * perM, middle = y + lane - RoadM / 2f * perM, walk = 1.2f * perM, high = lane + walk;
            if (!draw) return y + high;
            System.Func<float, float> X = m => (m - from) * perM;
            Fill(new Rect(0f, y, w, lane), Asphalt); Fill(new Rect(0f, y + lane, w, walk), Pavement);
            for (float m = from; m < from + w / perM; m += 3f) Fill(new Rect(X(m), middle, Mathf.Min(1.5f * perM, w - X(m)), Mathf.Max(1f, 0.12f * perM)), Color.white);
            if (d.Kind == DangerKind.HiddenCrossing)
            {
                for (float m = 0.3f; m < RoadM / 2f; m += 1f) Fill(new Rect(X(0f), y + m * perM, 4f * perM, 0.5f * perM), Color.white);
                float van = (float)HiddenPeople.VanLengthM;
                Fill(new Rect(X(-(float)HiddenPeople.GapM - van), y + lane - 0.85f * perM, van * perM, (float)HiddenPeople.VanWidthM * perM), GameUI.Ink);
                Person(X(2f), y + lane + 0.5f * perM, perM);
            }
            else if (bus)
            {
                float longM = (float)StandingBuses.LengthM, wide = (float)StandingBuses.WidthM * perM;
                Fill(new Rect(X(-(float)StandingBuses.GapM - longM), y + lane - wide, longM * perM, wide), GameUI.Ink);
                Person(X(0f), y + lane - 2f * perM, perM);   // just as the learner can see them past its corner
            }
            else { Person(X(-0.75f), y + lane + 0.7f * perM, perM); Person(X(0.75f), y + lane + 0.7f * perM, perM); }
            // Where it stops, there from the start: the eye can follow the car to it.
            float stop = (float)(MissedDanger.TravelledM(kmh, 1e6) - d.ToM), front = (float)(MissedDanger.TravelledM(kmh, t) - d.ToM);
            Fill(new Rect(X(stop), y, Mathf.Max(2f, 0.2f * perM), lane), own ? GameUI.Bad : GameUI.Ok);
            float car = bus ? y + lane - (RoadM / 4f + (float)StandingBuses.AsideM) * perM : y + lane / 2f;   // the middle of it, across the road
            Fill(new Rect(X(front - CarM), car - CarWideM * perM / 2f, CarM * perM, CarWideM * perM), own ? GameUI.Bad : GameUI.Ok);
            Fill(new Rect(X(front - 1.7f), car - 0.75f * perM, 0.6f * perM, 1.5f * perM), Asphalt);   // the windscreen: which way it goes
            return y + high;
        }

        static readonly Color Asphalt = new Color(0.27f, 0.29f, 0.33f), Pavement = new Color(0.55f, 0.53f, 0.49f);
        static void Fill(Rect r, Color c) { GUI.DrawTexture(r, GameUI.Rounded(c, c, 0, 0)); }
        static void Person(float x, float y, float perM) { float s = Mathf.Max(8f, 0.9f * perM); GUI.DrawTexture(new Rect(x - s / 2f, y - s / 2f, s, s), GameUI.Rounded(GameUI.Accent, GameUI.Accent, 12, 0)); }

        /// <summary>One of the two lists, with its colour and signs. Only measures when high is 0. Returns the height it needs.</summary>
        static float Column(bool good, List<string> lines, string none, float x, float top, float w, float high, bool sv, float u)
        {
            bool draw = high > 0f;
            float pad = u * 0.3f, sign = u * 0.4f, tx = x + pad + sign + u * 0.18f, tw = w - (tx - x) - pad, y = top + pad;
            if (draw) GUI.Box(new Rect(x, top, w, high), GUIContent.none, Panel(lines.Count == 0 ? GameUI.Line : good ? GameUI.Ok : GameUI.Bad));
            y = Line(good ? (sv ? "Det här gick bra" : "Went well") : (sv ? "Öva på det här" : "To practise"), GameUI.SmallHead, good ? GameUI.OkInk : GameUI.BadInk, x + pad, y, w - 2f * pad, draw) + u * 0.15f;
            if (lines.Count == 0) y = Line(none, GameUI.Small, GameUI.Muted, x + pad, y, w - 2f * pad, draw);
            for (int k = 0; k < lines.Count; k++)
            {
                if (k > 0) y += u * 0.18f;
                if (draw) GUI.DrawTexture(new Rect(x + pad, y, sign, sign), GameUI.Mark(good));
                y = Mathf.Max(Line(lines[k], GameUI.Small, GameUI.Ink, tx, y, tw, draw), y + sign);
            }
            return y + pad - top;
        }

        static float Line(string text, GUIStyle style, Color ink, float x, float y, float w, bool draw)
        {
            float h = style.CalcHeight(new GUIContent(text), w);
            if (draw) { Color keep = style.normal.textColor; style.normal.textColor = ink; GUI.Label(new Rect(x, y, w, h), text, style); style.normal.textColor = keep; }
            return y + h;
        }

        static GUIStyle panel;
        static GUIStyle Panel(Color edge)
        {
            if (panel == null) panel = new GUIStyle { border = new RectOffset(12, 12, 12, 12) };
            panel.normal.background = GameUI.Tinted(edge);
            return panel;
        }

        /// <summary>The end of a lesson that compares two laps: what was measured and the law. No points and no verdict.</summary>
        float TwoLapsCompared(bool sv, float u, float w, bool draw)
        {
            if (compared == null || comparedFor != Runner.Laps || comparedSv != sv) { compared = Runner.Laps.Compare(book, sv); comparedFor = Runner.Laps; comparedSv = sv; }
            float y = 0f;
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

        float Height(Explanation e, float w, bool sv, float u, bool small = false)
        {
            GUIStyle head = small ? GameUI.SmallHead : GameUI.Title, body = small ? GameUI.Small : GameUI.CardText;
            float h = head.CalcHeight(new GUIContent(e.Headline), w);
            if (e.WhatHappened != null) h += body.CalcHeight(new GUIContent(e.WhatHappened), w) + u * 0.1f;
            if (e.Rule != null) h += body.CalcHeight(new GUIContent(RuleLine(e, sv)), w) + u * 0.1f + GameUI.Muted_.CalcHeight(new GUIContent(SourceLine(e, sv)), w);
            return h;
        }

        float Draw(Explanation e, float x, float y, float w, bool sv, float u, bool small = false)
        {
            GUIStyle head = small ? GameUI.SmallHead : GameUI.Title, body = small ? GameUI.Small : GameUI.CardText;
            float h = head.CalcHeight(new GUIContent(e.Headline), w);
            GUI.Label(new Rect(x, y, w, h), e.Headline, head); y += h;
            if (e.WhatHappened != null)
            {
                h = body.CalcHeight(new GUIContent(e.WhatHappened), w);
                GUI.Label(new Rect(x, y + u * 0.1f, w, h), e.WhatHappened, body); y += h + u * 0.1f;
            }
            if (e.Rule != null)
            {
                string rule = RuleLine(e, sv);
                h = body.CalcHeight(new GUIContent(rule), w);
                GUI.Label(new Rect(x, y + u * 0.1f, w, h), rule, body); y += h + u * 0.1f;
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
