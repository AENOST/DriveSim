// The instructor's explanation of a mistake (Kirill, 2026-12-14: "every mistake should become a learning
// opportunity", feedback that feels "like an instructor rather than just a game").
//
// An explanation has four parts, each from somewhere that can be checked:
//   Headline      the short remark the instructor already says out loud (LessonText.FaultLine, voiced)
//   WhatHappened  what the learner did, built only from values measured when the fault was recorded
//                 (Fault.SpeedKmh, Fault.Measured) - never from a guess
//   Rule          the rule, word for word from the sourced RuleFact the track's rule cites (packages/rule-catalog);
//                 null when no fact is known - then nothing is shown, rather than text written here
//   Source        the fact's source reference (e.g. "TrF 3 kap. 22 §"), and whether a human has reviewed it yet
//
// Adding a new kind of mistake: one entry in Situations below (and its short line in LessonText.FaultLine).
// SimCore.Tests checks that every rule type any track uses has an entry and that every cited fact is in the facts
// file that scripts/build-unity-facts.js writes from the catalog.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace DriveSim.Sim
{
    public sealed class RuleFact
    {
        public string Id, Sv, En, SourceType, SourceRef, SourceUrl, Confidence, Review;
        public bool Reviewed { get { return Review == "approved"; } }
        public string Statement(bool sv) { return sv ? Sv : En; }
        /// <summary>Where the rule comes from, as one short line: "TrF 3 kap. 22 §".</summary>
        public string Source
        {
            get
            {
                if (string.IsNullOrEmpty(SourceRef)) return SourceType ?? "";
                if (string.IsNullOrEmpty(SourceType) || SourceType == "Annat" || SourceRef.StartsWith(SourceType)) return SourceRef;
                return SourceType + " " + SourceRef;   // "TrF 3 kap. 22 §", "Transportstyrelsen B1 Väjningsplikt"
            }
        }
    }

    /// <summary>The facts the 3D game can cite: a subset of the rule catalog, written by scripts/build-unity-facts.js.</summary>
    public sealed class FactBook
    {
        public readonly Dictionary<string, RuleFact> Facts = new Dictionary<string, RuleFact>();
        /// <summary>The fact behind a fault that no track rule names (a crash, hitting someone), by fault rule id.</summary>
        public readonly Dictionary<string, string> Fallbacks = new Dictionary<string, string>();

        public static FactBook Parse(string json)
        {
            var book = new FactBook();
            var root = Json.Obj(Json.Parse(json), "facts file");
            foreach (var o in Json.Arr(Json.Get(root, "facts", "facts file"), "facts"))
            {
                var d = Json.Obj(o, "fact");
                var st = Json.Obj(Json.Get(d, "statement", "fact"), "statement");
                var src = Json.Obj(Json.Get(d, "source", "fact"), "source");
                object v;
                var f = new RuleFact
                {
                    Id = Json.Str(Json.Get(d, "id", "fact"), "id"),
                    Sv = Json.Str(Json.Get(st, "sv", "statement"), "sv"),
                    En = Json.Str(Json.Get(st, "en", "statement"), "en"),
                    SourceType = src.TryGetValue("type", out v) ? Json.Str(v, "type") : null,
                    SourceRef = src.TryGetValue("ref", out v) ? Json.Str(v, "ref") : null,
                    SourceUrl = src.TryGetValue("url", out v) ? Json.Str(v, "url") : null,
                    Confidence = d.TryGetValue("confidence", out v) ? Json.Str(v, "confidence") : null,
                    Review = d.TryGetValue("review", out v) ? Json.Str(v, "review") : "pending",
                };
                book.Facts[f.Id] = f;
            }
            object fb;
            if (root.TryGetValue("fallbacks", out fb))
                foreach (var kv in Json.Obj(fb, "fallbacks")) book.Fallbacks[kv.Key] = Json.Str(kv.Value, "fallback");
            return book;
        }

        public RuleFact Get(string id) { RuleFact f; return id != null && Facts.TryGetValue(id, out f) ? f : null; }
    }

    public sealed class Explanation
    {
        public string RuleType, Headline, WhatHappened, Rule, Source, SourceUrl;
        public bool Reviewed; public double T; public Severity Severity;
    }

    public static class Feedback
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string N0(double v) { return v.ToString("0", Inv); }
        static string N1(double v, bool sv) { var s = v.ToString("0.0", Inv); return sv ? s.Replace('.', ',') : s; }

        /// <summary>What the learner did, by rule type, from the measured values only. A value that was not measured
        /// (NaN) is left out of the sentence rather than filled in.</summary>
        public static readonly Dictionary<string, Func<Fault, RuleSpec, bool, string>> Situations = new Dictionary<string, Func<Fault, RuleSpec, bool, string>>
        {
            { "max_speed", (f, r, sv) => r == null ? null : sv
                ? "Du körde i " + N0(f.SpeedKmh) + " km/h där högsta tillåtna hastighet är " + r.Kmh + " km/h."
                : "You were doing " + N0(f.SpeedKmh) + " km/h where the limit is " + r.Kmh + " km/h." },
            { Simulation.SightFault, (f, r, sv) => double.IsNaN(f.Measured) ? null : sv
                ? "Du körde i " + N0(f.SpeedKmh) + " km/h. Då behöver du ungefär " + N0(f.Measured) + " meter för att stanna, och det är längre än du ser."
                : "You were doing " + N0(f.SpeedKmh) + " km/h. At that speed you need about " + N0(f.Measured) + " metres to stop, which is further than you can see." },
            { Simulation.DarkCrossingFault, (f, r, sv) => double.IsNaN(f.Measured) ? null : sv
                ? "Du körde mot övergångsstället i " + N0(f.SpeedKmh) + " km/h. Då behöver du ungefär " + N0(f.Measured) + " meter för att stanna, och en gående utan reflex syns först på kortare håll än så."
                : "You were heading for the crossing at " + N0(f.SpeedKmh) + " km/h. At that speed you need about " + N0(f.Measured) + " metres to stop, and someone without a reflector is seen only closer than that." },
            { Simulation.HiddenCrossingFault, (f, r, sv) => double.IsNaN(f.Measured) ? null : sv
                ? "Du körde förbi skåpbilen mot övergångsstället i " + N0(f.SpeedKmh) + " km/h. Då behöver du ungefär " + N0(f.Measured) + " meter för att stanna, och den som är på väg ut bakom skåpbilen syns först på kortare håll än så."
                : "You passed the van towards the crossing at " + N0(f.SpeedKmh) + " km/h. At that speed you need about " + N0(f.Measured) + " metres to stop, and someone coming out from behind the van is seen only closer than that." },
            { Simulation.ChildrenFault, (f, r, sv) => double.IsNaN(f.Measured) ? null : sv
                ? "Du närmade dig barnen vid vägen i " + N0(f.SpeedKmh) + " km/h. Då behöver du ungefär " + N0(f.Measured) + " meter för att stanna. Du hade inte hunnit om något av dem sprungit ut."
                : "You came up to the children by the road at " + N0(f.SpeedKmh) + " km/h. At that speed you need about " + N0(f.Measured) + " metres to stop. You would not have made it if one of them had run out." },
            { Simulation.BusFault, (f, r, sv) => double.IsNaN(f.Measured) ? null : sv
                ? "Du körde förbi den stannade bussen i " + N0(f.SpeedKmh) + " km/h. Då behöver du ungefär " + N0(f.Measured) + " meter för att stanna, och den som går ut framför bussen syns först på kortare håll än så."
                : "You passed the standing bus at " + N0(f.SpeedKmh) + " km/h. At that speed you need about " + N0(f.Measured) + " metres to stop, and someone stepping out in front of the bus is seen only closer than that." },
            { "must_stop_at_signal", (f, r, sv) =>
                {
                    if (double.IsNaN(f.Measured)) return null;
                    var light = (SignalLight)(int)f.Measured;
                    if (light == SignalLight.Yellow) return sv
                        ? "Signalen slog om till gult när du hade gott om plats att stanna, men du körde vidare (i " + N0(f.SpeedKmh) + " km/h)."
                        : "The light turned yellow while you still had room to stop, but you drove on (at " + N0(f.SpeedKmh) + " km/h).";
                    if (light == SignalLight.RedYellow) return sv
                        ? "Du körde över stopplinjen på rött och gult. Det betyder att det snart blir grönt – men inte än."
                        : "You crossed the stop line on red and yellow. That means green is coming - but not yet.";
                    return sv ? "Du körde över stopplinjen när signalen visade rött (i " + N0(f.SpeedKmh) + " km/h)."
                              : "You crossed the stop line while the light was red (at " + N0(f.SpeedKmh) + " km/h).";
                } },
            { "must_yield", (f, r, sv) => double.IsNaN(f.Measured) ? null : sv
                ? "Du körde in fast en bil du skulle släppa förbi bara var " + N1(f.Measured, true) + " s från korsningspunkten."
                : "You drove in although a car you had to let past was only " + N1(f.Measured, false) + " s from where your paths cross." },
            { "must_stop", (f, r, sv) => double.IsNaN(f.Measured) ? null : sv
                ? "Du stannade aldrig helt vid stopplinjen – lägsta farten var " + N0(f.Measured) + " km/h."
                : "You never came to a full stop at the line - your lowest speed was " + N0(f.Measured) + " km/h." },
            { "min_following_time", (f, r, sv) => double.IsNaN(f.Measured) ? null : sv
                ? "Du låg bara " + N1(f.Measured, true) + " s bakom bilen framför, i " + N0(f.SpeedKmh) + " km/h" + (r != null && r.MinS > 0 ? " – minst " + N1(r.MinS, true) + " s behövs här." : ".")
                : "You were only " + N1(f.Measured, false) + " s behind the car in front, at " + N0(f.SpeedKmh) + " km/h" + (r != null && r.MinS > 0 ? " - at least " + N1(r.MinS, false) + " s is needed here." : ".") },
            { "must_yield_pedestrian", (f, r, sv) => sv
                ? "Du körde ut på övergångsstället medan någon gick på det (i " + N0(f.SpeedKmh) + " km/h)."
                : "You drove onto the crossing while someone was on it (at " + N0(f.SpeedKmh) + " km/h)." },
            { "keep_right", (f, r, sv) => sv
                ? "Bilen var på vänster sida av vägens mitt i mer än en sekund."
                : "The car was left of the middle of the road for more than a second." },
            { Simulation.InstructorBrakeFault, (f, r, sv) => sv
                ? "Du höll " + N0(f.SpeedKmh) + " km/h mot en gående och bromsade inte i tid, så läraren bromsade åt dig."
                : "You were doing " + N0(f.SpeedKmh) + " km/h towards a pedestrian and did not brake in time, so the instructor braked for you." },
            { Simulation.InstructorSpeedFault, (f, r, sv) => double.IsNaN(f.Measured) ? null : sv
                ? "Du körde i " + N0(f.SpeedKmh) + " km/h där gränsen är " + N0(f.Measured) + " km/h, så läraren bromsade åt dig."
                : "You were doing " + N0(f.SpeedKmh) + " km/h where the limit is " + N0(f.Measured) + " km/h, so the instructor braked for you." },
            { Simulation.InstructorCarFault, (f, r, sv) => sv
                ? "Du höll " + N0(f.SpeedKmh) + " km/h mot ett annat fordon och bromsade inte i tid, så läraren bromsade åt dig."
                : "You were doing " + N0(f.SpeedKmh) + " km/h towards another vehicle and did not brake in time, so the instructor braked for you." },
            { Simulation.InstructorSteerFault, (f, r, sv) => f.Measured > 0
                ? (sv ? "Bilen var på väg av vägen (i " + N0(f.SpeedKmh) + " km/h) och du styrde inte tillbaka i tid, så läraren tog ratten."
                      : "The car was leaving the road (at " + N0(f.SpeedKmh) + " km/h) and you did not steer back in time, so the instructor took the wheel.")
                : (sv ? "Bilen var över på fel sida av vägen (i " + N0(f.SpeedKmh) + " km/h) och du styrde inte tillbaka i tid, så läraren tog ratten."
                      : "The car was over on the wrong side of the road (at " + N0(f.SpeedKmh) + " km/h) and you did not steer back in time, so the instructor took the wheel.") },
            { Simulation.SignalTurnFault, (f, r, sv) => f.Measured == 2
                ? (sv ? "Du blinkade först när du redan hade börjat svänga." : "You did not signal until you had already started to turn.")
                : f.Measured == 1 ? (sv ? "Du blinkade åt fel håll innan du svängde." : "You signalled the wrong way before you turned.")
                : (sv ? "Du svängde utan att blinka." : "You turned without signalling.") },
            { Simulation.SignalExitFault, (f, r, sv) => f.Measured == 2
                ? (sv ? "Du blinkade höger först när du redan var på väg ut ur rondellen." : "You did not signal right until you were already on your way out of the roundabout.")
                : f.Measured == 1 ? (sv ? "Du blinkade vänster när du körde ut ur rondellen. Det ska vara höger." : "You signalled left when you left the roundabout. It should be right.")
                : (sv ? "Du körde ut ur rondellen utan att blinka höger." : "You left the roundabout without signalling right.") },
            { "collision", (f, r, sv) => sv ? "Du krockade, i " + N0(f.SpeedKmh) + " km/h." : "You crashed, at " + N0(f.SpeedKmh) + " km/h." },
            { Simulation.HitPedestrian, (f, r, sv) => sv ? "Du körde på en gående, i " + N0(f.SpeedKmh) + " km/h." : "You hit a pedestrian, at " + N0(f.SpeedKmh) + " km/h." },
        };

        /// <summary>The rule type of a fault: the track rule's type, or the fault's own id for a crash or hitting
        /// someone (they have no rule in the track).</summary>
        public static string RuleTypeOf(Fault f, Track t, out RuleSpec spec)
        {
            spec = t != null ? t.Rules.Find(r => r.Id == f.RuleId) : null;
            return spec != null ? spec.Type : f.RuleId;
        }

        public static Explanation Explain(Fault f, Track t, FactBook book, bool sv)
        {
            RuleSpec spec;
            string type = RuleTypeOf(f, t, out spec);
            var e = new Explanation { RuleType = type, T = f.T, Severity = f.Severity, Headline = LessonText.FaultLine(type, spec != null ? spec.Kmh : 0, sv) };
            Func<Fault, RuleSpec, bool, string> what;
            if (Situations.TryGetValue(type, out what)) e.WhatHappened = what(f, spec, sv);
            string factId = f.FactId;
            if (factId == null && book != null) book.Fallbacks.TryGetValue(type, out factId);
            var fact = book != null ? book.Get(factId) : null;
            if (fact != null) { e.Rule = fact.Statement(sv); e.Source = fact.Source; e.SourceUrl = fact.SourceUrl; e.Reviewed = fact.Reviewed; }
            return e;
        }
    }
}
