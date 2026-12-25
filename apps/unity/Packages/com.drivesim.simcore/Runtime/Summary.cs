// The end of a drive, the way an instructor sums up a lesson (Kirill, 2026-12-14): what went well, what to
// practise - friendly, and only what the drive shows.
//
// Two rules keep it honest:
//   - A strength is said only when the drive actually tested it, enough times, without a mistake. Not meeting a
//     single red light is not "good at traffic lights". The evidence is Simulation.Tested (situations met,
//     time spent) - counted while driving, never estimated afterwards.
//   - Something to practise is said only for mistakes that were recorded, with how many.
// The advice in a tip is general driving technique for that kind of mistake; it claims nothing about the drive.
//
// Adding a topic: one entry in Topics. SimCore.Tests checks that no topic can produce a strength without
// evidence, and that every rule type any track uses has a topic.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace DriveSim.Sim
{
    public sealed class LessonSummary
    {
        public string Title, Stats;
        public bool? Passed;   // null: a free drive, nothing to pass
        public readonly List<string> Strengths = new List<string>();
        public readonly List<string> Practise = new List<string>();
    }

    public static class Summary
    {
        /// <summary>What one topic can draw on: its mistakes and what the drive tested.</summary>
        public struct Evidence
        {
            public int Faults, Tested; public double Seconds;
            public RuleSpec Rule;   // the first track rule of this type (for its limit or gap), or null
        }

        public sealed class Topic
        {
            public string RuleType;
            /// <summary>A strength, or null when the evidence is not enough. Called only when Faults == 0.</summary>
            public Func<Evidence, bool, string> Strength;
            /// <summary>What to practise. Called only when Faults > 0.</summary>
            public Func<Evidence, bool, string> Practise;
            public int Weight;   // order of "practise": higher first (hitting someone before a wrong-side second)
        }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string Times(int n, bool sv) { return sv ? n + (n == 1 ? " gång" : " gånger") : n + (n == 1 ? " time" : " times"); }
        static string Min(double s, bool sv) { double m = s / 60; return m < 1 ? (sv ? "under en minut" : "under a minute") : (m < 1.5 ? (sv ? "en minut" : "a minute") : Math.Round(m).ToString(Inv) + (sv ? " minuter" : " minutes")); }

        public static readonly List<Topic> Topics = new List<Topic>
        {
            new Topic { RuleType = Simulation.HitPedestrian, Weight = 100,
                Strength = (e, sv) => null,
                Practise = (e, sv) => sv ? "Du körde på en gående. Sänk farten där det finns människor och var beredd att stanna – en gående har alltid ett skydd som bilen saknar."
                                         : "You hit a pedestrian. Slow down where people are about and be ready to stop - a pedestrian has none of the protection a car has." },
            new Topic { RuleType = Simulation.InstructorBrakeFault, Weight = 95,
                Strength = (e, sv) => null,
                Practise = (e, sv) => sv ? "Läraren bromsade för en gående " + Times(e.Faults, true) + ". Titta efter människor vid vägen och börja bromsa så fort någon är på väg ut."
                                         : "The instructor braked for a pedestrian " + Times(e.Faults, false) + ". Watch for people by the road and start braking as soon as someone is heading out." },
            new Topic { RuleType = Simulation.InstructorCarFault, Weight = 88,
                Strength = (e, sv) => null,
                Practise = (e, sv) => sv ? "Läraren bromsade för ett annat fordon " + Times(e.Faults, true) + ". Håll avstånd, titta längre fram och börja bromsa tidigare."
                                         : "The instructor braked for another vehicle " + Times(e.Faults, false) + ". Keep your distance, look further ahead and start braking earlier." },
            new Topic { RuleType = Simulation.InstructorSteerFault, Weight = 85,
                Strength = (e, sv) => null,
                Practise = (e, sv) => sv ? "Läraren tog ratten " + Times(e.Faults, true) + ". Titta långt fram i ditt eget körfält och rätta med små rörelser, så håller bilen sig där."
                                         : "The instructor took the wheel " + Times(e.Faults, false) + ". Look far ahead along your own lane and correct with small movements, and the car stays there." },
            new Topic { RuleType = "collision", Weight = 90,
                Strength = (e, sv) => null,
                Practise = (e, sv) => sv ? "Krockar: " + Times(e.Faults, true) + ". Håll farten nere där det är trångt och lämna utrymme så att du hinner stanna."
                                         : "Collisions: " + Times(e.Faults, false) + ". Keep your speed down where it is tight and leave room to stop." },
            new Topic { RuleType = "must_yield_pedestrian", Weight = 80,
                Strength = (e, sv) => e.Tested < 1 ? null : (sv ? "Övergångsställen: du släppte fram gående alla " + Times(e.Tested, true) + " det fanns någon där."
                                                                 : "Pedestrian crossings: you let people cross every one of the " + Times(e.Tested, false) + " someone was there."),
                Practise = (e, sv) => sv ? "Övergångsställen: " + Times(e.Faults, true) + " körde du ut medan någon gick över. Sänk farten tidigt när någon står vid eller går mot övergångsstället."
                                         : "Pedestrian crossings: " + Times(e.Faults, false) + " you drove on while someone was crossing. Slow down early when someone is at or heading for the crossing." },
            new Topic { RuleType = "must_stop_at_signal", Weight = 70,
                Strength = (e, sv) => e.Tested < 2 ? null : (sv ? "Trafikljus: " + e.Tested + " korsningar med trafiksignal utan att köra mot rött."
                                                                 : "Traffic lights: " + e.Tested + " signalled junctions without running a red."),
                Practise = (e, sv) => sv ? "Trafikljus: " + Times(e.Faults, true) + " över stopplinjen på rött eller gult. Var beredd att stanna när du närmar dig en signal som har varit grön länge."
                                         : "Traffic lights: " + Times(e.Faults, false) + " over the stop line on red or yellow. Be ready to stop when you approach a light that has been green for a while." },
            new Topic { RuleType = "must_stop", Weight = 65,
                Strength = (e, sv) => e.Tested < 1 ? null : (sv ? "Stopplikt: du stannade helt vid alla " + e.Tested + " stopplinjer."
                                                                 : "Stop signs: you came to a full stop at all " + e.Tested + " stop lines."),
                Practise = (e, sv) => sv ? "Stopplikt: " + Times(e.Faults, true) + " stannade du inte helt. Hjulen ska stå still vid linjen, även när vägen ser fri ut."
                                         : "Stop signs: " + Times(e.Faults, false) + " you did not stop fully. The wheels must stand still at the line, even when the road looks clear." },
            new Topic { RuleType = "must_yield", Weight = 60,
                Strength = (e, sv) => e.Tested < 2 ? null : (sv ? "Väjningsplikt: du lämnade företräde i alla " + e.Tested + " situationer där det kom trafik."
                                                                 : "Giving way: you gave way in all " + e.Tested + " situations where traffic was coming."),
                Practise = (e, sv) => sv ? "Väjningsplikt: " + Times(e.Faults, true) + " körde du in för tidigt. Sakta in före korsningen så att du hinner bedöma luckan i trafiken."
                                         : "Giving way: " + Times(e.Faults, false) + " you pulled out too soon. Slow down before the junction so you have time to judge the gap." },
            new Topic { RuleType = "max_speed", Weight = 50,
                Strength = (e, sv) => e.Seconds < 60 ? null : (sv ? "Hastighet: " + Min(e.Seconds, true) + " på skyltade sträckor utan att köra för fort."
                                                                   : "Speed: " + Min(e.Seconds, false) + " on signed roads without going over the limit."),
                Practise = (e, sv) => sv ? "Hastighet: för fort " + Times(e.Faults, true) + ". Titta efter hastighetsskyltarna och släpp gasen i god tid."
                                         : "Speed: too fast " + Times(e.Faults, false) + ". Look out for the limit signs and ease off in good time." },
            new Topic { RuleType = Simulation.SightFault, Weight = 75,
                Strength = (e, sv) => e.Seconds < 30 ? null : (sv ? "Sikt: du höll en fart där du hann stanna inom det du såg, fast skylten tillät mer (" + Min(e.Seconds, true) + ")."
                                                                   : "Visibility: you kept a speed at which you could stop within what you saw, although the sign allowed more (" + Min(e.Seconds, false) + ")."),
                Practise = (e, sv) => sv ? "Sikt: för fort för det du såg " + Times(e.Faults, true) + ". Skylten är det högsta tillåtna, inte ett mål: ju kortare du ser, desto långsammare."
                                         : "Visibility: too fast for what you could see " + Times(e.Faults, false) + ". The sign is the most you may do, not a target: the less you see, the slower you go." },
            new Topic { RuleType = Simulation.DarkCrossingFault, Weight = 74,
                Strength = (e, sv) => e.Tested < 2 ? null : (sv ? "Mörker: du kom fram till alla " + e.Tested + " övergångsställen i en fart där du hann stanna."
                                                                 : "Darkness: you came up to all " + e.Tested + " crossings at a speed at which you could stop."),
                Practise = (e, sv) => sv ? "Mörker: för fort mot övergångsstället " + Times(e.Faults, true) + ". Släpp gasen redan när du ser skylten, inte när du ser någon."
                                         : "Darkness: too fast towards the crossing " + Times(e.Faults, false) + ". Ease off when you see the sign, not when you see someone." },
            new Topic { RuleType = Simulation.HiddenCrossingFault, Weight = 75,
                Strength = (e, sv) => e.Tested < 2 ? null : (sv ? "Dold fara: du kom fram till alla " + e.Tested + " skymda övergångsställen i en fart där du hann stanna."
                                                                 : "Hidden danger: you came up to all " + e.Tested + " hidden crossings at a speed at which you could stop."),
                Practise = (e, sv) => sv ? "Dold fara: för fort mot ett skymt övergångsställe " + Times(e.Faults, true) + ". Fråga dig vad som kan finnas bakom det som skymmer, och släpp gasen innan du är framme."
                                         : "Hidden danger: too fast towards a hidden crossing " + Times(e.Faults, false) + ". Ask yourself what may be behind whatever blocks your view, and ease off before you get there." },
            new Topic { RuleType = Simulation.ChildrenFault, Weight = 80,
                Strength = (e, sv) => e.Tested < 2 ? null : (sv ? "Barn vid vägen: du sänkte farten i tid alla " + e.Tested + " gångerna."
                                                                 : "Children by the road: you slowed down in time all " + e.Tested + " times."),
                Practise = (e, sv) => sv ? "Barn vid vägen: för fort " + Times(e.Faults, true) + ". Släpp gasen redan när du ser barnen, inte när någon springer."
                                         : "Children by the road: too fast " + Times(e.Faults, false) + ". Ease off when you see the children, not when one of them runs." },
            new Topic { RuleType = Simulation.BusFault, Weight = 78,
                Strength = (e, sv) => e.Tested < 2 ? null : (sv ? "Stannad buss: du körde sakta förbi alla " + e.Tested + " gångerna."
                                                                 : "Standing bus: you passed slowly all " + e.Tested + " times."),
                Practise = (e, sv) => sv ? "Stannad buss: för fort förbi " + Times(e.Faults, true) + ". Tänk att någon alltid är på väg ut framför bussen."
                                         : "Standing bus: too fast past it " + Times(e.Faults, false) + ". Always expect someone to step out in front of the bus." },
            new Topic { RuleType = Simulation.SignalTurnFault, Weight = 45,
                Strength = (e, sv) => e.Tested < 2 ? null : (sv ? "Blinkers: du blinkade rätt i alla " + e.Tested + " svängar."
                                                                 : "Indicators: you signalled correctly for all " + e.Tested + " turns."),
                Practise = (e, sv) => sv ? "Blinkers: " + Times(e.Faults, true) + " svängde du utan att ha blinkat rätt i förväg. Blinka först, bromsa sedan, och sväng sist."
                                         : "Indicators: " + Times(e.Faults, false) + " you turned without having signalled correctly. Signal first, then brake, and turn last." },
            new Topic { RuleType = Simulation.SignalExitFault, Weight = 44,
                Strength = (e, sv) => e.Tested < 1 ? null : (sv ? "Rondell: du blinkade höger " + (e.Tested == 1 ? "när du körde ut." : "alla " + Times(e.Tested, true) + " du körde ut.")
                                                                 : "Roundabouts: you signalled right " + (e.Tested == 1 ? "when you left." : "all " + Times(e.Tested, false) + " you left one.")),
                Practise = (e, sv) => sv ? "Rondell: " + Times(e.Faults, true) + " körde du ut utan att ha blinkat höger i förväg. Blinka höger när du har passerat avfarten före din."
                                         : "Roundabouts: " + Times(e.Faults, false) + " you left without having signalled right first. Signal right once you have passed the exit before yours." },
            new Topic { RuleType = "min_following_time", Weight = 40,
                Strength = (e, sv) => e.Seconds < 30 ? null : (sv ? "Avstånd: du höll avståndet till bilen framför (" + Min(e.Seconds, true) + " bakom andra bilar)."
                                                                   : "Following distance: you kept your distance to the car in front (" + Min(e.Seconds, false) + " behind other cars)."),
                Practise = (e, sv) => sv ? "Avstånd: " + Times(e.Faults, true) + " för nära bilen framför. Räkna sekunderna från att den passerar en punkt tills du gör det" + (e.Rule != null && e.Rule.MinS > 0 ? " – här minst " + e.Rule.MinS.ToString("0.#", Inv).Replace('.', ',') + " s." : ".")
                                         : "Following distance: " + Times(e.Faults, false) + " too close to the car in front. Count the seconds from when it passes a point until you do" + (e.Rule != null && e.Rule.MinS > 0 ? " - at least " + e.Rule.MinS.ToString("0.#", Inv) + " s here." : ".") },
            new Topic { RuleType = "keep_right", Weight = 30,
                Strength = (e, sv) => e.Seconds < 60 ? null : (sv ? "Placering: du höll dig på rätt sida av vägen hela tiden."
                                                                   : "Position: you kept to the right side of the road throughout."),
                Practise = (e, sv) => sv ? "Placering: " + Times(e.Faults, true) + " på fel sida av vägen. Titta långt fram i ditt eget körfält, särskilt genom svängar."
                                         : "Position: " + Times(e.Faults, false) + " on the wrong side of the road. Look far ahead along your own lane, especially through turns." },
        };

        public static LessonSummary Of(Simulation sim, LessonRun lesson, bool sv)
        {
            var s = new LessonSummary();
            var t = sim.Track;

            // Mistakes by rule type, as recorded.
            var faults = new Dictionary<string, int>();
            foreach (var f in sim.Faults) { RuleSpec _; string type = Feedback.RuleTypeOf(f, t, out _); int n; faults.TryGetValue(type, out n); faults[type] = n + 1; }

            // What the instructor's brake saved is not the learner's strength.
            int savedPeople = 0, savedSpeed = 0, savedLane = 0, savedCar = 0;
            foreach (var iv in sim.Interventions) if (iv.Reason == BrakeReason.Pedestrian) savedPeople++; else if (iv.Reason == BrakeReason.Speed) savedSpeed++; else if (iv.Reason == BrakeReason.Vehicle) savedCar++; else savedLane++;

            var practise = new List<KeyValuePair<int, string>>();
            foreach (var topic in Topics)
            {
                var e = new Evidence { Rule = t.Rules.Find(r => r.Type == topic.RuleType) };
                faults.TryGetValue(topic.RuleType, out e.Faults);
                Simulation.Exposure x; if (sim.Tested.TryGetValue(topic.RuleType, out x)) { e.Tested = x.Tested; e.Seconds = x.Seconds; }
                // A rule this track does not have is never a strength (a crash and hitting someone have no rule).
                bool onTrack = e.Rule != null || (topic.RuleType == Simulation.SightFault && t.SightM > 0) || (topic.RuleType == Simulation.DarkCrossingFault && t.DarkSeenM > 0) || (topic.RuleType == Simulation.HiddenCrossingFault && t.ParkedVans != null) || (topic.RuleType == Simulation.ChildrenFault && t.Children != null) || (topic.RuleType == Simulation.BusFault && t.Buses != null) || topic.RuleType == Simulation.SignalTurnFault || topic.RuleType == Simulation.SignalExitFault || topic.RuleType == "collision" || topic.RuleType == Simulation.HitPedestrian;
                if (e.Faults > 0) practise.Add(new KeyValuePair<int, string>(topic.Weight * 1000 + e.Faults, topic.Practise(e, sv)));
                else if (onTrack && !(savedPeople > 0 && topic.RuleType == "must_yield_pedestrian") && !(savedCar > 0 && (topic.RuleType == "min_following_time" || topic.RuleType == "must_yield")) && !(savedSpeed > 0 && topic.RuleType == "max_speed") && !(savedLane > 0 && topic.RuleType == "keep_right")) { var line = topic.Strength(e, sv); if (line != null) s.Strengths.Add(line); }
            }

            if (savedSpeed > 0)
                practise.Add(new KeyValuePair<int, string>(55 * 1000 + savedSpeed, sv
                    ? "Läraren bromsade för farten " + Times(savedSpeed, true) + ". Håll ett öga på hastighetsmätaren när du gasar."
                    : "The instructor braked for your speed " + Times(savedSpeed, false) + ". Keep an eye on the speedometer when you accelerate."));

            // Driving smoothly: the hard brakes the simulation counted (over 4.5 m/s²). One can be an emergency.
            if (sim.HarshBrakes >= 2)
                practise.Add(new KeyValuePair<int, string>(20 * 1000 + sim.HarshBrakes, sv
                    ? "Inbromsningar: " + sim.HarshBrakes + " hårda inbromsningar. Se längre fram och börja bromsa tidigare och mjukare."
                    : "Braking: " + sim.HarshBrakes + " hard brakes. Look further ahead and start braking earlier and more gently."));
            else if (sim.HarshBrakes == 0 && sim.Interventions.Count == 0 && sim.MovingS >= 120)
                s.Strengths.Add(sv ? "Mjuk körning: inga hårda inbromsningar." : "Smooth driving: no hard braking.");

            // Following the instructor's directions.
            if (lesson != null)
            {
                int missed = 0, followed = 0, steps = lesson.Directions;
                foreach (var ev in lesson.Events) if (ev.Kind == LessonEventKind.StepDone) followed++; else if (ev.Kind == LessonEventKind.StepMissed && !ev.NewRoute && !ev.NoWayBack) missed++;
                if (missed > 0)
                    practise.Add(new KeyValuePair<int, string>(10 * 1000 + missed, sv
                        ? "Vägvisning: du missade " + missed + " av " + steps + " anvisningar. Lyssna efter avståndet (\"om 100 meter\") och välj körfält i god tid."
                        : "Directions: you missed " + missed + " of " + steps + " directions. Listen for the distance (\"in 100 metres\") and get into lane in good time."));
                // Another way than the one asked for costs nothing, but it is worth knowing.
                if (lesson.WrongTurns > 0)
                    practise.Add(new KeyValuePair<int, string>(9 * 1000 + lesson.WrongTurns, sv
                        ? "Vägvisning: du tog en annan väg än jag sa " + Times(lesson.WrongTurns, true) + ". Det ger inga minuspoäng." + (lesson.Done && lesson.Lesson.Short ? " Men därifrån gick det inte att köra klart det lektionen handlar om." : "")
                        : "Directions: you took another way than I said " + Times(lesson.WrongTurns, false) + ". That costs no points." + (lesson.Done && lesson.Lesson.Short ? " But from there we couldn't finish what the lesson is about." : "")));
                else if (missed == 0 && lesson.Done && steps >= 3 && followed == steps && sim.Left == LeftArea.No)   // a crash can end it long before the last one
                    s.Strengths.Add(sv ? "Vägvisning: du följde alla " + steps + " anvisningar." : "Directions: you followed all " + steps + " directions.");
            }

            // Why it ended early comes first.
            if (sim.Left == LeftArea.OffRoad)
                practise.Add(new KeyValuePair<int, string>(99 * 1000, sv
                    ? "Du körde av vägen, och då avbryts körningen. Håll en fart där du hinner styra, och bromsa i tid före svängar."
                    : "You drove off the road, and that ends the drive. Keep a speed at which you have time to steer, and brake in good time before turns."));
            else if (sim.Left == LeftArea.RoadEnd)
                practise.Add(new KeyValuePair<int, string>(99 * 1000, sv
                    ? "Du körde mot kanten av övningsområdet, där vägen tar slut. Följ kartan och lärarens anvisningar."
                    : "You drove towards the edge of the practice area, where the road ends. Follow the map and the instructor's directions."));

            practise.Sort((a, b) => b.Key.CompareTo(a.Key));
            foreach (var p in practise) s.Practise.Add(p.Value);

            if (lesson != null)
            {
                s.Passed = lesson.Done ? lesson.Passed : (bool?)null;
                s.Title = !lesson.Done ? (sv ? "Lektionen avslutad" : "Lesson ended")
                        : sim.Left != LeftArea.No || sim.HardCrash ? (sv ? "Lektionen avbruten – inte godkänd" : "Lesson stopped - not passed")
                        : lesson.Passed ? (sv ? "Lektionen klar – godkänd" : "Lesson complete - passed")
                        : (sv ? "Inte godkänd den här gången" : "Not passed this time");
            }
            else s.Title = sim.Left != LeftArea.No ? (sv ? "Körningen avbruten" : "Drive stopped") : sv ? "Körningen klar" : "Drive complete";

            string km = (sim.DistanceM / 1000).ToString("0.0", Inv); if (sv) km = km.Replace('.', ',');
            s.Stats = km + " km · " + Min(sim.MovingS, sv) + (lesson != null && sim.Left == LeftArea.No ? (sv ? " · " + lesson.Score + " poäng" : " · score " + lesson.Score) : "");
            return s;
        }
    }
}
