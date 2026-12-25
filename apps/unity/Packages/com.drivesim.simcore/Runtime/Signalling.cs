// The learner's own indicator (Kirill, 2026-12-25: "you have to use the blinkers when turning, for example, in and out of
// the roundabout on all the crossing roads").
//
// What the rule asks for, and so what is judged:
//   - Turning left or right at a junction: the indicator on that side, before the turn begins (TrF 3 kap. 65 §).
//   - Leaving a roundabout: to the right (Transportstyrelsen, "Att köra i cirkulationsplats").
//   - Driving INTO a roundabout: nothing. The same brochure says no signal is required there, because there is only one way
//     to go. So whatever the learner shows on the way in is left alone.
//
// Judged by the way the car really takes, never by the route: a learner who goes another way than the one asked for, and
// signals for it, has done nothing wrong. Needs the track's road network; without one nothing is judged.
//
// On the learner's side where it can be: the signal need not still be on when the turn begins, since a small correction with
// the wheel can switch it off, only have been on during the last metres. How early it came on is not judged, though the rule
// says "in good time". Not judged either: a signal left on, pulling out round a standing vehicle, a U-turn. The distances are
// design choices. Off unless EnableSignalCheck() is called, and it only watches: the car moves just as it would without.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>Fault ids. Measured: 0 no signal, 1 only the other side, 2 not until the turn had begun.</summary>
        public const string SignalTurnFault = "signal_turn", SignalExitFault = "signal_exit";
        const double SignalWithinM = 15;       // on at some point in the last metres before the turn
        const double FirstExitWithinM = 40;    // the first exit: from before the way in, where steering in can switch it off
        const double TurnBeginsRad = 0.21, TurnUndoneRad = 0.1;   // 12 and 6 degrees off the road's own direction
        const double LeavingRingM = 1.5;       // the car's middle this far outside the ring's own middle line

        RoadFinder signalRoads; Dictionary<string, List<KeyValuePair<Junction, Move>>> signalMoves;
        string approach; double approachDir = double.NaN; bool inRing;
        double odo, leftOnAt, rightOnAt, steeredAt;    // metres driven, and where on that way each was last on
        double turnAt, leftBefore, rightBefore;        // the same three, as the turn began

        /// <summary>Judge the learner's indicator. Call once, before the first Step.</summary>
        public void EnableSignalCheck()
        {
            if (Tick != 0) throw new InvalidOperationException("EnableSignalCheck must be called before the first step");
            if (Track.Network == null || signalRoads != null) return;
            signalRoads = new RoadFinder(Track); signalMoves = new Dictionary<string, List<KeyValuePair<Junction, Move>>>();
            foreach (var j in Track.Network.Junctions)
                foreach (var m in j.Moves)
                {
                    List<KeyValuePair<Junction, Move>> l;
                    if (!signalMoves.TryGetValue(m.From, out l)) signalMoves[m.From] = l = new List<KeyValuePair<Junction, Move>>();
                    l.Add(new KeyValuePair<Junction, Move>(j, m));
                }
            leftOnAt = rightOnAt = steeredAt = double.NegativeInfinity;
            OnRoad(Track.Network.StartRoad);
        }

        void OnRoad(string road) { approach = road; approachDir = turnAt = double.NaN; inRing = false; }

        /// <summary>After each step, with the indicator as the learner had it.</summary>
        void WatchSignal(Indicator shown)
        {
            if (signalRoads == null || HardCrash || Ego.Speed <= 0) return;
            odo += Ego.Speed * Dt;
            if (shown == Indicator.Left) leftOnAt = odo; else if (shown == Indicator.Right) rightOnAt = odo;
            if (Steering) steeredAt = odo;

            double dir;
            if (signalRoads.Along(approach, Ego.Pos, Ego.Heading, out dir)) approachDir = dir;
            else if (Tick % 10 == 0)
            {
                // Round the zone that proves the move, or not on the network's roads until now.
                string at = signalRoads.At(Ego.Pos, Ego.Heading, approach);
                if (at != null && at != approach)
                {
                    foreach (var mv in MovesOf(approach)) if (mv.Value.To == at) { JudgeSignal(mv.Key, mv.Value); break; }
                    OnRoad(at); return;
                }
            }

            var moves = MovesOf(approach);
            if (moves.Count == 0) return;
            if (moves[0].Key.Kind == "roundabout")
            {
                var ring = RingOf(moves[0].Key);
                double past = ring == null ? double.NaN : Vec2.Distance(Middle(Ego), ring.Center) - ring.Radius;
                if (past < LeavingRingM - 0.5) { inRing = true; turnAt = double.NaN; }
                else if (past > LeavingRingM && inRing && double.IsNaN(turnAt)) TurnBegins();
            }
            else if (!double.IsNaN(approachDir))
            {
                double off = Math.Abs(Math.IEEERemainder(Ego.Heading - approachDir, 2 * Math.PI));
                if (off < TurnUndoneRad) turnAt = double.NaN;
                else if (off > TurnBeginsRad && double.IsNaN(turnAt)) TurnBegins();
            }

            foreach (var mv in moves)
                if (Track.Zones[mv.Value.Zone].Contains(Ego.Pos)) { JudgeSignal(mv.Key, mv.Value); OnRoad(mv.Value.To); return; }
        }

        static readonly List<KeyValuePair<Junction, Move>> NoMoves = new List<KeyValuePair<Junction, Move>>();
        List<KeyValuePair<Junction, Move>> MovesOf(string road) { List<KeyValuePair<Junction, Move>> l; return signalMoves.TryGetValue(road, out l) ? l : NoMoves; }

        Lane RingOf(Junction j)
        {
            Lane best = null; double near = 5; Vec2 mid = Track.Zones[j.AtZone].Mid;
            foreach (var cw in Track.Carriageways) if (cw.Line.IsRing && Vec2.Distance(cw.Line.Center, mid) < near) { best = cw.Line; near = Vec2.Distance(cw.Line.Center, mid); }
            return best;
        }

        void TurnBegins() { turnAt = odo; leftBefore = leftOnAt; rightBefore = rightOnAt; }

        void JudgeSignal(Junction j, Move m)
        {
            // Where the turn began was not seen (put down in the middle of it), or the instructor had the wheel: nothing to say.
            if (m.Turn == Turn.Straight || double.IsNaN(turnAt) || steeredAt >= turnAt - SignalWithinM) return;
            bool exit = j.Kind == "roundabout", left = m.Turn == Turn.Left;
            string rule = exit ? SignalExitFault : SignalTurnFault;
            double from = turnAt - (exit && m.Exit == 1 ? FirstExitWithinM : SignalWithinM);
            Exp(rule).Tested++;
            if ((left ? leftBefore : rightBefore) >= from) return;
            double late = left ? leftOnAt : rightOnAt, other = left ? rightBefore : leftBefore;
            AddFault(rule, null, Severity.Minor, late >= turnAt ? 2 : other >= turnAt - SignalWithinM ? 1 : 0);
        }
    }
}
