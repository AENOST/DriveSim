// The instructor's hand on the wheel (Kirill, 2026-12-23: "if you drive off the road, the teacher is gonna tell, or
// actually take the steering wheel and take you back to your side of the road").
//
//   1. The car's body crosses the middle of the road, or the edge: the instructor says so.
//   2. Not on its way back about a second and a half later - or at once, when it is far out or about to hit something -
//      the instructor takes the wheel, steers smoothly back to the learner's own lane, and slows down if that needs it.
//   3. Once the car is straight in its lane, the wheel is handed back over HandBackS.
//
// Good reasons to leave the lane, where the instructor stays out of it: a junction or roundabout (anywhere two road
// surfaces meet, and KeepRightJunctionGraceM around them - unless the car is clearly off every road), the left
// indicator (for ExcuseS, unless something is coming), going round a vehicle that stands in the lane, the right
// indicator for pulling over, going slower than MinKmh, and reversing.
//
// Never into anything: before steering, the way back is driven ahead of time with the same vehicle model, against
// the other cars (each going on along its own lane), people and everything solid. If one way back is not clear a
// tighter, a wider or a slower one is tried; if none is, the instructor brakes instead. Other cars can change their
// mind, so that is a forecast, not a proof. The brake for people (InstructorBrake.cs) comes after this and has the
// last word.
//
// Only on tracks with carriageways: without them there is no side of the road to go back to. The numbers are design
// choices, not measurements of what a real instructor does. Off unless EnableInstructorSteering() is called, and then
// every run is bit for bit what it was. The indicator and the setting are part of the recorded input, so a run replays.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    /// <summary>One time the instructor told the learner to get back, before touching anything.</summary>
    public struct LaneWarning { public double T; public bool OffRoad; }

    public sealed partial class Simulation
    {
        /// <summary>Fault id for the instructor having to take the wheel. Measured: 1 off the road, 0 the wrong side.</summary>
        public const string InstructorSteerFault = "instructor_steer";
        public const double MinKmh = 7, WarnAfterS = 0.25, TakeAfterS = 1.5, HandBackS = 0.6, ExcuseS = 10;
        const double OverM = 0.2;                   // the body this far over a line counts as out
        const double FarM = 1.0;                    // the middle of the car this far over: do not wait
        const double LateS = 0.4;                   // the roundabout's island: this long to say it and get hold of the wheel
        const double SharpMps = 1.6;                // sideways this fast is no drifting
        const double RoundM = 40, SoonS = 2.0, AheadS = 3.0, AheadDt = 0.1, BodyGapM = 2.6, CloseGapM = 2.3;

        public bool SteeringOn { get; private set; }
        /// <summary>The instructor has the wheel right now (also while handing it back).</summary>
        public bool Steering { get; private set; }
        public readonly List<LaneWarning> LaneWarnings = new List<LaneWarning>();

        struct Way { public Carriageway Road; public int Dir; }   // a lane: a road and which way along it
        struct Fit { public double S, Dev, Turn, Past; }          // where the car is in it: left of its middle, turned left of it

        Way home, back; Carriageway lastOn;
        double outS, inS, excusedS, warnedAt = -1e9, saidAt = -1e9, keepFaultAt = -1e9, blockedAt = -1e9, settledS, handS, steerOut, nearS;
        int islandTick = -1000; double islandAt = -1, islandSeen = -1e9;
        bool outNow, offRoad, sharp, letGo, charged, laneBrake; int choice, choiceTick = -1000, soonTick = -1000; bool soon;
        readonly List<int> carsNear = new List<int>(), peopleNear = new List<int>();

        /// <summary>Let the instructor take the wheel. Call once, before the first Step. Mixed into StateHash.</summary>
        public void EnableInstructorSteering()
        {
            if (Tick != 0) throw new InvalidOperationException("EnableInstructorSteering must be called before the first step");
            if (SteeringOn) return;
            SteeringOn = true; Mix(0.78);
        }

        /// <summary>This time out of the lane has already cost points, so keep_right does not charge for it again.</summary>
        bool LaneCharged { get { return charged; } }

        Vec2 Middle(VehicleState car) { return car.Pos + new Vec2(Math.Cos(car.Heading), Math.Sin(car.Heading)) * 1.35; }

        Fit FitOf(Way w, Vec2 p, double heading)
        {
            var line = w.Road.Line; double s = line.ProjectS(p); Vec2 c, tan; At(line, s, out c, out tan);
            Vec2 r = p - c, go = tan * w.Dir;
            return new Fit
            {
                S = s, Dev = go.X * r.Y - go.Y * r.X + LaneRight(w) - Aside(w, c, go), Past = line.IsRing ? 0 : Math.Abs(Dot(r, tan)),
                Turn = Math.IEEERemainder(heading - Math.Atan2(go.Y, go.X), 2 * Math.PI)
            };
        }

        /// <summary>How far right of the road's middle the lane runs. A ring is one lane.</summary>
        static double LaneRight(Way w) { return w.Road.Line.IsRing ? 0 : w.Road.Width / 4; }

        /// <summary>How far to the left the lane goes round a standing bus here (StandingBus.cs).</summary>
        double Aside(Way w, Vec2 c, Vec2 go)
        {
            if (Track.Buses == null || w.Road.Line.IsRing) return 0;
            Vec2 at = c + new Vec2(go.Y, -go.X) * LaneRight(w), to = StandingBuses.Round(Track, at, go) - at; return go.X * to.Y - go.Y * to.X;
        }

        static void At(Lane line, double s, out Vec2 c, out Vec2 tan)
        {
            double len = line.Length, a = line.IsRing ? s - 0.25 : Math.Max(0, Math.Min(len - 0.5, s - 0.25));
            Vec2 p = line.PointAt(a), d = line.PointAt(a + 0.5) - p; tan = d * (1 / Math.Max(1e-9, d.Length));
            c = line.PointAt(s); if (!line.IsRing) c = c + tan * (s < 0 ? s : Math.Max(0, s - len));   // straight on past an end
        }

        /// <summary>Between the learner (and the instructor's foot, for speed) and the pedals and wheel.</summary>
        VehicleInput ForLane(VehicleInput learner, VehicleInput input)
        {
            laneBrake = false;
            if (!SteeringOn) return input;
            if (learner.NoSteeringHelp || learner.Reverse || Ego.Speed < 0) { Steering = false; outS = 0; return input; }

            Vec2 mid = Middle(Ego);
            Carriageway on = null; int count = 0; double left = 0, off = double.MaxValue; Vec2 tan = new Vec2(1, 0);
            int close = 0;
            foreach (var cw in Track.Carriageways)
            {
                double l; Vec2 tg;
                if (cw.Offset(mid, out l, out tg)) { count++; on = cw; left = l; tan = tg; off = 0; close++; continue; }
                double d = Vec2.Distance(cw.Line.PointAt(cw.Line.ProjectS(mid)), mid);
                d = cw.Line.IsRing ? Math.Abs(Vec2.Distance(mid, cw.Line.Center) - cw.Line.Radius) - cw.Width / 2 : d - cw.Width / 2;
                off = Math.Min(off, Math.Max(0, d)); if (d <= KeepRightJunctionGraceM) close++;
            }
            if (off == double.MaxValue) return input;   // no roads known here
            bool junction = close > 1;
            Judge(learner, mid, on, count, left, tan, off, junction);
            if (count == 1) lastOn = on;

            if (!Steering)
            {
                double kmh = Ego.Speed * 3.6;
                if (!outNow && kmh >= MinKmh && AtIsland(input))
                {
                    // Said, and taken a moment later: the last chance to come round it is being used up.
                    if (islandAt < 0) { islandAt = Time; if (Time - saidAt > 5) { saidAt = Time; LaneWarnings.Add(new LaneWarning { T = Time, OffRoad = true }); } }
                    inS = 0; if (Time - islandAt < 0.2) return input;
                    islandAt = -1; Take(true); return Drive(learner, input, mid, on, count, junction);
                }
                if (Time - islandSeen > 0.3) islandAt = -1;
                if (!outNow || kmh < MinKmh) { inS += Dt; if (inS > 0.5) outS = 0; if (inS > 1 && !outNow) charged = false; return input; }
                inS = 0;
                back = PickWay(mid, on, count, junction);
                if (back.Road == null) return input;
                var fit = FitOf(back, mid, Ego.Heading);
                double toward = -Math.Sign(fit.Dev) * Math.Sin(fit.Turn) * Ego.Speed;   // m/s back towards the lane
                bool returning = toward > 0.4, danger = sharp || Soon(input);
                if (!returning || danger) outS += Dt;
                if (outS < WarnAfterS && !danger) return input;
                if (Time - warnedAt > outS + 2)   // a new time out, not the one already spoken about
                {
                    warnedAt = Time;
                    if (Time - saidAt > 5) { saidAt = Time; LaneWarnings.Add(new LaneWarning { T = Time, OffRoad = offRoad }); }
                }
                double far = offRoad ? off - 0.5 : -LaneRight(back) + fit.Dev;
                bool urgent = danger || (!returning && far > FarM);
                if (!(outS >= WarnAfterS + TakeAfterS || (urgent && Time - warnedAt >= (danger ? 0.2 : 0.4)))) return input;
                Take(offRoad);
            }
            return Drive(learner, input, mid, on, count, junction);
        }

        /// <summary>Is the car out of its lane without a good reason, and is that off the road?</summary>
        void Judge(VehicleInput learner, Vec2 mid, Carriageway on, int count, double left, Vec2 tan, double off, bool junction)
        {
            outNow = offRoad = sharp = false;
            Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading));
            if (junction || count == 0)
            {
                outNow = offRoad = count == 0 && off > (junction ? 1.2 : learner.Signal == Indicator.Right ? 0.8 : 0);
                // A roundabout's island: as soon as the nose is over its edge.
                foreach (var cw in Track.Carriageways)
                    if (cw.Line.IsRing && Vec2.Distance(Ego.Pos + h * CarFrontM, cw.Line.Center) < cw.Line.Radius - cw.Width / 2 - OverM) outNow = offRoad = true;
                excusedS = 0; return;
            }
            double along = Dot(h, tan), half = CarHalfWidth * Math.Abs(along), room = on.Width / 2;
            double side = along >= 0 ? left : -left;   // positive: left of the road's middle, the way the car is going
            bool edge = Math.Abs(left) + half > room + (learner.Signal == Indicator.Right ? 0.8 : OverM);
            bool over = !on.Line.IsRing && on.Centre != CentreLine.None && Math.Abs(along) > 0.7 && side + half > OverM;
            if (!edge && !over)
            {
                excusedS = 0;
                // Still inside, but on its way out over the edge at something solid, or cutting right across: do not wait.
                double sideways = (tan.X * h.Y - tan.Y * h.X) * Ego.Speed;   // m/s to the left of the road's own direction
                bool right = along >= 0 ? sideways < 0 : sideways > 0;      // to the learner's right
                sideways = Math.Abs(sideways);
                sharp = !on.Line.IsRing && sideways > SharpMps && (right ? room + side : -side) - half < sideways * 0.5 && learner.Signal != (right ? Indicator.Right : Indicator.Left);
                if (sharp || (right && room + side - half < 0.75 && sideways > 0.4 && Soon(learner))) { outNow = true; offRoad = right; }
                if (Math.Abs(along) > 0.9) home = new Way { Road = on, Dir = along >= 0 ? 1 : -1 };
                return;
            }
            offRoad = edge; outNow = true;
            if (edge) return;
            // Over the middle on purpose?
            var mine = new Way { Road = on, Dir = along >= 0 ? 1 : -1 };
            if (Track.Buses != null)   // round a standing bus, as the lane goes
            {
                Vec2 c, t; At(on.Line, on.Line.ProjectS(mid), out c, out t);
                if (Aside(mine, c, t * mine.Dir) > 0.05 && FitOf(mine, mid, Ego.Heading).Dev < 0.9) { outNow = false; return; }
            }
            if (Blocked(mine, mid)) blockedAt = Time;   // and a moment past it, to get back in
            if ((learner.Signal == Indicator.Left || Time - blockedAt < 2) && excusedS < ExcuseS && !Soon(learner)) { excusedS += Dt; outNow = false; }
        }

        /// <summary>Is the car about to drive onto a roundabout's island, with no more time to wait? As with people: going on like
        /// this ends on it, and so would the instructor steering and braking firmly from a moment later. Drivers who brake or
        /// turn in time never get here. Sets the way to go back to.</summary>
        bool AtIsland(VehicleInput input)
        {
            Carriageway ring = null;
            foreach (var cw in Track.Carriageways)
                if (cw.Line.IsRing && Vec2.Distance(Ego.Pos, cw.Line.Center) < cw.Line.Radius + 8 + 2.5 * Ego.Speed) ring = cw;
            if (ring == null || OnIsland(Ego)) return false;
            if (Tick - islandTick < 3 && islandAt >= 0) return Time - islandSeen < 0.1;
            islandTick = Tick;
            var was = back; back = new Way { Road = ring, Dir = 1 };
            if (!Reaches(-1, input) || !Reaches(3, input) || !Reaches(4, input)) { back = was; return false; }
            islandSeen = Time; return true;
        }

        /// <summary>Does this end on the island: the learner as now (-1), or an Option after LateS more of that?</summary>
        bool Reaches(int k, VehicleInput input)
        {
            var car = Ego;
            for (double t = AheadDt; t <= AheadS; t += AheadDt)
            {
                car = VehicleModel.Step(car, k < 0 || t <= LateS + 1e-9 ? input : Option(k, car, input), Track.Friction, AheadDt, Params);
                if (OnIsland(car, k < 0 ? 0 : 0.25)) return true;
                if (car.Speed <= StopSpeed) return false;
            }
            return false;
        }

        /// <summary>Any corner of the body, or the middle of its nose, over the edge of a roundabout's island?</summary>
        bool OnIsland(VehicleState car, double margin = 0)
        {
            Vec2 h = new Vec2(Math.Cos(car.Heading), Math.Sin(car.Heading)), n = new Vec2(-h.Y, h.X) * CarHalfWidth, f = car.Pos + h * CarFrontM, b = car.Pos - h * CarRearM;
            foreach (var cw in Track.Carriageways)
            {
                if (!cw.Line.IsRing) continue;
                double r = cw.Line.Radius - cw.Width / 2 + margin; Vec2 c = cw.Line.Center;
                if (Vec2.Distance(car.Pos, c) > r + 6) continue;
                if (Vec2.Distance(f, c) < r || Vec2.Distance(f + n, c) < r || Vec2.Distance(f - n, c) < r || Vec2.Distance(b + n, c) < r || Vec2.Distance(b - n, c) < r) return true;
            }
            return false;
        }

        /// <summary>Is there a vehicle standing (or nearly) in this lane, just ahead or beside the car?</summary>
        bool Blocked(Way w, Vec2 mid)
        {
            double s = w.Road.Line.ProjectS(mid);
            for (int i = 0; i < Npcs.Length; i++)
            {
                if (!Npcs[i].Active || Npcs[i].Speed > 2 || Vec2.Distance(Npcs[i].Pos, mid) > RoundM) continue;
                var f = FitOf(w, Npcs[i].Pos, Ego.Heading); double ahead = (f.S - s) * w.Dir;
                if (Math.Abs(f.Dev) < 1.8 && f.Past < 1 && ahead > -8) return true;
            }
            return false;
        }

        /// <summary>The lane to go back to: on the road the car is on, or was last on; else the nearest that goes its way.</summary>
        Way PickWay(Vec2 mid, Carriageway on, int count, bool junction)
        {
            if (count == 1 && !junction)
            {
                var w = new Way { Road = on, Dir = 1 };
                if (on.Line.IsRing) return w;
                double turn = FitOf(w, mid, Ego.Heading).Turn;
                if (Math.Abs(Math.Cos(turn)) < 0.3 && home.Road == on) return home;   // right across it: the way it was going
                if (Math.Cos(turn) < 0) w.Dir = -1;
                return w;
            }
            if (count == 0 && !junction && home.Road != null && home.Road == lastOn)
            {
                var f = FitOf(home, mid, Ego.Heading);
                if (f.Past < 1 && Math.Abs(f.Dev) < 25 && Math.Abs(f.Turn) < 2) return home;
            }
            // On a roundabout or its island: round it, never across to the street on the other side.
            foreach (var cw in Track.Carriageways)
                if (cw.Line.IsRing && Vec2.Distance(mid, cw.Line.Center) < cw.Line.Radius) return new Way { Road = cw, Dir = 1 };
            var best = new Way(); double least = 30;
            foreach (var cw in Track.Carriageways)
                for (int dir = 1; dir >= (cw.Line.IsRing ? 1 : -1); dir -= 2)
                {
                    var w = new Way { Road = cw, Dir = dir }; var f = FitOf(w, mid, Ego.Heading);
                    if (Math.Abs(f.Turn) > 1.9) continue;
                    double cost = Math.Abs(f.Dev) + f.Past + 5 * Math.Abs(f.Turn);
                    if (cost < least) { least = cost; best = w; }
                }
            return best;
        }

        void Take(bool road)
        {
            Steering = true; settledS = handS = nearS = 0; letGo = false; choiceTick = -1000;
            steerOut = Ego.SteerAngle / MaxSteer(Ego.Speed);
            // One mistake costs once: not if keep_right, or stopping for someone, already charged for this time out.
            bool paid = charged || keepFaultAt >= Time - outS - 1.5 || lastPedCharge >= Time - PedEpisodeS;
            Interventions.Add(new Intervention { T = Time, Reason = BrakeReason.Lane, SpeedKmh = Ego.Speed * 3.6, LimitKmh = double.NaN, Faulted = !paid });
            charged = true;
            if (!paid) AddFault(InstructorSteerFault, null, Severity.Major, road ? 1 : 0);
        }

        double MaxSteer(double v) { double k = v / Params.SteerSpeedRef; return Params.MaxSteerRad / (1 + k * k); }

        VehicleInput Drive(VehicleInput learner, VehicleInput input, Vec2 mid, Carriageway on, int count, bool junction)
        {
            if (count == 1 && !junction && on != back.Road) back = PickWay(mid, on, count, false);
            var fit = FitOf(back, mid, Ego.Heading);
            bool free = settledS >= (junction && count > 0 ? 0.3 : 3);   // time to let go, whatever the learner's hands do
            if (handS <= 0)
            {
                bool there = Math.Abs(fit.Dev) < 0.5 && Math.Abs(fit.Turn) < 0.09;
                if (junction && count > 0)
                {
                    // In a junction the learner chooses the way: let go as soon as the car is lined up, or soon anyway.
                    nearS += Dt; there |= (Math.Abs(fit.Dev) < 1.2 && Math.Abs(fit.Turn) < 0.2) || (nearS > 2.5 && Math.Abs(fit.Dev) < 2 && Math.Abs(fit.Turn) < 0.5);
                }
                settledS = there ? settledS + Dt : 0;
                // Not into a hand that still pulls the other way - unless it goes on pulling: then it means it.
                if (settledS >= 0.3 && (Math.Abs(learner.Steer - steerOut) < 0.35 || free)) { handS = HandBackS; letGo = true; }
            }
            else handS -= Dt;
            if (handS <= 0 && letGo) { Release(); return input; }

            if (Tick - choiceTick >= 5) { choiceTick = Tick; choice = Choose(input); }
            VehicleInput o = Option(choice, Ego, input);
            steerOut += Math.Max(-3 * Dt, Math.Min(3 * Dt, o.Steer - steerOut));
            laneBrake = o.Brake > Math.Max(input.Brake, 0.05) + 1e-9;
            double k = handS > 0 ? handS / HandBackS : 1;
            return new VehicleInput(o.Throttle, o.Brake, steerOut * k + learner.Steer * (1 - k), false) { Signal = input.Signal };
        }

        void Release() { Steering = false; outS = 0; inS = 0; handS = 0; warnedAt = saidAt = -1e9; }

        // ---- ways back, best first: how far ahead it aims, and how hard it brakes. The last two do not steer back at all.
        static readonly double[] AimAt = { 1.0, 0.65, 1.7, 1.0, 0.65, 1.0, 0.65 }, BrakeAt = { 0, 0, 0, 0.5, 0.5, 1, 1 };

        VehicleInput Option(int k, VehicleState car, VehicleInput input)
        {
            if (k == AimAt.Length) return new VehicleInput(0, 1, 0);
            if (k > AimAt.Length) return new VehicleInput(0, 1, input.Steer);
            Vec2 h = new Vec2(Math.Cos(car.Heading), Math.Sin(car.Heading)); double v = Math.Max(0, car.Speed);
            var line = back.Road.Line; Vec2 c, tan; double s = line.ProjectS(car.Pos);
            var fit = FitOf(back, car.Pos, car.Heading);
            At(line, s + back.Dir * Math.Max(6, 1.1 * v) * AimAt[k], out c, out tan);
            Vec2 aim = c + new Vec2(tan.Y, -tan.X) * (back.Dir * (LaneRight(back) - Aside(back, c, tan * back.Dir))) - car.Pos;
            double a = Math.IEEERemainder(Math.Atan2(aim.Y, aim.X) - car.Heading, 2 * Math.PI);
            double bend = 2 * (Math.Abs(a) > Math.PI / 2 ? Math.Sign(a) : Math.Sin(a)) / Math.Max(1, aim.Length);
            double most = (Math.Abs(fit.Turn) > 0.35 ? 4.2 : 3.5) / Math.Max(1, v * v); bend = Math.Max(-most, Math.Min(most, bend));   // firm, not a jerk
            double steer = Math.Max(-1, Math.Min(1, Math.Atan(bend * Params.WheelBase) / MaxSteer(v)));
            // Far out, badly turned or in a roundabout: slow enough to come round.
            double top = line.IsRing ? 6 : Math.Abs(fit.Turn) > 0.6 ? 4.5 : Math.Abs(fit.Turn) > 0.35 || Math.Abs(fit.Dev) > 5 ? 9 : double.MaxValue;
            double brake = Math.Max(input.Brake, BrakeAt[k]), gas = BrakeAt[k] > 0 || v > top - 0.5 ? 0 : input.Throttle;
            if (v > top) brake = Math.Max(brake, Math.Min(1, 4.0 / (Track.Friction * Params.Gravity)));
            return new VehicleInput(gas, brake, steer);
        }

        int Choose(VehicleInput input)
        {
            Gather();
            int best = AimAt.Length; double latest = -1;
            for (int k = 0; k < AimAt.Length + 2; k++)
            {
                double t = FirstTouch(k, input, AheadS, BodyGapM, true);
                if (t == double.MaxValue) return k;
                if (k >= AimAt.Length && t > latest) { latest = t; best = k; }
            }
            return best;   // nothing is clear: brake, never steer into it
        }

        /// <summary>Going on like this, does the car hit a vehicle or something solid within SoonS? (People have their own brake.)</summary>
        bool Soon(VehicleInput input)
        {
            if (Tick - soonTick < 5) return soon;
            soonTick = Tick; Gather();
            return soon = FirstTouch(-1, input, SoonS, CloseGapM, false) < double.MaxValue;
        }

        void Gather()
        {
            carsNear.Clear(); peopleNear.Clear();
            double r = 30 + AheadS * (Math.Abs(Ego.Speed) + 22);
            for (int i = 0; i < Npcs.Length; i++)
            {
                if (!Npcs[i].Active) continue;
                Vec2 d = Npcs[i].Pos - Ego.Pos; if (d.Length > r) continue;
                // One behind follows, and keeps its own distance.
                if (d.X * Math.Cos(Ego.Heading) + d.Y * Math.Sin(Ego.Heading) < -8) continue;
                carsNear.Add(i);
            }
            for (int i = 0; i < Pedestrians.Length; i++)
                if (Vec2.Distance(Pedestrians[i].Pos, Ego.Pos) < 12 + AheadS * (Math.Abs(Ego.Speed) + 2)) peopleNear.Add(i);
        }

        double CarGap(VehicleState car, int i, double t)
        {
            var lane = Track.Lanes[spec[i].Lane]; double s = Npcs[i].S + Npcs[i].Speed * t;
            Vec2 at = lane.PointAt(s), nose = lane.PointAt(s + 3.6), tail = lane.PointAt(s + 3.6 - spec[i].LengthM);
            Vec2 h = new Vec2(Math.Cos(car.Heading), Math.Sin(car.Heading)), a = car.Pos - h * CarRearM, b = car.Pos + h * CarFrontM;
            return Math.Min(Vec2.Distance(at, car.Pos), Math.Min(Math.Min(SegmentDistance(a, tail, nose), SegmentDistance(b, tail, nose)),
                Math.Min(SegmentDistance(Middle(car), tail, nose), Math.Min(SegmentDistance(nose, a, b), SegmentDistance(tail, a, b)))));
        }

        /// <summary>Seconds until this way of driving (k: Option, -1: exactly as now) touches something, or MaxValue.</summary>
        double FirstTouch(int k, VehicleInput input, double until, double gap, bool people)
        {
            var car = Ego;
            // Already nearer than the margin: only coming nearer still counts.
            var least = new double[carsNear.Count]; for (int i = 0; i < least.Length; i++) least[i] = Math.Min(gap, CarGap(Ego, carsNear[i], 0) - 0.05);
            bool touching = Overlaps(Ego, 0.15), island = OnIsland(Ego);
            for (double t = AheadDt; t <= until + 1e-9; t += AheadDt)
            {
                car = VehicleModel.Step(car, k < 0 ? input : Option(k, car, input), Track.Friction, AheadDt, Params);
                if (Overlaps(car, touching ? 0 : 0.15) || (!island && k >= 0 && OnIsland(car, 0.1))) return t;
                for (int i = 0; i < least.Length; i++) if (CarGap(car, carsNear[i], t) < least[i]) return t;
                if (people) foreach (int i in peopleNear)
                {
                    double d = DistanceToCar(car, PedestrianAt(i, Time + t).Pos);
                    if (d < ClearDist && d < DistanceToCar(Pedestrians[i].Pos) - 0.05) return t;
                }
                if (car.Speed <= StopSpeed) break;   // standing: whoever comes now can see it
            }
            return double.MaxValue;
        }
    }
}
