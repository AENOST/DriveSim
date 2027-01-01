// The instructor's own brake pedal (Kirill, 2026-12-23): a Swedish driving-school car has a second set of pedals
// (dubbelkommando), and the instructor brakes when the learner does not. Two reasons here (other vehicles: InstructorCarBrake.cs):
//
//   Speed       more than 10 km/h over the limit (20 % over on faster roads) for a second - by a school or anywhere
//               else signed 30 or lower, 5 km/h for half a second - without the learner braking: the instructor brakes firmly down to the limit. Less than that stays the learner's own
//               mistake - the ordinary speeding fault, from limit + tolerance, comes first. Past a sign with a lower
//               limit there is time to slow down: the line comes down as fast as an easy brake would bring the car.
//   Pedestrian  the car is about to hit someone, or to pass within a second of them. The instructor waits as long
//               as is safe, then stops the car short of where they walk, and holds it until the crossing is empty.
//
// Why nobody can be hit: before every step two ways on are worked out with the same vehicle model and the same
// people (PedestrianAt) as the drive itself - braking fully, and driving on past them. A step that leaves neither
// open is never taken; the instructor takes over instead, along the way last found to be clear. That is nearly
// always the brake. Braking when it is too late to stop short would leave the car standing in someone's path, so
// then the car is let past.
//
// Early, only people on their way over the road count. Someone waiting at a crossing or walking along the pavement
// counts at that last moment and no sooner, and only if straightening the wheel would not save them either: a car in a
// bend, or steered by short taps on a key, points at the pavement all the time (Kirill, 2026-12-24: the teacher stopped
// a car doing 40 with nobody on the crossing).
//
// The chosen numbers are design choices, not measurements of what a real instructor does.
//
// Off unless EnableInstructorBrake() is called, and then every run is bit for bit what it was before. The recorder
// keeps the learner's own input: a replay with the instructor on works out the same braking again.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    /// <summary>Lane: the instructor took the wheel (InstructorSteering.cs), braking or not. Vehicle: InstructorCarBrake.cs.</summary>
    public enum BrakeReason { None, Speed, Pedestrian, Lane, Area, Vehicle }   // Area: the car has left the practice area (PracticeArea.cs)

    /// <summary>One time the instructor braked. Faulted: it cost points, as a fault of its own; not when the
    /// same mistake already had (Kirill, 2026-12-23: minus points when the teacher has to intervene, but once).</summary>
    public struct Intervention { public double T, SpeedKmh, LimitKmh; public BrakeReason Reason; public bool Faulted; }

    public sealed partial class Simulation
    {
        /// <summary>Fault id for the instructor having to stop the car for a person.</summary>
        public const string InstructorBrakeFault = "instructor_brake";
        /// <summary>Fault id for the instructor having to brake for speed, when the speeding fault has not already charged for it.</summary>
        public const string InstructorSpeedFault = "instructor_brake_speed";
        const double SpeedChargeS = 10;   // with the throttle held it brakes again and again: one charge this often
        /// <summary>How far over the limit the instructor lets it go, and for how long.</summary>
        public const double SpeedMarginKmh = 10, SpeedMarginShare = 0.2, SpeedGraceS = 1.0;
        /// <summary>Stricter where the limit is this or lower: there are children about.</summary>
        public const double SlowZoneKmh = 30, SlowZoneMarginKmh = 5, SlowZoneGraceS = 0.5;
        /// <summary>Braking for speed: firm, but below what counts as a hard brake.</summary>
        public const double SpeedBrakeDecel = 3.5;
        /// <summary>Where the limit drops, the instructor's line follows at this many km/h per second (1.5 m/s²).</summary>
        public const double EaseDownKmhPerS = 5.4;
        const double SteerMeanS = 0.4;   // looking ahead, the wheel is taken as it was held over about this long
        const double HitDist = 1.1, ClearDist = HitDist + 0.25;   // from the car's centreline to a person
        // Before the last possible moment: would this much braking, after this long, still be enough?
        const double FirmBrake = 0.7, FirmAfterS = 0.3, LookS = 4.0, CoarseDt = 0.1;
        // Passing this soon before or after someone is too close; a stopped car must not be in anyone's way this long.
        const double PassS = 1.0, StandS = 3.0;
        // Aims to stop this much further back than touching distance: before the crossing, not on it.
        const double StopShortM = 2.5;
        // Below this it is holding the car still for someone, not saving them: said, but no fault.
        const double PedFaultKmh = 5, PedEpisodeS = 5;

        public bool InstructorOn { get; private set; }
        /// <summary>Why the instructor is braking right now, or None.</summary>
        public BrakeReason Braking { get; private set; }
        /// <summary>The limit the instructor goes by now, in km/h; NaN before the first signed road.</summary>
        public double InstructorLimitKmh { get { return limitKmh; } }
        public readonly List<Intervention> Interventions = new List<Intervention>();

        double limitKmh = double.NaN, overS, clearS, ceilingKmh, steerMean, lastPedBrake = -1e9; int limitTick = -1;
        double underAt, speedFaultAt = -1e9, speedChargeAt = -1e9, lastPedCharge = -1e9;
        bool speedBrake, pedBrake; VehicleInput plan;
        /// <summary>The instructor's brake has already cost points since the car was last within the limit.</summary>
        bool SpeedCharged { get { return speedChargeAt >= underAt; } }
        readonly List<int> close = new List<int>(); readonly List<double> closeD = new List<double>();

        /// <summary>Give the instructor their brake. Call once, before the first Step. Mixed into StateHash, so a
        /// replay without it shows up as a different hash.</summary>
        public void EnableInstructorBrake()
        {
            if (Tick != 0) throw new InvalidOperationException("EnableInstructorBrake must be called before the first step");
            if (InstructorOn) return;
            InstructorOn = true; Mix(0.77);
        }

        /// <summary>m/s^2 the engine holds the car back with in the game, on top of the rolling and the air: from 50 to 30 km/h in about
        /// 11 s instead of 28. Claude's estimate of a calm automatic in D, not a measured car.</summary>
        public const double EngineBrakingDecel = 0.35;

        /// <summary>Lifting off the gas slows the car as in a real one. Call before the first step; without it every run is what it was.</summary>
        public void EnableEngineBraking()
        {
            if (Tick != 0) throw new InvalidOperationException("EnableEngineBraking must be called before the first step");
            if (Params.EngineDecel > 0) return;
            Params.EngineDecel = EngineBrakingDecel; Mix(0.35);
        }

        /// <summary>The speed above which the instructor brakes, for a limit in km/h.</summary>
        public static double SpeedCeiling(double limit) { return limit + (limit <= SlowZoneKmh ? SlowZoneMarginKmh : Math.Max(SpeedMarginKmh, limit * SpeedMarginShare)); }

        /// <summary>What the car's pedals get: the learner's input, or the instructor's brake on top of it.</summary>
        VehicleInput WithInstructor(VehicleInput learner)
        {
            var input = InstructorOn ? ForSpeed(learner) : learner;
            input = InArea(learner, ForLane(learner, input));
            if (InstructorOn) { input = ForCars(input); input = ForPeople(input); }
            bool moving = Math.Abs(Ego.Speed) > StopSpeed;
            // Standing with no foot on the throttle there is nothing to brake: do not claim it.
            Braking = Left != LeftArea.No || (holdBack && moving) ? BrakeReason.Area : pedBrake && (moving || learner.Throttle > 0) ? BrakeReason.Pedestrian : carBrake ? BrakeReason.Vehicle : speedBrake ? BrakeReason.Speed : laneBrake && moving ? BrakeReason.Lane : BrakeReason.None;
            return input;
        }

        VehicleInput ForSpeed(VehicleInput learner)
        {
            // A limit holds until the next one: in the gaps between signed stretches the last one still counts.
            if (limitTick < 0 || Tick - limitTick >= 5)
            {
                double k, tol; limitTick = Tick;
                if (Track.SpeedLimitAt(Ego.Pos, out k, out tol)) limitKmh = k;
            }
            double kmh = Math.Abs(Ego.Speed) * 3.6;
            if (!double.IsNaN(limitKmh)) ceilingKmh = Math.Max(SpeedCeiling(limitKmh), ceilingKmh - EaseDownKmhPerS * Dt);
            if (double.IsNaN(limitKmh) || kmh <= limitKmh) { overS = 0; speedBrake = false; underAt = Time; return learner; }
            bool slowing = learner.Throttle <= 0 && learner.Brake >= 0.25;
            overS = kmh > ceilingKmh && !slowing ? overS + Dt : 0;
            if (!speedBrake && overS >= (limitKmh <= SlowZoneKmh ? SlowZoneGraceS : SpeedGraceS))
            {
                speedBrake = true;
                bool charge = speedFaultAt < underAt && Time - speedChargeAt >= SpeedChargeS;
                Interventions.Add(new Intervention { T = Time, Reason = BrakeReason.Speed, SpeedKmh = kmh, LimitKmh = limitKmh, Faulted = charge });
                if (charge) { speedChargeAt = Time; AddFault(InstructorSpeedFault, null, Severity.Major, limitKmh); }
            }
            if (!speedBrake) return learner;
            double b = Math.Min(1, SpeedBrakeDecel / (Track.Friction * Params.Gravity));
            return new VehicleInput(0, Math.Max(learner.Brake, b), learner.Steer, learner.Reverse);
        }

        VehicleInput ForPeople(VehicleInput input)
        {
            steerMean += (input.Steer - steerMean) * Dt / SteerMeanS;
            FindClose();
            bool hold = pedBrake && CrossingAhead(input);   // also for someone too far off to be reached
            if (close.Count == 0 && !hold) { pedBrake = false; plan = input; return input; }

            var stop = new VehicleInput(0, 1, input.Steer, input.Reverse);
            var steady = input; steady.Steer = steerMean;
            // The way out after this step: full brakes with the wheel as it is or, failing that, let go straight.
            var next = input; bool wayOut = ClearAfter(input, false);
            if (!wayOut && ClearAfter(input, false, 0)) { wayOut = true; next.Steer = 0; }
            bool danger = (!ClearFirm(steady) && !ClearIfKept(steady, CoarseDt, PassS) && ClearAfter(stop, true))
                       || (!wayOut && !ClearIfKept(input, Dt, 0));
            if (danger || hold)
            {
                clearS = 0;
                if (!pedBrake)
                {
                    pedBrake = true;
                    if (Time - lastPedBrake >= PedEpisodeS)
                    {
                        double kmh = Math.Abs(Ego.Speed) * 3.6;
                        bool fault = kmh >= PedFaultKmh && !Steering;   // with the instructor at the wheel, that has cost its points
                        Interventions.Add(new Intervention { T = Time, Reason = BrakeReason.Pedestrian, SpeedKmh = kmh, LimitKmh = double.NaN, Faulted = fault });
                        if (fault) { lastPedCharge = Time; AddFault(InstructorBrakeFault, null, Severity.Critical); }
                    }
                }
            }
            else if (pedBrake)
            {
                clearS += Dt;
                if (clearS >= 0.3) pedBrake = false;
            }
            if (!pedBrake) { plan = next; return input; }
            lastPedBrake = Time;

            // The learner may still steer, unless that would swing the car into someone: then the wheel stays where
            // the path was last found to be clear. Best is to stop out of everyone's way, then to stop at all, then
            // (rarely: they changed their mind half-way past someone) to finish driving past.
            var held = new VehicleInput(0, 1, plan.Steer, plan.Reverse);
            if (ClearAfter(stop, true)) return plan = stop;
            if (ClearAfter(held, true)) return plan = held;
            if (ClearAfter(stop, false)) return plan = stop;
            if (ClearAfter(held, false)) return plan = held;
            return ClearIfKept(plan, Dt, 0) ? plan : held;
        }

        /// <summary>Is the car just short of a crossing that someone is still using? Once the instructor has braked they
        /// hold it there until everyone is over, as the learner should have.</summary>
        bool CrossingAhead(VehicleInput input)
        {
            if (input.Reverse) return false;
            Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading)), front = Ego.Pos + h * CarFrontM;
            foreach (var r in Track.Rules)
            {
                if (r.Type != "must_yield_pedestrian") continue;
                var z = Track.Zones[r.Zone]; Vec2 to = z.Mid - front;
                if (z.Contains(front) || z.DistanceTo(front) > 8 || to.X * h.X + to.Y * h.Y <= 0) continue;
                var walk = Track.Zones[r.WalkZone];
                foreach (var p in Pedestrians) if (p.Active && walk.Contains(p.Pos)) return true;
            }
            return false;
        }

        /// <summary>The instructor has just braked for someone: that is one mistake, not also a give-way fault.</summary>
        bool JustBrakedForSomeone { get { return InstructorOn && Time - lastPedBrake < PedEpisodeS; } }

        /// <summary>Everyone the car could reach before it has stopped, walking or waiting, with how near they are now.</summary>
        void FindClose()
        {
            close.Clear(); closeD.Clear();
            double v = Math.Abs(Ego.Speed) + 0.1, dec = FirmBrake * Track.Friction * Params.Gravity;
            double t = Math.Max(LookS + PassS, FirmAfterS + v / dec + StandS), reach = Math.Max(v * LookS, v * (FirmAfterS + 0.2) + v * v / (2 * dec)) + 3.6 + ClearDist + 1;
            for (int i = 0; i < Pedestrians.Length; i++)
            {
                double r = reach + Track.Pedestrians[i].SpeedKmh / 3.6 * t, dx = Pedestrians[i].Pos.X - Ego.Pos.X, dy = Pedestrians[i].Pos.Y - Ego.Pos.Y;
                if (dx * dx + dy * dy > r * r) continue;
                close.Add(i); closeD.Add(DistanceToCar(Ego, Pedestrians[i].Pos));
            }
        }

        /// <summary>One step with this input, then full braking: does the car stop without touching anyone? Exact.
        /// With outOfTheWay: and does nobody then walk into it where it stands? With brakeSteer: the wheel while braking.</summary>
        bool ClearAfter(VehicleInput input, bool outOfTheWay, double brakeSteer = double.NaN)
        {
            var prev = Ego; var car = VehicleModel.Step(prev, input, Track.Friction, Dt, Params);
            var full = new VehicleInput(0, 1, double.IsNaN(brakeSteer) ? input.Steer : brakeSteer, input.Reverse);
            for (int k = 1; k < 2000; k++)
            {
                if (Touches(prev, car, (Tick + k) * Dt)) return false;
                if (Math.Abs(car.Speed) <= StopSpeed) return !outOfTheWay || StandsClear(car, (Tick + k) * Dt);
                prev = car; car = VehicleModel.Step(prev, full, Track.Friction, Dt, Params);
            }
            return true;
        }

        /// <summary>The same with firm rather than full braking, a moment from now. In coarse steps.</summary>
        bool ClearFirm(VehicleInput input)
        {
            var car = Ego; var firm = new VehicleInput(0, Math.Max(FirmBrake, input.Brake), input.Steer, input.Reverse);
            for (double u = 0; u < 20; u += CoarseDt)
            {
                var prev = car; car = VehicleModel.Step(prev, u < FirmAfterS ? input : firm, Track.Friction, CoarseDt, Params);
                // Also where they were up to PassS ago: do not count on slipping by behind someone.
                for (double e = -PassS; e <= 1e-9; e += 0.25) if (Touches(prev, car, Time + u + CoarseDt + e, StopShortM, true)) return false;
                if (u >= FirmAfterS && Math.Abs(car.Speed) <= StopSpeed) return StandsClear(car, Time + u + CoarseDt, StopShortM, true);
            }
            return true;
        }

        /// <summary>If the learner keeps doing exactly this for the next seconds, is everyone left untouched - also
        /// anyone who was there, or gets there, within `margin` seconds of the car?</summary>
        bool ClearIfKept(VehicleInput input, double dt, double margin)
        {
            var car = Ego; int steps = (int)Math.Round(LookS / dt);
            for (int k = 1; k <= steps; k++)
            {
                var prev = car; car = VehicleModel.Step(prev, input, Track.Friction, dt, Params);
                for (double e = -margin; e <= margin + 1e-9; e += 0.25) if (Touches(prev, car, Tick * Dt + k * dt + e, 0, margin > 0)) return false;
            }
            return true;
        }

        /// <summary>Does nobody walk into the car where it stands, for StandS from t? Someone already there does not count.</summary>
        bool StandsClear(VehicleState car, double t, double ahead = 0, bool early = false)
        {
            for (double u = 0; u <= StandS; u += CoarseDt)
                for (int k = 0; k < close.Count; k++)
                {
                    if (closeD[k] < HitDist || (early && !crosses[close[k]])) continue;
                    var p = PedestrianAt(close[k], t + u);
                    if ((!early || p.Active) && DistanceToCar(car, p.Pos, ahead) < HitDist) return false;
                }
            return true;
        }

        /// <summary>Does the moving car touch anyone at time t (early: anyone crossing the road)? Someone already up against it (they walked up to a
        /// standing car) only counts if it moves towards them, so it can always drive away.</summary>
        bool Touches(VehicleState prev, VehicleState car, double t, double ahead = 0, bool early = false)
        {
            if (Math.Abs(car.Speed) <= StopSpeed) return false;
            for (int k = 0; k < close.Count; k++)
            {
                if (early && !crosses[close[k]]) continue;
                var who = PedestrianAt(close[k], t); if (early && !who.Active) continue;
                Vec2 p = who.Pos; double d = DistanceToCar(car, p, ahead);
                if (closeD[k] >= ClearDist ? d < ClearDist : closeD[k] >= HitDist ? d < HitDist : d < HitDist && d < DistanceToCar(prev, p, ahead) - 1e-9) return true;
            }
            return false;
        }
    }
}
