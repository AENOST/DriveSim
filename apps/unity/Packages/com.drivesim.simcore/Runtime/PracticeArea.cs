// The practice area (Kirill, 2026-12-24: "it should be impossible to go outside of the map ... it's not supposed to be a
// free to play GTA simulator"). The roads are the area. Whoever drives off them, or on towards where a road ends at the
// edge of the map, is stopped by the instructor, and that ends the drive - with or without the help with the wheel.
//
//   Off the road   the middle of the car more than OffM outside every road, or more than BesideM driven beside them.
//   Road's end     a road that leads nowhere: the instructor stops the car in good time before it, EndGapM short.
//
// A wheel over the kerb, a cut corner or a wrong turn onto another road never gets here: the middle of the car is on a
// road, or soon back on one. With the help on, the instructor has said so and steered back long before; with it off, they
// still say so. Should the brakes not be enough, the drive is over where the car is at HardM: there is no way past that.
//
// Only on tracks with carriageways: the others do not say where their roads are. The distances are design choices. Off
// unless EnablePracticeArea() is called, and then every run is bit for bit what it was.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public enum LeftArea { No, OffRoad, RoadEnd }

    public sealed partial class Simulation
    {
        public const double OffM = 6, BesideM = 25, HardM = 14, EndGapM = 3;
        const double OutStopS = 4;              // the drive is over by then, whatever the car does
        const double OutBrake = 0.85;           // of full braking, counted on before a road's end
        const int OutEvery = 5;                 // steps between looks: 10 times a second

        struct RoadEnd { public Vec2 P, Out; public double Half; }
        List<RoadEnd> roadEnds;
        double besideM, outAt, offAt = -1, outWasM; bool areaOver, holdBack;

        public bool PracticeAreaOn { get { return roadEnds != null; } }
        /// <summary>Set the moment the car has left the practice area. The instructor stops it, and then the drive is over (Done).</summary>
        public LeftArea Left { get; private set; }

        /// <summary>Keep the car in the practice area. Call once, before the first Step. Mixed into StateHash.</summary>
        public void EnablePracticeArea()
        {
            if (Tick != 0) throw new InvalidOperationException("EnablePracticeArea must be called before the first step");
            if (roadEnds != null || Track.Carriageways.Count == 0) return;
            roadEnds = new List<RoadEnd>(); Mix(0.79);
            foreach (var cw in Track.Carriageways)
            {
                if (cw.Line.IsRing) continue;
                double len = cw.Line.Length;
                for (int k = 0; k < 2; k++)
                {
                    Vec2 p = cw.Line.PointAt(k == 0 ? 0 : len), d = p - cw.Line.PointAt(k == 0 ? Math.Min(1, len) : Math.Max(0, len - 1));
                    d = d * (1 / Math.Max(1e-9, d.Length)); bool on = false;
                    foreach (var o in Track.Carriageways) if (o != cw && o.Near(p, 3)) { on = true; break; }   // carries on, or meets another
                    if (!on) roadEnds.Add(new RoadEnd { P = p, Out = d, Half = cw.Width / 2 });
                }
            }
        }

        /// <summary>Metres from p to the nearest road surface; 0 on one.</summary>
        public double OffRoads(Vec2 p)
        {
            double off = double.MaxValue;
            foreach (var cw in Track.Carriageways)
            {
                if (cw.Line.IsRing) { off = Math.Min(off, Math.Abs(Vec2.Distance(p, cw.Line.Center) - cw.Line.Radius) - cw.Width / 2); continue; }
                off = Math.Min(off, Vec2.Distance(cw.Line.PointAt(cw.Line.ProjectS(p)), p) - cw.Width / 2);
                if (off <= 0) return 0;
            }
            return Math.Max(0, off);
        }

        /// <summary>Between everyone's input and the pedals: the instructor's foot once the car has left the area.</summary>
        VehicleInput InArea(VehicleInput learner, VehicleInput input)
        {
            if (roadEnds == null) return input;
            if (Left == LeftArea.No && Tick % OutEvery == 0) Look(learner);
            if (Left == LeftArea.No && !holdBack) return input;
            return new VehicleInput(0, 1, input.Steer, input.Reverse) { Signal = input.Signal, NoSteeringHelp = input.NoSteeringHelp };
        }

        void Look(VehicleInput learner)
        {
            double off = OffRoads(Middle(Ego));
            besideM = off > 0 ? besideM + (DistanceM - outWasM) : 0; outWasM = DistanceM;
            if (off > OffM || besideM > BesideM) { Leave(LeftArea.OffRoad); return; }

            // The help says this itself when it is on.
            if (off <= 0.8) offAt = -1; else if (offAt < 0) offAt = Time;
            if (offAt >= 0 && Time - offAt >= WarnAfterS && !(SteeringOn && !learner.NoSteeringHelp) && Math.Abs(Ego.Speed) * 3.6 >= MinKmh && Time - saidAt > 5)
            { saidAt = Time; LaneWarnings.Add(new LaneWarning { T = Time, OffRoad = true }); }

            Vec2 h = new Vec2(Math.Cos(Ego.Heading), Math.Sin(Ego.Heading));
            double decel = OutBrake * Track.Friction * Params.Gravity, step = OutEvery * Dt; holdBack = false;
            foreach (var e in roadEnds)
            {
                bool back = Ego.Speed < 0 || (Ego.Speed == 0 && learner.Reverse);
                Vec2 lead = Ego.Pos + h * (back ? -CarRearM : CarFrontM), to = e.P - lead;
                double left = Dot(to, e.Out), aside = Math.Abs(e.Out.X * to.Y - e.Out.Y * to.X), v = Ego.Speed * Dot(h, e.Out);
                if (left > 120 || left < -10 || aside > e.Half + OffM) continue;
                if (back)
                {
                    // Backing up against the end, where a drive may well begin: held there, and free to drive on.
                    if (Dot(h, e.Out) < 0 && learner.Reverse && left - 1 <= v * v / (2 * decel) + v * step) holdBack = true;
                    continue;
                }
                if (v > 0.3 && left - EndGapM <= v * v / (2 * decel) + v * step) { Leave(LeftArea.RoadEnd); return; }
            }
        }

        void Leave(LeftArea why) { Left = why; outAt = Time; holdBack = false; }

        /// <summary>After the car has moved: standing still, or as far as it may ever go, the drive is over.</summary>
        void EndOutside()
        {
            if (Left == LeftArea.No) return;
            if (Math.Abs(Ego.Speed) <= StopSpeed || Time - outAt >= OutStopS || OffRoads(Middle(Ego)) > HardM) areaOver = true;
        }
    }
}
