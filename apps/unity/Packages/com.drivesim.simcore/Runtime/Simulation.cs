// Deterministic fixed-step simulation of one track run: ego vehicle + scripted road users + rule predicates + metrics.
// A run is a pure function of (track, seed, input stream). No wall clock, no UnityEngine, no hidden randomness.
using System;
using System.Collections.Generic;

namespace DriveSim.Sim
{
    public struct Fault
    {
        public double T; public string RuleId; public string FactId; public Severity Severity;
    }

    public struct InputFrame
    {
        public int Tick; public VehicleInput Input;
    }

    /// <summary>Records the input stream as changes only, so a run can be replayed and audited.</summary>
    public sealed class InputRecorder
    {
        public readonly List<InputFrame> Frames = new List<InputFrame>();
        public void Record(int tick, VehicleInput i)
        {
            if (Frames.Count > 0)
            {
                var l = Frames[Frames.Count - 1].Input;
                if (l.Throttle == i.Throttle && l.Brake == i.Brake && l.Steer == i.Steer) return;
            }
            Frames.Add(new InputFrame { Tick = tick, Input = i });
        }
    }

    public struct NpcState
    {
        public string Id; public bool Active; public Vec2 Pos; public double Speed; public double S;
    }

    public sealed class Simulation
    {
        public const double Dt = 0.02;       // 50 Hz, fixed
        public const int SimVersion = 1;
        public const double CollisionDist = 2.5, NearMissDist = 6.0;
        public const double StopSpeed = 0.05;   // m/s: a complete stop, not a roll

        public readonly Track Track; public readonly uint Seed;
        public readonly VehicleParams Params = new VehicleParams();
        public readonly InputRecorder Recorder = new InputRecorder();
        public readonly List<Fault> Faults = new List<Fault>();
        public VehicleState Ego;
        public NpcState[] Npcs;
        public int Tick;
        public bool Finished, TimedOut;
        /// <summary>End the run on entering the track's end zone. A lesson turns this off and ends the run itself.</summary>
        public bool StopAtEndZone = true;

        // metrics for scoring
        public double SumPosAccelSq, SumJerkSq; public int HarshBrakes, SteerReversals, Collisions, NearMisses;

        class RuleState { public bool InZone, Faulted, Stopped; public double Over; public double LastFault = -1e9; }
        readonly RuleState[] rs; readonly bool[] contact, nearMiss, hardBraking = new bool[1];
        uint hash = 0x811c9dc5u; double prevAccel; int lastSteerSign; bool started;

        public double Time { get { return Tick * Dt; } }
        public bool Done { get { return Finished || TimedOut; } }
        public string StateHash { get { return hash.ToString("x8"); } }

        public Simulation(Track track, uint seed)
        {
            Track = track; Seed = seed;
            Ego = new VehicleState { Pos = track.EgoPos, Heading = track.EgoHeadingRad, Speed = track.EgoSpeedMps };
            Npcs = new NpcState[track.Npcs.Count];
            rs = new RuleState[track.Rules.Count]; for (int i = 0; i < rs.Length; i++) rs[i] = new RuleState();
            contact = new bool[Npcs.Length]; nearMiss = new bool[Npcs.Length];
            UpdateNpcs();
        }

        void UpdateNpcs()
        {
            for (int i = 0; i < Npcs.Length; i++)
            {
                var n = Track.Npcs[i]; var lane = Track.Lanes[n.Lane];
                double t = Time, v = n.SpeedKmh / 3.6;
                bool active = t >= n.SpawnT;
                double s = n.S0 + v * Math.Max(0, t - n.SpawnT);
                if (!lane.IsRing && s > lane.Length) active = false;                 // left the map
                Npcs[i] = new NpcState { Id = n.Id, Active = active, S = s, Speed = v, Pos = lane.PointAt(s) };
            }
        }

        void AddFault(string rule, string fact, Severity sev)
        {
            Faults.Add(new Fault { T = Time, RuleId = rule, FactId = fact, Severity = sev });
        }

        /// <summary>Advance one fixed step with the given input.</summary>
        public void Step(VehicleInput input)
        {
            if (Done) return;
            input = input.Clamped();
            Recorder.Record(Tick, input);
            Ego = VehicleModel.Step(Ego, input, Track.Friction, Dt, Params);
            Tick++;
            UpdateNpcs();
            EvaluateRules();
            CheckContacts();
            Metrics(input);
            Mix(Ego.Pos.X); Mix(Ego.Pos.Y); Mix(Ego.Heading); Mix(Ego.Speed); Mix(Ego.SteerAngle);
            if (StopAtEndZone && Track.Zones[Track.EndZone].Contains(Ego.Pos)) Finished = true;
            else if (Time >= Track.TimeoutS) TimedOut = true;
        }

        void Mix(double v)
        {
            long q = (long)Math.Round(v * 1000.0);              // millimetres / milli-units: absorbs last-bit float noise
            unchecked { for (int b = 0; b < 8; b++) { hash ^= (uint)((q >> (8 * b)) & 0xff); hash *= 0x01000193u; } }
        }

        void CheckContacts()
        {
            for (int i = 0; i < Npcs.Length; i++)
            {
                if (!Npcs[i].Active) { contact[i] = false; continue; }
                double d = Vec2.Distance(Ego.Pos, Npcs[i].Pos);
                if (d < CollisionDist && !contact[i]) { contact[i] = true; Collisions++; AddFault("collision", null, Severity.Critical); }
                else if (d >= CollisionDist * 1.5) contact[i] = false;
                if (d < NearMissDist && !nearMiss[i]) { nearMiss[i] = true; NearMisses++; }
            }
        }

        void EvaluateRules()
        {
            for (int k = 0; k < rs.Length; k++)
            {
                var spec = Track.Rules[k]; var st = rs[k];
                if (spec.Type == "max_speed")
                {
                    bool inZ = Track.Zones[spec.Zone].Contains(Ego.Pos);
                    if (!inZ) { st.Over = 0; st.Faulted = false; }
                    else if (Ego.Speed * 3.6 > spec.Kmh + spec.ToleranceKmh)
                    {
                        st.Over += Dt;
                        if (st.Over >= 0.5 && !st.Faulted) { st.Faulted = true; AddFault(spec.Id, spec.FactId, spec.Severity); }
                    }
                    else st.Over = 0;
                }
                else if (spec.Type == "must_yield")
                {
                    bool inZ = Track.Zones[spec.Zone].Contains(Ego.Pos);
                    if (inZ && !st.InZone) CheckYield(spec);
                    st.InZone = inZ;
                }
                else if (spec.Type == "must_stop")
                {
                    // Stopplikt: the wheels must stop inside the zone before the line. Leaving the zone without having
                    // stopped is the fault, whichever way the driver then goes.
                    bool inZ = Track.Zones[spec.Zone].Contains(Ego.Pos);
                    if (inZ && Ego.Speed <= StopSpeed) st.Stopped = true;
                    if (!inZ && st.InZone && !st.Stopped) AddFault(spec.Id, spec.FactId, spec.Severity);
                    if (!inZ && st.InZone) st.Stopped = false;
                    st.InZone = inZ;
                }
                else // min_following_time
                {
                    double headway = double.MaxValue;
                    if (Ego.Speed > 3.0)
                        for (int i = 0; i < Npcs.Length; i++)
                        {
                            if (!Npcs[i].Active) continue;
                            Vec2 d = Npcs[i].Pos - Ego.Pos; double dist = d.Length;
                            if (dist > 60 || dist < 0.1) continue;
                            double fwd = (d.X * Math.Cos(Ego.Heading) + d.Y * Math.Sin(Ego.Heading)) / dist;   // cos of the angle to the NPC
                            if (fwd < 0.966) continue;                                                           // outside a +-15 degree cone
                            headway = Math.Min(headway, dist / Ego.Speed);
                        }
                    if (headway < spec.MinS) st.Over += Dt; else st.Over = 0;
                    if (st.Over >= 1.0 && Time - st.LastFault >= 5.0) { st.LastFault = Time; AddFault(spec.Id, spec.FactId, spec.Severity); }
                }
            }
        }

        // The ego enters the yield zone: is a road user on `to_lane` closer to the conflict point than min_gap_s?
        void CheckYield(RuleSpec spec)
        {
            var lane = Track.Lanes[spec.ToLane]; Vec2 cp = Track.ConflictPoints[spec.ConflictPoint];
            double sCp = lane.ProjectS(cp);
            for (int i = 0; i < Npcs.Length; i++)
            {
                if (!Npcs[i].Active || Track.Npcs[i].Lane != spec.ToLane || Npcs[i].Speed < 0.1) continue;
                double ahead = sCp - Npcs[i].S;
                if (lane.IsRing) { double L = lane.Length; ahead = ((ahead % L) + L) % L; }
                if (ahead < 0) continue;                                        // already past the conflict point
                if (ahead / Npcs[i].Speed < spec.MinGapS) { AddFault(spec.Id, spec.FactId, spec.Severity); return; }
            }
        }

        void Metrics(VehicleInput input)
        {
            double a = Ego.Accel;
            if (a > 0) SumPosAccelSq += a * a;
            if (started) { double j = (a - prevAccel) / Dt; SumJerkSq += j * j; }
            started = true; prevAccel = a;
            if (a < -4.5) { if (!hardBraking[0]) { hardBraking[0] = true; HarshBrakes++; } } else if (a > -3.5) hardBraking[0] = false;
            int sign = input.Steer > 0.1 ? 1 : (input.Steer < -0.1 ? -1 : 0);
            if (sign != 0) { if (lastSteerSign != 0 && sign != lastSteerSign) SteerReversals++; lastSteerSign = sign; }
        }
    }
}
