// The instructor brakes for other vehicles (Kirill, 2026-12-24: come up on a car very fast and the teacher hits the brakes so
// that you do not run into it - but if the speed is too high for that, you crash).
//
// Unlike the brake for people (InstructorBrake.cs) this is no guarantee, on purpose. The instructor is a person in the other
// seat: they act when a crash is less than ActS away and the learner has left it so late that even firm braking a moment from
// now would not stop short. From there it is full braking and physics. On a dry road that saves the car up to a closing
// speed of about 80 km/h, on a slippery one much less.
//
// Where the others will be is a forecast: along their own way, at their own speed, or slowing if that is what they are doing.
// A learner who brakes or steers clear in time never notices any of this.
//
// Points: a major fault, once per situation, and only when the brake is forecast to be enough. When it is not, the crash
// itself is the fault. The numbers are design choices, not measurements of what a real instructor does.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>Fault id for the instructor having to brake for another vehicle.</summary>
        public const string InstructorCarFault = "instructor_brake_car";
        /// <summary>The instructor acts when the crash is no further away than this, in seconds.</summary>
        public const double ActS = 1.6;
        // Stops this far from the other body; touching distance when looking whether they meet at all.
        const double CarShortM = 1.5, CarNearM = 0.3;
        const double CarHoldS = 2.2, CarEpisodeS = 5, CarFaultKmh = 10, CarChargeS = 10, SlowKmh = 15;
        // Only what the front of the car runs into: one that drives into its side or back is not stopped by braking.
        const double NoseM = 2.0;

        bool carBrake; double carClearS, carSteer, lastCarBrake = -1e9, lastCarCharge = -1e9;
        readonly List<int> ahead = new List<int>(); double[] wasSpeed, slowing;

        /// <summary>The instructor braked for a vehicle just now: driving too close to it is the same mistake.</summary>
        bool JustBrakedForCar { get { return Time - lastCarCharge < CarEpisodeS; } }

        VehicleInput ForCars(VehicleInput input)
        {
            WatchSpeeds();
            carSteer += (input.Steer - carSteer) * Dt / SteerMeanS;
            // Backwards, or with the instructor at the wheel (who looks out for cars already), this is not needed.
            if (input.Reverse || Ego.Speed < 0 || Steering || (Ego.Speed <= StopSpeed && input.Throttle <= 0)) { carBrake = false; return input; }
            FindAhead();
            if (ahead.Count == 0) { carBrake = false; return input; }

            // A short tap on a key points the car somewhere for a moment: both the wheel as it is and as it has been must lead there.
            var steady = input; steady.Steer = carSteer;
            double within = carBrake ? CarHoldS : ActS;
            bool meets = Meets(input, input, 0, within, CarNearM) && Meets(steady, steady, 0, within, CarNearM);
            if (meets)
            {
                // Somebody coming the other way passes a couple of metres to the side: only if holding the wheel straight would
                // not miss them either. Turning across in front of them, the car soon points another way and they are no longer oncoming.
                var straight = input; straight.Steer = 0;
                if (ahead.RemoveAll(i => Oncoming(i) && !MeetsOne(i, straight, straight, 0, within, CarNearM)) > 0)
                    meets = Meets(input, input, 0, within, CarNearM) && Meets(steady, steady, 0, within, CarNearM);
            }
            // At walking pace, turning tightly past somebody, more lock may still do it: that is the learner's to find out.
            if (meets && Ego.Speed * 3.6 < SlowKmh)
            {
                var left = input; left.Steer = 1; var right = input; right.Steer = -1;
                meets = Meets(left, left, 0, within, 0) && Meets(right, right, 0, within, 0);
            }
            if (carBrake)
            {
                carClearS = meets ? 0 : carClearS + Dt;
                if (carClearS >= 0.3) { carBrake = false; return input; }
            }
            else
            {
                if (!meets) return input;
                var firm = steady; firm.Throttle = 0; firm.Brake = Math.Max(FirmBrake, input.Brake);
                if (!Meets(steady, firm, FirmAfterS, 20, CarShortM)) return input;   // there is still time, and it is the learner's
                carBrake = true; carClearS = 0;
                if (Time - lastCarBrake >= CarEpisodeS)
                {
                    var full = new VehicleInput(0, 1, input.Steer); double kmh = Ego.Speed * 3.6;
                    bool saves = !Meets(full, full, 0, 20, 0), charge = saves && kmh >= CarFaultKmh && Time - lastCarCharge >= CarChargeS && !TooCloseCharged();
                    Interventions.Add(new Intervention { T = Time, Reason = BrakeReason.Vehicle, SpeedKmh = kmh, LimitKmh = double.NaN, Faulted = charge });
                    if (charge) { lastCarCharge = Time; AddFault(InstructorCarFault, null, Severity.Major); }
                }
            }
            lastCarBrake = Time;
            return new VehicleInput(0, 1, input.Steer);
        }

        /// <summary>Has driving too close already cost points in this situation?</summary>
        bool TooCloseCharged()
        {
            for (int k = Faults.Count - 1; k >= 0 && Time - Faults[k].T < CarEpisodeS; k--)
            {
                string id = Faults[k].RuleId;
                if (Track.Rules.Exists(r => r.Id == id && r.Type == "min_following_time")) return true;
            }
            return false;
        }

        /// <summary>Vehicles near enough to be met before the car has stopped, and not behind it.</summary>
        void FindAhead()
        {
            ahead.Clear();
            Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading));
            double reach = 14 + CarHoldS * (Ego.Speed + 3);
            for (int i = 0; i < Npcs.Length; i++)
            {
                if (!Npcs[i].Active) continue;
                Vec2 d = Npcs[i].Pos - Ego.Pos; double r = reach + CarHoldS * Npcs[i].Speed + spec[i].LengthM;
                if (d.X * d.X + d.Y * d.Y > r * r || Dot(d, h) < -spec[i].LengthM) continue;
                ahead.Add(i);
            }
        }

        /// <summary>Does the front of the car come within margin of another vehicle before `until` seconds, or before it stands: driving
        /// like `first` for `change` seconds and like `then` after that?</summary>
        bool Meets(VehicleInput first, VehicleInput then, double change, double until, double margin)
        {
            foreach (int i in ahead) if (MeetsOne(i, first, then, change, until, margin)) return true;
            return false;
        }

        bool MeetsOne(int i, VehicleInput first, VehicleInput then, double change, double until, double margin)
        {
            // Already nearer than that: then only touching counts. Already touching: it may always drive away.
            if (NoseAt(Ego, i, 0, margin)) { if (margin == 0 || NoseAt(Ego, i, 0, 0)) return false; margin = 0; }
            var car = Ego;
            for (double t = CoarseDt; t <= until + 1e-9; t += CoarseDt)
            {
                car = VehicleModel.Step(car, t <= change + 1e-9 ? first : then, Track.Friction, CoarseDt, Params);
                if (car.Speed <= StopSpeed) return false;   // standing: whoever comes now can see it
                if (NoseAt(car, i, t, margin)) return true;
            }
            return false;
        }

        bool Oncoming(int i) { return !Npcs[i].Loose && Dot(Dir(Track.Lanes[spec[i].Lane], Npcs[i].S), new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading))) < -0.7; }

        /// <summary>Is the front of the car, and margin metres ahead of it, over the body of NPC i as it will be in t seconds?</summary>
        bool NoseAt(VehicleState car, int i, double t, double margin)
        {
            var n = spec[i]; var lane = Track.Lanes[n.Lane];
            Vec2 h = new Vec2(Math.Cos(car.Heading), Math.Sin(car.Heading)), nose = car.Pos + h * (CarFrontM + (margin - NoseM) / 2);
            if (Npcs[i].Loose)
            {
                // Knocked off its way by a crash: where its body is, going on as it goes.
                var b = NpcBody(i); return BoxesOverlap(nose, h, (NoseM + margin) / 2, CarHalfWidth, b.At + b.Vel * t, b.Ahead, b.HalfL, b.HalfW);
            }
            double s = Npcs[i].S + Travel(i, t), half = n.LengthM / 2, mid = s + CarFrontM - half, wheels = half * 0.6;
            Vec2 at = OnWay(lane, mid);
            double far = half + NoseM + margin + 2.5, dx = at.X - nose.X, dy = at.Y - nose.Y;
            if (dx * dx + dy * dy > far * far) return false;
            Vec2 axis = OnWay(lane, mid + wheels) - OnWay(lane, mid - wheels); double l = axis.Length;
            axis = l < 1e-6 ? h : axis * (1 / l);
            return BoxesOverlap(nose, h, (NoseM + margin) / 2, CarHalfWidth, at, axis, half, HalfWidthOf(n));
        }

        /// <summary>How hard each vehicle is braking, m/s², averaged over a few steps: what a driver sees of the others. One coming up
        /// to a give-way line is stopping there, and must not be taken for one that drives on (2026-12-25, a crossroads at 70).</summary>
        void WatchSpeeds()
        {
            if (wasSpeed == null) { wasSpeed = new double[Npcs.Length]; slowing = new double[Npcs.Length]; for (int i = 0; i < Npcs.Length; i++) wasSpeed[i] = Npcs[i].Speed; }
            for (int i = 0; i < Npcs.Length; i++)
            {
                double v = Npcs[i].Speed; slowing[i] += ((wasSpeed[i] - v) / Dt - slowing[i]) * 0.1; wasSpeed[i] = v;
            }
        }

        /// <summary>Metres NPC i drives in t seconds: at its speed now, or going on braking as it does until it stands.</summary>
        double Travel(int i, double t)
        {
            double v = Npcs[i].Speed, a = Math.Min(NpcBrake, slowing[i]);
            if (a < 0.5) return v * t;
            t = Math.Min(t, v / a); return v * t - 0.5 * a * t * t;
        }

        /// <summary>A place along a way; past either end, straight on.</summary>
        static Vec2 OnWay(Lane lane, double s)
        {
            if (lane.IsRing || (s >= 0 && s <= lane.Length)) return lane.PointAt(s);
            Vec2 c, tan; At(lane, s, out c, out tan); return c;
        }
    }
}
